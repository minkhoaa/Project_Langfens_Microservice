# Environment Templates

All `*.env` files in this directory are gitignored. Never commit real credentials or private keys.

## Quick Local Bootstrap

Run the dev bootstrap script from the repository root to materialize local `deploy/envs/*.env` files with freshly generated RS256 JWT keys and random internal service secrets:

```bash
./deploy/scripts/generate-dev-jwt-keys.sh
```

Then set `GROQ_API_KEYS` in `deploy/envs/ai.env` (if running live Groq features) and export the required channel-isolated Compose secrets or place them in `deploy/.env`:

- `GATEWAY_INTERNAL_AUTH_SECRET` (gateway → ai-service proxy only)
- `AI_INTERNAL_KEY` (backend S2S → ai-service: writing/attempt/vocabulary/speaking)
- `KB_ADMIN_KEY` (gateway → ai-service `/api/v1/kb/*` only)
- `PRONUNCIATION_INTERNAL_KEY` (32+ chars; speaking-service → ai-service pronunciation/grade only)
- `INTERNAL_SERVICE_BRIDGE_KEY` (ai-service → auth-service & speaking-service internal bridges only)
- `ROLEPLAY_PROVENANCE_SECRET` (HMAC-SHA256 roleplay turn-score attestation between ai-service and speaking-service)
- `EXAMSERVICE__INTERNAL__API__KEY` (attempt-service ↔ exam-service only)
- `MINIO_KMS_SECRET_KEY` (format `langfens-audio-key:<base64-of-32-random-bytes>`, required for MinIO AES-256 SSE)
