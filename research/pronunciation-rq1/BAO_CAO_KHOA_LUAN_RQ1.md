# Langfens — Phát hiện và chẩn đoán lỗi phát âm tiếng Anh ở cấp âm vị

**Hồ sơ viết khóa luận · RQ1 · Số liệu đến ngày 16/12/2026**

**Mô hình được đánh giá:** P2B Conformer (`p2b_prod_conformer`) · **Phạm vi:** đánh giá ngoại tuyến và kiểm chứng tích hợp kỹ thuật.

> **Cách dùng:** Phần I–IV là bản thảo cho các chương của khóa luận. Phụ lục A giải thích nguồn số liệu và cách kiểm tra. Phụ lục B là phiếu thu kết quả IELTS Speaking, chưa điền số. Phụ lục C liệt kê minh chứng còn thiếu. Số thứ tự bảng chỉ có giá trị trong tài liệu này. Dấu chấm phân cách hàng nghìn, dấu phẩy phân cách phần thập phân; **đpt** là điểm phần trăm.

## Tóm tắt kết quả có thể đưa vào báo cáo

Nghiên cứu đánh giá khả năng phát hiện và phân loại ba dạng lỗi phát âm tiếng Anh: thay âm, bỏ âm và chèn âm. Trong thí nghiệm lựa chọn mô hình, P2B Conformer đạt Strict F1 cao hơn mô hình đối chứng ENS3 lần lượt 1,14 và 0,52 điểm phần trăm trên L2-ARCTIC Held-6 và EpaDB TEST. Tuy nhiên, kết quả trên nhóm nói tự phát thấp hơn ENS3. Sau khi tích hợp vào Langfens, nhóm chạy lại mô hình từ âm thanh gốc với chuỗi âm vị tham chiếu, thực hiện 7.159 lượt suy luận trên 7.109 tệp WAV khác nhau. Mô hình đạt Strict F1 **67,40% trên Held-6**, **69,56% trên EpaDB TEST**, **63,60% trên nhóm nói tự phát giữ riêng** và **43,74% trên SAA-27**. Chênh lệch lớn nhất giữa các chỉ số F1 đối chiếu với thí nghiệm trước là 0,18 điểm phần trăm. Kết quả cho thấy hệ thống tái lập được các chỉ số nghiên cứu ở mức gần với bản gốc, nhưng chất lượng chẩn đoán thay đổi theo tập dữ liệu. Thí nghiệm chưa xác nhận khả năng quy đổi kết quả thành điểm IELTS hoặc tác động của phản hồi đến tiến bộ của người học.

| Câu hỏi khi viết | Dùng số liệu nào? | Không dùng thay thế bằng |
|---|---|---|
| Vì sao chọn Conformer? | So sánh các mô hình trong **cùng Benchmark #21**, bảng 2–3 | So mô hình cũ với một lượt chạy khác điều kiện |
| Mô hình tích hợp hiện làm được gì? | Kết quả **chạy lại từ WAV** ngày 16/12, bảng 4–9 | Điểm cao nhất của một mô hình khác trong cùng gói |
| Kết quả có tái lập không? | So **cùng Conformer** qua hai lần đo, bảng 10 | Gọi mức chênh 0,02 đpt là tiến bộ do huấn luyện |
| Có phù hợp với người học Việt Nam không? | Bảng 8 và đánh giá trên người mới khi có | Suy rộng từ 149 câu của một người |
| Có phù hợp với IELTS Speaking không? | Phiếu thí nghiệm ở phụ lục B, sau khi có kết quả | F1 âm vị, điểm SpeechOcean hoặc điểm Speaking tổng thay cho Pronunciation |

---

## I. Mục tiêu và phạm vi nghiên cứu · Chương 1–2

### 1. Bài toán

Nhận dạng tiếng nói tự động (ASR) trả lời câu hỏi *người học nói từ nào*. Phát hiện và chẩn đoán lỗi phát âm (Mispronunciation Detection and Diagnosis, MDD) trả lời câu hỏi *vị trí âm nào khác với cách phát âm tham chiếu và khác theo dạng nào*. Hai nhiệm vụ có thể cho kết quả khác nhau: một hệ thống ASR vẫn có thể nhận dạng đúng một từ dù người học bỏ một phụ âm cuối.

Với một bản thu và chuỗi tham chiếu gồm **N âm vị**, mô hình đưa ra hai nhóm quyết định:

- **N vị trí âm đích:** `C` — không cảnh báo; `S` — nghi thay âm; `O` — nghi bỏ âm.
- **N + 1 khe** trước, giữa và sau các âm đích: `N` — không chèn; `I` — nghi chèn thêm âm.

Ví dụ minh họa: với từ *cat* có chuỗi `/k æ t/`, bỏ âm cuối là lỗi O tại `/t/`, thay âm cuối là S tại cùng vị trí, còn thêm một nguyên âm sau `/t/` là I ở khe cuối. Dự đoán S không tự xác định người học đã thay bằng âm nào. Một biến thể giọng hợp lệ cũng không mặc nhiên là lỗi.

### 2. Câu hỏi nghiên cứu và minh chứng

1. **Khả năng chẩn đoán:** so với ENS3, P2B Conformer thay đổi khả năng xác định đúng vị trí và loại lỗi, cũng như số cảnh báo trên tiếng nói bản ngữ như thế nào?
2. **Khả năng tái lập:** khi sử dụng lại trọng số và ngưỡng đã khóa, kết quả từ bộ xử lý tích hợp trong Langfens chênh lệch bao nhiêu so với bản nghiên cứu?
3. **Khả năng ứng dụng:** kết quả thay đổi ra sao giữa đọc có tham chiếu, nói tự phát và các nhóm tiếng mẹ đẻ? Phản hồi có đúng, dễ hiểu và hữu ích với người học Việt Nam mới không?

Hai câu hỏi đầu có số liệu đối chiếu. Câu hỏi thứ ba mới có bằng chứng theo tập dữ liệu; phần chất lượng phản hồi cần đánh giá độc lập trên người học.

## II. Dữ liệu, mô hình và phương pháp · Chương 3–4

### 1. Kiến trúc và phạm vi đo

**Luồng được đo:** WAV mono 16 kHz + chuỗi âm vị tiếng Anh tham chiếu → chuẩn hóa âm thanh → trích đặc trưng bằng Koel0 → căn chỉnh CTC–Viterbi → phân loại bằng Conformer → áp dụng ngưỡng đã khóa → trả nhãn tại từng âm và khe.

Mô hình dùng bộ 39 âm vị ARPAbet. Bộ trích đặc trưng Koel0 được giữ cố định. Phần phân loại Conformer có chiều ẩn 384, tổng hợp dự đoán của ba lần huấn luyện với hạt giống ngẫu nhiên 42, 137 và 2026. Ba bộ tham số nằm trong **một tệp trọng số**. Kích thước 111,31 MB chỉ tính phần phân loại, chưa gồm Koel0. Đợt chạy lại dùng một cấu hình duy nhất, không chuyển sang cấu hình dự phòng. [Nguồn M1, M2]

Mô hình đối chứng ENS3 của Langfens cũng sử dụng một lượt trích đặc trưng Koel, với ba đầu phân loại dùng chung đặc trưng. Vì vậy, không thể suy ra rằng việc thay ENS3 bằng Conformer làm giảm số mô hình nền từ ba xuống một. Lý do lựa chọn được đánh giá bằng các chỉ số ở bảng 2–3. [Nguồn M3]

**Phân biệt hai tình huống sử dụng.** Khi luyện đọc, hệ thống có văn bản đích. Khi nói tự do, văn bản có thể được suy ra từ ASR; một từ bị nhận dạng sai có thể làm thay đổi cả chuỗi âm tham chiếu. Trong thí nghiệm từ WAV, kể cả nhóm nói tự phát, chuỗi âm đã được cung cấp. Do đó đây là phép đo bộ chẩn đoán âm vị, không phải phép đo toàn bộ quá trình từ micro, nhận dạng lời nói đến phản hồi trên giao diện.

### 2. Dữ liệu phát triển và cách bảo vệ tập đánh giá

**Bảng 1. Thành phần dữ liệu phát triển Wave P2-B theo hồ sơ mô hình [M1]**

| Thành phần | Số đoạn ghi âm | Vai trò |
|---|---:|---|
| Có nhãn do con người cung cấp | 5.288 | Dữ liệu có giám sát |
| Tiếng Anh của người học, chưa có nhãn | 12.818 | Dữ liệu thực chưa gán nhãn |
| Trong đó: tiếng Anh giọng Việt | 2.065 | Tập con của 12.818 đoạn, không cộng thêm |
| **Tổng** | **18.106** | Số đoạn, không phải số người hay số mẫu kiểm thử |

Trong Benchmark #21, nhóm khóa các ngưỡng quyết định trước khi mở nhãn đánh giá. Sáu người nói của Held-6 là ABA, ASI, BWC, EBVS, HQTV và LXC. Bốn người nói được bảo vệ không tham gia phép đánh giá lại. Việc giữ riêng người nói ở bước huấn luyện bộ phân loại **không bảo đảm** mô hình nền chưa từng tiếp xúc với dữ liệu tương tự: hồ sơ Koel có nêu L2-ARCTIC và EpaDB. Vì vậy, thuật ngữ *giữ riêng* trong báo cáo được hiểu theo phân tách của từng thí nghiệm. [Nguồn M1, M3]

### 3. Quy tắc quyết định

Tại mỗi âm đích, đặt `p_lỗi = P(S) + P(O)`. Nếu `p_lỗi < 0,38`, hệ thống trả C. Nếu đạt ngưỡng, hệ thống chọn O khi `P(O) ≥ P(S)`, ngược lại chọn S. Tại mỗi khe, hệ thống trả I khi xác suất chèn âm **sau hiệu chỉnh** đạt 0,26. Hai tham số hiệu chỉnh khe là nhiệt độ 1,054914 và độ lệch −2,231482. Các giá trị này giữ nguyên khi chạy lại. [Nguồn M2]

Các ngưỡng trên xác định quyết định của mô hình, không phải tỷ lệ chẩn đoán đúng. Ví dụ, ngưỡng 0,38 không có nghĩa 38% cảnh báo là đúng. Việc hiển thị một lời sửa cụ thể còn phụ thuộc vào khả năng căn chỉnh, độ phủ và bằng chứng về âm thực tế.

### 4. Thiết kế thí nghiệm

- **Thí nghiệm A — lựa chọn mô hình:** sử dụng Benchmark #21 đã lưu. Hồ sơ ghi nhận 31 ứng viên, đối chiếu với các cấu hình tham chiếu. Dùng các cặp kết quả cùng thí nghiệm để so sánh, không lấy chỉ số tốt nhất của nhiều mô hình ghép thành một cấu hình.
- **Thí nghiệm B — chạy lại từ WAV:** ngày 16/12/2026, chỉ chạy `p2b_prod_conformer` qua `P2BEngine` của dịch vụ AI, ngoại tuyến trên CPU. Tính các chỉ số từ dự đoán mới trước khi so với kết quả A. Không huấn luyện lại, không chọn lại ngưỡng và không dùng video thi thử IELTS. Đây là phép đo mới trên dữ liệu có phần trùng với A, không phải một tập kiểm thử độc lập hoàn toàn.
- **Thí nghiệm C — ứng dụng trên bài nói IELTS:** dành riêng cho phần bổ sung ở phụ lục B. Đánh giá lời nói tự do và quan hệ với nhận xét của người chấm; không gộp vào mẫu số của A hoặc B.

### 5. Chỉ số và đơn vị phân tích

Với mỗi loại lỗi, **TP** là số lần khớp cả vị trí và loại, **FP** là số cảnh báo không khớp, **FN** là số lỗi tham chiếu chưa được nhận đúng. Nếu nhãn thật là S nhưng dự đoán O, tính một FN cho S và một FP cho O. Vị trí có nhãn `unknown` không tham gia tính điểm. Các công thức dưới đây cho kết quả dạng tỷ lệ; nhân 100 khi trình bày theo phần trăm.

| Chỉ số | Cách tính | Trả lời câu hỏi |
|---|---|---|
| Precision (P) | `TP / (TP + FP)` | Trong số cảnh báo, bao nhiêu đúng cả vị trí và loại? |
| Recall (R) | `TP / (TP + FN)` | Trong số lỗi có nhãn, hệ thống nhận đúng bao nhiêu? |
| Strict micro-F1 | `2TP / (2TP + FP + FN)`, cộng dồn TP, FP, FN của S/O/I trước khi chia | Cân bằng giữa cảnh báo đúng và tìm đủ lỗi |
| Macro-SOI F1 | `(F1_S + F1_O + F1_I) / 3` khi đủ ba loại | Hiệu quả khi mỗi loại lỗi có trọng số bằng nhau |
| FA/câu | `(cảnh báo âm đích + cảnh báo khe) / số câu bản ngữ` | Trung bình mỗi câu có bao nhiêu cảnh báo? Thấp hơn là tốt hơn |
| RTF | `thời gian xử lý / thời lượng âm thanh` | Chi phí thời gian so với độ dài bản thu |

Strict F1 **không** là tỷ lệ tổng số âm được đọc đúng. Các vị trí sạch được dự đoán đúng không làm tăng trực tiếp F1 của ba loại lỗi. Với tập không có lỗi dương như TIMIT Core, dùng FA/câu thay cho F1.

---

## III. Kết quả thực nghiệm và bàn luận · Chương 5

### 1. Cơ sở lựa chọn cấu hình tích hợp

**Bảng 2. Một số cấu hình trong Benchmark #21, không phải các lần chạy mới [M1]**

| Cấu hình | Held-6 F1 (%) | Macro-SOI (%) | Chèn âm F1 (%) | EpaDB F1 (%) | Tự phát H6 F1 (%) | TIMIT FA/câu ↓ |
|---|---:|---:|---:|---:|---:|---:|
| ENS3 — đối chứng | 66,24 | 63,24 | 54,25 | 69,02 | 64,83 | 0,5625 |
| P2B BiGRU | 67,03 | 65,86 | 60,12 | 69,60 | 64,44 | 0,2135 |
| P2B Interleaved | 67,34 | 67,53 | 64,91 | 69,56 | 64,37 | 0,2292 |
| **P2B Conformer — được chọn** | **67,38** | **67,56** | **65,06** | 69,54 | 63,78 | 0,2292 |
| P2B E2E U16 | 65,64 | 60,00 | 44,67 | 70,05 | **66,60** | **0,1406** |

So với ENS3 trong cùng thí nghiệm, Conformer tăng **4,32 đpt Macro-SOI** và **10,81 đpt F1 chèn âm**. Trên TIMIT Core, số cảnh báo trung bình giảm từ 0,5625 xuống 0,2292, tương ứng giảm tương đối khoảng **59,3%**. Đây là mức giảm số cảnh báo trên tập đối chứng, không phải mức tăng độ chính xác tổng thể.

**Bảng 3. Chênh lệch Strict F1 giữa Conformer và ENS3 trong Benchmark #21 [M1]**

| Tập đánh giá | Chênh lệch (đpt) | Khoảng tin cậy 95% (đpt) | Diễn giải trong phạm vi mẫu |
|---|---:|---:|---|
| Held-6 | +1,14 | [+0,44; +1,97] | Kết quả cao hơn ENS3 |
| EpaDB TEST | +0,52 | [+0,09; +0,99] | Kết quả cao hơn ENS3 |
| SAA-27 | −0,23 | [−1,91; +1,42] | Khoảng chứa 0, chưa phân biệt rõ |
| Tự phát H6 | −1,04 | [−1,61; −0,63] | Kết quả thấp hơn ENS3 |

Các giá trị lấy trực tiếp từ `paired_bootstrap_95ci.vs_ENS3` của Benchmark #21, với 1.000 lần lấy mẫu lại theo cụm người nói. Chênh lệch lưu trong kết quả ghép cặp có thể khác 0,01 đpt so với phép trừ hai số đã làm tròn. Khoảng tin cậy này **không** áp dụng cho lần chạy lại từ WAV. Đặc biệt, nhóm tự phát H6 chỉ có năm người nói.

**Quyết định.** Nhóm chọn Conformer cho cấu hình mặc định vì ưu tiên chẩn đoán đủ ba loại lỗi trong bài đọc có tham chiếu. Lợi thế rõ nhất so với ENS3 nằm ở chèn âm. U16 có ít cảnh báo trên tiếng bản ngữ hơn và đạt kết quả cao hơn trên lời nói tự phát, nhưng F1 chèn âm thấp hơn Conformer 20,39 đpt. Do đó, kết quả không cho phép kết luận Conformer tốt nhất ở mọi tình huống. Việc lựa chọn riêng một mô hình cho Speaking tự do cần thí nghiệm trên cùng tập bài nói thực tế.

### 2. Quy mô lần chạy lại từ âm thanh gốc

Tổng cộng có **7.159 lượt suy luận**, **7.109 tệp WAV phân biệt theo SHA-256**, **192.956 âm đích** và **7,73 giờ âm thanh** tính cả lượt đối chứng. Chênh lệch 50 lượt phát sinh do dùng lại WAV của TIMIT Core với chuỗi tham chiếu đã thay đổi. Trong 15 nhóm được báo cáo, chỉ 11 nhóm được chạy trực tiếp, 4 nhóm còn lại tách hoặc gộp từ dự đoán đã có. Không cộng cả 15 dòng và không lấy trung bình F1 của các tập khác nhiệm vụ. [Nguồn B1, B2]

**Bảng 4. Kết quả chẩn đoán trên các nhóm có nhãn lỗi, lần chạy lại [B1]**

| Tập | Người | Câu/bài | Âm đích | Lỗi chuẩn | P (%) | R (%) | Strict F1 (%) | Macro-SOI (%) |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| L2-ARCTIC Held-6 | 6 | 802 | 26.347 | 5.148 | 63,95 | 71,25 | **67,40** | 67,56 |
| EpaDB TEST | 20 | 1.266 | 20.915 | 4.807 | 66,05 | 73,46 | **69,56** | 57,34 |
| SAA-27 | 27 | 27 | 5.994 | 1.139 | 41,33 | 46,44 | **43,74** | 41,64 |
| Tự phát H6 | 5 | 24 | 1.794 | 517 | 63,00 | 64,22 | **63,60** | 59,40 |
| Tự phát, toàn bộ hợp lệ | 18 | 109 | 7.494 | 1.805 | 61,77 | 64,27 | 62,99 | 57,17 |

*Lỗi chuẩn* gồm S, O và I ở vị trí có nhãn. Số âm đích không gồm các khe. EpaDB có 949 vị trí âm/khe chưa xác định nhãn, đã loại khỏi phép tính điểm. Nhóm 24 câu tự phát là tập con của 109 câu; 85 câu còn lại thuộc người nói có giao với nhóm phát triển. Trên SAA-27 mỗi người đọc một đoạn, không phải 27 câu ngắn có điều kiện giống Held-6.

Kết quả cho thấy mức chênh đáng kể giữa các bộ dữ liệu. Trên EpaDB, Strict F1 đạt 69,56% nhưng Macro-SOI chỉ đạt 57,34%. Một nguyên nhân quan sát được là Recall chèn âm chỉ đạt 34,25%, so với 64,10% trên Held-6 và 21,94% trên SAA-27. Chưa thể quy toàn bộ mức giảm trên SAA-27 cho khác biệt giọng vì độ dài, nội dung và cách quy đổi nhãn cũng thay đổi.

### 3. Phân tích chi tiết trên Held-6

**Bảng 5. Số đếm và hiệu quả theo loại lỗi [B1]**

| Loại lỗi | TP | FP | FN | P (%) | R (%) | F1 (%) |
|---|---:|---:|---:|---:|---:|---:|
| Thay âm (S) | 2.579 | 1.473 | 1.159 | 63,65 | 68,99 | 66,21 |
| Bỏ âm (O) | 914 | 504 | 223 | 64,46 | **80,39** | **71,55** |
| Chèn âm (I) | 175 | 91 | 98 | 65,79 | 64,10 | 64,94 |
| **Cộng dồn** | **3.668** | **2.068** | **1.480** | **63,95** | **71,25** | **67,40** |

**Bảng 6. Ma trận nhầm lẫn trên Held-6; hàng là nhãn chuẩn, cột là dự đoán [B1]**

| Âm đích | C | S | O | Tổng |
|---|---:|---:|---:|---:|
| C | 19.726 | 1.388 | 358 | 21.472 |
| S | 1.013 | 2.579 | 146 | 3.738 |
| O | 138 | 85 | 914 | 1.137 |
| **Tổng** | **20.877** | **4.052** | **1.418** | **26.347** |

| Khe | N (không chèn) | I (chèn) | Tổng |
|---|---:|---:|---:|
| N | 26.785 | 91 | 26.876 |
| I | 98 | 175 | 273 |
| **Tổng** | **26.883** | **266** | **27.149** |

Hai ma trận cho phép kiểm tra độc lập mẫu số: 26.347 âm đích và 27.149 khe, tổng cộng 53.496 vị trí. Số khe nhiều hơn số âm đích đúng 802, bằng số câu.

- **Trong 5.736 cảnh báo:** 3.668 đúng cả vị trí lẫn loại; 231 đúng vị trí nhưng nhầm S/O; 1.837 nằm ở vị trí sạch theo nhãn chuẩn. Vì vậy, trong 100 cảnh báo của bộ chẩn đoán có xấp xỉ 64 đúng hoàn toàn, 4 nhầm loại và 32 báo tại vị trí sạch.
- **Trong 5.148 lỗi chuẩn:** 3.668 được nhận đúng loại, 231 bị nhầm loại và 1.249 bị bỏ sót hoàn toàn. Không cộng thêm 231 vào 2.068 FP hoặc 1.480 FN vì chúng đã nằm trong cả hai số đếm strict.
- **Tính lại Strict F1:** `2 × 3.668 / (2 × 3.668 + 2.068 + 1.480) = 67,40%`. Nếu chỉ xét đúng vị trí mà không yêu cầu đúng loại, F1 tính từ hai ma trận là `2 × (3.668 + 231) / (5.736 + 5.148) = 71,65%`. Chênh lệch cho thấy chi phí của việc phân loại nhầm sau khi đã tìm đúng vị trí.

Bỏ âm có Recall cao nhất, nhưng Precision chỉ đạt 64,46%. Ở âm `OW` trong ARPAbet, chỉ 75/188 cảnh báo khớp chính xác (39,89%); F1 đạt 51,19%. Ở âm `R`, F1 đạt 66,26%. Các kết quả này ủng hộ cách phản hồi thận trọng: cho người học nghe lại khi bằng chứng chưa đủ, thay vì luôn khẳng định người học phát âm sai. **Cảnh báo của mô hình không đồng nhất với lời sửa sau các bước lọc trên giao diện.**

### 4. Đối chứng bằng tiếng Anh bản ngữ

**Bảng 7. TIMIT Core và TIMIT Ctrl [B1]**

| Phép đo | Mẫu số và kết quả | Ý nghĩa |
|---|---|---|
| TIMIT Core: 192 câu, 24 người | 39 cảnh báo ở âm đích + 4 ở khe = 43; `43 / 192 = 0,2240` FA/câu | Giả định mọi vị trí đều sạch; không phải 22,40% số câu có lỗi |
| TIMIT Ctrl: 50 câu, 7 người | Phát hiện 267/279 vị trí được thay trong chuỗi tham chiếu = **95,70%** | Giữ nguyên WAV, thay âm trong tham chiếu; chấp nhận cảnh báo S hoặc O |
| Âm đích không đổi trên TIMIT Ctrl | 6/1.372 vị trí bị cảnh báo = **0,44%** | Mẫu số là âm đích không đổi, không gồm khe |

Trong 267 vị trí được phát hiện, mô hình xếp 256 vị trí vào loại S và 11 vị trí vào loại O. Tỷ lệ 95,70% đánh giá phát hiện bất khớp có kiểm soát, không phải tỷ lệ chẩn đoán đúng mọi lỗi tự nhiên của người học. Phép đối chứng này không cài lỗi bỏ âm.

### 5. Kết quả trên người nói tiếng Việt

**Bảng 8. Các nhóm có tiếng mẹ đẻ là tiếng Việt [B1]**

| Nhóm | Người | Câu/bài | Âm đích | P (%) | R (%) | Strict F1 (%) | F1 bỏ âm (%) |
|---|---:|---:|---:|---:|---:|---:|---:|
| Held-6, người nói HQTV | 1 | 149 | 4.996 | 74,31 | 77,68 | **75,95** | 81,02 |
| Tự phát, toàn bộ hợp lệ | 3 | 11 | 727 | 61,19 | 69,89 | 65,25 | 63,64 |
| SAA-27 | 3 | 3 | 666 | 48,67 | 61,45 | 54,32 | 60,87 |

Trên 149 câu đọc của HQTV, mô hình đạt F1 bỏ âm 81,02%. Đây là kết quả của **một người**, không phải 149 người độc lập. Trong 11 câu tự phát, chỉ hai câu của HQTV thuộc nhóm H6; các câu còn lại có giao người nói với dữ liệu phát triển. Không cộng số người qua các hàng, không suy rộng kết quả HQTV cho tất cả người Việt và không quy sự khác biệt cho 2.065 đoạn huấn luyện giọng Việt khi chưa có thí nghiệm loại bỏ thành phần này.

### 6. Quan hệ giữa tín hiệu mô hình và đánh giá của chuyên gia

SpeechOcean762 TEST gồm 2.500 câu của 125 người, với điểm do năm chuyên gia cung cấp. Nhãn điểm âm vị không phân biệt đầy đủ lỗi thay và bỏ âm nên không chuyển thành nhãn S/O để tính Strict F1. Thay vào đó, nghiên cứu đo tương quan ở **cấp câu** giữa điểm của người chấm và hai đại lượng:

- `wPER = (S + 1,25 × O + 0,75 × I) / N`, trong đó S, O, I là số lỗi **dự đoán**, N là số âm đích. Đây là tỷ lệ có trọng số của dự án, không phải điểm band.
- `mean_p = tổng [P(S) + P(O)] / N`, tức xác suất lỗi trung bình tại âm đích, không cộng xác suất ở khe.

**Bảng 9. Tương quan với điểm của chuyên gia trên SpeechOcean762 TEST [B1, B3]**

| Điểm chuyên gia | Spearman ρ, wPER | Pearson r, wPER | Spearman ρ, mean_p | Pearson r, mean_p |
|---|---:|---:|---:|---:|
| Độ chính xác phát âm | −0,5793 | −0,5907 | **−0,5882** | −0,5930 |
| Điểm tổng | −0,5764 | −0,6131 | −0,5820 | −0,6109 |
| Độ trôi chảy | −0,4895 | −0,5528 | −0,4998 | −0,5494 |
| Ngữ điệu, nhịp điệu | −0,4899 | −0,5575 | −0,4970 | −0,5536 |
| Mức độ hoàn thành | −0,1329 | −0,2472 | −0,1309 | −0,2174 |

Spearman đo quan hệ thứ hạng; Pearson đo quan hệ tuyến tính. Tương quan âm là chiều mong đợi vì chuyên gia cho điểm cao khi phát âm tốt, còn hai đại lượng của mô hình tăng khi có nhiều dấu hiệu lỗi. `ρ = −0,5882` không phải độ chính xác 58,82%. Chênh lệch nhỏ giữa hai hệ số chưa chứng minh chỉ số này vượt chỉ số kia. Nhiều câu thuộc cùng người nói, nên nếu ước lượng khoảng tin cậy cần xét cụm người nói. Không dùng các hệ số này để quy đổi sang thang IELTS.

### 7. Tái lập kết quả sau tích hợp

**Bảng 10. Cùng cấu hình P2B Conformer qua hai lần đo [M1, B1]**

| Chỉ số | Benchmark #21 | Chạy lại từ WAV | Δ mới − cũ |
|---|---:|---:|---:|
| Held-6 Strict F1 (%) | 67,38 | 67,40 | +0,02 |
| Held-6 Macro-SOI F1 (%) | 67,56 | 67,56 | 0,00 |
| Held-6 S F1 (%) | 66,22 | 66,21 | −0,01 |
| Held-6 O F1 (%) | 71,41 | 71,55 | +0,14 |
| Held-6 I F1 (%) | 65,06 | 64,94 | −0,12 |
| Held-6 S ↔ O (lần) | 231 | 231 | 0 |
| Held-6 `R` F1 (%) | 66,26 | 66,26 | 0,00 |
| Held-6 `OW` F1 (%) | 51,02 | 51,19 | +0,17 |
| EpaDB TEST F1 (%) | 69,54 | 69,56 | +0,02 |
| SAA-27 F1 (%) | 43,68 | 43,74 | +0,06 |
| Tự phát H6 F1 (%) | 63,78 | 63,60 | −0,18 |
| TIMIT Core FA/câu | 0,2292 | 0,2240 | −0,0052 |
| TIMIT Ctrl cảnh báo âm không đổi (%) | 0,44 | 0,44 | 0,00 |
| TIMIT Ctrl phát hiện âm bị thay (%) | 95,70 | 95,70 | 0,00 |

Δ tính sau khi làm tròn theo bảng, đơn vị là đpt cho các hàng %, số lần hoặc FA/câu cho hai hàng còn lại. Năm trong 14 chỉ số trùng ở độ chính xác công bố. Đối chiếu bổ sung trên Held-6 ghi nhận 13 quyết định ở âm đích và 3 quyết định ở khe thay đổi. Dữ liệu lưu cũ không có mã từng câu trong mảng xác suất nên phép ghép theo thứ tự chỉ là bằng chứng hỗ trợ. Kết quả cho thấy mức tái lập gần, không chứng minh hai lần suy luận giống hệt nhau hoặc mô hình đã được cải thiện.

### 8. Hiệu năng và kiểm chứng tích hợp

- **Môi trường:** CPU, PyTorch `2.11.0+cpu`, FP32, ba tiến trình, mỗi tiến trình bốn luồng. Lần chạy ghi nhận 0 lỗi xử lý, 0 NaN và 0 trường hợp dùng căn chỉnh dự phòng trên 7.159 lượt. Đây là chỉ báo vận hành, không phải số lỗi chẩn đoán.
- **Độ trễ bộ chẩn đoán:** trung bình 2.256,34 ms/lượt; phân vị 95 là 4.955,77 ms. Tính từ khâu chuẩn hóa đến khi trả quyết định, không gồm tải mô hình, đọc tệp, ASR, hàng đợi, mạng hoặc sinh phản hồi. Trên Held-6 trung bình 2,11 giây/lượt; trên SAA-27 là 26,32 giây/lượt. Không dùng con số trung bình chung để cam kết độ trễ một bài Speaking dài.
- **Thông lượng theo lô:** tổng thời lượng đầu vào 27.825,53 giây, tổng thời gian suy luận cộng dồn 16.153,16 giây, RTF = 0,581. Thời gian từ lượt đầu tới lượt cuối 5.452,21 giây (90,87 phút), RTF toàn lô = 0,196, tương đương khoảng 5,10 lần thời gian thực với ba tiến trình. Đây không phải phép thử tải người dùng đồng thời.
- **Kiểm chứng tích hợp riêng:** hồ sơ tích hợp ghi nhận 373 kiểm thử dịch vụ AI đạt, 2 bỏ qua và một yêu cầu HTTP cục bộ trả 200 với đúng định danh mô hình. Đây là bằng chứng về kết nối kỹ thuật, không phải xác nhận chất lượng học tập. [Nguồn M4]
- **ASR đo riêng:** báo cáo Whisper đã khử trùng còn 151 WAV, 1.460 từ tham chiếu. Với `faster-whisper:base` trên CPU, `WER = (109 thay + 6 xóa + 13 chèn) / 1.460 = 8,77%`, CER = 3,88%. Không gán kết quả này cho cấu hình Whisper khác, bộ video IELTS hoặc cho bộ chẩn đoán âm vị. [Nguồn M5]

## IV. Kết luận và giới hạn · Chương 6

Nghiên cứu đã tích hợp mô hình chẩn đoán ở cấp âm vị vào Langfens và kiểm chứng lại bằng âm thanh gốc. Kết quả hỗ trợ việc sử dụng Conformer cho luyện đọc có tham chiếu: so với ENS3, mô hình cải thiện khả năng nhận diện lỗi chèn âm và giảm số cảnh báo trên tiếng nói bản ngữ. Trong phép đo lại, bỏ âm là nhóm có F1 cao nhất trên Held-6. Tuy nhiên, mô hình vẫn có thể báo lỗi ở vị trí sạch, nhầm thay âm với bỏ âm và giảm hiệu quả trên một số tập ngoài miền. Vì vậy, vai trò phù hợp hiện tại là hỗ trợ người học xác định đoạn cần nghe và luyện lại.

Bốn giới hạn cần nêu khi diễn giải kết quả:

1. **Tính độc lập của dữ liệu:** tách người ở bộ phân loại không loại trừ hoàn toàn phơi nhiễm khi tiền huấn luyện. Các nhóm có giao dữ liệu phát triển chỉ dùng mô tả.
2. **Độ đại diện:** sáu người ở Held-6 và năm người ở nhóm tự phát H6 là mẫu nhỏ; số câu lớn không thay thế số người độc lập. Các tập có nguồn nhãn và độ dài khác nhau.
3. **Từ mô hình đến sản phẩm:** thí nghiệm dùng chuỗi tham chiếu đã biết. Khi nói tự do cần lượng hóa thêm tác động của nhận dạng lời nói, biến thể phát âm và các vị trí không phân tích được.
4. **Từ tương quan đến hiệu quả học tập:** tương quan với điểm của chuyên gia không chứng minh tương đương giám khảo IELTS. Muốn kết luận người học tiến bộ cần thiết kế đo trước–sau, có người chấm độc lập và đối chứng phù hợp.

---

## Phụ lục A. Kiểm kê và truy nguyên số liệu

### A.1. Mẫu số của lần chạy WAV

| Nhóm chạy trực tiếp | Số lượt | Cách sử dụng |
|---|---:|---|
| `held6` | 802 | Đánh giá đọc chính |
| `spontaneous` | 109 | Hỗn hợp, tách người nói khi phân tích |
| `epadb_test` | 1.266 | Tập TEST |
| `saa27` | 27 | Đánh giá trên nhiều giọng |
| `timit_core` | 192 | Bản ngữ, đo cảnh báo |
| `timit_ctrl` | 50 | Dùng lại 50 WAV Core với tham chiếu bị thay |
| `dev14` | 1.302 | Dữ liệu phát triển, Strict F1 69,53%, chỉ mô tả |
| `held6_extra` | 98 | Ngoài 802 câu chính, cùng sáu người, F1 61,45% |
| `nonheld_extra` | 795 | Có giao người nói với nhóm phát triển, F1 66,81% |
| `saa_cal18` | 18 | Hiệu chuẩn quy tắc nhãn, F1 48,39%, không gộp SAA-27 |
| `ocean_test` | 2.500 | Điểm chuyên gia, dùng tương quan |
| **Tổng** | **7.159** | **7.109 WAV phân biệt** |

Bốn nhóm không phát sinh suy luận mới: `spont_h6` (24 câu), `spont_nonheld` (85 câu), `l2_nonheld` (2.097 câu, F1 68,47%) và `l2_read_all` (2.997 câu, F1 67,82%). Trong L2-ARCTIC đọc, `3.599 − 600 câu được bảo vệ − 2 câu có SPN ngoài bộ âm = 2.997`. Đã loại thêm 20 câu nói tự phát của bốn người được bảo vệ. Hai gói `KLTN` và `pilot20k_and_rest` chỉ được kiểm tra phần đầu. Phạm vi chính xác là các tập đánh giá thích hợp **đã xác định từ danh mục dữ liệu**, không khẳng định đã duyệt toàn bộ mọi kho lưu trữ.

### A.2. Nguồn bằng chứng nội bộ

| Mã | Nguồn | Trường hoặc nội dung cần tra |
|---|---|---|
| M1 | [Hồ sơ mô hình](evidence/p2b_koel0_18k_v2/BUNDLE_CARD.json) · [Benchmark #21](evidence/p2b_koel0_18k_v2/BENCH21_SUMMARY.json) · [Báo cáo lựa chọn](evidence/p2b_koel0_18k_v2/REPORT_VI.md) | `training_data`, `eval_clean_room`, `models.P2B_Prod_SingleKoel0_Conf_d384_18K`, `paired_bootstrap_95ci` |
| M2 | [Cấu hình mô hình](../../services/ai-service/P2B.md) · [Quy tắc quyết định](../../services/ai-service/app/services/p2b_runtime/engine.py) · [Conformer](../../services/ai-service/app/services/p2b_runtime/conformer.py) | Ngưỡng, căn chỉnh, tổng hợp ba bộ tham số, phạm vi tính thời gian |
| M3 | [Hồ sơ RQ1](README.md) · [Đối chứng ENS3](evidence/scorecard_v1/REPORT_VI.md) | Kiến trúc ENS3, phân tách người nói, giới hạn tiền huấn luyện |
| M4 | [Biên bản tích hợp](../CHECKPOINT.md) | Mục cập nhật 15/12/2026, tách khỏi điểm thí nghiệm |
| M5 | [Báo cáo Whisper đã khử trùng](../eval-reports/WHISPER_WER_REPORT.md) | 151 WAV, WER và CER độc lập |
| B1 | [Kết quả lần chạy WAV](../../data/bench_p2b_full_datasets/benchmark_results.json) · [CSV](../../data/bench_p2b_full_datasets/per_dataset_summary.csv) | `total`, `cohorts.held6.confusion`, `cohorts.held6.by_l1`, `parity`, `slot_audit` |
| B2 | [Kiểm kê mẫu](../../data/bench_p2b_full_datasets/dataset_census.json) · [Báo cáo đầy đủ](../../data/bench_p2b_full_datasets/BENCHMARK_P2B_FULL_REPORT_VI.md) | Nguồn WAV, loại trừ, số người, các nhóm dùng lại dự đoán |
| B3 | [Mã tính chỉ số](../../data/bench_p2b_full_datasets/metrics.py) · [Mã tổng hợp](../../data/bench_p2b_full_datasets/aggregate.py) · [Mã suy luận](../../data/bench_p2b_full_datasets/run.py) | Công thức, xử lý nhãn thiếu, thời gian và cách chạy |

**Lưu ý lưu trữ:** B1–B3 nằm trong `data/` cục bộ, Git bỏ qua. Cần sao lưu riêng các bảng tổng hợp, mã tính chỉ số và mã băm trước khi bàn giao. Không đưa bản thu, nhãn bị giới hạn quyền sử dụng hoặc thông tin định danh vào bản khóa luận công khai. Khi chuyển sang Word, thay mã nguồn nội bộ bằng số phụ lục tương ứng và trích dẫn riêng công trình gốc của từng bộ dữ liệu, mô hình và phương pháp.

**Định danh tái lập** [M1, B1, B2]: [gói mô hình ở phiên bản đã khóa](https://huggingface.co/minkhoaa/langfens-mdd-koel0-18k-v2/tree/3763ecfae34e38ec8b84ac23f91f14f919882f8d), tệp `langfens-mdd-koel0-head-conformer-d384-18k-fp32.pt`.

```text
SHA-256 trọng số       309fb048416c3d3def94d574b0189408d19ebb62ee36e63cbc9f9dd94dbb4c35
SHA-256 eval_gold      f496efbb7736a6ed3bbd4f6918cd18cf205505a01f9717f04ed7c121e53ed22a
SHA-256 Bench21 JSON   f754f9562b001e0b3723e89f4c019d8b11bd905ce97202d43edac09ea23963ba
SHA-256 kết quả WAV    2174963c7055c09fce7345189130a420d53d0c4e8c846afaea6104d4f2f3d14a
SHA-256 kiểm kê        1fdc67a227edd91bc90a00b6831f7e5557e20a42d1bf0df8cfc1b7ae43fc818b
```

### A.3. Đầu mối tra cứu cho chương cơ sở lý thuyết

Các công trình dưới đây giải thích phương pháp, **không phải nguồn của các điểm đo Langfens**. Khi lập danh mục tài liệu tham khảo, dùng thông tin thư mục của bản xuất bản chính thức theo quy định của trường.

- Graves và cộng sự (2006), [Connectionist Temporal Classification: Labelling Unsegmented Sequence Data with Recurrent Neural Networks](https://doi.org/10.1145/1143844.1143891) — cơ sở của CTC.
- Conneau và cộng sự (2021), [Unsupervised Cross-Lingual Representation Learning for Speech Recognition](https://arxiv.org/abs/2006.13979) — học biểu diễn tiếng nói đa ngôn ngữ, nền tảng XLSR.
- Gulati và cộng sự (2020), [Conformer: Convolution-augmented Transformer for Speech Recognition](https://arxiv.org/abs/2005.08100) — kết hợp tích chập với cơ chế chú ý trong xử lý tiếng nói.
- Zhao và cộng sự (2018), *L2-ARCTIC: A Non-native English Speech Corpus* — mô tả tập lời nói tiếng Anh của người học. Khi trích dẫn các tập còn lại, cần phân biệt nguồn corpus gốc với cách chia tập và quy đổi nhãn riêng trong nghiên cứu Langfens.

## Phụ lục B. Phiếu bổ sung thí nghiệm IELTS Speaking — CHỜ SỐ LIỆU

> Chưa đưa kết quả bài IELTS vào các bảng trên. Các ô `[…]` là thông tin cần thu, **không phải số 0**. Video thi thử công khai phải mô tả là *IELTS Speaking mock test*, không gọi là bài thi chính thức. Nếu đã xem kết quả trên cùng video ở lần thử trước, ghi là phân tích thăm dò hoặc chạy lại, không gọi là kiểm định mù trên mẫu mới.

### B.1. Chốt trước khi chạy

- [ ] **Câu hỏi chính:** trên lời nói tự nhiên của thí sinh, `mean_p` và `wPER` có quan hệ như thế nào với điểm **Pronunciation** do người chấm cung cấp? Chốt chỉ số chính, chẳng hạn Spearman ρ giữa `mean_p` và Pronunciation; các phân tích khác là bổ sung.
- [ ] **Đơn vị đo:** chọn trước phần nói, chẳng hạn Part 2. Chỉ lấy lời thí sinh, loại phần chuẩn bị, giám khảo, nhạc và nhận xét cuối bài. Nghe kiểm tra đầu/cuối, so thời lượng tệp thực tế với mốc đã duyệt. Ghi rõ nếu điểm của giáo viên dành cho cả bài nhưng âm thanh chỉ lấy một phần.
- [ ] **Mẫu và quyền sử dụng:** lưu nguồn, quyền sử dụng, mã người nói ẩn danh, mã bản thu và mã băm. Loại bản đăng lại; kiểm tra một người xuất hiện ở nhiều video. Không suy tiếng mẹ đẻ chỉ từ tên kênh.
- [ ] **Nhãn:** ghi riêng điểm Pronunciation, điểm Speaking tổng, nguồn và phạm vi điểm. Xác minh điểm bằng lời nhận xét hoặc phiếu chấm. Không dùng band trên tiêu đề thay cho Pronunciation. Khóa bảng điểm riêng, không cho bộ phân tích tiếp cận khi chạy.
- [ ] **Cấu hình:** ghi ngày chạy, phiên bản mã và trọng số, thiết bị, ASR và tham số, nguồn transcript, giọng tham chiếu, cách tách đoạn, ngưỡng độ phủ và lý do loại. Không thay quy tắc theo kết quả từng band.

### B.2. Trường cần lưu cho từng bản thu

Mỗi hàng là một bản thu/phần thi. Lưu cả ca lỗi; điểm thiếu ghi `NA`. Giữ bảng liên kết nguồn và danh tính ở nơi có kiểm soát, ngoài báo cáo công khai.

| Nhóm | Trường tối thiểu |
|---|---|
| Định danh | `speaker_id`, `recording_id`, `part`, `wav_sha256`, `source_type`, `seen_in_pilot` |
| Âm thanh | `start_s`, `end_s`, `duration_s`, `candidate_only`, `qc_note` |
| Nhãn độc lập | `pronunciation_score`, `speaking_overall`, `score_source`, `score_scope`, `rater_count` |
| Cấu hình | `run_id`, `model_sha256`, `asr_version`, `transcript_source`, `accent` |
| Độ phủ và lỗi | `status`, `phones_total`, `phones_assessed`, `gaps_assessed`, `S`, `O`, `I`, `mean_p`, `wPER`, `exclusion_reason` |
| Hiệu năng | `asr_ms`, `mdd_ms`, `end_to_end_ms` |

**Dòng tiêu đề để dán vào bảng tính** (phân cách bằng tab). Đây là bảng tổng hợp **sau** khi khóa dự đoán; không đưa các cột điểm giáo viên cho hệ thống suy luận.

```tsv
speaker_id	recording_id	part	wav_sha256	source_type	seen_in_pilot	start_s	end_s	duration_s	candidate_only	qc_note	pronunciation_score	speaking_overall	score_source	score_scope	rater_count	run_id	model_sha256	asr_version	transcript_source	accent	status	phones_total	phones_assessed	gaps_assessed	S	O	I	mean_p	wPER	exclusion_reason	asr_ms	mdd_ms	end_to_end_ms
```

**Quy ước đo:** độ phủ = `phones_assessed / phones_total`. Với luồng toàn bài, tính `mean_p` trên tập âm đủ điều kiện, dùng chính tập đó làm mẫu số `wPER`; chỉ đếm I ở khe đủ điều kiện. Ghi riêng `partial`, `failed` và các ca không đủ độ phủ. [Hàm tổng hợp hiện tại](../../services/ai-service/app/services/pronunciation_band.py) yêu cầu ít nhất 25% âm đủ điều kiện; đây là mức tối thiểu kỹ thuật, không bảo đảm bản thu đại diện cho cả bài. Nếu dùng tiêu chuẩn nghiên cứu chặt hơn phải chốt trước và công bố số mẫu bị loại. Không coi vùng chưa phân tích là phát âm đúng.

### B.3. Bảng điền sau khi chạy

**Bảng B1. Dòng mẫu và chất lượng xử lý**

| Chỉ tiêu | Kết quả cần điền |
|---|---|
| Ngày chạy, phiên bản mô hình, ASR, giọng tham chiếu | […] |
| Nguồn ban đầu / bản trùng / bản không đủ điều kiện trước chạy | […] / […] / […] |
| Bản đưa vào chạy / số người nói riêng biệt / tổng phút | […] / […] / […] |
| Hoàn tất / một phần / thất bại, kèm lý do | […] / […] / […] |
| Bản đủ điều kiện phân tích / người nói tương ứng | […] / […] |
| Có điểm Pronunciation riêng / chỉ có điểm tổng / không điểm | […] / […] / […] |
| Độ phủ âm vị trung vị [Q1; Q3] / số bản dưới ngưỡng | […] / […] |
| Độ trễ toàn luồng P50 / P95 và thiết bị | […] / […] / […] |

**Bảng B2. Quan hệ giữa chẩn đoán và điểm giáo viên**

| Nhãn dùng để đối chiếu | Chỉ số mô hình | Bản / người | Spearman ρ | KTC 95% theo người | Pearson r |
|---|---|---:|---:|---:|---:|
| Pronunciation | `mean_p` | […] | […] | […] | […] |
| Pronunciation | `wPER` | […] | […] | […] | […] |
| Speaking tổng, phân tích phụ | `mean_p` | […] | […] | […] | […] |
| Speaking tổng, phân tích phụ | `wPER` | […] | […] | […] | […] |

**Bảng B3. Mô tả theo mức điểm Pronunciation** — thêm một dòng cho mỗi mức điểm có dữ liệu.

| Điểm | Người | Bản | Độ phủ trung vị | `mean_p` trung vị [Q1; Q3] | `wPER` trung vị [Q1; Q3] |
|---|---:|---:|---:|---:|---:|
| […] | […] | […] | […] | […] | […] |

Nếu có nhiều bài của một người, chốt trước cách gộp theo người hoặc lấy mẫu lại theo cụm người nói. Báo số cặp có đủ dữ liệu ở từng phép đo. Nếu thiếu điểm riêng hoặc điểm không biến thiên, ghi *không ước lượng được* thay vì điền 0. Chỉ tính F1 chẩn đoán trên video khi có nhãn âm/khe độc lập. Không tính sai số điểm band từ `wPER` hoặc `mean_p` nếu chưa có mô hình quy đổi được hiệu chuẩn và kiểm thử riêng.

**Mẫu đoạn văn sau khi điền:** “Từ […] bản thu ban đầu, nhóm giữ […] bản của […] người nói sau khi áp dụng tiêu chí loại trừ. Trong đó, […] bản có điểm Pronunciation riêng do […] cung cấp. Độ phủ âm vị trung vị đạt […]%. Hệ số tương quan Spearman giữa `mean_p` và điểm Pronunciation là […] (KTC 95%: […]). Kết quả được diễn giải trong phạm vi […] và chịu giới hạn bởi […].”

## Phụ lục C. Danh mục trước khi chốt bản nộp

| Việc cần hoàn tất | Bằng chứng cần giữ |
|---|---|
| Đối chiếu phương pháp huấn luyện | Nhật ký gốc về cách dùng dữ liệu chưa nhãn, hàm mất mát, bộ tối ưu, lịch học, chọn checkpoint và phần cứng. Không tự điền thông số không có trong hồ sơ |
| Chuẩn hóa tài liệu tham khảo | Bài gốc về CTC, XLSR, Conformer, MDD; nguồn và giấy phép L2-ARCTIC, EpaDB, Speech Accent Archive, TIMIT, SpeechOcean762 và phiên bản Koel. Đối chiếu tác giả, năm, DOI/URL theo mẫu của trường |
| Đối chứng CTC-GOP nếu thuộc yêu cầu đề cương | Kết quả trên cùng câu, cùng vị trí và quy tắc loại trừ, hoặc nêu giới hạn nếu chưa có phép so sánh tương ứng |
| Thí nghiệm IELTS | Bảng B1–B3, biểu đồ phân tán theo người, nhật ký loại mẫu và ví dụ ẩn danh; không trộn kết quả thử trước với mẫu xác nhận |
| Đánh giá độc lập H1/EXP-6 | Người và bài mới có đồng ý sử dụng; khóa dự đoán trước khi ghép nhãn; hai người chấm độc lập, độ đồng thuận trước phân xử, P/R/F1 và thang đánh giá riêng về tính đúng, rõ, khả năng thực hiện lời khuyên |
| Kiểm chứng giao diện | Một luồng từ thu âm đến nghe lại đoạn được đánh dấu, kèm độ phủ, trạng thái phân tích một phần và trường hợp lỗi. Không thay bằng một lần HTTP 200 |

**Phạm vi tài liệu:** đây là phần phát âm RQ1, không thay báo cáo RQ2 về sinh bài Reading/Grammar hoặc đánh giá toàn hệ thống. Khi ghép khóa luận, đối chiếu [bảng minh chứng chung](../CHECKPOINT.md) và [kế hoạch phản hồi phát âm toàn bài](../KE_HOACH_PHAN_HOI_PHAT_AM_TOAN_BAI.md).
