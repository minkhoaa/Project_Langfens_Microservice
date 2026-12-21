"""Frozen Koel backbone and three-head ENS3 policy."""

import json
from pathlib import Path
import time
from typing import Any, Dict, List, Optional, Sequence, Tuple

import numpy as np
from safetensors.torch import load_file
from scipy.special import expit, softmax
import torch
from transformers import Wav2Vec2Config, Wav2Vec2ForCTC

from .alignment import ARPA_39, normalize_canonical_phone
from .features import GAP_KEYS, pool_features_with_hvit
from .heads import FACTOR_ARMS, SingleFactorV2

REALIZED_VOCAB = ARPA_39 + ("<DEL>",)


def load_base_koel(weights_dir: Path, device: torch.device) -> Wav2Vec2ForCTC:
    config = Wav2Vec2Config.from_dict(json.loads((weights_dir / "config.json").read_text()))
    config._attn_implementation = "eager"
    config.apply_spec_augment = False
    config.layerdrop = 0.0
    config.ctc_zero_infinity = False
    model = Wav2Vec2ForCTC(config)
    model.load_state_dict(load_file(str(weights_dir / "model.safetensors"), device="cpu"), strict=True)
    return model.to(device).requires_grad_(False).eval()


class KoelEns3MDDEngine:
    """Self-contained end-to-end pronunciation MDD inference engine (WAV -> C/S/O/I)."""

    def __init__(
        self,
        bundle_path: Path,
        weights_dir: Path,
        *,
        device: str = "cpu",
    ) -> None:
        self.device = torch.device(device if (device == "cpu" or torch.cuda.is_available()) else "cpu")
        self.bundle_path = Path(bundle_path)
        self.bundle = torch.load(self.bundle_path, map_location="cpu", weights_only=False)
        self.policy: Dict[str, Any] = dict(self.bundle["policy"])
        self.norm: Dict[str, Tuple[np.ndarray, np.ndarray]] = {
            k: (np.asarray(v[0], dtype=np.float32), np.asarray(v[1], dtype=np.float32))
            for k, v in self.bundle["norm"].items()
        }

        cfg = FACTOR_ARMS["iso_no_hwin"]
        self.heads: List[SingleFactorV2] = []
        for sd in self.bundle["state_dicts"]:
            m = SingleFactorV2(cfg).to(self.device)
            m.load_state_dict(sd)
            m.eval()
            self.heads.append(m)

        self.koel = load_base_koel(weights_dir, self.device)

    @staticmethod
    def _normalize_phones(canonical_phones: Sequence[str]) -> List[str]:
        out = [normalize_canonical_phone(p) for p in canonical_phones]
        if not out:
            raise ValueError("canonical_phones must be non-empty")
        return out

    def _collate_single(self, feat: Dict[str, np.ndarray], length: int) -> Dict[str, torch.Tensor]:
        args: Dict[str, torch.Tensor] = {}
        for name, arr in feat.items():
            extra = 1 if name in GAP_KEYS else 0
            if name.endswith("phone_ids"):
                dtype = np.int64
            elif name in {"h_win", "h_peak", "h_vit", "h_gap"}:
                dtype = np.float16
            else:
                dtype = np.float32
            v = arr
            if name in self.norm:
                m, s = self.norm[name]
                v = (v - m) / s
            data = np.zeros((1, length + extra) + arr.shape[1:], dtype=dtype)
            data[0, : length + extra] = v
            args[name] = torch.from_numpy(data).to(self.device)
        args["lengths"] = torch.tensor([length], dtype=torch.long, device=self.device)
        return args

    @torch.inference_mode()
    def score_frames(
        self,
        h: np.ndarray,
        lp: np.ndarray,
        canonical_phones: Sequence[str],
        *,
        spans: Optional[Sequence[Tuple[int, int, int]]] = None,
    ) -> Dict[str, Any]:
        """Score pre-extracted Koel frames (h: [T,6,1024], lp: [T,79]) with the 3-head ensemble."""
        phones = self._normalize_phones(canonical_phones)
        L = len(phones)

        t_pool0 = time.perf_counter()
        feat = pool_features_with_hvit(h, lp, phones, spans=spans)
        inp = self._collate_single(feat, L)
        pool_ms = 1000.0 * (time.perf_counter() - t_pool0)

        t_head0 = time.perf_counter()
        t_probs_list, g_probs_list, r_probs_list = [], [], []
        for head in self.heads:
            out = head(**inp)
            t_lg = out["target_logits"][0, :L].float().cpu().numpy()
            g_lg = out["gap_logits"][0, : L + 1].float().cpu().numpy()
            r_lg = out["realized_logits"][0, :L].float().cpu().numpy()
            t_probs_list.append(softmax(t_lg, axis=-1))
            g_probs_list.append(softmax(g_lg, axis=-1)[:, 1])
            r_probs_list.append(softmax(r_lg, axis=-1))
        if self.device.type == "cuda":
            torch.cuda.synchronize()
        head_ms = 1000.0 * (time.perf_counter() - t_head0)

        t_probs = np.mean(t_probs_list, axis=0)  # [L, 3]
        g_raw_prob = np.clip(np.mean(g_probs_list, axis=0), 1e-6, 1.0 - 1e-6)  # [L+1]
        r_probs = np.mean(r_probs_list, axis=0)  # [L, 40]

        # Apply locked Cal OrthoPolicy (tau_t, rho_o, Gap Platt T_gap/b_gap, tau_g)
        tau_t = float(self.policy["tau_t"])
        tau_g = float(self.policy["tau_g"])
        rho_o = float(self.policy.get("rho_o", 0.50))
        g_temp = float(self.policy.get("gap_temp", 1.0))
        g_bias = float(self.policy.get("gap_bias", 0.0))

        err_scores = t_probs[:, 1] + t_probs[:, 2]
        frac_o = t_probs[:, 2] / np.maximum(1e-12, err_scores)
        t_calls = np.where(err_scores >= tau_t, np.where(frac_o >= rho_o, "O", "S"), "C")

        g_z = np.log(g_raw_prob / (1.0 - g_raw_prob))
        g_cal_prob = expit((g_z + g_bias) / g_temp)
        g_calls = np.where(g_cal_prob >= tau_g, "I", "N")

        targets = []
        for i in range(L):
            r_top = int(np.argmax(r_probs[i]))
            targets.append({
                "index": i,
                "canonical_phone": phones[i],
                "call": str(t_calls[i]),
                "error_prob": round(float(err_scores[i]), 6),
                "p_s": round(float(t_probs[i, 1]), 6),
                "p_o": round(float(t_probs[i, 2]), 6),
                "realized_top1": REALIZED_VOCAB[r_top],
            })

        gaps = []
        for i in range(L + 1):
            left = phones[i - 1] if i > 0 else "<BOS>"
            right = phones[i] if i < L else "<EOS>"
            gaps.append({
                "index": i,
                "between": [left, right],
                "call": str(g_calls[i]),
                "insertion_prob": round(float(g_cal_prob[i]), 6),
            })

        n_sub = sum(1 for x in targets if x["call"] == "S")
        n_omi = sum(1 for x in targets if x["call"] == "O")
        n_ins = sum(1 for x in gaps if x["call"] == "I")
        n_err = n_sub + n_omi + n_ins
        return {
            "targets": targets,
            "gaps": gaps,
            "summary": {
                "n_phones": L,
                "n_errors": n_err,
                "n_sub": n_sub,
                "n_omi": n_omi,
                "n_ins": n_ins,
                "target_correct_pct": round(100.0 * (L - n_sub - n_omi) / max(1, L), 2),
            },
            "timing_ms": {
                "pool_ms": round(pool_ms, 2),
                "ens3_head_ms": round(head_ms, 2),
            },
        }
