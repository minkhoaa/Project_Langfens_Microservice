"""Single-Koel0, three-seed Conformer deployment head from p2_multibb_core.py."""

import numpy as np
import torch
from torch import nn
from torch.nn import functional as F

from ..ens3_runtime.alignment import (
    PHONE_TO_ID,
    ctc_viterbi_align_allophone_aware,
    normalize_canonical_phone,
)
from .audio import hardstitch
from .features import compact_features


class ConformerBlock1D(nn.Module):
    def __init__(self, d: int, n_heads: int = 8, kernel_size: int = 7, dp: float = 0.15):
        super().__init__()
        self.ff1 = nn.Sequential(
            nn.LayerNorm(d), nn.Linear(d, d * 2), nn.SiLU(), nn.Dropout(dp), nn.Linear(d * 2, d), nn.Dropout(dp)
        )
        self.attn_ln = nn.LayerNorm(d)
        self.attn = nn.MultiheadAttention(d, n_heads, dropout=dp, batch_first=True)
        self.conv_ln = nn.LayerNorm(d)
        self.pw1 = nn.Conv1d(d, d * 2, 1)
        self.dw = nn.Conv1d(d, d, kernel_size, padding=kernel_size // 2, groups=d)
        self.gn = nn.GroupNorm(8, d)
        self.pw2 = nn.Conv1d(d, d, 1)
        self.conv_dp = nn.Dropout(dp)
        self.ff2 = nn.Sequential(
            nn.LayerNorm(d), nn.Linear(d, d * 2), nn.SiLU(), nn.Dropout(dp), nn.Linear(d * 2, d), nn.Dropout(dp)
        )
        self.out_ln = nn.LayerNorm(d)

    def forward(self, x: torch.Tensor, key_padding_mask: torch.Tensor | None = None) -> torch.Tensor:
        x = x + 0.5 * self.ff1(x)
        xn = self.attn_ln(x)
        a, _ = self.attn(xn, xn, xn, key_padding_mask=key_padding_mask, need_weights=False)
        x = x + a
        xc = self.conv_ln(x).transpose(1, 2)
        xc = F.glu(self.pw1(xc), dim=1)
        xc = F.silu(self.gn(self.dw(xc)))
        xc = self.conv_dp(self.pw2(xc)).transpose(1, 2)
        x = x + xc
        x = x + 0.5 * self.ff2(x)
        return self.out_ln(x)


class Phase2SeqMDDNet(nn.Module):
    def __init__(self, arpa26: np.ndarray, dt=138, dg=66, d=384, dp=0.30):
        super().__init__()
        self.d = d
        self.register_buffer("arpa26", torch.from_numpy(arpa26.astype(np.float32)))
        self.ph_emb = nn.Embedding(41, 48)
        self.t_in = nn.Sequential(nn.Linear(dt + 48 + 26, d), nn.LayerNorm(d), nn.GELU(), nn.Dropout(dp))
        self.g_in = nn.Sequential(nn.Linear(dg + 96, d), nn.LayerNorm(d), nn.GELU(), nn.Dropout(dp))

        self.blocks = nn.ModuleList([ConformerBlock1D(d, n_heads=8, kernel_size=7, dp=dp) for _ in range(4)])
        self.t_head = nn.Sequential(
            nn.LayerNorm(d), nn.Linear(d, d // 2), nn.GELU(), nn.Dropout(dp), nn.Linear(d // 2, 3)
        )
        self.g_head = nn.Sequential(
            nn.LayerNorm(d), nn.Linear(d, d // 2), nn.GELU(), nn.Dropout(dp), nn.Linear(d // 2, 1)
        )

    def forward(
        self,
        xt: torch.Tensor,
        pids: torch.Tensor,
        t_lens: torch.Tensor,
        xg: torch.Tensor,
        g_prev: torch.Tensor,
        g_next: torch.Tensor,
    ) -> tuple[torch.Tensor, torch.Tensor]:
        B, Lt, _ = xt.shape
        Lg = xg.shape[1]

        if Lg != Lt + 1:
            raise ValueError("Invalid gap count")
        pe = self.ph_emb(pids.clamp(0, 40))
        a26 = self.arpa26[pids.clamp(0, 38)]
        ht = self.t_in(torch.cat([xt, pe, a26], dim=-1))
        hg = self.g_in(torch.cat([xg, self.ph_emb(g_prev.clamp(0, 40)), self.ph_emb(g_next.clamp(0, 40))], dim=-1))

        # Interleave `[g_0, t_0, g_1, t_1, ..., t_{Lt-1}, g_{Lt}]` -> length 2*Lt + 1!
        L_all = 2 * Lt + 1
        seq = torch.zeros((B, L_all, self.d), dtype=ht.dtype, device=ht.device)
        seq[:, 0::2, :] = hg
        seq[:, 1::2, :] = ht
        seq_lens = (2 * t_lens + 1).clamp(max=L_all)
        pad_mask = torch.arange(L_all, device=ht.device).unsqueeze(0) >= seq_lens.unsqueeze(1)

        for blk in self.blocks:
            seq = blk(seq, key_padding_mask=pad_mask)
        ht_out = seq[:, 1::2, :]
        hg_out = seq[:, 0::2, :]
        return self.t_head(ht_out), self.g_head(hg_out).squeeze(-1)


def _log_op(targets, gaps):
    """Reference P2-B equal-weight LogOp across the three trained seeds."""

    def gap_logit(p):
        p = np.clip(p, 1e-6, 1.0 - 1e-6).astype(np.float64)
        return np.log(p / (1.0 - p))

    z = sum(np.log(np.clip(p, 1e-6, 1.0)).astype(np.float64) for p in targets) / len(targets)
    ex = np.exp(z - z.max(axis=-1, keepdims=True))
    t = ex / ex.sum(axis=-1, keepdims=True)
    g = sum(gap_logit(p) for p in gaps) / len(gaps)
    return t.astype(np.float32), (1.0 / (1.0 + np.exp(-np.clip(g, -30.0, 30.0)))).astype(np.float32)


class ProdConformer(nn.Module):
    def __init__(self, koel, state):
        super().__init__()
        if (
            (state["arch"], state["d"], state["dt"], state["dg"], state["bank_nm"])
            != ("conformer", 384, 138, 66, "k0_prod")
            or state["seeds"] != [42, 137, 2026]
            or len(state["seed_state_dicts"]) != 3
        ):
            raise RuntimeError("Unexpected P2-B Conformer architecture")
        self.koel = koel
        self.heads = nn.ModuleList()
        for weights in state["seed_state_dicts"]:
            head = Phase2SeqMDDNet(state["arpa26"])
            head.load_state_dict(weights, strict=True)
            self.heads.append(head)
        self.assets = {k: state[k] for k in ("k0_probe", "mel100_probe", "k0_pca", "mel100_pca", "norm_stats")}

    def _encode(self, samples):
        out = self.koel(input_values=samples, output_hidden_states=True)
        h = torch.stack([out.hidden_states[i][0] for i in range(14, 23)], dim=0).mean(dim=0)
        return h, out.logits[0].log_softmax(-1)

    def predict_utterance_fp32_hardstitch(self, wav, phones, device):
        h, lp = hardstitch(self._encode, wav, device, e2e=False)
        lp = lp.cpu().numpy()
        spans, fallback = ctc_viterbi_align_allophone_aware(lp, phones)
        if fallback:
            raise ValueError("ctc_alignment_failed")
        pids = np.asarray([PHONE_TO_ID[normalize_canonical_phone(p)] for p in phones], dtype=np.int64)
        xt, xg = compact_features(h.cpu().numpy(), lp, wav, np.asarray(spans), pids, self.assets, device)
        ids = torch.from_numpy(pids).unsqueeze(0).to(device)
        args = (
            torch.from_numpy(xt).unsqueeze(0).to(device),
            ids,
            torch.tensor([len(phones)], device=device),
            torch.from_numpy(xg).unsqueeze(0).to(device),
            F.pad(ids, (1, 0), value=39),
            F.pad(ids, (0, 1), value=40),
        )
        targets, gaps = [], []
        for head in self.heads:
            t, g = head(*args)
            targets.append(t[0].softmax(-1).cpu().numpy())
            gaps.append(g[0].sigmoid().cpu().numpy())
        pt, pg = _log_op(targets, gaps)
        return pt, pg, spans
