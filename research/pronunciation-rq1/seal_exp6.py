#!/usr/bin/env python3
"""Seal Protocol H1 (EXP-6) corpus & generate blinded human-rater sheets (zero fabricated ratings).

Corpus:
- 18 short sentences (C1-01..C6-03) verified 0% OOV on CMUdict
- 2 whole passages (P1-WHOLE, P2-WHOLE) verified 0% OOV on CMUdict
- 1 real-OOV passage (P3-OOV) exercising espeak-ng OOV fallback
"""
from __future__ import annotations

import argparse
import csv
import hashlib
import json
import sys
from pathlib import Path
from typing import Any, Sequence

ROOT = Path(__file__).resolve().parents[2]
AI_SERVICE_DIR = ROOT / "services" / "ai-service"
if str(AI_SERVICE_DIR) not in sys.path:
    sys.path.insert(0, str(AI_SERVICE_DIR))

from app.services.pronunciation_engine import BUNDLE_SHA  # noqa: E402
from app.services.pronunciation_lexicon import pronunciation  # noqa: E402
from app.services.text_alignment import words  # noqa: E402

EXP6_SENTENCES: list[dict[str, str]] = [
    {"id": "C1-01", "group": "1_final_stops", "text": "Please wait at my quiet gate when red lights blink.", "targets": "/t/x4, /d/x1, /k/x1"},
    {"id": "C1-02", "group": "1_final_stops", "text": "Ten tired students worked late to pack thick black books.", "targets": "/t/x3, /d/x1, /k/x5"},
    {"id": "C1-03", "group": "1_final_stops", "text": "My friend kept one hot cup beside each cold stone step.", "targets": "/t/x2, /d/x3, /p/x2"},
    {"id": "C2-01", "group": "2_fricatives_clusters", "text": "She buys fresh grapes, sweet cakes, plus six glass cups.", "targets": "/s/x6, /z/x1, /ks/x2, /ps/x2"},
    {"id": "C2-02", "group": "2_fricatives_clusters", "text": "Five guests missed two fast trains across busy streets.", "targets": "/s/x7, /z/x1, /st/x3, /ts/x2"},
    {"id": "C2-03", "group": "2_fricatives_clusters", "text": "His crisp notes list ten tasks that fix bad bugs.", "targets": "/s/x3, /z/x2, /ks/x2, /st/x1"},
    {"id": "C3-01", "group": "3_dental_fricatives", "text": "This month, both brothers think my path goes north.", "targets": "/theta/x5, /eth/x2"},
    {"id": "C3-02", "group": "3_dental_fricatives", "text": "These three smooth cloths pass through thick green grass.", "targets": "/theta/x4, /eth/x2"},
    {"id": "C3-03", "group": "3_dental_fricatives", "text": "Their father breathes deep breaths near this south beach.", "targets": "/theta/x2, /eth/x4"},
    {"id": "C4-01", "group": "4_postalveolar", "text": "She chose fresh fish plus sharp cheese at cheap shops.", "targets": "/sh/x5, /ch/x3"},
    {"id": "C4-02", "group": "4_postalveolar", "text": "My rich coach checks each large page by stage edge.", "targets": "/ch/x4, /jh/x4"},
    {"id": "C4-03", "group": "4_postalveolar", "text": "Bright shells shine near major pleasure zones at dusk.", "targets": "/sh/x2, /jh/x1, /zh/x1"},
    {"id": "C5-01", "group": "5_tense_lax_vowels", "text": "Leave cheap sheets near deep seats, then sit still.", "targets": "/i:/x5, /I/x3"},
    {"id": "C5-02", "group": "5_tense_lax_vowels", "text": "Full cooks took wood spoons to stir cool blue soup.", "targets": "/U/x4, /u:/x5"},
    {"id": "C5-03", "group": "5_tense_lax_vowels", "text": "Ten men set black hats flat near red mats.", "targets": "/E/x4, /ae/x4"},
    {"id": "C6-01", "group": "6_clusters_liquids_labiodental", "text": "Five bright green leaves fell from tall clear glass plates.", "targets": "/v/x2, /f/x3, /l/x6, /r/x4"},
    {"id": "C6-02", "group": "6_clusters_liquids_labiodental", "text": "Three proud drivers crossed wide rivers from right lanes.", "targets": "/v/x2, /r/x7, /l/x1"},
    {"id": "C6-03", "group": "6_clusters_liquids_labiodental", "text": "Brief drafts prove small groups solve hard tasks fast.", "targets": "/v/x2, /f/x3, /l/x2, /r/x5"},
]

EXP6_ZERO_OOV_PASSAGES: list[dict[str, str]] = [
    {
        "id": "P1-WHOLE",
        "group": "passage_0_oov",
        "text": "Last Thursday, my friend packed six thick books into his black bag. He rushed past five busy streets to catch his fast train before dusk. Although both paths through south park looked smooth, he chose bright clear lanes instead.",
    },
    {
        "id": "P2-WHOLE",
        "group": "passage_0_oov",
        "text": "Five young chefs cooked fresh fish soup in ten large pots. They kept clean spoons beside sharp knives while guests waited at wooden tables. Each brief check proved that small groups solve tough tasks faster than lone cooks.",
    },
]

EXP6_OOV_PASSAGE: dict[str, str] = {
    "id": "P3-OOV",
    "group": "passage_real_oov",
    "text": "Vietnamese students practice bioinformatics and neuroplasticity alongside everyday photovoltaics terms in modern microfluidics labs.",
}


def build_corpus_manifest() -> dict[str, Any]:
    items = []
    for entry in [*EXP6_SENTENCES, *EXP6_ZERO_OOV_PASSAGES, EXP6_OOV_PASSAGE]:
        toks = words(entry["text"])
        oov_words = []
        phone_total = 0
        for tok in toks:
            variants, source = pronunciation(tok["normalized"])
            if source != "cmudict":
                oov_words.append({"word": tok["text"], "source": source})
            if variants:
                phone_total += len(variants[0])
        is_zero_oov_item = entry["id"] != "P3-OOV"
        if is_zero_oov_item and oov_words:
            raise RuntimeError(f"Expected 0% OOV for {entry['id']}, found: {oov_words}")
        if not is_zero_oov_item and not oov_words:
            raise RuntimeError(f"Expected >=1 OOV word for {entry['id']}, found none")
        items.append({
            **entry,
            "word_count": len(toks),
            "phone_count": phone_total,
            "oov_words": oov_words,
        })
    return {
        "protocol": "EXP-6-H1",
        "ens3_bundle_sha256": BUNDLE_SHA,
        "item_count": len(items),
        "zero_oov_sentence_count": len(EXP6_SENTENCES),
        "zero_oov_passage_count": len(EXP6_ZERO_OOV_PASSAGES),
        "oov_passage_count": 1,
        "items": items,
    }


def write_blinded_sheets(manifest: dict[str, Any], out_dir: Path, speaker_ids: Sequence[str]) -> list[Path]:
    """Generate empty blinded rater CSV sheets (no ENS3 predictions, no fabricated human ratings)."""
    out_dir.mkdir(parents=True, exist_ok=True)
    manifest_path = out_dir / "exp6_corpus_manifest.json"
    manifest_path.write_text(json.dumps(manifest, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")

    phoneme_csv = out_dir / "exp6_rater_phoneme_sheet.csv"
    with phoneme_csv.open("w", encoding="utf-8", newline="") as f:
        writer = csv.writer(f)
        writer.writerow([
            "speaker_id", "item_id", "word_index", "word", "phone_index", "expected_phone",
            "rater_label_C_V_S_O_U", "gold_realized_ipa", "gap_insertion_after", "notes",
        ])
        for spk in speaker_ids:
            for item in manifest["items"]:
                toks = words(item["text"])
                p_idx = 0
                for w_idx, tok in enumerate(toks):
                    variants, _ = pronunciation(tok["normalized"])
                    for ph in (variants[0] if variants else []):
                        writer.writerow([spk, item["id"], w_idx, tok["text"], p_idx, ph, "", "", "", ""])
                        p_idx += 1

    feedback_csv = out_dir / "exp6_rater_feedback_sheet.csv"
    with feedback_csv.open("w", encoding="utf-8", newline="") as f:
        writer = csv.writer(f)
        writer.writerow([
            "speaker_id", "item_id", "prompt_text", "card_id",
            "accuracy_0_2", "clarity_0_2", "actionability_0_2", "replay_contains_error_0_1", "notes",
        ])
        for spk in speaker_ids:
            for item in manifest["items"]:
                writer.writerow([spk, item["id"], item["text"], "", "", "", "", "", ""])

    return [manifest_path, phoneme_csv, feedback_csv]


def seal_files(paths: Sequence[Path], seal_path: Path, base_dir: Path) -> None:
    lines = []
    for path in sorted(paths):
        digest = hashlib.sha256(path.read_bytes()).hexdigest()
        rel = path.relative_to(base_dir).as_posix()
        lines.append(f"{digest}  {rel}")
    seal_path.parent.mkdir(parents=True, exist_ok=True)
    seal_path.write_text("\n".join(lines) + "\n", encoding="utf-8")


def main(argv: Sequence[str] | None = None) -> int:
    default_base = Path(__file__).resolve().parent / "evidence"
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--out-dir", type=Path, default=default_base / "exp6_blind_pack")
    parser.add_argument("--seal-path", type=Path, default=default_base / "EXP6_SEAL.sha256")
    parser.add_argument("--speakers", nargs="+", default=["VN_P01", "VN_P02", "VN_P03", "VN_P04"])
    args = parser.parse_args(argv)

    manifest = build_corpus_manifest()
    files = write_blinded_sheets(manifest, args.out_dir, args.speakers)
    seal_files(files, args.seal_path, default_base)
    print(
        f"Sealed EXP-6 ({manifest['zero_oov_sentence_count']} 0-OOV sentences + "
        f"{manifest['zero_oov_passage_count']} 0-OOV passages + {manifest['oov_passage_count']} OOV passage) "
        f"-> {args.seal_path}"
    )
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
