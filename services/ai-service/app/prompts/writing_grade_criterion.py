"""Writing grade prompt with per-criterion evidence block.

Builds the writing grading prompt with a <criterion_evidence> block
containing 4 named sections (ta, cc, lr, gr) and forces the LLM to emit
`evidence_ids` per sub-band score.

The `gr` section additionally includes a "Grammar rules" subsection
grounded on the `grammar_knowledge` Qdrant collection. These explicit
rules anchor the LLM's grammar judgment on real IELTS-typical rules
(subject-verb agreement, article use, conditionals, etc.) instead of
purely on essay-exemplar similarity. Rules are populated by
`per_criterion_rag.retrieve()` and passed in via the `grammar_rules`
key of `rag_by_criterion`.
"""
import re

# Reuse the existing per-task examiner prompt bodies.
from app.prompts.writing_grade import (
    WRITING_GRADE_PROMPT_TASK1,
    WRITING_GRADE_PROMPT_TASK2,
)
from app.services.grammar_service import format_grammar_rules_for_gr_evidence
from app.services.per_criterion_rag import (
    ESSAY_EXCERPT_LIMIT,
    GRAMMAR_RULE_EXCERPT_LIMIT,
    _essay_excerpt_limit,
    get_k1_descriptor,
)

CRITERION_HEADERS = {
    "ta": "## Task Response",
    "cc": "## Coherence & Cohesion",
    "lr": "## Lexical Resource",
    "gr": "## Grammatical Range & Accuracy",
}

def _render_ref(ref) -> str:
    """Render a single reference essay (Pydantic model or plain dict)."""
    def _get(key, default=None):
        if isinstance(ref, dict):
            return ref.get(key, default)
        return getattr(ref, key, default)

    band = _get("band")
    if not band:
        meta = _get("metadata")
        if isinstance(meta, dict):
            band = meta.get("band_overall")
    band_suffix = f" (Band {band})" if band else ""
    limit = max(ESSAY_EXCERPT_LIMIT, _essay_excerpt_limit())
    text = (_get("text") or "").strip()[:limit].rstrip()
    rid = _get("id") or _get("parent_id") or "?"
    return f"[{rid}]{band_suffix} {text}"

def _render_gr_block(refs: list, grammar_rules) -> str:
    """Render the `gr` evidence block: essay refs + grammar rules subsection.

    Both essay references and grammar rules can be cited in `evidence_ids`.
    Grammar rules are only included in this criterion.
    """
    parts: list[str] = []
    if not refs:
        parts.append("No reference essays retrieved for this criterion.")
    else:
        parts.append("\n".join(_render_ref(r) for r in refs))

    parts.append("")  # blank line before the rules subsection
    parts.append("### Grammar rules (ground the `c` field on these)")
    parts.append(format_grammar_rules_for_gr_evidence(
        grammar_rules or [], max_chars_per_rule=GRAMMAR_RULE_EXCERPT_LIMIT,
    ))

    return "\n".join(parts).rstrip()

def build_criterion_evidence_block(
    rag_by_criterion: dict,
    task_type: str = "TASK_2",
    band_estimate: float | None = None,
) -> str:
    parts: list[str] = []
    grammar_rules = rag_by_criterion.get("grammar_rules") or []
    for crit, header in CRITERION_HEADERS.items():
        refs = rag_by_criterion.get(crit) or []
        parts.append(header)
        k1_line = get_k1_descriptor(crit, task_type, band_estimate) if band_estimate is not None else ""
        if k1_line:
            parts.append(f"Rubric Anchor (K1): {k1_line}")
        if crit == "gr":
            parts.append(_render_gr_block(refs, grammar_rules))
        else:
            if not refs:
                parts.append("No reference essays retrieved for this criterion.")
            else:
                parts.append("\n".join(_render_ref(r) for r in refs))
        parts.append("")  # blank line
    return "\n".join(parts).rstrip()

def build_grade_prompt_criterion(
    task: str,
    essay: str,
    word_count: int,
    rag_by_criterion: dict,
    task_type: str = "TASK_2",
    chart_description: str | None = None,
    band_estimate: float | None = None,
) -> str:
    evidence = build_criterion_evidence_block(
        rag_by_criterion, task_type=task_type, band_estimate=band_estimate,
    )
    body = WRITING_GRADE_PROMPT_TASK1 if task_type == "TASK_1" else WRITING_GRADE_PROMPT_TASK2

    # Strip the original <reference_context>...{rag_context}...</reference_context>
    # block from the body. We replace it with our <criterion_evidence> block, but
    # if the literal {rag_context} template variable remains in the prompt, the
    # LLM tries to fill it in and emits malformed JSON (Groq responds 400
    # `json_validate_failed`).
    body = re.sub(
        r"<reference_context>.*?</reference_context>\s*",
        "",
        body,
        flags=re.DOTALL,
    )

    augmented_body = (
        body.replace(
            "Output ONLY one JSON object with EXACTLY this schema",
            "For each criterion, cite only bracketed IDs from its own section in `evidence_ids`. "
            "Cite grammar rules only for GR. Use an empty array if your section has no reference IDs.\n\n"
            "Output ONLY one JSON object with EXACTLY this schema",
        )
        .replace('"c": "..."}}', '"c": "...", "evidence_ids": []}}')
        # Unescape PromptTemplate-style double braces because grade_service sends
        # the rendered prompt via prompt_template="{prompt}" (no second .format()).
        .replace("{{", "{")
        .replace("}}", "}")
    )

    if task_type == "TASK_1":
        cd = chart_description or "No chart description available."
        return f"""WC:{word_count}
T:{task}
CD:{cd}
E:{essay}

<criterion_evidence>
{evidence}
</criterion_evidence>

{augmented_body}"""

    return f"""WC:{word_count}
T:{task}
E:{essay}

<criterion_evidence>
{evidence}
</criterion_evidence>

{augmented_body}"""
