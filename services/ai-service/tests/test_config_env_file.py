"""Regression tests for the env_file resolution in app.config."""
from __future__ import annotations

from pathlib import Path

import pytest

from app import config
from app.config import Settings


def test_env_file_path_is_relative_or_overridable():
    """Settings must not hard-code an absolute developer-specific path."""
    config_file = Path(__file__).resolve().parent.parent.joinpath("app", "config.py").read_text()
    assert "/home/khoi/" not in config_file, (
        "config.py must not hard-code /home/khoi/... — use a relative or env-based path"
    )


@pytest.mark.parametrize("env_file_exists", (True, False))
def test_env_file_resolves_relative_to_repo(monkeypatch, tmp_path, env_file_exists):
    """Resolve the repo env file if present; clean worktrees omit the ignored file."""
    repo = tmp_path / "repo"
    env_file = repo / "deploy" / "envs" / "ai.env"
    if env_file_exists:
        env_file.parent.mkdir(parents=True)
        env_file.write_text("ENVIRONMENT=test\n")
    monkeypatch.setattr(config, "__file__", str(repo / "services" / "ai-service" / "app" / "config.py"))
    monkeypatch.delenv("AI_SERVICE_ENV_FILE", raising=False)
    assert Settings.Config._resolve_env_file() == (str(env_file) if env_file_exists else "")


def test_env_file_can_be_overridden_via_env_var(monkeypatch, tmp_path):
    """Setting AI_SERVICE_ENV_FILE before import would override the resolved path.

    Note: env_file is resolved at class-definition time, so this test exercises
    the resolver function in isolation rather than the cached Config attribute.
    """
    fake = tmp_path / "fake.env"
    fake.write_text("OLLAMA_MODEL=test-override\n")
    monkeypatch.setenv("AI_SERVICE_ENV_FILE", str(fake))
    resolved = Settings.Config._resolve_env_file()
    assert resolved == str(fake)


def test_settings_instantiates_without_error():
    """Sanity: Settings() must not raise, regardless of env_file presence."""
    s = Settings()
    assert s.environment is not None
    assert s.qdrant_collection_writing
