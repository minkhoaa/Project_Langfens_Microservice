"""Fail-closed single-Koel0 scoring. Imported only for an explicitly selected P2-B engine."""

import os
import time
from pathlib import Path

import numpy as np
from scipy.special import expit, logit

from ..pronunciation_engine import KOEL_SHA
from .artifacts import CHECKPOINTS, Checkpoint, verify, verify_stream


def watchdog430(policy: Checkpoint, phones: list[str], targets: np.ndarray, gaps: np.ndarray):
    """Apply the locked policy to the unrounded probabilities (S+O and calibrated I)."""
    count = len(phones)
    if targets.shape != (count, 3) or gaps.shape != (count + 1,):
        raise ValueError("Invalid P2-B model mapping")
    for arr in (targets, gaps):
        if not np.isfinite(arr).all() or np.any(arr < 0) or np.any(arr > 1):
            raise ValueError("Invalid P2-B model signal")
    if not np.allclose(targets.sum(axis=1), 1.0, atol=1e-6):
        raise ValueError("Invalid P2-B posterior mass")

    errors = targets[:, 1] + targets[:, 2]
    omissions = targets[:, 2] / np.maximum(1e-12, errors)
    calls = np.where(errors >= policy.tau_t, np.where(omissions >= 0.5, "O", "S"), "C")
    calibrated = expit((logit(np.clip(gaps, 1e-6, 1.0 - 1e-6)) + policy.gap_bias) / policy.gap_temp)
    insertions = calibrated >= policy.tau_g
    labels = ["<BOS>", *phones, "<EOS>"]
    return {
        "targets": [
            {
                "index": i,
                "canonical_phone": phone,
                "call": str(calls[i]),
                "error_prob": min(1.0, float(errors[i])),
                "p_s": float(targets[i, 1]),
                "p_o": float(targets[i, 2]),
            }
            for i, phone in enumerate(phones)
        ],
        "gaps": [
            {
                "index": i,
                "between": labels[i : i + 2],
                "call": "I" if insertions[i] else "N",
                "insertion_prob": float(prob),
            }
            for i, prob in enumerate(calibrated)
        ],
    }


def _load_checkpoint(path: Path, digest: str) -> dict:
    import torch

    # The two pinned archives contain float32 NumPy arrays as well as tensors.
    # Keep the weights-only unpickler and scope the minimal extra types to this load.
    from numpy._core.multiarray import _reconstruct

    try:
        source = path.open("rb")
    except OSError as exc:
        raise RuntimeError(f"Missing or unreadable P2-B checkpoint: {path.name}") from exc
    with source:
        verify_stream(source, digest)
        source.seek(0)
        with torch.serialization.safe_globals([_reconstruct, np.ndarray, np.dtype, np.dtypes.Float32DType]):
            return torch.load(source, map_location="cpu", weights_only=True)


class P2BEngine:
    def __init__(self, engine: str, root: Path, koel_dir: Path, device: str):
        if os.getenv("HF_HUB_OFFLINE") != "1" or os.getenv("TRANSFORMERS_OFFLINE") != "1":
            raise RuntimeError("P2-B must run offline.")
        if engine not in CHECKPOINTS or device not in ("cpu", "cuda"):
            raise ValueError("Unsupported P2-B engine or device")
        self.source = engine
        self.policy = CHECKPOINTS[engine]
        self.model_name = self.policy.name
        self.model_sha256 = self.policy.sha256
        path = root / self.policy.path
        for filename, digest in KOEL_SHA.items():
            verify(koel_dir / filename, digest)
        state = _load_checkpoint(path, self.model_sha256)

        import torch

        from ..ens3_runtime.engine import load_base_koel

        self.device = torch.device("cuda" if device == "cuda" and torch.cuda.is_available() else "cpu")
        koel = load_base_koel(koel_dir, torch.device("cpu"))
        self.stride, self.receptive = 1, 1
        for kernel, step in zip(koel.config.conv_kernel, koel.config.conv_stride, strict=True):
            self.receptive += (kernel - 1) * self.stride
            self.stride *= step
        if (self.stride, self.receptive) != (320, 400):
            raise RuntimeError("Unexpected Koel convolution geometry")

        if engine == "p2b_e2e_u16":
            from .e2e import Koel0L2MDD

            model = Koel0L2MDD(koel, state["arpa26"], **state["config"])
            model.load_u16(state["trainable_state_dict"])
        else:
            from .conformer import ProdConformer

            model = ProdConformer(koel, state)
        self.model = model.to(self.device, dtype=torch.float32).requires_grad_(False).eval()

    def score(self, audio, phones: list[str]) -> dict:
        import torch

        from .audio import normalize_wav_single

        start = time.perf_counter()
        wave = normalize_wav_single(audio)
        if not phones or len(phones) > (len(wave) - self.receptive) // self.stride + 1:
            raise ValueError("Invalid phone count for CTC")
        with torch.inference_mode(), torch.autocast(self.device.type, enabled=False):
            pt, pg, spans = self.model.predict_utterance_fp32_hardstitch(wave, phones, self.device)
        result = watchdog430(self.policy, phones, pt, pg)
        timestamps = [
            {
                "start": float(a * self.stride / 16000),
                "end": float(min(len(wave), b * self.stride + self.receptive) / 16000),
            }
            for a, b, _ in spans
        ]
        if len(timestamps) != len(phones) or not all(
            0 <= s["start"] < s["end"] <= len(wave) / 16000 for s in timestamps
        ):
            raise ValueError("Invalid P2-B CTC spans")
        result["spans"] = timestamps
        result["inference_ms"] = round((time.perf_counter() - start) * 1000, 2)
        return result
