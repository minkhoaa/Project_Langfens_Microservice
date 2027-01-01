"""Writing grade prompt with per-criterion evidence block and token-budget preflight.

Builds the writing grading prompt with a <criterion_evidence> block
containing 4 named sections (ta, cc, lr, gr) and forces the LLM to emit
`evidence_ids` per sub-band score.

B05 improvements:
1. Prompt-level content deduplication: if the same reference essay ID is
   retrieved across multiple criteria, its full excerpt is rendered once
   and subsequent sections emit a compact cross-reference pointer so the
   ID remains citable without duplicating up to 4x2,500 characters.
2. Token-budget preflight (`build_budgeted_grade_prompt`): estimates
   prompt + completion tokens before calling the LLM and progressively
   reduces reference excerpt length / top_k when exceeding the budget,
   while strictly preserving the student essay, task prompt, chart
   description, all four criteria, K1 descriptors, and grammar rules.
"""
import json
import math

# Reuse the existing per-task examiner prompt bodies.
from app.prompts.writing_grade import (
    WRITING_GRADE_PROMPT_TASK1,
    WRITING_GRADE_PROMPT_TASK2,
    minimum_words,
)
from app.services.grammar_service import format_grammar_rules_for_gr_evidence
from app.services.per_criterion_rag import (
    ESSAY_EXCERPT_LIMIT,
    GRAMMAR_RULE_EXCERPT_LIMIT,
    _essay_excerpt_limit,
    get_k1_descriptor,
)

SYSTEM_RESERVE_TOKENS = 120
MAX_WRITING_TOKENS = 7600

CRITERION_HEADERS = {
    "ta": "## Task Response",
    "cc": "## Coherence & Cohesion",
    "lr": "## Lexical Resource",
    "gr": "## Grammatical Range & Accuracy",
}

# Progressive evidence-budget ladder: (max_refs_per_criterion, excerpt_limit, rule_limit)
_BUDGET_LADDER: tuple[tuple[int, int, int], ...] = (
    (3, 1800, GRAMMAR_RULE_EXCERPT_LIMIT),
    (3, 1200, 350),
    (2, 900, 300),
    (2, 600, 250),
    (1, 400, 200),
    (1, 200, 150),
    (0, 0, 150),
    (0, 0, 0),  # last resort: required task/essay/K1 take priority over optional rules
)


def estimate_prompt_tokens(text: str) -> int:
    """Conservative offline token estimator for preflight budgeting.

    Uses the larger of character-based (~3.2 chars/token) and word-based
    (~1.35 tokens/word) estimates plus a small framing reserve so English
    prose + JSON/markdown markup is not under-counted against Groq's
    per-request token limit.
    """
    if not text:
        return 0
    char_est = math.ceil(len(text) / 3.2)
    word_est = math.ceil(len(text.split()) * 1.35)
    return max(char_est, word_est) + 64


def _ref_field(ref, key: str, default=None):
    if isinstance(ref, dict):
        return ref.get(key, default)
    return getattr(ref, key, default)


def _ref_id(ref) -> str:
    return str(_ref_field(ref, "parent_id") or _ref_field(ref, "id") or "?").strip()


def _ref_band(ref):
    band = _ref_field(ref, "band")
    if not band:
        meta = _ref_field(ref, "metadata")
        if isinstance(meta, dict):
            band = meta.get("band_overall")
    return band


def _render_ref(
    ref,
    *,
    excerpt_limit: int | None = None,
    seen_in_section: dict[str, str] | None = None,
    current_section: str = "",
    rendered_excerpts: dict[str, str] | None = None,
) -> tuple[str, bool]:
    """Render a single reference essay, deduplicating repeated IDs across criteria.

    Returns ``(rendered_line, was_deduplicated)``.
    """
    band = _ref_band(ref)
    band_suffix = f" (Band {band})" if band else ""
    rid = _ref_id(ref)

    if seen_in_section is not None and rid != "?" and rid in seen_in_section:
        first_section = seen_in_section[rid]
        return f"[{rid}]{band_suffix} (reference excerpt shown above under {first_section})", True

    if seen_in_section is not None and rid != "?":
        seen_in_section[rid] = current_section

    limit = excerpt_limit if excerpt_limit is not None else max(ESSAY_EXCERPT_LIMIT, _essay_excerpt_limit())
    text = (_ref_field(ref, "text") or "").strip()[: max(0, limit)].rstrip()
    if rendered_excerpts is not None and rid != "?" and text:
        rendered_excerpts.setdefault(rid, text)
    return f"[{rid}]{band_suffix} {text}".rstrip(), False


def _render_gr_block(
    refs: list,
    grammar_rules,
    *,
    excerpt_limit: int | None = None,
    rule_limit: int = GRAMMAR_RULE_EXCERPT_LIMIT,
    seen_in_section: dict[str, str] | None = None,
    dedup_counter: list[int] | None = None,
    rendered_excerpts: dict[str, str] | None = None,
) -> str:
    """Render the `gr` evidence block: essay refs + grammar rules subsection.

    Both essay references and grammar rules can be cited in `evidence_ids`.
    Grammar rules are only included in this criterion.
    """
    parts: list[str] = []
    if not refs:
        parts.append("No reference essays retrieved for this criterion.")
    else:
        lines: list[str] = []
        for r in refs:
            line, deduped = _render_ref(
                r,
                excerpt_limit=excerpt_limit,
                seen_in_section=seen_in_section,
                current_section="GR",
                rendered_excerpts=rendered_excerpts,
            )
            if deduped and dedup_counter is not None:
                dedup_counter[0] += 1
            lines.append(line)
        parts.append("\n".join(lines))

    parts.append("")  # blank line before the rules subsection
    parts.append("### Grammar rules (ground the `c` field on these)")
    parts.append(format_grammar_rules_for_gr_evidence(
        (grammar_rules or []) if rule_limit > 0 else [], max_chars_per_rule=rule_limit,
    ))

    return "\n".join(parts).rstrip()


def build_criterion_evidence_block(
    rag_by_criterion: dict,
    task_type: str = "TASK_2",
    band_estimate: float | None = None,
    *,
    max_refs_per_criterion: int | None = None,
    excerpt_limit: int | None = None,
    rule_limit: int = GRAMMAR_RULE_EXCERPT_LIMIT,
    dedup_stats: dict | None = None,
) -> str:
    parts: list[str] = []
    grammar_rules = list(rag_by_criterion.get("grammar_rules") or [])
    seen_in_section: dict[str, str] = {}
    dedup_counter = [0]
    included_ids: list[str] = []
    included_ids_by_criterion: dict[str, list[str]] = {}
    rendered_excerpts: dict[str, str] = {}

    for crit, header in CRITERION_HEADERS.items():
        refs = list(rag_by_criterion.get(crit) or [])
        if max_refs_per_criterion is not None:
            refs = refs[: max(0, max_refs_per_criterion)]
        crit_ids: list[str] = []
        for r in refs:
            rid = _ref_id(r)
            if rid != "?":
                if rid not in crit_ids:
                    crit_ids.append(rid)
                if rid not in included_ids:
                    included_ids.append(rid)
        included_ids_by_criterion[crit] = crit_ids

        parts.append(header)
        k1_line = get_k1_descriptor(crit, task_type, band_estimate) if band_estimate is not None else ""
        if k1_line:
            parts.append(f"Rubric Anchor (K1 — band guide only; NEVER quote or cite for evidence_ids): {k1_line}")
        if crit == "gr":
            parts.append(_render_gr_block(
                refs,
                grammar_rules,
                excerpt_limit=excerpt_limit,
                rule_limit=rule_limit,
                seen_in_section=seen_in_section,
                dedup_counter=dedup_counter,
                rendered_excerpts=rendered_excerpts,
            ))
        else:
            if not refs:
                parts.append("No reference essays retrieved for this criterion.")
            else:
                lines: list[str] = []
                for r in refs:
                    line, deduped = _render_ref(
                        r,
                        excerpt_limit=excerpt_limit,
                        seen_in_section=seen_in_section,
                        current_section=crit.upper(),
                        rendered_excerpts=rendered_excerpts,
                    )
                    if deduped:
                        dedup_counter[0] += 1
                    lines.append(line)
                parts.append("\n".join(lines))
        parts.append("")  # blank line

    if dedup_stats is not None:
        rule_ids: list[str] = []
        # Exactly mirror the formatter's trimmed rule text (no raw full document).
        for rule in grammar_rules if rule_limit > 0 else []:
            rid = getattr(rule, "id", None)
            text = (getattr(rule, "text", "") or "").strip()[:rule_limit].rstrip()
            if rid and text:
                rid = str(rid)
                if rid not in rule_ids:
                    rule_ids.append(rid)
                rendered_excerpts.setdefault(rid, text)
        included_ids_by_criterion["grammar_rules"] = rule_ids
        dedup_stats["deduped_refs"] = dedup_counter[0]
        dedup_stats["included_essay_ids"] = included_ids
        dedup_stats["included_ids_by_criterion"] = included_ids_by_criterion
        # First occurrence (the content actually sent) wins even if later
        # criteria retrieved a different chunk with the same reference ID.
        dedup_stats["rendered_excerpts"] = rendered_excerpts

    return "\n".join(parts).rstrip()


def build_grade_prompt_criterion(
    task: str,
    essay: str,
    word_count: int,
    rag_by_criterion: dict,
    task_type: str = "TASK_2",
    chart_description: str | None = None,
    band_estimate: float | None = None,
    *,
    min_word_count: int | None = None,
    max_refs_per_criterion: int | None = None,
    excerpt_limit: int | None = None,
    rule_limit: int = GRAMMAR_RULE_EXCERPT_LIMIT,
    dedup_stats: dict | None = None,
) -> str:
    stats = dedup_stats if dedup_stats is not None else {}
    evidence = build_criterion_evidence_block(
        rag_by_criterion,
        task_type=task_type,
        band_estimate=band_estimate,
        max_refs_per_criterion=max_refs_per_criterion,
        excerpt_limit=excerpt_limit,
        rule_limit=rule_limit,
        dedup_stats=stats,
    )
    body = WRITING_GRADE_PROMPT_TASK1 if task_type == "TASK_1" else WRITING_GRADE_PROMPT_TASK2

    # Derive the choices from this budget stage, never the untrimmed retrieval.
    included = stats["included_ids_by_criterion"]
    choices = {key: included[key] for key in CRITERION_HEADERS}
    choices["gr"] = choices["gr"] + included["grammar_rules"]
    augmented_body = body.format(
        min_words=minimum_words(task_type, min_word_count),
        citation_instructions=(
            "Citation grounding (REQUIRED for every criterion with non-empty Allowed IDs):\n"
            "- For EACH of ta, cc, lr, gr whose Allowed IDs list below is non-empty, pick at least ONE "
            "allowed ID from THAT criterion's list inside <criterion_evidence> (even if its excerpt is shown "
            "above under an earlier section or on a different topic—compare its IELTS technique: position/development "
            "for ta, cohesion/paragraphing for cc, lexis/collocations for lr, sentence variety or grammar rule for gr).\n"
            "- In c, write 2–3 concise sentences: quote the student's essay E:, compare with that reference from "
            "<criterion_evidence>, and quote a short distinctive phrase (5–8 exact words copied STRICTLY from "
            "the reference essay or grammar rule prose after [ID]—if it says 'shown above under TA/CC/...', "
            "scroll up to that section and copy 5–8 words from that [ID]'s prose; NEVER quote from Rubric Anchor "
            "(K1) or attribute the student's E: essay to a reference ID), then put its exact unbracketed ID in evidence_ids.\n"
            "- Use [] ONLY when that criterion's Allowed IDs list is empty or no reference applies. Never cite K1.\n"
            f"Allowed IDs by criterion: {json.dumps(choices)}"
        ),
        **{f"{key}_ids": '["<supported ID>"]' if ids else "[]" for key, ids in choices.items()},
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


def build_budgeted_grade_prompt(
    task: str,
    essay: str,
    word_count: int,
    rag_by_criterion: dict,
    task_type: str = "TASK_2",
    chart_description: str | None = None,
    band_estimate: float | None = None,
    *,
    min_word_count: int | None = None,
    token_budget: int = MAX_WRITING_TOKENS,
    completion_tokens: int = 2200,
    system_reserve_tokens: int = SYSTEM_RESERVE_TOKENS,
    emergency_trim: bool = False,
) -> tuple[str, dict]:
    """Build a criterion grading prompt guaranteed to trim RAG evidence to fit token budget.

    Never truncates the student's essay, the task prompt, chart description, or any of
    the four IELTS criterion sections. Returns ``(prompt, budget_metadata)``.
    """
    max_prompt_tokens = max(0, token_budget - completion_tokens - system_reserve_tokens)
    stages: list[tuple[int | None, int | None, int]]
    if emergency_trim:
        stages = [(1, 200, 150), (0, 0, 150), (0, 0, 0)]
    else:
        stages = [(None, None, GRAMMAR_RULE_EXCERPT_LIMIT), *_BUDGET_LADDER]

    chosen_prompt = ""
    chosen_meta: dict = {}
    for stage_idx, (max_refs, ex_limit, r_limit) in enumerate(stages):
        stats: dict = {}
        candidate = build_grade_prompt_criterion(
            task=task,
            essay=essay,
            word_count=word_count,
            min_word_count=min_word_count,
            rag_by_criterion=rag_by_criterion,
            task_type=task_type,
            chart_description=chart_description,
            band_estimate=band_estimate,
            max_refs_per_criterion=max_refs,
            excerpt_limit=ex_limit,
            rule_limit=r_limit,
            dedup_stats=stats,
        )
        est_prompt = estimate_prompt_tokens(candidate)
        chosen_prompt = candidate
        chosen_meta = {
            "trim_stage": stage_idx,
            "trimmed": stage_idx > 0 or emergency_trim,
            "emergency_trim": emergency_trim,
            "max_refs_per_criterion": max_refs,
            "excerpt_limit": ex_limit,
            "rule_limit": r_limit,
            "deduped_refs": stats.get("deduped_refs", 0),
            "included_essay_ids": stats.get("included_essay_ids", []),
            "included_ids_by_criterion": stats.get("included_ids_by_criterion", {}),
            "rendered_excerpts": stats.get("rendered_excerpts", {}),
            "estimated_prompt_tokens": est_prompt,
            "completion_tokens": completion_tokens,
            "completion_ceiling": token_budget - est_prompt - system_reserve_tokens,
            "estimated_total_tokens": est_prompt + completion_tokens + system_reserve_tokens,
            "token_budget": token_budget,
            "within_budget": est_prompt <= max_prompt_tokens,
        }
        if est_prompt <= max_prompt_tokens:
            break

    return chosen_prompt, chosen_meta
