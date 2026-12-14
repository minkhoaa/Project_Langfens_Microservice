"""k0_prod feature extraction from p2_multibb_core.py, p2b_run_18k_v2.py."""

import math

import numpy as np
import torch
from scipy.special import logsumexp
from torch.nn import functional as F

from ..ens3_runtime.alignment import ALLOPHONE_TOKEN_IDS, ARPA_39


def bank_round(values: np.ndarray) -> np.ndarray:
    """Match the archive's feature-bank storage boundary, NOT neural compute.

    Koel, probes, PCA and heads always operate on FP32. The reference recorded
    pooled features, probe probabilities, PCA and normalized banks as binary16.
    Round only those interstage arrays, immediately restoring the FP32 dtype.
    """
    return values.astype(np.float16).astype(np.float32)


def pool_hidden_on_spans(h_seq: np.ndarray, spans: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """Pools 50Hz hidden states (T, D) onto exact Koel0 target spans (M, 3) -> (M, D) & gap spans (M+1, D)."""
    T, D = h_seq.shape
    M = len(spans)
    ht = np.zeros((M, D), dtype=np.float32)
    hg = np.zeros((M + 1, D), dtype=np.float32)
    if T == 0:
        return bank_round(ht), bank_round(hg)
    s_arr = np.clip(spans[:, 0].astype(np.int64), 0, T - 1)
    e_arr = np.clip(spans[:, 1].astype(np.int64), 0, T - 1)
    p_arr = np.clip(spans[:, 2].astype(np.int64), 0, T - 1)
    for j in range(M):
        sa, ea, pk = int(s_arr[j]), int(e_arr[j]), int(p_arr[j])
        ea = max(ea, sa)
        # 50% peak frame + 50% mean span captures both nucleus precision and diphthong dynamics!
        ht[j] = (0.5 * h_seq[pk] + 0.5 * h_seq[sa : ea + 1].mean(axis=0)).astype(np.float32)
    for g in range(M + 1):
        ga = 0 if g == 0 else int(e_arr[g - 1])
        gb = (T - 1) if g == M else int(s_arr[g])
        if gb < ga:
            ga, gb = gb, ga
        hg[g] = h_seq[ga : gb + 1].mean(axis=0).astype(np.float32)
    return bank_round(ht), bank_round(hg)


def extract_koel_ctc_and_mel100_utt(
    lp79: np.ndarray, wn: np.ndarray, spans: np.ndarray, pids: np.ndarray
) -> tuple[np.ndarray, np.ndarray, np.ndarray, np.ndarray]:
    """Extracts rich 28d-T / 14d-G Koel0 CTC+Glide+Duration features AND 100Hz 80-bin Log-Mel Q1/Q2/Q3 span vectors."""
    T, V = lp79.shape
    M = len(pids)
    t_f = np.zeros((M, 28), dtype=np.float32)
    g_f = np.zeros((M + 1, 14), dtype=np.float32)
    # 100Hz 80-bin Log-Mel via torch STFT (deterministic, fast!)
    x = torch.from_numpy(wn)
    win = torch.hann_window(400)
    stft = torch.stft(x, n_fft=512, hop_length=160, win_length=400, window=win, return_complex=True)
    pwr = (stft.real**2 + stft.imag**2).numpy()  # (257, Tm)
    # Simple 80-bin triangular mel filterbank cached on module
    fb = _get_mel80_fb()
    mel = np.log(np.maximum(fb @ pwr, 1e-6)).T.astype(np.float32)  # (Tm, 80)
    mel = (mel - mel.mean(axis=0, keepdims=True)) / (mel.std(axis=0, keepdims=True) + 1e-5)
    Tm = mel.shape[0]
    mel_t = np.zeros((M, 240), dtype=np.float32)  # Q1_mean(80) + Q2_mean(80) + Q3_mean(80)
    mel_g = np.zeros((M + 1, 160), dtype=np.float32)  # gap_mean(80) + gap_max(80)

    if T == 0 or Tm == 0:
        return t_f, g_f, bank_round(mel_t), bank_round(mel_g)

    probs = np.exp(lp79).astype(np.float32)
    ent = -(probs * lp79).sum(axis=-1).astype(np.float32)
    bl = probs[:, 0].astype(np.float32)
    nb = 1.0 - bl
    s_arr = np.clip(spans[:, 0].astype(np.int64), 0, T - 1)
    e_arr = np.clip(spans[:, 1].astype(np.int64), 0, T - 1)
    p_arr = np.clip(spans[:, 2].astype(np.int64), 0, T - 1)
    utt_dur_log = math.log1p(T)
    avg_ph_dur = T / max(1, M)

    for j in range(M):
        pid = int(pids[j])
        ph = ARPA_39[pid]
        sa, ea, pk = int(s_arr[j]), int(e_arr[j]), int(p_arr[j])
        ea = max(ea, sa)
        w_a = max(0, sa - 1) if (ea - sa + 1) < 3 else sa
        w_b = min(T - 1, ea + 1) if (ea - sa + 1) < 3 else ea
        ids = list(ALLOPHONE_TOKEN_IDS[ph])
        oth = [i for i in range(1, V) if i not in ids]
        seg_lp = lp79[w_a : w_b + 1]
        lp_c = logsumexp(seg_lp[:, ids], axis=-1)
        lp_o = seg_lp[:, oth].max(axis=-1)
        L = len(lp_c)
        c1 = max(1, L // 3)
        c2 = max(c1, (2 * L) // 3)
        q1 = slice(0, c1)
        q2 = slice(c1, max(c1 + 1, c2)) if c1 < L else slice(L - 1, L)
        q3 = slice(c2, L) if c2 < L else slice(L - 1, L)
        c_max = float(lp_c.max())
        c_mean = float(lp_c.mean())
        c_pk = float(lp_c[int(np.clip(pk - w_a, 0, L - 1))])
        o_max = float(lp_o.max())
        o_mean = float(lp_o.mean())
        dur = float(ea - sa + 1)
        rel_pos = float(j) / max(1, M - 1)
        # Neighbor gaps
        lgap = float(sa - (0 if j == 0 else int(e_arr[j - 1])))
        rgap = float(((T - 1) if j == M - 1 else int(s_arr[j + 1])) - ea)
        # Q1 vs Q3 79-ch CTC glide
        pq1 = np.clip(probs[w_a : w_b + 1][q1].mean(axis=0), 1e-6, 1.0)
        pq1 /= pq1.sum()
        pq3 = np.clip(probs[w_a : w_b + 1][q3].mean(axis=0), 1e-6, 1.0)
        pq3 /= pq3.sum()
        g_tv = float(0.5 * np.abs(pq3 - pq1).sum())
        # 100Hz Mel Q1/Q2/Q3 (2x frame rate!)
        ma = int(np.clip(w_a * 2, 0, Tm - 1))
        mb = int(np.clip(w_b * 2 + 1, ma, Tm - 1))
        mseg = mel[ma : mb + 1]
        Lm = mseg.shape[0]
        mc1 = max(1, Lm // 3)
        mc2 = max(mc1, (2 * Lm) // 3)
        mq1 = mseg[:mc1].mean(axis=0)
        mq2 = mseg[mc1 : max(mc1 + 1, mc2)].mean(axis=0) if mc1 < Lm else mseg[-1]
        mq3 = mseg[mc2:].mean(axis=0) if mc2 < Lm else mseg[-1]
        mel_t[j] = np.concatenate([mq1, mq2, mq3], axis=-1).astype(np.float32)
        mel_shift = float(np.linalg.norm(mq3 - mq1))
        mel_var = float(mseg.std(axis=0).mean())
        # Coarticulation ctx
        ctx_l = float(logsumexp(lp79[max(0, sa - 3) : max(1, sa), ids], axis=-1).max()) - c_max
        ctx_r = float(logsumexp(lp79[min(T - 1, ea + 1) : min(T, ea + 4), ids], axis=-1).max()) - c_max
        t_f[j] = (
            c_max,
            c_mean,
            c_pk,
            o_max,
            o_mean,
            c_max - o_max,
            c_mean - o_mean,
            float(bl[w_a : w_b + 1].mean()),
            float(bl[w_a : w_b + 1].min()),
            float(bl[pk]),
            float(ent[w_a : w_b + 1].mean()),
            float(ent[w_a : w_b + 1].min()),
            float(lp_c[q1].mean()),
            float(lp_c[q2].mean()),
            float(lp_c[q3].mean()),
            float(lp_c[q3].mean() - lp_c[q1].mean()),
            float(lp_o[q3].mean() - lp_o[q1].mean()),
            g_tv,
            mel_shift,
            mel_var,
            math.log1p(dur),
            dur / max(1.0, avg_ph_dur),
            rel_pos,
            utt_dur_log,
            math.log1p(max(0.0, lgap)),
            math.log1p(max(0.0, rgap)),
            ctx_l,
            ctx_r,
        )

    for g in range(M + 1):
        ga = 0 if g == 0 else int(e_arr[g - 1])
        gb = (T - 1) if g == M else int(s_arr[g])
        if gb < ga:
            ga, gb = gb, ga
        sl = slice(ga, gb + 1)
        adj = {0}
        if g > 0:
            adj.update(ALLOPHONE_TOKEN_IDS[ARPA_39[int(pids[g - 1])]])
        if g < M:
            adj.update(ALLOPHONE_TOKEN_IDS[ARPA_39[int(pids[g])]])
        na = [i for i in range(V) if i not in adj]
        na_m = probs[sl][:, na].sum(axis=-1)
        ma = int(np.clip(ga * 2, 0, Tm - 1))
        mb = int(np.clip(gb * 2 + 1, ma, Tm - 1))
        mseg = mel[ma : mb + 1]
        mel_g[g] = np.concatenate([mseg.mean(axis=0), mseg.max(axis=0)], axis=-1).astype(np.float32)
        gd = float(gb - ga)
        g_f[g] = (
            float(nb[sl].max()),
            float(nb[sl].mean()),
            float(nb[sl].sum()),
            float(na_m.max()),
            float(na_m.mean()),
            float(na_m.sum()),
            float(ent[sl].mean()),
            float(bl[sl].min()),
            math.log1p(gd),
            gd / max(1.0, avg_ph_dur),
            float(g == 0),
            float(g == M),
            float(mseg.mean()),
            float(mseg.std()),
        )
    return t_f, g_f, bank_round(mel_t), bank_round(mel_g)


_MEL80_FB = None


def _get_mel80_fb() -> np.ndarray:
    global _MEL80_FB
    if _MEL80_FB is not None:
        return _MEL80_FB
    sr, n_fft, n_mels = 16000, 512, 80
    fmin, fmax = 20.0, 7600.0

    def hz2mel(f):
        return 2595.0 * np.log10(1.0 + f / 700.0)

    def mel2hz(m):
        return 700.0 * (10.0 ** (m / 2595.0) - 1.0)

    mels = np.linspace(hz2mel(fmin), hz2mel(fmax), n_mels + 2)
    hz = mel2hz(mels)
    bins = np.floor((n_fft + 1) * hz / sr).astype(int)
    fb = np.zeros((n_mels, n_fft // 2 + 1), dtype=np.float32)
    for i in range(n_mels):
        l, c, r = bins[i], bins[i + 1], bins[i + 2]
        if c > l:
            fb[i, l:c] = np.linspace(0.0, 1.0, c - l, endpoint=False)
        if r > c:
            fb[i, c:r] = np.linspace(1.0, 0.0, r - c, endpoint=False)
    _MEL80_FB = fb
    return fb


def probe_probs_to_features(pt40: np.ndarray, pg1: np.ndarray, pids: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """Converts 40-class realized-phone probe probs -> compact 11d-T / 2d-G summary features."""
    eps = 1e-6
    N = len(pids)
    idx = np.arange(N)
    p_can = np.clip(pt40[idx, pids], eps, 1.0)
    p_o = np.clip(pt40[:, 39], eps, 1.0)
    tmp = pt40[:, :39].copy()
    tmp[idx, pids] = -1.0
    p_max_s = np.clip(tmp.max(axis=-1), eps, 1.0)
    p_sum_s = np.clip(1.0 - p_can - p_o, eps, 1.0)
    ent = -(np.clip(pt40, eps, 1.0) * np.log(np.clip(pt40, eps, 1.0))).sum(axis=-1)
    top2 = np.partition(pt40, -2, axis=-1)[:, -2:]
    ft = np.stack(
        [
            p_can,
            np.log(p_can),
            p_o,
            np.log(p_o),
            p_max_s,
            np.log(p_max_s),
            np.log(p_can) - np.log(p_max_s),
            np.log(p_can) - np.log(p_o),
            np.log(p_sum_s),
            ent,
            top2[:, 1] - top2[:, 0],
        ],
        axis=-1,
    ).astype(np.float32)  # (N, 11)
    pc = np.clip(pg1, eps, 1.0 - eps)
    fg = np.stack([pc, np.log(pc / (1.0 - pc))], axis=-1).astype(np.float32)  # (Ng, 2)
    return ft, fg


def _project(ht, hg, probe, pca, device):
    """FP32 probe logits and compact PCA for the same pooled vectors."""

    def tensor(x):
        return torch.from_numpy(x).to(device, dtype=torch.float32)

    def project(x, domain):
        x = tensor(x)
        z = (x - tensor(probe[f"mu_{domain}"])) / tensor(probe[f"sd_{domain}"])
        logits = F.linear(z, tensor(probe["w" + domain]), tensor(probe["b" + domain]))
        pcs = (x - tensor(pca[f"mu_{domain}"])) @ tensor(pca[f"V_{domain}"])
        return logits, bank_round(pcs.cpu().numpy())

    t, tc = project(ht, "t")
    g, gc = project(hg, "g")
    return t.softmax(-1).cpu().numpy(), g.squeeze(-1).sigmoid().cpu().numpy(), tc, gc


def compact_features(h, lp, wav, spans, pids, assets, device):
    """Exact compact k0_prod order: 28+11+11+40+32+16 and 14+2+2+32+16."""
    ht, hg = pool_hidden_on_spans(h, spans)
    ct, cg, mt, mg = extract_koel_ctc_and_mel100_utt(lp, wav, spans, pids)
    pt, pg, tc, gc = _project(ht, hg, assets["k0_probe"], assets["k0_pca"], device)
    mpt, mpg, mtc, mgc = _project(mt, mg, assets["mel100_probe"], assets["mel100_pca"], device)
    ft, fg = probe_probs_to_features(pt, pg, pids)
    mft, mfg = probe_probs_to_features(mpt, mpg, pids)
    stats = assets["norm_stats"]

    def normalize(cols, domain):
        x = np.concatenate(cols, axis=-1)
        if not np.isfinite(x).all():
            raise ValueError("Non-finite k0_prod features")
        x = (x - stats[f"mu_{domain}"]) / stats[f"sd_{domain}"]
        return bank_round(np.clip(x, -8.0, 8.0))

    xt = normalize([ct, ft, mft, bank_round(pt), tc, mtc], "t")
    xg = normalize([cg, fg, mfg, gc, mgc], "g")
    return xt, xg
