# Writing evaluation report

Mode: **live**. Production grader measurements for these Task 2 essays and the configured retrieval and model services.

Local anti-leakage check passed for 35 golden essays against 120 writing corpus chunks before limiting. The check compares normalized prompt/topic strings and contiguous spans of 12 words in chunks and reassembled essays. It does not detect paraphrases or verify the contents of a live index.

| Metric | Value | Denominator |
|---|---:|---:|
| Completion | 71.43% | 25/35 |
| Overall MAE | 0.66 | 25 completed |
| ta MAE | 0.76 | 25 completed |
| cc MAE | 0.68 | 25 completed |
| lr MAE | 0.64 | 25 completed |
| gr MAE | 0.70 | 25 completed |
| Within 0.5 band | 60.00% | 15/25 |
| Within 1 band | 80.00% | 20/25 |
| P50 latency | 9627.07 ms | 35 attempted |
| P95 latency | 14670.19 ms | 35 attempted |
| Citation resolution | 100.00% | 25/25 |
| Resolution to retrieved evidence | 100.00% | 25/25 |
| Criteria with citations | | 24/100 |

Band errors use the matching golden band for each score and include only completed grades. Latency includes failed attempts and uses linear interpolation.

Citation denominators count references emitted by the production response, not distinct IDs. There were 0 links to built-in fallback evidence. A resolved link does not establish relevance or feedback quality.

Use `writing_human_review.csv` to rate feedback correctness, clarity, and usefulness from 1 (poor) to 5 (strong). Leave ratings blank for failed grades.
