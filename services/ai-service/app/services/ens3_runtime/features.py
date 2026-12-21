"""Acoustic features and tensor dimensions used by the three ENS3 heads."""

from typing import Dict, Tuple

import numpy as np
import torch

from .alignment import ALLOPHONE_TOKEN_IDS, ARPA_39, CTX_BOS_ID, CTX_EOS_ID, PHONE_TO_ID, ctc_viterbi_align_allophone_aware

XLSR_SELECTED_LAYERS: Tuple[int, ...] = (12, 15, 18, 20, 22, 24)


NUM_XLSR_LAYERS: int = len(XLSR_SELECTED_LAYERS)


CONTINUOUS_SCALAR_NAMES: Tuple[str, ...] = (
    "vit_dur_log",
    "norm_vit_dur",
    "gap_prev_norm",
    "gap_next_norm",
    "is_bos",
    "is_eos",
    "rel_pos",
    "can_lp_vit_max",
    "can_lp_vit_mean",
    "blank_lp_vit_mean",
    "other_lp_vit_max",
    "frame_margin_vit",
    "entropy_vit_mean",
)


GAP_SCALAR_NAMES: Tuple[str, ...] = (
    "gap_dur_log",
    "gap_dur_norm",
    "gap_other_nonblank_lp_max",   # max non-blank log-prob EXCLUDING left/right canonical allophones!
    "gap_any_nonblank_lp_max",
    "gap_blank_lp_mean",
    "gap_entropy_mean",
    "is_utt_start",
    "is_utt_end",
)


NUM_REALIZED_CLASSES = len(ARPA_39) + 1  # 39 ARPAbet phones + <DEL> (39)

GAP_KEYS = {"h_gap", "lp_gap_mean", "lp_gap_max", "gap_scalars"}

LP_OFFSETS = np.arange(-4, 5, dtype=np.int32)  # 9 frames (-80..+80 ms)


H_WIN_OFFSETS = np.arange(-2, 3, dtype=np.int32)  # 5 consecutive frames (-40..+40 ms)


H_WIN_SIZE = len(H_WIN_OFFSETS)


def pool_features_codefix(h: np.ndarray, lp: np.ndarray, phones, *, spans=None) -> Dict[str, np.ndarray]:
    """Label-free feature pooling keeping exact V2 Viterbi spans + 5-frame h_win."""
    T, L = len(lp), len(phones)
    if h.ndim != 3 or len(h) != T or not L or not T or lp.shape[1] != 79:
        raise ValueError("Frame/slot shape mismatch")
    if spans is None:
        spans, _ = ctc_viterbi_align_allophone_aware(lp, phones)
    s, e, peaks = np.asarray(spans).T
    norm = max(T / L, 1e-3)
    ids = [PHONE_TO_ID[p] for p in phones]

    t_lp_win = np.clip(peaks[:, None] + LP_OFFSETS[None, :], 0, T - 1)
    t_h_win = np.clip(peaks[:, None] + H_WIN_OFFSETS[None, :], 0, T - 1)

    h_peak = h[peaks]  # (L, 6, 1024) fp16 — exact CTC peak preserved
    h_win = h[t_h_win]  # (L, 5, 6, 1024) fp16 — 5 consecutive frames
    lp_win = lp[t_lp_win].astype(np.float16)
    lp_vit = np.stack([lp[a : b + 1].mean(0).astype(np.float16) for a, b in zip(s, e)])

    ent = -np.sum(np.exp(lp) * lp, axis=-1)
    tokens = np.arange(lp.shape[1])
    lp_by_phone = {}
    for p in set(phones):
        can = ALLOPHONE_TOKEN_IDS[p]
        other = (tokens != 0) & ~np.isin(tokens, can)
        lp_by_phone[p] = (
            lp[:, can[0]] if len(can) == 1 else lp[:, list(can)].max(1),
            lp[:, other].max(1),
        )

    target_sc = []
    for i, (vs, ve, _) in enumerate(spans):
        z = slice(vs, ve + 1)
        a, b = lp_by_phone[phones[i]]
        mx = a[z].max()
        omx = b[z].max()
        target_sc.append(
            [
                np.log1p(ve - vs + 1),
                (ve - vs + 1) / norm,
                (vs - (e[i - 1] if i else 0)) / norm,
                ((s[i + 1] if i + 1 < L else T - 1) - ve) / norm,
                float(not i),
                float(i == L - 1),
                i / max(L - 1, 1),
                mx,
                a[z].mean(),
                lp[z, 0].mean(),
                omx,
                omx - mx,
                ent[z].mean(),
            ]
        )

    hh, mean_g, mx_g, gsc = [], [], [], []
    for k in range(L + 1):
        a = int(e[k - 1] + 1) if k else 0
        b = int(s[k] - 1) if k < L else T - 1
        duration = max(0, b - a + 1)
        if duration > 0:
            gs, ge = a, b
        else:
            bridge = int(e[k - 1]) if k else int(s[0])
            gs, ge = max(0, bridge - 1), min(T - 1, bridge + 1)
        span = lp[gs : ge + 1]
        hh.append(h[gs : ge + 1].astype(np.float32).mean(0).astype(np.float16))
        mean_g.append(span.mean(0))
        mx_g.append(span.max(0))
        excl = {0}
        if k:
            excl.update(ALLOPHONE_TOKEN_IDS[phones[k - 1]])
        if k < L:
            excl.update(ALLOPHONE_TOKEN_IDS[phones[k]])
        if not k:
            excl.add(64)
        comp = ~np.isin(tokens, list(excl))
        gsc.append(
            [
                np.log1p(duration),
                duration / norm,
                float(span[:, comp].max()),
                float(span[:, 1:].max()),
                float(span[:, 0].mean()),
                float(ent[gs : ge + 1].mean()),
                float(k == 0),
                float(k == L),
            ]
        )

    return {
        "h_peak": h_peak,
        "h_win": h_win,
        "lp_win": lp_win,
        "lp_vit": lp_vit,
        "phone_ids": np.asarray(ids, dtype=np.int64),
        "prev_phone_ids": np.asarray([CTX_BOS_ID, *ids[:-1]], dtype=np.int64),
        "next_phone_ids": np.asarray([*ids[1:], CTX_EOS_ID], dtype=np.int64),
        "target_scalars": np.asarray(target_sc, dtype=np.float32),
        "h_gap": np.asarray(hh, dtype=np.float16),
        "lp_gap_mean": np.asarray(mean_g, dtype=np.float16),
        "lp_gap_max": np.asarray(mx_g, dtype=np.float16),
        "gap_scalars": np.asarray(gsc, dtype=np.float32),
    }


def scale_lp(lp: torch.Tensor) -> torch.Tensor:
    """Map raw log-probs (~[-30, 0]) into well-scaled [prob, clamped_lp/10] in [-1, 1]."""
    return torch.cat([lp.exp(), lp.clamp(min=-10.0, max=0.0) * 0.1], dim=-1)


def pool_features_with_hvit(h: np.ndarray, lp: np.ndarray, phones, *, spans=None) -> Dict[str, np.ndarray]:
    """Same exact features as pool_features_codefix plus h_vit for iso_no_hwin (runs Viterbi at most once)."""
    if spans is None:
        spans, _ = ctc_viterbi_align_allophone_aware(lp, phones)
    feat = pool_features_codefix(h, lp, phones, spans=spans)
    s, e, _ = np.asarray(spans).T
    feat["h_vit"] = np.stack(
        [h[a : b + 1].astype(np.float32).mean(0).astype(np.float16) for a, b in zip(s, e)]
    )
    return feat
