# RAG evaluation report

Mode: **live** · Scope: **full** · Queries: 28
Dataset SHA-256: `0b22fcf9c8a3cc72b49a0479a4c5766e497a9e356ba0027974cba760e150c2c7`

Configured embedding model: bge-m3.

## Retrieval

Recall and MRR@5 are macro-averaged over queries with reference labels, including unavailable searches as misses. Writing is ranked by reassembled parent, not chunk. Out-of-scope queries are excluded.

| Domain | Grounded queries | Unavailable (grounded) | Recall@1 | Recall@3 | Recall@5 | MRR@5 |
|---|---:|---:|---:|---:|---:|---:|
| overall | 20 | 0 | 65.0% | 85.0% | 90.0% | 0.743 |
| grammar | 12 | 0 | 41.7% | 75.0% | 83.3% | 0.572 |
| writing | 8 | 0 | 100.0% | 100.0% | 100.0% | 1.000 |

## Generation

Completion model: openai/gpt-oss-20b.

Grammar uses the production explanation service; its citations are attached by the service, not chosen by the model. Writing uses a report-only prompt with production-retrieved excerpts. A grounded pass needs nonempty text, at least one citation, all citations resolvable to references, and at least one expected ID. Citation resolution alone is not semantic entailment. An out-of-scope pass requires a no-evidence status without citations (and no generated paragraph for writing). Outages and generation errors are never refusals.

| Domain | Grounded pass | Citations resolved (grounded) | Out-of-scope refused | Unavailable | Generation errors |
|---|---:|---:|---:|---:|---:|
| overall | 15/20 | 19/20 | 8/8 | 0 | 0 |
| grammar | 7/12 | 11/12 | 4/4 | 0 | 0 |
| writing | 8/8 | 8/8 | 4/4 | 0 | 0 |

## Simulated Qdrant outage (local, no external calls)

Result: **pass**; expected `kb_unavailable` and no citations.

| Domain | Retrieval status | Generation status | Citations |
|---|---|---|---:|
| grammar | kb_unavailable | kb_unavailable | 0 |
| writing | kb_unavailable | kb_unavailable | 0 |

Per-query ranks, scores, response statuses and citation IDs are in `rag_eval_results.json`.
