# Writing evaluation report

Mode: **live**. Production grader measurements for these Task 2 essays and the configured retrieval and model services.

Local anti-leakage check passed for 20 golden essays against 64 writing corpus chunks before limiting. The check compares normalized prompt/topic strings and contiguous spans of 12 words in chunks and reassembled essays. It does not detect paraphrases or verify the contents of a live index.

| Metric | Value | Denominator |
|---|---:|---:|
| Completion | 100.00% | 20/20 |
| Overall MAE | 1.40 | 20 completed |
| ta MAE | 1.43 | 20 completed |
| cc MAE | 1.50 | 20 completed |
| lr MAE | 1.43 | 20 completed |
| gr MAE | 1.52 | 20 completed |
| Within 0.5 band | 35.00% | 7/20 |
| Within 1 band | 60.00% | 12/20 |
| P50 latency | 7617.88 ms | 20 attempted |
| P95 latency | 43029.93 ms | 20 attempted |
| Citation resolution | 100.00% | 272/272 |
| Resolution to retrieved evidence | 100.00% | 272/272 |
| Criteria with citations | | 80/80 |

Band errors use the matching golden band for each score and include only completed grades. Latency includes failed attempts and uses linear interpolation.

Citation denominators count references emitted by the production response, not distinct IDs. There were 0 links to built-in fallback evidence. A resolved link does not establish relevance or feedback quality.

Use `writing_human_review.csv` to rate feedback correctness, clarity, and usefulness from 1 (poor) to 5 (strong). Leave ratings blank for failed grades.
