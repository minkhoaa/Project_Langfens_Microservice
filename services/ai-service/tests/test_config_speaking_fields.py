"""Regression guard for local speaking settings and Gemini removal.

Cloud LLM calls are Groq-only; local models remain via Ollama and local LoRA/ENS3.
"""
from __future__ import annotations


def test_speaking_local_settings_fields_present_and_gemini_removed():
    from app.config import Settings

    fields = Settings.model_fields
    expected_local = {"ollama_model", "ollama_temperature"}
    missing = expected_local - set(fields.keys())
    assert not missing, f"Settings is missing local speaking fields: {sorted(missing)}"

    removed_gemini = {
        "gemini_api_key",
        "gemini_embedding_model",
        "gemini_chat_model",
        "gemini_chat_temperature",
        "gemini_chat_max_tokens",
        "gemini_chat_timeout",
    }
    lingering = removed_gemini & set(fields.keys())
    assert not lingering, f"Legacy Gemini settings must stay removed: {sorted(lingering)}"
