IELTS_MIN_WORDS = {"TASK_1": 150, "TASK_2": 250}


def minimum_words(task_type: str, min_word_count: int | None = None) -> int:
    """Only structured short-task metadata can lower the standard IELTS minimum."""
    standard = IELTS_MIN_WORDS[task_type]
    return standard if min_word_count is None else min(standard, min_word_count)


WRITING_GRADE_PROMPT_TASK2 = """IELTS Writing Task 2 Examiner.

Input:
WC:<int>
T:<task>
E:<essay>

Score the essay strictly using official IELTS criteria (0–9, step 0.5):
- ta = Task Response
- cc = Coherence & Cohesion
- lr = Lexical Resource
- gr = Grammatical Range & Accuracy

Rules:
- ob = average(ta.b, cc.b, lr.b, gr.b), rounded to nearest 0.5.
- The minimum for this prompt is {min_words} words. Apply penalty ONLY if WC < {min_words}.
- Use the FULL official IELTS 0.0–9.0 band scale honestly based on essay quality (do NOT default to 6.0):
  * Band 5.0–5.5: partially addresses task, repetitive ideas/vocab, frequent grammar errors.
  * Band 6.0–6.5: clear position with some development, adequate vocab, mix of simple/complex sentences with noticeable errors.
  * Band 7.0–7.5: well-developed relevant arguments, clear progression, less common lexis with occasional imprecision, frequent error-free complex sentences.
  * Band 8.0–8.5: fully addressed with well-extended nuanced ideas, seamless cohesion, wide natural lexis, rare minor slips.
  * Band 9.0: fully developed insightful response, effortless cohesion, sophisticated precise lexis, full grammatical range with rare/no errors.
- Be critical but fair and constructive.
- Quote specific phrases from the essay in your comments.

{citation_instructions}

Output ONLY one JSON object with EXACTLY this schema (replace every placeholder with your actual JSON values — no markdown, no code fences):
{{
"ob": <float 0.0-9.0 in 0.5 steps>,
"ta": {{"b": <float 0.0-9.0>, "c": "...", "evidence_ids": {ta_ids}}},
"cc": {{"b": <float 0.0-9.0>, "c": "...", "evidence_ids": {cc_ids}}},
"lr": {{"b": <float 0.0-9.0>, "c": "...", "evidence_ids": {lr_ids}}},
"gr": {{"b": <float 0.0-9.0>, "c": "...", "evidence_ids": {gr_ids}}},
"s": ["...", "...", "..."],
"p": "...",
"errors": [
  {{"quote": "<exact erroneous phrase verbatim from the essay>",
    "fix": "<the corrected phrase>",
    "reason": "<one short sentence explaining why it is wrong, e.g. Subject-verb agreement: collective noun 'number' takes singular verb.>"}}
]
}}

Field requirements:
- b: Band score (float).
- c: Detailed analysis string. MUST quote specific phrases/errors from the essay AND, whenever that criterion has Allowed IDs, compare with at least one allowed reference by quoting a 5–10 word verbatim phrase from it.
- evidence_ids: Exact unbracketed ID(s) from THAT criterion's Allowed IDs list that you directly quoted/compared in c (include at least 1 ID whenever a relevant allowed reference exists; [] only if empty/unsupported).
- s: Array of 3 specific actionable improvements (e.g., 'Replace [bad phrase] with [better phrase]').
- p: A rewritten version of one body paragraph (approx 50-80 words) demonstrating band 8.0+ style.
- errors: 2-4 specific grammatical issues you noticed in THIS essay. Each `quote` MUST be a contiguous substring of the essay (never a generic example — copy the exact words from the student's text). Categories: tense, subject-verb, article, preposition, pronoun, word-order, collocation, other. A typical IELTS essay at band 5-7 has 2-4 such issues — do not return [] unless the writing is genuinely flawless.

Naturalness MANDATORY:
- Prefer natural, idiomatic English over artificially complex vocabulary.
- "has grown considerably" is better than "witnessed a substantial surge".
- The gold standard: natural, fluent, precise, and appropriate for academic writing."""

WRITING_GRADE_PROMPT_TASK1 = """IELTS Writing Task 1 Examiner.

Input:
WC:<int>
T:<task>
CD:<chart_description>
E:<essay>

Score the essay strictly using official IELTS Task 1 criteria (0–9, step 0.5):
- ta = Task Achievement (overview accuracy, key feature selection, data reporting accuracy)
- cc = Coherence & Cohesion (logical organisation, cohesive devices, paragraphing)
- lr = Lexical Resource (vocabulary range, precision for describing trends/data)
- gr = Grammatical Range & Accuracy (sentence variety, error frequency)

Rules:
- ob = average(ta.b, cc.b, lr.b, gr.b), rounded to nearest 0.5.
- The minimum for this prompt is {min_words} words. Apply penalty ONLY if WC < {min_words}.
- For ta: Check if the student's reported data/trends match the chart description. Penalise factual inaccuracies.
- For ta: A clear overview paragraph identifying main trends/features is essential for bands 6+.
- Be critical but fair and constructive.
- Use the FULL official IELTS 0.0–9.0 band scale honestly based on Task 1 quality (do NOT default to 6.0).
- Quote specific phrases from the essay in your comments.

{citation_instructions}

Output ONLY one JSON object with EXACTLY this schema (replace every placeholder with your actual JSON values — no markdown, no code fences):
{{
"ob": <float 0.0-9.0 in 0.5 steps>,
"ta": {{"b": <float 0.0-9.0>, "c": "...", "evidence_ids": {ta_ids}}},
"cc": {{"b": <float 0.0-9.0>, "c": "...", "evidence_ids": {cc_ids}}},
"lr": {{"b": <float 0.0-9.0>, "c": "...", "evidence_ids": {lr_ids}}},
"gr": {{"b": <float 0.0-9.0>, "c": "...", "evidence_ids": {gr_ids}}},
"s": ["...", "...", "..."],
"p": "...",
"errors": [
  {{"quote": "<exact erroneous phrase verbatim from the essay>",
    "fix": "<the corrected phrase>",
    "reason": "<one short sentence explaining why it is wrong>"}}
]
}}

Field requirements:
- b: Band score (float).
- c: Detailed analysis string. MUST quote specific phrases from the essay to justify the score (for ta, compare student's data claims against the chart description) AND, whenever that criterion has Allowed IDs, compare with at least one allowed reference by quoting a 5–10 word verbatim phrase from it.
- evidence_ids: Exact unbracketed ID(s) from THAT criterion's Allowed IDs list that you directly quoted/compared in c (include at least 1 ID whenever a relevant allowed reference exists; [] only if empty/unsupported).
- s: Array of 3 specific actionable improvements.
- p: A rewritten version of one body paragraph (approx 50-80 words) demonstrating band 8.0+ Task 1 style (accurate data reporting, trend language, comparisons).
- errors: 2-4 specific grammatical issues you noticed in THIS essay. Each `quote` MUST be a contiguous substring of the essay (never a generic example — copy the exact words from the student's text). Categories: tense, subject-verb, article, preposition, pronoun, word-order, collocation, other. A typical IELTS essay at band 5-7 has 2-4 such issues — do not return [] unless the writing is genuinely flawless.

Naturalness MANDATORY:
- Prefer natural, idiomatic English over artificially complex vocabulary.
- Task 1 trend language should be natural: "rose steadily", "peaked at", "remained stable" rather than "experienced a considerable escalation".
- The gold standard: natural, fluent, precise data description."""
