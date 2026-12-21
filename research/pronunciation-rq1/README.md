# RQ1 — Nghiên cứu chẩn đoán lỗi phát âm có phản hồi

**Bàn giao nghiên cứu, 27/11/2026 — không phải tích hợp hoặc cấu hình production.** Giữ nguyên luồng chấm Speaking hiện có của Langfens. Hệ được nghiên cứu trên **câu tiếng Anh đọc theo văn bản có tham chiếu**, không thay điểm IELTS Speaking và không áp dụng trực tiếp cho hội thoại tự do.

**Thử nghiệm riêng trên lời nói tự do (19/12/2026):** [P2B Conformer trên 487 video thi thử IELTS Speaking](evidence/ielts_mock_20261219/REPORT_VI.md). Kết quả thăm dò theo video, không phải kiểm định khả năng chấm band IELTS.

## Cấu hình đã chốt

- **ENS3 `S0_clean_ens3_o5_o4`:** một lượt Koel/XLSR‑53 CTC đóng băng, căn chỉnh CTC–Viterbi theo âm chuẩn, ba head `SingleFactorV2 (iso_no_hwin)` cùng dùng đặc trưng. O5 trung bình xác suất; O4 hiệu chỉnh Platt riêng cho khe chèn. Ngưỡng Cal cố định: đích `0,35`, tỷ lệ O `0,50`, khe `0,38`.
- **Giao diện nghiên cứu:** WAV mono 16 kHz + chuỗi ARPAbet 39 âm → `N` vị trí `C/S/O`, `N+1` khe `N/I`. Không tự sinh chuỗi tham chiếu, không biến các cờ âm vị thành điểm band. `realized_top1` không đủ căn cứ để khẳng định người học đã phát ra âm nào.
- **Feedback v2:** lớp luật, không có model/trọng số riêng. Phạm vi demo là `/t,d/` sau nguyên âm cuối từ. ENS3 gọi C thì không nhắc; S/O chưa xác minh thì mời nghe và đọc lại cả từ, không khẳng định mất/thay âm. Nhánh sửa cụ thể và biến thể hợp lệ cần bằng chứng độc lập; không lấy nhãn corpus hoặc điểm ENS3 để bật nhánh đó. [Mã tham chiếu rút từ bộ luật đã thử](feedback_v2_reference.py) chỉ để đọc/thử offline, không được import bởi dịch vụ.
- **Artifact gốc:** [repo nghiên cứu tại `f220461`](https://github.com/minkhoaa/l2-english-phoneme-mdd/tree/f220461) · [hồ sơ milestone](https://github.com/minkhoaa/l2-english-phoneme-mdd/blob/f220461/research/KOEL_ENS3_SCORECARD_20261126_v1/MILESTONE_VI.md) · [engine và bundle](https://github.com/minkhoaa/l2-english-phoneme-mdd/tree/f220461/deploy/koel_ens3_mdd). SHA‑256 của bundle: `44a978287b5d2e301688ee9a7f1cb9c222a93a2d371a607955ab8ff8b62042cf`. Bundle chứa ba head/policy, không chứa Base Koel; cần code nghiên cứu phụ trợ và Koel cục bộ đúng phiên bản để tái lập. Không nhân bản trọng số trong repo Langfens.

## Bằng chứng và quyết định

| Bằng chứng | Kết quả và cách dùng |
|---|---|
| [Scorecard](evidence/scorecard_v1/REPORT_VI.md) và [WAV replay](evidence/wav_replay_fit_v1/REPORT_VI.md) | Strict micro-F1: Held‑6 `66,24%`, EpaDB TEST `69,02%`, lát tự phát ngoài Fit/Cal `64,83%`, SAA‑27 `43,92%`. Replay khớp `139.996/139.996` quyết định archive. Tách từng tập; replay là kiểm tái lập, không phải test mới. Tách người của head không chứng minh backbone chưa gặp dữ liệu. |
| [Biên nhận bundle](evidence/BUNDLE_CARD.json) và [kiểm tra đóng gói](evidence/DEPLOY_VERIFICATION.json) | Parity WAV và độ trễ đo trên phần cứng nghiên cứu, không phải SLA API. |
| Feedback v2 trên Flow 1 | Kiểm trên 263 WAV / 387 vị trí qua ba nhóm riêng. Cal ngoài Fit: V1 có 4 lời sửa cụ thể khớp nhãn và 6 sai; V2 không phát lời sửa cụ thể, chuyển sang mời nghe lại ở 16 vị trí (7 vị trí C). Đây là đánh đổi độ phủ với rủi ro sửa sai, không phải tăng độ chính xác model. |
| Thử head Feedback riêng | 81 ứng viên Fit, giữ riêng từng người khi kiểm: V1 chốt `0,70` có 6 lời sửa khớp/1 sai, logistic `5/2`, MLP `5/1`. Không chọn MLP; không train thêm trên tập này. |
| Tự rà lời nhắc | Một người chấm, 11/12 ca có nhãn tự nghe; 8 lời nhắc đều được chấm `2/2` về đúng, rõ, phù hợp; 3 ca không nhắc không tính điểm. Có hướng dẫn thang điểm trong khi điền. Chỉ minh họa cách rà lời nhắc, không phải gold âm vị, xác nhận EXP‑6 hoặc đo tiến bộ của người học. |

Nguồn đầy đủ vẫn ở workspace nghiên cứu `Pronunciation-Dataset-220K`: `research/PRONUNCIATION_FEEDBACK_PILOT_20261125_v1/` (Feedback v2, replay) và `research/EXP6_FEEDBACK_EVIDENCE_20261127_v1/` (dataset head, thử nghiệm MLP, chuẩn và phiếu tự rà). Hồ sơ chuyển sang đây chỉ giữ số liệu tổng hợp; không chứa bản thu, phiếu người dùng, nhãn chi tiết hoặc dự đoán từng vị trí.

## Khi triển khai sau

1. Chọn luồng luyện đọc có câu tham chiếu; giải quyết G2P/biến thể hợp lệ và ánh xạ âm về đúng từ trước khi hiển thị nhận xét.
2. Đóng gói engine, phụ thuộc, trọng số và kiểm parity với bản nghiên cứu trước khi thay bất cứ luồng nào. Tách kết quả chẩn đoán âm vị khỏi điểm Speaking hiện có.
3. Giữ nhắc thận trọng theo V2; chỉ đưa lời sửa cụ thể khi có nguồn bằng chứng đủ tin cậy. Chuẩn xác nhận EXP‑6 yêu cầu người Việt và câu mới, nhãn mù độc lập, niêm phong dự đoán trước ghép; chấm nội dung thực sự hiển thị riêng. Bằng chứng hiện tại **không** xác nhận chất lượng lời sửa cụ thể trên người học mới.

Đợt bàn giao này không sửa API, migration, cấu hình khởi động, dịch vụ, frontend hay đường chấm điểm hiện tại.

---

## Cập nhật hoàn tất nghiên cứu & tích hợp Phase 2 Wave P2-B (14–15/12/2026) — `langfens-mdd-koel0-18k-v2`

- **Trạng thái (15/12/2026):** **Nghiên cứu Phase 2 Wave P2-B (`18,106` clips thật, gồm `2,065` clips tiếng Anh giọng Việt) đã hoàn tất và đã được wire, bật mặc định (`p2b_prod_conformer`) vào toàn stack Langfens** (`services/ai-service/` tại commit `93ff66d` + bản bật mặc định trên `AppHost/Program.cs`, `deploy/compose*.yaml`, `deploy/envs/ai.env` và Frontend `langfens-fe-app`). Có thể chuyển sang `p2b_e2e_u16` hoặc rollback tức thì về `ens3` qua biến môi trường `PRONUNCIATION_ENGINE` (không cần sửa code); xem runbook tại [P2B.md](../../services/ai-service/P2B.md).
- **Hugging Face Model Hub (Public, đã xác thực SHA-256 `17/17` file):** [`minkhoaa/langfens-mdd-koel0-18k-v2`](https://huggingface.co/minkhoaa/langfens-mdd-koel0-18k-v2) (`commit 3763ecfae34e38ec8b84ac23f91f14f919882f8d`, không nhân bản trọng số `.pt` vào Git).
- **Hồ sơ bằng chứng Clean-Room Benchmark #21:** [REPORT_VI.md](evidence/p2b_koel0_18k_v2/REPORT_VI.md) · [BUNDLE_CARD.json](evidence/p2b_koel0_18k_v2/BUNDLE_CARD.json) · [BENCH21_SUMMARY.json](evidence/p2b_koel0_18k_v2/BENCH21_SUMMARY.json) · [SHA256SUMS.txt](evidence/p2b_koel0_18k_v2/SHA256SUMS.txt).
- **Kết quả chính (Single-`Koel0`, 1 backbone duy nhất, Pure FP32, cold-reload parity `0.00e+00`, Stella 49s `1.150s / 1,465 MiB` VRAM):**
  - `langfens-mdd-koel0-head-conformer-d384-18k` (`111.3 MB`, **mặc định `p2b_prod_conformer`**, SHA-256 `309fb048416c...`): **`held6 = 67.38%`** (`+1.14 [+0.44,+1.97]` vs `ENS3`, vượt Teacher 18-Fam cũ `W8_Tier3 67.01%`), **`mSOI = 67.56%`**, **`I = 65.06%`**, **`timit_core = 0.2292 FA/utt`**.
  - `langfens-mdd-koel0-e2e-u16-18k` (`430.2 MB`, tùy chọn `p2b_e2e_u16`, SHA-256 `bdf4d7db9d93...`): **`timit_core = 0.1406 FA/utt`** (`-75%` vs `ENS3`, `-40%` vs P2A 5-seed), **`spont_h6 = 66.60%`** (bản 2-seed `u16+u12` đạt **`67.11%`**, `epadb = 70.15%`, `saa27 = 44.77%`).
  - `Single-Koel0 FullSuite (0DOF)`: **`held6 = 67.36%` | `mSOI = 67.26%` | `I = 64.21%` | `epadb = 69.92%` | `timit_core = 0.1979`**.
  - Grand Cross-Wave Frontier: kỷ lục mới **`mSOI = 68.21%` / `I = 65.41%`** (`Grand_B21_NestedOOF`), **`O = 72.05%` / `swaps = 213`** (`Grand_B21_Anchor60`), và thắng có ý nghĩa `CTRL_B20` trên cả 3 tập ngoài miền (`Grand_B21_MultiDomain`: `ep 70.15%`, `saa 44.87%`, `sp 66.54%`, `tc 0.1719`).
- **Kiểm định tích hợp & phạm vi còn lại (15/12/2026):** `ai-service` pytest `373 passed, 2 skipped`; `AppHost` build `0 errors`; HTTP smoke `POST /internal/pronunciation/analyze` với mặc định mới trả `200 OK` (`1006.56 ms` CPU, `issue_sources = ['p2b_prod_conformer']`). Bước xác nhận chất lượng trên người học Việt Nam thực tế (**Protocol H1 / EXP-6** và E2E trình duyệt `G1.3`) vẫn là cổng nghiệm thu bắt buộc tiếp theo.
