"""Phone vocabulary and allophone-aware CTC alignment used by the frozen bundle."""

from typing import Dict, List, Sequence, Tuple

import numpy as np

ALLOPHONE_TOKEN_IDS: Dict[str, Tuple[int, ...]] = {
    "AA": (56, 60, 37),           # ɑ, ɑ̃, ɒ
    "AE": (35, 76),               # æ, æ̃
    "AH": (52, 12, 13, 14, 63),   # ʌ, ə, ə̥, ə̃, ɨ
    "AO": (34, 37),               # ɔ, ɒ
    "AW": (62,),                  # aʊ
    "AY": (50, 51),               # aɪ, aɪ̃
    "B": (27,),                   # b
    "CH": (71,),                  # tʃ
    "D": (15, 38, 39),            # d, ɾ, ɾ̃
    "DH": (47,),                  # ð
    "EH": (16, 65),               # ɛ, ɛ̃
    "ER": (74, 70, 49),           # ɚ, ɝ, ɜ
    "EY": (44,),                  # eɪ
    "F": (29,),                   # f
    "G": (48,),                   # ɡ
    "HH": (41, 73),               # h, ɦ
    "IH": (9, 63),                # ɪ, ɨ
    "IY": (19, 10, 20),           # i, ĩ, ĩ
    "JH": (58,),                  # dʒ
    "K": (18, 68),                # k, kʰ
    "L": (11, 59),                # l, l̩
    "M": (21, 78),                # m, m̩
    "N": (4, 55, 39),             # n, n̩, ɾ̃
    "NG": (45, 46),               # ŋ, ŋ̍
    "OW": (24, 23, 54),           # oʊ, oʊ̃, əʊ
    "OY": (66,),                  # ɔɪ
    "P": (25, 72),                # p, pʰ
    "R": (69,),                   # ɹ
    "S": (6,),                    # s
    "SH": (40, 7),                # ʃ, sʰ
    "T": (5, 38, 39, 64, 43),     # t, ɾ, ɾ̃, ʔ, θʰ
    "TH": (42, 43),               # θ, θʰ
    "UH": (36, 77),               # ʊ, ʊ̃
    "UW": (32, 75),               # u, ʉ
    "V": (28,),                   # v
    "W": (33,),                   # w
    "Y": (30,),                   # j
    "Z": (26,),                   # z
    "ZH": (57,),                  # ʒ
}

ARPA_39 = tuple(sorted(ALLOPHONE_TOKEN_IDS))
PHONE_TO_ID: Dict[str, int] = {p: i for i, p in enumerate(ARPA_39)}


CTX_BOS_ID = len(ARPA_39)      # 39


CTX_EOS_ID = len(ARPA_39) + 1  # 40


WINDOW_RADIUS = 4


WINDOW_SIZE = 2 * WINDOW_RADIUS + 1  # 9 frames (-4..+4, +/-80 ms around aligned peak)

TYPO_ALIASES = {
    "Z_": "Z", "D_": "D", "Y_": "Y", "W`": "W", "V``": "V",
    "ER)": "ER", "AH)": "AH", "AA*": "AA"
}


def normalize_canonical_phone(phone_raw: str) -> str:
    p = TYPO_ALIASES.get(phone_raw, phone_raw)
    if p == "AX":
        p = "AH"
    if p not in PHONE_TO_ID:
        raise ValueError(f"Unsupported canonical phone {phone_raw!r} -> {p!r}")
    return p


def ctc_viterbi_align_allophone_aware(
    lp: np.ndarray,
    canonical_phones: Sequence[str],
) -> Tuple[List[Tuple[int, int, int]], bool]:
    """Forced CTC Viterbi alignment using ALLOPHONE_TOKEN_IDS for all 39 English phones."""
    T = int(lp.shape[0])
    L = len(canonical_phones)
    if L == 0:
        return [], False

    norm_phones = [normalize_canonical_phone(p) for p in canonical_phones]

    def _uniform_fallback() -> Tuple[List[Tuple[int, int, int]], bool]:
        spans: List[Tuple[int, int, int]] = []
        for i in range(L):
            c = min(T - 1, max(0, int(round((i + 0.5) * T / max(L, 1)))))
            spans.append((c, c, c))
        return spans, True

    if T < L:
        return _uniform_fallback()

    emit_pos = np.empty((T, L), dtype=np.float64)
    for i, p in enumerate(norm_phones):
        ids = ALLOPHONE_TOKEN_IDS[p]
        if len(ids) == 1:
            emit_pos[:, i] = lp[:, ids[0]]
        else:
            emit_pos[:, i] = np.max(lp[:, list(ids)], axis=1)

    S = 2 * L + 1
    state_emit = np.empty((T, S), dtype=np.float64)
    state_emit[:, 0::2] = lp[:, 0:1]
    state_emit[:, 1::2] = emit_pos

    can_skip2 = np.zeros(S - 2, dtype=bool)
    for i in range(1, L):
        s = 2 * i + 1
        if norm_phones[i] != norm_phones[i - 1]:
            can_skip2[s - 2] = True

    dp = np.full((T, S), -1e9, dtype=np.float64)
    bp = np.zeros((T, S), dtype=np.int32)
    dp[0, 0] = state_emit[0, 0]
    if S > 1:
        dp[0, 1] = state_emit[0, 1]

    neg_inf = -1e9
    for t in range(1, T):
        prev = dp[t - 1]
        best_val = prev.copy()
        best_prev = np.arange(S, dtype=np.int32)

        cand1 = prev[:-1]
        mask1 = cand1 > best_val[1:]
        best_val[1:] = np.where(mask1, cand1, best_val[1:])
        best_prev[1:] = np.where(mask1, np.arange(S - 1, dtype=np.int32), best_prev[1:])

        cand2 = np.where(can_skip2, prev[:-2], neg_inf)
        mask2 = cand2 > best_val[2:]
        best_val[2:] = np.where(mask2, cand2, best_val[2:])
        best_prev[2:] = np.where(mask2, np.arange(S - 2, dtype=np.int32), best_prev[2:])

        dp[t] = best_val + state_emit[t]
        bp[t] = best_prev

    if dp[T - 1, S - 1] <= -1e8 and dp[T - 1, S - 2] <= -1e8:
        return _uniform_fallback()

    cur = S - 1 if dp[T - 1, S - 1] >= dp[T - 1, S - 2] else S - 2
    path = np.empty(T, dtype=np.int32)
    for t in range(T - 1, -1, -1):
        path[t] = cur
        cur = int(bp[t, cur])

    spans: List[Tuple[int, int, int]] = []
    for i in range(L):
        state = 2 * i + 1
        frames = np.flatnonzero(path == state)
        if len(frames) == 0:
            return _uniform_fallback()
        vs = int(frames[0])
        ve = int(frames[-1])
        vp = vs + int(np.argmax(emit_pos[vs : ve + 1, i]))
        spans.append((vs, ve, vp))
    return spans, False
