# RQ2 human blind evaluation

Coordinator: give each rater their own copy of the questions and blank CSV. Release the key/evidence sheet only after independent answers have been recorded. Never share the private mapping or unblinded score reports with raters during rating. Keep this directory local.

1. Answer each question using only the material shown. Use option numbers for choices and label blanks if there are several. Enter your independent answer in `rater_answer`. Do not confer.
2. After receiving the key sheet, compare your answer with the key and evidence. Rate correctness (key accuracy), clarity (wording), grounding (support in the passage or grammar context), answerability (sufficient information and a defensible answer), and distractor quality (plausible but wrong). For each: 1 = unusable, 2 = major issues, 3 = adequate with issues, 4 = good, 5 = excellent. Leave a metric blank only when not assessed or not applicable (e.g. distractors for open responses).
3. Set `ambiguity_flag` to `yes` or `no` for competing valid interpretations or answers, and set the 3 fatal error flags (`miskeyed_flag`, `double_keyed_flag`, `passage_independent_flag`) to `yes` or `no`. Explain issues in `notes`. Don't change IDs or headers. Save UTF-8 CSV and return it independently.

Unrenderable sample slots have no rater rows but remain in the private denominator. The scoring script reports rating coverage and means among rated items, not imputed scores for missing items.
