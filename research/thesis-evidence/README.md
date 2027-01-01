# Kho bằng chứng thực nghiệm và kiểm thử — Khóa luận KLTN0127 (Langfens)

Tổng hợp dữ liệu dẫn xuất, đầu ra thực nghiệm, biểu đồ, nhật ký kiểm thử và bộ đối chiếu tự động phục vụ tái kiểm chứng các số liệu trong Khóa luận tốt nghiệp **KLTN0127** (*Phát triển hệ thống hỗ trợ luyện thi tiếng Anh tích hợp trợ lý hội thoại AI, chẩn đoán lỗi phát âm theo âm vị và tự sinh đề đa tác nhân*, Trường Đại học Công nghệ Thông tin — ĐHQG TP.HCM).

- **Toàn văn báo cáo khóa luận (Markdown):** [KLTN0127_Langfens_Full_Thesis.md](../../report/KLTN0127_Langfens_Full_Thesis.md)

---

## 1. Đối chiếu tự động toàn bộ số liệu

Toàn bộ **374 hạng mục** từ Chương 3 đến Chương 6 (bao gồm công thức, bảng số liệu, kiểm định thống kê, kiểm toán đề sinh, nhật ký kiểm thử và danh mục tài liệu tham khảo IEEE) được tái tính trực tiếp từ tệp dữ liệu gốc trong kho lưu trữ:

- **Sổ tay xem trực tiếp trên trình duyệt:** [verify_thesis.ipynb](./verify_thesis.ipynb) — toàn bộ kết quả đối chiếu đã được chạy sẵn và hiển thị theo từng chương; có thể chạy lại trực tiếp bằng **Run All**.
- **Chạy bằng Python 3 (chỉ dùng thư viện chuẩn, ~0,2 giây):** [verify_thesis.py](./verify_thesis.py)

```bash
# Đối chiếu toàn bộ 374 hạng mục
python3 research/thesis-evidence/verify_thesis.py

# Hoặc đối chiếu riêng từng nhóm
python3 research/thesis-evidence/verify_thesis.py --section ch3      # Chương 3 (Kho học liệu lõi)
python3 research/thesis-evidence/verify_thesis.py --section rq1      # Chương 4 (RQ1: Bảng 4.1–4.11)
python3 research/thesis-evidence/verify_thesis.py --section rq2      # Chương 5 (RQ2: Bảng 5.4–5.7)
python3 research/thesis-evidence/verify_thesis.py --section support  # Mục 5.5 (Thoại, RAG, Writing, Grammar)
python3 research/thesis-evidence/verify_thesis.py --section tests    # 12 bộ kiểm thử hệ thống & 47 TLTK IEEE
```

---

## 2. Chương 3 & Phụ lục A — Kiến trúc hệ thống và Kho học liệu lõi

| Nội dung trong báo cáo | Số liệu / Phạm vi | Bằng chứng mở xem trực tiếp |
| :--- | :--- | :--- |
| **Bảng 3.4** · Kho học liệu lõi | **349 mục** (`169` ngữ pháp, `120` bài mẫu Writing, `35` Reading, `25` Listening) | [MANIFEST.json](../../services/ai-service/data/rag/MANIFEST.json) · [grammar_knowledge.jsonl](../../services/ai-service/data/rag/grammar_knowledge.jsonl) · [writing_samples.jsonl](../../services/ai-service/data/rag/writing_samples.jsonl) · [reading_samples.jsonl](../../services/ai-service/data/rag/reading_samples.jsonl) · [listening_samples.jsonl](../../services/ai-service/data/rag/listening_samples.jsonl) |
| **Mục 3.3.2** · Học liệu tham chiếu độc lập | `24` mô tả tiêu chí IELTS Writing và `12` mục lỗi đặc trưng L1 tiếng Việt | [k1_band_descriptors.jsonl](../../services/ai-service/data/rag/k1_band_descriptors.jsonl) · [k5_l1_vietnamese.jsonl](../../services/ai-service/data/rag/k5_l1_vietnamese.jsonl) |
| **Mục 3.2** · Xác minh kiến trúc, dấu vết OTel & đo tải cục bộ | 12 dịch vụ, 9 miền dữ liệu, cây dấu vết OpenTelemetry 6 đoạn qua cổng YARP, chuỗi kỹ thuật native Reading 13Q + Grammar 10Q | [group2_verification_summary.json](../eval-reports/group2_verification_summary.json) · [group2_trace_example.json](../eval-reports/group2_trace_example.json) · [group2_load_report.json](../eval-reports/group2_load_report.json) · [group2_native_technical_e2e.json](../eval-reports/group2_native_technical_e2e.json) · [QA01_INTEGRATION_REPORT.md](../eval-reports/QA01_INTEGRATION_REPORT.md) |
| **Hình 3.1, 3.2 & Phụ lục A** · Sơ đồ UML và kiến trúc | Ca sử dụng, kiến trúc thành phần, ERD 9 miền dữ liệu, lớp miền, máy trạng thái | [Hình 3.1 Use Case](../../report/assets/fig3_1_uml_usecase.png) · [Hình 3.2 Kiến trúc](../../report/assets/fig3_2_architecture.png) · [Hình A.1 ERD cốt lõi](../../report/assets/fig3_4_uml_er_domain.png) · [Hình A.2 Lớp miền](../../report/assets/fig3_14_uml_class_domain.png) · [Hình A.3 Máy trạng thái](../../report/assets/fig3_15_uml_state_machines.png) · [Hình A.4 ERD mở rộng](../../report/assets/figA_1_erd_extended_domains.png) |

---

## 3. Chương 4 — Chẩn đoán lỗi phát âm theo âm vị (RQ1)

| Nội dung trong báo cáo | Số liệu / Phạm vi | Bằng chứng mở xem trực tiếp |
| :--- | :--- | :--- |
| **Bảng 4.1** · Cấu hình Koel0–Conformer 18K | `Conformer 18K`: `111,31 MB`, `27,59M` tham số (3 mô hình SWA), `18.106` đoạn (`5.288` có nhãn + `12.818` L2 gồm `2.065` giọng Việt), ngưỡng `0,38 / 0,26` | [BUNDLE_CARD.json](../pronunciation-rq1/evidence/p2b_koel0_18k_v2/BUNDLE_CARD.json) · [Mô hình Conformer 18K (Hugging Face)](https://huggingface.co/minkhoaa/langfens-mdd-koel0-18k-v2) · [Mô hình nền Koel0 (Hugging Face)](https://huggingface.co/KoelLabs/xlsr-english-01) · [Hướng dẫn vận hành P2B.md](../../services/ai-service/P2B.md) |
| **Bảng 4.4 & 4.5** · Lựa chọn mô hình & kiểm định giả thuyết H1 | Đối chiếu 2 tầng trên `2.446` câu chuẩn: Conformer vượt Koel0 gốc **`+8,00` đpt** trên Held-6 (`0,6738` vs `0,5938`) và giảm **`95,1%`** FA/câu TIMIT Core (`0,2292` vs `4,6354`). Giữa Conformer với BiGRU/Interleaved, cả `8/8` KTC 95% chứa 0 và EpaDB Conformer (`0,6954`) < BiGRU (`0,6960`) ⇒ không xác nhận H1 | [BENCH21_SUMMARY.json](../pronunciation-rq1/evidence/p2b_koel0_18k_v2/BENCH21_SUMMARY.json) · [koel_raw_baseline_20261227.json](../pronunciation-rq1/evidence/koel_raw_baseline_20261227.json) · [Báo cáo lựa chọn mô hình](../pronunciation-rq1/evidence/p2b_koel0_18k_v2/REPORT_VI.md) |
| **Bảng 4.6, Hình 4.1 & Công thức (4.1)** · Đánh giá trực tiếp trên tín hiệu âm thanh gốc | Held-6 **`0,6740`** (`3.668` TP, `2.068` FP, `1.480` FN, `231` nhầm `S↔O`, $F_1$ định vị `0,7165`); EpaDB **`0,6956`**; SAA-27 **`0,4374`**; Tự phát H6 **`0,6360`**; TIMIT Core **`0,2240`** FA/câu (`43/192`); TIMIT Ctrl **`267/279`** âm bị đổi, `6/1.372` âm giữ nguyên | [benchmark_results.json](./rq1/benchmark_results.json) · [koel_raw_baseline_20261227.json](../pronunciation-rq1/evidence/koel_raw_baseline_20261227.json) · [Báo cáo tổng hợp RQ1](../pronunciation-rq1/BAO_CAO_KHOA_LUAN_RQ1.md) · [Hình 4.1](../../report/assets/fig4_1_soi_confusion_breakdown.png) |
| **Bảng 4.7** · Phát hiện lỗi nhị phân trên âm đích (CTC-GOP vs Conformer) | CTC-GOP mặc định `0,4785` (hậu nghiệm `0,6436`) so với Conformer **`0,7200`** trên Held-6; TIMIT Core FA/câu `2,0573` vs `0,2031` | [koel_raw_baseline_20261227.json](../pronunciation-rq1/evidence/koel_raw_baseline_20261227.json) · [benchmark_results.json](./rq1/benchmark_results.json) |
| **Bảng 4.8** · Người nói tiếng Việt & hai âm vị `/R/`, `/OW/` | HQTV (`149` câu): **`0,7595`** (bỏ âm `0,8102`); 3 người Việt SAA-27: **`0,5432`**; `/R/`: `0,6626`; `/OW/`: `0,5119` (`P = 0,3989`) | [benchmark_results.json](./rq1/benchmark_results.json) · [Báo cáo tổng hợp RQ1](../pronunciation-rq1/BAO_CAO_KHOA_LUAN_RQ1.md) |
| **Mục 4.4, Bảng 4.10–4.11 & Hình 4.2** · SpeechOcean762 & 487/93 bản thi thử IELTS Speaking | SpeechOcean762 (`2.500` câu): `ρ = −0,5793`. Kho 487 video (`89,80` giờ): độ phủ `83,07%`, wPER `25,28%`, `412` bản có $S_{\mathrm{tot}}$ (`ρ = −0,4404`). Tập **93 bản có $S_{\mathrm{pron}}$**: gộp **`−0,4467`**, `71` thi liên tục **`−0,7166`** (nội kênh 3 kênh `−0,5597`, Fisher-$z$ `−0,5612`), `22` bình luận xen kẽ **`+0,0461`**. Hiệu $\Delta\rho$ trên 88 và 66 bản không có ý nghĩa (`p = 0,448` và `0,961`) | [pron93_recovered_audit.csv](./rq1/pron93_recovered_audit.csv) · [rq1_pron93_full_reanalysis.json](./rq1/rq1_pron93_full_reanalysis.json) · [Báo cáo 487 video](../pronunciation-rq1/evidence/ielts_mock_20261219/REPORT_VI.md) · [Báo cáo phân tầng giám khảo](../pronunciation-rq1/evidence/ielts_mock_20261219/STRATIFIED_EXAMINER_REPORT_VI.md) · [Hình 4.2](../../report/assets/fig4_2_wper_band_scatter_boxplot.png) |
| **Hồ sơ tiền kỳ & phản hồi RQ1** · Mốc đối chứng ENS3 và gói thiết kế EXP-6 | Scorecard ENS3, đối chiếu chạy lại WAV, bộ luật phản hồi v2, bộ câu và phiếu chấm cho EXP-6 | [Hồ sơ RQ1](../pronunciation-rq1/README.md) · [Scorecard ENS3](../pronunciation-rq1/evidence/scorecard_v1/REPORT_VI.md) · [THEO_LOAI.csv](../pronunciation-rq1/evidence/scorecard_v1/THEO_LOAI.csv) · [WAV Replay ENS3](../pronunciation-rq1/evidence/wav_replay_fit_v1/REPORT_VI.md) · [METRICS.csv](../pronunciation-rq1/evidence/wav_replay_fit_v1/METRICS.csv) · [exp6_corpus_manifest.json](../pronunciation-rq1/evidence/exp6_blind_pack/exp6_corpus_manifest.json) · [exp6_rater_phoneme_sheet.csv](../pronunciation-rq1/evidence/exp6_blind_pack/exp6_rater_phoneme_sheet.csv) · [exp6_rater_feedback_sheet.csv](../pronunciation-rq1/evidence/exp6_blind_pack/exp6_rater_feedback_sheet.csv) |

---

## 4. Chương 5 (Mục 5.1–5.4) — Sinh đề đa tác nhân Reading và Grammar (RQ2, 900 lượt)

| Nội dung trong báo cáo | Số liệu / Phạm vi | Bằng chứng mở xem trực tiếp |
| :--- | :--- | :--- |
| **Mục 5.2 & Bảng 5.3** · Tập yêu cầu, lược đồ chuẩn hóa & tổng nguồn lực 900 lượt | `100` Grammar 10 câu, `100` Reading 13 câu, `100` Reading 40 câu × 3 phương án = **900 lượt** (`55.250.631` input, `6.969.753` output, `348.851.689` cache read, tổng `411.072.073` token, **`12,4985 USD`**) | [SP3_METADATA_NORM_REPORT.md](../eval-reports/sp3_metadata_norm_20270101/SP3_METADATA_NORM_REPORT.md) · [MANIFEST.json](../eval-reports/sp3_metadata_norm_20270101/MANIFEST.json) · [experiment_config_600.json](../eval-reports/sp3_metadata_norm_20270101/experiment_config_600.json) · [reading-exam.v1.schema.json](../../services/generation-harness/.generation/contracts/reading-exam.v1.schema.json) · [full40q-blueprints-100.v1.json](../../services/generation-harness/.generation/reading/requests/full40q-blueprints-100.v1.json) |
| **Bảng 5.4, 5.5 & Hình 5.2** · Thực nghiệm Reading 13 câu & 40 câu ($n=100$ mỗi mức) | **Reading 13Q:** A `81/100`, B **`98/100`**, C **`98/100`** (C–B $p=1{,}000$; B–A $p=7{,}63\times 10^{-5}$; chi phí/đạt C gấp `5,17×` B). **Reading 40Q:** A `43/100`, B `66/100`, C **`84/100`** (C–B $p=6{,}43\times 10^{-3}$; C–A $p=2{,}72\times 10^{-8}$; chi phí/đạt C gấp `4,19×` B) | [summary_600.json](../eval-reports/sp3_metadata_norm_20270101/summary_600.json) · [paired_triads_600.csv](../eval-reports/sp3_metadata_norm_20270101/paired_triads_600.csv) · [summary_40q_100.json](../eval-reports/sp3_metadata_norm_20270101/summary_40q_100.json) · [paired_40q_100.csv](../eval-reports/sp3_metadata_norm_20270101/paired_40q_100.csv) · [Hình 5.2](../../report/assets/fig4_3_rq2_tradeoff_pareto.png) |
| **Bảng 5.6 & 5.7** · Thực nghiệm Grammar 10 câu ($n=100$) & tổng hợp 3 quy mô | **Grammar 10Q:** A `96/100`, B **`100/100`**, C **`100/100`** (C–B $p=1{,}000$; chi phí/đạt C gấp `3,47×` B). Gộp 2 dạng ngắn: B & C đạt `198/200` (99,0%), chi phí C gấp `4,63×` B | [arm_summary_600.csv](../eval-reports/sp3_metadata_norm_20270101/arm_summary_600.csv) · [analysis_summary_600.json](../eval-reports/sp3_metadata_norm_20270101/analysis_summary_600.json) · [run_summary_600.json](../eval-reports/sp3_metadata_norm_20270101/run_summary_600.json) |

---

## 5. Chương 5 (Mục 5.5) — Đánh giá thăm dò các phân hệ AI hỗ trợ

| Nội dung trong báo cáo | Số liệu / Phạm vi | Bằng chứng mở xem trực tiếp |
| :--- | :--- | :--- |
| **Bảng 5.8** · Trợ lý hội thoại giọng nói (24 lượt) & Whisper độc lập (151 WAV) | Hoàn tất **`24/24`**, cắt cuối **`0/24`**, TTFA P50 `1.819,3 ms` / P95 `2.369,5 ms`, E2E P50 `1.883,3 ms` / P95 `2.482,2 ms`, WER 16 lượt tổng hợp `0,1890`, gợi nhớ từ khóa `9/12`, chi phí `0,003603 USD`. Whisper `151` WAV: **WER `0,0877`**, CER `0,0388`, P50 `834,28 ms` | [voice_ws_gateway_24turns_rebench.json](../eval-reports/phase3_live_rebench_20261229/voice_ws_gateway_24turns_rebench.json) · [Đợt đo cơ sở trước tinh chỉnh](../eval-reports/voice_ws_gateway_24turns_benchmark.json) · [whisper_wer_results.json](./asr/whisper_wer_results.json) · [WHISPER_WER_REPORT.md](../eval-reports/WHISPER_WER_REPORT.md) |
| **Bảng 5.9** · Truy xuất học liệu lai RAG (20 truy vấn + 8 OOS) | Gộp hai miền: `Recall@1 = 0,550`, `Recall@3 = 0,800`, `Recall@5 = 0,850`, `MRR@5 = 0,6792`; truy nguyên `20/20`, khớp nguồn **`18/20`**, kiểm soát OOS **`8/8`** (ngữ pháp `4/4` cực đại cosin `0,4263`; bài viết `4/4` cực đại `0,5668`) | [rag_eval_results.json](../eval-reports/phase3_live_rebench_20261229/rag_full/rag_eval_results.json) · [RAG_EVAL_REPORT.md](../eval-reports/phase3_live_rebench_20261229/rag_full/RAG_EVAL_REPORT.md) · [grammar_oos_fix_live.json](./ai_campaign_20261221/grammar_oos_fix_live.json) · [Đợt đo 21/12](./ai_campaign_20261221/rag_eval_results.json) |
| **Bảng 5.10** · Chấm bài viết hai giai đoạn (35 bài luận nội bộ) | Hoàn tất **`35/35` (100,0%)** (`15/15` Task 1, `20/20` Task 2), **$\mathrm{MAE}_A = 0,7429$** (Task 1 `0,9333`; Task 2 `0,6000`), lệch ≤ 0,5 điểm `23/35` (`65,7%`), lệch ≤ 1,0 điểm `25/35` (`71,4%`), trích dẫn **`71/140`** tiêu chí (`50,7%`; `71/71` khớp nguồn), P50 `10,14 s` / P95 `15,97 s` | [SP4_WRITING_BENCHMARK_REPORT.md](../eval-reports/sp4_live_rebench_20270101/SP4_WRITING_BENCHMARK_REPORT.md) · [MANIFEST.json](../eval-reports/sp4_live_rebench_20270101/MANIFEST.json) · [writing_eval_results.json](../eval-reports/sp4_live_rebench_20270101/writing_35/writing_eval_results.json) |
| **Bảng 5.11** · Sửa lỗi & giải thích ngữ pháp (36 văn bản nội bộ) | Khớp chặt **`0,3974`** (`12` TP, `18` FP, `19` FN); ERRANT **`0,9006`** (`29/3/4`); giao vùng ký tự **`0,9603`** (`29/1/2`); `1` cảnh báo giả trên `8` văn bản sạch; GEE **`30/30`** đạt cấu trúc trích dẫn | [grammar_eval_results.json](./ai_campaign_20261221/grammar_eval_results.json) · [grammar_gee_review.csv](./ai_campaign_20261221/grammar_gee_review.csv) · [Đợt cơ sở (JSON)](../eval-reports/grammar_eval_results.json) · [Đợt cơ sở (GEE CSV)](../eval-reports/grammar_gee_review.csv) |

---

## 6. Nhật ký kiểm thử tự động toàn hệ thống (12 bộ kiểm thử)

| Phân hệ | Kết quả ghi nhận | Nhật ký mở xem trực tiếp |
| :--- | :--- | :--- |
| Biên dịch toàn giải pháp .NET (`Project_Langfens_Microservice.sln`) | **0 lỗi biên dịch** | [dotnet_build.log](./system_tests/dotnet_build.log) |
| Dịch vụ bài viết (`writing-service.Tests`, PostgreSQL 16) | **12/12 đạt** | [writing_tests_pg16.log](./system_tests/writing_tests_pg16.log) |
| Dịch vụ luyện nói (`speaking-service.Tests`, PostgreSQL 16) | **111 đạt**, 2 bỏ qua, 0 lỗi | [speaking_tests_pg16.log](./system_tests/speaking_tests_pg16.log) |
| Dịch vụ lượt làm bài (`attempt-service.Tests`) | **388/388 đạt** | [attempt_tests.log](./system_tests/attempt_tests.log) |
| Cổng biên YARP (`api-gateway.Tests`) | **11/11 đạt** | [gateway_tests.log](./system_tests/gateway_tests.log) |
| Bảo mật nền tảng (`platform-security.Tests`) | **9/9 đạt** | [security_tests.log](./system_tests/security_tests.log) |
| Dịch vụ suy luận AI (`pytest`) | **408 đạt**, 2 bỏ qua, 0 lỗi | [ai_pytest.log](./system_tests/ai_pytest.log) |
| Kiểm thử đối kháng trợ lý (Red-Team ngoại tuyến) | **20/20 đạt** | [redteam_pinned.log](./ai_campaign_20261221/redteam_pinned.log) |
| Máy chủ bộ sinh đề (`server.test.mjs`) | **20/20 đạt** | [harness_server_test.log](./system_tests/harness_server_test.log) |
| Bộ kiểm thử hồi quy bộ sinh đề (4 nhóm) | **3.544 đạt**, 13 bỏ qua, 0 lỗi | [03_generation_harness_tests.log](./ai_campaign_20261221/03_generation_harness_tests.log) |
| Giao diện Next.js (`tsc --noEmit` + `Vitest`) | **423/423 đạt**, 0 lỗi TypeScript | [fe_tsc_vitest.log](./system_tests/fe_tsc_vitest.log) |
| Kiểm tra cấu hình Docker Compose | **3/3 tệp hợp lệ** | [docker_compose_config.log](./system_tests/docker_compose_config.log) |

---

## 7. Kho mã nguồn, trọng số và phạm vi công bố dữ liệu

- **Mã nguồn máy chủ và bằng chứng thực nghiệm:** <https://github.com/minkhoaa/Project_Langfens_Microservice>
- **Mã nguồn giao diện người dùng (Next.js):** <https://github.com/julynguyen247/langfens-fe-app>
- **Trọng số đầu phân loại phát âm Conformer 18K (Hugging Face):** <https://huggingface.co/minkhoaa/langfens-mdd-koel0-18k-v2>
- **Mô hình nền Koel0 (bên thứ ba, giấy phép AGPL-3.0):** <https://huggingface.co/KoelLabs/xlsr-english-01>

> **Phạm vi công bố dữ liệu:** Để tuân thủ bản quyền của các kho ngữ liệu bên thứ ba (L2-ARCTIC, EpaDB, Speech Accent Archive, TIMIT, video thi thử công khai) và Luật Bảo vệ dữ liệu cá nhân số 91/2025/QH15, kho lưu trữ công bố dữ liệu dẫn xuất, tệp cấu hình, đầu ra đề sinh, kết quả đánh giá và nhật ký kiểm thử, không tái phân phối tệp âm thanh gốc của bên thứ ba.
