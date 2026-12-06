import hashlib
import json
from collections import Counter, defaultdict
from pathlib import Path

DATA = Path(__file__).resolve().parents[1] / "data" / "rag"


def test_curated_manifest_verifies_the_packaged_corpora():
    manifest = json.loads((DATA / "MANIFEST.json").read_text(encoding="utf-8"))
    counts = {"grammar_knowledge": 169, "writing_samples": 120, "reading_samples": 35, "listening_samples": 25}
    assert manifest["version"] == "1.2.0"
    assert set(manifest["collections"]) == counts.keys()
    seen_ids = set()
    for name, count in counts.items():
        entry = manifest["collections"][name]
        assert entry["file"] == f"{name}.jsonl"
        content = (DATA / entry["file"]).read_bytes()
        records = [json.loads(line) for line in content.splitlines() if line.strip()]
        assert len(records) == entry["record_count"] == count
        assert hashlib.sha256(content).hexdigest() == entry["sha256"]
        for record in records:
            assert record["id"] and record["id"] not in seen_ids
            seen_ids.add(record["id"])
            assert record["text"].strip()
            assert record["metadata"]["source_ref"] and record["metadata"]["title"]
            assert record["metadata"]["version"] in ("1.0.0", manifest["version"])


def test_curated_corpora_do_not_leak_golden_writing_essays():
    from app.eval.eval_writing import _load_jsonl, assert_no_leakage
    from app.eval.golden_dataset import GOLDEN_DATASET

    records = [record for path in sorted(DATA.glob("*.jsonl")) for record in _load_jsonl(path)[0]]
    assert_no_leakage(GOLDEN_DATASET, records)


def test_every_writing_parent_is_retrievable_for_all_four_criteria():
    parents = defaultdict(list)
    for line in (DATA / "writing_samples.jsonl").read_text(encoding="utf-8").splitlines():
        metadata = json.loads(line)["metadata"]
        parents[metadata["parent_id"]].append(metadata)
    assert Counter(parts[0]["task_type"] for parts in parents.values()) == {"TASK_1": 12, "TASK_2": 18}
    assert {parts[0]["band_overall"] for parts in parents.values()} == {4.5, 5.5, 6., 6.5, 7., 7.5, 8., 8.5}
    for parts in parents.values():
        assert {p["criterion"] for p in parts} == {"ta", "cc", "lr", "gr"}
        assert {p["chunk_type"] for p in parts} == {"intro", "body1", "body2", "conclusion"}
        assert len({(p["task_type"], p["band_overall"]) for p in parts}) == 1


def test_grammar_corpus_covers_the_explainer_taxonomy_and_structures():
    rules = [json.loads(line)["metadata"] for line in (DATA / "grammar_knowledge.jsonl").read_text(encoding="utf-8").splitlines()]
    assert {rule["category"] for rule in rules} == {
        "tense", "subject-verb", "word-order", "article", "preposition", "pronoun", "collocation", "other",
    }
    assert {"conditional", "passive-voice", "relative-clause", "parallelism", "punctuation", "plural"} <= {
        rule["topic"] for rule in rules
    }
    assert {rule["source_dataset"] for rule in rules} == {"langfens_curated_grammar_v1", "langfens_l1_vi_contrastive_v1"}
    assert {rule["task"] for rule in rules} == {"grammar_explanation"}
