"""Pure H2a Phase 2 prompt and response contract for future benchmark runs.

Extracted from the historical runner's prompt without provider/runtime logic.
No network, file writes, model execution or historical artifact modification.
"""
from __future__ import annotations

import json

DIMS = ("correctness", "grounding_or_rule_validity", "clarity_naturalness",
        "distractor_quality", "difficulty_ielts_alignment")
FATAL = ("WRONG_KEY", "MULTI_VALID_KEY", "UNGROUNDED_OR_HALLUCINATED",
         "UNANSWERABLE_OR_AMBIGUOUS")
CHOICE = {"MULTIPLE_CHOICE_SINGLE", "MULTIPLE_CHOICE"}


def build_phase2_prompt(exam_id: str, domain: str, p1_rows: list[dict], exam_p1_md: str, exam_p2_md: str) -> str:
    p1_summary = json.dumps(
        [
            {
                "question_id": r["question_id"],
                "item_type": r["item_type"],
                "locked_phase1_answer": r["expert_answer"],
                "unanswerable_flag": r["unanswerable_flag"],
                "phase1_notes": r["phase1_notes"],
            }
            for r in p1_rows
        ],
        ensure_ascii=False,
        indent=2,
    )
    return f"""You are an independent, strict IELTS psychometric auditor performing PHASE 2 (KEY & EVIDENCE AUDIT) of H2a-Strict.
You previously solved {exam_id} blindly in Phase 1 (your locked answers are shown below and CANNOT be changed). Now audit every item rigorously against the official keys, evidence quotes, and explanations in Phase 2.

EXAM ID: {exam_id}
DOMAIN: {domain}

RUBRIC (5 dimensions, integer 1 to 5; 3 = minimum usable as-is):
- correctness: 1=wrong/no valid key, 2=major fix needed, 3=main key right/minor gap, 4=accurate with tiny polish, 5=fully accurate & eliminates valid rivals.
- grounding_or_rule_validity: 1=fabricated/contradicts passage or wrong rule, 2=missing critical reasoning/overbroad rule, 3=enough evidence but thin explanation, 4=accurate verifiable evidence/rule, 5=exact evidence + explains scope/exceptions.
- clarity_naturalness: 1=unintelligible, 2=ambiguous/awkward, 3=consistently understood though slightly stiff, 4=clear & natural, 5=concise, natural, precise instructions.
- distractor_quality: ONLY for MULTIPLE_CHOICE_SINGLE / MULTIPLE_CHOICE (1..5); MUST be "NA" for all other item types (including TRUE_FALSE_NOT_GIVEN).
- difficulty_ielts_alignment: 1=off-target, 2=clearly miscalibrated/trick-based, 3=usable at target CEFR though mechanical, 4=well-aligned to IELTS & CEFR, 5=authentic IELTS challenge without external trivia.

4 FATAL FLAW FLAGS ("0" or "1", independent of each other, be STRICT & FAIR — do NOT rubber-stamp!):
- WRONG_KEY: Published key selects wrong answer, accepts invalid answer, violates core instruction (e.g. word limit or non-verbatim completion), or fails to accept a mandatory valid form.
- MULTI_VALID_KEY: Two or more substantively different choices/answers genuinely satisfy the prompt without a distinguishing criterion.
- UNGROUNDED_OR_HALLUCINATED: Key or explanation relies on fabricated evidence, misrepresents passage, or applies an invalid grammar rule. (NOTE: valid NOT GIVEN answers do not require a quote proving non-existence.)
- UNANSWERABLE_OR_AMBIGUOUS: No valid answer, missing required data, contradictory instructions, or reasonable alternative interpretation changes the answer.

PASS/FAIL RULES:
- `key_match`: "1" if your locked Phase 1 answer matches the published key / accepted valid equivalent (MUST be "0" if `unanswerable_flag=="1"`).
- `overall_item_pass`: "1" iff ALL 4 fatal flags == "0" AND ALL applicable dimension scores >= 3; otherwise "0".
- `notes`: concise concrete justification (MANDATORY whenever `overall_item_pass=="0"` OR `key_match=="0"` OR `unanswerable_flag != UNANSWERABLE_OR_AMBIGUOUS`).
- `overall_exam_pass`: "1" iff ALL items have `overall_item_pass=="1"` AND the whole exam is publishable as an IELTS practice test; otherwise "0" with concrete `exam_notes`.

YOUR LOCKED PHASE 1 ANSWERS:
{p1_summary}

--- PHASE 1 EXAM TEXT ---
{exam_p1_md}
--- PHASE 2 KEYS, EVIDENCE & EXPLANATIONS ---
{exam_p2_md}

OUTPUT FORMAT: Return ONLY a single valid JSON object (no extra text):
{{
  "exam_id": "{exam_id}",
  "items": [
    {{
      "question_id": "Q01",
      "key_match": "1",
      "correctness": 4,
      "grounding_or_rule_validity": 4,
      "clarity_naturalness": 4,
      "distractor_quality": "NA",
      "difficulty_ielts_alignment": 4,
      "WRONG_KEY": "0",
      "MULTI_VALID_KEY": "0",
      "UNGROUNDED_OR_HALLUCINATED": "0",
      "UNANSWERABLE_OR_AMBIGUOUS": "0",
      "overall_item_pass": "1",
      "notes": ""
    }}
  ],
  "overall_exam_pass": "0",
  "exam_notes": "Concise overall audit note."
}}
"""

def validate_phase2_response(payload: dict, exam_id: str, p1_rows: list[dict]) -> None:
    """Require a complete consistent raw response before storing a new receipt.

    This validates representation, not correctness or semantic judge quality.
    No defaults, rounding, coercion or imputation are applied to absent fields.
    """
    if not isinstance(payload, dict) or payload.get("exam_id") != exam_id:
        raise ValueError("Phase 2 exam_id mismatch")
    rows = payload.get("items")
    expected = {row["question_id"]: row for row in p1_rows}
    if len(expected) != len(p1_rows):
        raise ValueError("Duplicate Phase 1 question IDs")
    if not isinstance(rows, list) or len(rows) != len(expected):
        raise ValueError("Phase 2 item count mismatch")
    seen = set()
    for item in rows:
        if not isinstance(item, dict):
            raise ValueError("Phase 2 item must be an object")
        qid = item.get("question_id")
        if not isinstance(qid, str) or qid not in expected or qid in seen:
            raise ValueError("Unknown or duplicate Phase 2 question ID")
        seen.add(qid)
        row = expected[qid]
        ratings = []
        for dim in DIMS:
            score = item.get(dim)
            if dim == "distractor_quality" and row["item_type"] not in CHOICE:
                if score != "NA":
                    raise ValueError(f"{qid}: distractor_quality must be NA")
            elif type(score) is not int or not 1 <= score <= 5:
                raise ValueError(f"{qid}: missing or invalid {dim}")
            else:
                ratings.append(score)
        for flag in ("key_match", *FATAL, "overall_item_pass"):
            if item.get(flag) not in ("0", "1"):
                raise ValueError(f"{qid}: missing or invalid {flag}")
        derived = "1" if all(item[f] == "0" for f in FATAL) and min(ratings) >= 3 else "0"
        if item["overall_item_pass"] != derived:
            raise ValueError(f"{qid}: overall_item_pass disagrees with ratings/fatal flags")
        if row["unanswerable_flag"] == "1" and item["key_match"] != "0":
            raise ValueError(f"{qid}: unanswerable response cannot match key")
        notes = item.get("notes")
        mandatory_note = (derived == "0" or item["key_match"] == "0" or
                          row["unanswerable_flag"] != item["UNANSWERABLE_OR_AMBIGUOUS"])
        if not isinstance(notes, str) or (mandatory_note and not notes.strip()):
            raise ValueError(f"{qid}: missing audit notes")
    passing = payload.get("overall_exam_pass")
    notes = payload.get("exam_notes")
    if passing not in ("0", "1") or (passing == "1" and any(row["overall_item_pass"] != "1" for row in rows)):
        raise ValueError("Phase 2 overall_exam_pass disagreement")
    if not isinstance(notes, str) or (passing == "0" and not notes.strip()):
        raise ValueError("Phase 2 missing exam_notes")
