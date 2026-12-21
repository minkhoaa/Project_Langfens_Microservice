"""Offline speech boundaries: text edits are not phoneme diagnoses; failures have no score."""

from unittest.mock import Mock
import sys

from fastapi import FastAPI
from fastapi.testclient import TestClient
import pytest

from app.services.speech_eval_service import compare_text, compute_score
from app.routers import speech_eval


@pytest.mark.parametrize(("heard", "target", "expected"), [
    ("hello world", "hello world", []),
    ("hello", "hello world", [("world", "missing")]),
    ("hello earth", "hello world", [("earth", "incorrect")]),
    ("Hello, World!", "hello world", []),
    ("", "hello world", [("hello", "missing"), ("world", "missing")]),
    ("hello world today", "hello world", [("today", "incorrect")]),
    ("we read books now", "we read read books", [("read", "missing"), ("now", "incorrect")]),
])
def test_text_alignment(heard, target, expected):
    assert [(e.word, e.type) for e in compare_text(heard, target)] == expected


def test_no_target_has_no_text_errors():
    assert compare_text("anything", "") is None


def scorer(monkeypatch, *, result=None, error=None):
    module = Mock()
    module.evaluate_acoustic_pronunciation = Mock(return_value=result, side_effect=error)
    monkeypatch.setitem(sys.modules, "app.services.pronunciation_scorer", module)
    return module.evaluate_acoustic_pronunciation


def test_acoustic_failure_never_becomes_one_or_a_text_only_score(monkeypatch):
    scorer(monkeypatch, error=RuntimeError("model missing"))
    assert compute_score(b"wav", "hello world", "hello world", []) is None
    assert compute_score(b"wav", "hello world", force_acoustic=True) is None


def test_text_differences_do_not_change_the_global_acoustic_estimate(monkeypatch):
    fn = scorer(monkeypatch, result={"overall": .62})
    assert compute_score(b"wav", "hello", "hello world", compare_text("hello", "hello world")) == .62
    fn.assert_called_once_with(b"wav")


def test_free_speech_legacy_evaluator_does_not_invent_a_score(monkeypatch):
    fn = scorer(monkeypatch, result={"overall": .62})
    assert compute_score(b"wav", "hello") is None
    fn.assert_not_called()


def test_nonfinite_model_result_is_unavailable(monkeypatch):
    scorer(monkeypatch, result={"overall": float("nan")})
    assert compute_score(b"wav", "hello", "hello") is None


@pytest.fixture
def client(monkeypatch):
    monkeypatch.setattr(speech_eval, "transcribe_audio", lambda _: "hello world today")
    monkeypatch.setattr(speech_eval, "compute_score", lambda *_: None)
    app = FastAPI()
    app.include_router(speech_eval.router, prefix="/api")
    return TestClient(app)


def test_empty_file_is_rejected(client):
    assert client.post("/api/v1/speech/evaluate", files={"audio": ("test.wav", b"", "audio/wav")}).status_code == 422


def test_text_differences_are_explicitly_not_acoustic_errors(client):
    response = client.post("/api/v1/speech/evaluate", files={"audio": ("test.wav", b"wav", "audio/wav")},
                           data={"target": "hello world"})
    assert response.status_code == 200
    result = response.json()
    assert result["score"] is None
    assert result["error_source"] == "asr_text_alignment"
    assert result["errors"] == [{"word": "today", "type": "incorrect", "source": "asr_text_alignment"}]


def test_missing_audio_or_language_criteria_cannot_create_a_roleplay_band():
    from app.routers.speaking import _compute_heuristics
    from app.schemas import RoleplayLLMOutput
    text_only = RoleplayLLMOutput(agent_reply="Hello", fluency_score=.8, grammar_score=.8, lexical_score=.8, content_score=.8)
    pronunciation, mode, band, _ = _compute_heuristics(text_only)
    assert (pronunciation, mode, band) == (None, "none", None)
    _, mode, band, _ = _compute_heuristics(RoleplayLLMOutput(agent_reply="Fallback reply"), acoustic_score=.8)
    assert mode == "acoustic" and band is None


@pytest.mark.asyncio
@pytest.mark.parametrize("model_result", [{}, {"ob": 6, "fc": {"b": 6, "c": "test"}}])
async def test_missing_grading_criteria_cannot_fall_back_to_band_six(monkeypatch, model_result):
    from fastapi import HTTPException
    from app.schemas import SpeakingGradeRequest
    from app.services import speaking_grade_service
    from unittest.mock import AsyncMock
    monkeypatch.setattr(speaking_grade_service.settings, "use_local_lora", True)
    monkeypatch.setattr(speaking_grade_service.qwen_service, "qwen_generate", AsyncMock(return_value=model_result))
    report = {
        "schema_version": "pronunciation-v2", "status": "completed",
        "coverage": {"phones": 1, "phones_analyzed": 1},
        "words": [{"text": "read", "status": "analyzed", "phones": [
            {"index": 0, "status": "analyzed", "call": "C", "ipa": "r"},
        ]}], "gaps": [],
    }
    request = SpeakingGradeRequest(task="Describe a book.", transcript="I read a book about animals.",
                                   word_count=7, pronunciation_analysis=report)
    with pytest.raises(HTTPException) as exc:
        await speaking_grade_service.grade_speaking(request)
    assert exc.value.status_code == 502


def test_no_target_has_no_missing_word_claims(client):
    response = client.post("/api/v1/speech/evaluate", files={"audio": ("test.wav", b"wav", "audio/wav")})
    assert response.status_code == 200
    assert response.json()["errors"] is None
    assert response.json()["score"] is None
