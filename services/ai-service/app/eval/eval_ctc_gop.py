#!/usr/bin/env python3
"""Same-slot CTC-GOP baseline computed directly from Koel log-posteriors (`lp`) & CTC-Viterbi spans."""
from __future__ import annotations

import argparse
import hashlib
import json
import math
import sys
import time
from pathlib import Path
from typing import Any, Sequence

import numpy as np

if not __package__:
    sys.path.insert(0, str(Path(__file__).resolve().parents[2]))

from app.services.ens3_runtime.alignment import (
    ALLOPHONE_TOKEN_IDS,
    ctc_viterbi_align_allophone_aware,
    normalize_canonical_phone,
)

DEFAULT_THRESHOLD = -1.5


def compute_ctc_gop_from_lp(
    lp: np.ndarray,
    canonical_phones: Sequence[str],
    *,
    threshold: float = DEFAULT_THRESHOLD,
    spans: Sequence[tuple[int, int, int]] | None = None,
) -> dict[str, Any]:
    """Compute same-slot CTC-GOP (Log-Posterior Ratio & margin) from Koel `lp` [T, 79] and Viterbi spans."""
    if lp.ndim != 2 or lp.shape[1] != 79:
        raise ValueError(f"Expected lp shape (T, 79), got {lp.shape}")
    phones = [normalize_canonical_phone(p) for p in canonical_phones]
    if not phones:
        raise ValueError("canonical_phones must be non-empty")

    if spans is None:
        spans, fallback = ctc_viterbi_align_allophone_aware(lp, phones)
    else:
        fallback = False

    if len(spans) != len(phones):
        raise ValueError("Span count does not match canonical phone count")

    tokens = np.arange(lp.shape[1])
    slots: list[dict[str, Any]] = []
    for idx, (phone, (vs, ve, vp)) in enumerate(zip(phones, spans, strict=True)):
        z = slice(int(vs), int(ve) + 1)
        can_ids = ALLOPHONE_TOKEN_IDS[phone]
        if len(can_ids) == 1:
            lp_can = lp[z, can_ids[0]]
        else:
            lp_can = np.max(lp[z, list(can_ids)], axis=1)

        lp_max_nonblank = np.max(lp[z, 1:], axis=1)
        other_mask = (tokens != 0) & ~np.isin(tokens, list(can_ids))
        lp_other = np.max(lp[z, other_mask], axis=1)

        gop_mean = float(np.mean(lp_can) - np.mean(lp_max_nonblank))
        gop_margin = float(np.mean(lp_can) - np.mean(lp_other))
        gop_peak = float(np.max(lp_can) - np.max(lp_other))
        # Monotonic error probability in (0, 1) where more negative margin => higher error score
        error_score = float(1.0 / (1.0 + math.exp(max(-30.0, min(30.0, gop_margin)))))
        call = "E" if gop_margin < threshold else "C"

        slots.append({
            "index": idx,
            "canonical_phone": phone,
            "span": [int(vs), int(ve), int(vp)],
            "gop_mean": round(gop_mean, 6),
            "gop_margin": round(gop_margin, 6),
            "gop_peak": round(gop_peak, 6),
            "error_score": round(error_score, 6),
            "call": call,
        })

    n_err = sum(1 for s in slots if s["call"] == "E")
    return {
        "baseline": "ctc_gop_same_slot",
        "threshold": threshold,
        "fallback": bool(fallback),
        "n_phones": len(slots),
        "n_flagged": n_err,
        "flagged_rate": round(n_err / len(slots), 6),
        "slots": slots,
    }


def score_audio_ctc_gop(
    audio: np.ndarray,
    canonical_phones: Sequence[str],
    *,
    engine=None,
    threshold: float = DEFAULT_THRESHOLD,
) -> dict[str, Any]:
    """Run frozen Koel backbone once and compute same-slot CTC-GOP baseline."""
    import torch
    from torch.nn import functional as F

    if engine is None:
        from app.services.pronunciation_engine import get_engine
        engine = get_engine()

    t0 = time.perf_counter()
    device = getattr(engine, "device", None) or getattr(engine.model, "device", "cpu")
    with torch.inference_mode():
        x = torch.from_numpy(np.asarray(audio, dtype=np.float32)).unsqueeze(0).to(device)
        output = engine.model.koel(F.layer_norm(x, x.shape[1:]), output_hidden_states=False)
        lp = output.logits[0].log_softmax(dim=-1).cpu().numpy()

    out = compute_ctc_gop_from_lp(lp, canonical_phones, threshold=threshold)
    out["inference_ms"] = round((time.perf_counter() - t0) * 1000, 2)
    return out


def _binary_metrics(y_true: list[int], y_pred: list[int], y_score: list[float]) -> dict[str, Any]:
    tp = sum(1 for yt, yp in zip(y_true, y_pred) if yt == 1 and yp == 1)
    fp = sum(1 for yt, yp in zip(y_true, y_pred) if yt == 0 and yp == 1)
    fn = sum(1 for yt, yp in zip(y_true, y_pred) if yt == 1 and yp == 0)
    tn = sum(1 for yt, yp in zip(y_true, y_pred) if yt == 0 and yp == 0)
    prec = tp / (tp + fp) if (tp + fp) else 0.0
    rec = tp / (tp + fn) if (tp + fn) else 0.0
    f1 = 2 * prec * rec / (prec + rec) if (prec + rec) else 0.0
    res: dict[str, Any] = {
        "n_slots": len(y_true),
        "n_pos": sum(y_true),
        "tp": tp,
        "fp": fp,
        "fn": fn,
        "tn": tn,
        "precision": round(prec, 4),
        "recall": round(rec, 4),
        "f1": round(f1, 4),
    }
    if len(set(y_true)) == 2:
        try:
            from sklearn.metrics import average_precision_score, roc_auc_score
            res["roc_auc"] = round(float(roc_auc_score(y_true, y_score)), 4)
            res["pr_auc"] = round(float(average_precision_score(y_true, y_score)), 4)
        except ImportError:
            pass
    return res


def evaluate_manifest(
    manifest_path: Path,
    *,
    threshold: float = DEFAULT_THRESHOLD,
    limit: int | None = None,
) -> dict[str, Any]:
    """Evaluate a JSONL manifest with SHA-256 deduplication; computes metrics if `labels` exist."""
    from app.services.pronunciation_analysis import decode_wav
    from app.services.pronunciation_lexicon import pronunciation
    from app.services.text_alignment import words

    root = manifest_path.parent
    raw_rows = [json.loads(line) for line in manifest_path.read_text(encoding="utf-8").splitlines() if line.strip()]
    seen: set[str] = set()
    rows: list[tuple[dict, bytes, str]] = []
    for row in raw_rows:
        raw = (root / row["audio_file"]).read_bytes()
        digest = hashlib.sha256(raw).hexdigest()
        if digest in seen:
            continue
        seen.add(digest)
        rows.append((row, raw, digest))
        if limit and len(rows) >= limit:
            break

    utterances = []
    y_true: list[int] = []
    y_pred: list[int] = []
    y_score: list[float] = []
    all_margins: list[float] = []

    for row, raw, digest in rows:
        audio = decode_wav(raw)
        phones = row.get("canonical_phones")
        if not phones:
            phones = []
            for w in words(row["prompt_sentence"]):
                vars_, _ = pronunciation(w["normalized"])
                if vars_:
                    phones.extend(vars_[0])
        res = score_audio_ctc_gop(audio, phones, threshold=threshold)
        all_margins.extend(s["gop_margin"] for s in res["slots"])
        labels = row.get("labels")
        if isinstance(labels, list) and len(labels) == len(res["slots"]):
            for lbl, s in zip(labels, res["slots"]):
                y_true.append(0 if lbl == "C" else 1)
                y_pred.append(0 if s["call"] == "C" else 1)
                y_score.append(s["error_score"])
        utterances.append({
            "id": row.get("review_id") or Path(row["audio_file"]).stem,
            "audio_sha256": digest,
            "n_phones": res["n_phones"],
            "n_flagged": res["n_flagged"],
            "flagged_rate": res["flagged_rate"],
            "inference_ms": res["inference_ms"],
        })

    summary: dict[str, Any] = {
        "baseline": "ctc_gop_same_slot",
        "threshold": threshold,
        "utterance_count": len(utterances),
        "total_phones": len(all_margins),
        "mean_gop_margin": round(float(np.mean(all_margins)), 4) if all_margins else None,
        "median_gop_margin": round(float(np.median(all_margins)), 4) if all_margins else None,
        "utterances": utterances,
    }
    if y_true:
        summary["labeled_metrics"] = _binary_metrics(y_true, y_pred, y_score)
    return summary


def main(argv: Sequence[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--manifest", type=Path, required=True, help="JSONL manifest with audio_file & prompt_sentence/canonical_phones")
    parser.add_argument("--threshold", type=float, default=DEFAULT_THRESHOLD)
    parser.add_argument("--limit", type=int, default=0)
    parser.add_argument("--out", type=Path, default=None)
    args = parser.parse_args(argv)

    report = evaluate_manifest(args.manifest, threshold=args.threshold, limit=None if args.limit == 0 else args.limit)
    payload = json.dumps(report, indent=2, ensure_ascii=False) + "\n"
    if args.out:
        args.out.parent.mkdir(parents=True, exist_ok=True)
        args.out.write_text(payload, encoding="utf-8")
    else:
        print(payload)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
