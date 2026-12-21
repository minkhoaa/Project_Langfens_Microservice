# RQ1 · Phân tầng đánh giá P2B Conformer trên 487 IELTS Speaking Mock Test theo nhận định trực tiếp của giám khảo

**Ngày phân tầng & đối chiếu: 21/12/2026 (ICT).** Báo cáo này tổ chức lại kết quả chạy thử ngoại tuyến của `p2b_prod_conformer` trên [lô 487 video IELTS Speaking mock test](REPORT_VI.md) (18–19/12/2026) theo nguyên tắc **ưu tiên các video có nhận định trực tiếp của giám khảo sau bài thi làm nhóm đánh giá chính (Tầng 1)** và **giữ các video không có nhận định sau thi làm nhóm tham khảo (Tầng 2)**.

Không chạy lại mô hình, không thay đổi bất kỳ tệp kết quả đã niêm phong nào trong [SHA256SUMS.txt](SHA256SUMS.txt), không dùng nhãn điểm làm đầu vào suy luận.

---

## 1. Quy trình phân tầng & xác minh từ transcript

Từ 487 video lô chính (1.354 phần thi, 89,80 giờ audio), toàn bộ phụ đề/transcript đầy đủ của từng video được rà soát sau mốc kết thúc bài thi (kết hợp chương mục YouTube, mốc kết thúc Part 3 và các câu kết thúc bài thi/mở đầu nhận xét bằng tiếng Anh và tiếng Việt). Các video được phân thành hai tầng tách biệt:

- **Tầng 1 — Nhóm ưu tiên (Có nhận định trực tiếp từ giám khảo): `311 / 487` video (`63,9%`)**, gồm `888` phần thi (`58,47` giờ, `1.300.142 / 1.565.979` âm vị được đánh giá, độ phủ gộp `83,02%`). Trong đó:
  - **272 video** có nhận xét định tính riêng về tiêu chí **Pronunciation / Phát âm**.
  - **238 video** có phần nhận xét nằm sạch ngoài mốc nháp Part 3 (`overlap ≤ 20 giây`); `73` video còn lại có mốc nháp Part 3 kéo trùm sang phần nhận xét giám khảo (`> 20 giây`), được tách riêng trong phân tích độ nhạy.
  - **Lớp xác minh điểm Pronunciation trực tiếp (Lớp 1A): `54` video** (`10,02` giờ audio) được **xác minh thủ công nguyên văn từng câu** là giám khảo tuyên bố rõ điểm **Pronunciation** bằng lời trong phần nhận xét sau thi (gồm **48 video điểm đơn chính xác** như `6.0`, `7.0`, `8.0` và **6 video điểm khoảng hẹp** như `6.0–6.5`, `7.5–8.0` lấy trung điểm; đã loại các câu trích dẫn band descriptor giả định như *"to get a band 7"* hoặc *"band 9 doesn't have to be perfect"*).
- **Tầng 2 — Nhóm tham khảo (Không có nhận định trực tiếp từ giám khảo): `176 / 487` video (`36,1%`)**, gồm `466` phần thi (`31,32` giờ, `677.463 / 814.665` âm vị được đánh giá, độ phủ gộp `83,16%`). Nhóm này gồm các video chỉ phỏng vấn cảm nhận thí sinh sau thi hoặc kết thúc ngay sau Part 3; được giữ riêng làm đối chứng tham khảo, không gộp vào nhóm ưu tiên.

---

## 2. Kết quả chính — Tầng 1 (Ưu tiên) vs Tầng 2 (Tham khảo)

### 2.1. Tổng quan quy mô, độ phủ và tỷ lệ cảnh báo gộp

| Phân tầng | Video | Phần thi | Giờ audio | Âm vị đánh giá / đích | Độ phủ gộp | wPER gộp | wPER trung vị `[Q1; Q3]` | `mean_p` trung vị `[Q1; Q3]` |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| **Lớp 1A — Có điểm Pronunciation từ giám khảo** | **54** | — | **10,02** | — | **83,29%** | — | *(xem Bảng 2.3)* | *(xem Bảng 2.3)* |
| **Tầng 1 — Ưu tiên (có nhận định giám khảo)** | **311** | **888** | **58,47** | **1.300.142 / 1.565.979** | **83,02%** | **23,84%** | **22,58%** `[18,96; 28,58]` | **0,1681** `[0,1414; 0,2164]` |
| ↳ Tầng 1 sạch ranh giới Part 3 (`overlap ≤ 20s`) | 238 | 681 | 41,05 | 887.639 / 1.068.146 | 83,10% | 23,88% | 23,17% `[19,90; 29,16]` | 0,1728 `[0,1464; 0,2220]` |
| ↳ Tầng 1 có nhận xét riêng về Pronunciation | 272 | 776 | 51,39 | 1.142.638 / 1.375.558 | 83,07% | 24,07% | 22,52% `[19,23; 28,62]` | 0,1681 `[0,1432; 0,2166]` |
| **Tầng 2 — Tham khảo (không nhận định giám khảo)** | **176** | **466** | **31,32** | **677.463 / 814.665** | **83,16%** | **28,05%** | **28,18%** `[21,70; 33,84]` | **0,2119** `[0,1632; 0,2573]` |
| *Tổng lô chính (đối chiếu checkpoint 19/12)* | *487* | *1.354* | *89,80* | *1.977.605 / 2.380.644* | *83,07%* | *25,28%* | *24,21% `[19,84; 31,49]`* | *0,1812 `[0,1463; 0,2384]`* |

*Ghi chú số đếm cảnh báo:* Tầng 1 ghi nhận `132.766` thay âm (S), `123.928` bỏ âm (O), `29.759` chèn âm (I). Tầng 2 ghi nhận `86.253` S, `73.568` O, `15.756` I. Độ phủ âm vị ổn định quanh `83,0%–83,3%` ở mọi tầng.

---

### 2.2. Đối chiếu tương quan theo mức độ tinh sạch nhãn và dữ liệu

Khoảng tin cậy 95% (KTC 95%) được ước lượng bằng **2.000 lần bootstrap** ở cấp video (`seed = 20261221`).

| Phân tầng & nhãn đối chiếu | Số video (`n`) | Spearman ρ (`wPER`) | KTC 95% (`wPER`) | Pearson r (`wPER`) | Spearman ρ (`mean_p`) | KTC 95% (`mean_p`) |
|---|---:|---:|---|---:|---:|---|
| **Lớp 1A — Điểm Pronunciation trực tiếp (toàn bộ 54 ca)** | **54** | **−0,7276** | **[−0,8570; −0,5338]** | **−0,7454** | **−0,7059** | **[−0,8553; −0,4936]** |
| ↳ *Kiểm chứng độ nhạy: chỉ lấy điểm đơn chính xác* | *48* | *−0,6928* | *[−0,8459; −0,4751]* | *−0,7479* | *−0,6771* | *[−0,8518; −0,4342]* |
| ↳ *Đối chứng cùng tập con 1A nhưng dùng Speaking tổng* | *52 (46)* | *−0,6269 (−0,5575)* | — | — | — | — |
| **Tầng 1 — Ưu tiên, sạch ranh giới & đủ 3 Part (Speaking)** | **190** | **−0,5475** | **[−0,6337; −0,4465]** | **−0,5419** | **−0,5258** | **[−0,6158; −0,4205]** |
| **Tầng 1 — Ưu tiên, sạch ranh giới Part 3 (Speaking)** | **212** | **−0,4780** | **[−0,5747; −0,3722]** | **−0,4841** | **−0,4598** | **[−0,5596; −0,3489]** |
| **Tầng 1 — Ưu tiên, đủ 3 Part (Speaking)** | **234** | **−0,5044** | **[−0,5980; −0,4036]** | **−0,4882** | **−0,4794** | **[−0,5751; −0,3742]** |
| **Tầng 1 — Ưu tiên, toàn bộ có nhãn (Speaking)** | **267** | **−0,4410** | **[−0,5352; −0,3423]** | **−0,4424** | **−0,4179** | **[−0,5130; −0,3175]** |
| **Tầng 2 — Tham khảo, toàn bộ có nhãn (Speaking)** | **145** | **−0,3716** | **[−0,5074; −0,2154]** | **−0,3438** | **−0,3531** | **[−0,4907; −0,2003]** |
| ↳ *Tầng 2 — Tham khảo, đủ 3 Part (Speaking)* | *98* | *−0,4004* | *[−0,5585; −0,2189]* | *−0,3486* | *−0,3714* | *[−0,5357; −0,1843]* |
| *Toàn bộ lô chính 487 (đối chiếu checkpoint 19/12)* | *412 (332 3P)* | *−0,4404 (−0,4935)* | *[−0,5168; −0,3557]* | *−0,4163* | *−0,4240* | *[−0,5009; −0,3368]* |

**Ba phát hiện quan trọng từ tiến trình phân tầng:**

1. **Tính hợp lệ kết cấu (Construct Validity):** Trên đúng tập con có điểm Pronunciation do giám khảo tuyên bố trực tiếp (`n = 54`), `wPER` đạt tương quan mạnh **Spearman ρ = −0,7276** (**Pearson r = −0,7454**), và giữ vững ở **ρ = −0,6928** (**r = −0,7479**) khi chỉ giữ `48` ca điểm đơn chính xác. Trên cùng các video đó, tương quan với **điểm Pronunciation** cao hơn rõ rệt so với **điểm Speaking tổng** (`−0,7276` vs `−0,6269`; `−0,6928` vs `−0,5575`), cho thấy tín hiệu âm vị của `p2b_prod_conformer` phản ánh đúng tiêu chí phát âm thay vì chỉ bắt chéo năng lực ngôn ngữ chung.
2. **Tác động của độ tin cậy nhãn & ranh giới cắt:** Nhóm ưu tiên có nhận định giám khảo (`Tầng 1`, đủ 3 Part: `ρ = −0,5044`) có tương quan cao hơn rõ rệt so với nhóm tham khảo không có nhận xét giám khảo (`Tầng 2`: `ρ = −0,3716` toàn bộ, `−0,4004` đủ 3 Part). Khi loại tiếp `73` video có mốc nháp Part 3 bị kéo trùm sang phần nhận xét giám khảo (`overlap > 20s`), tương quan trên Tầng 1 đủ 3 Part tăng tiếp từ **−0,5044 lên −0,5475** (`r = −0,5419`).
3. **Tính nhất quán giữa `wPER` và `mean_p`:** Cả hai chỉ số đều giảm đơn điệu theo trình độ và cho hệ số tương quan gần tương đương nhau trên mọi tầng (`wPER` cao hơn nhẹ khoảng `0,015–0,025`).

---

### 2.3. Phân bố tín hiệu mô hình theo bậc điểm

#### Bảng A — Theo điểm Pronunciation do giám khảo tuyên bố trực tiếp (Lớp 1A, `n = 54`)

| Bậc điểm Pronunciation | Video (`n`) | `wPER` trung vị `[Q1; Q3]` | `mean_p` trung vị `[Q1; Q3]` |
|---|---:|---:|---:|
| **4.0–5.5** *(gồm 5.75 khoảng)* | 11 | **36,76%** `[31,51%; 38,71%]` | **0,2720** `[0,2506; 0,2899]` |
| **6.0–6.5** *(gồm 6.25, 6.5 khoảng)* | 13 | **28,91%** `[22,94%; 31,48%]` | **0,2294** `[0,1814; 0,2466]` |
| **7.0–7.5** *(gồm 7.75 khoảng)* | 15 | **22,58%** `[21,40%; 24,86%]` | **0,1712** `[0,1579; 0,1835]` |
| **8.0–9.0** *(gồm 8.5 khoảng)* | 15 | **18,92%** `[18,43%; 21,07%]` | **0,1440** `[0,1337; 0,1630]` |

*(Trên tập điểm đơn chính xác `n = 48`: `4.0–5.5` [n=9] đạt **34,85%**; `6.0–6.5` [n=11] đạt **26,30%**; `7.0–7.5` [n=14] đạt **22,62%**; `8.0–9.0` [n=14] đạt **18,82%**. Khoảng tứ phân vị `[Q1; Q3]` giữa nhóm thấp `4.0–5.5` và nhóm cao `7.0–9.0` tách biệt hoàn toàn, không chồng lấn.)*

#### Bảng B — Theo nhãn Band Speaking: Tầng 1 ưu tiên (`n = 267`) vs Tầng 2 tham khảo (`n = 145`)

| Nhãn Speaking | Tầng 1 — Ưu tiên (`n`) | Tầng 1 `wPER` trung vị `[Q1; Q3]` | Tầng 2 — Tham khảo (`n`) | Tầng 2 `wPER` trung vị `[Q1; Q3]` |
|---|---:|---:|---:|---:|
| **4.0–5.5** | 54 | **28,33%** `[22,55%; 35,61%]` | 39 | 32,22% `[27,38%; 36,90%]` |
| **6.0–6.5** | 76 | **24,13%** `[20,30%; 29,26%]` | 43 | 31,17% `[24,08%; 35,69%]` |
| **7.0–7.5** | 73 | **22,65%** `[18,77%; 27,35%]` | 47 | 25,62% `[19,96%; 29,44%]` |
| **8.0–9.0** | 64 | **20,01%** `[18,06%; 22,35%]` | 16 | 21,66% `[17,92%; 30,22%]` |

*(Ghi chú: trong Tầng 1 sạch ranh giới `n = 212`, trung vị `wPER` lần lượt là **29,40%** → **25,17%** → **23,05%** → **20,08%**.)*

---

## 3. Giới hạn diễn giải bắt buộc khi đưa vào Khóa luận

1. **Vẫn là đánh giá thăm dò ngoài phòng thí nghiệm:** Dù Lớp 1A (`n = 54`) xác minh trực tiếp điểm Pronunciation từ lời giám khảo, đây vẫn là video mock test công khai có một giám khảo/video (không có hai giám khảo chấm mù độc lập theo cùng rubric), chưa kiểm tra trùng thí sinh qua các video và chưa tách hoàn toàn lời giám khảo khỏi lời thí sinh trong 3 Part.
2. **Không quy đổi thành điểm IELTS Band:** Hệ số `ρ = −0,7276` (`r = −0,7454`) chứng minh mối quan hệ nghịch biến mạnh giữa tỷ lệ cảnh báo âm vị của mô hình và đánh giá phát âm của giám khảo, nhưng **không** đủ điều kiện dùng `wPER` để tự động chấm band IELTS Pronunciation (vốn còn phụ thuộc trọng âm, ngữ điệu, nhịp điệu và độ dễ hiểu ở mức siêu đoạn tính).
3. **Không thay thế đánh giá cấp âm vị và phản hồi người học (EXP-6):** Phép đối chiếu này đánh giá độ khớp ở cấp bài nói (video-level), không thay thế phép đo Precision/Recall/F1 trên từng vị trí âm vị hoặc đánh giá tính đúng–rõ–hữu ích của phản hồi trên người học Việt Nam mới.
4. **Ranh giới phân tầng tự động:** Việc tách Tầng 1 (`311`) vs Tầng 2 (`176`) dựa trên quy tắc rà transcript kết hợp xác minh thủ công toàn bộ `54` ca điểm Pronunciation; vùng biên giữa nhận xét ngắn và trò chuyện sau thi có thể còn sai số nhỏ vài video nếu duyệt tay toàn bộ.

---

## 4. Truy nguyên tệp cục bộ & Kiểm tra toàn vẹn SHA-256

Toàn bộ tệp niêm phong gốc trong [SHA256SUMS.txt](SHA256SUMS.txt) và `pinned.sha256` đã được kiểm tra giữ nguyên `OK` 100%. Hai tệp phân tầng mới lưu cục bộ tại `data/mock_collector/real_full_20261218/` (ngoài Git, không công khai ID/transcript video):

```text
c2af14cef72a8bd99b6061945f7eb0be94e8d4b8fe2acb96b9dee2580a20c1db  examiner_stratified_videos.csv
8fdb2db040390410a5bf5b46ad8a233ae2602f19b42d934f93e0196a31828b28  examiner_stratified_analysis.json
```
