# AI service
FastAPI grading/explanations, embeddings/RAG, roleplay and ASR; routes/lifespan: `app/main.py`, settings: `app/config.py`.

- Use a service-local venv: `python -m pip install -r requirements-dev.txt`; test here with `python -m pytest -m "not live"`.
- Live E2E runs when services are reachable even without `--run-live`; the root test runner does not exclude it.
- Settings auto-load `deploy/envs/ai.env`; use `AI_SERVICE_ENV_FILE` to select isolated test configuration.
- Judges use `llm_service.generate()` → Groq with key rotation/cooldowns; Ollama roleplay and local Qwen/LoRA are separate paths, not judge fallbacks.
- Ollama BGE-M3 defaults to 1024 dimensions; match Qdrant collections, reuse `qdrant_factory` and preserve Redis cache invalidation.
- Keep Pydantic v2 boundaries, nonblocking inference and the 25 MiB speech input limit; never fabricate successful scores/retrieval on failure.
- Startup can ingest Qdrant and prewarm models (`DISABLE_INGESTION_ON_STARTUP` disables that lifespan work); do not start for passive checks. Mocked tests do not prove model availability.
- `app/read_aloud.py` serves the internal pronunciation router in the main app. The first analysis lazily loads the configured engine (`PRONUNCIATION_ENGINE`, default `p2b_prod_conformer`, rollback `ens3`, alternative `p2b_e2e_u16`) from `P2B_MODEL_DIR` (`/app/models/koel0-18k-v2`) and base Koel under `ENS3_MODEL_DIR` (`/app/models/koel-ens3`); preserve hash verification and both offline flags (see `P2B.md`). Both internal analysis and Speaking grading require the shared `PRONUNCIATION_INTERNAL_KEY` (at least 32 characters).
- `pronunciation_band.py` calculates the Speaking pronunciation band from analyzed ENS3 targets and gaps, with at least 25% eligible phone coverage. The grader supplies the evidence to Groq by default and owns the returned pronunciation and overall bands. This mapping has no human IELTS calibration. See `../../research/CHECKPOINT.md` for artifact layout and constraints.
