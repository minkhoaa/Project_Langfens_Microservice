from app.services.grade_service import _estimate_band_from_word_count


def test_estimate_band_very_short():
    assert _estimate_band_from_word_count(100) == 4.5


def test_estimate_band_below_minimum():
    assert _estimate_band_from_word_count(200) == 5.5


def test_estimate_band_standard():
    assert _estimate_band_from_word_count(280) == 6.0


def test_estimate_band_long():
    assert _estimate_band_from_word_count(400) == 7.0


def test_estimate_band_boundary_250():
    assert _estimate_band_from_word_count(250) == 6.0


def test_estimate_band_boundary_350():
    assert _estimate_band_from_word_count(350) == 7.0


import pytest
from unittest.mock import AsyncMock, patch
from fastapi import HTTPException
from app.schemas import WritingGradeRequest
from app.services import grade_service


@pytest.mark.asyncio
async def test_grade_writing_rejects_text_fallback_instead_of_scoring_zero():
    req = WritingGradeRequest(
        task="Discuss the advantages and disadvantages of urban public transit.",
        answer="Public transport plays a vital role in reducing traffic congestion and emissions in modern cities. " * 4,
        word_count=60,
        task_type="TASK_2",
    )
    with patch("app.services.grade_service._estimate_band_with_llm", new_callable=AsyncMock, return_value=(6.5, {})), \
         patch("app.services.per_criterion_rag.retrieve", new_callable=AsyncMock, return_value={"ta": [], "cc": [], "lr": [], "gr": [], "grammar_rules": []}), \
         patch("app.services.grade_service.llm_service.generate", new_callable=AsyncMock, return_value={"text": "unparseable", "provider": "groq"}):
        with pytest.raises(HTTPException) as exc:
            await grade_service.grade_writing(req)
    assert exc.value.status_code == 503


@pytest.mark.asyncio
async def test_grade_writing_clamps_out_of_range_bands_to_zero_nine():
    req = WritingGradeRequest(
        task="Discuss the advantages and disadvantages of urban public transit.",
        answer="Public transport plays a vital role in reducing traffic congestion and emissions in modern cities. " * 20,
        word_count=260,
        task_type="TASK_2",
    )
    llm_result = {
        "ob": 9.5,
        "ta": {"b": 9.5, "c": "strong"},
        "cc": {"b": -1.0, "c": "weak"},
        "lr": {"b": 8.5, "c": "good"},
        "gr": {"b": 9.0, "c": "solid"},
        "s": ["Keep refining cohesion."],
        "p": "Improved paragraph.",
    }
    with patch("app.services.grade_service._estimate_band_with_llm", new_callable=AsyncMock, return_value=(8.5, {})), \
         patch("app.services.per_criterion_rag.retrieve", new_callable=AsyncMock, return_value={"ta": [], "cc": [], "lr": [], "gr": [], "grammar_rules": []}), \
         patch("app.services.grade_service.llm_service.generate", new_callable=AsyncMock, return_value=llm_result):
        resp = await grade_service.grade_writing(req)
    assert resp.ta.b == 9.0
    assert resp.cc.b == 0.0
    assert resp.ob == 6.5  # (9.0 + 0.0 + 8.5 + 9.0) / 4 = 6.625 -> 6.5
    assert resp.raw_llm_json == ""
    assert resp.envelope is not None
    assert resp.envelope.raw_llm_json == ""
