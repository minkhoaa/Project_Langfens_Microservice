# Langfens RQ2 Main live

**Run rq2-all-main-2026-11-18T07-28-27-136Z · openai-codex/gpt-6-luna**

Các đường dẫn `runs/` bên dưới trỏ đến hồ sơ **cục bộ**, không có trong Git. [Biên nhận Main](evidence/RQ2_MAIN_CHECKPOINT.json) giữ định danh run, mẫu số, số đếm và SHA-256 đối chiếu; không đăng log thô hay đề sinh từ run.

Đã lập biên nhận cho **180/180** jobs sau 2 giờ 21 phút 36 giây, tính cả thời gian chuyển sang chạy song song. Chấm mù khớp verdict và điểm ở 179/180 bản ghi. Đối chiếu nhật ký xác nhận các phản hồi đều dùng `openai-codex/gpt-6-luna`.

Tỷ lệ PASS theo bộ chấm trên toàn bộ job đã lên lịch là A 27/60 (45.0%), B 25/60 (41.7%), C 54/60 (90.0%).

Reading chiếm phần lớn chênh lệch. C đạt 24/30, còn A và B đều đạt 0/30. Trong Grammar, C đạt 30/30, A đạt 27/30 và B đạt 25/30. McNemar cho Grammar có p = 0.2500 khi so C với A và p = 0.0625 khi so C với B. Chi phí quy đổi trên mỗi bài PASS là 0.008344 USD ở A, 0.015636 USD ở B và 0.024462 USD ở C.

Main gồm 60 yêu cầu, 30 Reading và 30 Grammar. Mỗi yêu cầu đi qua A (sinh trực tiếp), B (tự rà soát tuần tự) và C (đa tác tử). Runner xác minh 5 khóa SHA-256. Cấu hình dùng 600 giây cho mỗi tiến trình CLI, tối đa 2 vòng tự rà soát của B và trần 50 USD theo telemetry. Với C, hai vòng sửa là chỉ dẫn workflow; số revision trong bảng là snapshot quan sát được.

Sáu job Reading đầu chạy tuần tự. Runner tiếp tục 174 job còn lại với tối đa 3 yêu cầu đồng thời, giữ thứ tự A/B/C trong mỗi yêu cầu. Các phép đo wall time theo từng mức song song nằm trong bảng độ trễ. Số liệu pass và điểm giữ đủ 60 yêu cầu.

Tổng chi phí quy đổi sau khi đối chiếu ID phản hồi là **1.937148 USD**. Báo cáo tính lại telemetry từ nhật ký gốc; lượt gọi hoặc chi phí thay đổi ở 60 job. Runner ghi 2.814865 USD trước khi khử trùng giữa nhật ký phiên và nhật ký sự kiện của subagent. SDK tính cost từ token và catalog. Con số là ước tính sử dụng trên OAuth. Runner kiểm tra ngưỡng trước mỗi job và trước mỗi vòng B, tính cả telemetry quan sát được của job đang chạy. Verdict PASS ở đây đo theo bộ chấm tự động. Độ chính xác sư phạm, kiểm chứng nguồn và độ sẵn sàng xuất bản cần bằng chứng riêng.

Các job có trạng thái khác `SUCCESS` được tính `FAIL` với điểm 0 trong so sánh chính. Runner ghi 170 job `SUCCESS` và 10 job `INVALID_JSON`. Ca chấm lệch duy nhất là `READ-MAIN-14-arm-c` (`BLIND-0135`). Điểm trực tiếp 70 đến từ snapshot `rev-0`, còn `exam.json` cuối bị lỗi JSON nên lượt chấm mù cho điểm 0. Hai lượt đều trả `FAIL`. Báo cáo dùng điểm 0 cho kết quả cuối và giữ snapshot trong lịch sử sửa. Điểm trung bình của C theo quy tắc này là 94.2 thay vì 95.3 trong tổng hợp gốc. [Biên nhận của READ-MAIN-14-arm-c](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-14-arm-c/execution-receipt.json) · [Snapshot rev-0](runs/rq2-all-main-live-lO1pTFax/revisions/READ-MAIN-14-arm-c/rev-0.eval.json)

[Cấu hình](runs/rq2-all-main-live-lO1pTFax/experiment-config.json) · [Manifest](runs/rq2-all-main-live-lO1pTFax/manifest.json) · [Kết quả gốc](runs/rq2-all-main-live-lO1pTFax/paired-results.json) · [Thống kê gốc](runs/rq2-all-main-live-lO1pTFax/analysis-summary.json) · [CSV theo nhánh](runs/rq2-all-main-live-lO1pTFax/arm-summary.csv) · [CSV bắt cặp](runs/rq2-all-main-live-lO1pTFax/paired-triads.csv) · [Đánh giá mù](runs/rq2-all-main-live-lO1pTFax/blind-eval/blind-results.json) · [Log launcher](runs/rq2-all-main-live-lO1pTFax/launcher.log)

## Biểu đồ

### Tỷ lệ PASS và điểm rubric trung bình

```text
A  ███████████                45.0% PASS
B  ██████████                 41.7% PASS
C  ███████████████████████    90.0% PASS

A  ████████████               47.0/100 điểm
B  ███████████                42.5/100 điểm
C  ████████████████████████   94.2/100 điểm
```

### Chi phí quy đổi trên mỗi job

```text
A  ████                       0.003755 USD/job
B  ███████                    0.006515 USD/job
C  █████████████████████████  0.022016 USD/job
```

## Kết quả theo miền

| Miền | Nhánh | PASS/N | FAIL | Timeout | Crash | Thiếu | Vượt trần | Điểm TB ± SD | PASS rev-0 | Δ điểm sửa TB | Sửa đạt PASS | USD/job | USD/PASS |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Tất cả | A | 27/60 | 33 | 0 | 0 | 2 | 0 | 47.0 ± 48.9 | 45.0% | 0.0 | 0 | 0.003755 | 0.008344 |
| Tất cả | B | 25/60 | 35 | 0 | 0 | 7 | 0 | 42.5 ± 49.1 | 41.7% | 0.3 | 0 | 0.006515 | 0.015636 |
| Tất cả | C | 54/60 | 6 | 0 | 0 | 1 | 0 | 94.2 ± 20.3 | 50.0% | 17.8 | 24 | 0.022016 | 0.024462 |
| Reading | A | 0/30 | 30 | 0 | 0 | 1 | 0 | 1.3 ± 3.5 | 0.0% | 0.0 | 0 | 0.005657 | — |
| Reading | B | 0/30 | 30 | 0 | 0 | 2 | 0 | 1.7 ± 3.8 | 0.0% | 0.7 | 0 | 0.009940 | — |
| Reading | C | 24/30 | 6 | 0 | 0 | 1 | 0 | 88.3 ± 27.7 | 0.0% | 35.7 | 24 | 0.034892 | 0.043615 |
| Grammar | A | 27/30 | 3 | 0 | 0 | 1 | 0 | 92.7 ± 23.2 | 90.0% | 0.0 | 0 | 0.001853 | 0.002059 |
| Grammar | B | 25/30 | 5 | 0 | 0 | 5 | 0 | 83.3 ± 37.9 | 83.3% | 0.0 | 0 | 0.003091 | 0.003709 |
| Grammar | C | 30/30 | 0 | 0 | 0 | 0 | 0 | 100.0 ± 0.0 | 100.0% | 0.0 | 0 | 0.009139 | 0.009139 |

### Rubric và tài nguyên

| Miền | Nhánh | Correctness | Clarity | Answerability | Grounding | Ambiguity | Tokens/job | Lượt gọi/job | Retry/job |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Tất cả | A | 50.0 | 96.6 | 95.0 | 96.7 | 95.3 | 54826.7 | 6.37 | 0.02 |
| Tất cả | B | 43.8 | 88.3 | 88.3 | 88.3 | 88.3 | 97795.4 | 10.83 | 0.02 |
| Tất cả | C | 94.3 | 98.1 | 98.3 | 98.1 | 98.3 | 608107.5 | 41.77 | 0.02 |
| Reading | A | 3.3 | 96.5 | 93.3 | 96.7 | 96.0 | 93060.8 | 8.20 | 0.00 |
| Reading | B | 4.2 | 93.3 | 93.3 | 93.3 | 93.3 | 167867.1 | 13.50 | 0.00 |
| Reading | C | 88.5 | 96.2 | 96.7 | 96.2 | 96.7 | 1084253.2 | 54.53 | 0.00 |
| Grammar | A | 96.7 | 96.7 | 96.7 | 96.7 | 94.7 | 16592.6 | 4.53 | 0.03 |
| Grammar | B | 83.3 | 83.3 | 83.3 | 83.3 | 83.3 | 27723.7 | 8.17 | 0.03 |
| Grammar | C | 100.0 | 100.0 | 100.0 | 100.0 | 100.0 | 131961.8 | 29.00 | 0.03 |

### Độ trễ theo mức song song

Wall time tính theo giây từ lúc job bắt đầu. Mẫu gồm các job đã thực thi, kể cả lỗi và timeout. Giai đoạn đầu chỉ có hai mẫu cho mỗi nhánh Reading.

| Song song tối đa | Miền | Nhánh | N | TB | p50 | p95 | p99 | Max |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 1 | reading | A | 2 | 97.8 | 97.8 | 98.4 | 98.4 | 98.4 |
| 1 | reading | B | 2 | 99.0 | 99.0 | 121.0 | 123.0 | 123.5 |
| 1 | reading | C | 2 | 257.9 | 257.9 | 265.9 | 266.6 | 266.8 |
| 3 | reading | A | 28 | 98.5 | 98.3 | 118.5 | 122.2 | 123.4 |
| 3 | reading | B | 28 | 130.4 | 136.8 | 175.2 | 181.1 | 182.2 |
| 3 | reading | C | 28 | 252.9 | 252.7 | 354.6 | 361.1 | 361.3 |
| 3 | grammar | A | 30 | 46.2 | 41.4 | 68.4 | 112.0 | 129.1 |
| 3 | grammar | B | 30 | 72.8 | 74.0 | 107.3 | 141.2 | 154.2 |
| 3 | grammar | C | 30 | 162.3 | 165.2 | 260.0 | 272.1 | 276.8 |

## Thống kê bắt cặp

McNemar dùng nhị thức hai phía khi có dưới 25 cặp bất đồng và xấp xỉ χ² hiệu chỉnh Edwards khi có từ 25 cặp. Bảng hiển thị p theo từng phép so sánh riêng lẻ. Khoảng tin cậy 95% bootstrap dùng 10.000 mẫu bắt cặp và seed 20261118. Dấu — ở cột d_z biểu thị SD của chênh lệch bằng 0.

| Miền | N | Cặp | Δ PASS (điểm %) | n+ / n− | McNemar p | Δ điểm | KTC t 95% | KTC bootstrap 95% | d_z |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Tất cả | 60 | C−A | 45.0 | 27 / 0 | 5.633e-7 | 47.2 | [34.91, 59.43] | [35.17, 59.50] | 0.993 |
| Tất cả | 60 | C−B | 48.3 | 29 / 0 | 2.002e-7 | 51.7 | [39.15, 64.18] | [39.83, 64.00] | 1.066 |
| Tất cả | 60 | B−A | -3.3 | 3 / 5 | 0.7266 | -4.5 | [-13.19, 4.19] | [-13.17, 3.67] | -0.134 |
| Reading | 30 | C−A | 80.0 | 24 / 0 | 1.192e-7 | 87.0 | [76.66, 97.34] | [76.33, 95.33] | 3.142 |
| Reading | 30 | C−B | 80.0 | 24 / 0 | 1.192e-7 | 86.7 | [76.05, 97.29] | [75.33, 95.33] | 3.047 |
| Reading | 30 | B−A | 0.0 | 0 / 0 | 1.000 | 0.3 | [-1.74, 2.41] | [-1.67, 2.33] | 0.060 |
| Grammar | 30 | C−A | 10.0 | 3 / 0 | 0.2500 | 7.3 | [-1.32, 15.99] | [0.00, 16.67] | 0.316 |
| Grammar | 30 | C−B | 16.7 | 5 / 0 | 0.06250 | 16.7 | [2.51, 30.82] | [3.33, 30.00] | 0.440 |
| Grammar | 30 | B−A | -6.7 | 3 / 5 | 0.7266 | -9.3 | [-26.95, 8.29] | [-26.67, 6.67] | -0.198 |

## Dữ liệu từng job

Các cột điểm và verdict áp dụng quy tắc trạng thái nêu trên. Token đã đối chiếu theo thứ tự input / output / cache đọc / cache ghi / tổng. Liên kết trên mỗi hàng mở biên nhận gốc.

| Yêu cầu | Nhánh | Song song tối đa | Trạng thái | Verdict | Điểm | Wall s | Tokens | USD ước tính | Lượt gọi | Retry | Subagent | Revision | Mã lỗi |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| [READ-MAIN-01](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-01-arm-a/execution-receipt.json) | A | 1 | SUCCESS | FAIL | 0 | 97.165 | 35630 / 4467 / 52096 / 0 / 92193 | 0.006317 | 7 | 0 | 0 | 1 | FIELD_UNKNOWN, BLANK_MARKER_KEY_MISMATCH, WORD_LIMIT_MISSING |
| [READ-MAIN-01](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-01-arm-b/execution-receipt.json) | B | 1 | SUCCESS | FAIL | 0 | 123.497 | 84304 / 5168 / 94592 / 0 / 184064 | 0.011960 | 16 | 0 | 0 | 3 | FIELD_UNKNOWN, WORD_LIMIT_MISSING |
| [READ-MAIN-01](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-01-arm-c/execution-receipt.json) | C | 1 | SUCCESS | FAIL | 70 | 266.784 | 184041 / 9157 / 1001856 / 0 / 1195054 | 0.033001 | 49 | 0 | 3 | 1 | QUESTION_COUNT_MISMATCH |
| [READ-MAIN-02](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-02-arm-a/execution-receipt.json) | A | 1 | SUCCESS | FAIL | 0 | 98.437 | 36814 / 4485 / 93568 / 0 / 134867 | 0.006860 | 10 | 0 | 0 | 1 | FIELD_UNKNOWN, BLANK_MARKER_KEY_MISMATCH, WORD_LIMIT_MISSING, COMPLETION_SYNTAX_DUPLICATE |
| [READ-MAIN-02](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-02-arm-b/execution-receipt.json) | B | 1 | INVALID_JSON | FAIL | 0 | 74.407 | 19758 / 3581 / 15488 / 0 / 38827 | 0.003921 | 4 | 0 | 0 | 1 | INVALID_JSON |
| [READ-MAIN-02](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-02-arm-c/execution-receipt.json) | C | 1 | SUCCESS | PASS | 100 | 249.104 | 221460 / 9683 / 1031424 / 0 / 1262567 | 0.037302 | 62 | 0 | 3 | 3 | — |
| [READ-MAIN-03](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-03-arm-a/execution-receipt.json) | A | 3 | SUCCESS | FAIL | 0 | 112.807 | 33657 / 4923 / 73600 / 0 / 112180 | 0.006563 | 10 | 0 | 0 | 1 | FIELD_UNKNOWN, BLANK_MARKER_KEY_MISMATCH |
| [READ-MAIN-03](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-03-arm-b/execution-receipt.json) | B | 3 | SUCCESS | FAIL | 0 | 139.853 | 53800 / 6100 / 81408 / 0 / 141308 | 0.009244 | 15 | 0 | 0 | 3 | FIELD_UNKNOWN, WORD_LIMIT_MISSING |
| [READ-MAIN-03](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-03-arm-c/execution-receipt.json) | C | 3 | SUCCESS | PASS | 100 | 258.895 | 254987 / 11275 / 944256 / 0 / 1210518 | 0.040579 | 59 | 0 | 3 | 2 | — |
| [READ-MAIN-04](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-04-arm-a/execution-receipt.json) | A | 3 | SUCCESS | FAIL | 10 | 88.210 | 20803 / 4153 / 48384 / 0 / 73340 | 0.004641 | 6 | 0 | 0 | 1 | FIELD_UNKNOWN |
| [READ-MAIN-04](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-04-arm-b/execution-receipt.json) | B | 3 | SUCCESS | FAIL | 0 | 151.617 | 56715 / 6448 / 109056 / 0 / 172219 | 0.009986 | 15 | 0 | 0 | 3 | FIELD_UNKNOWN, WORD_LIMIT_MISSING |
| [READ-MAIN-04](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-04-arm-c/execution-receipt.json) | C | 3 | SUCCESS | PASS | 100 | 238.033 | 236520 / 11838 / 909696 / 0 / 1158054 | 0.038668 | 65 | 0 | 3 | 3 | — |
| [READ-MAIN-05](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-05-arm-a/execution-receipt.json) | A | 3 | SUCCESS | FAIL | 10 | 95.830 | 29456 / 4530 / 39936 / 0 / 73922 | 0.005610 | 8 | 0 | 0 | 1 | FIELD_UNKNOWN |
| [READ-MAIN-05](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-05-arm-b/execution-receipt.json) | B | 3 | SUCCESS | FAIL | 0 | 147.760 | 68484 / 6556 / 134016 / 0 / 209056 | 0.011467 | 15 | 0 | 0 | 3 | FIELD_UNKNOWN |
| [READ-MAIN-05](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-05-arm-c/execution-receipt.json) | C | 3 | SUCCESS | FAIL | 70 | 142.922 | 73652 / 5041 / 349824 / 0 / 428517 | 0.013384 | 27 | 0 | 2 | 3 | QUESTION_COUNT_MISMATCH |
| [READ-MAIN-06](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-06-arm-a/execution-receipt.json) | A | 3 | SUCCESS | FAIL | 10 | 102.071 | 22682 / 4745 / 47488 / 0 / 74915 | 0.005116 | 6 | 0 | 0 | 1 | FIELD_UNKNOWN |
| [READ-MAIN-06](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-06-arm-b/execution-receipt.json) | B | 3 | SUCCESS | FAIL | 0 | 111.597 | 54186 / 4863 / 69888 / 0 / 128937 | 0.008549 | 12 | 0 | 0 | 2 | FIELD_UNKNOWN, WORD_LIMIT_MISSING |
| [READ-MAIN-06](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-06-arm-c/execution-receipt.json) | C | 3 | SUCCESS | PASS | 100 | 247.546 | 278202 / 9994 / 1104512 / 0 / 1392708 | 0.043862 | 63 | 0 | 3 | 2 | — |
| [READ-MAIN-07](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-07-arm-a/execution-receipt.json) | A | 3 | SUCCESS | FAIL | 0 | 99.685 | 29752 / 4363 / 34048 / 0 / 68163 | 0.005497 | 8 | 0 | 0 | 1 | FIELD_UNKNOWN, BLANK_MARKER_DUPLICATE, BLANK_MARKER_KEY_MISMATCH, WORD_LIMIT_MISSING |
| [READ-MAIN-07](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-07-arm-b/execution-receipt.json) | B | 3 | SUCCESS | FAIL | 0 | 178.291 | 79536 / 7636 / 142720 / 0 / 229892 | 0.013199 | 16 | 0 | 0 | 3 | FIELD_UNKNOWN, BLANK_MARKER_KEY_MISMATCH |
| [READ-MAIN-07](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-07-arm-c/execution-receipt.json) | C | 3 | SUCCESS | PASS | 100 | 343.463 | 222429 / 16259 / 1062144 / 0 / 1300832 | 0.040994 | 63 | 0 | 3 | 3 | — |
| [READ-MAIN-08](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-08-arm-a/execution-receipt.json) | A | 3 | SUCCESS | FAIL | 0 | 98.752 | 21735 / 4273 / 36352 / 0 / 62360 | 0.004674 | 8 | 0 | 0 | 1 | FIELD_UNKNOWN, BLANK_MARKER_KEY_MISMATCH, WORD_LIMIT_MISSING |
| [READ-MAIN-08](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-08-arm-b/execution-receipt.json) | B | 3 | INVALID_JSON | FAIL | 0 | 69.787 | 19991 / 3513 / 15744 / 0 / 39248 | 0.003913 | 4 | 0 | 0 | 1 | INVALID_JSON |
| [READ-MAIN-08](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-08-arm-c/execution-receipt.json) | C | 3 | SUCCESS | PASS | 100 | 207.285 | 163146 / 9431 / 629120 / 0 / 801697 | 0.027321 | 45 | 0 | 3 | 2 | — |
| [READ-MAIN-09](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-09-arm-a/execution-receipt.json) | A | 3 | SUCCESS | FAIL | 0 | 81.368 | 23710 / 3679 / 37760 / 0 / 65149 | 0.004588 | 8 | 0 | 0 | 1 | FIELD_UNKNOWN, WORD_LIMIT_MISSING |
| [READ-MAIN-09](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-09-arm-b/execution-receipt.json) | B | 3 | SUCCESS | FAIL | 0 | 169.387 | 86894 / 6485 / 89344 / 0 / 182723 | 0.012825 | 17 | 0 | 0 | 3 | FIELD_UNKNOWN, WORD_LIMIT_MISSING |
| [READ-MAIN-09](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-09-arm-c/execution-receipt.json) | C | 3 | SUCCESS | PASS | 100 | 259.147 | 208862 / 12975 / 983808 / 0 / 1205645 | 0.037212 | 58 | 0 | 5 | 2 | — |
| [READ-MAIN-10](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-10-arm-a/execution-receipt.json) | A | 3 | SUCCESS | FAIL | 0 | 107.156 | 33345 / 4867 / 40576 / 0 / 78788 | 0.006174 | 9 | 0 | 0 | 1 | FIELD_UNKNOWN, BLANK_MARKER_KEY_MISMATCH |
| [READ-MAIN-10](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-10-arm-b/execution-receipt.json) | B | 3 | SUCCESS | FAIL | 10 | 182.207 | 77375 / 7579 / 194944 / 0 / 279898 | 0.013476 | 18 | 0 | 0 | 3 | FIELD_UNKNOWN |
| [READ-MAIN-10](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-10-arm-c/execution-receipt.json) | C | 3 | SUCCESS | FAIL | 0 | 115.937 | 108936 / 3206 / 273280 / 0 / 385422 | 0.015229 | 23 | 0 | 2 | 2 | FIELD_REQUIRED, ARRAY_REQUIRED, EMPTY_SECTIONS, QUESTION_COUNT_MISMATCH, PASSAGE_TOO_SHORT |
| [READ-MAIN-11](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-11-arm-a/execution-receipt.json) | A | 3 | SUCCESS | FAIL | 0 | 106.538 | 20515 / 4468 / 71168 / 0 / 96151 | 0.004997 | 10 | 0 | 0 | 1 | FIELD_UNKNOWN, BLANK_MARKER_DUPLICATE, BLANK_MARKER_KEY_MISMATCH, WORD_LIMIT_MISSING |
| [READ-MAIN-11](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-11-arm-b/execution-receipt.json) | B | 3 | SUCCESS | FAIL | 10 | 94.119 | 58701 / 3577 / 106624 / 0 / 168902 | 0.008725 | 14 | 0 | 0 | 2 | FIELD_UNKNOWN |
| [READ-MAIN-11](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-11-arm-c/execution-receipt.json) | C | 3 | SUCCESS | PASS | 100 | 287.236 | 269367 / 14744 / 1158016 / 0 / 1442127 | 0.045889 | 65 | 0 | 5 | 4 | — |
| [READ-MAIN-12](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-12-arm-a/execution-receipt.json) | A | 3 | SUCCESS | FAIL | 0 | 108.825 | 48610 / 5036 / 44416 / 0 / 98062 | 0.007823 | 10 | 0 | 0 | 1 | FIELD_UNKNOWN, WORD_LIMIT_MISSING |
| [READ-MAIN-12](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-12-arm-b/execution-receipt.json) | B | 3 | SUCCESS | FAIL | 0 | 157.818 | 81172 / 5813 / 129920 / 0 / 216905 | 0.012323 | 21 | 0 | 0 | 3 | FIELD_UNKNOWN, WORD_LIMIT_MISSING |
| [READ-MAIN-12](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-12-arm-c/execution-receipt.json) | C | 3 | SUCCESS | PASS | 100 | 259.091 | 221385 / 11381 / 840704 / 0 / 1073470 | 0.036236 | 58 | 0 | 3 | 2 | — |
| [READ-MAIN-13](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-13-arm-a/execution-receipt.json) | A | 3 | SUCCESS | FAIL | 0 | 80.993 | 54296 / 2894 / 127744 / 0 / 184934 | 0.008154 | 17 | 0 | 0 | 1 | FIELD_UNKNOWN, SCHEMA_MIN_LENGTH, SCHEMA_PATTERN, SCHEMA_UNEVALUATED_PROPERTIES, WORD_LIMIT_MISSING, MEMBERSHIP_INVALID |
| [READ-MAIN-13](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-13-arm-b/execution-receipt.json) | B | 3 | SUCCESS | FAIL | 0 | 163.326 | 62062 / 7104 / 128640 / 0 / 197806 | 0.011045 | 14 | 0 | 0 | 3 | FIELD_UNKNOWN |
| [READ-MAIN-13](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-13-arm-c/execution-receipt.json) | C | 3 | SUCCESS | FAIL | 40 | 193.679 | 159095 / 6955 / 556544 / 0 / 722594 | 0.024952 | 28 | 0 | 2 | 2 | EXAM_QUESTION_COUNT, QUESTION_COUNT_MISMATCH |
| [READ-MAIN-14](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-14-arm-a/execution-receipt.json) | A | 3 | SUCCESS | FAIL | 0 | 119.116 | 24645 / 3984 / 101888 / 0 / 130517 | 0.005475 | 9 | 0 | 0 | 1 | FIELD_UNKNOWN, WORD_LIMIT_MISSING |
| [READ-MAIN-14](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-14-arm-b/execution-receipt.json) | B | 3 | SUCCESS | FAIL | 0 | 125.575 | 51213 / 5784 / 71168 / 0 / 128165 | 0.008725 | 11 | 0 | 0 | 2 | FIELD_UNKNOWN |
| [READ-MAIN-14](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-14-arm-c/execution-receipt.json) | C | 3 | INVALID_JSON | FAIL | 0 | 361.333 | 156321 / 12658 / 1024896 / 0 / 1193875 | 0.032210 | 53 | 0 | 3 | 1 | QUESTION_COUNT_MISMATCH |
| [READ-MAIN-15](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-15-arm-a/execution-receipt.json) | A | 3 | SUCCESS | FAIL | 0 | 88.823 | 21241 / 4290 / 66560 / 0 / 92091 | 0.004935 | 6 | 0 | 0 | 1 | FIELD_UNKNOWN, WORD_LIMIT_MISSING |
| [READ-MAIN-15](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-15-arm-b/execution-receipt.json) | B | 3 | SUCCESS | FAIL | 0 | 126.551 | 67592 / 4916 / 112000 / 0 / 184508 | 0.010337 | 18 | 0 | 0 | 3 | FIELD_UNKNOWN, WORD_LIMIT_MISSING |
| [READ-MAIN-15](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-15-arm-c/execution-receipt.json) | C | 3 | SUCCESS | PASS | 100 | 252.647 | 170996 / 12106 / 1126400 / 0 / 1309502 | 0.034417 | 59 | 0 | 4 | 3 | — |
| [READ-MAIN-16](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-16-arm-a/execution-receipt.json) | A | 3 | SUCCESS | FAIL | 0 | 123.407 | 45565 / 5532 / 120448 / 0 / 171545 | 0.008527 | 13 | 0 | 0 | 1 | FIELD_UNKNOWN, WORD_LIMIT_MISSING |
| [READ-MAIN-16](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-16-arm-b/execution-receipt.json) | B | 3 | SUCCESS | FAIL | 0 | 100.490 | 39316 / 4745 / 52736 / 0 / 96797 | 0.006831 | 8 | 0 | 0 | 2 | FIELD_UNKNOWN, BLANK_MARKER_KEY_MISMATCH, WORD_LIMIT_MISSING |
| [READ-MAIN-16](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-16-arm-c/execution-receipt.json) | C | 3 | SUCCESS | PASS | 100 | 318.391 | 251208 / 16285 / 911360 / 0 / 1178853 | 0.042377 | 77 | 0 | 5 | 2 | — |
| [READ-MAIN-17](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-17-arm-a/execution-receipt.json) | A | 3 | SUCCESS | FAIL | 0 | 112.731 | 18301 / 5132 / 75648 / 0 / 99081 | 0.005153 | 10 | 0 | 0 | 1 | FIELD_UNKNOWN, SCHEMA_ENUM, SCHEMA_CONTAINS, BLANK_MARKER_KEY_MISMATCH |
| [READ-MAIN-17](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-17-arm-b/execution-receipt.json) | B | 3 | SUCCESS | FAIL | 0 | 135.364 | 79427 / 5490 / 167552 / 0 / 252469 | 0.012363 | 17 | 0 | 0 | 3 | FIELD_UNKNOWN, WORD_LIMIT_MISSING |
| [READ-MAIN-17](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-17-arm-c/execution-receipt.json) | C | 3 | SUCCESS | PASS | 100 | 175.250 | 131083 / 5929 / 794368 / 0 / 931380 | 0.024016 | 39 | 0 | 4 | 3 | — |
| [READ-MAIN-18](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-18-arm-a/execution-receipt.json) | A | 3 | SUCCESS | FAIL | 0 | 116.063 | 30249 / 4921 / 68352 / 0 / 103522 | 0.006169 | 10 | 0 | 0 | 1 | FIELD_UNKNOWN, WORD_LIMIT_MISSING |
| [READ-MAIN-18](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-18-arm-b/execution-receipt.json) | B | 3 | SUCCESS | FAIL | 0 | 120.870 | 57347 / 4967 / 79872 / 0 / 142186 | 0.009017 | 11 | 0 | 0 | 3 | FIELD_UNKNOWN, WORD_LIMIT_MISSING |
| [READ-MAIN-18](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-18-arm-c/execution-receipt.json) | C | 3 | SUCCESS | PASS | 100 | 215.938 | 236449 / 10185 / 635392 / 0 / 882026 | 0.035091 | 51 | 0 | 3 | 2 | — |
| [READ-MAIN-19](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-19-arm-a/execution-receipt.json) | A | 3 | SUCCESS | FAIL | 0 | 98.278 | 22863 / 4536 / 85120 / 0 / 112519 | 0.005406 | 8 | 0 | 0 | 1 | FIELD_UNKNOWN, WORD_LIMIT_MISSING |
| [READ-MAIN-19](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-19-arm-b/execution-receipt.json) | B | 3 | SUCCESS | FAIL | 0 | 142.749 | 86799 / 6111 / 141184 / 0 / 234094 | 0.013147 | 19 | 0 | 0 | 3 | FIELD_UNKNOWN, WORD_LIMIT_MISSING |
| [READ-MAIN-19](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-19-arm-c/execution-receipt.json) | C | 3 | SUCCESS | PASS | 100 | 252.751 | 212723 / 11060 / 945152 / 0 / 1168935 | 0.036254 | 61 | 0 | 3 | 2 | — |
| [READ-MAIN-20](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-20-arm-a/execution-receipt.json) | A | 3 | SUCCESS | FAIL | 0 | 90.607 | 13094 / 4145 / 22528 / 0 / 39767 | 0.003607 | 6 | 0 | 0 | 1 | FIELD_UNKNOWN, WORD_LIMIT_MISSING |
| [READ-MAIN-20](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-20-arm-b/execution-receipt.json) | B | 3 | SUCCESS | FAIL | 0 | 100.954 | 40151 / 4343 / 47488 / 0 / 91982 | 0.006661 | 8 | 0 | 0 | 2 | FIELD_UNKNOWN, WORD_LIMIT_MISSING |
| [READ-MAIN-20](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-20-arm-c/execution-receipt.json) | C | 3 | SUCCESS | PASS | 100 | 304.403 | 326537 / 12254 / 1049216 / 0 / 1388007 | 0.049273 | 66 | 0 | 4 | 2 | — |
| [READ-MAIN-21](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-21-arm-a/execution-receipt.json) | A | 3 | INVALID_JSON | FAIL | 0 | 78.322 | 20489 / 3719 / 44800 / 0 / 69008 | 0.004356 | 6 | 0 | 0 | 1 | INVALID_JSON |
| [READ-MAIN-21](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-21-arm-b/execution-receipt.json) | B | 3 | SUCCESS | FAIL | 0 | 110.632 | 74925 / 4742 / 35584 / 0 / 115251 | 0.010219 | 9 | 0 | 0 | 2 | FIELD_UNKNOWN, WORD_LIMIT_MISSING |
| [READ-MAIN-21](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-21-arm-c/execution-receipt.json) | C | 3 | SUCCESS | PASS | 100 | 259.519 | 240241 / 12265 / 852352 / 0 / 1104858 | 0.038680 | 54 | 0 | 3 | 3 | — |
| [READ-MAIN-22](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-22-arm-a/execution-receipt.json) | A | 3 | SUCCESS | FAIL | 0 | 78.093 | 35375 / 3832 / 2048 / 0 / 41255 | 0.005474 | 4 | 0 | 0 | 1 | FIELD_UNKNOWN, WORD_LIMIT_MISSING |
| [READ-MAIN-22](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-22-arm-b/execution-receipt.json) | B | 3 | SUCCESS | FAIL | 10 | 116.045 | 64342 / 5137 / 26496 / 0 / 95975 | 0.009268 | 10 | 0 | 0 | 2 | FIELD_UNKNOWN |
| [READ-MAIN-22](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-22-arm-c/execution-receipt.json) | C | 3 | SUCCESS | PASS | 100 | 284.204 | 205348 / 13818 / 855552 / 0 / 1074718 | 0.035999 | 60 | 0 | 3 | 3 | — |
| [READ-MAIN-23](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-23-arm-a/execution-receipt.json) | A | 3 | SUCCESS | FAIL | 10 | 88.973 | 23147 / 4413 / 14976 / 0 / 42536 | 0.004671 | 4 | 0 | 0 | 1 | FIELD_UNKNOWN |
| [READ-MAIN-23](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-23-arm-b/execution-receipt.json) | B | 3 | SUCCESS | FAIL | 0 | 151.377 | 45431 / 7214 / 81920 / 0 / 134565 | 0.008969 | 12 | 0 | 0 | 2 | FIELD_UNKNOWN, WORD_LIMIT_MISSING |
| [READ-MAIN-23](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-23-arm-c/execution-receipt.json) | C | 3 | SUCCESS | PASS | 100 | 207.980 | 203918 / 9681 / 664320 / 0 / 877919 | 0.031875 | 46 | 0 | 3 | 2 | — |
| [READ-MAIN-24](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-24-arm-a/execution-receipt.json) | A | 3 | SUCCESS | FAIL | 0 | 117.235 | 28814 / 5111 / 110720 / 0 / 144645 | 0.006544 | 9 | 0 | 0 | 1 | FIELD_UNKNOWN, WORD_LIMIT_MISSING, SCHEMA_REQUIRED, SCHEMA_UNEVALUATED_PROPERTIES, QUESTION_INDEX_COVERAGE |
| [READ-MAIN-24](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-24-arm-b/execution-receipt.json) | B | 3 | SUCCESS | FAIL | 0 | 160.772 | 64280 / 7126 / 167552 / 0 / 238958 | 0.011667 | 15 | 0 | 0 | 2 | FIELD_UNKNOWN, WORD_LIMIT_MISSING |
| [READ-MAIN-24](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-24-arm-c/execution-receipt.json) | C | 3 | SUCCESS | PASS | 100 | 321.399 | 306834 / 14947 / 971008 / 0 / 1292789 | 0.047867 | 60 | 0 | 3 | 2 | — |
| [READ-MAIN-25](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-25-arm-a/execution-receipt.json) | A | 3 | SUCCESS | FAIL | 0 | 101.508 | 20903 / 4318 / 62080 / 0 / 87301 | 0.004870 | 6 | 0 | 0 | 1 | FIELD_UNKNOWN, WORD_LIMIT_EXCEEDED |
| [READ-MAIN-25](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-25-arm-b/execution-receipt.json) | B | 3 | SUCCESS | FAIL | 10 | 61.259 | 59023 / 1360 / 126592 / 0 / 186975 | 0.007848 | 14 | 0 | 0 | 3 | FIELD_UNKNOWN |
| [READ-MAIN-25](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-25-arm-c/execution-receipt.json) | C | 3 | SUCCESS | PASS | 100 | 244.570 | 193458 / 10052 / 953088 / 0 / 1156598 | 0.033903 | 61 | 0 | 4 | 2 | — |
| [READ-MAIN-26](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-26-arm-a/execution-receipt.json) | A | 3 | SUCCESS | FAIL | 0 | 90.423 | 19126 / 4347 / 50688 / 0 / 74161 | 0.004593 | 6 | 0 | 0 | 1 | FIELD_UNKNOWN, WORD_LIMIT_MISSING |
| [READ-MAIN-26](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-26-arm-b/execution-receipt.json) | B | 3 | SUCCESS | FAIL | 0 | 143.190 | 98005 / 5933 / 149248 / 0 / 253186 | 0.014259 | 19 | 0 | 0 | 3 | FIELD_UNKNOWN, WORD_LIMIT_MISSING |
| [READ-MAIN-26](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-26-arm-c/execution-receipt.json) | C | 3 | SUCCESS | PASS | 100 | 231.644 | 198895 / 10807 / 910976 / 0 / 1120678 | 0.034403 | 57 | 0 | 3 | 3 | — |
| [READ-MAIN-27](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-27-arm-a/execution-receipt.json) | A | 3 | SUCCESS | FAIL | 0 | 98.407 | 22118 / 4614 / 48384 / 0 / 75116 | 0.005003 | 8 | 0 | 0 | 1 | FIELD_UNKNOWN |
| [READ-MAIN-27](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-27-arm-b/execution-receipt.json) | B | 3 | SUCCESS | FAIL | 0 | 138.279 | 62357 / 6048 / 157184 / 0 / 225589 | 0.010832 | 16 | 0 | 0 | 3 | FIELD_UNKNOWN |
| [READ-MAIN-27](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-27-arm-c/execution-receipt.json) | C | 3 | SUCCESS | FAIL | 70 | 226.891 | 115836 / 7018 / 564480 / 0 / 687334 | 0.020737 | 40 | 0 | 3 | 1 | QUESTION_COUNT_MISMATCH |
| [READ-MAIN-28](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-28-arm-a/execution-receipt.json) | A | 3 | SUCCESS | FAIL | 0 | 97.976 | 33651 / 3984 / 46464 / 0 / 84099 | 0.005822 | 8 | 0 | 0 | 1 | FIELD_UNKNOWN, WORD_LIMIT_MISSING |
| [READ-MAIN-28](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-28-arm-b/execution-receipt.json) | B | 3 | SUCCESS | FAIL | 0 | 140.056 | 79937 / 5812 / 144256 / 0 / 230005 | 0.012342 | 16 | 0 | 0 | 3 | FIELD_UNKNOWN |
| [READ-MAIN-28](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-28-arm-c/execution-receipt.json) | C | 3 | SUCCESS | PASS | 100 | 275.708 | 210771 / 11044 / 995072 / 0 / 1216887 | 0.036550 | 67 | 0 | 4 | 2 | — |
| [READ-MAIN-29](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-29-arm-a/execution-receipt.json) | A | 3 | SUCCESS | FAIL | 0 | 79.993 | 25933 / 3718 / 73728 / 0 / 103379 | 0.005190 | 7 | 0 | 0 | 1 | FIELD_UNKNOWN, WORD_LIMIT_MISSING |
| [READ-MAIN-29](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-29-arm-b/execution-receipt.json) | B | 3 | SUCCESS | FAIL | 10 | 123.305 | 58741 / 5266 / 95232 / 0 / 159239 | 0.009459 | 12 | 0 | 0 | 2 | FIELD_UNKNOWN |
| [READ-MAIN-29](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-29-arm-c/execution-receipt.json) | C | 3 | SUCCESS | PASS | 100 | 360.583 | 254968 / 13802 / 1030272 / 0 / 1299042 | 0.042701 | 64 | 0 | 4 | 3 | — |
| [READ-MAIN-30](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-30-arm-a/execution-receipt.json) | A | 3 | SUCCESS | FAIL | 0 | 94.802 | 42978 / 4016 / 59264 / 0 / 106258 | 0.006898 | 9 | 0 | 0 | 1 | FIELD_UNKNOWN, WORD_LIMIT_MISSING |
| [READ-MAIN-30](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-30-arm-b/execution-receipt.json) | B | 3 | SUCCESS | FAIL | 0 | 88.187 | 32098 / 3995 / 40192 / 0 / 76285 | 0.005609 | 9 | 0 | 0 | 2 | FIELD_UNKNOWN, WORD_LIMIT_MISSING, COMPLETION_SYNTAX_DUPLICATE |
| [READ-MAIN-30](runs/rq2-all-main-live-lO1pTFax/jobs/READ-MAIN-30-arm-c/execution-receipt.json) | C | 3 | SUCCESS | PASS | 100 | 235.427 | 216148 / 11593 / 837248 / 0 / 1064989 | 0.035784 | 56 | 0 | 3 | 2 | — |
| [GRAM-MAIN-01](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-01-arm-a/execution-receipt.json) | A | 3 | SUCCESS | PASS | 100 | 36.535 | 3994 / 1554 / 3200 / 0 / 8748 | 0.001208 | 3 | 0 | 0 | 1 | — |
| [GRAM-MAIN-01](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-01-arm-b/execution-receipt.json) | B | 3 | SUCCESS | PASS | 100 | 60.231 | 17101 / 2234 / 3072 / 0 / 22407 | 0.002858 | 8 | 0 | 0 | 3 | — |
| [GRAM-MAIN-01](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-01-arm-c/execution-receipt.json) | C | 3 | SUCCESS | PASS | 100 | 162.134 | 64117 / 6462 / 69376 / 0 / 139955 | 0.010336 | 31 | 0 | 5 | 2 | — |
| [GRAM-MAIN-02](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-02-arm-a/execution-receipt.json) | A | 3 | SUCCESS | PASS | 100 | 34.732 | 6072 / 1594 / 1152 / 0 / 8818 | 0.001416 | 3 | 0 | 0 | 1 | — |
| [GRAM-MAIN-02](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-02-arm-b/execution-receipt.json) | B | 3 | SUCCESS | PASS | 100 | 103.936 | 22928 / 4355 / 12544 / 0 / 39827 | 0.004596 | 12 | 0 | 0 | 3 | — |
| [GRAM-MAIN-02](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-02-arm-c/execution-receipt.json) | C | 3 | SUCCESS | PASS | 100 | 212.773 | 76071 / 7730 / 69632 / 0 / 153433 | 0.012168 | 34 | 0 | 4 | 2 | — |
| [GRAM-MAIN-03](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-03-arm-a/execution-receipt.json) | A | 3 | SUCCESS | PASS | 100 | 66.117 | 16720 / 2412 / 18176 / 0 / 37308 | 0.003060 | 9 | 0 | 0 | 1 | — |
| [GRAM-MAIN-03](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-03-arm-b/execution-receipt.json) | B | 3 | SUCCESS | PASS | 100 | 48.666 | 11003 / 1874 / 6528 / 0 / 19405 | 0.002103 | 6 | 0 | 0 | 2 | — |
| [GRAM-MAIN-03](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-03-arm-c/execution-receipt.json) | C | 3 | SUCCESS | PASS | 100 | 170.148 | 64770 / 6516 / 90240 / 0 / 161526 | 0.010637 | 37 | 0 | 4 | 2 | — |
| [GRAM-MAIN-04](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-04-arm-a/execution-receipt.json) | A | 3 | SUCCESS | PASS | 100 | 45.945 | 7751 / 1654 / 4352 / 0 / 13757 | 0.001646 | 4 | 0 | 0 | 1 | — |
| [GRAM-MAIN-04](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-04-arm-b/execution-receipt.json) | B | 3 | SUCCESS | PASS | 100 | 68.626 | 20138 / 2168 / 9728 / 0 / 32034 | 0.003195 | 9 | 0 | 0 | 2 | — |
| [GRAM-MAIN-04](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-04-arm-c/execution-receipt.json) | C | 3 | SUCCESS | PASS | 100 | 126.971 | 30768 / 3157 / 39040 / 0 / 72965 | 0.005046 | 18 | 0 | 2 | 1 | — |
| [GRAM-MAIN-05](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-05-arm-a/execution-receipt.json) | A | 3 | SUCCESS | PASS | 100 | 41.037 | 7077 / 1795 / 0 / 0 / 8872 | 0.001605 | 3 | 0 | 0 | 1 | — |
| [GRAM-MAIN-05](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-05-arm-b/execution-receipt.json) | B | 3 | SUCCESS | PASS | 100 | 69.415 | 15144 / 2499 / 11136 / 0 / 28779 | 0.002875 | 10 | 0 | 0 | 3 | — |
| [GRAM-MAIN-05](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-05-arm-c/execution-receipt.json) | C | 3 | SUCCESS | PASS | 100 | 102.967 | 45141 / 3009 / 19328 / 0 / 67478 | 0.006212 | 18 | 0 | 2 | 1 | — |
| [GRAM-MAIN-06](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-06-arm-a/execution-receipt.json) | A | 3 | SUCCESS | PASS | 100 | 59.740 | 14962 / 2011 / 13568 / 0 / 30541 | 0.002637 | 7 | 0 | 0 | 1 | — |
| [GRAM-MAIN-06](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-06-arm-b/execution-receipt.json) | B | 3 | SUCCESS | PASS | 100 | 46.806 | 9493 / 1695 / 6912 / 0 / 18100 | 0.001866 | 6 | 0 | 0 | 2 | — |
| [GRAM-MAIN-06](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-06-arm-c/execution-receipt.json) | C | 3 | SUCCESS | PASS | 100 | 167.642 | 44207 / 6501 / 91648 / 0 / 142356 | 0.008588 | 30 | 0 | 4 | 2 | — |
| [GRAM-MAIN-07](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-07-arm-a/execution-receipt.json) | A | 3 | SUCCESS | FAIL | 40 | 41.825 | 9234 / 1906 / 3200 / 0 / 14340 | 0.001908 | 4 | 0 | 0 | 1 | CHOICE_COLLISION_DUPLICATE_TEXT |
| [GRAM-MAIN-07](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-07-arm-b/execution-receipt.json) | B | 3 | SUCCESS | PASS | 100 | 75.797 | 16543 / 2746 / 11136 / 0 / 30425 | 0.003139 | 10 | 0 | 0 | 3 | — |
| [GRAM-MAIN-07](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-07-arm-c/execution-receipt.json) | C | 3 | SUCCESS | PASS | 100 | 260.473 | 71208 / 7483 / 92416 / 0 / 171107 | 0.011786 | 36 | 1 | 6 | 2 | — |
| [GRAM-MAIN-08](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-08-arm-a/execution-receipt.json) | A | 3 | SUCCESS | PASS | 100 | 70.339 | 11349 / 1921 / 16896 / 0 / 30166 | 0.002264 | 7 | 0 | 0 | 1 | — |
| [GRAM-MAIN-08](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-08-arm-b/execution-receipt.json) | B | 3 | SUCCESS | PASS | 100 | 154.200 | 10449 / 3324 / 6144 / 0 / 19917 | 0.002768 | 7 | 1 | 0 | 2 | — |
| [GRAM-MAIN-08](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-08-arm-c/execution-receipt.json) | C | 3 | SUCCESS | PASS | 100 | 137.417 | 50027 / 6769 / 68992 / 0 / 125788 | 0.009077 | 29 | 0 | 4 | 3 | — |
| [GRAM-MAIN-09](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-09-arm-a/execution-receipt.json) | A | 3 | SUCCESS | PASS | 100 | 129.055 | 14756 / 2043 / 11264 / 0 / 28063 | 0.002610 | 8 | 1 | 0 | 1 | — |
| [GRAM-MAIN-09](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-09-arm-b/execution-receipt.json) | B | 3 | SUCCESS | PASS | 100 | 93.345 | 22232 / 3979 / 9088 / 0 / 35299 | 0.004304 | 10 | 0 | 0 | 3 | — |
| [GRAM-MAIN-09](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-09-arm-c/execution-receipt.json) | C | 3 | SUCCESS | PASS | 100 | 184.422 | 49037 / 7440 / 86272 / 0 / 142749 | 0.009486 | 31 | 0 | 4 | 2 | — |
| [GRAM-MAIN-10](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-10-arm-a/execution-receipt.json) | A | 3 | SUCCESS | PASS | 100 | 34.559 | 4212 / 1521 / 4992 / 0 / 10725 | 0.001232 | 4 | 0 | 0 | 1 | — |
| [GRAM-MAIN-10](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-10-arm-b/execution-receipt.json) | B | 3 | SUCCESS | PASS | 100 | 88.610 | 22893 / 3778 / 6912 / 0 / 33583 | 0.004247 | 10 | 0 | 0 | 3 | — |
| [GRAM-MAIN-10](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-10-arm-c/execution-receipt.json) | C | 3 | SUCCESS | PASS | 100 | 153.164 | 53301 / 5928 / 75392 / 0 / 134621 | 0.009048 | 31 | 0 | 4 | 1 | — |
| [GRAM-MAIN-11](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-11-arm-a/execution-receipt.json) | A | 3 | SUCCESS | PASS | 100 | 49.258 | 15459 / 1748 / 15232 / 0 / 32439 | 0.002572 | 7 | 0 | 0 | 1 | — |
| [GRAM-MAIN-11](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-11-arm-b/execution-receipt.json) | B | 3 | SUCCESS | PASS | 100 | 84.372 | 27463 / 3345 / 5248 / 0 / 36056 | 0.004471 | 11 | 0 | 0 | 3 | — |
| [GRAM-MAIN-11](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-11-arm-c/execution-receipt.json) | C | 3 | SUCCESS | PASS | 100 | 137.081 | 57450 / 6740 / 96896 / 0 / 161086 | 0.010084 | 33 | 0 | 5 | 3 | — |
| [GRAM-MAIN-12](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-12-arm-a/execution-receipt.json) | A | 3 | SUCCESS | PASS | 100 | 36.198 | 7201 / 1582 / 0 / 0 / 8783 | 0.001511 | 3 | 0 | 0 | 1 | — |
| [GRAM-MAIN-12](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-12-arm-b/execution-receipt.json) | B | 3 | INVALID_JSON | FAIL | 0 | 38.434 | 7253 / 1740 / 0 / 0 / 8993 | 0.001595 | 3 | 0 | 0 | 1 | INVALID_JSON |
| [GRAM-MAIN-12](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-12-arm-c/execution-receipt.json) | C | 3 | SUCCESS | PASS | 100 | 202.657 | 69668 / 7456 / 90880 / 0 / 168004 | 0.011604 | 34 | 0 | 4 | 2 | — |
| [GRAM-MAIN-13](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-13-arm-a/execution-receipt.json) | A | 3 | SUCCESS | PASS | 100 | 37.387 | 5805 / 1618 / 3456 / 0 / 10879 | 0.001424 | 4 | 0 | 0 | 1 | — |
| [GRAM-MAIN-13](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-13-arm-b/execution-receipt.json) | B | 3 | SUCCESS | PASS | 100 | 79.114 | 24793 / 3360 / 16256 / 0 / 44409 | 0.004322 | 10 | 0 | 0 | 2 | — |
| [GRAM-MAIN-13](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-13-arm-c/execution-receipt.json) | C | 3 | SUCCESS | PASS | 100 | 202.163 | 72194 / 8232 / 64128 / 0 / 144554 | 0.011977 | 32 | 0 | 4 | 3 | — |
| [GRAM-MAIN-14](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-14-arm-a/execution-receipt.json) | A | 3 | SUCCESS | PASS | 100 | 32.216 | 9870 / 1463 / 0 / 0 / 11333 | 0.001718 | 3 | 0 | 0 | 1 | — |
| [GRAM-MAIN-14](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-14-arm-b/execution-receipt.json) | B | 3 | SUCCESS | PASS | 100 | 45.188 | 9888 / 1669 / 3840 / 0 / 15397 | 0.001862 | 6 | 0 | 0 | 2 | — |
| [GRAM-MAIN-14](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-14-arm-c/execution-receipt.json) | C | 3 | SUCCESS | PASS | 100 | 95.937 | 34715 / 3200 / 29312 / 0 / 67227 | 0.005365 | 16 | 0 | 2 | 1 | — |
| [GRAM-MAIN-15](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-15-arm-a/execution-receipt.json) | A | 3 | SUCCESS | PASS | 100 | 57.907 | 14447 / 2626 / 4736 / 0 / 21809 | 0.002805 | 5 | 0 | 0 | 1 | — |
| [GRAM-MAIN-15](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-15-arm-b/execution-receipt.json) | B | 3 | SUCCESS | PASS | 100 | 71.588 | 12357 / 3233 / 6016 / 0 / 21606 | 0.002912 | 7 | 0 | 0 | 2 | — |
| [GRAM-MAIN-15](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-15-arm-c/execution-receipt.json) | C | 3 | SUCCESS | PASS | 100 | 91.513 | 40976 / 3377 / 40832 / 0 / 85185 | 0.006194 | 21 | 0 | 2 | 1 | — |
| [GRAM-MAIN-16](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-16-arm-a/execution-receipt.json) | A | 3 | SUCCESS | PASS | 100 | 39.890 | 6726 / 1608 / 6400 / 0 / 14734 | 0.001541 | 4 | 0 | 0 | 1 | — |
| [GRAM-MAIN-16](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-16-arm-b/execution-receipt.json) | B | 3 | SUCCESS | PASS | 100 | 79.601 | 13601 / 3433 / 4992 / 0 / 22026 | 0.003127 | 7 | 0 | 0 | 2 | — |
| [GRAM-MAIN-16](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-16-arm-c/execution-receipt.json) | C | 3 | SUCCESS | PASS | 100 | 131.918 | 57393 / 5023 / 69504 / 0 / 131920 | 0.008946 | 31 | 0 | 4 | 2 | — |
| [GRAM-MAIN-17](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-17-arm-a/execution-receipt.json) | A | 3 | SUCCESS | PASS | 100 | 51.178 | 7785 / 1919 / 13824 / 0 / 23528 | 0.001876 | 7 | 0 | 0 | 1 | — |
| [GRAM-MAIN-17](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-17-arm-b/execution-receipt.json) | B | 3 | INVALID_JSON | FAIL | 0 | 36.842 | 5791 / 1574 / 3456 / 0 / 10821 | 0.001401 | 4 | 0 | 0 | 1 | INVALID_JSON |
| [GRAM-MAIN-17](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-17-arm-c/execution-receipt.json) | C | 3 | SUCCESS | PASS | 100 | 162.734 | 50636 / 6530 / 73600 / 0 / 130766 | 0.009065 | 31 | 0 | 4 | 2 | — |
| [GRAM-MAIN-18](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-18-arm-a/execution-receipt.json) | A | 3 | SUCCESS | PASS | 100 | 44.554 | 14412 / 1766 / 9856 / 0 / 26034 | 0.002423 | 6 | 0 | 0 | 1 | — |
| [GRAM-MAIN-18](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-18-arm-b/execution-receipt.json) | B | 3 | SUCCESS | PASS | 100 | 90.828 | 35017 / 3143 / 23808 / 0 / 61968 | 0.005311 | 14 | 0 | 0 | 3 | — |
| [GRAM-MAIN-18](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-18-arm-c/execution-receipt.json) | C | 3 | SUCCESS | PASS | 100 | 276.840 | 70341 / 10840 / 140672 / 0 / 221853 | 0.013861 | 45 | 0 | 6 | 3 | — |
| [GRAM-MAIN-19](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-19-arm-a/execution-receipt.json) | A | 3 | SUCCESS | PASS | 100 | 41.172 | 9965 / 1793 / 3584 / 0 / 15342 | 0.001929 | 4 | 0 | 0 | 1 | — |
| [GRAM-MAIN-19](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-19-arm-b/execution-receipt.json) | B | 3 | INVALID_JSON | FAIL | 0 | 40.047 | 5562 / 1720 / 3840 / 0 / 11122 | 0.001455 | 4 | 0 | 0 | 1 | INVALID_JSON |
| [GRAM-MAIN-19](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-19-arm-c/execution-receipt.json) | C | 3 | SUCCESS | PASS | 100 | 192.051 | 60193 / 7453 / 93824 / 0 / 161470 | 0.010684 | 33 | 0 | 4 | 2 | — |
| [GRAM-MAIN-20](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-20-arm-a/execution-receipt.json) | A | 3 | INVALID_JSON | FAIL | 0 | 41.948 | 4211 / 1878 / 3200 / 0 / 9289 | 0.001392 | 3 | 0 | 0 | 1 | INVALID_JSON |
| [GRAM-MAIN-20](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-20-arm-b/execution-receipt.json) | B | 3 | SUCCESS | PASS | 100 | 76.336 | 17016 / 2573 / 18176 / 0 / 37765 | 0.003170 | 11 | 0 | 0 | 3 | — |
| [GRAM-MAIN-20](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-20-arm-c/execution-receipt.json) | C | 3 | SUCCESS | PASS | 100 | 105.442 | 41206 / 3963 / 40704 / 0 / 85873 | 0.006509 | 21 | 0 | 2 | 1 | — |
| [GRAM-MAIN-21](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-21-arm-a/execution-receipt.json) | A | 3 | SUCCESS | PASS | 100 | 39.452 | 7503 / 1839 / 0 / 0 / 9342 | 0.001670 | 3 | 0 | 0 | 1 | — |
| [GRAM-MAIN-21](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-21-arm-b/execution-receipt.json) | B | 3 | SUCCESS | PASS | 100 | 55.543 | 10197 / 1929 / 3840 / 0 / 15966 | 0.002023 | 6 | 0 | 0 | 2 | — |
| [GRAM-MAIN-21](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-21-arm-c/execution-receipt.json) | C | 3 | SUCCESS | PASS | 100 | 93.567 | 27728 / 3274 / 39296 / 0 / 70298 | 0.004803 | 17 | 0 | 2 | 1 | — |
| [GRAM-MAIN-22](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-22-arm-a/execution-receipt.json) | A | 3 | SUCCESS | PASS | 100 | 46.038 | 10974 / 1770 / 4736 / 0 / 17480 | 0.002030 | 4 | 0 | 0 | 1 | — |
| [GRAM-MAIN-22](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-22-arm-b/execution-receipt.json) | B | 3 | SUCCESS | PASS | 100 | 109.242 | 27713 / 3159 / 23936 / 0 / 54808 | 0.004590 | 14 | 0 | 0 | 3 | — |
| [GRAM-MAIN-22](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-22-arm-c/execution-receipt.json) | C | 3 | SUCCESS | PASS | 100 | 85.652 | 30288 / 3395 / 28288 / 0 / 61971 | 0.005009 | 16 | 0 | 2 | 1 | — |
| [GRAM-MAIN-23](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-23-arm-a/execution-receipt.json) | A | 3 | SUCCESS | PASS | 100 | 47.403 | 4597 / 2051 / 4608 / 0 / 11256 | 0.001531 | 4 | 0 | 0 | 1 | — |
| [GRAM-MAIN-23](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-23-arm-b/execution-receipt.json) | B | 3 | SUCCESS | PASS | 100 | 72.274 | 19926 / 2746 / 8064 / 0 / 30736 | 0.003446 | 9 | 0 | 0 | 3 | — |
| [GRAM-MAIN-23](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-23-arm-c/execution-receipt.json) | C | 3 | SUCCESS | PASS | 100 | 204.179 | 56635 / 7347 / 81536 / 0 / 145518 | 0.010152 | 32 | 0 | 4 | 2 | — |
| [GRAM-MAIN-24](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-24-arm-a/execution-receipt.json) | A | 3 | SUCCESS | PASS | 100 | 35.515 | 9436 / 1575 / 1152 / 0 / 12163 | 0.001743 | 3 | 0 | 0 | 1 | — |
| [GRAM-MAIN-24](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-24-arm-b/execution-receipt.json) | B | 3 | SUCCESS | PASS | 100 | 84.399 | 18409 / 3090 / 19840 / 0 / 41339 | 0.003584 | 11 | 0 | 0 | 3 | — |
| [GRAM-MAIN-24](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-24-arm-c/execution-receipt.json) | C | 3 | SUCCESS | PASS | 100 | 190.259 | 61015 / 7317 / 66688 / 0 / 135020 | 0.010427 | 30 | 0 | 4 | 2 | — |
| [GRAM-MAIN-25](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-25-arm-a/execution-receipt.json) | A | 3 | SUCCESS | PASS | 100 | 41.626 | 11167 / 1775 / 3200 / 0 / 16142 | 0.002036 | 4 | 0 | 0 | 1 | — |
| [GRAM-MAIN-25](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-25-arm-b/execution-receipt.json) | B | 3 | INVALID_JSON | FAIL | 0 | 42.575 | 5568 / 1742 / 3200 / 0 / 10510 | 0.001460 | 4 | 0 | 0 | 1 | INVALID_JSON |
| [GRAM-MAIN-25](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-25-arm-c/execution-receipt.json) | C | 3 | SUCCESS | PASS | 100 | 209.012 | 58555 / 8012 / 115968 / 0 / 182535 | 0.011021 | 36 | 0 | 4 | 2 | — |
| [GRAM-MAIN-26](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-26-arm-a/execution-receipt.json) | A | 3 | SUCCESS | PASS | 100 | 31.011 | 4901 / 1357 / 2048 / 0 / 8306 | 0.001189 | 3 | 0 | 0 | 1 | — |
| [GRAM-MAIN-26](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-26-arm-b/execution-receipt.json) | B | 3 | SUCCESS | PASS | 100 | 62.699 | 18336 / 2012 / 7936 / 0 / 28284 | 0.002919 | 8 | 0 | 0 | 2 | — |
| [GRAM-MAIN-26](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-26-arm-c/execution-receipt.json) | C | 3 | SUCCESS | PASS | 100 | 259.365 | 61282 / 10402 / 164736 / 0 / 236420 | 0.012977 | 46 | 0 | 6 | 3 | — |
| [GRAM-MAIN-27](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-27-arm-a/execution-receipt.json) | A | 3 | SUCCESS | PASS | 100 | 34.710 | 10868 / 1513 / 3200 / 0 / 15581 | 0.001875 | 4 | 0 | 0 | 1 | — |
| [GRAM-MAIN-27](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-27-arm-b/execution-receipt.json) | B | 3 | SUCCESS | PASS | 100 | 76.292 | 14597 / 3401 / 9472 / 0 / 27470 | 0.003255 | 7 | 0 | 0 | 2 | — |
| [GRAM-MAIN-27](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-27-arm-c/execution-receipt.json) | C | 3 | SUCCESS | PASS | 100 | 94.223 | 27297 / 2963 / 33920 / 0 / 64180 | 0.004550 | 17 | 0 | 2 | 1 | — |
| [GRAM-MAIN-28](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-28-arm-a/execution-receipt.json) | A | 3 | SUCCESS | FAIL | 40 | 41.958 | 8195 / 1691 / 1152 / 0 / 11038 | 0.001677 | 4 | 0 | 0 | 1 | CHOICE_COLLISION_DUPLICATE_TEXT |
| [GRAM-MAIN-28](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-28-arm-b/execution-receipt.json) | B | 3 | SUCCESS | PASS | 100 | 80.374 | 16662 / 3711 / 1152 / 0 / 21525 | 0.003533 | 6 | 0 | 0 | 2 | — |
| [GRAM-MAIN-28](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-28-arm-c/execution-receipt.json) | C | 3 | SUCCESS | PASS | 100 | 103.021 | 45111 / 3787 / 32896 / 0 / 81794 | 0.006734 | 19 | 0 | 2 | 2 | — |
| [GRAM-MAIN-29](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-29-arm-a/execution-receipt.json) | A | 3 | SUCCESS | PASS | 100 | 40.597 | 6816 / 1672 / 6400 / 0 / 14888 | 0.001582 | 5 | 0 | 0 | 1 | — |
| [GRAM-MAIN-29](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-29-arm-b/execution-receipt.json) | B | 3 | SUCCESS | PASS | 100 | 104.961 | 25161 / 3942 / 12800 / 0 / 41903 | 0.004615 | 12 | 0 | 0 | 3 | — |
| [GRAM-MAIN-29](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-29-arm-c/execution-receipt.json) | C | 3 | SUCCESS | PASS | 100 | 176.192 | 61588 / 7532 / 76800 / 0 / 145920 | 0.010693 | 32 | 0 | 4 | 2 | — |
| [GRAM-MAIN-30](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-30-arm-a/execution-receipt.json) | A | 3 | SUCCESS | PASS | 100 | 35.928 | 6035 / 1591 / 8448 / 0 / 16074 | 0.001483 | 4 | 0 | 0 | 1 | — |
| [GRAM-MAIN-30](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-30-arm-b/execution-receipt.json) | B | 3 | INVALID_JSON | FAIL | 0 | 43.713 | 7250 / 1981 / 0 / 0 / 9231 | 0.001716 | 3 | 0 | 0 | 1 | INVALID_JSON |
| [GRAM-MAIN-30](runs/rq2-all-main-live-lO1pTFax/jobs/GRAM-MAIN-30-arm-c/execution-receipt.json) | C | 3 | SUCCESS | PASS | 100 | 176.605 | 65234 / 7376 / 92672 / 0 / 165282 | 0.011138 | 33 | 0 | 4 | 2 | — |
