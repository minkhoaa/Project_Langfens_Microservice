"""Offline smoke for the fixed RQ1 read-aloud fixture; never imported by a service."""

import argparse
from hashlib import file_digest
import json
from pathlib import Path

from feedback_v2_reference import route

# shortcut: this single prompt has a hand-checked word map; require vetted mappings for other prompts.
REFERENCE = "Please wait."
PHONES = "P L IY Z W EY T".split()
FOCUS_INDEX = 6
FOCUS = {"word": "wait", "phone": "T"}
KOEL_SHA256 = {
    "model.safetensors": "b657c0cfec7f8eea35ed025d1ad7b3375e7f44ad748499371b7d0ae83ec8463c",
    "config.json": "f8f9f09906ec24db8061757c3fa9e3da855fc3cc27cded412ae79e51573fc79c",
}


def sha256(path):
    with path.open("rb") as stream:
        return file_digest(stream, "sha256").hexdigest()


def require_sha256(path, expected):
    if sha256(path) != expected:
        raise ValueError(f"SHA-256 mismatch: {path}")


def main():
    parser = argparse.ArgumentParser(description=f"Offline RQ1 smoke for {REFERENCE!r}")
    parser.add_argument("wav", type=Path, help="Mono 16 kHz WAV for the fixed reference prompt")
    wav = parser.parse_args().wav

    import soundfile as sf
    from deploy.koel_ens3_mdd import KoelEns3MDDEngine
    from research.KOEL_MDD_BRANCH_ABLATION_20261119_v1.models import pilot

    info = sf.info(wav)
    if (info.format, info.channels, info.samplerate) != ("WAV", 1, 16000):
        raise ValueError("Expected a mono 16 kHz WAV")

    card_path = Path(__file__).parent / "evidence" / "BUNDLE_CARD.json"
    card = json.loads(card_path.read_text(encoding="utf-8"))
    bundle = pilot.REPO_ROOT / card["bundle_path"]
    # The research engine deserializes a .pt file; only load the handoff bundle.
    require_sha256(bundle, card["bundle_sha256"])
    for name, expected in KOEL_SHA256.items():
        require_sha256(pilot.WEIGHTS_DIR / name, expected)

    engine = KoelEns3MDDEngine(bundle, device="cpu")
    policy = card["policy_cal_locked"]
    assert len(engine.heads) == policy["n_seeds"]
    assert engine.policy["ensemble_mode"] == policy["ensemble_mode"]
    for key in ("tau_t", "rho_o", "tau_g", "gap_temp", "gap_bias"):
        assert round(engine.policy[key], 6) == policy[key], key

    result = engine.score_wav(wav, PHONES)
    targets, gaps = result["targets"], result["gaps"]
    assert [(t["index"], t["canonical_phone"]) for t in targets] == list(enumerate(PHONES))
    assert [g["index"] for g in gaps] == list(range(len(PHONES) + 1))
    assert all(t["call"] in ("C", "S", "O") and 0 <= t["error_prob"] <= 1 for t in targets)
    assert all(g["call"] in ("N", "I") and 0 <= g["insertion_prob"] <= 1 for g in gaps)

    # Exercise the unverified rule branches even if this WAV gives only a C at the focus.
    assert [route(FOCUS, call, verified=None)["action"] for call in ("C", "S", "O")] == [
        "no_alert", "listen_again", "listen_again",
    ]
    focus_call = targets[FOCUS_INDEX]["call"]
    feedback = route(FOCUS, focus_call, verified=None)
    print(json.dumps({
        "status": "PASS",
        "reference": REFERENCE,
        "reference_phones": PHONES,
        "wav_sha256": sha256(wav),
        "wav_duration_s": round(info.duration, 3),
        "bundle_sha256": card["bundle_sha256"],
        "koel_sha256": KOEL_SHA256,
        "device": str(engine.device),
        "target_calls": [t["call"] for t in targets],
        "gap_calls": [g["call"] for g in gaps],
        "focus_call": focus_call,
        "feedback": [] if feedback["action"] == "no_alert" else [feedback],
        "inference_timing_ms": result["timing_ms"],
    }, ensure_ascii=False, indent=2, allow_nan=False))


if __name__ == "__main__":
    main()
