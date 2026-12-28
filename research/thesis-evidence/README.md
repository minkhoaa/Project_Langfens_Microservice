# KLTN0127 — Langfens Thesis Evidence Archive (`academic-thesis`)

Kho lưu trữ bằng chứng thực nghiệm và kiểm thử công khai (truy cập không cần đăng nhập) phục vụ kiểm chứng độc lập cho khóa luận tốt nghiệp **KLTN0127** (*Phát triển hệ thống hỗ trợ luyện thi tiếng Anh tích hợp trợ lý hội thoại AI, chẩn đoán lỗi phát âm theo âm vị và tự sinh đề đa tác nhân*), Trường Đại học Công nghệ Thông tin — ĐHQG TP.HCM (UIT, 2026).

> **Lưu ý về phạm vi công bố:** Gói bằng chứng trong thư mục này và các tệp được liệt kê trong bản kê SHA-256 trên cùng nhánh `academic-thesis` chỉ công bố dữ liệu dẫn xuất, tệp cấu hình, đầu ra đề sinh, kết quả đánh giá, nhật ký kiểm thử và mã băm toàn vẹn (nhánh `academic-thesis` đồng thời lưu giữ mã nguồn máy chủ phục vụ đối chiếu). Các bản thu âm thanh của bộ dữ liệu bên thứ ba (L2-ARCTIC, EpaDB, Speech Accent Archive, TIMIT, video thi thử công khai) và trọng số nền bên thứ ba (`KoelLabs/xlsr-english-01`, giấy phép AGPL-3.0) không được tái phân phối tại kho này để tuân thủ bản quyền và Luật Bảo vệ dữ liệu cá nhân số 91/2025/QH15.

---

## 1. Kiểm chứng toàn vẹn tự động (Không cần đăng nhập)

Hội đồng có thể tải trực tiếp nhánh này (không cần tài khoản GitHub) và đối chiếu đồng loạt toàn bộ **46 tệp** dữ liệu/đầu ra/kết quả/nhật ký (40 hiện vật chính trên GitHub + 6 hiện vật bổ trợ tái chấm RQ2 và Grammar cơ sở) trong một lệnh duy nhất:

```bash
git clone --branch academic-thesis --single-branch https://github.com/minkhoaa/Project_Langfens_Microservice.git
cd Project_Langfens_Microservice
sha256sum -c research/thesis-evidence/SHA256SUMS.txt
```

Hoặc kiểm tra nhanh qua HTTP ẩn danh tại tệp bản kê:
- Bản kê SHA-256: [`research/thesis-evidence/SHA256SUMS.txt`](./SHA256SUMS.txt)
- Kho giao diện người dùng (Next.js): <https://github.com/julynguyen247/langfens-fe-app>
- Kho trọng số đầu phân loại Conformer FP32 (công khai ẩn danh): <https://huggingface.co/minkhoaa/langfens-mdd-koel0-18k-v2>
- Kho trọng số nền Koel0 (bên thứ ba, yêu cầu đăng nhập Hugging Face chấp nhận AGPL-3.0): <https://huggingface.co/KoelLabs/xlsr-english-01>

---

## 2. Định danh các mốc mã nguồn và mô hình (Đối chiếu Bảng B.1)

| Đối tượng và phạm vi | Mã phiên bản ngắn | Mã commit đầy đủ (Git / Hugging Face) | Ghi chú kiểm chứng |
| :--- | :---: | :--- | :--- |
| Máy chủ · Mốc thực thi RQ2 đợt 2 | `a0023fe` | [`a0023fe616afb03dd131c928768345edec0545f8`](https://github.com/minkhoaa/Project_Langfens_Microservice/commit/a0023fe616afb03dd131c928768345edec0545f8) | Khớp đầy đủ 23/23 tệp trong bản kê SHA-256 thực thi RQ2 đợt 2. |
| Máy chủ · Đợt đánh giá AI ngày 21/12/2026 | `162a96c` | [`162a96cbfb17a28b469d7709efc616a3a0aab390`](https://github.com/minkhoaa/Project_Langfens_Microservice/commit/162a96cbfb17a28b469d7709efc616a3a0aab390) | Đánh giá RAG, Writing và Grammar; tệp kết quả lưu tại `ai_campaign_20261221/`. |
| Máy chủ · Mốc tái chấm RQ2 | `c1fca73` | [`c1fca73f3e6790cdc0d2eaea6a08c9dfbd0eb4cb`](https://github.com/minkhoaa/Project_Langfens_Microservice/commit/c1fca73f3e6790cdc0d2eaea6a08c9dfbd0eb4cb) | Giữ nguyên hai bộ kiểm định Reading và Grammar phục vụ tái chấm sau chuẩn hóa. |
| Máy chủ · Vá truy xuất OOS Grammar và đối chứng CTC-GOP | `7441a72` | [`7441a72573acbbb51d787c6fc0967e54f20aea1c`](https://github.com/minkhoaa/Project_Langfens_Microservice/commit/7441a72573acbbb51d787c6fc0967e54f20aea1c) | Mốc xác minh hồi quy OOS Grammar và đối chứng Koel gốc. |
| Máy chủ · Mốc xác minh kiến trúc hệ thống | `c777c27` | [`c777c2775f85076d161f6d78bc817d76d57eb333`](https://github.com/minkhoaa/Project_Langfens_Microservice/commit/c777c2775f85076d161f6d78bc817d76d57eb333) | Mốc tổng hợp 39 hạng mục xác minh kiến trúc và 10 nhật ký kiểm thử (SHA-256 cây ghi nhận: `077d9759d50ae2d5ba5ff4c4ff8433e4008cbb7ce48c80f533f9bfd6928cc955`). |
| Giao diện · Mốc đối chiếu và xác minh kiến trúc | `5de3793` | [`5de3793182a391c3e4344b401a22288dd9821126`](https://github.com/julynguyen247/langfens-fe-app/commit/5de3793182a391c3e4344b401a22288dd9821126) | 0 lỗi TypeScript, 423/423 ca kiểm thử Vitest (SHA-256 cây ghi nhận: `416437f2ae9c3f030a877675b9f856fd32f9b85faeeffc9a2f71343f5dffa6a2`). |
| Kho trọng số Koel0–Conformer · Mốc trọng số gốc | `3763ecf` | [`3763ecfae34e38ec8b84ac23f91f14f919882f8d`](https://huggingface.co/minkhoaa/langfens-mdd-koel0-18k-v2/commit/3763ecfae34e38ec8b84ac23f91f14f919882f8d) | Mốc đối chiếu 10 tệp trọng số âm học. |
| Kho trọng số Koel0–Conformer · Cập nhật tài liệu | `33f3dde` | [`33f3dde3122a3b3c3941e25db0367d7931a2ad54`](https://huggingface.co/minkhoaa/langfens-mdd-koel0-18k-v2/commit/33f3dde3122a3b3c3941e25db0367d7931a2ad54) | Chỉ cập nhật tài liệu, toàn bộ trọng số không đổi. |

---

## 3. Danh mục đầy đủ 42 hiện vật thực nghiệm chính (+ 6 hiện vật bổ trợ) và SHA-256 (Đối chiếu Bảng B.2)

### Nhóm 1. Trọng số mô hình âm học RQ1 (Hugging Face)

| # | Mô tả hiện vật | Vị trí công khai | Quyền truy cập | SHA-256 |
| :-: | :--- | :--- | :---: | :--- |
| 1 | Bộ trích đặc trưng âm học nền Koel0 | `KoelLabs/xlsr-english-01` (`koel/model.safetensors`) | Đăng nhập HF (AGPL-3.0) | `b657c0cfec7f8eea35ed025d1ad7b3375e7f44ad748499371b7d0ae83ec8463c` |
| 2 | Đầu phân loại âm vị Conformer FP32 (cấu hình mặc định) | [`minkhoaa/langfens-mdd-koel0-18k-v2`](https://huggingface.co/minkhoaa/langfens-mdd-koel0-18k-v2/resolve/main/checkpoints/prod_heads/langfens-mdd-koel0-head-conformer-d384-18k-fp32.pt) | Công khai ẩn danh | `309fb048416c3d3def94d574b0189408d19ebb62ee36e63cbc9f9dd94dbb4c35` |

### Nhóm 2. Kết quả thực nghiệm chẩn đoán phát âm RQ1 & ASR Whisper (Công khai ẩn danh trên `academic-thesis`)

| # | Mô tả hiện vật | Đường dẫn trong nhánh `academic-thesis` | Đối chiếu luận văn | SHA-256 |
| :-: | :--- | :--- | :--- | :--- |
| 3 | Tổng hợp lựa chọn mô hình 18K (4 cấu hình) | [`research/pronunciation-rq1/evidence/p2b_koel0_18k_v2/BENCH21_SUMMARY.json`](../pronunciation-rq1/evidence/p2b_koel0_18k_v2/BENCH21_SUMMARY.json) | Bảng 4.3, Hình 4.1 | `f754f9562b001e0b3723e89f4c019d8b11bd905ce97202d43edac09ea23963ba` |
| 4 | Đối chứng Koel gốc (CTC–Levenshtein, CTC-GOP, 2.446 lượt; KTC 95%) | [`research/pronunciation-rq1/evidence/koel_raw_baseline_20261227.json`](../pronunciation-rq1/evidence/koel_raw_baseline_20261227.json) | Bảng 4.3–4.6 | `0bc99c52d0a3bbd6c1f97ce25e3f7162714529f75cbfdb2857e59b308fafccae` |
| 5 | Kết quả chạy lại Conformer 18K từ WAV gốc | [`research/thesis-evidence/rq1/benchmark_results.json`](./rq1/benchmark_results.json) | Bảng 4.5–4.6, Mục 4.3.5 | `2174963c7055c09fce7345189130a420d53d0c4e8c846afaea6104d4f2f3d14a` |
| 6 | Bảng đối soát 93 bản thi thử ngoài miền có điểm phát âm | [`research/thesis-evidence/rq1/pron93_recovered_audit.csv`](./rq1/pron93_recovered_audit.csv) | Bảng 4.8, Hình 4.2 | `2f82db18e1304b9199827586d3ce740415f57f92db8dca04b9278a23559a6b49` |
| 7 | Tái phân tích thống kê 93 bản (71 liên tục, 22 xen kẽ) và hiệu tương quan | [`research/thesis-evidence/rq1/rq1_pron93_full_reanalysis.json`](./rq1/rq1_pron93_full_reanalysis.json) | Bảng 4.8–4.9 | `3dcaf67776165e4b32ff248fb6182efd955822a11875a5308f05884d2d374c9f` |
| 8 | Phép đo WER/CER Whisper cơ sở trên 151 tệp WAV | [`research/thesis-evidence/asr/whisper_wer_results.json`](./asr/whisper_wer_results.json) | Mục 5.5.1 | `7fac7aae129df319a9100cca94e1e69f4c43e16a7204b9a62e108add59513926` |

> *Tệp bổ trợ sẵn có trên cùng nhánh:* [`research/pronunciation-rq1/evidence/p2b_koel0_18k_v2/BUNDLE_CARD.json`](../pronunciation-rq1/evidence/p2b_koel0_18k_v2/BUNDLE_CARD.json), [`research/pronunciation-rq1/evidence/ielts_mock_20261219/SHA256SUMS.txt`](../pronunciation-rq1/evidence/ielts_mock_20261219/SHA256SUMS.txt), và [`research/pronunciation-rq1/evidence/ielts_mock_20261219/STRATIFIED_EXAMINER_REPORT_VI.md`](../pronunciation-rq1/evidence/ielts_mock_20261219/STRATIFIED_EXAMINER_REPORT_VI.md). Mã băm tập nhãn chuẩn dùng chung giữa mục #3 và #4: `f496efbb7736a6ed3bbd4f6918cd18cf205505a01f9717f04ed7c121e53ed22a`.

### Nhóm 3. Cấu hình, lược đồ, kết quả ghép cặp và chi phí sinh đề RQ2 (Công khai ẩn danh trên `academic-thesis`)

| # | Mô tả hiện vật | Đường dẫn trong nhánh `academic-thesis` | Đối chiếu luận văn | SHA-256 |
| :-: | :--- | :--- | :--- | :--- |
| 9 | Bản kê mã thực thi đợt 2 (23 tệp) | [`research/thesis-evidence/rq2/round2/implementation.sha256`](./rq2/round2/implementation.sha256) | Mục 5.2.4, Bảng B.1 | `203db414a89e5f76e170b9db16ea444c0ba6315afd9560e3cd342b955a0d334d` |
| 10 | Bản kê toàn vẹn bộ dữ liệu đầu vào RQ2 | [`services/generation-harness/.generation/manifests/datasets-manifest.v1.json`](../../services/generation-harness/.generation/manifests/datasets-manifest.v1.json) | Mục 5.2.1 | `ee100056f1143e778eb532936488a2c22772d359dfdeb7c04bdfdd01b0a86b2f` |
| 11 | Tập 45 yêu cầu Reading (30 yêu cầu chính) | [`services/generation-harness/.generation/reading/requests/reading-blueprints.v1.json`](../../services/generation-harness/.generation/reading/requests/reading-blueprints.v1.json) | Mục 5.2–5.3 | `0dd3340e24fa5ccc84db93953f5af91d91cfa60e61c463d17aaa21c4c966afa9` |
| 12 | Lược đồ loại câu Reading | [`services/generation-harness/.generation/contracts/question-types.v1.schema.json`](../../services/generation-harness/.generation/contracts/question-types.v1.schema.json) | Mục 5.3.1 | `6345070a86b3271bc2ae348a0afcb33c928b42a1b55346809cb566a21c6478c5` |
| 13 | Tập 45 yêu cầu Grammar (30 yêu cầu chính) | [`services/generation-harness/.generation/grammar/requests/grammar-blueprints.v1.json`](../../services/generation-harness/.generation/grammar/requests/grammar-blueprints.v1.json) | Mục 5.4 | `95e0119c232898d075810fd3cafe14ab50835ede2458ed8c1f02daa081b74def` |
| 14 | Lược đồ loại câu Grammar | [`services/generation-harness/.generation/grammar/contracts/grammar-types.v1.schema.json`](../../services/generation-harness/.generation/grammar/contracts/grammar-types.v1.schema.json) | Mục 5.4 | `f91971ca707b3efd06a286f2d4c67c669e24ffd1dc35118769ab1b29d0fc825b` |
| 15 | Bộ kiểm thử hồi quy bộ kiểm định (120 mẫu) | [`services/generation-harness/.generation/verifier/test/fixtures/verifier-corpus-120.v1.json`](../../services/generation-harness/.generation/verifier/test/fixtures/verifier-corpus-120.v1.json) | Mục 5.2.2 | `b4f95c87ef52fc09e547b0a9cdbed9a9457ae60cadd8811881f60baf5d563e16` |
| 16 | Kết quả ghép cặp A/B/C — Đợt 1 | [`research/thesis-evidence/rq2/round1/paired-results.json`](./rq2/round1/paired-results.json) | Bảng 5.4–5.5 | `1d04b8867d6be4d41e64df0acc44a7418e29baad2e6fdd861d640aec2b485793` |
| 17 | Kết quả ghép cặp A/B/C — Đợt 2 | [`research/thesis-evidence/rq2/round2/paired-results.json`](./rq2/round2/paired-results.json) | Bảng 5.4–5.5, Hình 5.2 | `3b2c777e2c2fe31b9e8a4a8d32245eb89560bad12f28863038ae19231601f04d` |
| 18 | Báo cáo đợt 1 sau loại bỏ trùng theo mã phản hồi | [`services/generation-harness/benchmarks/RQ2_MAIN_LIVE_REPORT.md`](../../services/generation-harness/benchmarks/RQ2_MAIN_LIVE_REPORT.md) | Mục 5.2.3, Bảng 5.4–5.5 | `5665db6ddfed1b840a1278869d760490bffa8a099dccbf85592d586fd47bfb07` |
| 19 | Danh mục đơn giá mô hình sinh đề | [`services/generation-harness/packages/ai/src/providers/data/openai-codex.json`](../../services/generation-harness/packages/ai/src/providers/data/openai-codex.json) | Bảng 5.3 | `533e0ddd7d212fa8433b974b19613301b093f171541e4f4e1fea1962e68928ad` |
| 19b | *(Bổ trợ)* Bảng chi phí RQ2 đợt 1 sau khử trùng theo mã phản hồi (180 lượt; tổng 1,93714760 USD) | [`research/thesis-evidence/rq2/round1/dedup_costs_by_job.csv`](./rq2/round1/dedup_costs_by_job.csv) | Mục 5.2.3, Bảng 5.4–5.5, B.4 | `b890ebb682d97aa29af9faf65bdd9d59dd29053d81008d5d7ff65cbcc7cdec95` |
| 19c | *(Bổ trợ)* Toàn bộ 180 đầu ra đề sinh, biên nhận, lịch sử sửa và 644 bản trung gian RQ2 đợt 1 | [`research/thesis-evidence/rq2/round1/rq2_round1_outputs_and_revisions.tar.gz`](./rq2/round1/rq2_round1_outputs_and_revisions.tar.gz) | Mục 5.3–5.4, Bảng B.4 | `1e3e27ee5a6aee51b111213f04a97237577086e8ad8df32b7a4e027ad0a615a5` |
| 19d | *(Bổ trợ)* Tổng hợp chi phí 3 phiên Reading C bị gián đoạn trước đợt 2 (82 phản hồi; 0,05424966 USD) | [`research/thesis-evidence/rq2/round2/interrupted_attempts_summary.json`](./rq2/round2/interrupted_attempts_summary.json) | Mục 5.2.3, Bảng B.4 | `b4f923c12a586721672a1d95b643d84145b8fd2011f3c92a49fd74c043ea13b0` |
| 19e | *(Bổ trợ)* Toàn bộ 180 đầu ra đề sinh, biên nhận, lịch sử sửa và 689 bản trung gian RQ2 đợt 2 (đủ để tái chấm chuẩn hóa & biên nhập) | [`research/thesis-evidence/rq2/round2/rq2_round2_outputs_and_revisions.tar.gz`](./rq2/round2/rq2_round2_outputs_and_revisions.tar.gz) | Mục 5.3–5.4, Bảng B.4 | `97973b2c9ed6d911367e2d579c0ba354e857ad9677df965d961d80c67ff99f5e` |

### Nhóm 4. Đánh giá phân hệ AI ngày 21/12/2026 (+ tệp GEE cơ sở bổ sung)

| # | Mô tả hiện vật | Đường dẫn trong nhánh `academic-thesis` | Đối chiếu luận văn | SHA-256 |
| :-: | :--- | :--- | :--- | :--- |
| 20 | Đánh giá chấm Writing (20 bài Task 2) | [`research/thesis-evidence/ai_campaign_20261221/writing_eval_results.json`](./ai_campaign_20261221/writing_eval_results.json) | Mục 5.5.2, Bảng 5.8 | `0e9663f11b4a055665c4071f454353dc27942b09f3b9b41d0ae5247f447213f3` |
| 21 | Đánh giá chấm Writing đủ 35 bài (Task 1 + Task 2) | [`research/thesis-evidence/ai_campaign_20261221/writing_all_35/writing_eval_results.json`](./ai_campaign_20261221/writing_all_35/writing_eval_results.json) | Bảng 5.8 | `ed5619594beffa89b3dc9808e01253d24feaca56991b619605d93a982dda8921` |
| 22 | Kiểm thử đối kháng trợ lý (20/20 ca ngoại tuyến) | [`research/thesis-evidence/ai_campaign_20261221/redteam_pinned.log`](./ai_campaign_20261221/redteam_pinned.log) | Bảng 5.9, Mục 5.5.3 | `45ad30af57f255b5337d008604e6282a731e5b350b05aafb0d034cccaff28754` |
| 23 | Vết thử lại chấm Writing (quá tải / tạm ngừng) | [`research/thesis-evidence/ai_campaign_20261221/writing_retry_trace.json`](./ai_campaign_20261221/writing_retry_trace.json) | Mục 5.5.2 | `c2de6e7aa055dffbed34021368876bd0260b0e57ab4720781b6bfc85bc0097c8` |
| 24 | Đánh giá truy xuất RAG (20 truy vấn + 8 OOS) | [`research/thesis-evidence/ai_campaign_20261221/rag_eval_results.json`](./ai_campaign_20261221/rag_eval_results.json) | Bảng 5.7 | `3e14952a38a5db1a563e100c0bc0cffc07973112d25506b4de54b4278fc1042d` |
| 25 | Đánh giá sửa lỗi Grammar (36 văn bản nội bộ) | [`research/thesis-evidence/ai_campaign_20261221/grammar_eval_results.json`](./ai_campaign_20261221/grammar_eval_results.json) | Mục 5.5.2 | `23f85627de19d84ab7eca83494b047aa193973f1dae5ef0722a31bb11ddf4946` |
| 26 | Kiểm thử hồi quy từ chối OOS Grammar (4/4) | [`research/thesis-evidence/ai_campaign_20261221/grammar_oos_fix_live.json`](./ai_campaign_20261221/grammar_oos_fix_live.json) | Bảng 5.7 | `c04edcdd29da6436f2eb66bfaed8c8195a8f3f8c06a65c49d4066a0ef75447c2` |
| 27 | Giải thích lỗi ngữ pháp GEE đợt 21/12 (30 lời giải) | [`research/thesis-evidence/ai_campaign_20261221/grammar_gee_review.csv`](./ai_campaign_20261221/grammar_gee_review.csv) | Mục 5.5.2 | `9fdfe1f43b705e12683c8feab1fcc101659ed536d3411aac9927a9001822e8c1` |
| 27b | *(Bổ trợ)* Giải thích lỗi ngữ pháp GEE đợt cơ sở (27 lời giải) | [`research/eval-reports/grammar_gee_review.csv`](../eval-reports/grammar_gee_review.csv) | Mục 5.5.2, Bảng B.5 | `a308fffd13c9038b91103056951dcc4768d69a94fdb292b384c6826e430c13bc` |
| 27c | *(Bổ trợ)* Kết quả sửa lỗi Grammar đợt cơ sở (36 văn bản: 9 đúng, 18 sai, 22 sót; $F_{0,5}=0,3237$) | [`research/eval-reports/grammar_eval_results.json`](../eval-reports/grammar_eval_results.json) | Mục 5.5.2, Bảng B.5 | `fb6f1074ca42e389c8253fe34968f3b60d96fb78d8442b03ea1a5259269eefbd` |

### Nhóm 5. Đo thoại WebSocket, xác minh tích hợp và nhật ký kiểm thử 10 phân hệ

| # | Mô tả hiện vật | Đường dẫn trong nhánh `academic-thesis` | Đối chiếu luận văn | SHA-256 |
| :-: | :--- | :--- | :--- | :--- |
| 28 | Phép đo 24 lượt thoại WebSocket qua cổng biên YARP | [`research/eval-reports/voice_ws_gateway_24turns_benchmark.json`](../eval-reports/voice_ws_gateway_24turns_benchmark.json) | Bảng 5.6, Hình 5.3 | `7323559d0d98e89222a37b0b78d8cc9c482c9a411a4b08369522a9300c966354` |
| 29 | Báo cáo kiểm thử tích hợp (91/91; 3.861 ca bộ sinh đề) | [`research/eval-reports/QA01_INTEGRATION_REPORT.md`](../eval-reports/QA01_INTEGRATION_REPORT.md) | Bảng 5.9, A.5 | `627a5707d50ebbbb5544f183700daf3b26f07843891ad8cffac0b9b9eb04f92d` |
| 30 | Nhật ký hồi quy bộ sinh đề đợt tháng 12 (3.544 đạt, 13 bỏ qua) | [`research/thesis-evidence/ai_campaign_20261221/03_generation_harness_tests.log`](./ai_campaign_20261221/03_generation_harness_tests.log) | Bảng 5.9, A.5 | `59a24b4a91e7649188bd891fb91858f0e247ed067ecee67c74d511bc310e228a` |
| 31 | Bản ghi cây 6 đoạn dấu vết OpenTelemetry và chuyển tiếp tiêu đề | [`research/eval-reports/group2_trace_example.json`](../eval-reports/group2_trace_example.json) | Bảng A.5–A.6 | `b023c250de93217cfe0bce95004ce0ec8714c444508d15c53e7df8ba0a67be15` |
| 32 | Hồ sơ tổng hợp xác minh 39 hạng mục kiến trúc | [`research/eval-reports/group2_verification_summary.json`](../eval-reports/group2_verification_summary.json) | Bảng 5.9, A.6 | `636df42cbab01185bf4cdd25bdeee74360d6b06d5b8963428ed4ced6ac873b18` |
| 33 | Nhật ký kiểm thử dịch vụ luyện nói (111/113 đạt, 2 bỏ qua; 14 ca PostgreSQL 16) | [`research/thesis-evidence/system_tests/speaking_tests_pg16.log`](./system_tests/speaking_tests_pg16.log) | Bảng 5.9, A.5 | `c37cb815d3934af20de81a2e22cdfa3ff2537ec7f18f239919e02802c928b160` |
| 34 | Nhật ký kiểm thử dịch vụ bài viết (12/12 đạt; 1 ca PostgreSQL 16) | [`research/thesis-evidence/system_tests/writing_tests_pg16.log`](./system_tests/writing_tests_pg16.log) | Bảng 5.9, A.5 | `08a398f9d0840dff2f3bcc0e7d89d6c7036e08f58ebd9fa29dc3dbefc4ce469f` |
| 35 | Nhật ký kiểm thử dịch vụ lượt làm bài (388/388 đạt) | [`research/thesis-evidence/system_tests/attempt_tests.log`](./system_tests/attempt_tests.log) | Bảng 5.9, A.5 | `ce61049acb5c39a7ee0c1965660db031cee19c3c945bc0b38ba968b70d7614c5` |
| 36 | Nhật ký kiểm thử cổng biên YARP (11/11 đạt) | [`research/thesis-evidence/system_tests/gateway_tests.log`](./system_tests/gateway_tests.log) | Bảng 5.9, A.5 | `c13e47ae193a4fcd29fde7925d8de6c11aeb1deba6afc6c30fd49ab23cb3f2be` |
| 37 | Nhật ký kiểm thử bảo mật nền tảng (9/9 đạt) | [`research/thesis-evidence/system_tests/security_tests.log`](./system_tests/security_tests.log) | Bảng 5.9, A.5 | `ba439889ba55f7125de904b24020c8cf0adae3888fcf1b5c1f4202199819f9e3` |
| 38 | Nhật ký kiểm thử dịch vụ AI (408 đạt, 2 bỏ qua) | [`research/thesis-evidence/system_tests/ai_pytest.log`](./system_tests/ai_pytest.log) | Bảng 5.9, A.5 | `45da4821c81df35374629ce0f761694c6ae3ad5083f56fb048a09f50a5ac8f76` |
| 39 | Nhật ký kiểm thử máy chủ bộ sinh đề (20/20 đạt) | [`research/thesis-evidence/system_tests/harness_server_test.log`](./system_tests/harness_server_test.log) | Bảng 5.9, A.5 | `822269b6018bda6ac87284e88bcf8aeb74570dbf94ed77af0537b8b27c8dc7e6` |
| 40 | Nhật ký kiểm thử giao diện Next.js (423/423 đạt, 0 lỗi TypeScript) | [`research/thesis-evidence/system_tests/fe_tsc_vitest.log`](./system_tests/fe_tsc_vitest.log) | Bảng 5.9, A.5 | `f5111913e970c014821f508dbadb2d8973719b89fec5d8ed5cb27b57c8b1fa1d` |
| 41 | Nhật ký kiểm tra cấu hình Docker Compose (3/3 hợp lệ) | [`research/thesis-evidence/system_tests/docker_compose_config.log`](./system_tests/docker_compose_config.log) | Bảng 5.9 | `17061982d61506b71af9f0f6dfefd9361a7a6ef7b75f6a07637826fbc635abee` |
| 42 | Nhật ký biên dịch toàn giải pháp .NET (0 lỗi biên dịch) | [`research/thesis-evidence/system_tests/dotnet_build.log`](./system_tests/dotnet_build.log) | Bảng 5.9, Mục 5.5.3 | `bb7f92f8c5037604c1f078139d09f6f88c192da671b87f01c07e14aad0f8a715` |
