# Cấu Trúc Chuẩn Khóa Luận Tốt Nghiệp (KLTN) & Checklist Hội Đồng

## 1. Phần mở đầu hành chính & Tóm tắt

- **Lời cảm ơn & Lời cam đoan:** Ngắn gọn, chân thành, đúng mẫu trường.
- **Tóm tắt khóa luận (Abstract — 200 đến 350 từ, 1–2 đoạn văn liền mạch):**
  1. *Bài toán & Bối cảnh:* 1–2 câu nêu vấn đề cần giải quyết.
  2. *Phương pháp:* 2–3 câu nêu mô hình, kiến trúc hoặc cách tiếp cận chính.
  3. *Kết quả định lượng:* 2–3 câu nêu con số then chốt và mức cải thiện so với cơ sở so sánh (baseline).
  4. *Kết luận / Ứng dụng:* 1 câu khẳng định giá trị thực tiễn hoặc phạm vi ứng dụng.
  - *Lưu ý:* Không trích dẫn tài liệu tham khảo, không dẫn chiếu Hình/Bảng, không dùng từ viết tắt chưa giải thích trong Tóm tắt.
- **Danh mục chữ viết tắt, Danh mục bảng biểu, Danh mục hình vẽ:** Phải khớp 100% với nội dung trong bài.

---

## 2. Cấu trúc các chương chuẩn (Khối CNTT / Kỹ thuật & Nghiên cứu thực nghiệm)

### Chương 1 / Phần Mở đầu (Mô hình CARS)
1. **Tính cấp thiết / Lý do chọn đề tài:** Đi từ vấn đề thực tế + khoảng trống hiện tại → lý do bài toán đáng giải (tránh mở bài chung chung về công nghệ 4.0).
2. **Mục tiêu nghiên cứu:** Chia thành mục tiêu tổng quát và 3–4 mục tiêu cụ thể, đo lường được (mỗi mục tiêu phải có kết quả tương ứng ở Chương thực nghiệm và Kết luận).
3. **Đối tượng và phạm vi nghiên cứu:** Nêu rõ dữ liệu, miền bài toán, ranh giới **không** nằm trong phạm vi để tự bảo vệ trước câu hỏi hội đồng.
4. **Phương pháp nghiên cứu:** Nêu quy trình thực hiện (khảo sát tài liệu, thu thập/xử lý dữ liệu, thiết kế, thử nghiệm định lượng).
5. **Đóng góp chính của khóa luận:** 2–3 gạch đầu dòng ngắn gọn, trung thực.
6. **Bố cục khóa luận:** Tóm tắt 1–2 câu cho mỗi chương.

### Chương 2: Cơ sở lý thuyết và Tổng quan nghiên cứu
- **Nguyên tắc "Dùng gì viết nấy":** Chỉ trình bày lý thuyết thực sự được sử dụng ở Chương 3 và Chương 4. Cắt bỏ kiến thức nền quá sơ cấp hoặc chép lại từ giáo trình mà không liên kết với bài toán.
- **Tổng quan các nghiên cứu liên quan (Related Work):**
  - Nhóm các công trình theo hướng tiếp cận/kỹ thuật, **không** liệt kê rời rạc từng bài (*"Tác giả A làm X. Tác giả B làm Y."*).
  - Bắt buộc có **Bảng tổng hợp so sánh** (Công trình, Phương pháp, Dữ liệu, Ưu điểm, Hạn chế).
  - Kết thúc chương bằng tiểu mục **Nhận xét & Khoảng trống nghiên cứu** dẫn thẳng sang giải pháp đề xuất ở Chương 3.

### Chương 3: Phương pháp đề xuất / Phân tích và Thiết kế hệ thống
- **Đảm bảo tính tái lập (Reproducibility):** Người đọc có thể hiểu rõ kiến trúc tổng thể trước khi đi vào từng thành phần chi tiết.
- Luôn trình bày theo trình tự: *Kiến trúc tổng thể (kèm sơ đồ) → Dữ liệu & Tiền xử lý → Thuật toán / Mô hình / Thiết kế chi tiết → Chỉ số đánh giá*.
- Mọi công thức toán học phải đánh số, giải thích đầy đủ mọi ký hiệu ngay sau công thức.
- Giải thích **tại sao** chọn thiết kế/thuật toán này thay vì chỉ mô tả *nó là gì*.

### Chương 4: Thực nghiệm, Cài đặt và Đánh giá kết quả
1. **Môi trường thực nghiệm & Dữ liệu:** Phần cứng (CPU/GPU/RAM), phần mềm/thư viện kèm phiên bản, cách chia tập dữ liệu (train/val/test), siêu tham số.
2. **Kịch bản thử nghiệm:** Nêu rõ câu hỏi kiểm chứng cho từng thí nghiệm (ví dụ: so sánh với baseline, khảo sát loại bỏ thành phần — ablation study, đánh giá độ trễ/tải).
3. **Trình bày kết quả:** Nêu con số chính trước → phân tích xu hướng → dẫn chiếu bảng/hình cụ thể (*"Kết quả tại Bảng 4.2 cho thấy..."*). Không chỉ chép lại toàn bộ con số trong bảng thành câu chữ.
4. **Thảo luận & Phân tích lỗi (Error Analysis):** Giải thích *nguyên nhân* tại sao phương pháp tốt hơn ở trường hợp này và thất bại ở trường hợp kia (kèm 1–2 ví dụ lỗi thực tế). Đây là phần nâng chất lượng KLTN ngang chuẩn bài báo khoa học.

### Chương 5: Kết luận và Hướng phát triển
- **Kết quả đạt được:** Đối chiếu trực tiếp 1–1 với từng Mục tiêu đã đặt ra ở Chương 1.
- **Hạn chế của khóa luận:** Thẳng thắn chỉ rõ 2–3 giới hạn kỹ thuật/dữ liệu (giúp chủ động trước phản biện).
- **Hướng phát triển:** Đề xuất cụ thể gắn trực tiếp với từng hạn chế vừa nêu (tránh viết chung chung kiểu *"cải thiện độ chính xác trong tương lai"*).

---

## 3. Checklist rà soát trước khi nộp hội đồng (12 điểm)

1. **Khớp trục xương sống:** Mục tiêu (Ch.1) ↔ Phương pháp (Ch.3) ↔ Thí nghiệm (Ch.4) ↔ Kết luận (Ch.5) có khớp 1–1 không?
2. **Không còn số liệu mâu thuẫn:** Số liệu ở Tóm tắt, văn bản Chương 4, Bảng biểu và Kết luận trùng khớp 100%.
3. **Tỷ trọng chương hợp lý:** Cơ sở lý thuyết không chiếm quá ~30–35% độ dài; trọng tâm nằm ở Thiết kế & Thực nghiệm.
4. **Hình/Bảng không bị "mồ côi":** 100% Hình và Bảng đều được nhắc tên cụ thể trong văn bản trước/ngay sau vị trí đặt.
5. **Trích dẫn đầy đủ:** Mọi phát biểu số liệu, định nghĩa, mô hình kế thừa đều có trích dẫn; 100% mã trích dẫn trong bài có trong Danh mục Tài liệu tham khảo và ngược lại.
6. **Không dẫn chiếu mơ hồ:** Không còn các cụm *"bảng dưới đây"*, *"hình trên"*, *"mục sau"*.
7. **Thống nhất thuật ngữ & viết tắt:** Không trộn lẫn 2 cách dịch cho cùng 1 khái niệm; mọi từ viết tắt đều được giải nghĩa ở lần đầu và có trong Danh mục chữ viết tắt.
8. **Thống nhất dấu thập phân & đơn vị:** Không lẫn `.` và `,` trong số liệu.
9. **Sạch "mùi AI" & lỗi dịch máy:** Đã qua bước `clean` và kiểm tra bằng `scripts/audit_kltn.py`.
10. **Công thức đầy đủ chú thích:** Không có biến/ký hiệu nào xuất hiện trong công thức mà không giải thích ý nghĩa.
11. **Thảo luận khách quan:** Có so sánh với phương pháp nền (baseline) và có phân tích hạn chế/lỗi.
12. **Hình thức trình bày:** Căn lề, font chữ, giãn dòng, đánh số trang, đầu mục không nhảy cấp (`2.1` → `2.1.1`, không nhảy cóc sang `2.1.1.1`).
