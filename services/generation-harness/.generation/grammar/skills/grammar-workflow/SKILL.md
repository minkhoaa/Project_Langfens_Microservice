---
name: grammar-workflow
description: Authoring, validation, and bounded repair workflow for 10-item IELTS Academic Grammar exercises.
---

# Grammar Generation Workflow

1. **Authoring (`grammar-author`)**: Produce `exam.json` matching `grammar-types.v1.schema.json` (10 items: 4 `MULTIPLE_CHOICE`, 2 `SENTENCE_TRANSFORMATION`, 2 `ERROR_CORRECTION`, 2 `GAP_FILL`).
2. **Validation (`validate_grammar`)**: Verify schema compliance, item count, option uniqueness, key alignment, rule targets, and explanation substantiveness.
3. **Independent Verification (`grammar-verifier`)**: Independently solve items, check ambiguity/distractors/grammatical accuracy, and write `grammar-review.json`.
4. **Bounded Repair**: Maximum 2 material repair rounds targeting only flagged items, followed by re-validation.
