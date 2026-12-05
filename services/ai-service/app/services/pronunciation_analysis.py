"""Whole-recording analysis. ASR edits and acoustic candidates remain separate evidence."""

from hashlib import sha256
from io import BytesIO
import logging
import math
import time
import wave

from app.services.pronunciation_engine import BUNDLE_SHA, get_engine
from app.services.pronunciation_lexicon import lexicon_version, pronunciation
from app.services.text_alignment import align_words, words

logger = logging.getLogger(__name__)
MAX_SECONDS = 180
MAX_BYTES = 25 * 1024 * 1024
POLICY = "whole-recording-candidates-v1"
IPA = dict(zip(
    "AA AE AH AO AW AY B CH D DH EH ER EY F G HH IH IY JH K L M N NG OW OY P R S SH T TH UH UW V W Y Z ZH".split(),
    "ɑ æ ə/ʌ ɔ aʊ aɪ b tʃ d ð ɛ ɚ/ɜr eɪ f ɡ h ɪ i dʒ k l m n ŋ oʊ ɔɪ p r s ʃ t θ ʊ u v w j z ʒ".split(), strict=True,
))
TIPS = {
    "T": "Place the tongue tip behind the upper teeth. Practise the final consonant in the whole word; a strong audible release is not required.",
    "D": "Place the tongue tip behind the upper teeth and use voicing. Practise in the whole word; do not force a strong final release.",
    "TH": "Place the tongue lightly between the teeth and let air flow without voicing.",
    "DH": "Place the tongue lightly between the teeth and let air flow with voicing.",
    "S": "Keep a narrow airflow near the ridge behind the upper teeth, without voicing.",
    "Z": "Keep a narrow airflow near the ridge behind the upper teeth, with voicing.",
    "SH": "Round the lips slightly and direct airflow behind the tooth ridge, without voicing.",
    "ZH": "Round the lips slightly and direct airflow behind the tooth ridge, with voicing.",
    "F": "Touch the upper teeth lightly to the lower lip and let air flow without voicing.",
    "V": "Touch the upper teeth lightly to the lower lip and let air flow with voicing.",
    "P": "Close both lips, then release air without voicing.",
    "B": "Close both lips, then release with voicing.",
    "K": "Raise the back of the tongue toward the soft palate, then release without voicing.",
    "G": "Raise the back of the tongue toward the soft palate, then release with voicing.",
    "L": "Touch the tongue tip to the ridge behind the upper teeth, letting air flow around its sides.",
    "R": "Shape the tongue for English /r/ without tapping it against the roof of the mouth.",
    "M": "Close both lips and let the voiced sound pass through the nose.",
    "N": "Touch the tongue tip behind the upper teeth and let the voiced sound pass through the nose.",
    "NG": "Raise the back of the tongue and let the voiced sound pass through the nose.",
    "CH": "Begin with a tongue closure behind the tooth ridge, then release into an unvoiced /ʃ/ sound.",
    "JH": "Begin with a tongue closure behind the tooth ridge, then release with voicing into /ʒ/.",
    "HH": "Let a gentle breath flow through the open mouth into the following vowel.",
    "W": "Round the lips, then glide into the following vowel without using the upper teeth.",
    "Y": "Raise the front of the tongue toward the hard palate, then glide into the following vowel.",
    "AA": "Open the jaw and keep the tongue low and toward the back; practise the vowel within the word.",
    "AE": "Open the jaw with the tongue low and toward the front, as in the vowel in cat.",
    "AH": "Check the word's stress: use a relaxed central schwa in an unstressed syllable, or the fuller central vowel in cup when stressed.",
    "AO": "Round the lips with the tongue toward the back. The vowel in thought varies across accepted accents; do not force a contrast your accent merges.",
    "AW": "Glide from an open vowel toward a rounded vowel, as in now; keep the glide within one syllable.",
    "AY": "Glide from an open vowel toward a high front vowel, as in my; keep the glide within one syllable.",
    "EH": "Keep the tongue toward the front and the jaw moderately open, as in bed.",
    "ER": "Use the r-coloured central vowel for this US-English reference without adding a separate extra syllable.",
    "EY": "Glide from a mid front vowel toward a high front vowel, as in day.",
    "IH": "Use a relaxed, short front vowel, as in sit, rather than stretching it into the vowel in see.",
    "IY": "Raise the tongue toward the front with the lips unrounded, as in see; practise it in the whole word.",
    "OW": "Start with a mid back rounded vowel and glide upward, as in go.",
    "OY": "Glide from a rounded back vowel toward a high front vowel, as in boy.",
    "UH": "Use a relaxed, short back vowel with light lip rounding, as in book.",
    "UW": "Raise the tongue toward the back and round the lips, as in food; avoid adding an extra syllable.",
}


def decode_wav(raw: bytes):
    import numpy as np
    if not raw or len(raw) > MAX_BYTES:
        raise ValueError("Use a non-empty recording up to 25 MiB.")
    try:
        with wave.open(BytesIO(raw), "rb") as wav:
            if (wav.getnchannels(), wav.getsampwidth(), wav.getframerate()) != (1, 2, 16000):
                raise ValueError("The worker requires normalized mono 16 kHz PCM16 WAV.")
            frames = wav.getnframes()
            if not 4000 <= frames <= MAX_SECONDS * 16000:
                raise ValueError("Record between 0.25 and 180 seconds.")
            data = wav.readframes(frames)
            if len(data) != frames * 2:
                raise ValueError("Incomplete WAV recording.")
    except (wave.Error, EOFError) as exc:
        raise ValueError("Invalid PCM WAV recording.") from exc
    audio = np.frombuffer(data, dtype="<i2").astype(np.float32) / 32768
    if not np.any(audio) or float(np.max(np.abs(audio))) < 0.0001:
        raise ValueError("No audible recording. Please record again.")
    return audio


def _variant_positions(variants: list[list[str]]) -> set[int]:
    canonical = variants[0]
    if any(len(v) != len(canonical) for v in variants):
        return set(range(len(canonical)))
    return {i for i, phone in enumerate(canonical) if any(v[i] != phone for v in variants)}


def _heard_ipa(target: dict, expected_phone: str) -> str | None:
    realized = target.get("realized_top1")
    if not isinstance(realized, str) or realized == "<DEL>" or realized == expected_phone:
        return None
    return IPA.get(realized)


def _prob(value) -> float | None:
    if isinstance(value, (int, float)) and not isinstance(value, bool) and math.isfinite(value) and 0 <= value <= 1:
        return round(float(value), 4)
    return None


def analyze(raw: bytes, mode: str, reference: str, transcription: dict, *, engine_factory=get_engine,
            lexicon=pronunciation) -> dict:
    deadline = time.monotonic() + 8 * 60
    audio = decode_wav(raw)
    duration = len(audio) / 16000
    if mode not in ("read_aloud", "free_speech"):
        raise ValueError("Choose read_aloud or free_speech.")
    if mode == "read_aloud" and not reference.strip():
        raise ValueError("Provide the full reading text.")
    if mode == "free_speech" and reference.strip():
        raise ValueError("Use read_aloud when providing an intended text.")
    if len(reference) > 6000 or any(c.isalpha() and not c.isascii() for c in reference):
        raise ValueError("Use English reading text up to 6000 characters.")

    segments = transcription.get("segments", [])
    if not segments or len(segments) > 600:
        raise ValueError("A timed transcript is required; no speech was recognized.")
    heard, previous_end = [], 0.0
    transcript_parts = []
    for index, segment in enumerate(segments):
        start, end = float(segment["start"]), float(segment["end"])
        probability = float(segment["probability"])
        if not (all(math.isfinite(x) for x in (start, end, probability)) and
                0 <= start < end <= duration + 0.1 and start >= previous_end - 0.1 and 0 <= probability <= 1):
            raise ValueError("Invalid or overlapping ASR timestamps.")
        previous_end = end
        text = segment["text"].strip()
        if len(text) > 6000:
            raise ValueError("ASR segment is too long.")
        offset = sum(len(part) + 1 for part in transcript_parts)
        transcript_parts.append(text)
        for word in words(text):
            heard.append({**word, "segment": index, "char_start": word["char_start"] + offset,
                          "char_end": word["char_end"] + offset})
    transcript = " ".join(transcript_parts)
    untranscribed, cursor = [], 0.0
    for segment in segments:
        if segment["start"] - cursor > .15:
            untranscribed.append({"start": round(cursor, 3), "end": round(segment["start"], 3), "reason": "no_asr_text"})
        cursor = max(cursor, segment["end"])
    if duration - cursor > .15:
        untranscribed.append({"start": round(cursor, 3), "end": round(duration, 3), "reason": "no_asr_text"})
    if not heard or len(heard) > 600:
        raise ValueError("Use a recording with 1–600 recognized English words.")
    text = reference if mode == "read_aloud" else transcript
    expected = words(text)
    if not expected:
        raise ValueError("No English words to analyze.")
    edits = align_words([w["normalized"] for w in expected], [w["normalized"] for w in heard])
    mapped = {ref: hyp for kind, ref, hyp in edits if ref is not None and hyp is not None}
    result_words, phone_count = [], 0
    for index, word in enumerate(expected):
        if time.monotonic() >= deadline:
            raise TimeoutError("Pronunciation processing exceeded its time limit.")
        variants, source = lexicon(word["normalized"])
        variants = [list(v) for v in variants]
        ambiguous = _variant_positions(variants) if variants else set()
        phones = []
        for pos, phone in enumerate(variants[0] if variants else []):
            if phone not in IPA:
                raise ValueError("Reference phoneme is not supported by ENS3.")
            phones.append({"index": phone_count, "phone": phone, "ipa": IPA[phone], "call": None,
                           "status": "unassessed", "reason": "not_analyzed", "signal": None,
                           "start": None, "end": None, "variant": pos in ambiguous})
            phone_count += 1
        result_words.append({"index": index, **word, "source": source, "variants": variants,
                             "heard": heard[mapped[index]]["text"] if index in mapped else None,
                             "status": "unassessed", "reason": "not_in_asr" if index not in mapped else "not_analyzed",
                             "start": None, "end": None, "phones": phones})
    gaps = [{"index": i, "call": None, "status": "unassessed", "reason": "segment_boundary_or_unmapped",
             "signal": None, "start": None, "end": None} for i in range(phone_count + 1)]
    issues = []

    def issue(kind, word_index, start, end, *, phone=None, phone_index=None, heard_phone=None,
              signal=None, p_s=None, p_o=None, between=None, heard_text=None):
        word = result_words[word_index] if word_index is not None else None
        if phone:
            advice = TIPS.get(phone, f"Practise /{IPA[phone]}/ slowly in the whole word, then in its phrase.")
        elif kind == "phone_insertion":
            if between and between[0] and between[1]:
                advice = f"Practise moving smoothly from /{between[0]}/ to /{between[1]}/ without adding an extra sound in between. This insertion is not yet confirmed."
            else:
                advice = "Practise the whole phrase without adding an extra sound between the expected sounds. This insertion is not yet confirmed."
        else:
            advice = "Check this part against the intended reading text. The difference may be an ASR mistake, not a pronunciation error."
        item = {"id": f"issue-{len(issues)}", "kind": kind, "word_index": word_index,
                "word": word["text"] if word else heard_text, "expected_phone": IPA.get(phone),
                "heard_phone": heard_phone, "heard_text": heard_text, "evidence": "suspected",
                "source": "ens3" if kind.startswith("phone_") else "asr_text_alignment",
                "signal": signal, "start": start, "end": end, "advice": advice}
        if phone_index is not None:
            item["phone_index"] = phone_index
        if p_s is not None:
            item["p_s"] = p_s
        if p_o is not None:
            item["p_o"] = p_o
        if between is not None:
            item["between"] = between
        issues.append(item)

    if mode == "read_aloud":
        for position, (kind, ref, hyp) in enumerate(edits):
            if kind == "match":
                continue
            anchor = hyp
            if anchor is None:
                anchor = next((j for _, _, j in edits[position + 1:] if j is not None), None)
                if anchor is None:
                    anchor = next((j for _, _, j in reversed(edits[:position]) if j is not None), None)
            region = segments[heard[anchor]["segment"]] if anchor is not None else None
            issue(f"word_{kind}", ref, region["start"] if region else None, region["end"] if region else None,
                  heard_text=heard[hyp]["text"] if hyp is not None else None)

    by_segment = [[] for _ in segments]
    for ref, hyp in mapped.items():
        by_segment[heard[hyp]["segment"]].append(ref)
    reports, total_ms, model = [], 0.0, None
    for segment_id, segment in enumerate(segments):
        if time.monotonic() >= deadline:
            raise TimeoutError("Pronunciation processing exceeded its time limit.")
        indices = sorted(by_segment[segment_id])
        start = max(0.0, float(segment["start"]) - 0.08)
        end = min(duration, float(segment["end"]) + 0.08)
        report = {"index": segment_id, "start": start, "end": end, "status": "unassessed", "reason": None}
        reports.append(report)
        reason = None
        # Skipping an ASR insertion would manufacture a different acoustic reference.
        has_insertion = any(kind == "insertion" and heard[hyp]["segment"] == segment_id for kind, _, hyp in edits)
        if not indices or has_insertion:
            reason = "asr_reference_mismatch"
        elif end - start > 15:
            reason = "asr_segment_too_long"
        elif segment["probability"] < 0.5:
            reason = "asr_uncertain"
        elif any(not result_words[i]["phones"] for i in indices):
            reason = "unsupported_reference_word"
        elif indices != list(range(indices[0], indices[-1] + 1)):
            reason = "asr_reference_mismatch"
        if reason:
            report["reason"] = reason
            for i in indices:
                result_words[i]["reason"] = reason
            continue
        local = [phone for i in indices for phone in result_words[i]["phones"]]
        canonical = [p["phone"] for p in local]
        if model is None:
            model = engine_factory()  # Configuration failures must not masquerade as a correct recording.
        try:
            prediction = model.score(audio[int(start * 16000):int(end * 16000)], canonical)
            if (len(prediction["targets"]) != len(local) or len(prediction["spans"]) != len(local) or
                    len(prediction["gaps"]) != len(local) + 1):
                raise ValueError("model_mapping_mismatch")
            if any(target["index"] != i or target["canonical_phone"] != canonical[i]
                   or target["call"] not in ("C", "S", "O") for i, target in enumerate(prediction["targets"])):
                raise ValueError("model_mapping_mismatch")
            if any(not math.isfinite(t["error_prob"]) or not 0 <= t["error_prob"] <= 1 for t in prediction["targets"]):
                raise ValueError("invalid_model_signal")
            if any(g["index"] != i or g["call"] not in ("N", "I") or not math.isfinite(g["insertion_prob"])
                   or not 0 <= g["insertion_prob"] <= 1 for i, g in enumerate(prediction["gaps"])):
                raise ValueError("invalid_model_gap")
            for span in prediction["spans"]:
                if not (0 <= span["start"] < span["end"] <= end - start + 0.001):
                    raise ValueError("invalid_ctc_timestamp")
        except Exception:
            logger.exception("Pronunciation segment inference failed (segment=%s)", segment_id)
            report["reason"] = "alignment_or_inference_failed"
            for i in indices:
                result_words[i]["reason"] = report["reason"]
            continue
        total_ms += prediction["inference_ms"]
        report["status"] = "analyzed"
        for i, (phone, target, span) in enumerate(zip(local, prediction["targets"], prediction["spans"], strict=True)):
            word_index = next(w for w in indices if any(p["index"] == phone["index"] for p in result_words[w]["phones"]))
            word = result_words[word_index]
            uncertain = phone["variant"] or word["source"] != "cmudict"
            heard_phone = _heard_ipa(target, phone["phone"]) if (not uncertain and target["call"] == "S") else None
            p_s, p_o = _prob(target.get("p_s")), _prob(target.get("p_o"))
            phone.update(call=target["call"], signal=target["error_prob"], heard_phone=heard_phone,
                         p_s=p_s, p_o=p_o, start=round(start + span["start"], 3),
                         end=round(start + span["end"], 3), timing_kind="context_anchor" if target["call"] == "O" else "ctc_approximate",
                         status="uncertain" if uncertain else "analyzed",
                         reason="reference_variant_or_g2p" if uncertain else None)
            if not uncertain and target["call"] in ("S", "O"):
                # O has no trustworthy phoneme interval; replay the surrounding word below.
                issue("phone_substitution" if target["call"] == "S" else "phone_omission", word_index,
                      None, None, phone=phone["phone"], phone_index=phone["index"],
                      heard_phone=heard_phone, signal=phone["signal"], p_s=p_s, p_o=p_o)
        for i in indices:
            word = result_words[i]
            word["start"] = min(p["start"] for p in word["phones"])
            word["end"] = max(p["end"] for p in word["phones"])
            word["status"] = "analyzed" if all(p["status"] == "analyzed" for p in word["phones"]) else "uncertain"
            word["reason"] = None if word["status"] == "analyzed" else "reference_variant_or_g2p"
        for n, gap_prediction in enumerate(prediction["gaps"]):
            left = local[n - 1]["index"] if n else -1
            right = local[n]["index"] if n < len(local) else phone_count
            if right != left + 1:
                continue
            left_phone = local[n - 1] if n else local[0]
            right_phone = local[n] if n < len(local) else local[-1]
            between = [local[n - 1]["ipa"] if n else None, local[n]["ipa"] if n < len(local) else None]
            uncertain = left_phone["status"] != "analyzed" or right_phone["status"] != "analyzed"
            gaps[right].update(call=gap_prediction["call"], signal=gap_prediction["insertion_prob"],
                               between=between, status="uncertain" if uncertain else "analyzed",
                               reason="reference_uncertain" if uncertain else None,
                               start=left_phone["start"], end=right_phone["end"])
            if not uncertain and gap_prediction["call"] == "I":
                word_index = next(i for i in indices if any(p["index"] == right_phone["index"] for p in result_words[i]["phones"]))
                issue("phone_insertion", word_index, left_phone["start"], right_phone["end"],
                      signal=gap_prediction["insertion_prob"], between=between)

    for item in issues:
        if item["source"] == "ens3" and item["start"] is None:
            word = result_words[item["word_index"]]
            item["start"] = max(0.0, word["start"] - 0.15)
            item["end"] = min(duration, word["end"] + 0.15)
    phones = [p for w in result_words for p in w["phones"]]
    assessed = sum(p["status"] == "analyzed" for p in phones)
    unknown_words = sum(w["status"] != "analyzed" for w in result_words)
    status = "completed" if unknown_words == 0 and not untranscribed and all(g["status"] == "analyzed" for g in gaps) else "partial"
    if not any(s["status"] == "analyzed" for s in reports):
        status = "failed"
    return {
        "schema_version": "pronunciation-v2", "status": status, "mode": mode,
        "validation_status": "not_human_validated", "reference": text,
        "reference_source": "user_text" if mode == "read_aloud" else "asr_inferred",
        "reference_sha256": sha256(text.encode()).hexdigest(), "transcript": transcript,
        "audio_sha256": sha256(raw).hexdigest(), "duration": round(duration, 3),
        "versions": {"model": "S0_clean_ens3_o5_o4", "model_sha256": BUNDLE_SHA, "policy": POLICY,
                     "lexicon": lexicon_version(), "asr": transcription["model"],
                     "asr_sha256": transcription["model_sha256"], "timing": "xlsr-ctc-approximate-v1"},
        "words": result_words, "gaps": gaps, "segments": reports, "issues": issues, "untranscribed_regions": untranscribed,
        "coverage": {"words": len(result_words), "words_analyzed": len(result_words) - unknown_words,
                     "phones": len(phones), "phones_analyzed": assessed, "gaps": len(gaps),
                     "gaps_analyzed": sum(g["status"] == "analyzed" for g in gaps),
                     "segments": len(reports), "segments_analyzed": sum(s["status"] == "analyzed" for s in reports)},
        "inference_ms": round(total_ms, 2),
        "limitations": ["These are model candidates, not confirmed diagnoses or an IELTS band.",
                        "ASR differences do not prove missing words or pronunciation errors.",
                        "CTC timing is approximate; a forced alignment does not prove an omitted sound was present.",
                        "Regions without ASR text may contain silence or unrecognized speech; they are not assumed correct.",
                        "The 39-phone inventory does not assess stress or intonation; AH/ER display broad reduced/full vowel alternatives.",
                        "English ASR is assumed. Speaker separation and noise robustness have not been independently validated."] +
                       (["Without intended text, omitted intended words or sentences cannot be identified."] if mode == "free_speech" else []),
    }
