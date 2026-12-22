"""Regression test ensuring score_audio_ctc_gop supports P2BEngine-style engine.device lookup."""

from types import SimpleNamespace
import numpy as np
import torch

from app.eval.eval_ctc_gop import score_audio_ctc_gop


class _FakeKoel:
    def __call__(self, x, output_hidden_states=False):
        assert not output_hidden_states
        # Produce deterministic logits shape (1, T=40, V=79) matching Koel CTC vocab
        logits = torch.zeros((1, 40, 79), dtype=torch.float32)
        return SimpleNamespace(logits=logits)


def test_score_audio_ctc_gop_resolves_engine_device_without_model_device():
    # P2BEngine stores .device on engine, while engine.model (ProdConformer) has .koel but no .device.
    fake_engine = SimpleNamespace(
        device=torch.device("cpu"),
        model=SimpleNamespace(koel=_FakeKoel()),
    )
    audio = np.zeros(16000, dtype=np.float32)
    res = score_audio_ctc_gop(audio, ["HH", "AH", "L", "OW"], engine=fake_engine)
    assert res["baseline"] == "ctc_gop_same_slot"
    assert res["n_phones"] == 4
    assert "inference_ms" in res
