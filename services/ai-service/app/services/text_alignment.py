"""Position-preserving text alignment; differences are not pronunciation diagnoses."""

import re

TOKEN = re.compile(r"[^\W_]+(?:['’][^\W_]+)*")


def words(text: str) -> list[dict]:
    return [
        {"text": match.group(), "normalized": match.group().lower().replace("’", "'"),
         "char_start": match.start(), "char_end": match.end()}
        for match in TOKEN.finditer(text)
    ]


def align_words(reference: list[str], heard: list[str]) -> list[tuple[str, int | None, int | None]]:
    """Levenshtein alignment, including trailing insertions and repeated words."""
    if max(len(reference), len(heard)) > 600:
        raise ValueError("Use at most 600 words per recording.")
    # Prefer more exact matches when several minimum-edit alignments tie (not cascaded substitutions).
    unit = len(reference) + len(heard) + 1
    costs = [[j * unit for j in range(len(heard) + 1)]]
    for i, expected in enumerate(reference, 1):
        row = [i * unit]
        for j, actual in enumerate(heard, 1):
            row.append(min(costs[i - 1][j - 1] + (-1 if expected == actual else unit),
                           costs[i - 1][j] + unit, row[j - 1] + unit))
        costs.append(row)
    result = []
    i, j = len(reference), len(heard)
    while i or j:
        if i and j and reference[i - 1] == heard[j - 1] and costs[i][j] == costs[i - 1][j - 1] - 1:
            result.append(("match", i - 1, j - 1))
            i, j = i - 1, j - 1
        elif i and j and costs[i][j] == costs[i - 1][j - 1] + unit:
            result.append(("substitution", i - 1, j - 1))
            i, j = i - 1, j - 1
        elif i and costs[i][j] == costs[i - 1][j] + unit:
            result.append(("omission", i - 1, None))
            i -= 1
        else:
            result.append(("insertion", None, j - 1))
            j -= 1
    return list(reversed(result))
