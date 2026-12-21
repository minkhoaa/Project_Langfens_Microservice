# Checkpoint khóa luận — Langfens, 28/11/2026

Đây là điểm bàn giao của **repo Langfens**, không thay `research/CHECKPOINT.md` trong repo nghiên cứu phát âm. Mã, cấu hình thử nghiệm đã khóa, fixture và số liệu đối chiếu nằm trong Git; audio, trọng số riêng, log phiên và artifact chưa duyệt giữ ngoài Git. Không dùng nhánh này để triển khai.

**Demo giữa kỳ (30/11):** Hướng dẫn tích hợp frontend–Gateway–backend (đã tích hợp vào tài liệu dịch vụ). `/speaking/read-aloud` chạy ENS3 thật trên WAV; `/admin/generate` xem lại hai job thật và có chế độ native do người vận hành bật. Không phát hành hoặc chạy provider tính phí trong lần kiểm.

**Flow phát âm toàn bài — ĐÃ NỐI KỸ THUẬT, CHƯA XÁC NHẬN CHẤT LƯỢNG:** [Kế hoạch/cổng](KE_HOACH_PHAN_HOI_PHAT_AM_TOAN_BAI.md). Web nhận audio/reference riêng, Speaking sở hữu job/audio private 24 giờ, Whisper→worker ENS3 trả mọi target/khe cùng map/time/coverage và hướng dẫn; không còn `FOCUS`/câu seed trên đường người dùng. Kiểm inference thật trên WAV tổng hợp mới 16 từ: 62/70 âm, 54/71 khe được đánh giá, report partial. Adapter parity 33 target/34 khe; không coi đây là độ chính xác người học. Migration đã sinh, chưa apply; không train/deploy/đổi bundle. Tiếp theo vẫn cần thu/chấm độc lập và kiểm DB–broker–browser với model thật; SPEECH-03/06 chưa đạt.

**Speaking inline:** trang `/do-test/speaking/{attemptId}` hiện nhận thu/upload rồi một thao tác nộp, giữ người học ở trang làm bài và nhúng full report/phát vùng qua shared panel; trang kết quả cũng nhúng, không phải sang trang phân tích riêng. Band và analysis lỗi độc lập, thử lại không gửi lại phần đã thành công, ID lưu trong URL để reload không upload lại (chưa có liên kết attempt–analysis server-side). Chromium desktop/mobile đã kiểm với API/auth giả lập, không có lỗi console; không đồng nghĩa toàn stack/model thật đã nghiệm thu. Runbook và giới hạn ở link trên.

## RQ1 — Chạy thử ngoại tuyến trên IELTS Speaking mock test (18–19/12/2026)

- [Báo cáo 487 video](pronunciation-rq1/evidence/ielts_mock_20261219/REPORT_VI.md) · [Biên nhận SHA-256](pronunciation-rq1/evidence/ielts_mock_20261219/SHA256SUMS.txt). Whisper large-v3 và `p2b_prod_conformer` đã xử lý 1.354 phần thi (89,80 giờ). Cả 2.820 đoạn đủ điều kiện tổng hợp nhưng đều `partial`; độ phủ âm vị 83,07%, wPER gộp 25,28%.
- Band Speaking và wPER có tương quan Spearman âm (ρ = −0,440; 412 video có nhãn). Đây là phân tích thăm dò, không phải độ chính xác hoặc điểm Pronunciation. Chưa tách chắc chắn giọng thí sinh và giám khảo. Giữ nguyên 456 bản nháp; chưa thay thế đánh giá độc lập EXP-6.

## RQ1 — Phát âm khi đọc câu tham chiếu

- [Hồ sơ RQ1](pronunciation-rq1/README.md), sao nguyên từ `d61cabd`: ENS3 `S0_clean_ens3_o5_o4`, SHA-256 bundle trong [BUNDLE_CARD](pronunciation-rq1/evidence/BUNDLE_CARD.json). Gói ba head không chứa Base Koel; không đổi policy Cal. [Scorecard](pronunciation-rq1/evidence/scorecard_v1/REPORT_VI.md) và [WAV replay](pronunciation-rq1/evidence/wav_replay_fit_v1/REPORT_VI.md) là bằng chứng nghiên cứu lịch sử, không phải điểm IELTS.
- [Smoke test cố định](https://github.com/minkhoaa/Project_Langfens_Microservice/blob/f277f490e4444853d0685976179e69e4eb6b4dce/research/pronunciation-rq1/LOCAL_SMOKE.md) trên nhánh `pilot/rq1-read-aloud`: một WAV tổng hợp → 7 đích `C`, 8 khe `N`; Feedback v2 không nhắc khi `/t/` nhận `C`. Các nhánh `S/O` chưa xác minh chỉ được kiểm luật riêng. Một WAV không chứng minh chất lượng phát hiện lỗi hay lời nhắc.
- Còn thiếu ánh xạ âm–từ hỗ trợ biến thể hợp lệ cho prompt mới và xác nhận EXP‑6 với nhãn nghe độc lập. Không mở `test_sealed`, không thay grader Speaking, không tính band từ ENS3.

## RQ2 — Sinh bài Reading và Grammar

- [Thiết kế A/B/C và cách tái lập](../services/generation-harness/benchmarks/README.md), [manifest khóa 5 đầu vào](../services/generation-harness/.generation/manifests/datasets-manifest.v1.json), [Pilot + Verifier 120 ca](../services/generation-harness/benchmarks/RQ2_BENCHMARK_REPORT.md). Pilot offline dùng fixture; không diễn giải chất lượng sinh đề hoặc chi phí live từ Pilot đó.
- [Main lịch sử](../services/generation-harness/benchmarks/RQ2_MAIN_LIVE_REPORT.md): 60 yêu cầu × 3 nhánh. [Biên nhận hai lần Main](../services/generation-harness/benchmarks/evidence/RQ2_MAIN_CHECKPOINT.json) giữ số đếm và SHA-256 của nguồn cục bộ. Lần gốc: PASS A/B/C `27/25/54` trên 60 mỗi nhánh, khớp verdict và điểm mù `179/180`; lấy 0 ở bản cuối JSON lỗi thay cho điểm 70 của bản nháp. Lần bật sửa JSON cho B: `21/30/54`, khớp `180/180`. Hai run sinh lại độc lập nên không quy chênh lệch toàn bộ cho cờ sửa JSON.
- [Reading 40Q](../services/generation-harness/.generation/artifacts/ielts-academic-reading-complete-40q/) và [R4](../services/generation-harness/.generation/reading/test/fixtures/r4/) là fixture nghiên cứu có đáp án, không phải ngân hàng đề production. R4 giữ nguyên byte và khóa SHA-256 để kiểm grader và từ chối báo cáo gắn sai revision mà không cần thư mục `benchmarks/runs/`. PASS tự động không thay đánh giá sư phạm hay duyệt xuất bản.

## Đã kiểm và còn giữ cục bộ

- Node `24.21.0`, .NET SDK `10.0.100`: harness build + typecheck đạt; `npm test` offline đạt `3.856` ca, bỏ qua `13` ca theo suite. Test parity chạy thực `286/286` ca .NET bằng InMemory/TestServer và kiểm biên nhận TRX. Khi chạy lại, restore NuGet trước; chạy Node với `GENERATION_HARNESS_OFFLINE=1`, `test/offline.mjs` và thư mục tạm ngoài cây cấu hình của người dùng.
- Log và output sống ở `benchmarks/runs/`, `services/generation-harness/benchmarks/{runs,metrics}/`, `.generation/reviews/live-*/` của harness hoặc `.runtime/`. Không xóa chúng. Biên nhận cho biết file nào cần đối chiếu khi làm việc với bản lưu cục bộ đã được cấp quyền.
- HTTP adapter chạy loopback, qua Gateway dev. Mặc định evidence-only; fixture và native là chế độ riêng. Không nối ghi vào kho đề, không chạy seed, kết nối DB dùng chung, gọi provider tính phí hay deploy.

## Cập nhật chốt mốc 04/12/2026 (SUP-03, SUP-01, WEB-01, RQ1-05, Admin UI)

- **SUP-03 — Grammar RAG OOS refusal (`min_grammar_rag_score = 0.43`):** chạy lại `eval_rag --mode live --full` (28 truy vấn, Qdrant + Ollama `bge-m3` + Groq): **8/8 (100%)** out-of-scope bị từ chối (Grammar 4/4, Writing 4/4), trích dẫn khớp **19/20**, grounded pass **15/20** (Writing 8/8, Grammar 7/12), 0 lỗi tạo câu trả lời, simulated outage **PASS**. Báo cáo: [RAG_EVAL_REPORT.md](eval-reports/RAG_EVAL_REPORT.md).
- **SUP-01 — Writing Grader calibration + Task 1 smoke + Band-0.0 guard:** gỡ điểm ví dụ cứng trong prompt Task 2/Task 1, thêm mốc neo IELTS Band 5–9 và guard HTTP `503` khi LLM trả fallback text không có tiêu chí (`grade_writing()`). Kết quả live: Task 1 smoke `ok=true` (`ob=8.0`, 4/4 tiêu chí có trích dẫn); Task 2 `20/20` hoàn tất, `272/272` trích dẫn hợp lệ, trong sai số `±0.5` tăng `25% → 35%`, `±1.0` tăng `50% → 60%`, P50 `9.76s → 7.62s`, MAE `1.50 → 1.40` (19 bài hợp lệ đầu MAE `1.05`). Báo cáo: [WRITING_EVAL_REPORT.md](eval-reports/WRITING_EVAL_REPORT.md), [writing_task1_smoke.json](eval-reports/writing_task1_smoke.json).
- **RQ1-05 — Whisper WER/CER độc lập (read-only với ENS3/Feedback v2):** bổ sung `eval_whisper.py` chạy đúng `faster-whisper:base` (`cpu`, `int8`, `beam_size=5`, `vad_filter=True`) trên 100 utterance L2-English thật (971 từ tham chiếu, 0 transcript rỗng): **WER = 13.18%**, **CER = 6.39%**, P50 **690.85 ms**, P95 **779.93 ms**; đồng thời ghim `av>=11,<17` trong `requirements.txt` để khắc phục lỗi `metadata_errors` trên PyAV 19. Báo cáo: [WHISPER_WER_REPORT.md](eval-reports/WHISPER_WER_REPORT.md).
- **WEB-01 — Dọn route Roleplay cũ + test nhánh lỗi:** chuyển `/speaking/roleplay/[slug]` sang redirect `/speaking/roleplay` (bỏ `MOCK_SCENARIOS`) và thêm unit test cho nhánh transcript rỗng (`422`) + scorer fail trả `None` (không bịa điểm).
- **Admin UI Daylight Bright-Blue rewrite:** viết lại toàn bộ `/admin/**` (`/admin/login`, `/admin/exams`, `/admin/exams/[id]`, `/admin/generate`, `/admin/questions`, layout sidebar + mobile drawer, `AdminPreviewFrame`) đồng bộ hệ thống màu sáng `#F8FAFC`/`#FFFFFF`/`#2563EB`, giữ nguyên 100% API contract & quy trình RQ2 draft/approve/publish.
- **Kiểm tra hồi quy sau chốt:** `ai-service` pytest `297 passed, 2 skipped`; FE `tsc --noEmit` 0 lỗi, Vitest `35/35` file (`348/348` test PASS). Không đụng vùng đóng băng ENS3 / Feedback v2 / `grade_speaking()`.

### Ma trận Đề cương → Ticket → Trạng thái & Minh chứng

| Hạng mục Đề cương | Ticket | Trạng thái | Minh chứng |
| :--- | :--- | :--- | :--- |
| RQ1 Phát âm (ENS3 + Feedback v2) | Frozen + RQ1-05 | Khóa lõi; chờ pilot người thật (RQ1-01..04) | [BUNDLE_CARD.json](pronunciation-rq1/evidence/BUNDLE_CARD.json), [WHISPER_WER_REPORT.md](eval-reports/WHISPER_WER_REPORT.md) |
| RQ2 Sinh đề Reading & Grammar | RQ2 Main + Admin UI | Trưởng thành; giao diện duyệt đã viết lại | [RQ2_MAIN_LIVE_REPORT.md](../services/generation-harness/benchmarks/RQ2_MAIN_LIVE_REPORT.md), [RQ2_MAIN_CHECKPOINT.json](../services/generation-harness/benchmarks/evidence/RQ2_MAIN_CHECKPOINT.json) |
| Chấm điểm Writing (Task 1 & Task 2) | SUP-01 | Đã hiệu chỉnh prompt & guard 503; chờ đối chiếu người chấm nếu cần | [WRITING_EVAL_REPORT.md](eval-reports/WRITING_EVAL_REPORT.md), [writing_task1_smoke.json](eval-reports/writing_task1_smoke.json) |
| RAG Trích dẫn Writing & Grammar | SUP-03 | Hoàn tất (OOS 8/8 = 100%) | [RAG_EVAL_REPORT.md](eval-reports/RAG_EVAL_REPORT.md) |
| Speaking Roleplay & Web cleanup | WEB-01 | Hoàn tất (không mock, có test nhánh lỗi) | `services/ai-service/tests/test_speaking_auth.py`, `langfens-fe-app/src/app/speaking/roleplay/[slug]/page.tsx` |
| Tài liệu bàn giao & sao lưu | DOC-01 | Hoàn tất | `research/CHECKPOINT.md`, Drive `LANGFENS-Team-Artifacts/` |

## Cập nhật chốt mốc 14/12/2026 (RQ1 Phase 2 Wave P2-B — Chốt mô hình `langfens-mdd-koel0-18k-v2`, chưa wire)

- **Quyết định mô hình mới (RQ1 MDD):** Chốt bộ mô hình Single-`Koel0` **Wave P2-B (`18,106` clips thật gồm `2,065` clips tiếng Anh giọng Việt)** đã phát hành công khai và xác thực SHA-256 (`17/17` file) tại [`minkhoaa/langfens-mdd-koel0-18k-v2`](https://huggingface.co/minkhoaa/langfens-mdd-koel0-18k-v2) (`commit 3763ecfae34e38ec8b84ac23f91f14f919882f8d`). Chưa chỉnh sửa hay wire vào `services/ai-service/` trong commit này (thực hiện ở đợt wire riêng).
- **Bằng chứng Clean-Room Benchmark #21 (31 ứng viên, 1,000 speaker-clustered paired bootstraps, `eval_gold_tmp` đã xóa sạch):**
  - **Single-`Koel0` Prod Conformer (`111.3 MB`, 1 backbone):** `held6 = 67.38%` (`+1.14 [+0.44,+1.97]` vs `ENS3`, vượt Teacher 18-Fam `W8_Tier3 67.01%`), `mSOI = 67.56%`, `I = 65.06%`, cold-reload parity `0.00e+00`.
  - **Single-`Koel0` E2E `u16` (`430.2 MB`, 1 backbone):** `timit_core = 0.1406 FA/utt` (thấp nhất chiến dịch, `-75%` vs `ENS3`, `-40%` vs P2A 5-seed), `spont_h6 = 66.60%` (2-seed `u16+u12` đạt `67.11%`), Stella 49s `1.150s / 1,465.4 MiB` VRAM Pure-FP32.
  - **Hồ sơ đầy đủ:** [REPORT_VI.md](pronunciation-rq1/evidence/p2b_koel0_18k_v2/REPORT_VI.md), [BUNDLE_CARD.json](pronunciation-rq1/evidence/p2b_koel0_18k_v2/BUNDLE_CARD.json), [BENCH21_SUMMARY.json](pronunciation-rq1/evidence/p2b_koel0_18k_v2/BENCH21_SUMMARY.json), [SHA256SUMS.txt](pronunciation-rq1/evidence/p2b_koel0_18k_v2/SHA256SUMS.txt).
  - **Lưu ý cổng triển khai:** Offline Clean-Room PASS không thay thế kiểm thử parity trong container `ai-service` và đánh giá shadow/canary trên âm thanh thực tế trước khi bật mặc định.
