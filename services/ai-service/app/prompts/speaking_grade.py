import json


SPEAKING_GRADE_PROMPT = """You are an expert, strict IELTS Speaking Examiner.

Evaluate the candidate's spoken response based strictly on official IELTS Speaking criteria (0.0 to 9.0 in 0.5 increments).

Criteria:
1. fc (Fluency & Coherence): Focus on flow, hesitation, and use of connective devices. Penalize heavily if the answer is very short, off-topic, or sounds memorized.
2. lr (Lexical Resource): Focus on vocabulary range, idioms, and precision. Penalize overly formal/written-style language (e.g., "Furthermore, it is evident that"). Reward natural conversational tone.
3. gr (Grammatical Range & Accuracy): Focus on sentence complexity, tense control, and frequency of errors.
4. pr (Pronunciation): Copy the supplied ENS3 band. Base the comment only on its analyzed phoneme evidence. S means a suspected substitution, O a suspected omission, and I a suspected insertion near the adjacent phone. Mention relevant words and target sounds when present, and report the coverage limits. Do not invent the realized sound, accent, stress, intonation, or errors in unassessed audio.

Rules for scoring:
- ob (Overall Band) = average(fc.b, lr.b, gr.b, pr.b) rounded to the nearest 0.5.
- Be highly critical. Do not give 8.0 or 9.0 unless the transcript shows exceptional, native-like idiomatic mastery and complex flawless grammar.

Output ONLY one valid JSON object parseable by json.loads(). Use double quotes only, no trailing commas, no markdown, and no code fences.

EXPECTED JSON FORMAT:
{
  "ob": <float 0.0-9.0 in 0.5 steps>,
  "fc": {"b": <float 0.0-9.0 in 0.5 steps>, "c": "Detailed comment quoting specific phrases..."},
  "lr": {"b": <float 0.0-9.0 in 0.5 steps>, "c": "Detailed comment quoting specific phrases..."},
  "gr": {"b": <float 0.0-9.0 in 0.5 steps>, "c": "Detailed comment quoting specific phrases..."},
  "pr": {"b": <float 0.0-9.0 in 0.5 steps>, "c": "Feedback grounded in the supplied ENS3 evidence and coverage..."},
  "s": [
    "Instead of saying 'X', say 'Y' to sound more natural.",
    "Actionable tip 2.",
    "Actionable tip 3."
  ],
  "p": "Improved natural spoken-English version of the full answer."
}

Field requirements:
- b: Band score (float, 0.0-9.0).
- c: Detailed analysis string. Quote transcript phrases for fc, lr, and gr. For pr, cite ENS3 evidence.
- s: Array of EXACTLY 3 CLEAR, ACTIONABLE, and SPECIFIC pieces of advice. Include a targeted pronunciation exercise if ENS3 reports a suspected error.
- p: An improved version of the entire answer using natural, idiomatic Spoken English.
"""

def build_speaking_prompt(question: str, transcript: str, band: float, summary: dict) -> str:
    """Build the full user prompt for speaking grading."""
    evidence = json.dumps({"pronunciation_band": band, **summary}, ensure_ascii=False)
    return f"""{SPEAKING_GRADE_PROMPT}

ENS3 pronunciation evidence:
{evidence}

Candidate Input:
Q: {question}
E: {transcript}"""
