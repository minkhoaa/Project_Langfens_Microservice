"""Map the assessed portions of a pronunciation-v2 report to a Speaking band."""

from collections import Counter
from math import floor

from fastapi import HTTPException

MIN_PHONE_COVERAGE = 0.25
ERROR_WEIGHTS = {"S": 1.0, "O": 1.25, "I": 0.75}
# Strict piecewise-linear weighted-PER -> IELTS band curve (~4 phones/word means 10% PER affects ~1 in 3 words).
BAND_ANCHORS = (
    (0.00, 9.0),
    (0.01, 8.0),
    (0.02, 7.5),
    (0.04, 7.0),
    (0.07, 6.5),
    (0.11, 6.0),
    (0.18, 5.5),
    (0.25, 5.0),
    (0.38, 4.0),
    (0.55, 3.0),
    (0.75, 2.0),
    (1.00, 1.0),
    (1.25, 0.0),
)


def round_half_band(value: float) -> float:
    return floor(2 * value + 0.5) / 2


def _rate_to_band(rate: float, *, has_errors: bool, partial: bool) -> float:
    raw = 0.0
    if rate <= BAND_ANCHORS[0][0]:
        raw = BAND_ANCHORS[0][1]
    else:
        for (r0, b0), (r1, b1) in zip(BAND_ANCHORS, BAND_ANCHORS[1:]):
            if rate <= r1:
                raw = b0 + (b1 - b0) * ((rate - r0) / (r1 - r0))
                break
    band = round_half_band(raw)
    if (has_errors or partial) and band > 8.5:
        return 8.5
    return band


def grade_pronunciation(report: dict | None) -> tuple[float, dict]:
    insufficient = "Insufficient analyzed speech or phoneme coverage for pronunciation grading."
    if not report or report.get("schema_version") != "pronunciation-v2":
        raise HTTPException(422, insufficient)
    if report.get("status") == "failed":
        if any(s.get("reason") == "alignment_or_inference_failed" for s in report.get("segments", [])):
            raise HTTPException(503, "Pronunciation analysis failed.")
        raise HTTPException(422, insufficient)
    if report.get("status") not in ("completed", "partial"):
        raise HTTPException(422, insufficient)

    try:
        coverage = report["coverage"]
        phones, worker_assessed = coverage["phones"], coverage["phones_analyzed"]
        if type(phones) is not int or type(worker_assessed) is not int or not 0 < worker_assessed <= phones:
            raise ValueError("Missing phoneme coverage")
        all_targets = [p for word in report["words"] for p in word["phones"]]
        targets = [(word["text"], p) for word in report["words"] if word["status"] == "analyzed"
                   for p in word["phones"] if p["status"] == "analyzed"]
        if len(all_targets) != phones or len(targets) > worker_assessed or len(targets) / phones < MIN_PHONE_COVERAGE:
            raise ValueError("Insufficient phoneme coverage")
        by_index = {p["index"]: (word, p) for word, p in targets}
        if len(by_index) != len(targets):
            raise ValueError("Duplicate phoneme index")
        errors = Counter()
        examples = Counter()
        for word, phone in targets:
            call = phone["call"]
            if call not in ("C", "S", "O"):
                raise ValueError("Invalid target call")
            if call != "C":
                errors[call] += 1
                examples[call, word, phone["ipa"]] += 1
        for gap in report["gaps"]:
            if gap["status"] != "analyzed" or gap["call"] != "I":
                continue
            index = gap["index"]
            anchors = [i for i in (index - 1, index) if 0 <= i < phones]
            if anchors and all(i in by_index for i in anchors):
                word, phone = by_index[anchors[-1]]
                errors["I"] += 1
                examples["I", word, phone["ipa"]] += 1
        reasons = {s["reason"] for s in report.get("segments", []) if s.get("reason")}
        if any(word.get("source") in ("espeak_oov", "unsupported") for word in report["words"]):
            reasons.add("out_of_vocabulary")
        if report.get("untranscribed_regions"):
            reasons.add("regions_without_asr_text")
    except (AttributeError, KeyError, TypeError, ValueError) as exc:
        raise HTTPException(422, insufficient) from exc

    rate = sum(errors[call] * weight for call, weight in ERROR_WEIGHTS.items()) / len(targets)
    status = "partial" if len(targets) < phones or reasons else report["status"]
    band = _rate_to_band(rate, has_errors=bool(errors), partial=status != "completed")
    summary = {
        "status": status,
        "phones_assessed": len(targets),
        "phones_total": phones,
        "coverage_notes": sorted(reasons),
        "weighted_error_rate": round(rate, 4),
        "counts": {call: errors[call] for call in ERROR_WEIGHTS},
        "examples": [
            {"call": call, "word": word, "target_or_adjacent_ipa": ipa, "count": count}
            for (call, word, ipa), count in examples.most_common(8)
        ],
    }
    return band, summary
