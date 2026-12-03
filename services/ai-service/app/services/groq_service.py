"""Groq LLM service with multi-key rotation.

Replaces the previous openai_like_service.py that supported Groq + MiniMax.
Only Groq is supported going forward. Embeddings remain on Ollama BGE-M3.
"""

import asyncio
import json
import logging
import os
import threading
import time
from collections import defaultdict
from typing import Literal, Optional

import httpx
from langchain_core.prompts import PromptTemplate
from openai import APIError, OpenAI, RateLimitError

logger = logging.getLogger(__name__)

_JSON_SYSTEM_FALLBACK = (
    "Respond ONLY with a single valid JSON object matching the requested schema. "
    "No markdown code fences, no commentary."
)


def _is_reasoning_model(model_name: str) -> bool:
    lowered = (model_name or "").lower()
    return any(token in lowered for token in ("gpt-oss", "deepseek-r1", "qwen3"))


def _extract_json_object(text: Optional[str]) -> Optional[dict]:
    """Extract the first valid JSON object from direct JSON, code fences, or prose."""
    if not isinstance(text, str):
        return None
    cleaned = text.strip()
    if not cleaned:
        return None
    try:
        parsed = json.loads(cleaned)
        if isinstance(parsed, dict):
            return parsed
    except json.JSONDecodeError:
        pass

    if cleaned.startswith("```"):
        lines = cleaned.splitlines()
        if len(lines) >= 2:
            end = -1 if lines[-1].strip().startswith("```") else len(lines)
            fenced = "\n".join(lines[1:end]).strip()
            try:
                parsed = json.loads(fenced)
                if isinstance(parsed, dict):
                    return parsed
            except json.JSONDecodeError:
                cleaned = fenced

    decoder = json.JSONDecoder()
    pos = cleaned.find("{")
    while pos != -1:
        try:
            obj, _ = decoder.raw_decode(cleaned, pos)
            if isinstance(obj, dict):
                return obj
        except json.JSONDecodeError:
            pass
        pos = cleaned.find("{", pos + 1)
    return None


def _extract_failed_generation(exc: APIError) -> Optional[str]:
    body = getattr(exc, "body", None)
    if isinstance(body, dict):
        err = body.get("error") if isinstance(body.get("error"), dict) else body
        fg = err.get("failed_generation")
        if isinstance(fg, str) and fg.strip():
            return fg
    return None

class KeyManager:
    """Manages multiple Groq API keys with automatic rotation on quota exhaustion."""

    def __init__(self):
        self._lock = threading.Lock()
        self._keys: dict[str, list[dict]] = defaultdict(list)
        self._current_indices: dict[str, int] = defaultdict(int)
        self._initialized = False

    def initialize(self, providers_config: dict):
        if self._initialized:
            return
        with self._lock:
            if self._initialized:
                return
            for provider_name, config in providers_config.items():
                keys_env = config.get("api_keys_env")
                if keys_env:
                    keys_str = os.environ.get(keys_env, "")
                    if keys_str:
                        keys = [k.strip() for k in keys_str.split(",") if k.strip()]
                        self._keys[provider_name] = [
                            {"key": k, "index": i, "exhausted": False, "exhausted_at": None, "cooldown_seconds": 3600}
                            for i, k in enumerate(keys)
                        ]
                        logger.info(f"✅ {provider_name.upper()}: Loaded {len(keys)} API keys")
                        continue
                single_key_env = config.get("api_key_env")
                if single_key_env:
                    key = os.environ.get(single_key_env)
                    if key:
                        self._keys[provider_name] = [
                            {"key": key, "index": 0, "exhausted": False, "exhausted_at": None, "cooldown_seconds": 3600}
                        ]
                        logger.info(f"✅ {provider_name.upper()}: Loaded 1 API key (single mode)")
            self._initialized = True

    def get_next_key(self, provider: str) -> Optional[tuple[str, int]]:
        with self._lock:
            keys = self._keys.get(provider, [])
            if not keys:
                return None
            start_idx = self._current_indices.get(provider, 0)
            attempts = 0
            now = time.time()
            # Revival pass: any key whose cooldown has elapsed is re-enabled.
            for ki in keys:
                if ki["exhausted"] and ki["exhausted_at"]:
                    cooldown = ki.get("cooldown_seconds", 3600)
                    if (now - ki["exhausted_at"]) >= cooldown:
                        ki["exhausted"] = False
                        ki["exhausted_at"] = None
                        logger.info(f"🔄 {provider.upper()}: Key #{ki['index'] + 1} cooldown elapsed, re-enabled")
            while attempts < len(keys):
                idx = (start_idx + attempts) % len(keys)
                key_info = keys[idx]
                if not key_info["exhausted"]:
                    self._current_indices[provider] = (idx + 1) % len(keys)
                    return key_info["key"], idx
                attempts += 1
            return None

    def mark_exhausted(self, provider: str, key_index: int, error_msg: str = "", cooldown_seconds: int = 3600):
        with self._lock:
            keys = self._keys.get(provider, [])
            if 0 <= key_index < len(keys):
                keys[key_index]["exhausted"] = True
                keys[key_index]["exhausted_at"] = time.time()
                keys[key_index]["cooldown_seconds"] = cooldown_seconds
                logger.warning(f"🚫 {provider.upper()}: Key {keys[key_index]['key'][:8]}... EXHAUSTED ({cooldown_seconds}s) - {error_msg}")

    def mark_error(self, provider: str, key_index: int, error_msg: str = ""):
        with self._lock:
            keys = self._keys.get(provider, [])
            if 0 <= key_index < len(keys):
                logger.warning(f"⚠️ {provider.upper()}: Key {keys[key_index]['key'][:8]}... error - {error_msg}")

    def get_status(self, provider: str = None) -> dict:
        with self._lock:
            result = {}
            providers = [provider] if provider else list(self._keys.keys())
            for p in providers:
                keys = self._keys.get(p, [])
                result[p] = {
                    "total": len(keys),
                    "available": sum(1 for k in keys if not k["exhausted"]),
                    "exhausted": sum(1 for k in keys if k["exhausted"]),
                    "current_index": self._current_indices.get(p, 0),
                    "keys": [
                        {"index": k["index"], "preview": k["key"][:8] + "...", "exhausted": k["exhausted"], "exhausted_at": k["exhausted_at"]}
                        for k in keys
                    ],
                }
            return result

# Global key manager instance
key_manager = KeyManager()

def _build_groq_config() -> dict:
    """Build the groq provider config from current env vars at import time.

    `groq_base_url` and `groq_model` are added to Pydantic Settings in Task 4
    but we read os.environ here so the service works whether or not the new
    config fields are wired in yet.
    """
    from app.config import settings  # local import to avoid circulars

    base_url = getattr(settings, "groq_base_url", None) or os.environ.get("GROQ_BASE_URL", "https://api.groq.com/openai/v1")
    model = getattr(settings, "groq_model", None) or os.environ.get("GROQ_MODEL", "openai/gpt-oss-20b")
    return {
        "base_url": base_url,
        "api_key_env": "GROQ_API_KEY",
        "api_keys_env": "GROQ_API_KEYS",
        "models": {
            "xlarge": "openai/gpt-oss-120b",  # Used for pre-LLM band estimation
            "large": model,
            "medium": "qwen-2.5-32b",
            "small": "llama-3.1-8b-instant",
        },
        "error_codes": {
            429: "rate_limit_exceeded",
            401: "invalid_api_key",
            403: "forbidden",
        },
    }

PROVIDERS = {
    "groq": _build_groq_config(),
}

# Single-provider mode: only one entry. The loop is kept for code symmetry with
# the historical multi-provider path, but it never iterates more than once.
DEFAULT_PROVIDER_ORDER = ["groq"]

class GroqService:
    """Groq LLM service: multi-key rotation, JSON output, retry on transient errors."""

    def __init__(self, provider_order: list = None):
        self.provider_order = provider_order or DEFAULT_PROVIDER_ORDER
        self._clients: dict[str, OpenAI] = {}
        key_manager.initialize(PROVIDERS)
        status = key_manager.get_status()
        for provider, info in status.items():
            if info["total"] > 0:
                logger.info(
                    f"📊 {provider.upper()} keys: {info['available']}/{info['total']} available "
                    f"model={PROVIDERS[provider]['models']['large']} base_url={PROVIDERS[provider]['base_url']}"
                )

    def _get_client(self, provider: str, key: str) -> OpenAI:
        cache_key = f"{provider}:{key[:8]}"
        if cache_key not in self._clients:
            config = PROVIDERS[provider]
            self._clients[cache_key] = OpenAI(api_key=key, base_url=config["base_url"])
        return self._clients[cache_key]

    def probe(self) -> str:
        """Send a single completion with no SDK retries or key rotation."""
        key_info = key_manager.get_next_key("groq")
        if key_info is None:
            raise RuntimeError("no_groq_key_available")
        config = PROVIDERS["groq"]
        model = config["models"]["large"]
        with httpx.Client(follow_redirects=False) as transport, OpenAI(
            api_key=key_info[0], base_url=config["base_url"], max_retries=0,
            timeout=15, http_client=transport,
        ) as client:
            probe_kwargs = {
                "model": model,
                "messages": [{"role": "user", "content": "Reply OK."}],
                "max_completion_tokens": 32,
            }
            if _is_reasoning_model(model):
                probe_kwargs["reasoning_effort"] = "low"
            client.chat.completions.create(**probe_kwargs)
        return model

    async def generate(
        self,
        prompt_template: str,
        variables: dict,
        model_size: Literal["xlarge", "large", "medium", "small"] = "large",
        provider: str = None,
        temperature: float = 0.3,
        max_tokens: int = 4096,
        expect_json: bool = False,
        reasoning_effort: Optional[Literal["low", "medium", "high"]] = None,
    ) -> dict:
        prompt = PromptTemplate.from_template(prompt_template)
        formatted_prompt = prompt.format(**variables)

        if provider:
            providers_to_try = [(provider, True)]
        else:
            providers_to_try = [(p, True) for p in self.provider_order]

        last_error = None
        for provider_name, _ in providers_to_try:
            if provider_name not in PROVIDERS:
                continue
            config = PROVIDERS[provider_name]
            model_name = config["models"].get(model_size)
            if not model_name:
                continue

            reasoning_model = _is_reasoning_model(model_name)
            use_json_mode = expect_json
            effective_max_tokens = max_tokens
            json_failures = 0
            max_json_failures = 2  # ponytail: bounded fallback cap to avoid 6x retry storms
            max_attempts = 6
            attempts = 0
            while attempts < max_attempts:
                key_info = key_manager.get_next_key(provider_name)
                if not key_info:
                    logger.warning(f"🚫 All {provider_name.upper()} keys exhausted")
                    break
                api_key, key_index = key_info
                client = self._get_client(provider_name, api_key)
                attempts += 1

                try:
                    if expect_json and not use_json_mode:
                        messages = [
                            {"role": "system", "content": _JSON_SYSTEM_FALLBACK},
                            {"role": "user", "content": formatted_prompt},
                        ]
                    else:
                        messages = [{"role": "user", "content": formatted_prompt}]

                    create_kwargs = {
                        "model": model_name,
                        "messages": messages,
                        "temperature": temperature if json_failures == 0 else min(temperature, 0.1),
                    }
                    if reasoning_model:
                        create_kwargs["max_completion_tokens"] = effective_max_tokens
                        create_kwargs["reasoning_effort"] = reasoning_effort or "low"
                    else:
                        create_kwargs["max_tokens"] = effective_max_tokens
                    if use_json_mode:
                        create_kwargs["response_format"] = {"type": "json_object"}

                    response = await asyncio.to_thread(client.chat.completions.create, **create_kwargs)
                    content = response.choices[0].message.content

                    parsed = _extract_json_object(content)
                    if parsed is not None:
                        logger.info(f"✅ {provider_name.upper()} response OK (key #{key_index + 1})")
                        return parsed

                    if not expect_json:
                        return {"text": content or "", "provider": provider_name}

                    json_failures += 1
                    logger.warning(
                        f"⚠️ {provider_name.upper()} response not valid JSON "
                        f"(attempt {json_failures}/{max_json_failures})"
                    )
                    if json_failures <= max_json_failures:
                        use_json_mode = False
                        if reasoning_model and effective_max_tokens < 2048:
                            effective_max_tokens = min(max(effective_max_tokens * 2, 1024), 4096)
                        continue
                    return {"text": content or "", "provider": provider_name}

                except RateLimitError as e:
                    error_msg = str(e)
                    if "429" in error_msg or "rate limit" in error_msg.lower():
                        # Groq TPM windows reset every minute.
                        key_manager.mark_exhausted(provider_name, key_index, "rate limit", cooldown_seconds=60)
                        last_error = e
                        continue
                    key_manager.mark_error(provider_name, key_index, error_msg)
                    last_error = e
                    break

                except APIError as e:
                    error_code = getattr(e, "status_code", None)
                    error_msg = str(e)
                    if error_code == 401:
                        key_manager.mark_exhausted(provider_name, key_index, "invalid key", cooldown_seconds=3600)
                        last_error = e
                        continue
                    if error_code == 400 and "json_validate_failed" in error_msg:
                        recovered = _extract_json_object(_extract_failed_generation(e))
                        if recovered is not None:
                            logger.info(
                                f"✅ {provider_name.upper()} recovered JSON from failed_generation "
                                f"(key #{key_index + 1})"
                            )
                            return recovered
                        json_failures += 1
                        last_error = e
                        if json_failures > max_json_failures:
                            key_manager.mark_error(
                                provider_name, key_index, "json_validate_failed (retry cap reached)"
                            )
                            break
                        use_json_mode = False
                        if reasoning_model and effective_max_tokens < 2048:
                            effective_max_tokens = min(max(effective_max_tokens * 2, 1024), 4096)
                        key_manager.mark_error(
                            provider_name,
                            key_index,
                            f"json_validate_failed (falling back to plain JSON, attempt {json_failures}/{max_json_failures})",
                        )
                        continue
                    key_manager.mark_error(provider_name, key_index, error_msg)
                    last_error = e
                    break

                except Exception as e:
                    key_manager.mark_error(provider_name, key_index, str(e))
                    last_error = e
                    break

        raise RuntimeError(f"All LLM providers exhausted. Last error: {last_error}")

    def get_key_status(self, provider: str = None) -> dict:
        return key_manager.get_status(provider)

groq_service = GroqService()

async def groq_generate(prompt_template: str, variables: dict, **kwargs) -> dict:
    return await groq_service.generate(prompt_template, variables, **kwargs)

def get_groq_key_status() -> dict:
    return groq_service.get_key_status()
