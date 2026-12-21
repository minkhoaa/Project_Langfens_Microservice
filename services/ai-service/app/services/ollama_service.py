"""
ollama_service.py
=================
Legacy module retained for backwards-compatible imports.
Speaking roleplay generation now routes through Groq (`roleplay_chat_service.generate_agent_reply`);
Ollama is used only for BGE-M3 embeddings (`embedding_service.py`).
"""

from __future__ import annotations

import logging
from typing import TYPE_CHECKING

from app.schemas import RoleplayLLMOutput

if TYPE_CHECKING:
    from app.schemas import RoleplayScenario, WordErrorItem

logger = logging.getLogger(__name__)


async def generate_roleplay_reply(
    utterance: str,
    errors: list["WordErrorItem"] | None,
    score: float | None,
    scenario: "RoleplayScenario",
    history: list[dict],
    memory_context: str = "",
) -> RoleplayLLMOutput:
    """Delegate roleplay generation to the Groq-backed roleplay_chat_service."""
    from app.services.roleplay_chat_service import generate_agent_reply

    return await generate_agent_reply(
        scenario=scenario,
        turns=history,
        user_utterance=utterance,
        errors=errors,
        score=score,
        memory_context=memory_context,
        route="/api/v1/speaking/roleplay/turn-with-speech",
    )
