"""Tests for the new Groq-only LLM service."""
from __future__ import annotations

import pytest


def test_providers_dict_has_only_groq():
    """After cleanup, PROVIDERS must contain only the groq key."""
    from app.services.groq_service import PROVIDERS

    assert set(PROVIDERS.keys()) == {"groq"}, (
        f"PROVIDERS should only contain 'groq', got {list(PROVIDERS.keys())}"
    )


def test_default_provider_order_is_groq_only():
    """The default provider order list must have exactly one entry: groq."""
    from app.services.groq_service import DEFAULT_PROVIDER_ORDER

    assert DEFAULT_PROVIDER_ORDER == ["groq"]


def test_groq_provider_config_uses_groq_env_vars():
    """The groq provider config must reference the GROQ_* env var names."""
    from app.services.groq_service import PROVIDERS

    groq = PROVIDERS["groq"]
    assert groq["api_key_env"] == "GROQ_API_KEY"
    assert groq["api_keys_env"] == "GROQ_API_KEYS"
    assert "base_url" in groq
    assert "models" in groq
    assert "large" in groq["models"]


def test_no_minimax_helper_remains():
    """_clean_mm_response was a MiniMax-specific helper; it must be gone."""
    from app.services import groq_service

    assert not hasattr(groq_service, "_clean_mm_response"), (
        "_clean_mm_response was MiniMax-specific and must be removed"
    )


def test_settings_exposes_groq_base_url_and_model():
    """The Pydantic Settings must expose groq_base_url and groq_model fields."""
    from app.config import settings

    assert hasattr(settings, "groq_base_url"), "settings.groq_base_url is required"
    assert hasattr(settings, "groq_model"), "settings.groq_model is required"
    assert settings.groq_base_url.startswith("https://") or settings.groq_base_url.startswith("http://")
    assert settings.groq_model  # non-empty


def test_settings_drops_use_ollama_and_use_openai_like_flags():
    """After provider cleanup, legacy routing flags and Gemini settings are removed."""
    from app.config import Settings

    fields = Settings.model_fields
    for legacy in ("use_ollama", "use_openai_like", "gemini_api_key", "gemini_chat_model"):
        assert legacy not in fields, (
            f"Settings must drop legacy field '{legacy}' after Groq-only cleanup"
        )


def test_extract_json_object_handles_direct_fenced_and_prose_wrapped():
    from app.services.groq_service import _extract_json_object

    assert _extract_json_object('{"band": 6.5}') == {"band": 6.5}
    assert _extract_json_object('```json\n{"band": 7.0}\n```') == {"band": 7.0}
    assert _extract_json_object('Note {not json} -> {"ok": true, "nested": {"a": 1}} trailing') == {
        "ok": True,
        "nested": {"a": 1},
    }
    assert _extract_json_object("no braces here") is None
    assert _extract_json_object(None) is None


def _make_fake_response(content: str | None):
    from types import SimpleNamespace

    return SimpleNamespace(choices=[SimpleNamespace(message=SimpleNamespace(content=content))])


def _make_json_validate_error(failed_generation: str = ""):
    import httpx
    from openai import BadRequestError

    req = httpx.Request("POST", "https://api.groq.com/openai/v1/chat/completions")
    resp = httpx.Response(400, request=req)
    body = {
        "error": {
            "message": "Failed to validate JSON.",
            "type": "invalid_request_error",
            "code": "json_validate_failed",
            "failed_generation": failed_generation,
        }
    }
    return BadRequestError("Error code: 400 - json_validate_failed", response=resp, body=body)


@pytest.mark.asyncio
async def test_reasoning_model_sends_low_effort_and_max_completion_tokens(monkeypatch):
    from app.services.groq_service import GroqService, key_manager

    calls = []

    class FakeCompletions:
        def create(self, **kwargs):
            calls.append(kwargs)
            return _make_fake_response('{"band": 6.5}')

    class FakeClient:
        chat = type("Chat", (), {"completions": FakeCompletions()})()

    svc = GroqService()
    monkeypatch.setattr(key_manager, "get_next_key", lambda _p: ("gsk_test_1", 0))
    monkeypatch.setattr(svc, "_get_client", lambda _p, _k: FakeClient())

    result = await svc.generate(
        "{prompt}", {"prompt": "Grade this"}, model_size="xlarge", max_tokens=512, expect_json=True
    )

    assert result == {"band": 6.5}
    assert len(calls) == 1
    assert calls[0]["reasoning_effort"] == "low"
    assert calls[0]["max_completion_tokens"] == 512
    assert "max_tokens" not in calls[0]
    assert calls[0]["response_format"] == {"type": "json_object"}


@pytest.mark.asyncio
async def test_json_validate_failed_recovers_failed_generation_without_retry(monkeypatch):
    from app.services.groq_service import GroqService, key_manager

    calls = []

    class FakeCompletions:
        def create(self, **kwargs):
            calls.append(kwargs)
            raise _make_json_validate_error('```json\n{"band": 6.0, "reason": "ok"}\n```')

    class FakeClient:
        chat = type("Chat", (), {"completions": FakeCompletions()})()

    svc = GroqService()
    monkeypatch.setattr(key_manager, "get_next_key", lambda _p: ("gsk_test_1", 0))
    monkeypatch.setattr(svc, "_get_client", lambda _p, _k: FakeClient())

    result = await svc.generate("{prompt}", {"prompt": "Grade this"}, expect_json=True)

    assert result == {"band": 6.0, "reason": "ok"}
    assert len(calls) == 1


@pytest.mark.asyncio
async def test_json_validate_failed_drops_json_mode_and_caps_retries(monkeypatch):
    from app.services.groq_service import GroqService, key_manager

    calls = []

    class FakeCompletions:
        def create(self, **kwargs):
            calls.append(kwargs)
            if len(calls) == 1:
                raise _make_json_validate_error("")
            return _make_fake_response('Here is your result:\n{"band": 7.0}')

    class FakeClient:
        chat = type("Chat", (), {"completions": FakeCompletions()})()

    svc = GroqService()
    monkeypatch.setattr(key_manager, "get_next_key", lambda _p: ("gsk_test_1", 0))
    monkeypatch.setattr(svc, "_get_client", lambda _p, _k: FakeClient())

    result = await svc.generate(
        "{prompt}", {"prompt": "Grade this"}, max_tokens=512, expect_json=True
    )

    assert result == {"band": 7.0}
    assert len(calls) == 2
    assert calls[0].get("response_format") == {"type": "json_object"}
    assert "response_format" not in calls[1]
    assert calls[1]["max_completion_tokens"] >= 1024
    assert calls[1]["messages"][0]["role"] == "system"

    # Also confirm persistent json_validate_failed stops after max_json_failures (2 retries = 3 total calls, never 6)
    calls.clear()

    class AlwaysFailCompletions:
        def create(self, **kwargs):
            calls.append(kwargs)
            raise _make_json_validate_error("")

    class AlwaysFailClient:
        chat = type("Chat", (), {"completions": AlwaysFailCompletions()})()

    monkeypatch.setattr(svc, "_get_client", lambda _p, _k: AlwaysFailClient())
    with pytest.raises(RuntimeError, match="json_validate_failed"):
        await svc.generate("{prompt}", {"prompt": "Grade this"}, expect_json=True)
    assert len(calls) == 3


def test_key_manager_status_masks_api_key_prefixes(monkeypatch):
    from app.services.groq_service import KeyManager

    secret = "gsk_SECRET_PREFIX_1234567890"
    monkeypatch.setenv("GROQ_API_KEYS", secret)
    km = KeyManager()
    km.initialize({"groq": {"api_keys_env": "GROQ_API_KEYS"}})

    status = km.get_status("groq")
    assert "gsk_SECR" not in str(status)
    assert secret not in str(status)
    key_entry = status["groq"]["keys"][0]
    assert "preview" not in key_entry
    assert key_entry["configured"] is True
