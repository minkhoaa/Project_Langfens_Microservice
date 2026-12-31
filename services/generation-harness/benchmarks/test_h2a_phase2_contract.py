"""Offline regression: no provider calls, no historical results edited."""
import copy
import json
import unittest

from h2a_phase2_contract import build_phase2_prompt, validate_phase2_response


class Phase2ContractTests(unittest.TestCase):
    def setUp(self):
        self.p1 = [{"question_id":"Q01", "item_type":"SHORT_ANSWER",
                    "expert_answer":"fixture", "unanswerable_flag":"0", "phase1_notes":""}]
        self.prompt = build_phase2_prompt("EX-R01", "reading", self.p1, "synthetic passage", "synthetic key")
        example = self.prompt.split("OUTPUT FORMAT: Return ONLY a single valid JSON object (no extra text):")[1].strip()
        self.data = json.loads(example)

    def test_prompt_sample_matches_required_field_and_contract(self):
        self.assertEqual(self.data["items"][0]["overall_item_pass"], "1")
        validate_phase2_response(self.data, "EX-R01", self.p1)
        print("X04 corrected Phase 2 JSON example contains overall_item_pass and validates")

    def test_missing_pass_is_rejected(self):
        del self.data["items"][0]["overall_item_pass"]
        with self.assertRaisesRegex(ValueError, "overall_item_pass"):
            validate_phase2_response(self.data, "EX-R01", self.p1)
        print("X04 new missing flag rejected (no silent default)")

    def test_inconsistent_flag_is_rejected(self):
        self.data["items"][0]["overall_item_pass"] = "0"
        with self.assertRaisesRegex(ValueError, "disagrees"):
            validate_phase2_response(self.data, "EX-R01", self.p1)

    def test_valid_failed_item_accepted(self):
        self.data["items"][0].update(WRONG_KEY="1", overall_item_pass="0", notes="Wrong key fixture")
        validate_phase2_response(self.data, "EX-R01", self.p1)

    def test_missing_dimension_is_rejected(self):
        del self.data["items"][0]["correctness"]
        with self.assertRaisesRegex(ValueError, "correctness"):
            validate_phase2_response(self.data, "EX-R01", self.p1)

    def test_choice_requires_applicable_numeric_score(self):
        rows = copy.deepcopy(self.p1)
        rows[0]["item_type"] = "MULTIPLE_CHOICE"
        with self.assertRaisesRegex(ValueError, "distractor_quality"):
            validate_phase2_response(self.data, "EX-R01", rows)
        self.data["items"][0]["distractor_quality"] = 4
        validate_phase2_response(self.data, "EX-R01", rows)


if __name__ == "__main__":
    unittest.main()
