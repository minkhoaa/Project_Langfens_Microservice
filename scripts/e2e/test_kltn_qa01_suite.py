"""Unit checks for QA-01's loopback guard and answer assertions (no services required)."""

import argparse
import unittest

from scripts.e2e.kltn_qa01_suite import loopback_url, make_answers, redacted


class QA01Tests(unittest.TestCase):
    def test_only_explicit_loopback_ports(self):
        self.assertEqual(loopback_url("http://127.0.0.1:18080/"), "http://127.0.0.1:18080")
        for url in ("http://localhost:18080", "http://127.0.0.1", "http://127.0.0.1:65536",
                    "http://127.0.0.1:18080@192.0.2.1", "http://127.0.0.1:18080\n", "http://127.0.0.1:18080/?x=1"):
            with self.subTest(url=url), self.assertRaises(argparse.ArgumentTypeError):
                loopback_url(url)

    def test_redaction_recurses_and_retains_public_blank_identity(self):
        self.assertTrue(redacted({"completionAccepts": [{"blankId": "1", "acceptedTexts": []}]}))
        self.assertFalse(redacted({"questionGroups": [{"options": [{"is_correct": False}]}]}))
        self.assertFalse(redacted({"completionAccepts": [{"blankId": "1", "acceptedTexts": ["key"]}]}))

    def test_grammar_answers_use_alternative_and_intentional_mismatch(self):
        stored = {"type": "GAP_FILL", "key": "canonical", "acceptableAlternatives": ["alternative"]}
        section = {"id": "section"}
        answers, expected, coverage = make_answers([stored, stored], [(section, {"id": id_}) for id_ in ("q1", "q2")], False)
        self.assertEqual(answers[0]["textAnswer"], "alternative")
        self.assertNotIn(answers[1]["textAnswer"], ["alternative", "canonical"])
        self.assertEqual(expected, {"q1": True, "q2": False})
        self.assertEqual(coverage["GAP_FILL"], {"correct": 0, "alternative": 1, "incorrect": 1})


if __name__ == "__main__":
    unittest.main()
