# Environment Templates

All `*.env` files in this directory are gitignored. Never commit real credentials or private keys.

## Quick Local Bootstrap

Run the dev bootstrap script from the repository root to materialize local `deploy/envs/*.env` files with freshly generated RS256 JWT keys and random internal service secrets:

```bash
./deploy/scripts/generate-dev-jwt-keys.sh
```

Then set `GROQ_API_KEYS` in `deploy/envs/ai.env` (if running live Groq features) and export the required Compose secrets or place them in `deploy/.env`:

- `GATEWAY_INTERNAL_AUTH_SECRET`
- `PRONUNCIATION_INTERNAL_KEY` (32+ chars; shared with `KB_ADMIN_KEY`, `AI_INTERNAL_KEY`, `Pronunciation__ApiKey`)
- `EXAMSERVICE__INTERNAL__API__KEY`
- `MINIO_KMS_SECRET_KEY` (format `langfens-audio-key:<base64-of-32-random-bytes>`, required for MinIO AES-256 SSE)
