"""Offline P2-B contract checks. No checkpoint, model network or GPU required."""

import wave
from hashlib import sha256
from io import BytesIO
from unittest.mock import Mock

import numpy as np
import pytest
import torch
from pydantic import ValidationError
from scipy.special import expit, logit

from app.config import Settings, settings
from app.read_aloud import AnalysisResult
from app.services import pronunciation_engine as factory
from app.services.p2b_runtime import engine
from app.services.p2b_runtime.artifacts import CHECKPOINTS
from app.services.p2b_runtime.audio import hardstitch
from app.services.p2b_runtime.features import bank_round
from app.services.pronunciation_analysis import analyze


@pytest.mark.parametrize("guard", ["HF_HUB_OFFLINE", "TRANSFORMERS_OFFLINE"])
@pytest.mark.parametrize("value", [None, "0", "true"])
def test_offline_guard_runs_before_files(monkeypatch, tmp_path, guard, value):
    monkeypatch.setenv("HF_HUB_OFFLINE", "1")
    monkeypatch.setenv("TRANSFORMERS_OFFLINE", "1")
    if value is None:
        monkeypatch.delenv(guard)
    else:
        monkeypatch.setenv(guard, value)
    with pytest.raises(RuntimeError, match="offline"):
        engine.P2BEngine("p2b_e2e_u16", tmp_path, tmp_path, "cpu")


@pytest.mark.parametrize("corrupt", ["model.safetensors", "config.json", "checkpoint"])
@pytest.mark.parametrize("name", CHECKPOINTS)
def test_bad_digest_fails_before_loading(monkeypatch, tmp_path, corrupt, name):
    monkeypatch.setenv("HF_HUB_OFFLINE", "1")
    monkeypatch.setenv("TRANSFORMERS_OFFLINE", "1")
    for key in factory.KOEL_SHA:
        monkeypatch.setitem(factory.KOEL_SHA, key, sha256(b"fixture").hexdigest())
        (tmp_path / key).write_bytes(b"changed" if corrupt == key else b"fixture")
    bad = tmp_path / CHECKPOINTS[name].path
    bad.parent.mkdir(parents=True)
    bad.write_bytes(b"not a real checkpoint")
    loader = Mock(side_effect=AssertionError("must not deserialize"))
    monkeypatch.setattr(torch, "load", loader)
    monkeypatch.setattr("safetensors.torch.load_file", loader)
    with pytest.raises(RuntimeError, match=f"digest mismatch: {bad.name if corrupt == 'checkpoint' else corrupt}"):
        engine.P2BEngine(name, tmp_path, tmp_path, "cpu")
    loader.assert_not_called()


def test_only_scoped_weights_loader_is_used(tmp_path, monkeypatch):
    checkpoint = tmp_path / "fixture.pt"
    torch.save({"x": np.arange(3, dtype=np.float32)}, checkpoint)
    previous = set(torch.serialization.get_safe_globals())
    loader = Mock(wraps=torch.load)
    monkeypatch.setattr(torch, "load", loader)
    loaded = engine._load_checkpoint(checkpoint, sha256(checkpoint.read_bytes()).hexdigest())
    assert loader.call_args.kwargs["weights_only"] is True
    assert set(torch.serialization.get_safe_globals()) == previous
    np.testing.assert_array_equal(loaded["x"], [0, 1, 2])


@pytest.mark.parametrize(
    ("name", "t", "g", "temp", "bias"),
    [
        ("p2b_e2e_u16", 0.40, 0.41, 1.58227, -3.635426),
        ("p2b_prod_conformer", 0.38, 0.26, 1.054914, -2.231482),
    ],
)
def test_watchdog_locked_calls_and_calibration(name, t, g, temp, bias):
    pt = np.array([[1 - t + 1e-4, t - 1e-4, 0], [1 - t, t, 0], [1 - t, t / 2, t / 2], [0.2, 0.3, 0.5]])
    raw = np.array([0.0, 0.5, expit(temp * logit(g - 1e-5) - bias), expit(temp * logit(g + 1e-5) - bias), 1.0])
    out = engine.watchdog430(CHECKPOINTS[name], ["K", "AE", "T", "S"], pt, raw)
    assert [x["call"] for x in out["targets"]] == ["C", "S", "O", "O"]
    assert [x["call"] for x in out["gaps"]] == ["N", "N", "N", "I", "I"]
    assert out["gaps"][0]["between"] == ["<BOS>", "K"]
    assert out["gaps"][-1]["between"] == ["S", "<EOS>"]
    np.testing.assert_allclose(
        [x["insertion_prob"] for x in out["gaps"]], expit((logit(raw.clip(1e-6, 1 - 1e-6)) + bias) / temp)
    )
    with pytest.raises(ValueError, match="signal"):
        engine.watchdog430(CHECKPOINTS[name], ["K"], pt[:1], np.array([0.0, np.nan]))


def test_default_and_unknown_engine(monkeypatch):
    monkeypatch.delenv("PRONUNCIATION_ENGINE", raising=False)
    assert Settings(_env_file=None).pronunciation_engine == "p2b_prod_conformer"
    assert Settings(_env_file=None, pronunciation_engine="ens3").pronunciation_engine == "ens3"
    with pytest.raises(ValidationError):
        Settings(_env_file=None, pronunciation_engine="unknown")


@pytest.mark.parametrize("name", ["ens3", *CHECKPOINTS])
def test_lazy_factory_routing_and_reuse(monkeypatch, tmp_path, name):
    monkeypatch.setattr(settings, "pronunciation_engine", name)
    monkeypatch.setattr(settings, "ens3_model_dir", tmp_path / "old")
    monkeypatch.setattr(settings, "p2b_model_dir", tmp_path / "new")
    override = tmp_path / "separate" if name == "p2b_prod_conformer" else None
    monkeypatch.setattr(settings, "p2b_koel_dir", override)
    ens, new = Mock(), Mock()
    monkeypatch.setattr(factory, "Ens3Engine", ens)
    monkeypatch.setattr(engine, "P2BEngine", new)
    factory.get_engine.cache_clear()
    try:
        assert factory.get_engine() is factory.get_engine()
        if name == "ens3":
            ens.assert_called_once_with(tmp_path / "old")
            new.assert_not_called()
        else:
            new.assert_called_once_with(
                name, tmp_path / "new", override or tmp_path / "old" / "koel", settings.pronunciation_device
            )
            ens.assert_not_called()
    finally:
        factory.get_engine.cache_clear()


@pytest.mark.parametrize("e2e", [True, False])
@pytest.mark.parametrize("samples", [192081, 248000, 248001, 320081, 783361])
def test_stitch_covers_every_frame_at_exact_offsets(samples, e2e):
    wav = np.arange(samples, dtype=np.float32)
    sizes = []

    def encode(x):
        sizes.append(x.shape[-1])
        starts = x[0, :-399:320]
        return starts, starts[:, None] + 399

    a, b = hardstitch(encode, wav, torch.device("cpu"), e2e=e2e)
    np.testing.assert_array_equal(a, wav[:-399:320])
    np.testing.assert_array_equal(b[:, 0], wav[399::320])
    if samples > (248000 if e2e else 192080):
        assert max(sizes) == 192080 and len(sizes) > 1


def test_reference_bank_rounding_is_not_half_precision_compute():
    values = np.array([0.123456, 1.00001, -3.3333], dtype=np.float32)
    result = bank_round(values)
    assert result.dtype == np.float32
    assert not np.array_equal(values, result)
    np.testing.assert_array_equal(result, values.astype(np.float16).astype(np.float32))


@pytest.mark.parametrize("name", [None, *CHECKPOINTS])
def test_analyze_preserves_v2_metadata_and_phone_context(name):
    stream = BytesIO()
    with wave.open(stream, "wb") as f:
        f.setparams((1, 2, 16000, 0, "NONE", "not compressed"))
        f.writeframes(b"\xb0\x04" * 32000)

    class Stub:
        def score(self, audio, phones):
            assert phones == ["K", "AE", "T"]
            out = engine.watchdog430(
                CHECKPOINTS[name or "p2b_e2e_u16"],
                phones,
                np.array([[0.1, 0.8, 0.1], [0.1, 0.05, 0.85], [0.99, 0.01, 0]]),
                np.array([0.0, 0.999, 0.0, 0.0]),
            )
            out["spans"] = [{"start": i * 0.4, "end": (i + 1) * 0.4} for i in range(3)]
            out["inference_ms"] = 1.0
            return out

    stub = Stub()
    if name:
        stub.model_name = CHECKPOINTS[name].name
        stub.model_sha256 = CHECKPOINTS[name].sha256
        stub.source = name
    report = AnalysisResult.model_validate(
        analyze(
            stream.getvalue(),
            "read_aloud",
            "cat",
            {
                "model": "test",
                "model_sha256": "a" * 64,
                "segments": [{"text": "cat", "start": 0.0, "end": 2.0, "probability": 0.95}],
            },
            engine_factory=lambda: stub,
            lexicon=lambda word: ([["K", "AE", "T"]], "cmudict"),
        )
    )
    assert report.status == "completed" and report.schema_version == "pronunciation-v2"
    assert report.versions["model"] == (CHECKPOINTS[name].name if name else "S0_clean_ens3_o5_o4")
    assert report.versions["model_sha256"] == (CHECKPOINTS[name].sha256 if name else factory.BUNDLE_SHA)
    assert {i["kind"] for i in report.issues} == {"phone_omission", "phone_substitution", "phone_insertion"}
    for issue in report.issues:
        assert issue["source"] == (name or "ens3")
        assert issue["heard_phone"] is None
        assert 0 <= issue["start"] < issue["end"] <= 2.0


def test_bootstrap_pins_revision_verifies_before_install_and_keeps_existing_file(tmp_path, monkeypatch):
    from dataclasses import replace

    from scripts import download_p2b_koel0_models as bootstrap

    name = "p2b_e2e_u16"
    artifact = replace(CHECKPOINTS[name], sha256=sha256(b"approved").hexdigest())
    monkeypatch.setitem(CHECKPOINTS, name, artifact)
    response = Mock(side_effect=[BytesIO(b"corrupt"), BytesIO(b"approved")])
    monkeypatch.setattr(bootstrap, "urlopen", response)
    with pytest.raises(RuntimeError, match="digest mismatch"):
        bootstrap.install(name, tmp_path, False)
    target = tmp_path / artifact.path
    assert not list(target.parent.iterdir())
    bootstrap.install(name, tmp_path, False)
    assert response.call_args.args[0] == (
        "https://huggingface.co/minkhoaa/langfens-mdd-koel0-18k-v2/resolve/"
        "3763ecfae34e38ec8b84ac23f91f14f919882f8d/" + artifact.path
    )
    assert target.read_bytes() == b"approved"
    bootstrap.install(name, tmp_path, True)
    target.write_bytes(b"changed")
    with pytest.raises(RuntimeError, match="digest mismatch"):
        bootstrap.install(name, tmp_path, False)
    assert response.call_count == 2 and target.read_bytes() == b"changed"


def test_e2e_taps_are_post_encoder_norm_not_generic_hidden_states():
    from types import SimpleNamespace

    from app.services.p2b_runtime.e2e import Koel0L2MDD

    values = torch.linspace(-1, 1, 1024).view(1, 1, 1024)

    def layer(x, attention_mask):
        assert not attention_mask.any()
        return (x + 1,)

    enc = SimpleNamespace(
        layers=[layer] * 24,
        pos_conv_embed=torch.zeros_like,
        dropout=lambda x: x,
        layer_norm=lambda x: x.flip(-1),
    )
    base = SimpleNamespace(
        feature_extractor=lambda _: values.transpose(1, 2),
        feature_projection=lambda x: (x,),
        encoder=enc,
    )
    model = SimpleNamespace(koel=SimpleNamespace(wav2vec2=base, lm_head=lambda x: x[:, :, :79]))
    taps, lp = Koel0L2MDD._encode(model, torch.zeros((1, 400)))
    assert taps.shape == (1, 9, 1024) and lp.shape == (1, 79)
    assert taps[0, 0, 0] < 0 and taps[0, -1, 0] > 0


def test_unscoreable_recording_reports_configured_version_without_loading(monkeypatch):
    monkeypatch.setattr(settings, "pronunciation_engine", "p2b_prod_conformer")
    artifact = CHECKPOINTS["p2b_prod_conformer"]
    assert factory.model_version(None) == (artifact.name, artifact.sha256)
    assert factory.model_version(object()) == ("S0_clean_ens3_o5_o4", factory.BUNDLE_SHA)
