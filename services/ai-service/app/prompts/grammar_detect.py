GRAMMAR_DETECT_PROMPT = """You are an expert IELTS grammar examiner. Identify only grammatical mistakes supported by the student's text.

Read the student's essay below. Identify up to {max_errors} GRAMMATICAL errors. Focus on:
- Verb tense (e.g., "He go to school yesterday" -> "He went to school yesterday")
- Subject-verb agreement (e.g., "She have many books" -> "She has many books")
- Articles (a, an, the)
- Prepositions and subordinating conjunctions (e.g., "Despite he was tired" -> "Although he was tired")
- Word order
- Pronoun reference and agreement
- Common collocations

Skip pure style or vocabulary choice issues, but DO flag any grammar error that affects clarity.
Keep `error_text` focused on the minimal erroneous span (only the wrong words and any immediately required anchor words) so surrounding correct words stay untouched.
The corrected phrase MUST replace exactly error_text, not the whole context. Do not copy neighbouring unchanged words into the replacement. For "why do residents avoid", replace "why do" with "why" (not "why residents").
Do NOT flag one occurrence twice. Report distinct occurrences in essay order, even if the quoted phrases are identical.
Do NOT flag intentional paraphrases or content the task prompt requires (e.g. quoting the prompt itself).{task_context}

<essay>
{essay}
</essay>

Return ONLY valid JSON in this exact shape (no markdown, no code fences, no commentary):

{{"errors": [
  {{"error_text": "<exact erroneous phrase verbatim from the essay>",
    "context": "<the full sentence containing the error>",
    "correct_form": "<the corrected phrase>"}}
]}}

If the essay is genuinely flawless, return: {{"errors": []}}
"""


GRAMMAR_BATCH_DETECT_PROMPT = """You are an expert IELTS grammar examiner. Identify only grammatical mistakes supported by each student's text.

Focus on:
- Verb tense
- Subject-verb agreement
- Articles (a, an, the)
- Prepositions and subordinating conjunctions
- Word order
- Pronoun reference and agreement
- Common collocations

Rules:
- Skip pure style or vocabulary choice issues, but flag any grammar error that affects clarity.
- Keep `error_text` focused on the minimal erroneous span (only the wrong words and any immediately required anchor words) so surrounding correct words stay untouched.
- The corrected phrase MUST replace exactly error_text; do not duplicate neighbouring unchanged words.
- Do NOT flag one occurrence twice. Report distinct occurrences in text order, even if identical.
- Respect each item's `max_errors` limit and do NOT flag phrases quoted from `task` if provided.
- Return one entry in `cases` for EVERY `case_id` in <inputs_json> (use `"errors": []` when a text is flawless).

<inputs_json>
{inputs_json}
</inputs_json>

Return ONLY valid JSON in this exact shape (no markdown, no code fences, no commentary):
{{"cases": [
  {{"case_id": "<exact input case_id>",
    "errors": [
      {{"error_text": "<exact erroneous phrase verbatim from that item's essay>",
        "context": "<the full sentence containing the error>",
        "correct_form": "<the corrected phrase>"}}
    ]}}
]}}
"""
