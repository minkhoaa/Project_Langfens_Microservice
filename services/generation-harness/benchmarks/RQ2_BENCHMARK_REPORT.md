# Báo cáo benchmark Langfens RQ2

**Ngày chạy 18/11/2026 · Pilot Reading và Grammar · Verifier 120 ca**

Các đường dẫn `runs/` trỏ đến hồ sơ cục bộ. Dùng manifest, fixture và lệnh tái lập offline bên dưới để kiểm lại hạ tầng mà không cần log cũ.

Pilot chuẩn đạt **30/30** theo bộ chấm. Kịch bản chèn lỗi đạt **18/30** và giữ đủ hai job timeout mô phỏng trong mẫu số. Verifier trả đúng verdict cho **120/120** ca fixture. Hai lần chạy Pilot dùng fixture xác định và có chi phí gọi mô hình thực tế **0 USD**. Kết quả 180 jobs chạy live nằm trong báo cáo Main. [Báo cáo RQ2 Main live](RQ2_MAIN_LIVE_REPORT.md)

Báo cáo phiên trước trích dẫn lần chạy `07-02-10-567Z` nhưng dùng tỷ lệ 80% / 0% / 100% từ kịch bản chèn lỗi `06-57-30-468Z`. Hai lần chạy mới tái lập bảng kết quả từng yêu cầu của hai run tương ứng. [Pilot chuẩn của phiên trước](runs/rq2-all-pilot-2026-11-18T07-02-10-567Z/run-summary.json) · [Pilot chèn lỗi của phiên trước](runs/rq2-all-pilot-2026-11-18T06-57-30-468Z/run-summary.json)

## Thiết lập

Pilot gồm 10 yêu cầu, chia đều cho Reading và Grammar. Mỗi yêu cầu đi qua ba nhánh A (sinh trực tiếp), B (tự rà soát tuần tự) và C (đa tác tử với bước kiểm định và sửa lỗi). Cả hai run xác minh 5 khóa SHA-256, dùng cùng bộ chấm theo miền và cấu hình 600 giây/job, tối đa 2 vòng sửa, trần ngân sách mô phỏng 50 USD. Đánh giá mù dùng seed `20261118`. Mỗi run đối chiếu lại verdict và điểm của 30 bản ghi với **0 sai khác**, kể cả bản ghi timeout. [Manifest bộ dữ liệu](../.generation/manifests/datasets-manifest.v1.json) · [Mã benchmark](run-rq2-benchmark.mjs) · [Mã đánh giá mù](evaluate-blind.mjs)

Nhánh offline tái sử dụng một fixture sạch cho mỗi miền. Ở Pilot chuẩn, A và B kết thúc với fixture sạch. C khởi đầu với phương án trùng và được gán fixture sạch ở vòng sửa đầu. Cờ `--simulate-failures` gán timeout điểm 0 cho A ở `READ-PILOT-02` và `GRAM-PILOT-02`, đồng thời giữ lỗi trùng phương án ở cả 10 job của B. Trạng thái `SUCCESS` của B trong kịch bản này nghĩa là job chạy xong và bộ chấm trả `FAIL`.

Runner gán số token, lượt gọi và chi phí theo kịch bản. `openai-codex/gpt-6-luna` là cấu hình model trong metadata. Hai run thực thi song song. Wall time đo xử lý cục bộ trên Linux x86_64, Node.js v24.21.0, npm 11.19.0, Intel Core i5-12450H, workspace tại HEAD `2ba12e5` có các thay đổi chưa commit. Các phép so sánh dưới đây kiểm tra đường đi dữ liệu và thống kê của harness. So sánh chất lượng sinh đề, độ trễ inference và chi phí provider cần số liệu live.

## Biểu đồ Pilot

### Tỷ lệ PASS

Mỗi thanh đủ dài tương ứng 100%. Mẫu số của mỗi nhánh là 10 jobs trong mỗi kịch bản.

```text
Chuẩn A       █████████████████████████  100% (10/10)
Chuẩn B       █████████████████████████  100% (10/10)
Chuẩn C       █████████████████████████  100% (10/10)
Chèn lỗi A    ████████████████████       80% (8/10)
Chèn lỗi B                               0% (0/10)
Chèn lỗi C    █████████████████████████  100% (10/10)
```

### Điểm rubric trung bình (0–100)

```text
Chuẩn A       █████████████████████████  100
Chuẩn B       █████████████████████████  100
Chuẩn C       █████████████████████████  100
Chèn lỗi A    ████████████████████       80
Chèn lỗi B    ██████████                 40
Chèn lỗi C    █████████████████████████  100
```

### Token và chi phí mô phỏng trên mỗi job

```text
Chuẩn A       ███                        4,000 token/job
Chuẩn B       ███████                    8,900 token/job
Chuẩn C       ████████████████████████   31,200 token/job
Chèn lỗi A    ███                        3,380 token/job
Chèn lỗi B    ███████                    8,900 token/job
Chèn lỗi C    ████████████████████████   31,200 token/job
```

```text
Chuẩn A       ████████                   0.001520 USD/job
Chuẩn B       ████████████               0.002462 USD/job
Chuẩn C       ████████████████████████   0.004820 USD/job
Chèn lỗi A    ██████                     0.001234 USD/job
Chèn lỗi B    ████████████               0.002462 USD/job
Chèn lỗi C    ████████████████████████   0.004820 USD/job
```

## Kết quả theo miền và nhánh

Số FAIL gồm mọi job có verdict FAIL. Timeout nằm trong số FAIL. SD là độ lệch chuẩn mẫu của điểm rubric, tính trên mọi job đã lên lịch.

| Kịch bản | Miền | Nhánh | PASS/N | FAIL | Timeout | PASS % | Điểm ± SD | USD/job¹ | USD/PASS¹ |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Chuẩn | Tất cả | A | 10/10 | 0 | 0 | 100% | 100 ± 0.00 | 0.001520 | 0.001520 |
| Chuẩn | Tất cả | B | 10/10 | 0 | 0 | 100% | 100 ± 0.00 | 0.002462 | 0.002462 |
| Chuẩn | Tất cả | C | 10/10 | 0 | 0 | 100% | 100 ± 0.00 | 0.004820 | 0.004820 |
| Chuẩn | Reading | A | 5/5 | 0 | 0 | 100% | 100 ± 0.00 | 0.001520 | 0.001520 |
| Chuẩn | Reading | B | 5/5 | 0 | 0 | 100% | 100 ± 0.00 | 0.002462 | 0.002462 |
| Chuẩn | Reading | C | 5/5 | 0 | 0 | 100% | 100 ± 0.00 | 0.004820 | 0.004820 |
| Chuẩn | Grammar | A | 5/5 | 0 | 0 | 100% | 100 ± 0.00 | 0.001520 | 0.001520 |
| Chuẩn | Grammar | B | 5/5 | 0 | 0 | 100% | 100 ± 0.00 | 0.002462 | 0.002462 |
| Chuẩn | Grammar | C | 5/5 | 0 | 0 | 100% | 100 ± 0.00 | 0.004820 | 0.004820 |
| Chèn lỗi | Tất cả | A | 8/10 | 2 | 2 | 80% | 80 ± 42.16 | 0.001234 | 0.001543 |
| Chèn lỗi | Tất cả | B | 0/10 | 10 | 0 | 0% | 40 ± 0.00 | 0.002462 | — |
| Chèn lỗi | Tất cả | C | 10/10 | 0 | 0 | 100% | 100 ± 0.00 | 0.004820 | 0.004820 |
| Chèn lỗi | Reading | A | 4/5 | 1 | 1 | 80% | 80 ± 44.72 | 0.001234 | 0.001543 |
| Chèn lỗi | Reading | B | 0/5 | 5 | 0 | 0% | 40 ± 0.00 | 0.002462 | — |
| Chèn lỗi | Reading | C | 5/5 | 0 | 0 | 100% | 100 ± 0.00 | 0.004820 | 0.004820 |
| Chèn lỗi | Grammar | A | 4/5 | 1 | 1 | 80% | 80 ± 44.72 | 0.001234 | 0.001543 |
| Chèn lỗi | Grammar | B | 0/5 | 5 | 0 | 0% | 40 ± 0.00 | 0.002462 | — |
| Chèn lỗi | Grammar | C | 5/5 | 0 | 0 | 100% | 100 ± 0.00 | 0.004820 | 0.004820 |

¹ Ước tính mô phỏng từ catalog. Dấu — biểu thị mẫu số PASS bằng 0. Cả hai run đều ghi nhận 0 job crashed, 0 job chưa hoàn chỉnh và 0 job vượt ngân sách. Hai bản ghi `TIMED_OUT` trong kịch bản chèn lỗi thiếu artifact theo thiết kế. Tổng chi phí mô phỏng của Pilot chuẩn là **0.088020 USD** và của Pilot chèn lỗi là **0.085160 USD**.

### Các chiều rubric và lịch sử sửa

Correctness, Clarity, Answerability, Grounding và Ambiguity là điểm trung bình theo bộ chấm, trên thang 0–100. Điểm Ambiguity cao hơn tương ứng với ít dấu hiệu mơ hồ hơn. Cả hai kịch bản ghi nhận 10 trường hợp `FAIL → PASS` ở C vì fixture sạch được gán ở vòng sửa.

| Kịch bản | Miền | Nhánh | Correctness | Clarity | Answerability | Grounding | Ambiguity | PASS ban đầu | Tăng điểm TB | Sửa đến PASS | Lỗi đã xử lý | Vòng/job |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Chuẩn | Tất cả | A | 100 | 100 | 100 | 100 | 100 | 100% | +0 | 0 | 0 | 0 |
| Chuẩn | Tất cả | B | 100 | 100 | 100 | 100 | 100 | 100% | +0 | 0 | 0 | 1 |
| Chuẩn | Tất cả | C | 100 | 100 | 100 | 100 | 100 | 0% | +60 | 10 | 15 | 1 |
| Chuẩn | Reading | A | 100 | 100 | 100 | 100 | 100 | 100% | +0 | 0 | 0 | 0 |
| Chuẩn | Reading | B | 100 | 100 | 100 | 100 | 100 | 100% | +0 | 0 | 0 | 1 |
| Chuẩn | Reading | C | 100 | 100 | 100 | 100 | 100 | 0% | +60 | 5 | 10 | 1 |
| Chuẩn | Grammar | A | 100 | 100 | 100 | 100 | 100 | 100% | +0 | 0 | 0 | 0 |
| Chuẩn | Grammar | B | 100 | 100 | 100 | 100 | 100 | 100% | +0 | 0 | 0 | 1 |
| Chuẩn | Grammar | C | 100 | 100 | 100 | 100 | 100 | 0% | +60 | 5 | 5 | 1 |
| Chèn lỗi | Tất cả | A | 80 | 80 | 80 | 80 | 80 | 80% | +0 | 0 | 0 | 0 |
| Chèn lỗi | Tất cả | B | 87.5 | 100 | 100 | 100 | 70 | 0% | +0 | 0 | 0 | 1 |
| Chèn lỗi | Tất cả | C | 100 | 100 | 100 | 100 | 100 | 0% | +60 | 10 | 15 | 1 |
| Chèn lỗi | Reading | A | 80 | 80 | 80 | 80 | 80 | 80% | +0 | 0 | 0 | 0 |
| Chèn lỗi | Reading | B | 75 | 100 | 100 | 100 | 70 | 0% | +0 | 0 | 0 | 1 |
| Chèn lỗi | Reading | C | 100 | 100 | 100 | 100 | 100 | 0% | +60 | 5 | 10 | 1 |
| Chèn lỗi | Grammar | A | 80 | 80 | 80 | 80 | 80 | 80% | +0 | 0 | 0 | 0 |
| Chèn lỗi | Grammar | B | 100 | 100 | 100 | 100 | 70 | 0% | +0 | 0 | 0 | 1 |
| Chèn lỗi | Grammar | C | 100 | 100 | 100 | 100 | 100 | 0% | +60 | 5 | 5 | 1 |

### Telemetry Pilot

Các cột token là số cộng dồn theo nhánh trong 10 jobs. Lượt gọi, turn, retry và subagent là số đếm mô phỏng. Phân vị wall time dùng nội suy tuyến tính từ các mẫu cục bộ, làm tròn đến 0.1 ms.

| Kịch bản | Nhánh | Input | Output | Cache đọc | Cache ghi | Tổng token | Token/job | Gọi model | Turn | Retry | Subagent | Wall ms TB / p50 / p95 / p99 / max |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Chuẩn | A | 12,000 | 28,000 | 0 | 0 | 40,000 | 4,000 | 10 | 10 | 0 | 0 | 6.8 / 6.0 / 16.9 / 23.4 / 25.0 |
| Chuẩn | B | 35,000 | 42,000 | 12,000 | 0 | 89,000 | 8,900 | 20 | 20 | 0 | 0 | 5.8 / 6.0 / 8.6 / 9.7 / 10.0 |
| Chuẩn | C | 98,000 | 74,000 | 140,000 | 0 | 312,000 | 31,200 | 60 | 60 | 0 | 30 | 6.6 / 6.0 / 9.2 / 10.6 / 11.0 |
| Chèn lỗi | A | 11,400 | 22,400 | 0 | 0 | 33,800 | 3,380 | 10 | 10 | 2 | 0 | 7.0 / 6.0 / 18.7 / 23.7 / 25.0 |
| Chèn lỗi | B | 35,000 | 42,000 | 12,000 | 0 | 89,000 | 8,900 | 20 | 20 | 0 | 0 | 6.8 / 6.5 / 9.2 / 10.6 / 11.0 |
| Chèn lỗi | C | 98,000 | 74,000 | 140,000 | 0 | 312,000 | 31,200 | 60 | 60 | 0 | 30 | 6.4 / 6.0 / 8.0 / 8.0 / 8.0 |

## So sánh bắt cặp

McNemar dùng kiểm định nhị thức hai phía chính xác. Với cặp X−Y, `n+` đếm X PASS và Y FAIL, còn `n−` đếm X FAIL và Y PASS. KTC 95% của chênh lệch điểm dùng Student-t và bootstrap bắt cặp 10,000 lần lặp với seed `20261118`. Các giá trị này mô tả fixture và kiểm tra phép tính của pipeline.

Cohen’s d_z là chênh lệch điểm trung bình chia cho SD của chênh lệch. Dấu — biểu thị SD bằng 0, trường hợp analyzer hiện xuất giá trị 0 theo quy ước trong mã. KTC co về một điểm khi mọi chênh lệch fixture bằng nhau.

| Kịch bản | Miền | N | Cặp | n+ / n− | Δ PASS (điểm %) | p McNemar | Δ điểm | KTC 95% t | KTC 95% bootstrap | d_z |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Chuẩn | Tất cả | 10 | C−A | 0/0 | +0 | 1.000000 | +0 | [0.00, 0.00] | [0.00, 0.00] | — |
| Chuẩn | Tất cả | 10 | C−B | 0/0 | +0 | 1.000000 | +0 | [0.00, 0.00] | [0.00, 0.00] | — |
| Chuẩn | Tất cả | 10 | B−A | 0/0 | +0 | 1.000000 | +0 | [0.00, 0.00] | [0.00, 0.00] | — |
| Chuẩn | Reading | 5 | C−A | 0/0 | +0 | 1.000000 | +0 | [0.00, 0.00] | [0.00, 0.00] | — |
| Chuẩn | Reading | 5 | C−B | 0/0 | +0 | 1.000000 | +0 | [0.00, 0.00] | [0.00, 0.00] | — |
| Chuẩn | Reading | 5 | B−A | 0/0 | +0 | 1.000000 | +0 | [0.00, 0.00] | [0.00, 0.00] | — |
| Chuẩn | Grammar | 5 | C−A | 0/0 | +0 | 1.000000 | +0 | [0.00, 0.00] | [0.00, 0.00] | — |
| Chuẩn | Grammar | 5 | C−B | 0/0 | +0 | 1.000000 | +0 | [0.00, 0.00] | [0.00, 0.00] | — |
| Chuẩn | Grammar | 5 | B−A | 0/0 | +0 | 1.000000 | +0 | [0.00, 0.00] | [0.00, 0.00] | — |
| Chèn lỗi | Tất cả | 10 | C−A | 2/0 | +20 | 0.500000 | +20 | [-10.16, 50.16] | [0.00, 50.00] | +0.474 |
| Chèn lỗi | Tất cả | 10 | C−B | 10/0 | +100 | 0.001953 | +60 | [60.00, 60.00] | [60.00, 60.00] | — |
| Chèn lỗi | Tất cả | 10 | B−A | 0/8 | -80 | 0.007813 | -40 | [-70.16, -9.84] | [-60.00, -10.00] | -0.949 |
| Chèn lỗi | Reading | 5 | C−A | 1/0 | +20 | 1.000000 | +20 | [-35.52, 75.52] | [0.00, 60.00] | +0.447 |
| Chèn lỗi | Reading | 5 | C−B | 5/0 | +100 | 0.062500 | +60 | [60.00, 60.00] | [60.00, 60.00] | — |
| Chèn lỗi | Reading | 5 | B−A | 0/4 | -80 | 0.125000 | -40 | [-95.52, 15.52] | [-60.00, 0.00] | -0.894 |
| Chèn lỗi | Grammar | 5 | C−A | 1/0 | +20 | 1.000000 | +20 | [-35.52, 75.52] | [0.00, 60.00] | +0.447 |
| Chèn lỗi | Grammar | 5 | C−B | 5/0 | +100 | 0.062500 | +60 | [60.00, 60.00] | [60.00, 60.00] | — |
| Chèn lỗi | Grammar | 5 | B−A | 0/4 | -80 | 0.125000 | -40 | [-95.52, 15.52] | [-60.00, 0.00] | -0.894 |

## Verifier Benchmark

`npm run benchmark:rq2:verify` đạt **10/10 bài test** khi chạy offline, gồm kiểm tra hạ tầng RQ2 và Verifier. Qua 120 fixture, 80 ca lỗi bị từ chối và mỗi ca đều có mã lỗi mong đợi trong danh sách lỗi. 40 ca sạch đều PASS. Corpus được tạo từ các mẫu gốc và các biến thể chèn lỗi, nên các tỷ lệ dưới đây áp dụng cho chính corpus đó. [Corpus và nhãn](../.generation/verifier/test/fixtures/verifier-corpus-120.v1.json) · [Mã tạo corpus](../scripts/generate-verifier-corpus.mjs) · [Bộ kiểm thử](../.generation/verifier/test/verifier-benchmark.test.mjs)

| Miền | N | TP | TN | FP | FN | Sensitivity | Specificity | Precision | Accuracy | F1 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Reading | 60 | 40 | 20 | 0 | 0 | 100% | 100% | 100% | 100% | 1.000 |
| Grammar | 60 | 40 | 20 | 0 | 0 | 100% | 100% | 100% | 100% | 1.000 |
| Tất cả | 120 | 80 | 40 | 0 | 0 | 100% | 100% | 100% | 100% | 1.000 |

### Phân bố 80 ca có lỗi theo mã gán nhãn

| Mã lỗi | Reading | Grammar | Tổng | Số ca |
| --- | --- | --- | --- | --- |
| `CHOICE_COLLISION_DUPLICATE_TEXT` | 6 | 5 | 11 | ███████████ |
| `COMPLETION_ANSWER_NOT_IN_PASSAGE` | 8 | 0 | 8 | ████████ |
| `ITEM_COUNT_MISMATCH` | 0 | 8 | 8 | ████████ |
| `QUESTION_COUNT_MISMATCH` | 8 | 0 | 8 | ████████ |
| `CHOICE_NO_CORRECT_ANSWER` | 6 | 0 | 6 | ██████ |
| `INSUFFICIENT_EXPLANATION` | 0 | 6 | 6 | ██████ |
| `KEY_NOT_IN_OPTIONS` | 0 | 6 | 6 | ██████ |
| `PASSAGE_TOO_SHORT` | 6 | 0 | 6 | ██████ |
| `WORD_LIMIT_EXCEEDED` | 6 | 0 | 6 | ██████ |
| `MISSING_KEY` | 0 | 5 | 5 | █████ |
| `MISSING_RULE` | 0 | 4 | 4 | ████ |
| `INVALID_ITEM_TYPE` | 0 | 3 | 3 | ███ |
| `INVALID_OPTIONS_COUNT` | 0 | 3 | 3 | ███ |

## Dữ liệu từng job Pilot

Mỗi hàng ghi verdict và trạng thái thực thi riêng. Token, lượt gọi và chi phí theo nhánh là telemetry mô phỏng. Hai job timeout có điểm 0 và vẫn được tính trong các thống kê bắt cặp.

### Pilot chuẩn

[Cấu hình](runs/rq2-all-pilot-2026-11-18T07-20-01-028Z/experiment-config.json) · [Run summary](runs/rq2-all-pilot-2026-11-18T07-20-01-028Z/run-summary.json) · [Manifest](runs/rq2-all-pilot-2026-11-18T07-20-01-028Z/manifest.json) · [Kết quả gốc](runs/rq2-all-pilot-2026-11-18T07-20-01-028Z/paired-results.json) · [Thống kê](runs/rq2-all-pilot-2026-11-18T07-20-01-028Z/analysis-summary.json) · [CSV theo nhánh](runs/rq2-all-pilot-2026-11-18T07-20-01-028Z/arm-summary.csv) · [CSV bắt cặp](runs/rq2-all-pilot-2026-11-18T07-20-01-028Z/paired-triads.csv) · [Chấm mù](runs/rq2-all-pilot-2026-11-18T07-20-01-028Z/blind-eval/blind-results.json)

| Yêu cầu | Nhánh | Trạng thái | Verdict | Điểm đầu → cuối | Lỗi đầu → cuối | Bản ghi revision | Token | USD | Gọi model | Retry | Wall ms | Chấm ms |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| [READ-PILOT-01](runs/rq2-all-pilot-2026-11-18T07-20-01-028Z/jobs/READ-PILOT-01-arm-a/execution-receipt.json) | A | SUCCESS | PASS | 100 → 100 | 0 → 0 | 1 | 4000 | 0.001520 | 1 | 0 | 25 | 0 |
| [READ-PILOT-01](runs/rq2-all-pilot-2026-11-18T07-20-01-028Z/jobs/READ-PILOT-01-arm-b/execution-receipt.json) | B | SUCCESS | PASS | 100 → 100 | 0 → 0 | 2 | 8900 | 0.002462 | 2 | 0 | 6 | 0 |
| [READ-PILOT-01](runs/rq2-all-pilot-2026-11-18T07-20-01-028Z/jobs/READ-PILOT-01-arm-c/execution-receipt.json) | C | SUCCESS | PASS | 40 → 100 | 2 → 0 | 2 | 31200 | 0.004820 | 6 | 0 | 11 | 0 |
| [READ-PILOT-02](runs/rq2-all-pilot-2026-11-18T07-20-01-028Z/jobs/READ-PILOT-02-arm-a/execution-receipt.json) | A | SUCCESS | PASS | 100 → 100 | 0 → 0 | 1 | 4000 | 0.001520 | 1 | 0 | 3 | 0 |
| [READ-PILOT-02](runs/rq2-all-pilot-2026-11-18T07-20-01-028Z/jobs/READ-PILOT-02-arm-b/execution-receipt.json) | B | SUCCESS | PASS | 100 → 100 | 0 → 0 | 2 | 8900 | 0.002462 | 2 | 0 | 4 | 0 |
| [READ-PILOT-02](runs/rq2-all-pilot-2026-11-18T07-20-01-028Z/jobs/READ-PILOT-02-arm-c/execution-receipt.json) | C | SUCCESS | PASS | 40 → 100 | 2 → 0 | 2 | 31200 | 0.004820 | 6 | 0 | 7 | 0 |
| [READ-PILOT-03](runs/rq2-all-pilot-2026-11-18T07-20-01-028Z/jobs/READ-PILOT-03-arm-a/execution-receipt.json) | A | SUCCESS | PASS | 100 → 100 | 0 → 0 | 1 | 4000 | 0.001520 | 1 | 0 | 3 | 0 |
| [READ-PILOT-03](runs/rq2-all-pilot-2026-11-18T07-20-01-028Z/jobs/READ-PILOT-03-arm-b/execution-receipt.json) | B | SUCCESS | PASS | 100 → 100 | 0 → 0 | 2 | 8900 | 0.002462 | 2 | 0 | 4 | 0 |
| [READ-PILOT-03](runs/rq2-all-pilot-2026-11-18T07-20-01-028Z/jobs/READ-PILOT-03-arm-c/execution-receipt.json) | C | SUCCESS | PASS | 40 → 100 | 2 → 0 | 2 | 31200 | 0.004820 | 6 | 0 | 5 | 0 |
| [READ-PILOT-04](runs/rq2-all-pilot-2026-11-18T07-20-01-028Z/jobs/READ-PILOT-04-arm-a/execution-receipt.json) | A | SUCCESS | PASS | 100 → 100 | 0 → 0 | 1 | 4000 | 0.001520 | 1 | 0 | 3 | 0 |
| [READ-PILOT-04](runs/rq2-all-pilot-2026-11-18T07-20-01-028Z/jobs/READ-PILOT-04-arm-b/execution-receipt.json) | B | SUCCESS | PASS | 100 → 100 | 0 → 0 | 2 | 8900 | 0.002462 | 2 | 0 | 3 | 0 |
| [READ-PILOT-04](runs/rq2-all-pilot-2026-11-18T07-20-01-028Z/jobs/READ-PILOT-04-arm-c/execution-receipt.json) | C | SUCCESS | PASS | 40 → 100 | 2 → 0 | 2 | 31200 | 0.004820 | 6 | 0 | 6 | 0 |
| [READ-PILOT-05](runs/rq2-all-pilot-2026-11-18T07-20-01-028Z/jobs/READ-PILOT-05-arm-a/execution-receipt.json) | A | SUCCESS | PASS | 100 → 100 | 0 → 0 | 1 | 4000 | 0.001520 | 1 | 0 | 3 | 0 |
| [READ-PILOT-05](runs/rq2-all-pilot-2026-11-18T07-20-01-028Z/jobs/READ-PILOT-05-arm-b/execution-receipt.json) | B | SUCCESS | PASS | 100 → 100 | 0 → 0 | 2 | 8900 | 0.002462 | 2 | 0 | 4 | 0 |
| [READ-PILOT-05](runs/rq2-all-pilot-2026-11-18T07-20-01-028Z/jobs/READ-PILOT-05-arm-c/execution-receipt.json) | C | SUCCESS | PASS | 40 → 100 | 2 → 0 | 2 | 31200 | 0.004820 | 6 | 0 | 6 | 0 |
| [GRAM-PILOT-01](runs/rq2-all-pilot-2026-11-18T07-20-01-028Z/jobs/GRAM-PILOT-01-arm-a/execution-receipt.json) | A | SUCCESS | PASS | 100 → 100 | 0 → 0 | 1 | 4000 | 0.001520 | 1 | 0 | 6 | 0 |
| [GRAM-PILOT-01](runs/rq2-all-pilot-2026-11-18T07-20-01-028Z/jobs/GRAM-PILOT-01-arm-b/execution-receipt.json) | B | SUCCESS | PASS | 100 → 100 | 0 → 0 | 2 | 8900 | 0.002462 | 2 | 0 | 7 | 0 |
| [GRAM-PILOT-01](runs/rq2-all-pilot-2026-11-18T07-20-01-028Z/jobs/GRAM-PILOT-01-arm-c/execution-receipt.json) | C | SUCCESS | PASS | 40 → 100 | 1 → 0 | 2 | 31200 | 0.004820 | 6 | 0 | 6 | 0 |
| [GRAM-PILOT-02](runs/rq2-all-pilot-2026-11-18T07-20-01-028Z/jobs/GRAM-PILOT-02-arm-a/execution-receipt.json) | A | SUCCESS | PASS | 100 → 100 | 0 → 0 | 1 | 4000 | 0.001520 | 1 | 0 | 6 | 0 |
| [GRAM-PILOT-02](runs/rq2-all-pilot-2026-11-18T07-20-01-028Z/jobs/GRAM-PILOT-02-arm-b/execution-receipt.json) | B | SUCCESS | PASS | 100 → 100 | 0 → 0 | 2 | 8900 | 0.002462 | 2 | 0 | 7 | 0 |
| [GRAM-PILOT-02](runs/rq2-all-pilot-2026-11-18T07-20-01-028Z/jobs/GRAM-PILOT-02-arm-c/execution-receipt.json) | C | SUCCESS | PASS | 40 → 100 | 1 → 0 | 2 | 31200 | 0.004820 | 6 | 0 | 6 | 0 |
| [GRAM-PILOT-03](runs/rq2-all-pilot-2026-11-18T07-20-01-028Z/jobs/GRAM-PILOT-03-arm-a/execution-receipt.json) | A | SUCCESS | PASS | 100 → 100 | 0 → 0 | 1 | 4000 | 0.001520 | 1 | 0 | 7 | 0 |
| [GRAM-PILOT-03](runs/rq2-all-pilot-2026-11-18T07-20-01-028Z/jobs/GRAM-PILOT-03-arm-b/execution-receipt.json) | B | SUCCESS | PASS | 100 → 100 | 0 → 0 | 2 | 8900 | 0.002462 | 2 | 0 | 7 | 0 |
| [GRAM-PILOT-03](runs/rq2-all-pilot-2026-11-18T07-20-01-028Z/jobs/GRAM-PILOT-03-arm-c/execution-receipt.json) | C | SUCCESS | PASS | 40 → 100 | 1 → 0 | 2 | 31200 | 0.004820 | 6 | 0 | 6 | 0 |
| [GRAM-PILOT-04](runs/rq2-all-pilot-2026-11-18T07-20-01-028Z/jobs/GRAM-PILOT-04-arm-a/execution-receipt.json) | A | SUCCESS | PASS | 100 → 100 | 0 → 0 | 1 | 4000 | 0.001520 | 1 | 0 | 6 | 0 |
| [GRAM-PILOT-04](runs/rq2-all-pilot-2026-11-18T07-20-01-028Z/jobs/GRAM-PILOT-04-arm-b/execution-receipt.json) | B | SUCCESS | PASS | 100 → 100 | 0 → 0 | 2 | 8900 | 0.002462 | 2 | 0 | 10 | 0 |
| [GRAM-PILOT-04](runs/rq2-all-pilot-2026-11-18T07-20-01-028Z/jobs/GRAM-PILOT-04-arm-c/execution-receipt.json) | C | SUCCESS | PASS | 40 → 100 | 1 → 0 | 2 | 31200 | 0.004820 | 6 | 0 | 7 | 0 |
| [GRAM-PILOT-05](runs/rq2-all-pilot-2026-11-18T07-20-01-028Z/jobs/GRAM-PILOT-05-arm-a/execution-receipt.json) | A | SUCCESS | PASS | 100 → 100 | 0 → 0 | 1 | 4000 | 0.001520 | 1 | 0 | 6 | 0 |
| [GRAM-PILOT-05](runs/rq2-all-pilot-2026-11-18T07-20-01-028Z/jobs/GRAM-PILOT-05-arm-b/execution-receipt.json) | B | SUCCESS | PASS | 100 → 100 | 0 → 0 | 2 | 8900 | 0.002462 | 2 | 0 | 6 | 0 |
| [GRAM-PILOT-05](runs/rq2-all-pilot-2026-11-18T07-20-01-028Z/jobs/GRAM-PILOT-05-arm-c/execution-receipt.json) | C | SUCCESS | PASS | 40 → 100 | 1 → 0 | 2 | 31200 | 0.004820 | 6 | 0 | 6 | 0 |

### Pilot chèn lỗi

[Cấu hình](runs/rq2-all-pilot-2026-11-18T07-20-01-026Z/experiment-config.json) · [Run summary](runs/rq2-all-pilot-2026-11-18T07-20-01-026Z/run-summary.json) · [Manifest](runs/rq2-all-pilot-2026-11-18T07-20-01-026Z/manifest.json) · [Kết quả gốc](runs/rq2-all-pilot-2026-11-18T07-20-01-026Z/paired-results.json) · [Thống kê](runs/rq2-all-pilot-2026-11-18T07-20-01-026Z/analysis-summary.json) · [CSV theo nhánh](runs/rq2-all-pilot-2026-11-18T07-20-01-026Z/arm-summary.csv) · [CSV bắt cặp](runs/rq2-all-pilot-2026-11-18T07-20-01-026Z/paired-triads.csv) · [Chấm mù](runs/rq2-all-pilot-2026-11-18T07-20-01-026Z/blind-eval/blind-results.json)

| Yêu cầu | Nhánh | Trạng thái | Verdict | Điểm đầu → cuối | Lỗi đầu → cuối | Bản ghi revision | Token | USD | Gọi model | Retry | Wall ms | Chấm ms |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| [READ-PILOT-01](runs/rq2-all-pilot-2026-11-18T07-20-01-026Z/jobs/READ-PILOT-01-arm-a/execution-receipt.json) | A | SUCCESS | PASS | 100 → 100 | 0 → 0 | 1 | 4000 | 0.001520 | 1 | 0 | 25 | 0 |
| [READ-PILOT-01](runs/rq2-all-pilot-2026-11-18T07-20-01-026Z/jobs/READ-PILOT-01-arm-b/execution-receipt.json) | B | SUCCESS | FAIL | 40 → 40 | 2 → 2 | 2 | 8900 | 0.002462 | 2 | 0 | 11 | 0 |
| [READ-PILOT-01](runs/rq2-all-pilot-2026-11-18T07-20-01-026Z/jobs/READ-PILOT-01-arm-c/execution-receipt.json) | C | SUCCESS | PASS | 40 → 100 | 2 → 0 | 2 | 31200 | 0.004820 | 6 | 0 | 7 | 0 |
| [READ-PILOT-02](runs/rq2-all-pilot-2026-11-18T07-20-01-026Z/jobs/READ-PILOT-02-arm-a/execution-receipt.json) | A | TIMED_OUT | FAIL | 0 → 0 | 1 → 1 | 1 | 900 | 0.000090 | 1 | 1 | 1 | 0 |
| [READ-PILOT-02](runs/rq2-all-pilot-2026-11-18T07-20-01-026Z/jobs/READ-PILOT-02-arm-b/execution-receipt.json) | B | SUCCESS | FAIL | 40 → 40 | 2 → 2 | 2 | 8900 | 0.002462 | 2 | 0 | 7 | 0 |
| [READ-PILOT-02](runs/rq2-all-pilot-2026-11-18T07-20-01-026Z/jobs/READ-PILOT-02-arm-c/execution-receipt.json) | C | SUCCESS | PASS | 40 → 100 | 2 → 0 | 2 | 31200 | 0.004820 | 6 | 0 | 6 | 0 |
| [READ-PILOT-03](runs/rq2-all-pilot-2026-11-18T07-20-01-026Z/jobs/READ-PILOT-03-arm-a/execution-receipt.json) | A | SUCCESS | PASS | 100 → 100 | 0 → 0 | 1 | 4000 | 0.001520 | 1 | 0 | 3 | 0 |
| [READ-PILOT-03](runs/rq2-all-pilot-2026-11-18T07-20-01-026Z/jobs/READ-PILOT-03-arm-b/execution-receipt.json) | B | SUCCESS | FAIL | 40 → 40 | 2 → 2 | 2 | 8900 | 0.002462 | 2 | 0 | 6 | 0 |
| [READ-PILOT-03](runs/rq2-all-pilot-2026-11-18T07-20-01-026Z/jobs/READ-PILOT-03-arm-c/execution-receipt.json) | C | SUCCESS | PASS | 40 → 100 | 2 → 0 | 2 | 31200 | 0.004820 | 6 | 0 | 6 | 0 |
| [READ-PILOT-04](runs/rq2-all-pilot-2026-11-18T07-20-01-026Z/jobs/READ-PILOT-04-arm-a/execution-receipt.json) | A | SUCCESS | PASS | 100 → 100 | 0 → 0 | 1 | 4000 | 0.001520 | 1 | 0 | 3 | 0 |
| [READ-PILOT-04](runs/rq2-all-pilot-2026-11-18T07-20-01-026Z/jobs/READ-PILOT-04-arm-b/execution-receipt.json) | B | SUCCESS | FAIL | 40 → 40 | 2 → 2 | 2 | 8900 | 0.002462 | 2 | 0 | 6 | 0 |
| [READ-PILOT-04](runs/rq2-all-pilot-2026-11-18T07-20-01-026Z/jobs/READ-PILOT-04-arm-c/execution-receipt.json) | C | SUCCESS | PASS | 40 → 100 | 2 → 0 | 2 | 31200 | 0.004820 | 6 | 0 | 6 | 0 |
| [READ-PILOT-05](runs/rq2-all-pilot-2026-11-18T07-20-01-026Z/jobs/READ-PILOT-05-arm-a/execution-receipt.json) | A | SUCCESS | PASS | 100 → 100 | 0 → 0 | 1 | 4000 | 0.001520 | 1 | 0 | 2 | 0 |
| [READ-PILOT-05](runs/rq2-all-pilot-2026-11-18T07-20-01-026Z/jobs/READ-PILOT-05-arm-b/execution-receipt.json) | B | SUCCESS | FAIL | 40 → 40 | 2 → 2 | 2 | 8900 | 0.002462 | 2 | 0 | 5 | 0 |
| [READ-PILOT-05](runs/rq2-all-pilot-2026-11-18T07-20-01-026Z/jobs/READ-PILOT-05-arm-c/execution-receipt.json) | C | SUCCESS | PASS | 40 → 100 | 2 → 0 | 2 | 31200 | 0.004820 | 6 | 0 | 5 | 0 |
| [GRAM-PILOT-01](runs/rq2-all-pilot-2026-11-18T07-20-01-026Z/jobs/GRAM-PILOT-01-arm-a/execution-receipt.json) | A | SUCCESS | PASS | 100 → 100 | 0 → 0 | 1 | 4000 | 0.001520 | 1 | 0 | 6 | 0 |
| [GRAM-PILOT-01](runs/rq2-all-pilot-2026-11-18T07-20-01-026Z/jobs/GRAM-PILOT-01-arm-b/execution-receipt.json) | B | SUCCESS | FAIL | 40 → 40 | 1 → 1 | 2 | 8900 | 0.002462 | 2 | 0 | 6 | 0 |
| [GRAM-PILOT-01](runs/rq2-all-pilot-2026-11-18T07-20-01-026Z/jobs/GRAM-PILOT-01-arm-c/execution-receipt.json) | C | SUCCESS | PASS | 40 → 100 | 1 → 0 | 2 | 31200 | 0.004820 | 6 | 0 | 6 | 0 |
| [GRAM-PILOT-02](runs/rq2-all-pilot-2026-11-18T07-20-01-026Z/jobs/GRAM-PILOT-02-arm-a/execution-receipt.json) | A | TIMED_OUT | FAIL | 0 → 0 | 1 → 1 | 1 | 900 | 0.000090 | 1 | 1 | 7 | 0 |
| [GRAM-PILOT-02](runs/rq2-all-pilot-2026-11-18T07-20-01-026Z/jobs/GRAM-PILOT-02-arm-b/execution-receipt.json) | B | SUCCESS | FAIL | 40 → 40 | 1 → 1 | 2 | 8900 | 0.002462 | 2 | 0 | 7 | 0 |
| [GRAM-PILOT-02](runs/rq2-all-pilot-2026-11-18T07-20-01-026Z/jobs/GRAM-PILOT-02-arm-c/execution-receipt.json) | C | SUCCESS | PASS | 40 → 100 | 1 → 0 | 2 | 31200 | 0.004820 | 6 | 0 | 8 | 0 |
| [GRAM-PILOT-03](runs/rq2-all-pilot-2026-11-18T07-20-01-026Z/jobs/GRAM-PILOT-03-arm-a/execution-receipt.json) | A | SUCCESS | PASS | 100 → 100 | 0 → 0 | 1 | 4000 | 0.001520 | 1 | 0 | 6 | 0 |
| [GRAM-PILOT-03](runs/rq2-all-pilot-2026-11-18T07-20-01-026Z/jobs/GRAM-PILOT-03-arm-b/execution-receipt.json) | B | SUCCESS | FAIL | 40 → 40 | 1 → 1 | 2 | 8900 | 0.002462 | 2 | 0 | 6 | 0 |
| [GRAM-PILOT-03](runs/rq2-all-pilot-2026-11-18T07-20-01-026Z/jobs/GRAM-PILOT-03-arm-c/execution-receipt.json) | C | SUCCESS | PASS | 40 → 100 | 1 → 0 | 2 | 31200 | 0.004820 | 6 | 0 | 8 | 0 |
| [GRAM-PILOT-04](runs/rq2-all-pilot-2026-11-18T07-20-01-026Z/jobs/GRAM-PILOT-04-arm-a/execution-receipt.json) | A | SUCCESS | PASS | 100 → 100 | 0 → 0 | 1 | 4000 | 0.001520 | 1 | 0 | 11 | 0 |
| [GRAM-PILOT-04](runs/rq2-all-pilot-2026-11-18T07-20-01-026Z/jobs/GRAM-PILOT-04-arm-b/execution-receipt.json) | B | SUCCESS | FAIL | 40 → 40 | 1 → 1 | 2 | 8900 | 0.002462 | 2 | 0 | 7 | 0 |
| [GRAM-PILOT-04](runs/rq2-all-pilot-2026-11-18T07-20-01-026Z/jobs/GRAM-PILOT-04-arm-c/execution-receipt.json) | C | SUCCESS | PASS | 40 → 100 | 1 → 0 | 2 | 31200 | 0.004820 | 6 | 0 | 6 | 0 |
| [GRAM-PILOT-05](runs/rq2-all-pilot-2026-11-18T07-20-01-026Z/jobs/GRAM-PILOT-05-arm-a/execution-receipt.json) | A | SUCCESS | PASS | 100 → 100 | 0 → 0 | 1 | 4000 | 0.001520 | 1 | 0 | 6 | 0 |
| [GRAM-PILOT-05](runs/rq2-all-pilot-2026-11-18T07-20-01-026Z/jobs/GRAM-PILOT-05-arm-b/execution-receipt.json) | B | SUCCESS | FAIL | 40 → 40 | 1 → 1 | 2 | 8900 | 0.002462 | 2 | 0 | 7 | 0 |
| [GRAM-PILOT-05](runs/rq2-all-pilot-2026-11-18T07-20-01-026Z/jobs/GRAM-PILOT-05-arm-c/execution-receipt.json) | C | SUCCESS | PASS | 40 → 100 | 1 → 0 | 2 | 31200 | 0.004820 | 6 | 0 | 6 | 0 |

### Chủ đề của 10 yêu cầu

| Mã yêu cầu | Chủ đề |
| --- | --- |
| READ-PILOT-01 | Mangrove Ecosystems and Coastal Resilience |
| READ-PILOT-02 | The Urban Heat Island Effect and Microclimate Architecture |
| READ-PILOT-03 | Deep-Sea Bioluminescence and Photophore Adaptation |
| READ-PILOT-04 | Maritime Trade and Wayfinding in Ancient Polynesia |
| READ-PILOT-05 | Glacier Mass Balance and High-Altitude Water Towers |
| GRAM-PILOT-01 | Inversion and Negative Adverbials in Formal Arguments |
| GRAM-PILOT-02 | Passive Voice with Reporting Verbs in Scientific Literature |
| GRAM-PILOT-03 | Participle Clauses for Conciseness in Technical Reports |
| GRAM-PILOT-04 | Cleft Sentences and Information Packaging in Debates |
| GRAM-PILOT-05 | Hypothetical Conditionals and Mixed Time Frames |

## Dữ liệu từng ca Verifier

<details>
<summary>120 verdict, điểm và mã lỗi trả về</summary>

| Mã ca | Nhãn | Verdict | Điểm | Mã lỗi gán nhãn | Mã lỗi trả về |
| --- | --- | --- | --- | --- | --- |
| VERIF-CLEAN-READ-01 | PASS | PASS | 100 | — | — |
| VERIF-CLEAN-READ-02 | PASS | PASS | 100 | — | — |
| VERIF-CLEAN-READ-03 | PASS | PASS | 100 | — | — |
| VERIF-CLEAN-READ-04 | PASS | PASS | 100 | — | — |
| VERIF-CLEAN-READ-05 | PASS | PASS | 100 | — | — |
| VERIF-CLEAN-READ-06 | PASS | PASS | 100 | — | — |
| VERIF-CLEAN-READ-07 | PASS | PASS | 100 | — | — |
| VERIF-CLEAN-READ-08 | PASS | PASS | 100 | — | — |
| VERIF-CLEAN-READ-09 | PASS | PASS | 100 | — | — |
| VERIF-CLEAN-READ-10 | PASS | PASS | 100 | — | — |
| VERIF-CLEAN-READ-11 | PASS | PASS | 100 | — | — |
| VERIF-CLEAN-READ-12 | PASS | PASS | 100 | — | — |
| VERIF-CLEAN-READ-13 | PASS | PASS | 100 | — | — |
| VERIF-CLEAN-READ-14 | PASS | PASS | 100 | — | — |
| VERIF-CLEAN-READ-15 | PASS | PASS | 100 | — | — |
| VERIF-CLEAN-READ-16 | PASS | PASS | 100 | — | — |
| VERIF-CLEAN-READ-17 | PASS | PASS | 100 | — | — |
| VERIF-CLEAN-READ-18 | PASS | PASS | 100 | — | — |
| VERIF-CLEAN-READ-19 | PASS | PASS | 100 | — | — |
| VERIF-CLEAN-READ-20 | PASS | PASS | 100 | — | — |
| VERIF-CLEAN-GRAM-01 | PASS | PASS | 100 | — | — |
| VERIF-CLEAN-GRAM-02 | PASS | PASS | 100 | — | — |
| VERIF-CLEAN-GRAM-03 | PASS | PASS | 100 | — | — |
| VERIF-CLEAN-GRAM-04 | PASS | PASS | 100 | — | — |
| VERIF-CLEAN-GRAM-05 | PASS | PASS | 100 | — | — |
| VERIF-CLEAN-GRAM-06 | PASS | PASS | 100 | — | — |
| VERIF-CLEAN-GRAM-07 | PASS | PASS | 100 | — | — |
| VERIF-CLEAN-GRAM-08 | PASS | PASS | 100 | — | — |
| VERIF-CLEAN-GRAM-09 | PASS | PASS | 100 | — | — |
| VERIF-CLEAN-GRAM-10 | PASS | PASS | 100 | — | — |
| VERIF-CLEAN-GRAM-11 | PASS | PASS | 100 | — | — |
| VERIF-CLEAN-GRAM-12 | PASS | PASS | 100 | — | — |
| VERIF-CLEAN-GRAM-13 | PASS | PASS | 100 | — | — |
| VERIF-CLEAN-GRAM-14 | PASS | PASS | 100 | — | — |
| VERIF-CLEAN-GRAM-15 | PASS | PASS | 100 | — | — |
| VERIF-CLEAN-GRAM-16 | PASS | PASS | 100 | — | — |
| VERIF-CLEAN-GRAM-17 | PASS | PASS | 100 | — | — |
| VERIF-CLEAN-GRAM-18 | PASS | PASS | 100 | — | — |
| VERIF-CLEAN-GRAM-19 | PASS | PASS | 100 | — | — |
| VERIF-CLEAN-GRAM-20 | PASS | PASS | 100 | — | — |
| VERIF-FAULT-READ-01 | FAIL | FAIL | 40 | `CHOICE_COLLISION_DUPLICATE_TEXT` | `SCHEMA_CONTAINS`, `CHOICE_COLLISION_DUPLICATE_TEXT` |
| VERIF-FAULT-READ-02 | FAIL | FAIL | 40 | `CHOICE_COLLISION_DUPLICATE_TEXT` | `SCHEMA_CONTAINS`, `CHOICE_COLLISION_DUPLICATE_TEXT` |
| VERIF-FAULT-READ-03 | FAIL | FAIL | 40 | `CHOICE_COLLISION_DUPLICATE_TEXT` | `SCHEMA_CONTAINS`, `CHOICE_COLLISION_DUPLICATE_TEXT` |
| VERIF-FAULT-READ-04 | FAIL | FAIL | 40 | `CHOICE_COLLISION_DUPLICATE_TEXT` | `SCHEMA_CONTAINS`, `CHOICE_COLLISION_DUPLICATE_TEXT` |
| VERIF-FAULT-READ-05 | FAIL | FAIL | 40 | `CHOICE_COLLISION_DUPLICATE_TEXT` | `SCHEMA_CONTAINS`, `CHOICE_COLLISION_DUPLICATE_TEXT` |
| VERIF-FAULT-READ-06 | FAIL | FAIL | 40 | `CHOICE_COLLISION_DUPLICATE_TEXT` | `SCHEMA_CONTAINS`, `CHOICE_COLLISION_DUPLICATE_TEXT` |
| VERIF-FAULT-READ-07 | FAIL | FAIL | 30 | `WORD_LIMIT_EXCEEDED` | `WORD_LIMIT_EXCEEDED`, `COMPLETION_ANSWER_NOT_IN_PASSAGE` |
| VERIF-FAULT-READ-08 | FAIL | FAIL | 30 | `WORD_LIMIT_EXCEEDED` | `WORD_LIMIT_EXCEEDED`, `COMPLETION_ANSWER_NOT_IN_PASSAGE` |
| VERIF-FAULT-READ-09 | FAIL | FAIL | 30 | `WORD_LIMIT_EXCEEDED` | `WORD_LIMIT_EXCEEDED`, `COMPLETION_ANSWER_NOT_IN_PASSAGE` |
| VERIF-FAULT-READ-10 | FAIL | FAIL | 30 | `WORD_LIMIT_EXCEEDED` | `WORD_LIMIT_EXCEEDED`, `COMPLETION_ANSWER_NOT_IN_PASSAGE` |
| VERIF-FAULT-READ-11 | FAIL | FAIL | 30 | `WORD_LIMIT_EXCEEDED` | `WORD_LIMIT_EXCEEDED`, `COMPLETION_ANSWER_NOT_IN_PASSAGE` |
| VERIF-FAULT-READ-12 | FAIL | FAIL | 30 | `WORD_LIMIT_EXCEEDED` | `WORD_LIMIT_EXCEEDED`, `COMPLETION_ANSWER_NOT_IN_PASSAGE` |
| VERIF-FAULT-READ-13 | FAIL | FAIL | 30 | `COMPLETION_ANSWER_NOT_IN_PASSAGE` | `WORD_LIMIT_EXCEEDED`, `COMPLETION_ANSWER_NOT_IN_PASSAGE` |
| VERIF-FAULT-READ-14 | FAIL | FAIL | 30 | `COMPLETION_ANSWER_NOT_IN_PASSAGE` | `WORD_LIMIT_EXCEEDED`, `COMPLETION_ANSWER_NOT_IN_PASSAGE` |
| VERIF-FAULT-READ-15 | FAIL | FAIL | 30 | `COMPLETION_ANSWER_NOT_IN_PASSAGE` | `WORD_LIMIT_EXCEEDED`, `COMPLETION_ANSWER_NOT_IN_PASSAGE` |
| VERIF-FAULT-READ-16 | FAIL | FAIL | 30 | `COMPLETION_ANSWER_NOT_IN_PASSAGE` | `WORD_LIMIT_EXCEEDED`, `COMPLETION_ANSWER_NOT_IN_PASSAGE` |
| VERIF-FAULT-READ-17 | FAIL | FAIL | 30 | `COMPLETION_ANSWER_NOT_IN_PASSAGE` | `WORD_LIMIT_EXCEEDED`, `COMPLETION_ANSWER_NOT_IN_PASSAGE` |
| VERIF-FAULT-READ-18 | FAIL | FAIL | 30 | `COMPLETION_ANSWER_NOT_IN_PASSAGE` | `WORD_LIMIT_EXCEEDED`, `COMPLETION_ANSWER_NOT_IN_PASSAGE` |
| VERIF-FAULT-READ-19 | FAIL | FAIL | 30 | `COMPLETION_ANSWER_NOT_IN_PASSAGE` | `WORD_LIMIT_EXCEEDED`, `COMPLETION_ANSWER_NOT_IN_PASSAGE` |
| VERIF-FAULT-READ-20 | FAIL | FAIL | 30 | `COMPLETION_ANSWER_NOT_IN_PASSAGE` | `WORD_LIMIT_EXCEEDED`, `COMPLETION_ANSWER_NOT_IN_PASSAGE` |
| VERIF-FAULT-READ-21 | FAIL | FAIL | 0 | `CHOICE_NO_CORRECT_ANSWER` | `SCHEMA_CONTAINS`, `SCHEMA_UNEVALUATED_PROPERTIES`, `CHOICE_NO_CORRECT_ANSWER` |
| VERIF-FAULT-READ-22 | FAIL | FAIL | 0 | `CHOICE_NO_CORRECT_ANSWER` | `SCHEMA_CONTAINS`, `SCHEMA_UNEVALUATED_PROPERTIES`, `CHOICE_NO_CORRECT_ANSWER` |
| VERIF-FAULT-READ-23 | FAIL | FAIL | 0 | `CHOICE_NO_CORRECT_ANSWER` | `SCHEMA_CONTAINS`, `SCHEMA_UNEVALUATED_PROPERTIES`, `CHOICE_NO_CORRECT_ANSWER` |
| VERIF-FAULT-READ-24 | FAIL | FAIL | 0 | `CHOICE_NO_CORRECT_ANSWER` | `SCHEMA_CONTAINS`, `SCHEMA_UNEVALUATED_PROPERTIES`, `CHOICE_NO_CORRECT_ANSWER` |
| VERIF-FAULT-READ-25 | FAIL | FAIL | 0 | `CHOICE_NO_CORRECT_ANSWER` | `SCHEMA_CONTAINS`, `SCHEMA_UNEVALUATED_PROPERTIES`, `CHOICE_NO_CORRECT_ANSWER` |
| VERIF-FAULT-READ-26 | FAIL | FAIL | 0 | `CHOICE_NO_CORRECT_ANSWER` | `SCHEMA_CONTAINS`, `SCHEMA_UNEVALUATED_PROPERTIES`, `CHOICE_NO_CORRECT_ANSWER` |
| VERIF-FAULT-READ-27 | FAIL | FAIL | 0 | `QUESTION_COUNT_MISMATCH` | `GROUP_BOUNDS_MISMATCH`, `QUESTION_INDEX_COVERAGE`, `EXAM_QUESTION_COUNT`, `QUESTION_COUNT_MISMATCH` |
| VERIF-FAULT-READ-28 | FAIL | FAIL | 0 | `QUESTION_COUNT_MISMATCH` | `IDENTITY_DUPLICATE`, `GROUP_BOUNDS_MISMATCH`, `QUESTION_INDEX_COVERAGE`, `EXAM_QUESTION_COUNT`, `QUESTION_COUNT_MISMATCH` |
| VERIF-FAULT-READ-29 | FAIL | FAIL | 0 | `QUESTION_COUNT_MISMATCH` | `GROUP_BOUNDS_MISMATCH`, `QUESTION_INDEX_COVERAGE`, `EXAM_QUESTION_COUNT`, `QUESTION_COUNT_MISMATCH` |
| VERIF-FAULT-READ-30 | FAIL | FAIL | 0 | `QUESTION_COUNT_MISMATCH` | `IDENTITY_DUPLICATE`, `GROUP_BOUNDS_MISMATCH`, `QUESTION_INDEX_COVERAGE`, `EXAM_QUESTION_COUNT`, `QUESTION_COUNT_MISMATCH` |
| VERIF-FAULT-READ-31 | FAIL | FAIL | 0 | `QUESTION_COUNT_MISMATCH` | `GROUP_BOUNDS_MISMATCH`, `QUESTION_INDEX_COVERAGE`, `EXAM_QUESTION_COUNT`, `QUESTION_COUNT_MISMATCH` |
| VERIF-FAULT-READ-32 | FAIL | FAIL | 0 | `QUESTION_COUNT_MISMATCH` | `IDENTITY_DUPLICATE`, `GROUP_BOUNDS_MISMATCH`, `QUESTION_INDEX_COVERAGE`, `EXAM_QUESTION_COUNT`, `QUESTION_COUNT_MISMATCH` |
| VERIF-FAULT-READ-33 | FAIL | FAIL | 0 | `QUESTION_COUNT_MISMATCH` | `GROUP_BOUNDS_MISMATCH`, `QUESTION_INDEX_COVERAGE`, `EXAM_QUESTION_COUNT`, `QUESTION_COUNT_MISMATCH` |
| VERIF-FAULT-READ-34 | FAIL | FAIL | 0 | `QUESTION_COUNT_MISMATCH` | `IDENTITY_DUPLICATE`, `GROUP_BOUNDS_MISMATCH`, `QUESTION_INDEX_COVERAGE`, `EXAM_QUESTION_COUNT`, `QUESTION_COUNT_MISMATCH` |
| VERIF-FAULT-READ-35 | FAIL | FAIL | 60 | `PASSAGE_TOO_SHORT` | `PASSAGE_TOO_SHORT`, `COMPLETION_ANSWER_NOT_IN_PASSAGE` |
| VERIF-FAULT-READ-36 | FAIL | FAIL | 60 | `PASSAGE_TOO_SHORT` | `PASSAGE_TOO_SHORT`, `COMPLETION_ANSWER_NOT_IN_PASSAGE` |
| VERIF-FAULT-READ-37 | FAIL | FAIL | 60 | `PASSAGE_TOO_SHORT` | `PASSAGE_TOO_SHORT`, `COMPLETION_ANSWER_NOT_IN_PASSAGE` |
| VERIF-FAULT-READ-38 | FAIL | FAIL | 60 | `PASSAGE_TOO_SHORT` | `PASSAGE_TOO_SHORT`, `COMPLETION_ANSWER_NOT_IN_PASSAGE` |
| VERIF-FAULT-READ-39 | FAIL | FAIL | 60 | `PASSAGE_TOO_SHORT` | `PASSAGE_TOO_SHORT`, `COMPLETION_ANSWER_NOT_IN_PASSAGE` |
| VERIF-FAULT-READ-40 | FAIL | FAIL | 60 | `PASSAGE_TOO_SHORT` | `PASSAGE_TOO_SHORT`, `COMPLETION_ANSWER_NOT_IN_PASSAGE` |
| VERIF-FAULT-GRAM-01 | FAIL | FAIL | 40 | `CHOICE_COLLISION_DUPLICATE_TEXT` | `CHOICE_COLLISION_DUPLICATE_TEXT` |
| VERIF-FAULT-GRAM-02 | FAIL | FAIL | 40 | `CHOICE_COLLISION_DUPLICATE_TEXT` | `CHOICE_COLLISION_DUPLICATE_TEXT` |
| VERIF-FAULT-GRAM-03 | FAIL | FAIL | 40 | `CHOICE_COLLISION_DUPLICATE_TEXT` | `CHOICE_COLLISION_DUPLICATE_TEXT` |
| VERIF-FAULT-GRAM-04 | FAIL | FAIL | 40 | `CHOICE_COLLISION_DUPLICATE_TEXT` | `CHOICE_COLLISION_DUPLICATE_TEXT` |
| VERIF-FAULT-GRAM-05 | FAIL | FAIL | 40 | `CHOICE_COLLISION_DUPLICATE_TEXT` | `CHOICE_COLLISION_DUPLICATE_TEXT` |
| VERIF-FAULT-GRAM-06 | FAIL | FAIL | 40 | `KEY_NOT_IN_OPTIONS` | `KEY_NOT_IN_OPTIONS` |
| VERIF-FAULT-GRAM-07 | FAIL | FAIL | 40 | `KEY_NOT_IN_OPTIONS` | `KEY_NOT_IN_OPTIONS` |
| VERIF-FAULT-GRAM-08 | FAIL | FAIL | 40 | `KEY_NOT_IN_OPTIONS` | `KEY_NOT_IN_OPTIONS` |
| VERIF-FAULT-GRAM-09 | FAIL | FAIL | 40 | `KEY_NOT_IN_OPTIONS` | `KEY_NOT_IN_OPTIONS` |
| VERIF-FAULT-GRAM-10 | FAIL | FAIL | 40 | `KEY_NOT_IN_OPTIONS` | `KEY_NOT_IN_OPTIONS` |
| VERIF-FAULT-GRAM-11 | FAIL | FAIL | 40 | `KEY_NOT_IN_OPTIONS` | `KEY_NOT_IN_OPTIONS` |
| VERIF-FAULT-GRAM-12 | FAIL | FAIL | 40 | `MISSING_KEY` | `MISSING_KEY` |
| VERIF-FAULT-GRAM-13 | FAIL | FAIL | 40 | `MISSING_KEY` | `MISSING_KEY` |
| VERIF-FAULT-GRAM-14 | FAIL | FAIL | 40 | `MISSING_KEY` | `MISSING_KEY` |
| VERIF-FAULT-GRAM-15 | FAIL | FAIL | 40 | `MISSING_KEY` | `MISSING_KEY` |
| VERIF-FAULT-GRAM-16 | FAIL | FAIL | 40 | `MISSING_KEY` | `MISSING_KEY` |
| VERIF-FAULT-GRAM-17 | FAIL | FAIL | 40 | `ITEM_COUNT_MISMATCH` | `ITEM_COUNT_MISMATCH` |
| VERIF-FAULT-GRAM-18 | FAIL | FAIL | 40 | `ITEM_COUNT_MISMATCH` | `ITEM_COUNT_MISMATCH` |
| VERIF-FAULT-GRAM-19 | FAIL | FAIL | 40 | `ITEM_COUNT_MISMATCH` | `ITEM_COUNT_MISMATCH` |
| VERIF-FAULT-GRAM-20 | FAIL | FAIL | 40 | `ITEM_COUNT_MISMATCH` | `ITEM_COUNT_MISMATCH` |
| VERIF-FAULT-GRAM-21 | FAIL | FAIL | 40 | `ITEM_COUNT_MISMATCH` | `ITEM_COUNT_MISMATCH` |
| VERIF-FAULT-GRAM-22 | FAIL | FAIL | 40 | `ITEM_COUNT_MISMATCH` | `ITEM_COUNT_MISMATCH` |
| VERIF-FAULT-GRAM-23 | FAIL | FAIL | 40 | `ITEM_COUNT_MISMATCH` | `ITEM_COUNT_MISMATCH` |
| VERIF-FAULT-GRAM-24 | FAIL | FAIL | 40 | `ITEM_COUNT_MISMATCH` | `ITEM_COUNT_MISMATCH` |
| VERIF-FAULT-GRAM-25 | FAIL | FAIL | 40 | `INSUFFICIENT_EXPLANATION` | `INSUFFICIENT_EXPLANATION` |
| VERIF-FAULT-GRAM-26 | FAIL | FAIL | 40 | `INSUFFICIENT_EXPLANATION` | `INSUFFICIENT_EXPLANATION` |
| VERIF-FAULT-GRAM-27 | FAIL | FAIL | 40 | `INSUFFICIENT_EXPLANATION` | `INSUFFICIENT_EXPLANATION` |
| VERIF-FAULT-GRAM-28 | FAIL | FAIL | 40 | `INSUFFICIENT_EXPLANATION` | `INSUFFICIENT_EXPLANATION` |
| VERIF-FAULT-GRAM-29 | FAIL | FAIL | 40 | `INSUFFICIENT_EXPLANATION` | `INSUFFICIENT_EXPLANATION` |
| VERIF-FAULT-GRAM-30 | FAIL | FAIL | 40 | `INSUFFICIENT_EXPLANATION` | `INSUFFICIENT_EXPLANATION` |
| VERIF-FAULT-GRAM-31 | FAIL | FAIL | 40 | `MISSING_RULE` | `MISSING_RULE` |
| VERIF-FAULT-GRAM-32 | FAIL | FAIL | 40 | `MISSING_RULE` | `MISSING_RULE` |
| VERIF-FAULT-GRAM-33 | FAIL | FAIL | 40 | `MISSING_RULE` | `MISSING_RULE` |
| VERIF-FAULT-GRAM-34 | FAIL | FAIL | 40 | `MISSING_RULE` | `MISSING_RULE` |
| VERIF-FAULT-GRAM-35 | FAIL | FAIL | 40 | `INVALID_OPTIONS_COUNT` | `INVALID_OPTIONS_COUNT` |
| VERIF-FAULT-GRAM-36 | FAIL | FAIL | 40 | `INVALID_OPTIONS_COUNT` | `INVALID_OPTIONS_COUNT` |
| VERIF-FAULT-GRAM-37 | FAIL | FAIL | 40 | `INVALID_OPTIONS_COUNT` | `INVALID_OPTIONS_COUNT` |
| VERIF-FAULT-GRAM-38 | FAIL | FAIL | 40 | `INVALID_ITEM_TYPE` | `INVALID_ITEM_TYPE` |
| VERIF-FAULT-GRAM-39 | FAIL | FAIL | 40 | `INVALID_ITEM_TYPE` | `INVALID_ITEM_TYPE` |
| VERIF-FAULT-GRAM-40 | FAIL | FAIL | 40 | `INVALID_ITEM_TYPE` | `INVALID_ITEM_TYPE` |

</details>

## Tái lập offline

Chạy từ `services/generation-harness`. Mỗi lần chạy Pilot tạo một thư mục mới dưới `benchmarks/runs/`, nơi Git bỏ qua dữ liệu thô. Dùng Run ID in ra để phân tích đúng kịch bản.

```bash
GENERATION_HARNESS_OFFLINE=1 npm run benchmark:rq2:verify
GENERATION_HARNESS_OFFLINE=1 node --import ./test/offline.mjs benchmarks/run-rq2-benchmark.mjs --suite=pilot --domain=all --offline
GENERATION_HARNESS_OFFLINE=1 node --import ./test/offline.mjs benchmarks/run-rq2-benchmark.mjs --suite=pilot --domain=all --offline --simulate-failures
GENERATION_HARNESS_OFFLINE=1 node --import ./test/offline.mjs benchmarks/analyze-rq2-results.mjs --run=RUN_ID
```
