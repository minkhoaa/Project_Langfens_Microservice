from unittest.mock import AsyncMock

import pytest
from fastapi import HTTPException
from fastapi.testclient import TestClient

from app.main import app
from app.schemas import SpeakingGradeRequest
from app.services import speaking_grade_service
from app.services.pronunciation_band import grade_pronunciation


def report_with_calls(calls, status="completed"):
    words = [
        {"text": "think", "status": "analyzed", "phones": [
            {"index": i, "status": "analyzed", "ipa": "θ", "call": call}
        ]} for i, call in enumerate(calls)
    ]
    return {
        "schema_version": "pronunciation-v2", "status": status,
        "coverage": {"phones": len(words), "phones_analyzed": len(words)},
        "words": words, "gaps": [], "segments": [],
    }


def test_completed_weighted_substitution_omission_and_insertion():
    report = report_with_calls("SOCCCCCC")
    report["gaps"] = [{"index": 2, "status": "analyzed", "call": "I"}]
    band, summary = grade_pronunciation(report)
    assert band is None
    assert summary["diagnostic_only"] is True
    assert summary["calibrated_ielts_band"] is None
    assert summary["weighted_error_rate"] == .375
    assert summary["counts"] == {"S": 1, "O": 1, "I": 1}
    assert {example["word"] for example in summary["examples"]} == {"think"}
    assert summary["status"] == "completed"


def test_uncalibrated_weighted_per_never_maps_to_ielts_band():
    clean = report_with_calls("C" * 100, "completed")
    band, summary = grade_pronunciation(clean)
    assert band is None
    assert summary["calibrated_ielts_band"] is None
    assert summary["weighted_error_rate"] == 0.0
    one_err = report_with_calls("S" + "C" * 199, "completed")
    assert grade_pronunciation(one_err)[0] is None
    assert grade_pronunciation(report_with_calls("S" * 8 + "C" * 392))[0] is None


def test_partial_excludes_uncertain_words_phones_gaps_and_returns_coverage_notes():
    report = report_with_calls("CSOICCCC", "partial")
    report["words"][1]["status"] = "uncertain"
    report["words"][2]["phones"][0]["status"] = "uncertain"
    report["words"][3]["status"] = "unassessed"
    report["words"][3]["source"] = "espeak_oov"
    report["coverage"]["phones_analyzed"] = 6
    report["gaps"] = [
        {"index": 1, "status": "analyzed", "call": "I"},
        {"index": 6, "status": "uncertain", "call": "I"},
    ]
    report["segments"] = [{"reason": reason} for reason in ("asr_segment_too_long", "asr_uncertain")]
    report["untranscribed_regions"] = [{"reason": "no_asr_text"}]
    band, summary = grade_pronunciation(report)
    assert band is None
    assert summary["calibrated_ielts_band"] is None
    assert summary["phones_assessed"] == 5
    assert summary["status"] == "partial"
    assert summary["coverage_notes"] == [
        "asr_segment_too_long", "asr_uncertain", "out_of_vocabulary", "regions_without_asr_text",
    ]
    assert summary["examples"] == []


@pytest.mark.parametrize("report, expected", [
    (None, 422),
    (report_with_calls("", "partial"), 422),
    (report_with_calls("C", "failed"), 422),
    ({**report_with_calls("C", "failed"), "segments": [{"reason": "alignment_or_inference_failed"}]}, 503),
])
def test_no_grade_without_analysis(report, expected):
    with pytest.raises(HTTPException) as error:
        grade_pronunciation(report)
    assert error.value.status_code == expected


def test_coverage_threshold_uses_eligible_targets():
    report = report_with_calls("CCCC", "partial")
    for word in report["words"][1:]:
        word["status"] = "uncertain"
    assert grade_pronunciation(report)[1]["phones_assessed"] == 1
    report["words"].append({"text": "test", "status": "unassessed", "phones": [
        {"index": 4, "status": "unassessed", "ipa": "t", "call": None},
    ]})
    report["coverage"]["phones"] = 5
    with pytest.raises(HTTPException) as error:
        grade_pronunciation(report)
    assert error.value.status_code == 422


@pytest.mark.asyncio
async def test_groq_default_does_not_overwrite_pronunciation_with_ens3_band(monkeypatch):
    report = report_with_calls("SOCC")
    model_result = {
        "ob": 9, "fc": {"b": 6.5, "c": "Fluent"}, "lr": {"b": 7, "c": "Good vocabulary"},
        "gr": {"b": 7.5, "c": "Varied grammar"}, "pr": {"b": 8, "c": "Practise /θ/ in think."},
    }
    groq = AsyncMock(return_value=model_result)
    local = AsyncMock()
    monkeypatch.setattr(speaking_grade_service.settings, "use_local_lora", False)
    monkeypatch.setattr(speaking_grade_service.llm_service, "generate", groq)
    monkeypatch.setattr(speaking_grade_service.qwen_service, "qwen_generate", local)
    request = SpeakingGradeRequest(task="Talk about reading.", transcript="I think about books.", word_count=4,
                                   pronunciation_analysis=report)

    response = await speaking_grade_service.grade_speaking(request)

    local.assert_not_awaited()
    assert response.model_provider == "groq"
    assert response.pr.b == 8.0
    assert response.ob == 7.5  # (6.5 + 7.0 + 7.5 + 8.0) / 4 = 7.25 -> 7.5
    assert response.pr.c == model_result["pr"]["c"]
    assert response.raw_llm_json == ""
    evidence = groq.await_args.args[1]["prompt"]
    assert '"calibrated_ielts_band": null' in evidence
    assert '"word": "think"' in evidence
    assert "θ" in evidence


def test_http_grader_requires_internal_key_and_analysis(monkeypatch):
    monkeypatch.setenv("PRONUNCIATION_INTERNAL_KEY", "x" * 32)
    client = TestClient(app)
    json = {"task": "Talk about reading.", "transcript": "I read.", "word_count": 2}
    assert client.post("/api/v1/speaking/grade", json=json).status_code == 401
    response = client.post("/api/v1/speaking/grade", json=json, headers={"X-Pronunciation-Key": "x" * 32})
    assert response.status_code == 422
    assert "coverage" in response.json()["detail"]
