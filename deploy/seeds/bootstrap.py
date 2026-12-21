#!/usr/bin/env python3
"""Clean-room SHA-256 verified seed bootstrapper for Langfens databases."""

from __future__ import annotations

import argparse
import hashlib
import json
import os
import re
import subprocess
import sys
from pathlib import Path

SEEDS_DIR = Path(__file__).resolve().parent
MANIFEST_PATH = SEEDS_DIR / "MANIFEST.json"

BANNED_PATTERNS = [
    re.compile(r"ielts-mentor\.com", re.IGNORECASE),
    re.compile(r"mini-ielts\.com", re.IGNORECASE),
    re.compile(r"(?:youtu\.be/|youtube(?:-nocookie)?\.com/(?:watch\?|shorts/|live/))", re.IGNORECASE),
    re.compile(r"youtube\.com/embed/", re.IGNORECASE),
]

DEFAULT_DB_CREDENTIALS = {
    "auth-db": ("auth-database", "5432", "auth", "auth"),
    "exam-db": ("exam-database", "5432", "exam", "exam"),
    "attempt-db": ("attempt-database", "5432", "attempt", "attempt"),
    "course-db": ("course-database", "5432", "course", "course"),
    "vocabulary-db": ("vocabulary-database", "5432", "vocabulary", "vocabulary"),
    "dictionary-db": ("dictionary-database", "5432", "dictionary", "dictionary"),
    "writing-db": ("writing-database", "5432", "writing", "writing"),
    "speaking-db": ("speaking-database", "5432", "speaking", "speaking"),
    "gamification-db": ("gamification-database", "5432", "gamification", "gamification"),
}


def sha256_file(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for chunk in iter(lambda: f.read(65536), b""):
            h.update(chunk)
    return h.hexdigest()


def load_manifest() -> dict:
    if not MANIFEST_PATH.exists():
        raise FileNotFoundError(f"Manifest not found: {MANIFEST_PATH}")
    return json.loads(MANIFEST_PATH.read_text(encoding="utf-8"))


def verify_manifest(manifest: dict) -> list[dict]:
    seeds = sorted(manifest.get("seeds", []), key=lambda item: item["order"])
    if not seeds:
        raise ValueError("MANIFEST.json contains no seed entries.")

    errors: list[str] = []
    for entry in seeds:
        rel_path = entry["path"]
        expected_sha = entry["sha256"]
        target = SEEDS_DIR / rel_path
        if not target.exists():
            errors.append(f"Missing seed file: {rel_path}")
            continue

        actual_sha = sha256_file(target)
        if actual_sha != expected_sha:
            errors.append(
                f"SHA-256 mismatch for {rel_path}: expected {expected_sha}, got {actual_sha}"
            )

        text = target.read_text(encoding="utf-8", errors="replace")
        for pat in BANNED_PATTERNS:
            if pat.search(text):
                errors.append(f"Clean-room policy violation ({pat.pattern}) in {rel_path}")

    if errors:
        for err in errors:
            print(f"[ERROR] {err}", file=sys.stderr)
        raise SystemExit(1)

    print(f"[OK] Verified {len(seeds)} clean-room seed artifacts against SHA-256 manifest.")
    return seeds


def apply_seed(entry: dict, host_override: str | None, port_override: str | None, dry_run: bool) -> None:
    db_name = entry["database"]
    default_host, default_port, default_user, default_password = DEFAULT_DB_CREDENTIALS[db_name]
    env_prefix = db_name.upper().replace("-", "_")
    host = host_override or os.getenv(f"{env_prefix}_HOST", default_host)
    port = port_override or os.getenv(f"{env_prefix}_PORT", default_port)
    user = os.getenv(f"{env_prefix}_USER", default_user)
    password = os.getenv(f"{env_prefix}_PASSWORD", default_password)

    seed_path = SEEDS_DIR / entry["path"]
    cmd = [
        "psql",
        "-h", host,
        "-p", str(port),
        "-U", user,
        "-d", db_name,
        "-v", "ON_ERROR_STOP=1",
        "-f", str(seed_path),
    ]
    if dry_run:
        print(f"[DRY-RUN] ({entry['order']:02d}) {entry['id']} -> {db_name} ({seed_path.name})")
        return

    print(f"[APPLY] ({entry['order']:02d}) {entry['id']} -> {db_name} ({seed_path.name})")
    env = os.environ.copy()
    env["PGPASSWORD"] = password
    subprocess.run(cmd, env=env, check=True)


def main() -> int:
    parser = argparse.ArgumentParser(description="Langfens clean-room seed bootstrapper")
    parser.add_argument("--verify-only", action="store_true", help="Verify SHA-256 and clean-room rules only")
    parser.add_argument("--database", type=str, default=None, help="Apply only seeds targeting a single database")
    parser.add_argument("--pg-host", type=str, default=None, help="Override PostgreSQL host")
    parser.add_argument("--pg-port", type=str, default=None, help="Override PostgreSQL port")
    parser.add_argument("--dry-run", action="store_true", help="Print execution plan without running psql")
    args = parser.parse_args()

    manifest = load_manifest()
    seeds = verify_manifest(manifest)

    if args.verify_only:
        return 0

    selected = [s for s in seeds if args.database is None or s["database"] == args.database]
    if not selected:
        print(f"[WARN] No seeds matched database={args.database}")
        return 0

    for entry in selected:
        apply_seed(entry, args.pg_host, args.pg_port, args.dry_run)

    print(f"[DONE] Processed {len(selected)} seed steps.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
