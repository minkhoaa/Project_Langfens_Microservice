# Checkpoint khóa luận — Langfens, 28/11/2026

Đây là điểm bàn giao của **repo Langfens**, không thay `research/CHECKPOINT.md` trong repo nghiên cứu phát âm. Mã, cấu hình thử nghiệm đã khóa, fixture và số liệu đối chiếu nằm trong Git; audio, trọng số riêng, log phiên và artifact chưa duyệt giữ ngoài Git. Không dùng nhánh này để triển khai.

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
- HTTP adapter chỉ là mock loopback. Nối AppHost/Gateway và bản nháp nhập thẳng DB không thuộc bản bàn giao; không chạy seed, kết nối DB dùng chung, gọi nhà cung cấp AI tính phí hay deploy.
