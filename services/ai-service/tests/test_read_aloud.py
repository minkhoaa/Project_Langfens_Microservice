"""Offline contract/whole-recording tests. Fake heads are not accuracy evidence."""

from hashlib import sha256
from io import BytesIO
import math
import struct
import wave

import pytest
from fastapi.testclient import TestClient

from app import read_aloud
from app.main import app
from app.services.pronunciation_analysis import IPA, TIPS, analyze, decode_wav
from app.services.pronunciation_lexicon import ipa_to_arpa, pronunciation
from app.services.text_alignment import align_words, words


def make_wav(seconds=2, value=1200):
    stream = BytesIO()
    with wave.open(stream, "wb") as wav:
        wav.setparams((1, 2, 16000, 0, "NONE", "not compressed"))
        wav.writeframes(struct.pack("<h", value) * int(16000 * seconds))
    return stream.getvalue()


def transcript(*texts):
    return {"model": "test-asr", "model_sha256": "a" * 64,
            "segments": [{"text": text, "start": i * 2, "end": i * 2 + 1.9, "probability": .9}
                         for i, text in enumerate(texts)]}


LEXICON = {"cats": ["K", "AE", "T", "S"], "nap": ["N", "AE", "P"],
           "birds": ["B", "ER", "D", "Z"], "sing": ["S", "IH", "NG"], "we": ["W", "IY"],
           "read": ["R", "IY", "D"], "books": ["B", "UH", "K", "S"]}


def lexicon(word):
    phones = LEXICON.get(word)
    return ([phones] if phones else []), ("cmudict" if phones else "unsupported")


class Model:
    def __init__(self, call="S", insertion=False):
        self.inputs = []
        self.call = call
        self.insertion = insertion

    def score(self, audio, phones):
        self.inputs.append((audio.copy(), list(phones)))
        duration = len(audio) / 16000
        return {"targets": [{"index": i, "canonical_phone": phone, "call": self.call, "error_prob": .7}
                            for i, phone in enumerate(phones)],
                "gaps": [{"index": i, "call": "I" if self.insertion else "N", "insertion_prob": .6}
                         for i in range(len(phones) + 1)],
                "spans": [{"start": i * duration / len(phones), "end": (i + 1) * duration / len(phones)}
                          for i in range(len(phones))], "inference_ms": 3}


def run(text="Cats nap. Birds sing.", mode="read_aloud", asr=None, model=None, **kwargs):
    model = model or Model()
    return analyze(make_wav(4), mode, text, asr or transcript("Cats nap.", "Birds sing."),
                   engine_factory=lambda: model, lexicon=kwargs.get("lexicon", lexicon))


def test_dynamic_text_analyzes_every_word_and_phone_in_first_and_last_segments():
    model = Model()
    report = run(model=model)
    assert [w["text"] for w in report["words"]] == ["Cats", "nap", "Birds", "sing"]
    assert report["coverage"]["phones_analyzed"] == 14
    assert report["coverage"]["gaps"] == 15
    assert {i["word_index"] for i in report["issues"]} == {0, 1, 2, 3}
    assert model.inputs[0][1] == LEXICON["cats"] + LEXICON["nap"]
    assert model.inputs[1][1] == LEXICON["birds"] + LEXICON["sing"]
    assert report["issues"][-1]["start"] >= 1.9
    assert report["issues"][-1]["end"] <= 4
    assert all(i["evidence"] == "suspected" and i["heard_phone"] is None for i in report["issues"])
    assert all(i["advice"] for i in report["issues"])
    assert report["validation_status"] == "not_human_validated"
    assert "band" not in report and "score" not in report


def test_omission_has_word_context_not_a_fabricated_missing_phone_interval():
    report = run(model=Model(call="O"))
    assert all(i["kind"] == "phone_omission" for i in report["issues"])
    assert all(i["start"] is not None and i["end"] > i["start"] for i in report["issues"])
    assert "forced alignment" in " ".join(report["limitations"])


def test_substitution_exposes_top1_heard_phone_and_insertion_context():
    class DetailedModel(Model):
        def score(self, audio, phones):
            base = super().score(audio, phones)
            for i, t in enumerate(base["targets"]):
                t["p_s"], t["p_o"] = (0.72, 0.08) if self.call == "S" else (0.05, 0.75)
                t["realized_top1"] = "SH" if i == 0 else ("<DEL>" if i == 1 else t["canonical_phone"])
            return base

    sub_report = run(model=DetailedModel(call="S"))
    first_issue = sub_report["issues"][0]
    assert first_issue["kind"] == "phone_substitution"
    assert first_issue["expected_phone"] == "k"
    assert first_issue["heard_phone"] is None
    assert first_issue["phone_index"] == 0
    assert first_issue["p_s"] == 0.72 and first_issue["p_o"] == 0.08
    assert first_issue["evidence"] == "suspected"
    assert sub_report["words"][0]["phones"][0]["heard_phone"] is None
    assert sub_report["issues"][1]["heard_phone"] is None
    assert sub_report["issues"][2]["heard_phone"] is None

    omi_report = run(model=DetailedModel(call="O"))
    assert all(i["heard_phone"] is None for i in omi_report["issues"])

    ins_report = run(model=DetailedModel(call="C", insertion=True))
    mid_ins = next(i for i in ins_report["issues"] if i["kind"] == "phone_insertion" and i["between"][0] and i["between"][1])
    assert mid_ins["between"] == ["k", "æ"]
    assert "/k/" in mid_ins["advice"] and "/æ/" in mid_ins["advice"]


def test_gaps_are_preserved_and_boundary_gaps_are_not_counted_twice():
    report = run(model=Model(call="C", insertion=True))
    assert len(report["gaps"]) == report["coverage"]["phones"] + 1
    assert len({g["index"] for g in report["gaps"]}) == len(report["gaps"])
    assert any(i["kind"] == "phone_insertion" for i in report["issues"])
    assert all(g["status"] == "analyzed" for g in report["gaps"])
    assert report["status"] == "completed"  # Cross-segment boundary is merged cleanly without locking to partial.


def test_free_speech_uses_the_actual_transcript_and_never_claims_missing_intended_words():
    report = run(text="", mode="free_speech", model=Model(call="C"))
    assert report["reference_source"] == "asr_inferred"
    assert report["reference"] == "Cats nap. Birds sing."
    assert report["issues"] == []
    assert any("intended words" in line for line in report["limitations"])
    assert not any(i["kind"].startswith("word_") for i in report["issues"])


def test_missing_word_is_only_an_asr_candidate_and_does_not_shift_later_audio():
    model = Model(call="C")
    report = run("Cats nap. Birds sing.", asr=transcript("Cats.", "Birds sing."), model=model)
    missing = next(i for i in report["issues"] if i["kind"] == "word_omission")
    assert missing["word"] == "nap" and missing["source"] == "asr_text_alignment"
    assert report["words"][1]["start"] is None
    assert all(p["call"] is None for p in report["words"][1]["phones"])
    assert model.inputs[1][1] == LEXICON["birds"] + LEXICON["sing"]
    assert report["words"][-1]["start"] >= 1.9


def test_audio_without_asr_text_is_reported_not_silently_excluded():
    report = run(asr=transcript("Cats nap."), text="Cats nap.")
    assert report["status"] == "partial"
    assert report["untranscribed_regions"] == [{"start": 1.9, "end": 4.0, "reason": "no_asr_text"}]


def test_extra_asr_word_is_not_silently_removed_from_acoustic_reference():
    report = run(asr=transcript("Cats read nap.", "Birds sing."))
    assert report["segments"][0]["reason"] == "asr_reference_mismatch"
    assert report["segments"][1]["status"] == "analyzed"
    assert any(i["kind"] == "word_insertion" and i["heard_text"] == "read" for i in report["issues"])


def test_reference_changes_are_sent_to_the_model_without_a_seed_lookup():
    first, second = Model(), Model()
    a = run(model=first)
    b = run("We read. Birds sing.", asr=transcript("We read.", "Birds sing."), model=second)
    assert first.inputs[0][1] != second.inputs[0][1]
    assert a["reference_sha256"] != b["reference_sha256"]
    assert a["audio_sha256"] == b["audio_sha256"]  # Content, not filename, is bound to the result.


def test_unclear_or_unsupported_reference_is_not_a_successful_no_error_result():
    for asr in (transcript("Unknown unknown.", "Unknown unknown."),
                {**transcript("Cats nap.", "Birds sing."), "segments": [
                    {**s, "probability": .1} for s in transcript("Cats nap.", "Birds sing.")["segments"]]}):
        report = run(text="", mode="free_speech", asr=asr)
        assert report["status"] == "failed"
        assert report["coverage"]["phones_analyzed"] == 0
        assert report["issues"] == []
        assert all(s["reason"] for s in report["segments"])


def test_valid_variants_do_not_become_asserted_substitution_errors():
    def variants(word):
        return ([["R", "IY", "D"], ["R", "EH", "D"]], "cmudict") if word == "read" else lexicon(word)
    report = run("We read. Birds sing.", asr=transcript("We read.", "Birds sing."), lexicon=variants)
    assert report["words"][1]["phones"][1]["status"] == "uncertain"
    assert not any(i["word_index"] == 1 and i["expected_phone"] == "i" for i in report["issues"])


def test_processing_budget_stops_before_more_words_reach_g2p(monkeypatch):
    from app.services import pronunciation_analysis
    from types import SimpleNamespace
    ticks = iter([0, 481])
    monkeypatch.setattr(pronunciation_analysis, "time", SimpleNamespace(monotonic=lambda: next(ticks)))
    with pytest.raises(TimeoutError):
        run()


def test_failed_alignment_is_not_published_as_c_or_uniform_timing():
    class Broken(Model):
        def score(self, *_):
            raise ValueError("ctc_alignment_failed")
    report = run(model=Broken())
    assert report["status"] == "failed"
    assert all(w["start"] is None for w in report["words"])
    assert report["coverage"]["phones_analyzed"] == 0


@pytest.mark.parametrize("asr", [
    {**transcript("Cats nap."), "segments": [{"text": "Cats nap.", "start": 0, "end": 9, "probability": .9}]},
    {**transcript("Cats nap."), "segments": [{"text": "Cats nap.", "start": math.nan, "end": 1, "probability": .9}]},
])
def test_invalid_asr_timing_is_rejected(asr):
    with pytest.raises(ValueError):
        run(asr=asr)


@pytest.mark.parametrize("raw", [b"bad", make_wav(value=0), make_wav(.1), make_wav(180.1)])
def test_invalid_audio_cannot_reach_the_engine(raw):
    with pytest.raises(ValueError):
        decode_wav(raw)


def test_text_alignment_handles_insertions_and_repeated_word_positions():
    edits = align_words(["we", "read", "read", "books"], ["we", "read", "books", "now"])
    assert [e[0] for e in edits].count("omission") == 1
    assert edits[-1] == ("insertion", None, 3)
    tokens = words("We read; we read.")
    assert tokens[1]["char_start"] != tokens[3]["char_start"]


def test_every_supported_phone_has_specific_practice_guidance():
    assert set(TIPS) == set(IPA)
    assert all(len(tip) >= 40 for tip in TIPS.values())


def test_lexicon_is_dynamic_and_oov_ipa_conversion_does_not_drop_unknown_symbols():
    assert pronunciation("worked")[0][0] == ["W", "ER", "K", "T"]
    assert pronunciation("reading")[0][0] != pronunciation("worked")[0][0]
    assert ipa_to_arpa("t\u200dʃˈɪldɹən") == ["CH", "IH", "L", "D", "R", "AH", "N"]
    with pytest.raises(ValueError):
        ipa_to_arpa("xyz💥")


@pytest.fixture
def client(monkeypatch):
    monkeypatch.setenv("PRONUNCIATION_INTERNAL_KEY", "test-key-" * 8)
    return TestClient(app)


def post(client, **overrides):
    raw = overrides.pop("raw", make_wav(4))
    return client.post("/internal/pronunciation/analyze", headers={"X-Pronunciation-Key": "test-key-" * 8},
        files={"audio": ("unrelated-name.wav", raw, "audio/wav")},
        data={"mode": "read_aloud", "reference": "Cats nap. Birds sing.",
              "transcription": __import__("json").dumps(transcript("Cats nap.", "Birds sing.")), **overrides})


def test_internal_worker_auth_is_fail_closed(client, monkeypatch):
    assert client.post("/internal/pronunciation/analyze").status_code == 401
    monkeypatch.delenv("PRONUNCIATION_INTERNAL_KEY")
    assert client.post("/internal/pronunciation/analyze").status_code == 503


def test_internal_api_uses_full_contract_and_binds_audio_and_reference(client, monkeypatch):
    monkeypatch.setattr(read_aloud, "analyze", lambda raw, mode, ref, asr, **_kw: analyze(
        raw, mode, ref, asr, engine_factory=lambda: Model(), lexicon=lexicon, **_kw))
    response = post(client)
    assert response.status_code == 200, response.text
    result = response.json()
    assert result["schema_version"] == "pronunciation-v2"
    assert len(result["words"]) == 4
    assert result["audio_sha256"] == sha256(make_wav(4)).hexdigest()
    assert client.post(
        "/api/v1/speaking/read-aloud/evaluate",
        headers={
            "X-Gateway-Internal-Secret": __import__("app.config", fromlist=["settings"]).settings.gateway_internal_auth_secret or "test-secret",
            "X-Authenticated-User-Id": "test-user",
        },
    ).status_code == 410


def test_bad_transcript_audio_and_mode_are_not_accepted(client, monkeypatch):
    monkeypatch.setattr(read_aloud, "analyze", lambda raw, mode, ref, asr, **_kw: analyze(
        raw, mode, ref, asr, engine_factory=lambda: Model(), lexicon=lexicon, **_kw))
    assert post(client, transcription="bad").status_code == 422
    assert post(client, raw=b"bad").status_code == 422
    assert post(client, mode="free_speech").status_code == 422
    assert post(client, reference="").status_code == 422


def test_model_unavailability_returns_503_not_an_invented_score(client, monkeypatch):
    def unavailable(*_):
        raise RuntimeError("missing local weights")
    monkeypatch.setattr(read_aloud, "analyze", unavailable)
    response = post(client)
    assert response.status_code == 503
    assert "call" not in response.json()


def test_worker_busy_is_not_reported_as_completed(client, monkeypatch):
    monkeypatch.setattr(read_aloud, "_MAX_QUEUE_WAITERS", 0)
    assert post(client).status_code == 429


def test_output_validation_error_returns_sanitized_422(client, monkeypatch):
    monkeypatch.setattr(read_aloud, "analyze", lambda *_args, **_kw: {"schema_version": "wrong"})
    response = post(client)
    assert response.status_code == 422
    assert "schema_version" not in response.json()["detail"]
