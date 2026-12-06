"""Black-box P0 and Muc 2 regression tests for ai-service."""

from __future__ import annotations

from types import SimpleNamespace
from unittest.mock import AsyncMock, MagicMock, patch

from fastapi import HTTPException
from fastapi.testclient import TestClient
import numpy as np
import pytest

from app.config import settings
from app.main import app
from app.schemas import WritingGradeRequest
from app.services import cache_service, grade_service, per_criterion_rag, pronunciation_analysis, pronunciation_band, pronunciation_lexicon
from app.services.fluency_metrics import compute_fluency_metrics


def _gateway_headers(user_id: str = "user-regression-1") -> dict[str, str]:
    secret = settings.gateway_internal_auth_secret or "test-gateway-secret-at-least-32-chars"
    return {
        "X-Authenticated-User-Id": user_id,
        "X-Gateway-Internal-Secret": secret,
    }


def _valid_pronunciation_report() -> dict:
    return {
        "schema_version": "pronunciation-v2",
        "status": "completed",
        "coverage": {"phones": 2, "phones_analyzed": 2},
        "words": [
            {
                "text": "hi",
                "status": "analyzed",
                "phones": [
                    {"index": 0, "ipa": "h", "status": "analyzed", "call": "S"},
                    {"index": 1, "ipa": "aɪ", "status": "analyzed", "call": "C"},
                ],
            }
        ],
        "gaps": [],
        "segments": [{"status": "analyzed", "reason": None}],
    }


def test_heard_phone_is_strictly_none_unless_exp6_verified_flag_enabled(monkeypatch):
    monkeypatch.delenv("ENABLE_VERIFIED_EXP6_HEARD_PHONE", raising=False)
    assert pronunciation_analysis._exp6_heard_phone_enabled() is False
    assert pronunciation_analysis._heard_ipa({"realized_top1": "S"}, "TH") is None

    monkeypatch.setenv("ENABLE_VERIFIED_EXP6_HEARD_PHONE", "false")
    assert pronunciation_analysis._heard_ipa({"realized_top1": "S"}, "TH") is None

    monkeypatch.setenv("ENABLE_VERIFIED_EXP6_HEARD_PHONE", "true")
    assert pronunciation_analysis._heard_ipa({"realized_top1": "S"}, "TH") == pronunciation_analysis.IPA["S"]
    assert pronunciation_analysis._heard_ipa({"realized_top1": "<DEL>"}, "TH") is None
    assert pronunciation_analysis._heard_ipa({"realized_top1": "TH"}, "TH") is None


def test_pronunciation_band_decoupled_returns_none_band_and_diagnostic_summary():
    band, summary = pronunciation_band.grade_pronunciation(_valid_pronunciation_report())
    assert band is None
    assert summary["diagnostic_only"] is True
    assert summary["calibrated_ielts_band"] is None
    assert summary["phones_assessed"] == 2
    assert summary["counts"]["S"] == 1


def test_espeak_word_appends_trailing_newline_to_stdin(monkeypatch):
    pronunciation_lexicon._espeak_word.cache_clear()
    captured = {}

    def _fake_run(cmd, **kwargs):
        captured["cmd"] = cmd
        captured["input"] = kwargs.get("input")
        return SimpleNamespace(stdout="θ ɪ ŋ k\n")

    monkeypatch.setattr(pronunciation_lexicon.subprocess, "run", _fake_run)
    monkeypatch.setattr(pronunciation_lexicon, "ipa_to_arpa", lambda out: ["TH", "IH", "NG", "K"])

    arpa = pronunciation_lexicon._espeak_word("think", "us")
    assert arpa == ["TH", "IH", "NG", "K"]
    assert captured["input"] == "think\n"


def test_delete_speaking_memory_endpoint_deletes_owned_session_and_fails_closed_on_qdrant_error():
    from app.services import speaking_memory_service

    # Unit behavior of delete_speaking_memory
    fake_client = MagicMock()
    fake_client.collection_exists.return_value = True
    fake_client.count.return_value = SimpleNamespace(count=3)

    with patch.object(speaking_memory_service, "get_qdrant_client", return_value=fake_client):
        deleted = speaking_memory_service.delete_speaking_memory("user-1", "sess-1")
    assert deleted == 3
    fake_client.delete.assert_called_once()

    # HTTP endpoint delegates with gateway-authenticated user_id and returns 503 if Qdrant throws
    client = TestClient(app)
    with patch("app.routers.speaking.delete_speaking_memory", return_value=2) as mock_del:
        resp = client.delete("/api/v1/speaking/memory/sess-xyz", headers=_gateway_headers("user-42"))
    assert resp.status_code == 200
    assert resp.json() == {"status": "deleted", "user_id": "user-42", "session_id": "sess-xyz", "deleted_count": 2}
    mock_del.assert_called_once_with("user-42", "sess-xyz")

    with patch("app.routers.speaking.delete_speaking_memory", side_effect=RuntimeError("qdrant down")):
        err = client.delete("/api/v1/speaking/memory/sess-xyz", headers=_gateway_headers("user-42"))
    assert err.status_code == 503


def test_cache_key_hashes_full_1024_dim_vector_without_prefix_collision():
    v1 = [0.01] * 32 + [0.11] * 992
    v2 = [0.01] * 32 + [0.99] * 992
    assert len(v1) == 1024 and len(v2) == 1024

    k1 = cache_service._cache_key("writing:v1", v1, top_k=5, filters={"criterion": "ta"})
    k2 = cache_service._cache_key("writing:v1", v2, top_k=5, filters={"criterion": "ta"})
    assert k1 != k2


@pytest.mark.asyncio
@pytest.mark.parametrize(
    ("word_count", "expected_ta_cap", "expected_ob_cap"),
    [
        (40, 3.0, 4.0),
        (80, 4.5, 5.5),
        (120, 5.5, 6.5),
    ],
)
async def test_writing_task1_word_count_caps_ta_and_overall_band(word_count, expected_ta_cap, expected_ob_cap):
    essay = " ".join(["chart"] * word_count)
    req = WritingGradeRequest(task="Summarize the chart.", answer=essay, task_type="TASK_1", word_count=word_count)

    fake_llm_payload = {
        "ob": 8.0,
        "ta": {"b": 8.0, "c": "Good overview.", "evidence_ids": []},
        "cc": {"b": 8.0, "c": "Cohesive.", "evidence_ids": []},
        "lr": {"b": 8.0, "c": "Varied vocabulary.", "evidence_ids": []},
        "gr": {"b": 8.0, "c": "Accurate grammar.", "evidence_ids": []},
        "s": ["Write at least 150 words."],
        "p": "Sample.",
        "errors": [],
    }

    with (
        patch.object(grade_service, "_estimate_band_with_llm", AsyncMock(return_value=(8.0, {"estimator": "mock"}))),
        patch.object(
            per_criterion_rag,
            "retrieve",
            AsyncMock(return_value={"ta": [], "cc": [], "lr": [], "gr": [], "grammar_rules": []}),
        ),
        patch.object(grade_service.llm_service, "generate", AsyncMock(return_value=fake_llm_payload)),
    ):
        resp = await grade_service.grade_writing(req)

    assert resp.ta.b <= expected_ta_cap
    assert resp.ob <= expected_ob_cap
    assert "Word count penalty" in resp.ta.c


@pytest.mark.asyncio
async def test_writing_grader_fails_closed_503_on_all_zero_bands_and_filters_quote_equals_fix():
    essay = "People often argues that technology makes life easier in modern society."
    req = WritingGradeRequest(task="Discuss.", answer=essay, task_type="TASK_2", word_count=12)

    all_zero_payload = {
        "ob": 0.0,
        "ta": {"b": 0.0, "c": ""},
        "cc": {"b": 0.0, "c": ""},
        "lr": {"b": 0.0, "c": ""},
        "gr": {"b": 0.0, "c": ""},
    }
    with (
        patch.object(grade_service, "_estimate_band_with_llm", AsyncMock(return_value=(5.0, {}))),
        patch.object(
            per_criterion_rag,
            "retrieve",
            AsyncMock(return_value={"ta": [], "cc": [], "lr": [], "gr": [], "grammar_rules": []}),
        ),
        patch.object(grade_service.llm_service, "generate", AsyncMock(return_value=all_zero_payload)),
    ):
        with pytest.raises(HTTPException) as exc:
            await grade_service.grade_writing(req)
    assert exc.value.status_code == 503

    noop_fix_payload = {
        "ob": 6.0,
        "ta": {"b": 6.0, "c": "Fair.", "evidence_ids": []},
        "cc": {"b": 6.0, "c": "Fair.", "evidence_ids": []},
        "lr": {"b": 6.0, "c": "Fair.", "evidence_ids": []},
        "gr": {"b": 5.5, "c": "Needs agreement work.", "evidence_ids": []},
        "s": [],
        "p": "",
        "errors": [
            {"quote": "modern society", "fix": "Modern Society", "reason": "no-op case-only", "category": "grammar"},
            {"quote": "often argues", "fix": "often argue", "reason": "plural agreement", "category": "subject-verb"},
        ],
    }
    with (
        patch.object(grade_service, "_estimate_band_with_llm", AsyncMock(return_value=(6.0, {}))),
        patch.object(
            per_criterion_rag,
            "retrieve",
            AsyncMock(return_value={"ta": [], "cc": [], "lr": [], "gr": [], "grammar_rules": []}),
        ),
        patch.object(grade_service.llm_service, "generate", AsyncMock(return_value=noop_fix_payload)),
    ):
        resp = await grade_service.grade_writing(req)

    assert len(resp.grammar_errors) == 1
    assert resp.grammar_errors[0]["quote"] == "often argues"
    assert resp.grammar_errors[0]["fix"] == "often argue"


def test_compute_fluency_metrics_measures_pauses_filled_pauses_and_mlr():
    sr = 16000
    duration = 4.0
    audio = np.zeros(int(sr * duration), dtype=np.float32)
    t = np.linspace(0, 1, sr, endpoint=False)
    # Speech bursts at [0.0, 1.0] and [1.6, 2.6] (leaving a 0.6s silent pause in between)
    audio[0:sr] = 0.2 * np.sin(2 * np.pi * 220 * t)
    audio[int(1.6 * sr):int(2.6 * sr)] = 0.2 * np.sin(2 * np.pi * 220 * t)

    segments = [
        {
            "start": 0.0,
            "end": 2.6,
            "text": "I um think education matters",
            "words": [
                {"word": "I", "start": 0.0, "end": 0.2},
                {"word": "um", "start": 0.25, "end": 0.45},
                {"word": "think", "start": 0.5, "end": 0.9},
                {"word": "education", "start": 1.6, "end": 2.1},
                {"word": "matters", "start": 2.15, "end": 2.5},
            ],
        }
    ]
    metrics = compute_fluency_metrics(audio, segments, duration, sample_rate=sr)
    assert metrics["word_count"] == 4
    assert metrics["filled_pause_count"] == 1
    assert metrics["filled_pause_density"] == 0.2
    assert metrics["pause_count"] >= 1
    assert metrics["mid_clause_pause_count"] >= 1
    assert metrics["mlr"] > 0
    assert metrics["wpm"] == 60.0
    assert metrics["articulation_rate"] > metrics["wpm"]


@pytest.mark.asyncio
async def test_writing_citation_entailment_strips_unrelated_citations():
    from app.schemas import ReassembledEssay, WritingGradeRequest
    from app.services import grade_service, per_criterion_rag

    req = WritingGradeRequest(
        task="Discuss technology in schools.",
        answer=("Students benefit from digital literacy classes in modern schools. " * 25).strip(),
        word_count=225,
        task_type="TASK_2",
    )
    refs = {
        "ta": [ReassembledEssay(parent_id="ref-ta", text="Clear thesis addressing urban transit funding.", score=0.9, metadata={})],
        "cc": [],
        "lr": [],
        "gr": [],
        "grammar_rules": [],
    }
    llm_payload = {
        "ob": 6.5,
        "ta": {"b": 6.5, "c": "Addresses classrooms well.", "evidence_ids": ["ref-ta"]},
        "cc": {"b": 6.5, "c": "Coherent structure.", "evidence_ids": []},
        "lr": {"b": 6.5, "c": "Good lexis.", "evidence_ids": []},
        "gr": {"b": 6.5, "c": "Varied grammar.", "evidence_ids": []},
        "s": [],
        "p": "",
        "errors": [],
    }
    with (
        patch.object(grade_service, "_estimate_band_with_llm", AsyncMock(return_value=(6.5, {}))),
        patch.object(per_criterion_rag, "retrieve", AsyncMock(return_value=refs)),
        patch.object(grade_service.llm_service, "generate", AsyncMock(return_value=llm_payload)),
    ):
        resp = await grade_service.grade_writing(req)

    crits = {c.name: c for c in resp.envelope.criteria}
    assert crits["task_response"].evidence_ids == []
