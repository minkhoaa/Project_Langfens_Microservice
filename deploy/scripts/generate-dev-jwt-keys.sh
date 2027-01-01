#!/usr/bin/env bash
# Generates local development RS256 JWT signing keys and random internal secrets,
# materializing gitignored deploy/envs/*.env files from deploy/envs/*.env.example.
# Usage: ./deploy/scripts/generate-dev-jwt-keys.sh [--force]

set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ENV_DIR="$(cd "$SCRIPT_DIR/../envs" && pwd)"
FORCE="${1:-}"

if ! command -v openssl >/dev/null 2>&1; then
  echo "error: openssl is required to generate RS256 keys and random secrets." >&2
  exit 1
fi

TMP_KEY="$(mktemp)"
trap 'rm -f "$TMP_KEY"' EXIT

openssl genpkey -algorithm RSA -pkeyopt rsa_keygen_bits:2048 -out "$TMP_KEY" 2>/dev/null
RSA_PEM_ESCAPED="$(awk '{printf "%s\\n", $0}' "$TMP_KEY")"

GATEWAY_SECRET="$(openssl rand -hex 32)"
PRONUNCIATION_KEY="$(openssl rand -hex 32)"
AI_INTERNAL_KEY="$(openssl rand -hex 32)"
KB_ADMIN_KEY="$(openssl rand -hex 32)"
SERVICE_BRIDGE_KEY="$(openssl rand -hex 32)"
ROLEPLAY_PROVENANCE_SECRET="$(openssl rand -hex 32)"
EXAM_INTERNAL_KEY="$(openssl rand -hex 32)"
ACTION_SECRET="$(openssl rand -hex 32)"
DEV_HS_SIGNKEY="$(openssl rand -hex 32)"
MINIO_KMS_KEY="langfens-audio-key:$(openssl rand -base64 32)"

for example_file in "$ENV_DIR"/*.env.example; do
  target_file="${example_file%.example}"
  if [[ -f "$target_file" && "$FORCE" != "--force" ]]; then
    echo "skip (already exists): $(basename "$target_file")"
    continue
  fi

  cp "$example_file" "$target_file"
  chmod 600 "$target_file"

  python3 - "$target_file" \
    "$RSA_PEM_ESCAPED" \
    "$GATEWAY_SECRET" \
    "$PRONUNCIATION_KEY" \
    "$AI_INTERNAL_KEY" \
    "$KB_ADMIN_KEY" \
    "$SERVICE_BRIDGE_KEY" \
    "$ROLEPLAY_PROVENANCE_SECRET" \
    "$EXAM_INTERNAL_KEY" \
    "$ACTION_SECRET" \
    "$DEV_HS_SIGNKEY" \
    "$MINIO_KMS_KEY" <<'PY'
import sys
from pathlib import Path

path = Path(sys.argv[1])
(
    rsa_pem,
    gw_secret,
    pron_key,
    ai_key,
    kb_key,
    bridge_key,
    provenance_secret,
    exam_key,
    action_secret,
    hs_key,
    minio_kms,
) = sys.argv[2:13]
text = path.read_text(encoding="utf-8")
replacements = {
    "replace-with-32+-char-random-gateway-secret": gw_secret,
    "replace-with-32+-char-random-secret": gw_secret,
    "replace-with-32+-char-random-pronunciation-key": pron_key,
    "replace-with-32+-char-random-ai-internal-key": ai_key,
    "replace-with-32+-char-random-kb-admin-key": kb_key,
    "replace-with-32+-char-random-bridge-key": bridge_key,
    "replace-with-32+-char-random-provenance-secret": provenance_secret,
    "replace-with-32+-char-random-internal-key": ai_key,
    "replace-with-32+-char-random-exam-key": exam_key,
    "replace-with-32+-char-random-action-secret": action_secret,
    "replace-with-dev-hs256-fallback-key-at-least-32-chars": hs_key,
    "langfens-audio-key:replace-with-base64-32-byte-kms-key": minio_kms,
}
for old, new in replacements.items():
    text = text.replace(old, new)

if "JwtSettings__RsaPrivateKeyPem=" in text:
    lines = []
    for line in text.splitlines():
        if line.startswith("JwtSettings__RsaPrivateKeyPem="):
            lines.append(f'JwtSettings__RsaPrivateKeyPem="{rsa_pem}"')
        else:
            lines.append(line)
    text = "\n".join(lines) + "\n"

path.write_text(text, encoding="utf-8")
PY
  echo "generated: $(basename "$target_file")"
done

echo ""
echo "Local dev env files ready under $ENV_DIR (chmod 600)."
echo "For Docker Compose, export or place in deploy/.env:"
echo "  GATEWAY_INTERNAL_AUTH_SECRET=$GATEWAY_SECRET"
echo "  AI_INTERNAL_KEY=$AI_INTERNAL_KEY"
echo "  KB_ADMIN_KEY=$KB_ADMIN_KEY"
echo "  PRONUNCIATION_INTERNAL_KEY=$PRONUNCIATION_KEY"
echo "  INTERNAL_SERVICE_BRIDGE_KEY=$SERVICE_BRIDGE_KEY"
echo "  ROLEPLAY_PROVENANCE_SECRET=$ROLEPLAY_PROVENANCE_SECRET"
echo "  EXAMSERVICE__INTERNAL__API__KEY=$EXAM_INTERNAL_KEY"
echo "  MINIO_KMS_SECRET_KEY=$MINIO_KMS_KEY"
