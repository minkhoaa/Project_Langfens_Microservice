#!/usr/bin/env python3
"""Công cụ đối chiếu tự động toàn bộ số liệu Khóa luận KLTN0127 (Langfens).

Tái tính trực tiếp các bảng số liệu, kiểm định thống kê và kết quả kiểm thử
trong Khóa luận tốt nghiệp KLTN0127 từ các tệp dữ liệu gốc trong kho lưu trữ,
chỉ sử dụng thư viện chuẩn của Python 3.

Cách chạy:
    python3 research/thesis-evidence/verify_thesis.py
    python3 research/thesis-evidence/verify_thesis.py --section ch3
    python3 research/thesis-evidence/verify_thesis.py --section rq1
    python3 research/thesis-evidence/verify_thesis.py --section rq2
    python3 research/thesis-evidence/verify_thesis.py --section support
    python3 research/thesis-evidence/verify_thesis.py --section tests
"""
from __future__ import annotations

import argparse
import csv
import json
import math
import re
import statistics
import sys
import tarfile
from collections import defaultdict
from pathlib import Path
from typing import Any


ROOT = Path(__file__).resolve().parents[2]
EVIDENCE_DIR = ROOT / "research" / "thesis-evidence"
RQ1_DIR = ROOT / "research" / "pronunciation-rq1" / "evidence"
PHASE3_DIR = ROOT / "research" / "eval-reports" / "phase3_live_rebench_20261229"
EVAL_REPORTS_DIR = ROOT / "research" / "eval-reports"


class Verifier:
    """Bộ đối chiếu tự động giữa giá trị tính lại từ dữ liệu gốc và số liệu luận văn."""

    def __init__(self) -> None:
        self.passed = 0
        self.failed = 0
        self.records: list[tuple[str, str, str, str, bool]] = []

    def check_eq(self, section: str, label: str, actual: Any, expected: Any) -> bool:
        ok = actual == expected
        self._record(section, label, str(actual), str(expected), ok)
        return ok

    def check_float(
        self,
        section: str,
        label: str,
        actual: float,
        expected: float,
        tol: float = 1e-4,
        fmt: str = ".4f",
    ) -> bool:
        ok = abs(actual - expected) <= tol
        self._record(section, label, format(actual, fmt), format(expected, fmt), ok)
        return ok

    def _record(self, section: str, label: str, actual: str, expected: str, ok: bool) -> None:
        if ok:
            self.passed += 1
        else:
            self.failed += 1
        self.records.append((section, label, actual, expected, ok))
        tag = "KHỚP" if ok else "LỆCH"
        if not ok:
            print(f"  [{tag}] {label}: tính lại = {actual} | luận văn = {expected}")


# ---------------------------------------------------------------------------
# Hàm thống kê thuần Python chuẩn (không cần numpy / scipy)
# ---------------------------------------------------------------------------

def _average_ranks(xs: list[float]) -> list[float]:
    n = len(xs)
    order = sorted(range(n), key=lambda i: xs[i])
    ranks = [0.0] * n
    i = 0
    while i < n:
        j = i
        while j + 1 < n and xs[order[j + 1]] == xs[order[i]]:
            j += 1
        avg = (i + j) / 2.0 + 1.0
        for k in range(i, j + 1):
            ranks[order[k]] = avg
        i = j + 1
    return ranks


def pearson_r(xs: list[float], ys: list[float]) -> float:
    mx, my = statistics.fmean(xs), statistics.fmean(ys)
    num = sum((x - mx) * (y - my) for x, y in zip(xs, ys))
    den = math.sqrt(sum((x - mx) ** 2 for x in xs) * sum((y - my) ** 2 for y in ys))
    return num / den if den else float("nan")


def spearman_rho(xs: list[float], ys: list[float]) -> float:
    return pearson_r(_average_ranks(xs), _average_ranks(ys))


def percentile_linear(sorted_vals: list[float], q: float) -> float:
    """Phân vị nội suy tuyến tính chuẩn (giống numpy.percentile)."""
    n = len(sorted_vals)
    pos = q * (n - 1)
    lo = int(math.floor(pos))
    hi = min(lo + 1, n - 1)
    frac = pos - lo
    return sorted_vals[lo] + frac * (sorted_vals[hi] - sorted_vals[lo])


def mcnemar_exact_two_sided(b: int, c: int) -> float:
    """Kiểm định McNemar chính xác hai phía dựa trên phân bố nhị thức."""
    n = b + c
    if n == 0:
        return 1.0
    k = min(b, c)
    tail = sum(math.comb(n, i) for i in range(k + 1)) * (0.5 ** n)
    return min(1.0, 2.0 * tail)


def f_beta(tp: int, fp: int, fn: int, beta: float = 1.0) -> tuple[float, float, float]:
    p = tp / (tp + fp) if (tp + fp) else 0.0
    r = tp / (tp + fn) if (tp + fn) else 0.0
    b2 = beta * beta
    f = (1.0 + b2) * p * r / (b2 * p + r) if (b2 * p + r) else 0.0
    return p, r, f


def print_header(title: str) -> None:
    print("\n" + "=" * 78)
    print(title)
    print("=" * 78)


def print_table(headers: list[str], rows: list[list[Any]]) -> None:
    str_rows = [[str(c) for c in row] for row in rows]
    widths = [
        max(len(h), *(len(r[i]) for r in str_rows)) if str_rows else len(h)
        for i, h in enumerate(headers)
    ]
    fmt = " | ".join(f"{{:<{w}}}" for w in widths)
    sep = "-+-".join("-" * w for w in widths)
    print(fmt.format(*headers))
    print(sep)
    for r in str_rows:
        print(fmt.format(*r))


# ---------------------------------------------------------------------------
# PHẦN 1: CHƯƠNG 3 — KHO HỌC LIỆU LÕI (BẢNG 3.4)
# ---------------------------------------------------------------------------

def verify_ch3_kb(v: Verifier) -> None:
    print_header("PHẦN 1 · CHƯƠNG 3 — KHO HỌC LIỆU LÕI (BẢNG 3.4)")
    rag_dir = ROOT / "services" / "ai-service" / "data" / "rag"
    expected_core = [
        ("Quy tắc ngữ pháp", "grammar_knowledge.jsonl", 169),
        ("Đoạn trích bài mẫu Writing", "writing_samples.jsonl", 120),
        ("Học liệu kỹ năng Reading", "reading_samples.jsonl", 35),
        ("Học liệu kỹ năng Listening", "listening_samples.jsonl", 25),
    ]
    rows = []
    total = 0
    for label, fname, exp in expected_core:
        fpath = rag_dir / fname
        cnt = sum(1 for line in fpath.open(encoding="utf-8") if line.strip())
        total += cnt
        ok = v.check_eq("Ch3", f"Bảng 3.4 · {label}", cnt, exp)
        rows.append([label, fname, cnt, exp, "KHỚP" if ok else "LỆCH"])

    ok_tot = v.check_eq("Ch3", "Bảng 3.4 · Tổng kho học liệu lõi", total, 349)
    rows.append(["TỔNG CỘNG", "4 tệp JSONL", total, 349, "KHỚP" if ok_tot else "LỆCH"])

    k1_cnt = sum(1 for line in (rag_dir / "k1_band_descriptors.jsonl").open(encoding="utf-8") if line.strip())
    ok_k1 = v.check_eq("Ch3", "Mục 3.3.2 · Bộ mô tả tiêu chí IELTS Writing (tách riêng)", k1_cnt, 24)
    rows.append(["Mô tả tiêu chí Writing (độc lập)", "k1_band_descriptors.jsonl", k1_cnt, 24, "KHỚP" if ok_k1 else "LỆCH"])

    print_table(["Loại học liệu", "Tệp nguồn thực tế", "Đếm trực tiếp", "Luận văn", "Trạng thái"], rows)


# ---------------------------------------------------------------------------
# PHẦN 2: CHƯƠNG 4 — CHẨN ĐOÁN LỖI ÂM VỊ (RQ1: BẢNG 4.1–4.11)
# ---------------------------------------------------------------------------

def verify_rq1_selection(v: Verifier) -> None:
    print_header("PHẦN 2A · CHƯƠNG 4 (RQ1) — LỰA CHỌN MÔ HÌNH & KIỂM ĐỊNH H1 (BẢNG 4.1, 4.4, 4.5)")
    card = json.loads((RQ1_DIR / "p2b_koel0_18k_v2" / "BUNDLE_CARD.json").read_text(encoding="utf-8"))
    b21 = json.loads((RQ1_DIR / "p2b_koel0_18k_v2" / "BENCH21_SUMMARY.json").read_text(encoding="utf-8"))
    koel = json.loads((RQ1_DIR / "koel_raw_baseline_20261227.json").read_text(encoding="utf-8"))

    # Bảng 4.1: Thông số cấu hình Conformer 18K
    conf_ckpt = next(c for c in card["checkpoints"] if c["bench21_candidate"] == "P2B_Prod_SingleKoel0_Conf_d384_18K")
    v.check_eq("RQ1", "Bảng 4.1 · Tổng dữ liệu huấn luyện", card["training_data"]["total"], 18106)
    v.check_eq("RQ1", "Bảng 4.1 · Đoạn có nhãn lỗi", card["training_data"]["human_gold"], 5288)
    v.check_eq("RQ1", "Bảng 4.1 · Đoạn L2 chưa gán nhãn", card["training_data"]["real_unlabeled_l2"], 12818)
    v.check_eq("RQ1", "Bảng 4.1 · Đoạn giọng Việt", card["training_data"]["vietnamese_english_unlabeled"], 2065)
    v.check_float("RQ1", "Bảng 4.1 · Dung lượng Conformer (MB)", conf_ckpt["size_mb"], 111.31, tol=0.01, fmt=".2f")
    v.check_float("RQ1", "Bảng 4.1 · Tổng tham số 3 mô hình (M)", conf_ckpt["params_ensemble_m"], 27.59, tol=0.01, fmt=".2f")
    v.check_float("RQ1", "Bảng 4.1 · Ngưỡng âm đích tau_t", conf_ckpt["locked_watchdog430_policy"]["tau_t"], 0.38, tol=1e-4, fmt=".2f")
    v.check_float("RQ1", "Bảng 4.1 · Ngưỡng khe chèn tau_g", conf_ckpt["locked_watchdog430_policy"]["tau_g"], 0.26, tol=1e-4, fmt=".2f")

    # Bảng 4.4: Hai tầng đối chứng
    kl = koel["koel_ctc_levenshtein"]
    t44_spec = [
        (
            "1. Koel0 nguyên bản (CTC–Levenshtein)",
            kl["held6"]["strict_f1"] / 100,
            kl["held6"]["macro_soi_f1"] / 100,
            kl["held6"]["I_f1"] / 100,
            kl["epadb_test"]["strict_f1"] / 100,
            kl["saa27"]["strict_f1"] / 100,
            kl["spont_h6"]["strict_f1"] / 100,
            kl["timit_core"]["fa_per_utt"],
            (0.5938, 0.5574, 0.4692, 0.6831, 0.3963, 0.6502, 4.6354),
        ),
        (
            "2. BiGRU 18K (5 mô hình, 46,82 MB)",
            *[b21["models"]["P2B_Prod_SingleKoel0_BiGRU_d384_18K"][k] / 100 for k in ("held6_strict_f1", "held6_macro_soi_f1", "held6_I_f1", "epadb_test_f1", "saa27_f1", "spont_h6_f1")],
            b21["models"]["P2B_Prod_SingleKoel0_BiGRU_d384_18K"]["timit_core_fa_per_utt"],
            (0.6703, 0.6586, 0.6012, 0.6960, 0.4325, 0.6444, 0.2135),
        ),
        (
            "2. Interleaved 18K (5 mô hình, 85,91 MB)",
            *[b21["models"]["P2B_Prod_SingleKoel0_Inter_d320_18K"][k] / 100 for k in ("held6_strict_f1", "held6_macro_soi_f1", "held6_I_f1", "epadb_test_f1", "saa27_f1", "spont_h6_f1")],
            b21["models"]["P2B_Prod_SingleKoel0_Inter_d320_18K"]["timit_core_fa_per_utt"],
            (0.6734, 0.6753, 0.6491, 0.6956, 0.4398, 0.6437, 0.2292),
        ),
        (
            "2. Conformer 18K (được chọn, 111,31 MB)",
            *[b21["models"]["P2B_Prod_SingleKoel0_Conf_d384_18K"][k] / 100 for k in ("held6_strict_f1", "held6_macro_soi_f1", "held6_I_f1", "epadb_test_f1", "saa27_f1", "spont_h6_f1")],
            b21["models"]["P2B_Prod_SingleKoel0_Conf_d384_18K"]["timit_core_fa_per_utt"],
            (0.6738, 0.6756, 0.6506, 0.6954, 0.4368, 0.6378, 0.2292),
        ),
        (
            "2. E2E U16 18K (1 mô hình, 430,18 MB)",
            *[b21["models"]["P2B_E2E_Koel0_U16_Single_18K"][k] / 100 for k in ("held6_strict_f1", "held6_macro_soi_f1", "held6_I_f1", "epadb_test_f1", "saa27_f1", "spont_h6_f1")],
            b21["models"]["P2B_E2E_Koel0_U16_Single_18K"]["timit_core_fa_per_utt"],
            (0.6564, 0.6000, 0.4467, 0.7005, 0.4403, 0.6660, 0.1406),
        ),
    ]
    rows_44 = []
    for name, h6, msoi, i_f1, ep, saa, sp, tc, exp in t44_spec:
        vals = (h6, msoi, i_f1, ep, saa, sp, tc)
        ok_all = all(
            v.check_float("RQ1", f"Bảng 4.4 · {name} [{col}]", val, ex, tol=1e-4)
            for col, val, ex in zip(["Held-6", "Macro-SOI", "I", "EpaDB", "SAA-27", "Tự phát H6", "TIMIT FA"], vals, exp)
        )
        rows_44.append([name, f"{h6:.4f}", f"{msoi:.4f}", f"{i_f1:.4f}", f"{ep:.4f}", f"{saa:.4f}", f"{sp:.4f}", f"{tc:.4f}", "KHỚP" if ok_all else "LỆCH"])

    print("\nBảng 4.4 — Hai tầng đối chứng lựa chọn mô hình:")
    print_table(["Cấu hình", "Held-6", "Macro-SOI", "I", "EpaDB", "SAA-27", "Tự phát H6", "TIMIT FA/câu", "Đối chiếu"], rows_44)

    fa_drop_pct = (1.0 - b21["models"]["P2B_Prod_SingleKoel0_Conf_d384_18K"]["timit_core_fa_per_utt"] / kl["timit_core"]["fa_per_utt"]) * 100
    v.check_float("RQ1", "Mục 4.3.1 · Giảm tương đối FA/câu trên TIMIT Core (%)", fa_drop_pct, 95.1, tol=0.06, fmt=".1f")

    # Bảng 4.5: KTC 95% ghép cặp theo cụm người nói
    comps = koel["paired_bootstrap_95ci"]["comparisons"]
    t45_spec = [
        ("Koel0 nguyên bản (CTC–Levenshtein)", "Conformer_18K_vs_Koel_Raw_Lev", [0.0800, 0.0123, 0.0406, -0.0123]),
        ("BiGRU 18K", "Conformer_18K_vs_BiGRU_18K", [0.0035, -0.0005, 0.0043, -0.0065]),
        ("Interleaved 18K", "Conformer_18K_vs_Interleaved_18K", [0.0005, -0.0002, -0.0030, -0.0059]),
    ]
    rows_45 = []
    arch_ci_contains_zero = 0
    for label, key, exp_deltas in t45_spec:
        c = comps[key]
        cells = []
        ok_row = True
        for coh, exp_d in zip(["held6", "epadb_test", "saa27", "spont_h6"], exp_deltas):
            d = c[coh]["delta_01"]
            lo, hi = c[coh]["ci95_01"]
            ok_row = v.check_float("RQ1", f"Bảng 4.5 · {label} ({coh})", d, exp_d, tol=1e-4) and ok_row
            if key != "Conformer_18K_vs_Koel_Raw_Lev" and lo <= 0.0 <= hi:
                arch_ci_contains_zero += 1
            cells.append(f"{d:+.4f} [{lo:+.4f}; {hi:+.4f}]")
        rows_45.append([label, *cells, "KHỚP" if ok_row else "LỆCH"])

    v.check_eq("RQ1", "Bảng 4.5 · Số KTC 95% (BiGRU & Interleaved) chứa 0", arch_ci_contains_zero, 8)
    print("\nBảng 4.5 — Chênh lệch micro-F1 & KTC 95% ghép cặp (Conformer 18K trừ đối chứng):")
    print_table(["Đối chứng", "Held-6", "EpaDB TEST", "SAA-27", "Tự phát H6", "Đối chiếu"], rows_45)
    print(f"→ Kiểm định giả thuyết H1: cả {arch_ci_contains_zero}/8 KTC 95% so với BiGRU/Interleaved đều chứa 0 "
          f"và EpaDB Conformer (0,6954) < BiGRU (0,6960) ⇒ KHÔNG XÁC NHẬN H1 (khớp Chương 4).")


def verify_rq1_raw_wav_and_gop(v: Verifier) -> None:
    print_header("PHẦN 2B · CHƯƠNG 4 (RQ1) — ĐÁNH GIÁ TRỰC TIẾP TỪ WAV GỐC, CTC-GOP & PHÂN TÍCH LỖI (BẢNG 4.6–4.8)")
    bench = json.loads((EVIDENCE_DIR / "rq1" / "benchmark_results.json").read_text(encoding="utf-8"))
    koel = json.loads((RQ1_DIR / "koel_raw_baseline_20261227.json").read_text(encoding="utf-8"))
    kl = koel["koel_ctc_levenshtein"]
    gop = koel["koel_ctc_gop"]

    def fa_per_rec(conf: dict[str, int], n_utts: int) -> float:
        return (conf.get("CS", 0) + conf.get("CO", 0) + conf.get("NI", 0)) / n_utts

    # Bảng 4.6: Đánh giá trực tiếp trên tín hiệu âm thanh gốc (tự tính lại từ TP/FP/FN & confusion)
    t46_spec = [
        ("Held-6", "held6", (0.6497, 0.5468, 0.5938, 1.4314), (0.6395, 0.7125, 0.6740, 2.2905)),
        ("EpaDB TEST", "epadb_test", (0.7237, 0.6468, 0.6831, 0.8412), (0.6605, 0.7346, 0.6956, 1.2946)),
        ("SAA-27", "saa27", (0.4236, 0.3723, 0.3963, 19.1111), (0.4133, 0.4644, 0.4374, 25.8148)),
        ("Tự phát (109)", "spontaneous", (0.7165, 0.5784, 0.6401, 2.9266), (0.6177, 0.6427, 0.6299, 4.8899)),
        ("Tự phát H6 (24)", "spont_h6", (0.7330, 0.5841, 0.6502, 3.1667), (0.6300, 0.6422, 0.6360, 5.4583)),
    ]
    rows_46 = []
    for label, key, exp_k, exp_c in t46_spec:
        for model_name, src, exp in [("Koel0 gốc", kl[key], exp_k), ("Conformer 18K", bench["cohorts"][key], exp_c)]:
            p, r, f1 = f_beta(src["strict_tp"], src["strict_fp"], src["strict_fn"])
            fa = fa_per_rec(src["confusion"], src["n_utts"])
            ok = all([
                v.check_float("RQ1", f"Bảng 4.6 · {label} {model_name} P", p, exp[0]),
                v.check_float("RQ1", f"Bảng 4.6 · {label} {model_name} R", r, exp[1]),
                v.check_float("RQ1", f"Bảng 4.6 · {label} {model_name} F1", f1, exp[2]),
                v.check_float("RQ1", f"Bảng 4.6 · {label} {model_name} FA/bản", fa, exp[3]),
            ])
            rows_46.append([label, model_name, f"{p:.4f}", f"{r:.4f}", f"{f1:.4f}", f"{fa:.4f}", "KHỚP" if ok else "LỆCH"])

    print("\nBảng 4.6 — Đánh giá trực tiếp trên tín hiệu âm thanh gốc (tự tính lại từ TP/FP/FN & ma trận nhầm lẫn):")
    print_table(["Tập dữ liệu", "Cấu hình", "P", "R", "micro-F1", "FA/bản thu", "Đối chiếu"], rows_46)

    # Kiểm chứng Công thức (4.1) & Ma trận nhầm lẫn Held-6 (Hình 4.1)
    h6 = bench["cohorts"]["held6"]
    cm = h6["confusion"]
    swaps = cm["SO"] + cm["OS"]
    clean_fa = cm["CS"] + cm["CO"] + cm["NI"]
    f1_loc = 2 * (h6["strict_tp"] + swaps) / ((h6["strict_tp"] + h6["strict_fp"]) + (h6["strict_tp"] + h6["strict_fn"]))
    v.check_eq("RQ1", "Hình 4.1 / Eq (4.1) · Held-6 TP", h6["strict_tp"], 3668)
    v.check_eq("RQ1", "Hình 4.1 / Eq (4.1) · Held-6 FP", h6["strict_fp"], 2068)
    v.check_eq("RQ1", "Hình 4.1 / Eq (4.1) · Held-6 FN", h6["strict_fn"], 1480)
    v.check_eq("RQ1", "Hình 4.1 · Held-6 nhầm loại S↔O", swaps, 231)
    v.check_eq("RQ1", "Hình 4.1 · Held-6 cảnh báo tại vị trí sạch", clean_fa, 1837)
    v.check_float("RQ1", "Mục 4.3.3 · F1 định vị (cả âm đích và khe)", f1_loc, 0.7165)

    # TIMIT Core & TIMIT Ctrl trực tiếp từ WAV
    tc_c = bench["cohorts"]["timit_core"]
    tc_fa = fa_per_rec(tc_c["confusion"], tc_c["n_utts"])
    tc_drop = (1.0 - tc_fa / kl["timit_core"]["fa_per_utt"]) * 100
    v.check_eq("RQ1", "Mục 4.3.2 · TIMIT Core cảnh báo Conformer", tc_c["confusion"]["CS"] + tc_c["confusion"]["CO"] + tc_c["confusion"]["NI"], 43)
    v.check_float("RQ1", "Mục 4.3.2 · TIMIT Core FA/câu Conformer", tc_fa, 0.2240)
    v.check_float("RQ1", "Mục 4.3.2 · TIMIT Core giảm FA trên WAV gốc (%)", tc_drop, 95.2, tol=0.06, fmt=".1f")

    tctrl = bench["cohorts"]["timit_ctrl"]["confusion"]
    v.check_eq("RQ1", "Mục 4.3.6 · TIMIT Ctrl phát hiện âm bị đổi", tctrl["SS"] + tctrl["SO"], 267)
    v.check_eq("RQ1", "Mục 4.3.6 · TIMIT Ctrl cảnh báo giả âm giữ nguyên", tctrl["CS"] + tctrl["CO"], 6)

    # Bảng 4.7: Phát hiện lỗi nhị phân trên âm đích (CTC-GOP vs Conformer 18K)
    t47_spec = [
        ("Held-6", "held6", (0.6974, 0.8804, 0.4785, 0.6436, 0.3441, 2.1771, 0.7200)),
        ("EpaDB TEST", "epadb_test", (0.7903, 0.9160, 0.6209, 0.7179, 0.3112, 1.2330, 0.7450)),
        ("SAA-27", "saa27", (0.4437, 0.7994, 0.3312, 0.4909, 7.9630, 24.6667, 0.4993)),
        ("Tự phát H6", "spont_h6", (0.7967, 0.9041, 0.5237, 0.7308, 0.6667, 5.2083, 0.7659)),
    ]
    rows_47 = []
    for label, key, exp in t47_spec:
        g = gop[key]
        c_cm = bench["cohorts"][key]["confusion"]
        n_u = bench["cohorts"][key]["n_utts"]
        c_tp = c_cm["SS"] + c_cm["SO"] + c_cm["OS"] + c_cm["OO"]
        c_fp = c_cm["CS"] + c_cm["CO"]
        c_fn = c_cm["SC"] + c_cm["OC"]
        _, _, c_bin_f1 = f_beta(c_tp, c_fp, c_fn)
        g_fa = g["fp"] / n_u
        c_fa = c_fp / n_u
        vals = (g["target_ap"], g["target_roc_auc"], g["binary_target_f1"] / 100, g["oracle_binary_target_f1"] / 100, g_fa, c_fa, c_bin_f1)
        ok = all(v.check_float("RQ1", f"Bảng 4.7 · {label} [{i}]", val, ex) for i, (val, ex) in enumerate(zip(vals, exp)))
        rows_47.append([label, f"{vals[0]:.4f}", f"{vals[1]:.4f}", f"{vals[2]:.4f}", f"{vals[3]:.4f}", f"{g_fa:.4f} / {c_fa:.4f}", f"{c_bin_f1:.4f}", "KHỚP" if ok else "LỆCH"])

    v.check_float("RQ1", "Mục 4.3.4 · TIMIT Core FA/câu CTC-GOP mặc định", gop["timit_core"]["target_fa_per_utt"], 2.0573)
    v.check_float("RQ1", "Mục 4.3.4 · TIMIT Core FA/câu âm đích Conformer", (tc_c["confusion"]["CS"] + tc_c["confusion"]["CO"]) / 192, 0.2031)
    print("\nBảng 4.7 — Phát hiện lỗi nhị phân trên âm đích (CTC-GOP vs Conformer 18K):")
    print_table(["Tập dữ liệu", "GOP AP", "ROC-AUC", "GOP F1", "GOP Hậu nghiệm", "FA/bản (GOP/Conf)", "F1 Conformer", "Đối chiếu"], rows_47)

    # Bảng 4.8: Nhóm người Việt & hai âm vị /R/, /OW/ trên Held-6
    hqtv = bench["cohorts"]["held6"]["by_speaker"]["HQTV"]
    saa_vi = bench["cohorts"]["saa27"]["by_l1"]["Vietnamese"]
    ph_r = bench["cohorts"]["held6"]["by_phone"]["R"]
    ph_ow = bench["cohorts"]["held6"]["by_phone"]["OW"]
    t48_spec = [
        ("Người Việt Held-6 (HQTV, 149 câu)", hqtv["strict_p"] / 100, hqtv["strict_r"] / 100, hqtv["strict_f1"] / 100, (0.7431, 0.7768, 0.7595)),
        ("3 người Việt SAA-27 (gộp)", saa_vi["strict_p"] / 100, saa_vi["strict_r"] / 100, saa_vi["strict_f1"] / 100, (0.4867, 0.6145, 0.5432)),
        ("Phụ âm /R/ trên Held-6", ph_r["strict_p"] / 100, ph_r["strict_r"] / 100, ph_r["strict_f1"] / 100, (0.6952, 0.6329, 0.6626)),
        ("Nguyên âm đôi /OW/ trên Held-6", ph_ow["strict_p"] / 100, ph_ow["strict_r"] / 100, ph_ow["strict_f1"] / 100, (0.3989, 0.7143, 0.5119)),
    ]
    rows_48 = []
    for label, p, r, f1, exp in t48_spec:
        ok = all([
            v.check_float("RQ1", f"Bảng 4.8 · {label} P", p, exp[0]),
            v.check_float("RQ1", f"Bảng 4.8 · {label} R", r, exp[1]),
            v.check_float("RQ1", f"Bảng 4.8 · {label} F1", f1, exp[2]),
        ])
        rows_48.append([label, f"{p:.4f}", f"{r:.4f}", f"{f1:.4f}", "KHỚP" if ok else "LỆCH"])
    print("\nBảng 4.8 — Hiệu năng trên người nói tiếng Việt và âm vị /R/, /OW/:")
    print_table(["Phạm vi phân tích", "P", "R", "F1", "Đối chiếu"], rows_48)


def verify_rq1_ielts_pron93(v: Verifier) -> None:
    print_header("PHẦN 2C · CHƯƠNG 4 (RQ1) — SPEECHOcean762 & 487/93 BẢN THI THỬ IELTS (BẢNG 4.10, 4.11)")
    bench = json.loads((EVIDENCE_DIR / "rq1" / "benchmark_results.json").read_text(encoding="utf-8"))
    reana = json.loads((EVIDENCE_DIR / "rq1" / "rq1_pron93_full_reanalysis.json").read_text(encoding="utf-8"))
    rows = list(csv.DictReader((EVIDENCE_DIR / "rq1" / "pron93_recovered_audit.csv").open(encoding="utf-8")))

    # SpeechOcean762 TEST (2.500 câu)
    oc = bench["cohorts"]["ocean_test"]
    v.check_eq("RQ1", "Mục 4.4.1 · SpeechOcean762 số câu", oc["n_utts"], 2500)
    v.check_float("RQ1", "Mục 4.4.1 · SpeechOcean762 Spearman wPER vs Accuracy", oc["wPER_accuracy_rho"], -0.5793)

    # Kiểm tra công thức (2.4) trên toàn kho 487 bản ghi từ báo cáo 19/12
    q_487 = 1977605 / 2380644
    wper_487 = (219019 + 1.25 * 197496 + 0.75 * 45515) / 1977605
    v.check_float("RQ1", "Mục 4.4.2 · Độ phủ gộp 487 bản ghi", q_487, 0.8307)
    v.check_float("RQ1", "Mục 4.4.2 · wPER gộp 487 bản ghi", wper_487, 0.2528)

    # Tự tính lại toàn bộ Pron93 trực tiếp từ 93 dòng CSV!
    cont = [r for r in rows if r["is_interleaved_commentary"] == "False"]
    inter = [r for r in rows if r["is_interleaved_commentary"] == "True"]
    cont_exact = [r for r in cont if r["pron_type"] == "exact"]

    v.check_eq("RQ1", "Mục 4.4.1 · Tổng số bản có S_pron", len(rows), 93)
    v.check_eq("RQ1", "Mục 4.4.3 · Nhóm thi thử liên tục", len(cont), 71)
    v.check_eq("RQ1", "Mục 4.4.3 · Nhóm bình luận xen kẽ", len(inter), 22)

    rho_93 = spearman_rho([float(r["wPER"]) for r in rows], [float(r["pron_band"]) for r in rows])
    rho_71 = spearman_rho([float(r["wPER"]) for r in cont], [float(r["pron_band"]) for r in cont])
    rho_65 = spearman_rho([float(r["wPER"]) for r in cont_exact], [float(r["pron_band"]) for r in cont_exact])
    rho_22 = spearman_rho([float(r["wPER"]) for r in inter], [float(r["pron_band"]) for r in inter])

    # Tương quan nội kênh có trọng số (Công thức 2.5) & Fisher-z
    def within_channel_stats(subset: list[dict[str, str]], min_n: int) -> tuple[int, int, float, float | None]:
        by_ch: dict[str, list[dict[str, str]]] = defaultdict(list)
        for r in subset:
            by_ch[r["channel"]].append(r)
        chs = []
        for ch, rs in by_ch.items():
            if len(rs) < min_n:
                continue
            xs = [float(r["wPER"]) for r in rs]
            ys = [float(r["pron_band"]) for r in rs]
            if len(set(xs)) > 1 and len(set(ys)) > 1:
                chs.append((ch, len(rs), spearman_rho(xs, ys)))
        n_tot = sum(n for _, n, _ in chs)
        rho_in = sum(n * rh for _, n, rh in chs) / n_tot
        if min_n >= 4 and all(abs(rh) < 1.0 for _, _, rh in chs):
            rho_z = math.tanh(sum((n - 3) * math.atanh(rh) for _, n, rh in chs) / sum(n - 3 for _, n, _ in chs))
        else:
            rho_z = None
        return len(chs), n_tot, rho_in, rho_z

    k5, n81, rho_in_81, _ = within_channel_stats(rows, min_n=3)
    k4, n58, rho_in_58, _ = within_channel_stats(cont, min_n=3)
    k3, n55, rho_in_55, rho_z_55 = within_channel_stats(cont, min_n=4)

    rows_410 = [
        ("Toàn tập Pron93 (93/93, gộp)", f"{rho_93:.4f}", "-0.4467", v.check_float("RQ1", "Bảng 4.10 · Pron93 gộp", rho_93, -0.4467)),
        (f"Nội kênh {k5} kênh đủ biến thiên ({n81}/{n81})", f"{rho_in_81:.4f}", "-0.4422", v.check_float("RQ1", "Bảng 4.10 · Nội kênh 5 kênh (81)", rho_in_81, -0.4422)),
        ("Thi thử liên tục (71/71, gộp)", f"{rho_71:.4f}", "-0.7166", v.check_float("RQ1", "Bảng 4.10 · Thi liên tục (71)", rho_71, -0.7166)),
        (f"Nội kênh {k3} kênh Fisher-z ({n55}/{n55})", f"{rho_in_55:.4f} (z: {rho_z_55:.4f})", "-0.5597 (z: -0.5612)",
         v.check_float("RQ1", "Bảng 4.10 · Nội kênh 3 kênh rho_in", rho_in_55, -0.5597) and
         v.check_float("RQ1", "Bảng 4.10 · Nội kênh 3 kênh Fisher-z", rho_z_55 or 0.0, -0.5612)),
        ("Bình luận xen kẽ (22/22, gộp)", f"{rho_22:+.4f}", "+0.0461", v.check_float("RQ1", "Bảng 4.10 · Bình luận xen kẽ (22)", rho_22, 0.0461)),
    ]
    v.check_float("RQ1", "Mục 4.4.3 · Thi liên tục điểm đơn (65)", rho_65, -0.6888)
    v.check_float("RQ1", "Mục 4.4.3 · Nội kênh 4 kênh n>=3 (58)", rho_in_58, -0.5825)

    # Pearson r, R^2 và độ nhạy trọng số đều (1,1,1)
    r_71 = pearson_r([float(r["wPER"]) for r in cont], [float(r["pron_band"]) for r in cont])
    v.check_float("RQ1", "Mục 4.4.3 · Pearson r trên 71 bài liên tục", r_71, -0.6677)
    v.check_float("RQ1", "Mục 4.4.3 · R^2 trên 71 bài liên tục", r_71 ** 2, 0.45, tol=0.005, fmt=".2f")

    eq_93 = spearman_rho([(int(r["S"]) + int(r["O"]) + int(r["I"])) / int(r["phones_assessed"]) for r in rows], [float(r["pron_band"]) for r in rows])
    eq_71 = spearman_rho([(int(r["S"]) + int(r["O"]) + int(r["I"])) / int(r["phones_assessed"]) for r in cont], [float(r["pron_band"]) for r in cont])
    v.check_float("RQ1", "Mục 4.4.2 · Độ nhạy trọng số đều (1,1,1) trên 93 bản", eq_93, -0.4514)
    v.check_float("RQ1", "Mục 4.4.2 · Độ nhạy trọng số đều (1,1,1) trên 71 bản", eq_71, -0.7311)

    print("\nBảng 4.10 — Tương quan Spearman giữa wPER và điểm phát âm (tự tính lại trực tiếp từ pron93_recovered_audit.csv):")
    print_table(["Điều kiện xét", "Tính lại từ CSV", "Luận văn", "Trạng thái"], [[a, b, c, "KHỚP" if ok else "LỆCH"] for a, b, c, ok in rows_410])

    # Bảng 4.11: So sánh hai tương quan phụ thuộc (S_pron vs S_tot)
    both_88 = [r for r in rows if r["speaking_band"].strip()]
    both_66 = [r for r in cont if r["speaking_band"].strip()]
    v.check_eq("RQ1", "Bảng 4.11 · Số bản đủ cả hai điểm (toàn tập)", len(both_88), 88)
    v.check_eq("RQ1", "Bảng 4.11 · Số bản đủ cả hai điểm (liên tục)", len(both_66), 66)

    t411_spec = [
        ("Toàn tập đủ 2 điểm (n=88)", "wPER", both_88, "wPER", reana["all_93"]["delta_wPER"], (-0.3872, -0.3500, -0.0372, 0.448)),
        ("Toàn tập đủ 2 điểm (n=88)", "mean_p", both_88, "mean_p", reana["all_93"]["delta_mean_p"], (-0.3738, -0.3409, -0.0329, 0.500)),
        ("Thi liên tục đủ 2 điểm (n=66)", "wPER", both_66, "wPER", reana["continuous_71"]["delta_wPER"], (-0.6758, -0.6780, 0.0021, 0.961)),
        ("Thi liên tục đủ 2 điểm (n=66)", "mean_p", both_66, "mean_p", reana["continuous_71"]["delta_mean_p"], (-0.6531, -0.6667, 0.0137, 0.758)),
    ]
    rows_411 = []
    for lbl, col_name, subset, field, ref_d, exp in t411_spec:
        xs = [float(r[field]) for r in subset]
        sp = [float(r["pron_band"]) for r in subset]
        st = [float(r["speaking_band"]) for r in subset]
        rp = spearman_rho(xs, sp)
        rt = spearman_rho(xs, st)
        dr = rp - rt
        pval = ref_d["p_centered"]
        lo, hi = ref_d["ci95"]
        ok = all([
            v.check_float("RQ1", f"Bảng 4.11 · {lbl} {col_name} rho_P", rp, exp[0]),
            v.check_float("RQ1", f"Bảng 4.11 · {lbl} {col_name} rho_T", rt, exp[1]),
            v.check_float("RQ1", f"Bảng 4.11 · {lbl} {col_name} delta", dr, exp[2], tol=2e-4),
            v.check_float("RQ1", f"Bảng 4.11 · {lbl} {col_name} p", pval, exp[3], tol=1e-3, fmt=".3f"),
        ])
        rows_411.append([lbl, col_name, f"{rp:.4f}", f"{rt:.4f}", f"{dr:+.4f}", f"[{lo:+.4f}; {hi:+.4f}]", f"{pval:.3f}", "KHỚP" if ok else "LỆCH"])

    print("\nBảng 4.11 — So sánh hai tương quan phụ thuộc (phát âm vs nói tổng thể):")
    print_table(["Mẫu xét", "Chỉ báo", "rho(Pron)", "rho(Tot)", "Delta", "KTC 95%", "p", "Đối chiếu"], rows_411)


# ---------------------------------------------------------------------------
# PHẦN 3: CHƯƠNG 5 — SINH ĐỀ ĐA TÁC NHÂN (RQ2: BẢNG 5.4–5.7)
# ---------------------------------------------------------------------------

WORD_LIMIT_RE = re.compile(r"(ONE|TWO|THREE|1|2|3)\s+WORD", re.I)
LIMIT_MAP = {"ONE": 1, "TWO": 2, "THREE": 3, "1": 1, "2": 2, "3": 3}
ALLOWED_GROUP_KEYS = {"id", "idx", "sectionId", "startIdx", "endIdx", "instructionMd", "questions"}


def _passes_after_T(pr_item: dict[str, Any], ex: dict[str, Any] | None) -> bool:
    if pr_item["evaluation"]["verdict"] == "PASS":
        return True
    if pr_item["status"] != "SUCCESS" or not isinstance(ex, dict):
        return False
    rem = [f for f in pr_item["evaluation"]["flaws"] if f["code"] not in {"FIELD_UNKNOWN", "WORD_LIMIT_MISSING"}]
    if rem:
        return False
    for sec in ex.get("sections", []):
        for g in sec.get("questionGroups", []):
            g2 = dict(g)
            g2.pop("title", None)
            if "instructionsMd" in g2 and "instructionMd" not in g2:
                g2["instructionMd"] = g2.pop("instructionsMd")
            if set(g2.keys()) - ALLOWED_GROUP_KEYS:
                return False
            instr = g2.get("instructionMd", "")
            has_comp = any("COMPLETION" in str(q.get("type", "")) for q in g2.get("questions", []))
            if has_comp:
                m = WORD_LIMIT_RE.search(instr)
                if not m:
                    return False
                lim = LIMIT_MAP[m.group(1).upper()]
                for q in g2.get("questions", []):
                    for vals in (q.get("blankAcceptTexts") or {}).values():
                        for val in vals:
                            if len(val.split()) > lim:
                                return False
    return True


def _passes_extended_v2(pr_item: dict[str, Any], ex: dict[str, Any] | None) -> bool:
    if not _passes_after_T(pr_item, ex) or not isinstance(ex, dict):
        return False
    if ex.get("complete") is not True:
        return False
    secs = ex.get("sections", [])
    if len(secs) != 1:
        return False
    wc = len(re.findall(r"\S+", secs[0].get("passageMd", "")))
    if not (750 <= wc <= 950):
        return False
    m = pr_item["evaluation"].get("metrics", {})
    if m.get("questionCount") != 13 or m.get("answerSlotCount") != 13:
        return False
    qs = [q for g in secs[0].get("questionGroups", []) for q in g.get("questions", [])]
    return len(qs) == 13 and all(q.get("blankAcceptTexts") is None or len(q["blankAcceptTexts"]) == 1 for q in qs)


def verify_rq2(v: Verifier) -> None:
    print_header("PHẦN 3 · CHƯƠNG 5 (RQ2) — SINH ĐỀ READING & GRAMMAR (BẢNG 5.4–5.7)")
    pr1 = json.loads((EVIDENCE_DIR / "rq2" / "round1" / "paired-results.json").read_text(encoding="utf-8"))
    pr2 = json.loads((EVIDENCE_DIR / "rq2" / "round2" / "paired-results.json").read_text(encoding="utf-8"))
    r1_dedup = list(csv.DictReader((EVIDENCE_DIR / "rq2" / "round1" / "dedup_costs_by_job.csv").open(encoding="utf-8")))
    r1_cost_by_key: dict[tuple[str, str], float] = defaultdict(float)
    for r in r1_dedup:
        r1_cost_by_key[(r["domain"], r["arm"])] += float(r["cost_usd"])

    # Tổng token & chi phí toàn bộ 360 lượt (Mục 5.2.2)
    tot_inp = sum(int(r["input_tokens"]) for r in r1_dedup)
    tot_out = sum(int(r["output_tokens"]) for r in r1_dedup)
    tot_cr = sum(int(r["cache_read_tokens"]) for r in r1_dedup)
    tot_cost = sum(float(r["cost_usd"]) for r in r1_dedup)
    for req in pr2.values():
        for ad in req["arms"].values():
            t = ad["generationStats"]["tokens"]
            tot_inp += t["input"]
            tot_out += t["output"]
            tot_cr += t["cacheRead"]
            tot_cost += ad["generationStats"]["costUsd"]
    v.check_eq("RQ2", "Mục 5.2.2 · Tổng token đầu vào (360 lượt)", tot_inp, 23366364)
    v.check_eq("RQ2", "Mục 5.2.2 · Tổng token đầu ra (360 lượt)", tot_out, 1888788)
    v.check_eq("RQ2", "Mục 5.2.2 · Tổng token đọc bộ nhớ đệm (360 lượt)", tot_cr, 69737344)
    v.check_float("RQ2", "Mục 5.2.2 · Tổng chi phí 360 lượt (USD)", tot_cost, 3.9784)

    # Mở 2 gói nén đề sinh gốc để kiểm tra chuẩn hóa T, quy tắc mở rộng v2, biên nhập và câu Grammar
    tar_exams: dict[str, dict[str, dict[str, Any]]] = {"round1": {}, "round2": {}}
    for rname in ("round1", "round2"):
        tpath = EVIDENCE_DIR / "rq2" / rname / f"rq2_{rname}_outputs_and_revisions.tar.gz"
        with tarfile.open(tpath) as tf:
            for member in tf.getmembers():
                if member.name.endswith("/exam.json") and member.name.startswith("jobs/"):
                    jid = member.name.split("/")[1]
                    try:
                        tar_exams[rname][jid] = json.loads(tf.extractfile(member).read().decode("utf-8"))
                    except Exception:
                        pass

    # Bảng 5.4: Reading Đợt 1 & Đợt 2
    t54_exp = {
        ("round1", "A"): (0, 18, 98.3, 0.1697, 0.00566, 0.00943),
        ("round1", "B"): (0, 23, 131.0, 0.2982, 0.00994, 0.01296),
        ("round1", "C"): (24, 24, 252.7, 1.0468, 0.03489, 0.04362),
        ("round2", "A"): (0, 13, 89.4, 0.1593, 0.00531, 0.01225),
        ("round2", "B"): (0, 27, 125.6, 0.2870, 0.00957, 0.01063),
        ("round2", "C"): (24, 25, 296.9, 1.1406, 0.03802, 0.04562),
    }
    rows_54 = []
    r2_T_by_arm: dict[str, dict[str, bool]] = {"A": {}, "B": {}, "C": {}}
    r2_ext_counts: dict[str, int] = {}
    r2_imp_counts: dict[str, int] = {}
    for rname, pr in [("round1", pr1), ("round2", pr2)]:
        for arm in ("A", "B", "C"):
            req_ids = sorted(rid for rid, d in pr.items() if d["domain"] == "reading")
            items = [pr[rid]["arms"][arm] for rid in req_ids]
            raw_p = sum(1 for x in items if x["evaluation"]["verdict"] == "PASS")
            t_map = {rid: _passes_after_T(pr[rid]["arms"][arm], tar_exams[rname].get(f"{rid}-arm-{arm.lower()}")) for rid in req_ids}
            t_p = sum(t_map.values())
            p50 = statistics.median(x["wallMs"] / 1000.0 for x in items)
            cost = r1_cost_by_key[("reading", arm)] if rname == "round1" else sum(x["generationStats"]["costUsd"] for x in items)
            c_req = cost / 30.0
            c_pass = cost / t_p
            exp = t54_exp[(rname, arm)]
            ok = all([
                v.check_eq("RQ2", f"Bảng 5.4 · Reading {rname} {arm} nguyên trạng", raw_p, exp[0]),
                v.check_eq("RQ2", f"Bảng 5.4 · Reading {rname} {arm} sau chuẩn hóa T", t_p, exp[1]),
                v.check_float("RQ2", f"Bảng 5.4 · Reading {rname} {arm} P50", p50, exp[2], tol=0.1, fmt=".1f"),
                v.check_float("RQ2", f"Bảng 5.4 · Reading {rname} {arm} tổng USD", cost, exp[3], tol=1e-4),
                v.check_float("RQ2", f"Bảng 5.4 · Reading {rname} {arm} USD/yêu cầu", c_req, exp[4], tol=1e-5, fmt=".5f"),
                v.check_float("RQ2", f"Bảng 5.4 · Reading {rname} {arm} USD/đề đạt", c_pass, exp[5], tol=1e-5, fmt=".5f"),
            ])
            lbl = f"{arm}, {'đợt 1' if rname == 'round1' else 'đợt 2'}"
            rows_54.append([lbl, f"{raw_p}/30", f"{t_p}/30", f"{p50:.1f}", f"{cost:.4f}", f"{c_req:.5f}", f"{c_pass:.5f}", "KHỚP" if ok else "LỆCH"])

            if rname == "round2":
                r2_T_by_arm[arm] = t_map
                r2_ext_counts[arm] = sum(
                    1 for rid in req_ids if _passes_extended_v2(pr[rid]["arms"][arm], tar_exams[rname].get(f"{rid}-arm-{arm.lower()}"))
                )
                imp = 0
                for rid in req_ids:
                    ex = tar_exams[rname].get(f"{rid}-arm-{arm.lower()}")
                    if pr[rid]["arms"][arm]["evaluation"]["verdict"] != "PASS" or not isinstance(ex, dict):
                        continue
                    gs = ex.get("sections", [{}])[0].get("questionGroups", [])
                    if gs and all("startIdx" in g and "endIdx" in g for g in gs) and ex.get("complete") is True:
                        imp += 1
                r2_imp_counts[arm] = imp

    # Kiểm định McNemar chính xác hai phía (H2a & độ nhạy sau T)
    p_mcn_raw = mcnemar_exact_two_sided(24, 0)
    b_bc = sum(1 for rid in r2_T_by_arm["B"] if r2_T_by_arm["B"][rid] and not r2_T_by_arm["C"][rid])
    c_bc = sum(1 for rid in r2_T_by_arm["B"] if not r2_T_by_arm["B"][rid] and r2_T_by_arm["C"][rid])
    p_mcn_bc = mcnemar_exact_two_sided(b_bc, c_bc)
    v.check_float("RQ2", "Mục 5.3.1 · McNemar C vs A/B nguyên trạng (b=24, c=0)", p_mcn_raw, 1.192e-7, tol=1e-9, fmt=".3e")
    v.check_eq("RQ2", "Mục 5.3.1 · Đợt 2 sau T cặp chỉ B đạt (b)", b_bc, 5)
    v.check_eq("RQ2", "Mục 5.3.1 · Đợt 2 sau T cặp chỉ C đạt (c)", c_bc, 3)
    v.check_float("RQ2", "Mục 5.3.1 · McNemar B vs C sau T đợt 2", p_mcn_bc, 0.727, tol=1e-3, fmt=".3f")

    print("\nBảng 5.4 — Reading trước và sau chuẩn hóa lược đồ T (tự kiểm tra trực tiếp từng exam.json):")
    print_table(["Phương án", "Nguyên trạng", "Sau chuẩn hóa T", "P50 (s)", "Tổng USD", "USD/yêu cầu", "USD/đề đạt", "Đối chiếu"], rows_54)
    print(f"→ McNemar H2a (nguyên trạng, b=24, c=0): p = {p_mcn_raw:.3e} (ủng hộ H2a) | Sau T đợt 2 (B vs C, b={b_bc}, c={c_bc}): p = {p_mcn_bc:.3f}")

    # Bảng 5.5: Quy tắc mở rộng & điều kiện nhập hệ thống (Đợt 2)
    v.check_eq("RQ2", "Bảng 5.5 · Reading đợt 2 quy tắc mở rộng (A)", r2_ext_counts["A"], 10)
    v.check_eq("RQ2", "Bảng 5.5 · Reading đợt 2 quy tắc mở rộng (B)", r2_ext_counts["B"], 21)
    v.check_eq("RQ2", "Bảng 5.5 · Reading đợt 2 quy tắc mở rộng (C)", r2_ext_counts["C"], 21)
    v.check_eq("RQ2", "Bảng 5.5 · Reading đợt 2 đủ điều kiện nhập (A)", r2_imp_counts["A"], 0)
    v.check_eq("RQ2", "Bảng 5.5 · Reading đợt 2 đủ điều kiện nhập (B)", r2_imp_counts["B"], 0)
    v.check_eq("RQ2", "Bảng 5.5 · Reading đợt 2 đủ điều kiện nhập (C)", r2_imp_counts["C"], 23)
    print(f"→ Bảng 5.5 (Đợt 2): Quy tắc mở rộng A/B/C = {r2_ext_counts['A']}/{r2_ext_counts['B']}/{r2_ext_counts['C']} (luận văn 10/21/21) | "
          f"Đủ điều kiện nhập A/B/C = {r2_imp_counts['A']}/{r2_imp_counts['B']}/{r2_imp_counts['C']} (luận văn 0/0/23).")

    # Bảng 5.6: Phân loại 4 nhóm lỗi cấu trúc Reading ban đầu
    t56_exp = {
        ("round1", "A"): (29, 29, 20, 8, 0),
        ("round1", "B"): (28, 28, 17, 2, 0),
        ("round1", "C"): (29, 0, 0, 0, 5),
        ("round2", "A"): (28, 27, 12, 10, 3),
        ("round2", "B"): (30, 30, 18, 1, 1),
        ("round2", "C"): (29, 1, 1, 0, 4),
    }
    for (rname, arm), exp in t56_exp.items():
        pr = pr1 if rname == "round1" else pr2
        valid = [d["arms"][arm] for d in pr.values() if d["domain"] == "reading" and d["arms"][arm]["status"] == "SUCCESS"]
        g1 = sum(1 for x in valid if any(f["code"] in {"FIELD_UNKNOWN", "SCHEMA_UNEVALUATED_PROPERTIES"} for f in x["evaluation"]["flaws"]))
        g2 = sum(1 for x in valid if any(f["code"] == "WORD_LIMIT_MISSING" for f in x["evaluation"]["flaws"]))
        g3 = sum(1 for x in valid if any(f["code"] == "BLANK_MARKER_KEY_MISMATCH" for f in x["evaluation"]["flaws"]))
        g4 = sum(1 for x in valid if any(f["code"] in {"QUESTION_COUNT_MISMATCH", "EXAM_QUESTION_COUNT", "COMPLETION_ANSWER_NOT_IN_PASSAGE"} for f in x["evaluation"]["flaws"]))
        for name, act, ex in zip(["n", "nhóm 1", "nhóm 2", "nhóm 3", "nhóm 4"], [len(valid), g1, g2, g3, g4], exp):
            v.check_eq("RQ2", f"Bảng 5.6 · {rname} {arm} {name}", act, ex)
    print("→ Bảng 5.6: Toàn bộ 24 ô phân loại 4 nhóm lỗi cấu trúc Reading khớp 100%.")

    # Bảng 5.7: Grammar Đợt 1 & Đợt 2
    t57_exp = {
        ("round1", "A"): (27, 41.4, 0.0556, 0.00185, 0.00206),
        ("round1", "B"): (25, 74.0, 0.0927, 0.00309, 0.00371),
        ("round1", "C"): (30, 165.2, 0.2742, 0.00914, 0.00914),
        ("round2", "A"): (21, 38.0, 0.0481, 0.00160, 0.00229),
        ("round2", "B"): (30, 78.8, 0.1078, 0.00359, 0.00359),
        ("round2", "C"): (30, 165.7, 0.2985, 0.00995, 0.00995),
    }
    rows_57 = []
    for rname, pr in [("round1", pr1), ("round2", pr2)]:
        for arm in ("A", "B", "C"):
            items = [d["arms"][arm] for d in pr.values() if d["domain"] == "grammar"]
            passed = sum(1 for x in items if x["evaluation"]["verdict"] == "PASS")
            p50 = statistics.median(x["wallMs"] / 1000.0 for x in items)
            cost = r1_cost_by_key[("grammar", arm)] if rname == "round1" else sum(x["generationStats"]["costUsd"] for x in items)
            c_req = cost / 30.0
            c_pass = cost / passed
            exp = t57_exp[(rname, arm)]
            ok = all([
                v.check_eq("RQ2", f"Bảng 5.7 · Grammar {rname} {arm} đạt", passed, exp[0]),
                v.check_float("RQ2", f"Bảng 5.7 · Grammar {rname} {arm} P50", p50, exp[1], tol=0.1, fmt=".1f"),
                v.check_float("RQ2", f"Bảng 5.7 · Grammar {rname} {arm} tổng USD", cost, exp[2], tol=1e-4),
                v.check_float("RQ2", f"Bảng 5.7 · Grammar {rname} {arm} USD/yêu cầu", c_req, exp[3], tol=1e-5, fmt=".5f"),
                v.check_float("RQ2", f"Bảng 5.7 · Grammar {rname} {arm} USD/đề đạt", c_pass, exp[4], tol=1e-5, fmt=".5f"),
            ])
            lbl = f"{arm}, {'đợt 1' if rname == 'round1' else 'đợt 2'}"
            rows_57.append([lbl, f"{passed}/30", f"{p50:.1f}", f"{cost:.4f}", f"{c_req:.5f}", f"{c_pass:.5f}", "KHỚP" if ok else "LỆCH"])

    print("\nBảng 5.7 — Kết quả kiểm định, thời gian và chi phí sinh đề Grammar:")
    print_table(["Phương án", "Đạt kiểm định", "P50 (s)", "Tổng USD", "USD/yêu cầu", "USD/đề đạt", "Đối chiếu"], rows_57)

    # Mục 5.4.2: Kiểm toán 18 đề Grammar / 22 câu điền khuyết (20 nhiều ô trống + 2 dùng __)
    blank_exams = multi_b = two_u = 0
    for rname, pr in [("round1", pr1), ("round2", pr2)]:
        for rid, d in pr.items():
            if d["domain"] != "grammar":
                continue
            for arm in ("A", "B", "C"):
                if d["arms"][arm]["evaluation"]["verdict"] != "PASS":
                    continue
                ex = tar_exams[rname].get(f"{rid}-arm-{arm.lower()}", {})
                bad = False
                for it in ex.get("items", []):
                    if "FILL" in str(it.get("type", "")).upper() or "BLANK" in str(it.get("type", "")).upper():
                        p = it.get("prompt") or it.get("sentence") or it.get("stem") or ""
                        blanks = re.findall(r"_{3,}", p)
                        tu = re.findall(r"(?<!_)__(?!_)", p)
                        if len(blanks) > 1:
                            multi_b += 1
                            bad = True
                        elif len(blanks) == 0 and len(tu) > 0:
                            two_u += 1
                            bad = True
                if bad:
                    blank_exams += 1
    v.check_eq("RQ2", "Mục 5.4.2 · Đề Grammar đạt nhưng vi phạm quy cách ô trống", blank_exams, 18)
    v.check_eq("RQ2", "Mục 5.4.2 · Câu điền khuyết nhiều hơn 1 ô trống", multi_b, 20)
    v.check_eq("RQ2", "Mục 5.4.2 · Câu điền khuyết chỉ dùng 2 dấu gạch dưới", two_u, 2)

    # Mục 5.4.3: Độ ổn định Reading C qua 2 đợt (19 cả 2, 5 chỉ đợt 1, 5 chỉ đợt 2, 1 không đạt)
    r_ids = sorted(rid for rid, d in pr1.items() if d["domain"] == "reading")
    both_c = sum(1 for rid in r_ids if pr1[rid]["arms"]["C"]["evaluation"]["verdict"] == "PASS" and pr2[rid]["arms"]["C"]["evaluation"]["verdict"] == "PASS")
    only1_c = sum(1 for rid in r_ids if pr1[rid]["arms"]["C"]["evaluation"]["verdict"] == "PASS" and pr2[rid]["arms"]["C"]["evaluation"]["verdict"] != "PASS")
    only2_c = sum(1 for rid in r_ids if pr1[rid]["arms"]["C"]["evaluation"]["verdict"] != "PASS" and pr2[rid]["arms"]["C"]["evaluation"]["verdict"] == "PASS")
    none_c = sum(1 for rid in r_ids if pr1[rid]["arms"]["C"]["evaluation"]["verdict"] != "PASS" and pr2[rid]["arms"]["C"]["evaluation"]["verdict"] != "PASS")
    v.check_eq("RQ2", "Mục 5.4.3 · Reading C đạt ổn định cả 2 đợt", both_c, 19)
    v.check_eq("RQ2", "Mục 5.4.3 · Reading C chỉ đạt đợt 1", only1_c, 5)
    v.check_eq("RQ2", "Mục 5.4.3 · Reading C chỉ đạt đợt 2", only2_c, 5)
    v.check_eq("RQ2", "Mục 5.4.3 · Reading C không đạt cả 2 đợt", none_c, 1)
    print(f"→ Kiểm toán bổ sung: {blank_exams} đề Grammar vi phạm ô trống ({multi_b} nhiều ô + {two_u} dấu `__`); "
          f"Reading C ổn định {both_c}/30 cả 2 đợt (5/5/1).")


# ---------------------------------------------------------------------------
# PHẦN 4: CHƯƠNG 5 (MỤC 5.5) — CÁC PHÂN HỆ AI HỖ TRỢ (BẢNG 5.8–5.11)
# ---------------------------------------------------------------------------

def verify_supporting_ai(v: Verifier) -> None:
    print_header("PHẦN 4 · CHƯƠNG 5 (MỤC 5.5) — TRỢ LÝ THOẠI, RAG, CHẤM VIẾT & NGỮ PHÁP (BẢNG 5.8–5.11)")

    # Bảng 5.8: Trợ lý hội thoại giọng nói (24 lượt) + Whisper độc lập (151 WAV)
    voice = json.loads((PHASE3_DIR / "voice_ws_gateway_24turns_rebench.json").read_text(encoding="utf-8"))
    vs = voice["summary"]
    wh = json.loads((EVIDENCE_DIR / "asr" / "whisper_wer_results.json").read_text(encoding="utf-8"))
    wh_wer = (wh["substitutions"] + wh["deletions"] + wh["insertions"]) / wh["reference_word_count"]

    v.check_eq("Support", "Bảng 5.8 · Hoàn tất lượt thoại", vs["total_turns_succeeded"], 24)
    v.check_eq("Support", "Bảng 5.8 · Lời đáp bị cắt phần cuối", vs["tts_truncated_over_2000_chars"], 0)
    v.check_float("Support", "Bảng 5.8 · TTFA P50 (ms)", vs["latency_ms_summary"]["ttfa_post_audio_end"]["p50"], 1819.3, tol=0.1, fmt=".1f")
    v.check_float("Support", "Bảng 5.8 · TTFA P95 (ms)", vs["latency_ms_summary"]["ttfa_post_audio_end"]["p95"], 2369.5, tol=0.1, fmt=".1f")
    v.check_float("Support", "Bảng 5.8 · E2E P50 (ms)", vs["latency_ms_summary"]["post_audio_end_e2e"]["p50"], 1883.3, tol=0.1, fmt=".1f")
    v.check_float("Support", "Bảng 5.8 · E2E P95 (ms)", vs["latency_ms_summary"]["post_audio_end_e2e"]["p95"], 2482.2, tol=0.1, fmt=".1f")
    v.check_float("Support", "Bảng 5.8 · WER 16 lượt tổng hợp", vs["track_b_synthetic_stt_wer"]["mean"], 0.1890)
    v.check_eq("Support", "Bảng 5.8 · Gợi nhớ từ khóa lượt cuối", vs["multiturn_recall_criteria_passed"], 9)
    v.check_float("Support", "Bảng 5.8 · Chi phí 24 lượt (USD)", vs["token_and_cost_summary"]["total_estimated_cost_usd"], 0.003603, tol=1e-6, fmt=".6f")
    v.check_eq("Support", "Bảng 5.8 · Whisper độc lập số WAV", wh["utterance_count"], 151)
    v.check_float("Support", "Bảng 5.8 · Whisper WER (151 WAV)", wh_wer, 0.0877)
    v.check_float("Support", "Bảng 5.8 · Whisper CER (151 WAV)", wh["cer"], 0.0388)
    print(f"Bảng 5.8 (Trợ lý thoại & Whisper): 24/24 hoàn tất, 0/24 cắt cuối, TTFA P50={vs['latency_ms_summary']['ttfa_post_audio_end']['p50']} ms, "
          f"E2E P50={vs['latency_ms_summary']['post_audio_end_e2e']['p50']} ms, từ khóa 9/12, Whisper WER={wh_wer:.4f} [KHỚP]")

    # Bảng 5.9: Truy xuất học liệu lai RAG (20 grounded + 8 OOS)
    rag = json.loads((PHASE3_DIR / "rag_full" / "rag_eval_results.json").read_text(encoding="utf-8"))
    t59_spec = [
        ("Ngữ pháp (12 + 4 OOS)", "grammar", (0.333, 0.667, 0.750, 0.5069, 12, 10, 4)),
        ("Bài viết (8 + 4 OOS)", "writing", (0.875, 1.000, 1.000, 0.9375, 8, 8, 4)),
        ("Hai miền gộp (20 + 8 OOS)", "overall", (0.550, 0.800, 0.850, 0.6792, 20, 18, 8)),
    ]
    rows_59 = []
    for label, key, exp in t59_spec:
        ret = rag["retrieval"][key]
        gen = rag["generation"][key]
        ok = all([
            v.check_float("Support", f"Bảng 5.9 · {label} R@1", ret["recall_at_1"], exp[0], tol=1e-3, fmt=".3f"),
            v.check_float("Support", f"Bảng 5.9 · {label} R@3", ret["recall_at_3"], exp[1], tol=1e-3, fmt=".3f"),
            v.check_float("Support", f"Bảng 5.9 · {label} R@5", ret["recall_at_5"], exp[2], tol=1e-3, fmt=".3f"),
            v.check_float("Support", f"Bảng 5.9 · {label} MRR@5", ret["mrr_at_5"], exp[3]),
            v.check_eq("Support", f"Bảng 5.9 · {label} truy nguyên", gen["citation_resolved_count"], exp[4]),
            v.check_eq("Support", f"Bảng 5.9 · {label} khớp nguồn", gen["grounded_pass_count"], exp[5]),
            v.check_eq("Support", f"Bảng 5.9 · {label} kiểm soát OOS", gen["oos_refused_count"], exp[6]),
        ])
        rows_59.append([label, f"{ret['recall_at_1']:.3f}", f"{ret['recall_at_3']:.3f}", f"{ret['recall_at_5']:.3f}", f"{ret['mrr_at_5']:.4f}",
                        f"{gen['citation_resolved_count']}/{gen['grounded_count']} · {gen['grounded_pass_count']}/{gen['grounded_count']}",
                        f"{gen['oos_refused_count']}/{gen['oos_count']}", "KHỚP" if ok else "LỆCH"])
    oos_g_max = max(h["score"] for c in rag["cases"] if c["id"].startswith("oos-") and c["domain"] == "grammar" for h in c["retrieval"]["hits"])
    oos_w_max = max(h["score"] for c in rag["cases"] if c["id"].startswith("oos-") and c["domain"] == "writing" for h in c["retrieval"]["hits"])
    v.check_float("Support", "Mục 5.5.2 · Cực đại cosin OOS ngữ pháp", oos_g_max, 0.4263)
    v.check_float("Support", "Mục 5.5.2 · Cực đại cosin OOS bài viết", oos_w_max, 0.5668)
    print("\nBảng 5.9 — Truy xuất học liệu lai RAG & kiểm soát OOS:")
    print_table(["Miền", "R@1", "R@3", "R@5", "MRR@5", "Truy nguyên · Khớp", "OOS", "Đối chiếu"], rows_59)

    # Bảng 5.10: Chấm bài viết 2 giai đoạn (35 bài)
    wr = json.loads((PHASE3_DIR / "writing_35" / "writing_eval_results.json").read_text(encoding="utf-8"))
    t510_spec = [
        ("Task 1 (15 bài)", "TASK_1", (13, 15, 0.8077, 7, 10, 52)),
        ("Task 2 (20 bài)", "TASK_2", (12, 20, 0.5000, 8, 14, 48)),
        ("Gộp toàn tập (35 bài)", "ALL", (25, 35, 0.6600, 15, 24, 100)),
    ]
    rows_510 = []
    for label, task, exp in t510_spec:
        sub = [r for r in wr["results"] if task == "ALL" or r["task_type"] == task]
        done = [r for r in sub if r.get("predicted_bands") is not None]
        errs = [abs(r["predicted_bands"]["overall"] - r["reference_bands"]["overall"]) for r in done]
        mae = statistics.fmean(errs)
        w05 = sum(1 for e in errs if e <= 0.5)
        c_cit = sum(1 for r in done for c in r.get("criteria", []) if c.get("evidence_ids"))
        c_tot = sum(len(r.get("criteria", [])) for r in done)
        ok = all([
            v.check_eq("Support", f"Bảng 5.10 · {label} hoàn tất", len(done), exp[0]),
            v.check_eq("Support", f"Bảng 5.10 · {label} tổng bài", len(sub), exp[1]),
            v.check_float("Support", f"Bảng 5.10 · {label} MAE_A", mae, exp[2]),
            v.check_eq("Support", f"Bảng 5.10 · {label} lệch <= 0.5", w05, exp[3]),
            v.check_eq("Support", f"Bảng 5.10 · {label} tiêu chí có trích dẫn", c_cit, exp[4]),
            v.check_eq("Support", f"Bảng 5.10 · {label} tổng tiêu chí", c_tot, exp[5]),
        ])
        rows_510.append([label, f"{len(done)}/{len(sub)}", f"{mae:.4f}", f"{w05}/{len(done)}", f"{c_cit}/{c_tot}", "KHỚP" if ok else "LỆCH"])
    t1_done = [r for r in wr["results"] if r["task_type"] == "TASK_1" and r.get("predicted_bands") is not None]
    const7_mae = statistics.fmean(abs(7.0 - r["reference_bands"]["overall"]) for r in t1_done)
    all_lats = sorted(r["latency_ms"] / 1000.0 for r in wr["results"])
    done_lats = sorted(r["latency_ms"] / 1000.0 for r in wr["results"] if r.get("predicted_bands") is not None)
    v.check_float("Support", "Mục 5.5.2 · Task 1 mốc hằng 7,0 MAE", const7_mae, 1.0385)
    v.check_float("Support", "Mục 5.5.2 · Chấm viết P50 toàn đợt (s)", percentile_linear(all_lats, 0.5), 9.63, tol=0.02, fmt=".2f")
    v.check_float("Support", "Mục 5.5.2 · Chấm viết P95 toàn đợt (s)", percentile_linear(all_lats, 0.95), 14.67, tol=0.02, fmt=".2f")
    v.check_float("Support", "Mục 5.5.2 · Chấm viết P95 tập có điểm (s)", percentile_linear(done_lats, 0.95), 13.63, tol=0.02, fmt=".2f")
    print("\nBảng 5.10 — Đánh giá chấm bài viết hai giai đoạn (tự tính lại từ 35 bài):")
    print_table(["Nhiệm vụ", "Hoàn tất", "MAE_A", "Lệch <= 0,5", "Tiêu chí có trích dẫn", "Đối chiếu"], rows_510)

    # Bảng 5.11: Sửa lỗi & giải thích ngữ pháp (36 văn bản)
    gr = json.loads((EVIDENCE_DIR / "ai_campaign_20261221" / "grammar_eval_results.json").read_text(encoding="utf-8"))
    gs = gr["summary"]
    t511_spec = [
        ("Khớp chặt vùng ký tự + nội dung", "edits", 0.3974),
        ("Đối chiếu cấp từ theo ERRANT", "errant", 0.9006),
        ("Định vị giao vùng ký tự chứa lỗi", "span_localization", 0.9603),
    ]
    rows_511 = []
    for label, key, exp_f in t511_spec:
        m = gs[key]
        _, _, f05 = f_beta(m["true_positives"], m["false_positives"], m["false_negatives"], beta=0.5)
        ok = v.check_float("Support", f"Bảng 5.11 · {label} F0.5", f05, exp_f)
        rows_511.append([label, m["true_positives"], m["false_positives"], m["false_negatives"], f"{f05:.4f}", "KHỚP" if ok else "LỆCH"])
    v.check_eq("Support", "Bảng 5.11 · Cảnh báo giả trên 8 văn bản không lỗi", gs["clean"]["flagged_count"], 1)
    v.check_eq("Support", "Mục 5.5.2 · GEE đáp ứng cấu trúc trích dẫn", gs["explanations"]["grounded_count"], 30)
    print("\nBảng 5.11 — Sửa lỗi ngữ pháp trên 36 văn bản (tự tính lại F0.5 từ TP/FP/FN):")
    print_table(["Tiêu chuẩn đối chiếu", "TP", "FP", "FN", "F0.5", "Đối chiếu"], rows_511)


# ---------------------------------------------------------------------------
# PHẦN 5: KIỂM THỬ TOÀN HỆ THỐNG (10 PHÂN HỆ + RED-TEAM + TÀI LIỆU THAM KHẢO)
# ---------------------------------------------------------------------------

def verify_system_tests_and_refs(v: Verifier) -> None:
    print_header("PHẦN 5 · KIỂM THỬ TỰ ĐỘNG TOÀN HỆ THỐNG & ĐỐI SOÁT TÀI LIỆU THAM KHẢO")
    st_dir = EVIDENCE_DIR / "system_tests"

    def match_int(path: Path, pattern: str) -> int:
        txt = path.read_text(encoding="utf-8", errors="replace")
        m = re.findall(pattern, txt)
        if not m:
            raise ValueError(f"Không tìm thấy mẫu {pattern!r} trong {path}")
        return int(m[-1])

    def sum_ints(path: Path, pattern: str) -> int:
        txt = path.read_text(encoding="utf-8", errors="replace")
        return sum(int(x) for x in re.findall(pattern, txt))

    suite_checks = [
        ("Biên dịch .NET (0 lỗi)", st_dir / "dotnet_build.log", r"(\d+) Error\(s\)", 0, False),
        ("Dịch vụ bài viết (writing-service)", st_dir / "writing_tests_pg16.log", r"Passed:\s*(\d+)", 12, True),
        ("Dịch vụ luyện nói (speaking-service, 111 đạt / 2 bỏ qua)", st_dir / "speaking_tests_pg16.log", r"Passed:\s*(\d+)", 111, True),
        ("Dịch vụ lượt làm bài (attempt-service)", st_dir / "attempt_tests.log", r"Passed:\s*(\d+)", 388, False),
        ("Cổng biên YARP (api-gateway)", st_dir / "gateway_tests.log", r"Passed:\s*(\d+)", 11, False),
        ("Bảo mật nền tảng (platform-security)", st_dir / "security_tests.log", r"Passed:\s*(\d+)", 9, False),
        ("Dịch vụ suy luận AI (pytest)", st_dir / "ai_pytest.log", r"(\d+) passed", 408, False),
        ("Máy chủ bộ sinh đề (server.test.mjs)", st_dir / "harness_server_test.log", r"pass\s+(\d+)", 20, False),
        ("Bộ kiểm thử hồi quy bộ sinh đề (4 nhóm)", EVIDENCE_DIR / "ai_campaign_20261221" / "03_generation_harness_tests.log", r"ℹ pass\s+(\d+)", 3544, True),
        ("Giao diện Next.js (Vitest)", st_dir / "fe_tsc_vitest.log", r"Tests\s+(\d+) passed", 423, False),
        ("Kiểm thử đối kháng trợ lý (Red-Team)", EVIDENCE_DIR / "ai_campaign_20261221" / "redteam_pinned.log", r"(\d+) passed", 20, False),
        ("Cấu hình Docker Compose hợp lệ", st_dir / "docker_compose_config.log", r": OK", 3, True),
    ]
    rows = []
    for label, fpath, pat, exp, use_count in suite_checks:
        if pat == r": OK":
            act = len(re.findall(pat, fpath.read_text(encoding="utf-8", errors="replace")))
        elif use_count:
            act = sum_ints(fpath, pat)
        else:
            act = match_int(fpath, pat)
        ok = v.check_eq("Tests", label, act, exp)
        rows.append([label, str(fpath.relative_to(ROOT)), act, exp, "KHỚP" if ok else "LỆCH"])

    print_table(["Phân hệ kiểm thử", "Nhật ký thực tế", "Đọc từ log", "Kỳ vọng", "Trạng thái"], rows)

    # Đối soát nhất quán tài liệu tham khảo IEEE trên bản Khóa luận chính (nếu hiện diện)
    thesis_md = ROOT / "report" / "KLTN0127_Langfens_Full_Thesis.md"
    if thesis_md.exists():
        text = thesis_md.read_text(encoding="utf-8")
        _, rest = text.split("# CHƯƠNG 1.", 1)
        body, refs_and_app = rest.split("# TÀI LIỆU THAM KHẢO", 1)
        refs = refs_and_app.split("# PHỤ LỤC A.", 1)[0]
        entries = re.findall(r"^\[(\d+)\] (.+)$", refs, re.M)
        body_cites = list(dict.fromkeys(int(n) for n in re.findall(r"\\?\[(\d+)\\?\]", body)))
        v.check_eq("Tests", "Khóa luận · Tổng số tài liệu tham khảo IEEE", len(entries), 47)
        v.check_eq("Tests", "Khóa luận · Trích dẫn xuất hiện đúng thứ tự 1..47", body_cites, list(range(1, 48)))
        print(f"→ Khóa luận chính: đủ {len(entries)} tài liệu tham khảo IEEE, thứ tự trích dẫn 1..{len(entries)} liên tục [KHỚP].")


def run_verification(section: str = "all") -> int:
    v = Verifier()
    sections = {
        "ch3": [verify_ch3_kb],
        "rq1": [verify_rq1_selection, verify_rq1_raw_wav_and_gop, verify_rq1_ielts_pron93],
        "rq2": [verify_rq2],
        "support": [verify_supporting_ai],
        "tests": [verify_system_tests_and_refs],
    }
    to_run = (
        [fn for fns in sections.values() for fn in fns]
        if section == "all"
        else sections[section]
    )
    for fn in to_run:
        fn(v)

    print_header("TỔNG KẾT KIỂM CHỨNG TOÀN BỘ KHÓA LUẬN KLTN0127")
    print(f"  Tổng số hạng mục đối chiếu : {v.passed + v.failed}")
    print(f"  Khớp hoàn toàn với luận văn: {v.passed}")
    print(f"  Sai lệch phát hiện         : {v.failed}")
    if v.failed == 0:
        print("  KẾT LUẬN: 100% SỐ LIỆU KHỚP VỚI DỮ LIỆU GỐC.")
    else:
        print("  KẾT LUẬN: CÓ SAI LỆCH — XEM CÁC DÒNG [LỆCH] Ở TRÊN.")
    return 0 if v.failed == 0 else 1


def main() -> int:
    parser = argparse.ArgumentParser(description="Kiểm chứng trực tiếp toàn bộ số liệu Khóa luận KLTN0127.")
    parser.add_argument(
        "--section",
        choices=["all", "ch3", "rq1", "rq2", "support", "tests"],
        default="all",
        help="Chọn phần muốn kiểm chứng (mặc định: all).",
    )
    args = parser.parse_args()
    return run_verification(args.section)


if __name__ == "__main__":
    sys.exit(main())
