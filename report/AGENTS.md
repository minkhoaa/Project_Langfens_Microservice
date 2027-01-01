# Quy tắc biên tập khóa luận Langfens

Áp dụng cho `report/KLTN0127_Langfens_Full_Thesis.md`, nguồn hợp nhất duy nhất để dựng Word/PDF. Ba tiêu đề cấp 1 `# PHỤ LỤC A.`, `# PHỤ LỤC B.` và `# PHỤ LỤC C.` nằm ngay sau phần `# TÀI LIỆU THAM KHẢO` trong cùng tệp. Không dùng các bản phụ lục rời trong `report/archive/` làm đầu vào. Dùng `.agents/skills/kltn-vietnamese-writing/SKILL.md` khi biên tập và chạy `python3 report/scripts/check_thesis.py` từ gốc dự án để kiểm tra.

**Viết cho người đọc cần đánh giá một quyết định thiết kế hoặc một kết luận nghiên cứu mà không cần mở mã nguồn.**

- **Chương 3:** Bắt đầu từ tình huống của người học hoặc người duyệt. Nêu ràng buộc, phương án đã chọn, lý do và giới hạn. Giữ thuật toán, công thức, sơ đồ và tham số cần để hiểu quyết định. Không kể lại trình tự gọi hàm.
- **Chương 4–5:** Nêu bài toán, xây dựng thuật toán, đối chứng, đơn vị đo và điều kiện so sánh. Diễn giải kết quả chính, trường hợp bất lợi và điều dữ liệu chưa cho phép kết luận. Dùng bảng cho số liệu chi tiết, không đọc lại từng ô thành văn xuôi.
- **Chi tiết triển khai:** Tên lớp, hàm, trường, tuyến API, biến môi trường, mã trạng thái, lệnh, đường dẫn, định danh mô hình dài và nhật ký thuộc Phụ lục A–C. Trong chính văn, bảng và chú thích, dùng tên nghiệp vụ hoặc tên mô hình ngắn, giải nghĩa thuật ngữ ở lần đầu. Không trình bày số liệu như mã nguồn. Khi chuyển chi tiết, giữ nguyên số liệu, đơn vị, ký hiệu, trích dẫn và dẫn chiếu đến nơi tra cứu. Đồng bộ mục lục và danh mục hình, bảng.

## Phát biểu đóng góp RQ1

- RQ1 có hai tầng đối chứng. **Koel gốc** không huấn luyện thêm bộ phân loại MDD: dùng CTC–Levenshtein để chẩn đoán S/O/I và CTC-GOP để phát hiện lỗi nhị phân trên âm đích. Ở tầng kiến trúc, so sánh **Conformer 18K với BiGRU 18K và Interleaved 18K** trên cùng dữ liệu, đặc trưng và quy trình hiệu chỉnh. Nêu khác biệt về số hạt giống. BiGRU 18K là đối chứng chính của H1; E2E U16 18K là phương án tinh chỉnh đầu cuối. Không dùng mốc phát triển nội bộ làm đối chứng và không đổi giả thuyết sau khi xem kết quả.
- Báo cáo riêng lời đọc, lời nói tự phát, lỗi chèn âm và cảnh báo trên tiếng bản ngữ. Phân biệt chênh lệch F1 theo **điểm phần trăm** với mức giảm **tương đối** của số cảnh báo mỗi câu. Không chuyển khoảng tin cậy giữa đối chứng, chỉ số hay giai đoạn. Lấy chênh lệch micro-$F_1$ và KTC 95% ở bước chọn mô hình từ `paired_bootstrap_95ci.comparisons` trong `research/pronunciation-rq1/evidence/koel_raw_baseline_20261227.json` (bootstrap ghép cặp theo cụm người nói, 1.000 mẫu, hạt giống 42). Không lấy hiệu các điểm đã làm tròn.
- Phân biệt kết quả chọn mô hình (Bảng 4.4) và chênh lệch kèm KTC 95% ở bước này (Bảng 4.5, Mục 4.3.1) với kết quả chạy lại từ âm thanh gốc (Bảng 4.6, Mục 4.3.2). Chạy lại trên cùng dữ liệu không phải xác nhận độc lập. Không suy từ độ chính xác chẩn đoán sang tiến bộ học tập hoặc điểm IELTS.
