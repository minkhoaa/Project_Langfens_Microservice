"""Regression tests for Worker 3: AI Tutor accuracy prompt & Grammar Explainer RAG/category/prompt fixes."""

from __future__ import annotations

from unittest.mock import AsyncMock, patch

import pytest

from app.prompts.assistant_prompt import build_assistant_messages
from app.prompts.grammar_explain import GRAMMAR_BATCH_EXPLAIN_PROMPT, GRAMMAR_EXPLAIN_PROMPT
from app.schemas import GrammarExplainRequest, SearchResult
from app.services import grammar_service


def test_assistant_prompt_enforces_rule_alignment_and_four_speaking_criteria():
    msgs, _ = build_assistant_messages(
        mode="tutor",
        user_message="How is IELTS Speaking scored, and when do I use myself vs me?",
        l1_history=[],
        rag_context="[gram-pron-06] Use 'myself' when referring back to the clause subject.",
    )
    sys_prompt = msgs[0]["content"]
    assert "strictly align your advice" in sys_prompt
    assert "NEVER give contradictory grammar advice" in sys_prompt
    assert "EXACTLY 4 official assessment criteria" in sys_prompt
    assert "Fluency & Coherence" in sys_prompt
    assert "Pronunciation" in sys_prompt
    assert "NEVER invent a 5th criterion" in sys_prompt


@pytest.mark.parametrize(
    ("error_text", "context", "correct_form", "expected_cat"),
    [
        (
            "Despite he was tired",
            "Despite he was tired, he finished his homework yesterday.",
            "Although he was tired",
            "preposition",
        ),
        (
            "In spite of she studied hard",
            "In spite of she studied hard last week, she failed.",
            "Even though she studied hard",
            "preposition",
        ),
        (
            "Because of it rained",
            "Because of it rained yesterday, we stayed indoors.",
            "Because it rained",
            "preposition",
        ),
        (
            "Although he was tired, but",
            "Although he was tired, but he finished the report.",
            "Although he was tired,",
            "word-order",
        ),
        (
            "He go to school yesterday.",
            "He go to school yesterday.",
            "He went to school yesterday.",
            "tense",
        ),
    ],
)
def test_infer_grammar_analysis_uses_changed_tokens_not_unchanged_verbs_or_pronouns(
    error_text: str, context: str, correct_form: str, expected_cat: str,
):
    category, hint, _ = grammar_service._infer_grammar_analysis(error_text, context, correct_form)
    assert category == expected_cat
    assert hint


@pytest.mark.asyncio
async def test_explain_single_despite_clause_filters_unrelated_rag_and_prevents_tense_tag():
    req = GrammarExplainRequest(
        error_text="Despite he was tired",
        context="Despite he was tired, he finished his homework yesterday.",
        correct_form="Although he was tired",
    )
    unrelated_hits = [
        SearchResult(
            id="gram-tense-03",
            text="Rule: Use 'had' plus a past participle for an earlier past event.",
            score=0.52,
            metadata={"category": "tense", "topic": "past-perfect"},
        ),
        SearchResult(
            id="gram-pron-01",
            text="Rule: Use subject forms such as 'she' and 'they' as clause subjects.",
            score=0.49,
            metadata={"category": "pronoun", "topic": "pronoun-case"},
        ),
        SearchResult(
            id="gram-prep-01",
            text="Rule: Use 'on' after 'depend' or 'rely' to introduce the condition.",
            score=0.46,
            metadata={"category": "preposition", "topic": "dependent-preposition"},
        ),
    ]
    # Simulate an LLM erroneously returning category="tense"
    llm_reply = {
        "explanation": "'Despite' is a preposition and cannot precede a full clause; use 'although'.",
        "rule_description": "Preposition vs Subordinating Conjunction",
        "correct_form": "Although he was tired",
        "examples": ["Although he was tired, he completed the assignment."],
        "category": "tense",
    }

    with patch.object(
        grammar_service.search_service, "search", new_callable=AsyncMock, return_value=unrelated_hits,
    ) as mock_search, patch.object(
        grammar_service.llm_service, "generate", new_callable=AsyncMock, return_value=llm_reply,
    ) as mock_generate:
        result = await grammar_service.explain_single(req)

    # Query targets the changed tokens and category instead of polluting with past-perfect/pronoun
    query = mock_search.await_args.kwargs["query"]
    assert "Category: preposition" in query
    assert "Change: despite -> although" in query
    assert "Error: Despite he was tired" in query
    assert "Correction: Although he was tired" in query
    assert "pronoun" not in query.lower()

    # Unrelated Past Perfect / Pronoun / depend-on chunks are filtered out
    assert result.citations == []
    assert result.evidence_status == "insufficient_evidence"
    assert "past participle" not in mock_generate.await_args.kwargs["variables"]["relevant_rules"]

    # Misclassified LLM category "tense" is reconciled to "preposition"
    assert result.category == "preposition"


@pytest.mark.asyncio
async def test_explain_batch_reconciles_concession_category_away_from_tense():
    reqs = [
        GrammarExplainRequest(
            edit_id="e-1",
            error_text="Despite he was tired",
            context="Despite he was tired, he finished the task.",
            correct_form="Although he was tired",
        ),
        GrammarExplainRequest(
            edit_id="e-2",
            error_text="an uniform",
            context="The school requires an uniform.",
            correct_form="a uniform",
        ),
    ]
    bulk_reply = {
        "items": [
            {
                "edit_id": "e-1",
                "explanation": "Use 'although' before a subject + verb clause.",
                "rule_description": "Despite vs Although",
                "correct_form": "Although he was tired",
                "examples": ["Although it rained, they continued."],
                "category": "tense",
            },
            {
                "edit_id": "e-2",
                "explanation": "Use 'a' before the consonant /j/ sound in 'uniform'.",
                "rule_description": "A vs An",
                "correct_form": "a uniform",
                "examples": ["She bought a university guide."],
                "category": "article",
            },
        ]
    }
    with patch.object(
        grammar_service.search_service, "search", new_callable=AsyncMock, return_value=[],
    ), patch.object(
        grammar_service.llm_service, "generate", new_callable=AsyncMock, return_value=bulk_reply,
    ):
        batch = await grammar_service.explain_batch(reqs)

    assert batch.items[0].result is not None
    assert batch.items[0].result.category == "preposition"
    assert batch.items[1].result is not None
    assert batch.items[1].result.category == "article"


def test_grammar_explain_prompts_forbid_hallucinating_unchanged_verb_fixes():
    for prompt in (GRAMMAR_EXPLAIN_PROMPT, GRAMMAR_BATCH_EXPLAIN_PROMPT):
        assert "token by token" in prompt
        assert "was tired" in prompt
        assert "NEVER" in prompt
        assert "preposition" in prompt
