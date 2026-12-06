"""Deterministic 0-LLM acoustic fluency metrics from Whisper timestamps and audio VAD."""

from __future__ import annotations

import re
from typing import Any, Sequence

import numpy as np

_FILLED_PAUSES = frozenset({"um", "uh", "er", "erm", "ah", "uhh", "umm", "hmm", "mm", "ehm"})
_CLAUSE_CONJUNCTIONS = frozenset({
    "and", "but", "or", "so", "because", "although", "though", "while", "when", "where",
    "which", "that", "who", "whom", "whose", "since", "unless", "until", "if", "however",
    "therefore", "moreover", "furthermore", "meanwhile", "then",
})
_PAUSE_THRESHOLD_SEC = 0.25
_CLAUSE_PUNCT_RE = re.compile(r"[.,;?!:\-—]$")
_WORD_NORM_RE = re.compile(r"[a-z0-9']+")


def _vad_speech_intervals(
    audio: np.ndarray,
    sample_rate: int = 16000,
    frame_ms: int = 20,
    hop_ms: int = 10,
    min_silence_sec: float = _PAUSE_THRESHOLD_SEC,
) -> tuple[float, list[tuple[float, float]]]:
    """Compute energy-based VAD phonation time and silent pause intervals (seconds)."""
    if audio.size == 0:
        return 0.0, []
    frame_len = max(1, int(sample_rate * frame_ms / 1000))
    hop_len = max(1, int(sample_rate * hop_ms / 1000))
    if audio.size < frame_len:
        rms = float(np.sqrt(np.mean(audio ** 2)))
        dur = audio.size / sample_rate
        return (dur, []) if rms > 1e-4 else (0.0, [(0.0, dur)])

    n_frames = 1 + (audio.size - frame_len) // hop_len
    frames = np.lib.stride_tricks.as_strided(
        audio,
        shape=(n_frames, frame_len),
        strides=(audio.strides[0] * hop_len, audio.strides[0]),
    )
    rms = np.sqrt(np.mean(frames ** 2, axis=1))
    peak_ref = float(np.percentile(rms, 95))
    noise_floor = float(np.percentile(rms, 10))
    threshold = max(1e-4, noise_floor * 2.5, peak_ref * 0.06)
    speech_mask = rms >= threshold

    hop_sec = hop_len / sample_rate
    speech_time = float(np.sum(speech_mask) * hop_sec)

    pauses: list[tuple[float, float]] = []
    in_silence = False
    sil_start = 0
    for idx, is_speech in enumerate(speech_mask):
        if not is_speech and not in_silence:
            in_silence = True
            sil_start = idx
        elif is_speech and in_silence:
            in_silence = False
            s_t = sil_start * hop_sec
            e_t = idx * hop_sec
            if e_t - s_t >= min_silence_sec:
                pauses.append((s_t, e_t))
    if in_silence:
        s_t = sil_start * hop_sec
        e_t = audio.size / sample_rate
        if e_t - s_t >= min_silence_sec:
            pauses.append((s_t, e_t))

    return speech_time, pauses


def _extract_word_timeline(segments: Sequence[dict[str, Any]]) -> list[dict[str, Any]]:
    """Build ordered word list with timestamps from Whisper word timestamps or segment interpolation."""
    timeline: list[dict[str, Any]] = []
    for seg in segments:
        seg_start = float(seg["start"])
        seg_end = float(seg["end"])
        seg_words = seg.get("words")
        if seg_words:
            for w in seg_words:
                raw = str(w.get("word") or w.get("text") or "").strip()
                if not raw:
                    continue
                norm = "".join(_WORD_NORM_RE.findall(raw.lower().replace("\u2019", "'")))
                if not norm:
                    continue
                w_start = float(w.get("start", seg_start))
                w_end = float(w.get("end", seg_end))
                if w_end < w_start:
                    w_end = w_start
                timeline.append({
                    "raw": raw,
                    "norm": norm,
                    "start": w_start,
                    "end": w_end,
                    "ends_clause": bool(_CLAUSE_PUNCT_RE.search(raw)),
                })
        else:
            raw_tokens = [t for t in str(seg.get("text", "")).strip().split() if t]
            parsed = []
            for tok in raw_tokens:
                norm = "".join(_WORD_NORM_RE.findall(tok.lower().replace("\u2019", "'")))
                if norm:
                    parsed.append((tok, norm, bool(_CLAUSE_PUNCT_RE.search(tok))))
            if not parsed:
                continue
            step = max(0.0, seg_end - seg_start) / len(parsed)
            for idx, (tok, norm, ends_clause) in enumerate(parsed):
                timeline.append({
                    "raw": tok,
                    "norm": norm,
                    "start": seg_start + idx * step,
                    "end": seg_start + (idx + 1) * step,
                    "ends_clause": ends_clause,
                })
    return timeline


def compute_fluency_metrics(
    audio: np.ndarray,
    segments: Sequence[dict[str, Any]],
    duration: float,
    *,
    sample_rate: int = 16000,
) -> dict[str, Any]:
    """Compute deterministic 0-LLM acoustic fluency metrics from audio VAD and ASR timestamps."""
    dur = max(float(duration), len(audio) / sample_rate if audio.size else 0.0, 1e-6)
    speech_time_sec, vad_pauses = _vad_speech_intervals(audio, sample_rate=sample_rate)
    timeline = _extract_word_timeline(segments)

    total_tokens = len(timeline)
    filled_count = sum(1 for w in timeline if w["norm"] in _FILLED_PAUSES)
    lexical_count = max(0, total_tokens - filled_count)

    # Effective phonation time bounded cleanly by total duration
    phonation_sec = min(dur, max(speech_time_sec, 0.0))
    if phonation_sec <= 0.0 and total_tokens > 0:
        phonation_sec = sum(max(0.05, w["end"] - w["start"]) for w in timeline)
        phonation_sec = min(dur, phonation_sec)

    wpm = round(lexical_count / (dur / 60.0), 2) if lexical_count > 0 else 0.0
    articulation_rate = round(lexical_count / (phonation_sec / 60.0), 2) if (lexical_count > 0 and phonation_sec > 0) else 0.0
    filled_pause_density = round(filled_count / max(total_tokens, 1), 4)

    # Combine inter-word timestamp gaps >= 0.25s and VAD silent pauses spanning word boundaries
    pause_events = 0
    mid_clause_pauses = 0
    runs: list[int] = []
    cur_run = 0

    for i, w in enumerate(timeline):
        if w["norm"] not in _FILLED_PAUSES:
            cur_run += 1
        if i + 1 < total_tokens:
            nxt = timeline[i + 1]
            word_gap = nxt["start"] - w["end"]
            has_vad_pause = any(
                p_start >= w["start"] - 0.05 and p_end <= nxt["end"] + 0.05 and (p_end - p_start) >= _PAUSE_THRESHOLD_SEC
                for p_start, p_end in vad_pauses
            )
            if word_gap >= _PAUSE_THRESHOLD_SEC or has_vad_pause:
                pause_events += 1
                is_boundary = w["ends_clause"] or nxt["norm"] in _CLAUSE_CONJUNCTIONS
                if not is_boundary:
                    mid_clause_pauses += 1
                if cur_run > 0:
                    runs.append(cur_run)
                    cur_run = 0

    if cur_run > 0:
        runs.append(cur_run)

    mlr = round(float(sum(runs) / len(runs)), 2) if runs else 0.0
    mid_clause_pause_rate = round(mid_clause_pauses / max(lexical_count, 1), 4)

    return {
        "wpm": wpm,
        "articulation_rate": articulation_rate,
        "mid_clause_pause_rate": mid_clause_pause_rate,
        "mlr": mlr,
        "filled_pause_density": filled_pause_density,
        "word_count": lexical_count,
        "filled_pause_count": filled_count,
        "pause_count": pause_events,
        "mid_clause_pause_count": mid_clause_pauses,
        "speech_time_sec": round(phonation_sec, 3),
        "duration_sec": round(dur, 3),
    }
