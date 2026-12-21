# Báo Cáo Chốt Quyết Định Mô Hình Phase 2 Wave P2-B — `langfens-mdd-koel0-18k-v2`

> **Quyết định nghiên cứu (14/12/2026) · Cập nhật tích hợp (15/12/2026): ĐÃ WIRE & BẬT MẶC ĐỊNH `p2b_prod_conformer` vào toàn stack Langfens (`services/ai-service/`, `AppHost`, `deploy/compose*.yaml`, FE `langfens-fe-app`); giữ rollback tức thì về `ens3` hoặc chuyển `p2b_e2e_u16` qua `PRONUNCIATION_ENGINE`.**
> - **Model Hub chính thức (Public, đã xác thực SHA-256 `17/17` file):** [`minkhoaa/langfens-mdd-koel0-18k-v2`](https://huggingface.co/minkhoaa/langfens-mdd-koel0-18k-v2) (commit `3763ecfae34e38ec8b84ac23f91f14f919882f8d`)
> - **Biên nhận cấu hình & mã băm:** [BUNDLE_CARD.json](BUNDLE_CARD.json) · [BENCH21_SUMMARY.json](BENCH21_SUMMARY.json) · [SHA256SUMS.txt](SHA256SUMS.txt) · [Runbook triển khai `P2B.md`](../../../../services/ai-service/P2B.md)
> - **Xác thực Clean-Room:** Toàn bộ 31 ứng viên Benchmark #21 khóa ngưỡng `Watchdog430` trên `cal (635)` + `sxsi_240 (240)` và niêm phong SHA-256 **trước khi** giải nén `eval_gold` (`eval_gold_sha256 = f496efbb7736a6ed3bbd4f6918cd18cf205505a01f9717f04ed7c121e53ed22a`), xóa sạch bản giải nén tạm ngay trong `finally:`. Không rò rỉ `HELD6` hay `PROTECTED`, không chứa trọng số `.pt` hay dữ liệu `eval_gold` trong Git.
> - **Lưu ý triển khai:** Điểm Clean-Room offline PASS và smoke test HTTP local (`373 passed` pytest, `200 OK` `1006.56 ms` CPU) xác nhận đường tích hợp kỹ thuật, **không thay thế** đánh giá shadow/canary trên âm thanh người học Việt Nam thực tế (**EXP-6 / H1**) trước khi chốt phát hành đại trà.

---

## 1. Tóm Tắt Quyết Định & Các Kỷ Lục Đạt Được

Bộ mô hình **Phase 2 Wave P2-B (`18,106` clips thật: `5,288` human-gold + `12,818` real unlabeled L2 gồm `2,065` clips tiếng Anh giọng Việt)** được chốt làm mô hình mục tiêu thế hệ mới (thay thế ENS3 / `W8_Student` cũ ở giai đoạn wire tiếp theo):

1. **Single-`Koel0` Production Head (`langfens-mdd-koel0-head-conformer-d384-18k-fp32.pt`, `111.3 MB`, 1 backbone duy nhất):**
   - Đạt **`held6 = 67.38%` | `mSOI = 67.56%` | `I = 65.06%`** — thắng có ý nghĩa thống kê `ENS3` (**`+1.14 [+0.44, +1.97]`** trên `held6`, **`+0.52 [+0.09, +0.99]`** trên `epadb_test`), vượt `W8_Student` cũ **`+0.64 pp`**, và **vượt cả Teacher 18-family Multi-BB Phase 1 (`W8_Tier3 67.01%`)** dù nhẹ hơn >10×!
2. **Single-`Koel0` E2E Noisy-Student (`langfens-mdd-koel0-e2e-u16-18k-fp32.pt`, `430.2 MB`, 1 backbone duy nhất):**
   - Giảm **`-40.0%`** báo động giả tiếng Anh bản xứ so với P2A 5-seed (`timit_core`: `0.2344 → 0.1406 FA/utt`, **`-75.0%`** so với `ENS3 0.5625` — **thấp nhất lịch sử toàn dự án**!).
   - Tăng mạnh nói tự phát **`spont_h6 = 66.60%`** (`u16` đơn, `+1.29 pp` vs P2A) và **`67.11%`** (bản 2-seed `u16+u12`, **`+1.95 [+0.45, +5.06]`** vs `CTRL_B20`, vượt cả `CTRL_W15A 65.95%`).
   - **Stella 49s deployment audit (Pure FP32 trên 1× T4):** `1,465.4 MiB` peak VRAM allocated (`1,612.0 MiB` reserved), độ trễ **`1.150s`** (~42× thời gian thực), `0` stitching holes.
3. **Single-`Koel0` FullSuite (`E2E + 3 Prod Heads`, 0DOF, vẫn chỉ 1 dòng backbone `Koel0`):**
   - Cân bằng toàn diện: **`held6 = 67.36%` | `mSOI = 67.26%` | `I = 64.21%` | `epadb = 69.92%` | `saa27 = 43.94%` | `spont = 65.13%` | `timit_core = 0.1979`**.
4. **Kỷ lục toàn hệ thống (Research / Ensemble Frontier `Bench #21`):**
   - **Pure Phase 2 (0% Phase 1):** nhảy liên tục **`65.88% (TG V1) → 66.91% (TG V2) → 67.60% (P2B SuperTeacher 18K)`** (`+1.72 pp`), phá kỷ lục `/R/ = 70.48%` (`PureP2_B21`) và `/OW/ = 54.42%` (`P2B_MB_Interleaved_18K`).
   - **`Grand_B21_NestedOOF_SymGuard`:** lập kỷ lục mới **`mSOI = 68.21%`** và **Insertion `I = 65.41%`**.
   - **`Grand_B21_Anchor60_P2B25_P2V215_SymGuard`:** lập kỷ lục mới **Omission `O = 72.05%`** và **`swaps = 213`** (`held6 = 68.46%`, hòa thống kê với đỉnh `CTRL_B20 68.53%`: `Δ = -0.07 [-0.43, +0.33]`).
   - **`Grand_B21_MultiDomain_8E2E_P2B_W15A_SymGuard`:** thắng có ý nghĩa thống kê `CTRL_B20 (68.53%)` trên **cả 3 cohort ngoài miền** (`epadb = 70.15% [+0.54]`, `saa27 = 44.87% [+0.80]`, `spont_h6 = 66.54% [+1.38]`, `timit_core = 0.1719`).

---

## 2. Thông Số Kỹ Thuật & Danh Mục Checkpoint Trên Hugging Face (`Pure FP32`, Parity `0.00e+00`)

| Đường dẫn trên `minkhoaa/langfens-mdd-koel0-18k-v2` | Vai trò | Kiến trúc & Feature Bank | Tham số | Dung lượng | Seed / SWA | Ngưỡng `Watchdog430` `(τ_t, τ_g)` |
| :--- | :--- | :--- | :---: | :---: | :---: | :---: |
| `checkpoints/e2e/langfens-mdd-koel0-e2e-u16-18k-fp32.pt` | **Flagship E2E** (ít FA nhất, nói tự phát) | Koel0 L16–23 unfrozen + Dual-Trellis (`d=320`) | `107.52M` trainable (`~318M` tổng) | `430.2 MB` | 1× 5 ep SWA | `(0.40, 0.41)` `gcal=(1.582,-3.635)` |
| `checkpoints/e2e/langfens-mdd-koel0-e2e-u12-18k-fp32.pt` | **Flagship E2E Deep** (đa giọng `saa27`) | Koel0 L12–23 unfrozen + Dual-Trellis (`d=320`) | `157.90M` trainable (`~318M` tổng) | `631.7 MB` | 1× 5 ep SWA | `(0.33, 0.37)` `gcal=(1.574,-3.714)` |
| `checkpoints/prod_heads/langfens-mdd-koel0-head-conformer-d384-18k-fp32.pt` | **Flagship Prod Head #1** (đọc bài & chèn âm) | Conformer `d=384` (`k0_prod`: `138d / 66d`) | `9.20M`/seed (`27.59M` ens) | `111.3 MB` | 3× 16 ep SWA | `(0.38, 0.26)` `gcal=(1.055,-2.231)` |
| `checkpoints/prod_heads/langfens-mdd-koel0-head-interleaved-d320-18k-fp32.pt` | **Flagship Prod Head #2** | Interleaved `d=320` (`k0_prod`: `138d / 66d`) | `4.25M`/seed (`21.24M` ens) | `85.9 MB` | 5× 14 ep SWA | `(0.36, 0.29)` `gcal=(0.985,-1.871)` |
| `checkpoints/prod_heads/langfens-mdd-koel0-head-bigru-d384-18k-fp32.pt` | **Flagship Prod Head #3** (nhẹ/nhanh nhất) | BiGRU `d=384` (`k0_prod`: `138d / 66d`) | `2.30M`/seed (`11.48M` ens) | `46.8 MB` | 5× 13 ep SWA | `(0.36, 0.36)` `gcal=(1.000,-2.037)` |
| `checkpoints/research_multibb/*` (5 heads) | Research 7-BB / 3-BB (`Compact-180`) | Interleaved / Hyb / Conformer / BiGRU / Ens3 | `1.63–6.43M`/seed | `254.2 MB` tổng | 3–5 seeds SWA | Lưu trong `BENCH21_SUMMARY.json` |

---

## 3. Bảng Kết Quả Clean-Room Benchmark #21 (6 Cohorts, Watchdog430)

### 3.1. Deployable Single-`Koel0` Mới vs Baselines Cũ

| Mô hình | `held6` | `mSOI` | `S` | `O` | `I` | `sw`↓ | `epadb` | `saa27` | `spont` | `timit_core`↓ | `ct`↓ |
| :--- | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: |
| *Baseline:* `ENS3` (3-BB) | 66.24 | 63.24 | 65.88 | 69.59 | 54.25 | 246 | 69.02 | 43.92 | 64.83 | 0.5625 | — |
| *P1 Student:* `W8_Student_LP50_DKD_5seed` | 66.74 | 66.39 | 65.93 | 70.26 | 62.98 | 217 | 69.86 | 42.60 | 65.58 | 0.2708 | — |
| *P1 Teacher:* `W8_Tier3_18Fam_LogOp` (18-Fam!) | 67.01 | 67.01 | 66.13 | 70.54 | 64.35 | 223 | 69.88 | 43.41 | 66.21 | 0.2292 | — |
| *P2A E2E:* `P2A_E2E_Koel0_All5Seed` (5-seed) | 65.64 | 61.53 | 65.40 | 69.30 | 49.88 | 257 | 70.27 | 44.09 | 65.31 | 0.2344 | 0.58% |
| **MỚI:** `P2B_E2E_Koel0_U16_Single_18K` (`430 MB`) | 65.64 | 60.00 | 65.42 | 69.91 | 44.67 | 239 | 70.05 | 44.03 | 66.60 | **0.1406** | 0.36% |
| **MỚI:** `P2B_E2E_Koel0_U12_Single_18K` (`632 MB`) | 64.78 | 57.84 | 64.68 | 69.14 | 39.70 | 266 | 69.92 | **44.91** | 65.53 | 0.1875 | 0.58% |
| **MỚI:** `P2B_E2E_Koel0_All2Seed_18K_0DOF` | 65.49 | 61.37 | 65.02 | 70.00 | 49.09 | 250 | **70.15** | 44.77 | **67.11** | 0.1667 | 0.58% |
| **MỚI:** `P2B_Prod_SingleKoel0_BiGRU_d384_18K` (`47 MB`) | 67.03 | 65.86 | 66.11 | 71.36 | 60.12 | 239 | 69.60 | 43.25 | 64.44 | 0.2135 | 0.36% |
| **MỚI:** `P2B_Prod_SingleKoel0_Inter_d320_18K` (`86 MB`) | 67.34 | 67.53 | 66.20 | **71.49** | 64.91 | 231 | 69.56 | 43.98 | 64.37 | 0.2292 | 0.36% |
| **MỚI:** `P2B_Prod_SingleKoel0_Conf_d384_18K` (`111 MB`) | **67.38** | **67.56** | 66.22 | 71.41 | **65.06** | 231 | 69.54 | 43.68 | 63.78 | 0.2292 | 0.44% |
| **MỚI:** `P2B_Prod_SingleKoel0_FullSuite_0DOF` | 67.36 | 67.26 | 66.35 | 71.23 | 64.21 | **229** | 69.92 | 43.94 | 65.13 | 0.1979 | 0.36% |
| **MỚI:** `P2B_Prod_SingleKoel0_FullSuite_SymGuard` | **67.38** | 67.22 | **66.47** | 70.97 | 64.21 | 238 | 69.80 | 43.70 | 65.34 | 0.2188 | 0.44% |

### 3.2. Research Multi-BB & Grand Cross-Wave Frontiers

| Mô hình | `held6` | `mSOI` | `S` | `O` | `I` | `sw`↓ | `/R/` | `/OW/` | `epadb` | `saa27` | `spont` | `tc`↓ |
| :--- | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: |
| `CTRL_W15A` (Phase 1 Champion) | 68.37 | 67.83 | 67.67 | 71.72 | 64.10 | 217 | 69.30 | 51.18 | 69.59 | 42.74 | 65.95 | 0.2083 |
| `CTRL_B20_NestedOOF` (Bench #20 Champion) | **68.53** | 68.11 | **67.79** | 71.95 | 64.58 | 216 | 69.95 | 50.00 | 69.62 | 44.07 | 65.16 | 0.1771 |
| `P2B_SuperTeacher_18K_8Model_SymGuard` (0% P1) | 67.60 | 66.86 | 66.81 | 71.26 | 62.50 | 241 | 70.22 | **52.90** | 69.68 | 44.61 | 65.84 | 0.2031 |
| `PureP2_B21_P2B18K_x_P2V2_NestedOOF_SymGuard` (0% P1) | 67.50 | 67.45 | 66.54 | 71.23 | 64.58 | 236 | **70.48** | 49.50 | 69.87 | 44.33 | 65.66 | 0.2031 |
| `Grand_B21_P2B18K_x_P2V2_x_P1_NestedOOF_SymGuard` | 68.31 | **68.21** | 67.46 | 71.75 | **65.41** | 222 | 68.67 | 51.11 | 69.70 | 43.99 | 65.39 | 0.1875 |
| `Grand_B21_Anchor60_P2B25_P2V215_SymGuard` | 68.46 | 67.61 | 67.75 | **72.05** | 63.02 | **213** | 70.04 | 50.68 | 69.59 | 44.11 | 65.50 | 0.1771 |
| `Grand_B21_MultiDomain_8E2E_P2B_W15A_SymGuard` | 68.25 | 67.69 | 67.47 | 71.92 | 63.69 | 220 | 68.81 | 50.49 | **70.15** | **44.87** | **66.54** | **0.1719** |

---

## 4. Trạng Thái Tích Hợp & Các Bước Xác Nhận Tiếp Theo (`15/12/2026`)

1. **[ĐÃ XONG — `93ff66d` + bản bật mặc định `14/12`]:** Đã tích hợp `services/ai-service/app/services/p2b_runtime/` (`p2b_prod_conformer` mặc định, tùy chọn `p2b_e2e_u16`, rollback `ens3`), script tải & xác thực SHA-256 `scripts/download_p2b_koel0_models.py`, bind mount `:ro` trên `AppHost/Program.cs` & `deploy/compose*.yaml`, cùng cập nhật hiển thị `Word IPA` và provenance trên `langfens-fe-app`.
2. **[ĐÃ XONG — Kiểm định kỹ thuật]:** Giữ tách biệt kết quả chẩn đoán âm vị khỏi điểm IELTS Speaking band; `services/ai-service` pytest `373 passed, 2 skipped` (gồm parity & runtime tests tại `tests/test_p2b_runtime.py`), `AppHost` build `0 errors`, và smoke test HTTP thật `POST /internal/pronunciation/analyze` trả `200 OK` (`1006.56 ms` CPU, `versions.model = langfens-mdd-koel0-head-conformer-d384-18k-fp32`).
3. **[TIẾP THEO — Xác nhận người thật]:** Chạy kiểm định trên âm thanh học viên Việt Nam thực tế (**Protocol H1 / EXP-6** và E2E trình duyệt `G1.3`) để xác nhận chất lượng sư phạm ngoài phòng thí nghiệm trước ngày bảo vệ.
