#!/usr/bin/env python3
"""Measure standalone Whisper ASR WER and CER using the production speech_eval_service (SHA-256 deduplicated)."""
from __future__ import annotations

import argparse
import hashlib
import json
import re
import sys
import time
from pathlib import Path
from typing import Sequence

if not __package__:
    sys.path.insert(0, str(Path(__file__).resolve().parents[2]))

DEFAULT_MANIFEST = Path.home() / ".cache/langfens/diag05/b/blinded-review-package/reviewer_payload.jsonl"
DEFAULT_OUT_DIR = Path(__file__).resolve().parents[4] / "research/eval-reports"
_TOKEN_RE = re.compile(r"[a-z0-9']+")


def normalize_text(text: str) -> str:
    """Lowercase and strip punctuation while preserving apostrophes in contractions."""
    return " ".join(_TOKEN_RE.findall((text or "").lower().replace("\u2019", "'")))


def edit_counts(ref: Sequence[str], hyp: Sequence[str]) -> tuple[int, int, int]:
    """Return (substitutions, deletions, insertions) via standard Levenshtein DP."""
    n, m = len(ref), len(hyp)
    dp = [[(0, 0, 0, 0)] * (m + 1) for _ in range(n + 1)]
    for i in range(1, n + 1):
        dp[i][0] = (i, 0, i, 0)
    for j in range(1, m + 1):
        dp[0][j] = (j, 0, 0, j)
    for i in range(1, n + 1):
        for j in range(1, m + 1):
            if ref[i - 1] == hyp[j - 1]:
                dp[i][j] = dp[i - 1][j - 1]
            else:
                s = dp[i - 1][j - 1]
                d = dp[i - 1][j]
                ins = dp[i][j - 1]
                dp[i][j] = min(
                    (s[0] + 1, s[1] + 1, s[2], s[3]),
                    (d[0] + 1, d[1], d[2] + 1, d[3]),
                    (ins[0] + 1, ins[1], ins[2], ins[3] + 1),
                    key=lambda x: x[0],
                )
    _, sub, dele, ins = dp[n][m]
    return sub, dele, ins


def _percentile(sorted_vals: list[float], p: float) -> float | None:
    if not sorted_vals:
        return None
    idx = (len(sorted_vals) - 1) * p
    lo = int(idx)
    hi = min(lo + 1, len(sorted_vals) - 1)
    return sorted_vals[lo] + (idx - lo) * (sorted_vals[hi] - sorted_vals[lo])


def deduplicate_rows_by_audio(rows: list[dict], root: Path) -> tuple[list[tuple[dict, bytes, str]], int]:
    """Deduplicate manifest rows by SHA-256 digest of audio bytes, preserving first occurrence order."""
    unique: list[tuple[dict, bytes, str]] = []
    seen_hashes: set[str] = set()
    duplicates_skipped = 0
    for row in rows:
        audio_path = root / row["audio_file"]
        audio_bytes = audio_path.read_bytes()
        digest = hashlib.sha256(audio_bytes).hexdigest()
        if digest in seen_hashes:
            duplicates_skipped += 1
            continue
        seen_hashes.add(digest)
        unique.append((row, audio_bytes, digest))
    return unique, duplicates_skipped


def evaluate_manifest(manifest_path: Path, *, limit: int | None = None) -> dict:
    from app.services import speech_eval_service

    root = manifest_path.parent
    raw_rows = [json.loads(line) for line in manifest_path.read_text(encoding="utf-8").splitlines() if line.strip()]
    deduped, duplicates_skipped = deduplicate_rows_by_audio(raw_rows, root)
    selected = deduped[:limit] if limit else deduped

    results = []
    tot_w_ref = tot_w_sub = tot_w_del = tot_w_ins = 0
    tot_c_ref = tot_c_err = 0
    latencies: list[float] = []
    empty_count = 0

    for row, audio_bytes, digest in selected:
        audio_path = root / row["audio_file"]
        ref_raw = row["prompt_sentence"]

        t0 = time.perf_counter()
        hyp_raw = speech_eval_service.transcribe_audio(audio_bytes, language="en")
        latency_ms = round((time.perf_counter() - t0) * 1000, 2)
        latencies.append(latency_ms)

        ref_norm = normalize_text(ref_raw)
        hyp_norm = normalize_text(hyp_raw)
        if not hyp_norm:
            empty_count += 1

        ref_words = ref_norm.split()
        hyp_words = hyp_norm.split()
        w_sub, w_del, w_ins = edit_counts(ref_words, hyp_words)
        tot_w_ref += len(ref_words)
        tot_w_sub += w_sub
        tot_w_del += w_del
        tot_w_ins += w_ins

        ref_chars = list(ref_norm)
        hyp_chars = list(hyp_norm)
        c_sub, c_del, c_ins = edit_counts(ref_chars, hyp_chars)
        tot_c_ref += len(ref_chars)
        tot_c_err += c_sub + c_del + c_ins

        results.append({
            "id": row.get("review_id") or audio_path.stem,
            "audio_sha256": digest,
            "reference": ref_norm,
            "hypothesis": hyp_norm,
            "ref_words": len(ref_words),
            "sub": w_sub,
            "del": w_del,
            "ins": w_ins,
            "wer": round((w_sub + w_del + w_ins) / len(ref_words), 4) if ref_words else 0.0,
            "latency_ms": latency_ms,
        })

    latencies_sorted = sorted(latencies)
    wer = (tot_w_sub + tot_w_del + tot_w_ins) / tot_w_ref if tot_w_ref else None
    cer = tot_c_err / tot_c_ref if tot_c_ref else None
    return {
        "model": f"faster-whisper:{speech_eval_service._WHISPER_MODEL_SIZE}",
        "device": "cpu",
        "compute_type": "int8",
        "beam_size": 5,
        "vad_filter": True,
        "deduplicated": True,
        "raw_manifest_rows": len(raw_rows),
        "unique_audio_count": len(deduped),
        "duplicates_skipped": duplicates_skipped,
        "normalization": "lowercase ASCII words + apostrophes, punctuation stripped",
        "utterance_count": len(results),
        "empty_transcripts": empty_count,
        "reference_word_count": tot_w_ref,
        "substitutions": tot_w_sub,
        "deletions": tot_w_del,
        "insertions": tot_w_ins,
        "wer": round(wer, 4) if wer is not None else None,
        "cer": round(cer, 4) if cer is not None else None,
        "latency_ms": {
            "p50": round(_percentile(latencies_sorted, 0.50), 2) if latencies_sorted else None,
            "p95": round(_percentile(latencies_sorted, 0.95), 2) if latencies_sorted else None,
        },
        "utterances": results,
    }


def render_markdown(report: dict) -> str:
    wer_pct = f"{report['wer'] * 100:.2f}%" if report["wer"] is not None else "n/a"
    cer_pct = f"{report['cer'] * 100:.2f}%" if report["cer"] is not None else "n/a"
    return f"""# Whisper STT evaluation report (RQ1-05, SHA-256 Deduplicated)

- **Model:** `{report['model']}` (`device={report['device']}`, `compute_type={report['compute_type']}`, `beam_size={report['beam_size']}`, `vad_filter={report['vad_filter']}`)
- **Deduplication:** SHA-256 audio digest (`raw_rows={report.get('raw_manifest_rows', report['utterance_count'])}`, `unique_wavs={report.get('unique_audio_count', report['utterance_count'])}`, `duplicates_skipped={report.get('duplicates_skipped', 0)}`)
- **Normalization:** {report['normalization']}
- **Utterances evaluated:** {report['utterance_count']} (empty transcripts: {report['empty_transcripts']})
- **Reference word denominator:** {report['reference_word_count']} words

| Metric | Value | Breakdown |
|---|---:|---|
| **WER** | **{wer_pct}** | S={report['substitutions']}, D={report['deletions']}, I={report['insertions']} / {report['reference_word_count']} ref words |
| **CER** | **{cer_pct}** | Character edit distance over normalized reference |
| **P50 latency** | {report['latency_ms']['p50']} ms | Single-utterance CPU transcription |
| **P95 latency** | {report['latency_ms']['p95']} ms | Single-utterance CPU transcription |

> Scope note: This measures standalone ASR transcription accuracy (WER/CER) on SHA-256-deduplicated L2-English read speech using the exact production `speech_eval_service.transcribe_audio` configuration. WER is NOT a pronunciation diagnosis metric and does not replace ENS3 phoneme evaluation.
"""


def main(argv: Sequence[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--manifest", type=Path, default=DEFAULT_MANIFEST)
    parser.add_argument("--limit", type=int, default=0, help="Number of unique utterances to evaluate (0 = all unique)")
    parser.add_argument("--out-dir", type=Path, default=DEFAULT_OUT_DIR)
    args = parser.parse_args(argv)

    limit = None if args.limit == 0 else args.limit
    report = evaluate_manifest(args.manifest, limit=limit)
    args.out_dir.mkdir(parents=True, exist_ok=True)
    (args.out_dir / "WHISPER_WER_REPORT.md").write_text(render_markdown(report), encoding="utf-8")
    (args.out_dir / "whisper_wer_results.json").write_text(
        json.dumps(report, indent=2, ensure_ascii=False) + "\n", encoding="utf-8"
    )
    print(
        f"Whisper WER={report['wer']:.4f} CER={report['cer']:.4f} on {report['utterance_count']} unique utterances "
        f"(skipped {report['duplicates_skipped']} duplicate WAVs) -> {args.out_dir}"
    )
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
