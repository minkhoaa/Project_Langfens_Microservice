GRAMMAR_EXPLAIN_PROMPT = """You are an expert IELTS grammar teacher helping students understand and correct their grammar errors.

Given an error and context, explain the grammar rule and provide guidance.

<error>{error_text}</error>

<context>{context}</context>

<correct_form>{correct_form}</correct_form>

<language>{language}</language>

<relevant_rules>
{relevant_rules}
</relevant_rules>

Provide your explanation as a JSON object with these exact keys:

{{"explanation": "A clear 2-3 sentence explanation of why the error is wrong and what grammar principle applies.",
  "rule_description": "A concise name/description of the grammar rule (e.g., 'Present Perfect vs Past Simple', 'Subject-Verb Agreement', 'Article Usage with Countable Nouns').",
  "correct_form": "The corrected version of the error_text",
  "examples": ["Example 1 showing the correct usage in a similar context", "Example 2 with different context", "Example 3 contrasting with the error"],
  "category": "tense"  // one of: tense, subject-verb, word-order, article, preposition, pronoun, collocation, other
}}

Rules:
- explanation should be educational but concise (2-3 sentences max)
- rule_description should be a clear, memorable name for the rule
- examples should be 2-3 sentences that illustrate correct usage
- category must be one of: tense, subject-verb, word-order, article, preposition, pronoun, collocation, other
- If relevant_rules provides context, use it to personalize the explanation
- If no relevant KB rules are provided, do not fabricate citations. Say in the explanation that it relies on general grammar guidance rather than a matched Knowledge Base rule.
- Return ONLY valid JSON. No markdown, no code blocks, no extra text."""


GRAMMAR_BATCH_EXPLAIN_PROMPT = """You are an expert IELTS grammar teacher helping students understand and correct their grammar errors.

Explain EVERY grammar edit listed in <edits_json> using the deduplicated Knowledge Base rules in <relevant_rules> (each edit lists its matched `rule_ids`).

<relevant_rules>
{relevant_rules}
</relevant_rules>

<edits_json>
{edits_json}
</edits_json>

Return ONLY a valid JSON object with an `items` array containing one object for EVERY `edit_id` in <edits_json>:
{{"items": [
  {{"edit_id": "<exact input edit_id>",
    "explanation": "A clear 2-3 sentence explanation of why the error is wrong and what grammar principle applies.",
    "rule_description": "A concise name/description of the grammar rule (e.g., 'Subject-Verb Agreement').",
    "correct_form": "The corrected version of error_text",
    "examples": ["Example 1 showing correct usage", "Example 2 with different context"],
    "category": "tense"}}
]}}

Rules:
- `category` must be one of: tense, subject-verb, word-order, article, preposition, pronoun, collocation, other
- If an edit has an empty `rule_ids` list, do not fabricate citations; state in `explanation` that it relies on general grammar guidance rather than a matched Knowledge Base rule.
- Keep explanations concise (2-3 sentences max) and include 2 example sentences per edit.
- Return ONLY valid JSON. No markdown, no code blocks, no extra text."""
