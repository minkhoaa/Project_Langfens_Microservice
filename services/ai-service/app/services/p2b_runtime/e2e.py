"""Inference-only Koel0L2MDD port of w14a_koel0_l2_mdd.py (Wave P2-B)."""

from __future__ import annotations

import math
from typing import Any

import numpy as np
import torch
import torch.nn.functional as F
from torch import nn

from ..ens3_runtime.alignment import (
    ALLOPHONE_TOKEN_IDS,
    ARPA_39,
    CTX_BOS_ID,
    CTX_EOS_ID,
    PHONE_TO_ID,
    ctc_viterbi_align_allophone_aware,
    normalize_canonical_phone,
)
from .audio import hardstitch

V_KOEL = 79
P_ARPA = 39
LAYERS_9_ENC = (1, 11, 14, 17, 19, 20, 21, 22, 23)
CONF_PHONES = ("OW", "AO", "AA", "UH", "UW", "AH", "ER", "R")
CONF_IDS = tuple(PHONE_TO_ID[p] for p in CONF_PHONES)
ALLO_MASK_NP = np.zeros((P_ARPA, V_KOEL), dtype=bool)
OTHER_MASK_NP = np.zeros((P_ARPA, V_KOEL), dtype=bool)
for _pi, _p in enumerate(ARPA_39):
    _ids = list(ALLOPHONE_TOKEN_IDS[_p])
    ALLO_MASK_NP[_pi, _ids] = True
    OTHER_MASK_NP[_pi, 1:] = True
    OTHER_MASK_NP[_pi, _ids] = False


def _compute_voronoi_and_quartiles(spans: list[tuple[int, int, int]], T: int, k_q: int = 6):
    """Build exact Voronoi spans `[ws, we]` and 4-quartile gather indices `[L, 4, k_q]` & weights `[L, 4, k_q]`."""
    L = len(spans)
    vor = np.zeros((L, 2), dtype=np.int32)
    q_idx = np.zeros((L, 4, k_q), dtype=np.int64)
    q_w = np.zeros((L, 4, k_q), dtype=np.float32)
    s_arr = [int(a) for a, _, _ in spans]
    e_arr = [int(b) for _, b, _ in spans]

    for i in range(L):
        vs, ve = s_arr[i], e_arr[i]
        mid_l = (e_arr[i - 1] + vs) // 2 if i > 0 else max(0, vs - 2)
        mid_r = (ve + s_arr[i + 1]) // 2 if (i + 1) < L else min(T - 1, ve + 2)
        ws = max(0, min(vs, max(vs - 4, mid_l)))
        we = min(T - 1, max(ve, min(ve + 4, mid_r)))
        if (we - ws + 1) < 4:
            ws = max(0, ws - 1)
            we = min(T - 1, we + 1)
        vor[i, 0] = ws
        vor[i, 1] = we

        n = we - ws + 1
        if n >= 4:
            bounds = [(0, n // 4), (n // 4, n // 2), (n // 2, (3 * n) // 4), ((3 * n) // 4, n)]
        elif n == 3:
            bounds = [(0, 1), (1, 2), (1, 2), (2, 3)]
        elif n == 2:
            bounds = [(0, 1), (0, 1), (1, 2), (1, 2)]
        else:
            bounds = [(0, 1), (0, 1), (0, 1), (0, 1)]

        for q, (a, b) in enumerate(bounds):
            m = max(1, b - a)
            if m <= k_q:
                for j in range(m):
                    q_idx[i, q, j] = ws + a + j
                    q_w[i, q, j] = 1.0 / float(m)
            else:
                pts = np.linspace(a, b - 1, k_q)
                for j in range(k_q):
                    q_idx[i, q, j] = ws + round(float(pts[j]))
                    q_w[i, q, j] = 1.0 / float(k_q)
    return vor, q_idx, q_w


def build_live_batch_gather(
    lp_flat_np: np.ndarray,
    f_lens: list[int],
    phones_list: list[list[str]],
    *,
    w_t: int = 21,
    w_g: int = 11,
    k_q: int = 6,
) -> dict[str, Any]:
    """Run exact `ctc_viterbi_align_allophone_aware` per utterance and build vectorized GPU gather tensors."""
    B = len(phones_list)
    rt = w_t // 2
    rg = w_g // 2
    t_off_list = [0]
    for phs in phones_list:
        t_off_list.append(t_off_list[-1] + len(phs))
    Nt = t_off_list[-1]
    Ng = Nt + B

    t_idx = np.zeros((Nt, w_t), dtype=np.int64)
    t_valid = np.zeros((Nt, w_t), dtype=bool)
    t_ind = np.zeros((Nt, w_t), dtype=np.int64)
    t_in_ctc = np.zeros((Nt, w_t), dtype=bool)
    t_in_vor = np.zeros((Nt, w_t), dtype=bool)
    vp_flat = np.zeros((Nt,), dtype=np.int64)

    q_idx = np.zeros((Nt, 4, k_q), dtype=np.int64)
    q_w = np.zeros((Nt, 4, k_q), dtype=np.float32)
    t_geom = np.zeros((Nt, 8), dtype=np.float32)

    g_idx = np.zeros((Ng, w_g), dtype=np.int64)
    g_valid = np.zeros((Ng, w_g), dtype=bool)
    g_ind = np.zeros((Ng, w_g), dtype=np.int64)
    g_in_raw = np.zeros((Ng, w_g), dtype=bool)
    g_geom = np.zeros((Ng, 4), dtype=np.float32)
    g_excl_mask = np.zeros((Ng, V_KOEL), dtype=bool)  # True = valid non-excluded insertion token!

    phone_ids = np.zeros((Nt,), dtype=np.int64)
    prev_phone_ids = np.zeros((Nt,), dtype=np.int64)
    next_phone_ids = np.zeros((Nt,), dtype=np.int64)
    g_left_pids = np.zeros((Ng,), dtype=np.int64)
    g_right_pids = np.zeros((Ng,), dtype=np.int64)
    t_utt_id = np.zeros((Nt,), dtype=np.int64)

    spans_all: list[list[tuple[int, int, int]]] = []
    f_base = 0
    t_base = 0
    g_base = 0

    for bi in range(B):
        Tu = int(f_lens[bi])
        phs = [normalize_canonical_phone(p) for p in phones_list[bi]]
        L = len(phs)
        lp_u = lp_flat_np[f_base : f_base + Tu]
        spans, fallback = ctc_viterbi_align_allophone_aware(lp_u, phs)
        if fallback:
            raise ValueError("ctc_alignment_failed")
        spans_all.append(spans)
        vor, qi_u, qw_u = _compute_voronoi_and_quartiles(spans, Tu, k_q=k_q)

        fpp = max(float(Tu) / max(L, 1), 1e-3)
        pids_u = [PHONE_TO_ID[p] for p in phs]

        for i in range(L):
            ti = t_base + i
            vs, ve, vp = int(spans[i][0]), int(spans[i][1]), int(spans[i][2])
            ws, we = int(vor[i, 0]), int(vor[i, 1])
            vp_flat[ti] = f_base + vp
            q_idx[ti] = f_base + qi_u[i]
            q_w[ti] = qw_u[i]
            phone_ids[ti] = pids_u[i]
            prev_phone_ids[ti] = CTX_BOS_ID if i == 0 else pids_u[i - 1]
            next_phone_ids[ti] = CTX_EOS_ID if (i + 1) == L else pids_u[i + 1]
            t_utt_id[ti] = bi

            prev_ve = int(spans[i - 1][1]) if i > 0 else 0
            next_vs = int(spans[i + 1][0]) if (i + 1) < L else (Tu - 1)
            t_geom[ti] = (
                math.log1p(ve - vs + 1),
                (ve - vs + 1) / fpp,
                (vs - prev_ve) / fpp,
                (next_vs - ve) / fpp,
                1.0 if i == 0 else 0.0,
                1.0 if (i + 1) == L else 0.0,
                float(i) / max(L - 1, 1),
                math.log1p(we - ws + 1),
            )

            for wi, off in enumerate(range(-rt, rt + 1)):
                t_loc = vp + off
                if 0 <= t_loc < Tu:
                    t_idx[ti, wi] = f_base + t_loc
                    t_valid[ti, wi] = True
                    if t_loc < vs:
                        t_ind[ti, wi] = 0
                    elif t_loc <= ve:
                        t_ind[ti, wi] = 1
                        t_in_ctc[ti, wi] = True
                    else:
                        t_ind[ti, wi] = 2
                    if ws <= t_loc <= we:
                        t_in_vor[ti, wi] = True
                else:
                    t_idx[ti, wi] = f_base + max(0, min(Tu - 1, t_loc))
                    t_ind[ti, wi] = 0 if t_loc < vs else 2
            # Ensure at least peak frame is marked in ctc & vor masks
            if not t_in_ctc[ti].any():
                t_in_ctc[ti, rt] = True
            if not t_in_vor[ti].any():
                t_in_vor[ti, rt] = True

        for k in range(L + 1):
            gi = g_base + k
            if k == 0:
                raw_s, raw_e = 0, int(spans[0][0]) - 1
            elif k == L:
                raw_s, raw_e = int(spans[L - 1][1]) + 1, Tu - 1
            else:
                raw_s, raw_e = int(spans[k - 1][1]) + 1, int(spans[k][0]) - 1
            raw_dur = max(0, raw_e - raw_s + 1)
            if raw_dur > 0:
                gs, ge = raw_s, raw_e
                gc_loc = (gs + ge) // 2
            else:
                mid = int(spans[0][0]) if k == 0 else (int(spans[L - 1][1]) if k == L else int(spans[k - 1][1]))
                gs, ge = max(0, mid - 1), min(Tu - 1, mid + 1)
                gc_loc = mid

            g_left_pids[gi] = CTX_BOS_ID if k == 0 else pids_u[k - 1]
            g_right_pids[gi] = CTX_EOS_ID if k == L else pids_u[k]
            g_geom[gi] = (
                math.log1p(raw_dur),
                raw_dur / fpp,
                1.0 if k == 0 else 0.0,
                1.0 if k == L else 0.0,
            )

            m_ok = np.ones(V_KOEL, dtype=bool)
            m_ok[0] = False
            if k > 0:
                m_ok[ALLO_MASK_NP[pids_u[k - 1]]] = False
            if k < L:
                m_ok[ALLO_MASK_NP[pids_u[k]]] = False
            if k == 0:
                m_ok[64] = False  # Utterance-initial glottal stop onset
            g_excl_mask[gi] = m_ok

            for wi, off in enumerate(range(-rg, rg + 1)):
                t_loc = gc_loc + off
                if 0 <= t_loc < Tu:
                    g_idx[gi, wi] = f_base + t_loc
                    g_valid[gi, wi] = True
                    if t_loc < gs:
                        g_ind[gi, wi] = 0
                    elif t_loc <= ge:
                        g_ind[gi, wi] = 1
                        g_in_raw[gi, wi] = True
                    else:
                        g_ind[gi, wi] = 2
                else:
                    g_idx[gi, wi] = f_base + max(0, min(Tu - 1, t_loc))
                    g_ind[gi, wi] = 0 if t_loc < gs else 2
            if not g_in_raw[gi].any():
                g_in_raw[gi, rg] = True

        f_base += Tu
        t_base += L
        g_base += L + 1

    return {
        "lens": [len(p) for p in phones_list],
        "t_idx": t_idx,
        "t_valid": t_valid,
        "t_ind": t_ind,
        "t_in_ctc": t_in_ctc,
        "t_in_vor": t_in_vor,
        "vp_flat": vp_flat,
        "q_idx": q_idx,
        "q_w": q_w,
        "t_geom": t_geom,
        "g_idx": g_idx,
        "g_valid": g_valid,
        "g_ind": g_ind,
        "g_in_raw": g_in_raw,
        "g_geom": g_geom,
        "g_excl_mask": g_excl_mask,
        "phone_ids": phone_ids,
        "prev_phone_ids": prev_phone_ids,
        "next_phone_ids": next_phone_ids,
        "g_left_pids": g_left_pids,
        "g_right_pids": g_right_pids,
        "t_utt_id": t_utt_id,
        "spans_all": spans_all,
    }


class MaskedMultiScaleConvBlock(nn.Module):
    """Padding-leak-free multi-scale depthwise-separable Conv1d (k=3, 5, 7) + SwiGLU residual."""

    def __init__(self, d: int, dp: float = 0.28):
        super().__init__()
        self.norm = nn.LayerNorm(d)
        self.dw3 = nn.Conv1d(d, d, kernel_size=3, padding=1, groups=d)
        self.dw5 = nn.Conv1d(d, d, kernel_size=5, padding=2, groups=d)
        self.dw7 = nn.Conv1d(d, d, kernel_size=7, padding=3, groups=d)
        self.pw = nn.Linear(d * 3, d * 2)
        self.out_proj = nn.Linear(d, d)
        self.drop = nn.Dropout(dp)

    def forward(self, x: torch.Tensor, mask: torch.Tensor) -> torch.Tensor:
        # x: [B, L, d], mask: [B, L] bool (True = valid)
        m = mask[:, :, None].to(x.dtype)
        h = (self.norm(x) * m).transpose(1, 2)  # [B, d, L]
        c = torch.cat([self.dw3(h), self.dw5(h), self.dw7(h)], dim=1).transpose(1, 2) * m
        a, g = self.pw(c).chunk(2, dim=-1)
        y = self.drop(self.out_proj(a * F.silu(g))) * m
        return (x + y) * m


class MaskedConformerBlock(nn.Module):
    """Exact padding-leak-free Conformer block (Macaron FFN + MHSA + Masked ConvModule + Macaron FFN)."""

    def __init__(self, d: int, n_heads: int = 8, kernel_size: int = 5, dp: float = 0.28):
        super().__init__()
        self.ff1 = nn.Sequential(
            nn.LayerNorm(d), nn.Linear(d, d * 2), nn.SiLU(), nn.Dropout(dp), nn.Linear(d * 2, d), nn.Dropout(dp)
        )
        self.attn_ln = nn.LayerNorm(d)
        self.attn = nn.MultiheadAttention(d, n_heads, dropout=dp, batch_first=True)
        self.attn_dp = nn.Dropout(dp)

        self.conv_ln = nn.LayerNorm(d)
        self.conv_pw1 = nn.Linear(d, d * 2)
        self.conv_dw = nn.Conv1d(d, d, kernel_size=kernel_size, padding=kernel_size // 2, groups=d)
        self.conv_post_ln = nn.LayerNorm(d)
        self.conv_pw2 = nn.Linear(d, d)
        self.conv_dp = nn.Dropout(dp)

        self.ff2 = nn.Sequential(
            nn.LayerNorm(d), nn.Linear(d, d * 2), nn.SiLU(), nn.Dropout(dp), nn.Linear(d * 2, d), nn.Dropout(dp)
        )
        self.final_ln = nn.LayerNorm(d)

    def forward(self, x: torch.Tensor, mask: torch.Tensor) -> torch.Tensor:
        m = mask[:, :, None].to(x.dtype)
        x = (x + 0.5 * self.ff1(x)) * m

        h = self.attn_ln(x) * m
        ao, _ = self.attn(h, h, h, key_padding_mask=~mask, need_weights=False)
        x = (x + self.attn_dp(ao)) * m

        hc = self.conv_ln(x) * m
        a, g = self.conv_pw1(hc).chunk(2, dim=-1)
        hc = (a * torch.sigmoid(g)) * m
        hc = self.conv_dw(hc.transpose(1, 2)).transpose(1, 2)
        hc = F.silu(self.conv_post_ln(hc)) * m
        x = (x + self.conv_dp(self.conv_pw2(hc))) * m

        x = (x + 0.5 * self.ff2(x)) * m
        return self.final_ln(x) * m


class Koel0L2MDD(nn.Module):
    """End-to-End Fine-Tuned `Koel0` (`layers 16..23` unfrozen) + Diphthong Quartile (`Q1..Q4`) +
    Phone-Span Attentive Pooling + Multi-Scale BiGRU/Conformer MDD (`S/O/I` + Gap Insertion).
    """

    T_SC_DIM = 75
    G_SC_DIM = 12

    def __init__(
        self,
        koel_model: nn.Module,
        arpa39_to_26: np.ndarray,
        *,
        unfreeze_start_layer: int = 16,
        d: int = 320,
        d_attn: int = 192,
        d_q: int = 128,
        w_t: int = 21,
        w_g: int = 11,
        dp: float = 0.28,
    ) -> None:
        super().__init__()
        self.koel = koel_model
        self.unfreeze_start_layer = int(unfreeze_start_layer)
        self.d = int(d)
        self.d_attn = int(d_attn)
        self.w_t = int(w_t)
        self.w_g = int(w_g)
        # Register phonetic masks & PanPhon-26 buffers (part of state_dict!)
        self.register_buffer("arpa26", torch.from_numpy(np.ascontiguousarray(arpa39_to_26, dtype=np.float32)))
        self.register_buffer("allo_mask", torch.from_numpy(ALLO_MASK_NP.copy()))
        self.register_buffer("other_mask", torch.from_numpy(OTHER_MASK_NP.copy()))
        self.register_buffer("conf_allo_mask", torch.from_numpy(ALLO_MASK_NP[list(CONF_IDS)]))  # [8, 79]
        self.register_buffer("t_mu", torch.zeros(self.T_SC_DIM, dtype=torch.float32))
        self.register_buffer("t_sd", torch.ones(self.T_SC_DIM, dtype=torch.float32))
        self.register_buffer("g_mu", torch.zeros(self.G_SC_DIM, dtype=torch.float32))
        self.register_buffer("g_sd", torch.ones(self.G_SC_DIM, dtype=torch.float32))

        # 9-layer weighted mix + fine-tuned top-layer projections
        self.h9_t_logits = nn.Parameter(torch.zeros(9))
        self.h9_g_logits = nn.Parameter(torch.zeros(9))
        self.frame_h9_proj = nn.Linear(1024, d_attn)
        self.frame_top_proj = nn.Linear(1024, d_attn)
        self.frame_ln = nn.LayerNorm(d_attn)

        self.peak_h9_proj = nn.Sequential(nn.Linear(1024, 160), nn.LayerNorm(160), nn.GELU())
        self.vor_h9_proj = nn.Sequential(nn.Linear(1024, 128), nn.LayerNorm(128), nn.GELU())

        # Diphthong Quartile (Q1..Q4) + Glide Velocity + Curvature Branch over fine-tuned h_top!
        self.q_h_proj = nn.Sequential(nn.Linear(1024, d_q), nn.LayerNorm(d_q), nn.GELU())
        self.q_fuse = nn.Sequential(nn.Linear(d_q * 7, 192), nn.LayerNorm(192), nn.GELU(), nn.Dropout(dp * 0.5))

        # Phone, Context, and PanPhon-26 Query Embeddings
        self.phone_emb = nn.Embedding(P_ARPA, 64)
        self.ctx_emb = nn.Embedding(CTX_EOS_ID + 1, 32)
        self.art_proj = nn.Sequential(nn.Linear(26, 32), nn.LayerNorm(32), nn.GELU())
        self.q_t_proj = nn.Sequential(nn.Linear(64 + 32 + 32 + 32, d_attn), nn.LayerNorm(d_attn), nn.GELU())

        # Phone-Span Attentive Pooling (W_t = 21)
        self.t_rel_emb = nn.Embedding(w_t, d_attn)
        self.t_ind_emb = nn.Embedding(3, d_attn)
        self.t_ac5_proj = nn.Linear(5, d_attn)
        self.t_span_attn = nn.MultiheadAttention(d_attn, 4, dropout=dp * 0.5, batch_first=True)
        self.t_span_ln = nn.LayerNorm(d_attn)

        # Target Live Scalars (Base + Voronoi + Q1..Q4 CTC & Confusable Phones)
        self.t_sc_proj = nn.Sequential(nn.Linear(self.T_SC_DIM, 128), nn.LayerNorm(128), nn.GELU())

        # Slot Fusion -> Multi-Scale Conv -> Packed 2L BiGRU -> 2L Conformer
        slot_in = d_attn + 192 + 160 + 128 + 160 + 128  # span_attn + q4 + peak + vor + phone_ctx_art + t_sc
        self.slot_proj = nn.Sequential(
            nn.LayerNorm(slot_in), nn.Dropout(dp), nn.Linear(slot_in, d), nn.GELU(), nn.LayerNorm(d)
        )
        self.ms_conv = MaskedMultiScaleConvBlock(d, dp=dp)
        self.bigru = nn.GRU(d, d // 2, num_layers=2, batch_first=True, bidirectional=True, dropout=dp)
        self.bigru_ln = nn.LayerNorm(d)
        self.conf1 = MaskedConformerBlock(d, n_heads=8, kernel_size=5, dp=dp)
        self.conf2 = MaskedConformerBlock(d, n_heads=8, kernel_size=5, dp=dp)

        # Target Multi-Task Heads
        self.target_head = nn.Sequential(
            nn.Dropout(dp), nn.Linear(d, d // 2), nn.GELU(), nn.Dropout(dp * 0.5), nn.Linear(d // 2, 3)
        )
        self.o_aux_head = nn.Sequential(nn.Dropout(dp), nn.Linear(d, 96), nn.GELU(), nn.Linear(96, 1))
        self.svso_head = nn.Sequential(nn.Dropout(dp), nn.Linear(d, 96), nn.GELU(), nn.Linear(96, 1))
        self.realized_head = nn.Sequential(nn.Dropout(dp), nn.Linear(d, P_ARPA + 1))

        # Gap Insertion Attentive Pooling (W_g = 11) + Gap Head
        self.g_rel_emb = nn.Embedding(w_g, d_attn)
        self.g_ind_emb = nn.Embedding(3, d_attn)
        self.g_ac4_proj = nn.Linear(4, d_attn)
        self.g_q_proj = nn.Sequential(nn.Linear(32 + 32 + 2, d_attn), nn.LayerNorm(d_attn), nn.GELU())
        self.g_span_attn = nn.MultiheadAttention(d_attn, 4, dropout=dp * 0.5, batch_first=True)
        self.g_span_ln = nn.LayerNorm(d_attn)
        self.g_sc_proj = nn.Sequential(nn.Linear(self.G_SC_DIM, 64), nn.LayerNorm(64), nn.GELU())
        self.bos_state = nn.Parameter(torch.zeros(1, d))
        self.eos_state = nn.Parameter(torch.zeros(1, d))
        self.gap_head = nn.Sequential(
            nn.LayerNorm(d * 3 + d_attn + 64),
            nn.Dropout(dp),
            nn.Linear(d * 3 + d_attn + 64, 160),
            nn.GELU(),
            nn.Dropout(dp * 0.5),
            nn.Linear(160, 2),
        )

    def load_u16(self, state: dict[str, torch.Tensor]) -> None:
        # Only layers 16..23, final LayerNorm and MDD tensors are in the checkpoint.
        # The verified base supplies every frozen component; never accept random heads.
        prefixes = ("koel.wav2vec2.encoder.layer_norm.",) + tuple(
            f"koel.wav2vec2.encoder.layers.{i}." for i in range(16, 24)
        )
        required = {k for k in self.state_dict() if not k.startswith("koel.") or k.startswith(prefixes)}
        if self.unfreeze_start_layer != 16 or required != state.keys():
            raise RuntimeError("Invalid Koel0 u16 partial state")
        self.load_state_dict(state, strict=False)

    def _encode(self, samples):
        # Explicit reference layer taps: the last state must be AFTER encoder
        # LayerNorm; the generic Transformers hidden_states tuple is not equivalent.
        base = self.koel.wav2vec2
        encoder = base.encoder
        projected = base.feature_projection(base.feature_extractor(samples).transpose(1, 2))
        h = projected[0] if isinstance(projected, tuple) else projected
        h = encoder.dropout(h + encoder.pos_conv_embed(h))
        # Single, unpadded waveform. Reference eager attention uses zero additive bias.
        mask = h.new_zeros((1, 1, h.shape[1], h.shape[1]))
        taps = []
        for i, layer in enumerate(encoder.layers):
            out = layer(h, attention_mask=mask)
            h = out[0] if isinstance(out, tuple) else out
            if i == 23:
                h = encoder.layer_norm(h)
            if i in LAYERS_9_ENC:
                taps.append(F.layer_norm(h, (1024,)))
        return torch.stack(taps, dim=2)[0], self.koel.lm_head(h).log_softmax(-1)[0]

    def predict_utterance_fp32_hardstitch(self, wav, phones, device):
        h9, lp = hardstitch(self._encode, wav, device, e2e=True)
        out = self.forward_from_encoded(h9[:, -1], h9, lp, [len(lp)], [phones])
        return (
            out["target_logits"].softmax(-1).cpu().numpy(),
            out["gap_logits"].softmax(-1)[:, 1].cpu().numpy(),
            out["spans_all"][0],
        )

    def compute_live_scalars(
        self,
        lp_flat: torch.Tensor,
        gath: dict[str, torch.Tensor],
    ) -> tuple[torch.Tensor, torch.Tensor, torch.Tensor, torch.Tensor]:
        """Vectorized differentiable live target scalars `[N_t, 75]`, gap scalars `[N_g, 12]`,
        per-frame target cues `[N_t, W_t, 5]`, and per-frame gap cues `[N_g, W_g, 4]`.
        """
        probs_flat = lp_flat.exp()
        ent_flat = -(probs_flat * lp_flat).sum(dim=-1)  # [T_tot]

        # 1. Target per-frame acoustic cues over W_t window
        t_idx = gath["t_idx"]  # [N_t, W_t]
        t_in_ctc = gath["t_in_ctc"]  # [N_t, W_t]
        t_in_vor = gath["t_in_vor"]  # [N_t, W_t]
        pids = gath["phone_ids"]  # [N_t]
        lp_win = lp_flat[t_idx]  # [N_t, W_t, 79]
        ent_win = ent_flat[t_idx]  # [N_t, W_t]

        m_can = self.allo_mask[pids][:, None, :]  # [N_t, 1, 79]
        m_oth = self.other_mask[pids][:, None, :]  # [N_t, 1, 79]
        neg = -1e4
        can_win = lp_win.masked_fill(~m_can, neg).max(dim=-1).values  # [N_t, W_t]
        oth_win = lp_win.masked_fill(~m_oth, neg).max(dim=-1).values  # [N_t, W_t]
        blk_win = lp_win[:, :, 0]  # [N_t, W_t]
        ac5_win = torch.stack([can_win, blk_win, oth_win, oth_win - can_win, ent_win], dim=-1)  # [N_t, W_t, 5]

        def _masked_max(x: torch.Tensor, m: torch.Tensor) -> torch.Tensor:
            return x.masked_fill(~m, neg).max(dim=-1).values

        def _masked_mean(x: torch.Tensor, m: torch.Tensor) -> torch.Tensor:
            mf = m.to(x.dtype)
            return (x * mf).sum(dim=-1) / mf.sum(dim=-1).clamp(min=1.0)

        can_max = _masked_max(can_win, t_in_ctc)
        can_mean = _masked_mean(can_win, t_in_ctc)
        blk_mean = _masked_mean(blk_win, t_in_ctc)
        oth_max = _masked_max(oth_win, t_in_ctc)
        ent_mean = _masked_mean(ent_win, t_in_ctc)

        vor_can_max = _masked_max(can_win, t_in_vor)
        vor_can_mean = _masked_mean(can_win, t_in_vor)
        vor_oth_max = _masked_max(oth_win, t_in_vor)
        vor_blk_mean = _masked_mean(blk_win, t_in_vor)
        vor_ent_mean = _masked_mean(ent_win, t_in_vor)

        # Utterance-centered relative can_lp & oth_lp (exact per-utterance mean -> bs=1 == B!)
        lens = gath["lens"]
        can_rel_parts, oth_rel_parts = [], []
        off = 0
        for lu in lens:
            cm_u = can_max[off : off + lu]
            om_u = oth_max[off : off + lu]
            can_rel_parts.append(cm_u - cm_u.mean())
            oth_rel_parts.append(om_u - om_u.mean())
            off += lu
        can_rel = torch.cat(can_rel_parts, dim=0)
        oth_rel = torch.cat(oth_rel_parts, dim=0)

        # 2. Diphthong Quartile (Q1..Q4) live CTC trajectory [N_t, 54]
        q_idx = gath["q_idx"]  # [N_t, 4, K_q]
        q_w = gath["q_w"]  # [N_t, 4, K_q]
        lp_q4 = torch.einsum("nqk,nqkv->nqv", q_w, lp_flat[q_idx])  # [N_t, 4, 79]
        can_q4 = lp_q4.masked_fill(~m_can, neg).max(dim=-1).values  # [N_t, 4]
        oth_q4 = lp_q4.masked_fill(~m_oth, neg).max(dim=-1).values  # [N_t, 4]
        blk_q4 = lp_q4[:, :, 0]  # [N_t, 4]
        # Confusable phones (OW, AO, AA, UH, UW, AH, ER, R) across Q1..Q4: [N_t, 4, 8]
        conf_q4 = lp_q4.unsqueeze(2).masked_fill(~self.conf_allo_mask[None, None, :, :], neg).max(dim=-1).values
        can_slope = (can_q4[:, 3] - can_q4[:, 0]).unsqueeze(-1)
        oth_slope = (oth_q4[:, 3] - oth_q4[:, 0]).unsqueeze(-1)
        conf_slope = conf_q4[:, 3, :] - conf_q4[:, 0, :]  # [N_t, 8]

        t_sc_raw = torch.cat(
            [
                gath["t_geom"],  # 8
                torch.stack([can_max, can_mean, blk_mean, oth_max, oth_max - can_max, ent_mean], dim=-1),  # 6
                torch.stack([vor_can_max, vor_can_mean, vor_oth_max, vor_blk_mean, vor_ent_mean], dim=-1),  # 5
                torch.stack([can_rel, oth_rel], dim=-1),  # 2
                can_q4,
                oth_q4,
                blk_q4,  # 12
                conf_q4.reshape(-1, 32),  # 32
                can_slope,
                oth_slope,
                conf_slope,  # 10
            ],
            dim=-1,
        )  # total = 8 + 6 + 5 + 2 + 12 + 32 + 10 = 75!

        # 3. Gap per-frame acoustic cues & live gap scalars [N_g, 12]
        g_idx = gath["g_idx"]  # [N_g, W_g]
        g_in_raw = gath["g_in_raw"]  # [N_g, W_g]
        g_excl = gath["g_excl_mask"]  # [N_g, 79]
        lp_gwin = lp_flat[g_idx]  # [N_g, W_g, 79]
        ent_gwin = ent_flat[g_idx]  # [N_g, W_g]

        g_oth_w = lp_gwin.masked_fill(~g_excl[:, None, :], neg).max(dim=-1).values
        g_any_w = lp_gwin[:, :, 1:].max(dim=-1).values
        g_blk_w = lp_gwin[:, :, 0]
        ac4_gwin = torch.stack([g_oth_w, g_any_w, g_blk_w, ent_gwin], dim=-1)  # [N_g, W_g, 4]

        g_oth_max = _masked_max(g_oth_w, g_in_raw)
        g_oth_mean = _masked_mean(g_oth_w, g_in_raw)
        g_any_max = _masked_max(g_any_w, g_in_raw)
        g_blk_mean = _masked_mean(g_blk_w, g_in_raw)
        g_ent_mean = _masked_mean(ent_gwin, g_in_raw)

        # Flanking canonical confidence (left & right phone can_max)
        left_can_parts, right_can_parts = [], []
        off = 0
        z0 = can_max.new_zeros((1,))
        for lu in lens:
            cm_u = can_max[off : off + lu]
            left_can_parts.append(torch.cat([z0, cm_u], dim=0))
            right_can_parts.append(torch.cat([cm_u, z0], dim=0))
            off += lu
        g_left_can = torch.cat(left_can_parts, dim=0)
        g_right_can = torch.cat(right_can_parts, dim=0)

        g_sc_raw = torch.cat(
            [
                gath["g_geom"],  # 4
                torch.stack(
                    [
                        g_oth_max,
                        g_oth_mean,
                        g_any_max,
                        g_blk_mean,
                        g_ent_mean,
                        g_oth_max - g_blk_mean,
                        g_left_can,
                        g_right_can,
                    ],
                    dim=-1,
                ),  # 8
            ],
            dim=-1,
        )  # total = 12!

        return t_sc_raw, g_sc_raw, ac5_win, ac4_gwin

    def forward_from_encoded(
        self,
        h_top_flat: torch.Tensor,
        h9_flat: torch.Tensor,
        lp_flat: torch.Tensor,
        f_lens: list[int],
        phones_list: list[list[str]],
    ) -> dict[str, torch.Tensor]:
        """Run Diphthong Quartile + Phone-Span Attentive Pooling + Multi-Scale BiGRU/Conformer Head."""
        dev = h_top_flat.device

        lp_np = lp_flat.cpu().numpy()
        gath_np = build_live_batch_gather(lp_np, f_lens, phones_list, w_t=self.w_t, w_g=self.w_g, k_q=6)
        gath = {
            "lens": gath_np["lens"],
            **{k: torch.from_numpy(v).to(dev) for k, v in gath_np.items() if isinstance(v, np.ndarray)},
        }
        t_sc_raw, g_sc_raw, ac5_win, ac4_gwin = self.compute_live_scalars(lp_flat, gath)
        t_sc = torch.clamp((t_sc_raw - self.t_mu) / self.t_sd.clamp(min=1e-4), -10.0, 10.0)
        g_sc = torch.clamp((g_sc_raw - self.g_mu) / self.g_sd.clamp(min=1e-4), -10.0, 10.0)

        # 1. Learned 9-layer mix + fine-tuned top-layer frame projection
        wt9 = F.softmax(self.h9_t_logits, dim=0)
        wg9 = F.softmax(self.h9_g_logits, dim=0)
        h9_t_flat = torch.einsum("l,tld->td", wt9, h9_flat)  # [T_tot, 1024]
        h9_g_flat = torch.einsum("l,tld->td", wg9, h9_flat)  # [T_tot, 1024]
        f_t_proj = self.frame_ln(self.frame_h9_proj(h9_t_flat) + self.frame_top_proj(h_top_flat))  # [T_tot, d_attn]
        f_g_proj = self.frame_ln(self.frame_h9_proj(h9_g_flat) + self.frame_top_proj(h_top_flat))  # [T_tot, d_attn]

        # 2. Diphthong Quartile (Q1..Q4) Pooling + Glide Velocity + Curvature on fine-tuned h_top
        h_q4 = torch.einsum("nqk,nqkd->nqd", gath["q_w"], h_top_flat[gath["q_idx"]])  # [N_t, 4, 1024]
        hq = self.q_h_proj(h_q4)  # [N_t, 4, d_q]
        dq_41 = hq[:, 3] - hq[:, 0]
        dq_32 = hq[:, 2] - hq[:, 1]
        dq_curv = hq[:, 3] - (hq[:, 1] + hq[:, 2]) + hq[:, 0]
        q_feat = self.q_fuse(torch.cat([hq.reshape(hq.shape[0], -1), dq_41, dq_32, dq_curv], dim=-1))  # [N_t, 192]

        # 3. Direct peak & Voronoi h9 pooling
        peak_feat = self.peak_h9_proj(h9_t_flat[gath["vp_flat"]])  # [N_t, 160]
        vor_w = gath["t_in_vor"].to(h9_t_flat.dtype)
        vor_w = vor_w / vor_w.sum(dim=-1, keepdim=True).clamp(min=1.0)
        h9_vor = torch.einsum("nw,nwd->nd", vor_w, h9_t_flat[gath["t_idx"]])
        vor_feat = self.vor_h9_proj(h9_vor)  # [N_t, 128]

        # 4. Phone + Context + PanPhon-26 Query & Phone-Span Attentive Pooling (W_t = 21)
        pids = gath["phone_ids"]
        e_ph = torch.cat(
            [
                self.phone_emb(pids),
                self.ctx_emb(gath["prev_phone_ids"]),
                self.ctx_emb(gath["next_phone_ids"]),
                self.art_proj(self.arpa26[pids]),
            ],
            dim=-1,
        )  # [N_t, 160]
        q_t = self.q_t_proj(e_ph)  # [N_t, d_attn]

        rel_t = self.t_rel_emb(torch.arange(self.w_t, device=dev))[None, :, :]
        kv_t = f_t_proj[gath["t_idx"]] + rel_t + self.t_ind_emb(gath["t_ind"]) + self.t_ac5_proj(ac5_win)
        attn_t, _ = self.t_span_attn(
            q_t.unsqueeze(1), kv_t, kv_t, key_padding_mask=~gath["t_valid"], need_weights=False
        )
        span_t = self.t_span_ln(q_t + attn_t.squeeze(1))  # [N_t, d_attn]

        # 5. Fuse Slot Representation -> Multi-Scale Conv -> Packed 2L BiGRU -> 2L Conformer
        slot_flat = self.slot_proj(
            torch.cat([span_t, q_feat, peak_feat, vor_feat, e_ph, self.t_sc_proj(t_sc)], dim=-1)
        )
        lens = gath["lens"]
        B = len(lens)
        slot_pad = nn.utils.rnn.pad_sequence(torch.split(slot_flat, lens, dim=0), batch_first=True)  # [B, L_max, d]
        L_max = slot_pad.shape[1]
        seq_mask = torch.arange(L_max, device=dev)[None, :] < torch.tensor(lens, device=dev)[:, None]

        seq = self.ms_conv(slot_pad, seq_mask)
        pk = nn.utils.rnn.pack_padded_sequence(
            seq, torch.tensor(lens, dtype=torch.long), batch_first=True, enforce_sorted=False
        )
        go, _ = self.bigru(pk)
        go, _ = nn.utils.rnn.pad_packed_sequence(go, batch_first=True, total_length=L_max)
        seq = self.bigru_ln(seq + go) * seq_mask[:, :, None].to(seq.dtype)
        seq = self.conf1(seq, seq_mask)
        seq = self.conf2(seq, seq_mask)
        seq_flat = torch.cat([seq[bi, : lens[bi]] for bi in range(B)], dim=0)

        # 6. Gap Insertion Attentive Pooling (W_g = 11) + Gap Head
        q_g = self.g_q_proj(
            torch.cat(
                [
                    self.ctx_emb(gath["g_left_pids"]),
                    self.ctx_emb(gath["g_right_pids"]),
                    gath["g_geom"][:, 2:4],  # is_bos, is_eos
                ],
                dim=-1,
            )
        )
        rel_g = self.g_rel_emb(torch.arange(self.w_g, device=dev))[None, :, :]
        kv_g = f_g_proj[gath["g_idx"]] + rel_g + self.g_ind_emb(gath["g_ind"]) + self.g_ac4_proj(ac4_gwin)
        attn_g, _ = self.g_span_attn(
            q_g.unsqueeze(1), kv_g, kv_g, key_padding_mask=~gath["g_valid"], need_weights=False
        )
        gap_ac = self.g_span_ln(q_g + attn_g.squeeze(1))

        lf = torch.cat([torch.cat([self.bos_state, seq[bi, : lens[bi]]], dim=0) for bi in range(B)], dim=0)
        rf = torch.cat([torch.cat([seq[bi, : lens[bi]], self.eos_state], dim=0) for bi in range(B)], dim=0)
        g_logits = self.gap_head(torch.cat([lf, gap_ac, rf, torch.abs(lf - rf), self.g_sc_proj(g_sc)], dim=-1))

        return {
            "target_logits": self.target_head(seq_flat),
            "gap_logits": g_logits,
            "spans_all": gath_np["spans_all"],
        }
