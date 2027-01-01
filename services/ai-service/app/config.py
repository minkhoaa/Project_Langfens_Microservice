import os
from pathlib import Path
from typing import Literal

from pydantic import Field
from pydantic_settings import BaseSettings


class Settings(BaseSettings):
    environment: str = "development"

    # --- Qdrant ---
    qdrant_host: str = "localhost"
    qdrant_port: int = 6333
    qdrant_grpc_port: int = 6334
    qdrant_endpoint: str = ""
    qdrant_api_key: str = ""
    qdrant_collection_writing: str = "writing_samples"
    qdrant_collection_grammar: str = "grammar_knowledge"
    qdrant_collection_speaking_memory: str = "speaking_memory"
    qdrant_collection_reading: str = "reading_samples"
    qdrant_collection_listening: str = "listening_samples"
    min_grammar_rag_score: float = Field(default=0.43, ge=0.0, le=1.0)
    kb_admin_key: str = ""

    # --- Redis ---
    redis_host: str = "localhost"
    redis_port: int = 6379
    redis_password: str = ""
    redis_ssl: bool = False

    # --- Paths ---
    data_dir: str = "/app/data"
    roleplay_scenarios_dir: str = "/app/data/scenarios"
    force_reingest: bool = False
    disable_ingestion_on_startup: bool = False

    # --- Ollama (BGE-M3 embeddings) ---
    # The ai-service uses Ollama only for embeddings (BGE-M3). LLM calls go to
    # Groq (see groq_base_url / groq_model below). The Ollama container must
    # remain in deploy/compose.yaml.
    ollama_base_url: str = "http://localhost:11434"
    ollama_embed_model: str = "bge-m3"
    ollama_embed_dimensions: int = 1024
    ollama_timeout: int = 60  # used by embedding_service for /api/embeddings

    # --- Groq (LLM) ---
    # Single LLM provider. Multi-key rotation is handled by groq_service.KeyManager
    # using GROQ_API_KEYS (comma-separated) or GROQ_API_KEY as a single-key fallback.
    groq_base_url: str = "https://api.groq.com/openai/v1"
    groq_model: str = "openai/gpt-oss-20b"
    groq_rate_limit_max_wait_seconds: float = 65.0
    groq_rate_limit_max_waits: int = 2

    # --- Local Ollama chat (speaking roleplay) ---
    # Groq is the only cloud LLM provider; local models remain supported
    # via Ollama (bge-m3 embeddings + optional local roleplay) and local LoRA/ENS3.
    ollama_model: str = "qwen2.5"
    ollama_temperature: float = 0.3

    # --- Local LoRA (Qwen2.5 fine-tuned, speaking grading) ---
    # Set USE_LOCAL_LORA=true in ai.env to activate.
    # Set LORA_DEVICE=cpu for local dev without a GPU.
    use_local_lora: bool = False
    lora_model_path: str = "/app/models/qwen25-lora"
    lora_base_model: str = "Qwen/Qwen2.5-1.5B-Instruct"
    # "cuda" | "cpu" | "mps"  — auto falls back to cpu if cuda unavailable
    lora_device: str = "cuda"
    # Enable bitsandbytes 4-bit quant (requires bitsandbytes installed)
    lora_load_in_4bit: bool = False
    lora_max_new_tokens: int = 200
    lora_temperature: float = 0.7
    lora_top_p: float = 0.9
    lora_repetition_penalty: float = 1.1

    # --- Gateway Auth & Internal Services ---
    gateway_internal_auth_secret: str = ""
    ai_internal_key: str = ""
    internal_service_bridge_key: str = ""
    roleplay_provenance_secret: str = ""
    require_gateway_auth: bool = False
    auth_service_url: str = "http://auth-service:8080"
    speaking_service_url: str = "http://speaking-service:8080"
    attempt_service_url: str = "http://attempt-service:8080"
    writing_service_url: str = "http://writing-service:8080"
    vocabulary_service_url: str = "http://vocabulary-service:8080"
    dictionary_service_url: str = "http://dictionary-service:8080"
    assistant_action_secret: str = ""

    # --- Rate Limiting & Telemetry ---
    rate_limit_enabled: bool = True
    rate_limit_default_per_minute: int = 60
    groq_cost_per_1k_input_tokens: float = 0.0001
    groq_cost_per_1k_output_tokens: float = 0.0002

    # --- Hybrid RAG & Reranker (1D) ---
    essay_excerpt_limit: int = 2500
    writing_prompt_token_budget: int = 7600
    writing_grade_max_tokens: int = 2200
    enable_bm25_hybrid: bool = True
    reranker_model_path: str = ""

    # --- Local Pronunciation Scorer & Fluency (1B) ---
    pronunciation_scorer_path: str = "/app/models/pronunciation-scorer-v2/best_checkpoint.pt"
    pronunciation_device: str = "cpu"
    pronunciation_engine: Literal["ens3", "p2b_e2e_u16", "p2b_prod_conformer"] = "p2b_prod_conformer"
    p2b_model_dir: Path = Path("/app/models/koel0-18k-v2")
    p2b_koel_dir: Path | None = None
    ens3_model_dir: Path = Path("/app/models/koel-ens3")
    enable_multi_accent_g2p: bool = False
    enable_fluency_metrics: bool = True

    # --- Voice Assistant STT/VAD/TTS (1C M2) ---
    whisper_model_size: str = "base"
    vad_model_path: str = ""
    tts_model_path: str = ""

    class Config:
        # Resolve env_file in this order:
        # 1. AI_SERVICE_ENV_FILE env var (explicit override)
        # 2. <repo>/deploy/envs/ai.env (when running ai-service from a checkout)
        # 3. "" — Docker injects env vars directly via compose's env_file: directive
        @staticmethod
        def _resolve_env_file() -> str:
            override = os.getenv("AI_SERVICE_ENV_FILE")
            if override:
                return override
            here = Path(__file__).resolve()
            for parent in here.parents:
                candidate = parent / "deploy" / "envs" / "ai.env"
                if candidate.is_file():
                    return str(candidate)
            return ""

        env_file = _resolve_env_file()
        case_sensitive = False
        extra = "ignore"


settings = Settings()
