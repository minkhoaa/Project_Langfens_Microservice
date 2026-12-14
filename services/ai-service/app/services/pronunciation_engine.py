"""Lazy pronunciation engine selection and the frozen ENS3 adapter."""

import os
import time
from functools import lru_cache
from hashlib import file_digest
from pathlib import Path
from typing import Protocol

from app.config import settings

BUNDLE = "bundle_s0_clean_ens3_o5_o4.pt"
BUNDLE_SHA = "44a978287b5d2e301688ee9a7f1cb9c222a93a2d371a607955ab8ff8b62042cf"
KOEL_SHA = {
    "config.json": "f8f9f09906ec24db8061757c3fa9e3da855fc3cc27cded412ae79e51573fc79c",
    "model.safetensors": "b657c0cfec7f8eea35ed025d1ad7b3375e7f44ad748499371b7d0ae83ec8463c",
}


class Ens3Engine:
    def __init__(self, root: Path):
        if os.getenv("HF_HUB_OFFLINE") != "1" or os.getenv("TRANSFORMERS_OFFLINE") != "1":
            raise RuntimeError("ENS3 must run offline.")
        bundle = root / BUNDLE
        weights = root / "koel"
        for path, expected in [(bundle, BUNDLE_SHA), *((weights / name, digest) for name, digest in KOEL_SHA.items())]:
            with path.open("rb") as source:
                if file_digest(source, "sha256").hexdigest() != expected:
                    raise RuntimeError("ENS3 artifact digest mismatch.")
        from .ens3_runtime.engine import KoelEns3MDDEngine

        self.model = KoelEns3MDDEngine(bundle, weights, device=settings.pronunciation_device)

    def score(self, audio, phones: list[str]) -> dict:
        import numpy as np
        import torch
        from torch.nn import functional as F
        from .ens3_runtime.alignment import ctc_viterbi_align_allophone_aware
        from .ens3_runtime.features import XLSR_SELECTED_LAYERS

        start = time.perf_counter()
        # Match score_audio_array exactly; retain its frames and single Viterbi pass instead of running Koel/Viterbi repeatedly.
        with torch.inference_mode():
            x = torch.from_numpy(np.asarray(audio, dtype=np.float32)).unsqueeze(0).to(self.model.device)
            output = self.model.koel(F.layer_norm(x, x.shape[1:]), output_hidden_states=True)
            lp = output.logits[0].log_softmax(dim=-1).cpu().numpy()
            h = torch.stack([output.hidden_states[layer][0] for layer in XLSR_SELECTED_LAYERS], dim=1).cpu().numpy().astype(np.float16)
            spans, fallback = ctc_viterbi_align_allophone_aware(lp, phones)
            if fallback:
                raise ValueError("ctc_alignment_failed")
            result = self.model.score_frames(h, lp, phones, spans=spans)
        # XLSR's convolution strides/receptive field, not uniform word-duration guesses.
        stride, receptive = 1, 1
        for kernel, step in zip(self.model.koel.config.conv_kernel, self.model.koel.config.conv_stride, strict=True):
            receptive += (kernel - 1) * stride
            stride *= step
        result["spans"] = [
            {"start": a * stride / 16000, "end": min(len(audio), b * stride + receptive) / 16000}
            for a, b, _ in spans
        ]
        result["inference_ms"] = round((time.perf_counter() - start) * 1000, 2)
        return result


class PronunciationEngine(Protocol):
    def score(self, audio, phones: list[str]) -> dict: ...


def model_version(model: PronunciationEngine | None) -> tuple[str, str]:
    # An unscoreable recording must not cause a model load or claim a different engine.
    if model is None and settings.pronunciation_engine != "ens3":
        from .p2b_runtime.artifacts import CHECKPOINTS

        artifact = CHECKPOINTS[settings.pronunciation_engine]
        return artifact.name, artifact.sha256
    return getattr(model, "model_name", "S0_clean_ens3_o5_o4"), getattr(model, "model_sha256", BUNDLE_SHA)


@lru_cache(maxsize=1)
def get_engine() -> PronunciationEngine:
    if settings.pronunciation_engine == "ens3":
        return Ens3Engine(settings.ens3_model_dir.resolve())

    from .p2b_runtime.engine import P2BEngine

    return P2BEngine(
        settings.pronunciation_engine,
        settings.p2b_model_dir.resolve(),
        (settings.p2b_koel_dir or settings.ens3_model_dir / "koel").resolve(),
        settings.pronunciation_device,
    )
