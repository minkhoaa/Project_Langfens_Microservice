"""
heuristic_eval_service.py
=========================
Computes roleplay speaking band estimates and off-topic consistency caps.

Public API
----------
enforce_consistency(content_score, off_topic) -> float | None
    Caps content_score at OFF_TOPIC_CONTENT_MAX when off_topic=True.

compute_overall_speaking_band(content, grammar, lexical, fluency, pronunciation, off_topic) -> float
    Returns an estimated IELTS-style speaking band on the 0.0–9.0 scale
    using a documented weighted formula.

Design notes
------------
* The overall speaking band uses IELTS-aligned criteria weights:
  - Fluency & Coherence   25 %
  - Lexical Resource       25 %
  - Grammatical Range      25 %
  - Pronunciation          25 %
  (Content relevance is an additional cap: if off_topic the band is reduced.)

* Band output is rounded to the nearest 0.5 (standard IELTS band increments).
"""

from __future__ import annotations

from app.services.pronunciation_band import round_half_band

# -----------------------------------------------------------------------
# Weights for the overall speaking band (maps onto IELTS criteria)
# -----------------------------------------------------------------------
_BAND_W_FLUENCY      = 0.25   # Fluency & Coherence
_BAND_W_LEXICAL      = 0.25   # Lexical Resource
_BAND_W_GRAMMAR      = 0.25   # Grammatical Range & Accuracy
_BAND_W_PRON         = 0.25   # Pronunciation

# IELTS full-band range
_BAND_MAX = 9.0

# Hard ceiling for content_score when off_topic=True
# Any LLM output above this is silently clamped server-side.
OFF_TOPIC_CONTENT_MAX: float = 0.25

# Content-relevance penalty applied in band calculation when off_topic=True
_OFF_TOPIC_CONTENT_CAP = 0.25   # content is treated as at most 25 % when off-topic


def enforce_consistency(
    *,
    content_score: float | None,
    off_topic: bool,
) -> float | None:
    """
    Server-side guard: if the learner was off-topic, cap content_score ≤ 0.25.

    This prevents the LLM from awarding high content scores to answers that
    it simultaneously flags as off-topic — a logical contradiction we must
    never expose in the API response.
    """
    if content_score is None:
        return content_score
    if off_topic and content_score > OFF_TOPIC_CONTENT_MAX:
        return OFF_TOPIC_CONTENT_MAX
    return content_score


def compute_overall_speaking_band(
    *,
    content_score: float | None,
    grammar_score: float | None,
    lexical_score: float | None,
    fluency_score: float | None,
    heuristic_pronunciation_score: float | None,
    off_topic: bool = False,
) -> float:
    """
    Return an estimated IELTS Speaking Band in [0.0, 9.0] (0.5 increments).

    Formula
    -------
    weighted_avg = 0.25*fluency + 0.25*lexical + 0.25*grammar + 0.25*pron
    band_raw     = weighted_avg * 9.0
    band         = round_half_band(band_raw)          (IELTS half-up rounding)

    Content relevance is applied as an additional cap:
    - If off_topic=True, content is treated as at most 0.25,
      which reduces the final band accordingly.
    - More precisely: if effective_content < content_score,
      a proportional penalty is subtracted from the final band.

    Returns the band clamped to [1.0, 9.0] (below 1 = Band 0, shown as 1).
    """
    f = fluency_score             if fluency_score             is not None else 0.5
    g = grammar_score             if grammar_score             is not None else 0.5
    l = lexical_score             if lexical_score             is not None else 0.5  # noqa: E741
    p = heuristic_pronunciation_score if heuristic_pronunciation_score is not None else 0.5
    c = content_score             if content_score             is not None else 0.5

    # Apply off-topic content cap
    effective_content = min(c, _OFF_TOPIC_CONTENT_CAP) if off_topic else c

    # IELTS four-criterion weighted average (language quality only)
    language_avg = _BAND_W_FLUENCY * f + _BAND_W_LEXICAL * l + _BAND_W_GRAMMAR * g + _BAND_W_PRON * p

    # Content penalty: difference between real and effective content, scaled
    content_penalty = max(0.0, c - effective_content) * 0.5   # soft penalty

    # Final band
    band_raw = (language_avg - content_penalty) * _BAND_MAX
    band_clamped = min(max(band_raw, 1.0), 9.0)

    # Hard ceiling: off-topic answers can never achieve a high band,
    # regardless of how well the LLM rates the language quality.
    # An IELTS examiner would never award a top band for a completely
    # irrelevant answer, even if individual sentences are grammatical.
    if off_topic:
        band_clamped = min(band_clamped, 5.0)

    # Round to nearest 0.5 using IELTS half-up rounding
    return round_half_band(band_clamped)

