#!/usr/bin/env python3
"""
RQ2 Statistical Analysis Suite (Krippendorff's alpha, Gwet's AC1,
prompt-level McNemar & Wilcoxon signed-rank + Holm-Bonferroni correction,
and cluster-bootstrap 95% confidence intervals).
"""
from __future__ import annotations

import argparse
import csv
import json
import math
from collections import defaultdict
from pathlib import Path
from typing import Any, Dict, List, Optional, Sequence, Tuple

import numpy as np
from scipy import stats

try:
    import krippendorff as _kripp_pkg  # type: ignore
except ImportError:
    _kripp_pkg = None


def krippendorff_alpha(
    ratings: np.ndarray, level_of_measurement: str = "nominal"
) -> Optional[float]:
    """
    Compute Krippendorff's alpha for a (n_raters, n_units) matrix with np.nan for missing.
    Uses `krippendorff` package if available; otherwise exact coincidence-matrix formula.
    """
    arr = np.asarray(ratings, dtype=float)
    if arr.ndim != 2 or arr.shape[0] < 2 or arr.shape[1] == 0:
        return None

    if _kripp_pkg is not None:
        try:
            val = float(_kripp_pkg.alpha(reliability_data=arr, level_of_measurement=level_of_measurement))
            return None if math.isnan(val) else val
        except Exception:
            pass

    # Exact coincidence matrix fallback for 2+ raters
    units: List[np.ndarray] = []
    for col in range(arr.shape[1]):
        vals = arr[:, col]
        valid = vals[~np.isnan(vals)]
        if len(valid) >= 2:
            units.append(valid)

    if not units:
        return None

    all_vals = np.concatenate(units)
    categories = np.unique(all_vals)
    if len(categories) <= 1:
        return 1.0

    cat_idx = {v: i for i, v in enumerate(categories)}
    q = len(categories)
    coincidence = np.zeros((q, q), dtype=float)

    for u in units:
        m_u = len(u)
        for i in range(m_u):
            for j in range(m_u):
                if i == j:
                    continue
                coincidence[cat_idx[u[i]], cat_idx[u[j]]] += 1.0 / (m_u - 1)

    n_total = coincidence.sum()
    if n_total <= 1:
        return None

    n_c = coincidence.sum(axis=1)
    # Metric distance delta^2
    dist = np.zeros((q, q), dtype=float)
    if level_of_measurement == "nominal":
        dist = 1.0 - np.eye(q)
    elif level_of_measurement == "interval":
        diff = categories[:, None] - categories[None, :]
        dist = diff ** 2
    elif level_of_measurement == "ordinal":
        for i in range(q):
            for j in range(i + 1, q):
                span = n_c[i : j + 1].sum() - (n_c[i] + n_c[j]) / 2.0
                d = span ** 2
                dist[i, j] = dist[j, i] = d
    else:
        raise ValueError(f"Unsupported measurement level: {level_of_measurement}")

    d_obs = float(np.sum(coincidence * dist)) / n_total
    expected_weights = np.outer(n_c, n_c) - np.diag(n_c)
    d_exp = float(np.sum(expected_weights * dist)) / (n_total * (n_total - 1.0))
    if d_exp == 0.0:
        return 1.0
    return 1.0 - (d_obs / d_exp)


def gwets_ac1(r1: Sequence[Any], r2: Sequence[Any]) -> Dict[str, Optional[float]]:
    """Compute Gwet's AC1 for two raters on paired non-missing categorical/binary items."""
    pairs = [(a, b) for a, b in zip(r1, r2) if a is not None and b is not None]
    n = len(pairs)
    if n == 0:
        return {"n": 0, "pa": None, "pe": None, "ac1": None}

    cats = sorted(set([a for a, _ in pairs] + [b for _, b in pairs]), key=str)
    q = len(cats)
    pa = sum(1 for a, b in pairs if a == b) / n
    if q <= 1:
        return {"n": n, "pa": pa, "pe": 0.0, "ac1": 1.0}

    counts = defaultdict(int)
    for a, b in pairs:
        counts[a] += 1
        counts[b] += 1
    pi = [counts[c] / (2.0 * n) for c in cats]
    pe = sum(p * (1.0 - p) for p in pi) / (q - 1.0)
    ac1 = 1.0 if pe == 1.0 else (pa - pe) / (1.0 - pe)
    return {"n": n, "pa": round(pa, 6), "pe": round(pe, 6), "ac1": round(ac1, 6)}


def mcnemar_test(a_pass: Sequence[bool], b_pass: Sequence[bool]) -> Dict[str, Any]:
    """Paired McNemar test (exact binomial if discordant < 25, else Edwards chi-square)."""
    b = sum(1 for a, x in zip(a_pass, b_pass) if (not a) and x)
    c = sum(1 for a, x in zip(a_pass, b_pass) if a and (not x))
    n = b + c
    if n == 0:
        return {"b": 0, "c": 0, "p_value": 1.0, "method": "exact_binomial"}
    if n < 25:
        res = stats.binomtest(min(b, c), n=n, p=0.5, alternative="two-sided")
        return {"b": b, "c": c, "p_value": float(res.pvalue), "method": "exact_binomial"}
    chi2 = ((abs(b - c) - 1.0) ** 2) / n
    p_val = float(stats.chi2.sf(chi2, df=1))
    return {"b": b, "c": c, "chi2": round(chi2, 6), "p_value": p_val, "method": "chi2_edwards"}


def wilcoxon_paired_test(vals_x: Sequence[float], vals_y: Sequence[float]) -> Dict[str, Any]:
    """Two-sided Wilcoxon signed-rank test on paired prompt-level scores."""
    diffs = np.asarray(vals_y, dtype=float) - np.asarray(vals_x, dtype=float)
    non_zero = diffs[diffs != 0]
    if len(non_zero) == 0:
        return {"n": len(diffs), "non_zero_n": 0, "statistic": 0.0, "p_value": 1.0}
    stat, p_val = stats.wilcoxon(non_zero, alternative="two-sided", zero_method="wilcox")
    return {
        "n": len(diffs),
        "non_zero_n": int(len(non_zero)),
        "statistic": float(stat),
        "p_value": float(p_val),
    }


def holm_bonferroni(p_values: Sequence[float]) -> List[float]:
    """Holm-Bonferroni step-down adjusted p-values preserving original order."""
    m = len(p_values)
    if m == 0:
        return []
    indexed = sorted(enumerate(p_values), key=lambda x: x[1])
    adjusted = [0.0] * m
    prev = 0.0
    for rank, (orig_idx, p) in enumerate(indexed):
        val = min(1.0, (m - rank) * float(p))
        val = max(prev, val)
        adjusted[orig_idx] = val
        prev = val
    return adjusted


def cluster_bootstrap_ci(
    clusters: Dict[str, Sequence[float]],
    iterations: int = 10000,
    seed: int = 20261118,
    alpha: float = 0.05,
) -> Dict[str, Any]:
    """
    Non-parametric cluster-bootstrap 95% CI resampling prompt/request clusters.
    Each cluster holds one or more item observations (e.g., paired score differences).
    """
    keys = sorted(clusters.keys())
    if not keys:
        return {"mean": 0.0, "ci_low": 0.0, "ci_high": 0.0, "n_clusters": 0}
    cluster_arrays = [np.asarray(clusters[k], dtype=float) for k in keys]
    point_mean = float(np.mean(np.concatenate(cluster_arrays)))

    rng = np.random.default_rng(seed)
    n_c = len(cluster_arrays)
    boot_means = np.empty(iterations, dtype=float)
    for i in range(iterations):
        sampled_idx = rng.integers(0, n_c, size=n_c)
        sampled = np.concatenate([cluster_arrays[j] for j in sampled_idx])
        boot_means[i] = float(np.mean(sampled))

    low = float(np.quantile(boot_means, alpha / 2.0))
    high = float(np.quantile(boot_means, 1.0 - alpha / 2.0))
    return {
        "mean": round(point_mean, 6),
        "ci_low": round(low, 6),
        "ci_high": round(high, 6),
        "n_clusters": n_c,
        "iterations": iterations,
    }


def analyze_paired_results(paired_path: Path) -> Dict[str, Any]:
    raw = json.loads(paired_path.read_text(encoding="utf-8"))
    requests = list(raw.values()) if isinstance(raw, dict) else raw
    arms_present = [a for a in ["A", "B", "B+", "C"] if any(a in (r.get("arms") or {}) for r in requests)]
    pairs_to_test = [(x, y) for i, x in enumerate(arms_present) for y in arms_present[i + 1 :]]

    mcnemar_raw: List[Tuple[str, Dict[str, Any]]] = []
    wilcoxon_raw: List[Tuple[str, Dict[str, Any]]] = []
    boot_results: Dict[str, Any] = {}

    for x, y in pairs_to_test:
        label = f"{y}_vs_{x}"
        pass_x = [((r["arms"].get(x) or {}).get("evaluation") or {}).get("verdict") == "PASS" for r in requests]
        pass_y = [((r["arms"].get(y) or {}).get("evaluation") or {}).get("verdict") == "PASS" for r in requests]
        score_x = [float(((r["arms"].get(x) or {}).get("evaluation") or {}).get("score", 0.0)) for r in requests]
        score_y = [float(((r["arms"].get(y) or {}).get("evaluation") or {}).get("score", 0.0)) for r in requests]

        mcnemar_raw.append((label, mcnemar_test(pass_x, pass_y)))
        wilcoxon_raw.append((label, wilcoxon_paired_test(score_x, score_y)))

        clusters = {
            str(r.get("requestId", idx)): [score_y[idx] - score_x[idx]]
            for idx, r in enumerate(requests)
        }
        boot_results[label] = cluster_bootstrap_ci(clusters)

    mc_holm = holm_bonferroni([res["p_value"] for _, res in mcnemar_raw])
    wx_holm = holm_bonferroni([res["p_value"] for _, res in wilcoxon_raw])

    pairwise = {}
    for (label, mc), p_mc, (_, wx), p_wx in zip(mcnemar_raw, mc_holm, wilcoxon_raw, wx_holm):
        pairwise[label] = {
            "mcnemar": {**mc, "p_holm": round(p_mc, 8)},
            "wilcoxon": {**wx, "p_holm": round(p_wx, 8)},
            "cluster_bootstrap_score_diff": boot_results[label],
        }

    return {
        "source": str(paired_path),
        "n_prompts": len(requests),
        "arms": arms_present,
        "pairwise": pairwise,
    }


def _read_blind_csv(path: Path) -> Dict[str, Dict[str, str]]:
    out: Dict[str, Dict[str, str]] = {}
    with path.open("r", encoding="utf-8-sig", newline="") as f:
        reader = csv.DictReader(f)
        for row in reader:
            item_id = (row.get("blind_item_id") or "").strip()
            if item_id:
                out[item_id] = {k: (v or "").strip() for k, v in row.items()}
    return out


def analyze_blind_sheets(
    sheet1: Path, mapping_path: Path, sheet2: Optional[Path] = None
) -> Dict[str, Any]:
    mapping_doc = json.loads(mapping_path.read_text(encoding="utf-8"))
    mapping = mapping_doc.get("mapping", {})
    r1 = _read_blind_csv(sheet1)
    r2 = _read_blind_csv(sheet2) if sheet2 else None

    scale_cols = ["correctness_1_5", "clarity_1_5", "grounding_1_5", "answerability_1_5", "distractor_quality_1_5"]
    flag_cols = ["ambiguity_flag", "miskeyed_flag", "double_keyed_flag", "passage_independent_flag"]

    renderable_ids = [k for k, m in mapping.items() if m.get("renderable")]
    result: Dict[str, Any] = {
        "n_renderable": len(renderable_ids),
        "rater_count": 2 if r2 is not None else 1,
        "by_arm_cluster_bootstrap": {},
    }

    if r2 is not None:
        agreement: Dict[str, Any] = {}
        for col in scale_cols:
            mat = []
            for item_id in renderable_ids:
                v1 = float(r1[item_id][col]) if item_id in r1 and r1[item_id].get(col) else np.nan
                v2 = float(r2[item_id][col]) if item_id in r2 and r2[item_id].get(col) else np.nan
                mat.append([v1, v2])
            arr = np.asarray(mat, dtype=float).T
            agreement[col] = {
                "krippendorff_alpha_interval": krippendorff_alpha(arr, "interval"),
                "krippendorff_alpha_ordinal": krippendorff_alpha(arr, "ordinal"),
            }
        for col in flag_cols:
            v1_list = [1.0 if r1.get(i, {}).get(col, "").lower() == "yes" else (0.0 if r1.get(i, {}).get(col, "").lower() == "no" else None) for i in renderable_ids]
            v2_list = [1.0 if r2.get(i, {}).get(col, "").lower() == "yes" else (0.0 if r2.get(i, {}).get(col, "").lower() == "no" else None) for i in renderable_ids]
            arr = np.asarray([[x if x is not None else np.nan for x in v1_list], [y if y is not None else np.nan for y in v2_list]], dtype=float)
            agreement[col] = {
                "krippendorff_alpha_nominal": krippendorff_alpha(arr, "nominal"),
                "gwets_ac1": gwets_ac1(v1_list, v2_list),
            }
        result["inter_rater_agreement"] = agreement

    # Cluster bootstrap per arm & scale (clustered by requestId)
    arms_present = sorted({m.get("arm") for m in mapping.values() if m.get("arm")})
    for arm in arms_present:
        arm_clusters: Dict[str, List[float]] = defaultdict(list)
        for item_id in renderable_ids:
            meta = mapping[item_id]
            if meta.get("arm") != arm:
                continue
            val_str = r1.get(item_id, {}).get("correctness_1_5", "")
            if val_str:
                arm_clusters[str(meta.get("requestId", item_id))].append(float(val_str))
        if arm_clusters:
            result["by_arm_cluster_bootstrap"][arm] = cluster_bootstrap_ci(arm_clusters)

    return result


def main() -> None:
    parser = argparse.ArgumentParser(description="RQ2 Advanced Statistical Analysis")
    parser.add_argument("--paired", type=Path, help="Path to paired-results.json")
    parser.add_argument("--sheet", type=Path, help="Path to rater1 CSV")
    parser.add_argument("--sheet2", type=Path, help="Path to rater2 CSV")
    parser.add_argument("--mapping", type=Path, help="Path to blind-mapping.private.json")
    parser.add_argument("--out", type=Path, help="Optional JSON output path")
    args = parser.parse_args()

    report: Dict[str, Any] = {}
    if args.paired:
        report["paired_benchmark"] = analyze_paired_results(args.paired)
    if args.sheet and args.mapping:
        report["human_blind_pack"] = analyze_blind_sheets(args.sheet, args.mapping, args.sheet2)

    serialized = json.dumps(report, indent=2)
    if args.out:
        args.out.write_text(serialized + "\n", encoding="utf-8")
    else:
        print(serialized)


if __name__ == "__main__":
    main()
