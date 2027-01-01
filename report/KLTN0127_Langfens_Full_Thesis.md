**ĐẠI HỌC QUỐC GIA TP. HỒ CHÍ MINH**  
**TRƯỜNG ĐẠI HỌC CÔNG NGHỆ THÔNG TIN**  
**KHOA CÔNG NGHỆ PHẦN MỀM**

**NGUYỄN BÁ TRỌNG KHÔI**  
**TỪ MINH KHOA**

# KHÓA LUẬN TỐT NGHIỆP

**PHÁT TRIỂN HỆ THỐNG HỌC TIẾNG ANH TÍCH HỢP TRỢ LÝ AI HỘI THOẠI VÀ TỰ ĐỘNG TẠO NỘI DUNG BẰNG ĐA TÁC NHÂN**

**Developing an English Learning System with a Conversational AI Assistant and Multi-Agent Content Generation**

**CỬ NHÂN NGÀNH KỸ THUẬT PHẦN MỀM**

**TP. HỒ CHÍ MINH, 2026**

---

**ĐẠI HỌC QUỐC GIA TP. HỒ CHÍ MINH**  
**TRƯỜNG ĐẠI HỌC CÔNG NGHỆ THÔNG TIN**  
**KHOA CÔNG NGHỆ PHẦN MỀM**

**NGUYỄN BÁ TRỌNG KHÔI – 23520772**  
**TỪ MINH KHOA – 23520757**

# KHÓA LUẬN TỐT NGHIỆP

**PHÁT TRIỂN HỆ THỐNG HỌC TIẾNG ANH TÍCH HỢP TRỢ LÝ AI HỘI THOẠI VÀ TỰ ĐỘNG TẠO NỘI DUNG BẰNG ĐA TÁC NHÂN**

**Developing an English Learning System with a Conversational AI Assistant and Multi-Agent Content Generation**

**CỬ NHÂN NGÀNH KỸ THUẬT PHẦN MỀM**

**GIẢNG VIÊN HƯỚNG DẪN**  
**ThS. TRẦN THỊ HỒNG YẾN**

**TP. HỒ CHÍ MINH, 2026**

---

# THÔNG TIN HỘI ĐỒNG CHẤM KHÓA LUẬN TỐT NGHIỆP

Hội đồng chấm khóa luận tốt nghiệp, thành lập theo Quyết định số ………… ngày ………… của Hiệu trưởng Trường Đại học Công nghệ Thông tin.

---

# LỜI CẢM ƠN

Sau thời gian học tập và nghiên cứu tại Khoa Công nghệ Phần mềm, Trường Đại học Công nghệ Thông tin, Đại học Quốc gia TP. Hồ Chí Minh, chúng em đã hoàn thành khóa luận tốt nghiệp này. Kết quả đạt được là nhờ sự chỉ dẫn tận tình của giảng viên hướng dẫn cùng sự động viên từ gia đình và bạn bè.

Chúng em xin chân thành cảm ơn **ThS. Trần Thị Hồng Yến** đã trực tiếp hướng dẫn và góp ý xuyên suốt quá trình thực hiện đề tài. Những trao đổi nghiêm túc của cô về phương pháp nghiên cứu, cách thiết kế thực nghiệm đối chứng và tính trung thực khi diễn giải số liệu đã giúp chúng em định hình rõ ràng phạm vi đóng góp của khóa luận.

Chúng em xin trân trọng cảm ơn Ban Giám hiệu và quý thầy cô Khoa Công nghệ Phần mềm đã trang bị nền tảng kiến thức về kỹ thuật phần mềm, thiết kế hệ thống và xử lý dữ liệu trong suốt thời gian học đại học. Chúng em cũng xin gửi lời cảm ơn đến quý thầy cô trong Hội đồng chấm khóa luận đã dành thời gian đọc và phản biện để chúng em có thêm góc nhìn hoàn thiện đề tài.

Sau cùng, chúng em xin bày tỏ lòng biết ơn sâu sắc đến gia đình và gửi lời cảm ơn chân thành đến bạn bè đã luôn đồng hành, chia sẻ và tạo điều kiện thuận lợi nhất để chúng em hoàn thành khóa luận. Báo cáo chắc chắn vẫn còn những hạn chế, nên chúng em rất mong tiếp tục nhận được các ý kiến đóng góp quý báu từ quý thầy cô.

Kính chúc quý thầy cô sức khỏe, hạnh phúc và nhiều thành công trong giảng dạy và nghiên cứu.

*TP. Hồ Chí Minh, tháng 12 năm 2026*  
**Nguyễn Bá Trọng Khôi** và **Từ Minh Khoa**

---

# MỤC LỤC

- **CHƯƠNG 1. TỔNG QUAN ĐỀ TÀI**
  - 1.1. Bối cảnh và lý do chọn đề tài
  - 1.2. Mục tiêu, câu hỏi và giả thuyết nghiên cứu
  - 1.3. Đối tượng, phạm vi và giới hạn nghiên cứu
    - 1.3.1. Người dùng và phạm vi triển khai
    - 1.3.2. Dữ liệu tham chiếu, đạo đức nghiên cứu và bản quyền
  - 1.4. Phương pháp nghiên cứu
  - 1.5. Đóng góp của khóa luận
  - 1.6. Phân công công việc
  - 1.7. Bố cục khóa luận
- **CHƯƠNG 2. CƠ SỞ LÝ THUYẾT VÀ CÁC NGHIÊN CỨU LIÊN QUAN**
  - 2.1. Mô hình âm học tự giám sát và chẩn đoán lỗi phát âm (RQ1)
    - 2.1.1. Mô hình nền Koel0 và phương pháp giải mã chuỗi âm
    - 2.1.2. Căn chỉnh CTC–Viterbi và phát hiện lỗi nhị phân trên âm đích
  - 2.2. Điều phối đa tác nhân và kiểm định đề luyện tập (RQ2)
    - 2.2.1. Phân công tác nhân và bốn tiêu chí kiểm định kỹ thuật
    - 2.2.2. Giới hạn của kiểm định tất định và độ nhạy đối với quy ước biểu diễn
  - 2.3. Truy xuất tri thức và đánh giá phản hồi học thuật
    - 2.3.1. Truy xuất lai và hợp nhất thứ hạng tài liệu
    - 2.3.2. Thước đo sửa lỗi ngữ pháp và chấm bài viết IELTS
  - 2.4. Thước đo và phương pháp suy luận thống kê
  - 2.5. Nghiên cứu liên quan và khoảng trống nghiên cứu
    - 2.5.1. So sánh các công trình liên quan
    - 2.5.2. Khoảng trống nghiên cứu và yêu cầu tích hợp hệ thống
  - 2.6. Tiểu kết Chương 2
- **CHƯƠNG 3. THIẾT KẾ VÀ TRIỂN KHAI HỆ THỐNG LANGFENS**
  - 3.1. Yêu cầu chức năng và phi chức năng
    - 3.1.1. Tác nhân, ca sử dụng và quy trình nghiệp vụ
    - 3.1.2. Yêu cầu phi chức năng và các bất biến nghiệp vụ
  - 3.2. Kiến trúc hệ thống và toàn vẹn dữ liệu
    - 3.2.1. Phân rã hệ thống và các quyết định kiến trúc
    - 3.2.2. Kiến trúc thành phần, xác thực và bảo toàn nội dung giao đề
  - 3.3. Tích hợp các phân hệ AI vào quá trình học
    - 3.3.1. Trợ lý hội thoại bằng giọng nói và quyền kiểm soát bộ nhớ
    - 3.3.2. Kho học liệu và truy xuất lai phục vụ phản hồi
    - 3.3.3. Chấm bài viết hai giai đoạn và giải thích lỗi ngữ pháp
    - 3.3.4. Duy trì trạng thái bài làm, phản hồi phát âm và lịch ôn tập SM-2
  - 3.4. Tiểu kết Chương 3
- **CHƯƠNG 4. PHƯƠNG PHÁP VÀ THỰC NGHIỆM CHẨN ĐOÁN LỖI ÂM VỊ (RQ1)**
  - 4.1. Thuật toán chẩn đoán lỗi âm vị Koel0–Conformer
    - 4.1.1. Bài toán phân loại S/O/I, nguồn tham chiếu và độ phủ âm vị
    - 4.1.2. Đặc trưng đa nguồn và kiến trúc Conformer trên chuỗi xen kẽ
    - 4.1.3. Nguồn gốc bộ trọng số, hiệu chỉnh ngưỡng và xử lý bản thu dài
  - 4.2. Thiết kế thực nghiệm chẩn đoán lỗi âm vị
    - 4.2.1. Đơn vị quan sát và tiêu chuẩn khớp lỗi
    - 4.2.2. Hai tầng đối chứng và bộ dữ liệu kiểm thử
  - 4.3. Kết quả trên các tập chuẩn và phân tích lỗi
    - 4.3.1. Lựa chọn mô hình và khoảng tin cậy bootstrap ghép cặp
    - 4.3.2. Đánh giá trực tiếp trên tín hiệu âm thanh gốc
    - 4.3.3. Sai số định vị và sai số phân loại lỗi
    - 4.3.4. Kết quả phát hiện lỗi nhị phân trên âm đích so với CTC-GOP
    - 4.3.5. Sai số theo loại lỗi, người nói và âm vị trên Held-6 và SAA-27
    - 4.3.6. Đối chiếu giao thức với các nghiên cứu trước
  - 4.4. Tương quan với điểm phát âm trong bài thi thử IELTS Speaking
    - 4.4.1. Nguồn điểm tham chiếu và đơn vị quan sát
    - 4.4.2. Độ phủ âm vị và mật độ cảnh báo theo bản ghi
    - 4.4.3. Ảnh hưởng của định dạng ghi âm và kênh thu
    - 4.4.4. So sánh tương quan với điểm phát âm và điểm tổng
  - 4.5. Tiểu kết Chương 4
- **CHƯƠNG 5. SINH ĐỀ ĐA TÁC NHÂN (RQ2) VÀ ĐÁNH GIÁ CÁC PHÂN HỆ HỖ TRỢ**
  - 5.1. Quy trình sinh đề đa tác nhân và kiểm duyệt phiên bản
    - 5.1.1. Điều phối tác nhân và bốn tầng xử lý nghiệp vụ
    - 5.1.2. Kiểm định tất định, cơ chế sửa lỗi và quản lý phiên bản
  - 5.2. Thiết kế thực nghiệm đối chiếu ba phương án sinh đề
    - 5.2.1. Điều kiện chung và đặc điểm của ba phương án
    - 5.2.2. Tiêu chí đánh giá, chi phí và suy luận thống kê
  - 5.3. Kết quả thực nghiệm sinh đề Reading và phân tích lỗi cấu trúc
    - 5.3.1. Tỷ lệ đạt và chi phí trước và sau chuẩn hóa lược đồ Reading
    - 5.3.2. Nghiệm thu theo quy tắc mở rộng và điều kiện nhập hệ thống
    - 5.3.3. Phân tích trường hợp sửa câu điền khuyết điển hình
    - 5.3.4. Phân loại lỗi cấu trúc theo phương án sinh đề
  - 5.4. Kết quả thực nghiệm sinh đề Grammar, độ ổn định và tổng hợp RQ2
    - 5.4.1. Tỷ lệ đạt, thời gian và chi phí sinh đề Grammar qua hai đợt
    - 5.4.2. Đối chiếu hai miền và giới hạn điều kiện nhập đề Grammar
    - 5.4.3. Độ ổn định theo yêu cầu và tổng hợp kết luận cho RQ2
  - 5.5. Đánh giá thăm dò các phân hệ hỗ trợ học tập
    - 5.5.1. Đánh giá thăm dò trợ lý hội thoại bằng giọng nói
    - 5.5.2. Truy xuất học liệu, chấm bài viết và sửa lỗi ngữ pháp
  - 5.6. Tiểu kết Chương 5
- **CHƯƠNG 6. KẾT LUẬN VÀ HƯỚNG PHÁT TRIỂN**
  - 6.1. Kết quả nghiên cứu
  - 6.2. Hạn chế của nghiên cứu
  - 6.3. Hướng phát triển
- **TÀI LIỆU THAM KHẢO**
- **PHỤ LỤC A. ĐẶC TẢ NGHIỆP VỤ VÀ MÔ HÌNH HỆ THỐNG**
  - A.1. Phân công trách nhiệm nghiệp vụ và phạm vi quản lý dữ liệu
  - A.2. Đặc tả nghiệp vụ các ca sử dụng trọng tâm
  - A.3. Mô hình dữ liệu miền và vòng đời trạng thái nghiệp vụ
- **PHỤ LỤC B. DANH MỤC KÝ HIỆU TOÁN HỌC**
  - B.1. Ký hiệu trong bài toán chẩn đoán lỗi âm vị (RQ1)
  - B.2. Ký hiệu trong bài toán sinh đề đa tác nhân (RQ2)
  - B.3. Ký hiệu trong thiết kế hệ thống và phản hồi học thuật

# DANH MỤC HÌNH

- **Hình 1.1.** Chuỗi bài toán, câu hỏi nghiên cứu và phạm vi kiểm chứng trong Langfens
- **Hình 2.1.** Trích đặc trưng từ Koel0 và phân loại lỗi âm vị bằng bốn khối Conformer
- **Hình 2.2.** Minh họa căn chỉnh cưỡng bức CTC–Viterbi và hai nhánh phân loại lỗi thay âm, bỏ âm trên âm đích cùng lỗi chèn âm trên khe chèn
- **Hình 3.1.** Biểu đồ ca sử dụng UML của người học, người duyệt nội dung và quản trị viên
- **Hình 3.2.** Kiến trúc thành phần và quan hệ giao tiếp giữa các phân hệ của Langfens
- **Hình 3.3.** Giao diện trợ lý hội thoại hai chiều với bốn chế độ và khu vực hiển thị nguồn học liệu ngữ pháp
- **Hình 3.4.** Giao diện luyện đọc theo mẫu hiển thị cảnh báo âm vị và vùng bất định từ Koel0–Conformer
- **Hình 4.1.** So sánh chỉ số $F_1$ giữa các cấu hình chẩn đoán âm vị và ma trận nhầm lẫn của Conformer 18K trên L2-ARCTIC Held-6
- **Hình 4.2.** Quan hệ giữa wPER và điểm phát âm trên 93 bản ghi và phân phối wPER theo nhóm điểm của 71 bài thi liên tục
- **Hình 5.1.** Quy trình sinh đề đa tác nhân với bốn tầng xử lý nghiệp vụ từ thực thi đến phát hành
- **Hình 5.2.** Tỷ lệ đạt của đề Reading trước và sau chuẩn hóa lược đồ cùng chi phí và thời gian sinh đề ở đợt thực nghiệm thứ hai
- **Hình A.1.** Mô hình thực thể–liên kết khái niệm của năm miền dữ liệu cốt lõi
- **Hình A.2.** Biểu đồ lớp miền cho cụm giao đề bất biến và xử lý tác vụ bất đồng bộ
- **Hình A.3.** Vòng đời trạng thái nghiệp vụ của bốn thực thể cốt lõi
- **Hình A.4.** Mô hình thực thể–liên kết mở rộng cho bốn miền còn lại cùng phân vùng đánh giá đầu vào và nhập vai

# DANH MỤC BẢNG

- **Bảng 1.1.** Câu hỏi nghiên cứu, giả thuyết, đơn vị quan sát và tiêu chí đánh giá chính
- **Bảng 1.2.** Các nhóm dữ liệu âm thanh và vai trò trong nghiên cứu RQ1
- **Bảng 1.3.** Phân công công việc và tỷ lệ đóng góp của hai sinh viên
- **Bảng 2.1.** Minh họa quy ước căn chỉnh và gán nhãn ba dạng lỗi phát âm S, O và I
- **Bảng 2.2.** Hệ thống thước đo đánh giá các nhiệm vụ nghiên cứu trong khóa luận
- **Bảng 2.3.** Phương pháp ước lượng độ bất định và kiểm định giả thuyết thống kê
- **Bảng 2.4.** Đối chiếu các công trình nghiên cứu liên quan theo đơn vị đánh giá và giới hạn áp dụng
- **Bảng 3.1.** Các nhóm yêu cầu chức năng, thuộc tính chất lượng và bất biến nghiệp vụ của hệ thống Langfens
- **Bảng 3.2.** Phân tầng thành phần kiến trúc, trách nhiệm và cơ sở lựa chọn
- **Bảng 3.3.** Các quyết định kiến trúc chính và đánh đổi thiết kế của Langfens
- **Bảng 3.4.** Thành phần kho học liệu lõi phục vụ truy xuất tăng cường
- **Bảng 4.1.** Cấu hình Koel0–Conformer trong phân hệ chẩn đoán lỗi âm vị
- **Bảng 4.2.** Cấu trúc phân rã 212 chiều đặc trưng âm đích và 162 chiều đặc trưng khe chèn trong Koel0–Conformer
- **Bảng 4.3.** Tổng hợp các bộ dữ liệu chuẩn sử dụng trong thực nghiệm chẩn đoán lỗi âm vị
- **Bảng 4.4.** Hai tầng đối chứng chẩn đoán âm vị trên lời đọc, lời nói tự phát và tiếng bản ngữ
- **Bảng 4.5.** Chênh lệch micro-$F_1$ và khoảng tin cậy 95% ghép cặp theo cụm người nói của Conformer 18K so với từng đối chứng ở bước lựa chọn mô hình
- **Bảng 4.6.** Độ chính xác cảnh báo, độ thu hồi, micro-$F_1$ và cảnh báo giả khi đánh giá trực tiếp trên tín hiệu âm thanh gốc
- **Bảng 4.7.** Phát hiện lỗi nhị phân trên âm đích của Koel0 nguyên bản (CTC-GOP) và Conformer 18K
- **Bảng 4.8.** Phân tích hiệu năng của Conformer 18K theo nhóm người nói tiếng Việt và theo hai âm vị tiêu biểu trên Held-6
- **Bảng 4.9.** Đối chiếu giao thức của Langfens với các công trình MDD giai đoạn 2021–2024
- **Bảng 4.10.** Tương quan giữa wPER và điểm thi thử theo nguồn điểm, định dạng ghi âm và cách tổng hợp
- **Bảng 4.11.** So sánh hai tương quan phụ thuộc giữa chỉ báo âm vị với điểm phát âm và điểm nói tổng thể trên cùng bản ghi thi thử
- **Bảng 5.1.** Quyền biên tập và điều kiện chuyển trạng thái của đề nhập tự động
- **Bảng 5.2.** Đối chiếu cấu trúc điều phối, công cụ và chính sách sửa lỗi của ba phương án sinh đề A, B và C
- **Bảng 5.3.** Vai trò và đơn giá quy đổi của các mô hình ngôn ngữ trong thực nghiệm (USD trên một triệu token)
- **Bảng 5.4.** Tỷ lệ đạt và chi phí mỗi đề Reading qua hai đợt trước và sau chuẩn hóa lược đồ
- **Bảng 5.5.** Kết quả nghiệm thu theo quy tắc mở rộng và điều kiện sử dụng thực tế trên 30 yêu cầu Reading ở đợt 2
- **Bảng 5.6.** Phân loại bốn nhóm lỗi cấu trúc trên đầu ra Reading ban đầu hợp lệ cú pháp qua hai đợt
- **Bảng 5.7.** Kết quả kiểm định, thời gian và chi phí sinh đề Grammar qua hai đợt
- **Bảng 5.8.** Kết quả kiểm chứng mở rộng sau chuẩn hóa lược đồ ở ba mức độ phức tạp (900 lượt: 100 Grammar, 100 Reading 13 câu và 100 Reading đầy đủ 40 câu)
- **Bảng 5.9.** Kết quả đánh giá thăm dò 24 lượt hội thoại giọng nói của trợ lý Langfens
- **Bảng 5.10.** Kết quả truy xuất, truy nguyên nguồn và kiểm soát căn cứ đối với truy vấn ngoài phạm vi
- **Bảng 5.11.** Kết quả đánh giá phân hệ chấm bài viết hai giai đoạn trên 35 bài luận nội bộ trước và sau cải thiện ổn định và trích dẫn
- **Bảng 5.12.** Kết quả sửa lỗi ngữ pháp trên 36 văn bản nội bộ theo ba tiêu chuẩn đối chiếu
- **Bảng 6.1.** Tổng hợp kết quả nghiên cứu chính và phạm vi áp dụng của Langfens
- **Bảng A.1.** Danh mục 12 dịch vụ, phân hệ AI và phạm vi dữ liệu của Langfens
- **Bảng A.2.** Đặc tả nghiệp vụ các ca sử dụng trọng tâm của hệ thống Langfens (UC-01a đến UC-08b)
- **Bảng B.1.** Danh mục ký hiệu toán học cho bài toán chẩn đoán lỗi âm vị
- **Bảng B.2.** Danh mục ký hiệu toán học cho bài toán sinh đề đa tác nhân
- **Bảng B.3.** Danh mục ký hiệu toán học cho thiết kế hệ thống và phản hồi học thuật

# DANH MỤC TỪ VIẾT TẮT

| Viết tắt | Thuật ngữ hoặc tên gọi | Nghĩa trong khóa luận |
| :--- | :--- | :--- |
| AGPL | GNU Affero General Public License | Giấy phép công cộng GNU Affero (như AGPL-3.0) |
| AI | Artificial Intelligence | Trí tuệ nhân tạo |
| AP | Average Precision | Độ chính xác trung bình theo các mức thu hồi |
| ARPAbet | ARPA Phonetic Alphabet | Bộ ký hiệu phiên âm tiếng Anh (dùng 39 âm vị cơ sở trong khóa luận) |
| ASR | Automatic Speech Recognition | Nhận dạng tiếng nói tự động |
| BiGRU | Bidirectional Gated Recurrent Unit | Mạng hồi tiếp hai chiều sử dụng đơn vị có cổng |
| BM25 | Best Matching 25 | Hàm xếp hạng tài liệu dựa trên từ khóa |
| CC | Creative Commons | Hệ thống giấy phép Creative Commons (như CC BY-NC 4.0: Ghi công – Phi thương mại) |
| CEFR | Common European Framework of Reference for Languages | Khung tham chiếu chung châu Âu về ngôn ngữ |
| CER | Character Error Rate | Tỷ lệ lỗi ở cấp độ ký tự |
| CTC | Connectionist Temporal Classification | Phân loại chuỗi theo thời gian không cần ranh giới từng nhãn |
| E2E | End-to-End | Từ đầu đến cuối (độ trễ toàn trình hoặc mô hình tích hợp) |
| ERRANT | ERRor ANnotation Toolkit | Bộ công cụ căn chỉnh, phân loại và đánh giá các phép sửa lỗi ngữ pháp |
| FA | False Alarm | Cảnh báo giả tại vị trí không có lỗi tham chiếu |
| FN | False Negative | Âm tính giả (lỗi bị bỏ sót hoặc phân loại nhầm) |
| FP | False Positive | Dương tính giả (cảnh báo giả hoặc phân loại nhầm) |
| FP32 | Single-Precision Floating-Point (32-bit) | Định dạng số thực dấu phẩy động độ chính xác đơn 32 bit |
| FPR | False Positive Rate | Tỷ lệ cảnh báo giả trên các vị trí không có lỗi |
| GEE | Grammatical Error Explanation | Nhiệm vụ giải thích lỗi ngữ pháp |
| GELU | Gaussian Error Linear Unit | Hàm kích hoạt đơn vị tuyến tính sai số Gauss |
| GLU | Gated Linear Unit | Đơn vị tuyến tính có cổng |
| GOP | Goodness of Pronunciation | Chỉ số đánh giá mức độ phù hợp của phát âm |
| GPL | GNU General Public License | Giấy phép công cộng GNU (như GPL-3.0) |
| IELTS | International English Language Testing System | Kỳ thi đánh giá năng lực tiếng Anh quốc tế |
| IPA | International Phonetic Alphabet | Bảng ký hiệu ngữ âm quốc tế |
| JSON | JavaScript Object Notation | Định dạng trao đổi dữ liệu có cấu trúc dựa trên văn bản |
| KTC | Khoảng tin cậy | Khoảng ước lượng tham số với mức tin cậy xác định |
| LDC | Linguistic Data Consortium | Tổ chức cung cấp ngữ liệu ngôn ngữ học (đơn vị phát hành TIMIT) |
| LLM | Large Language Model | Mô hình ngôn ngữ lớn |
| Macro-SOI | Macro-averaged $F_1$ across S, O, I | Trung bình không trọng số chỉ số $F_1$ trên ba loại lỗi S, O, I |
| MAE | Mean Absolute Error | Sai số tuyệt đối trung bình |
| MDD | Mispronunciation Detection and Diagnosis | Phát hiện và chẩn đoán lỗi phát âm |
| MRR | Mean Reciprocal Rank | Trung bình nghịch đảo thứ hạng của nguồn liên quan đầu tiên |
| NFR | Non-Functional Requirement | Yêu cầu phi chức năng |
| OOS | Out of Scope | Yêu cầu nằm ngoài phạm vi học liệu |
| P50 | 50th Percentile | Trung vị (phân vị thứ 50) |
| P95 | 95th Percentile | Phân vị thứ 95 |
| PCA | Principal Component Analysis | Phân tích thành phần chính |
| PER | Phoneme Error Rate | Tỷ lệ lỗi âm vị |
| QGEval | Question Generation Evaluation | Khung đánh giá chất lượng câu hỏi sinh tự động |
| RAG | Retrieval-Augmented Generation | Sinh phản hồi có tăng cường truy xuất tri thức |
| ROC-AUC | Area Under the Receiver Operating Characteristic Curve | Diện tích dưới đường cong đặc trưng hoạt động |
| RQ1 | Research Question 1 | Câu hỏi nghiên cứu 1 (chẩn đoán lỗi âm vị) |
| RQ2 | Research Question 2 | Câu hỏi nghiên cứu 2 (sinh đề luyện tập tự động) |
| RRF | Reciprocal Rank Fusion | Hợp nhất danh sách xếp hạng theo nghịch đảo thứ hạng |
| S/O/I | Substitution / Omission / Insertion | Ba loại lỗi phát âm: thay âm, bỏ âm và chèn âm |
| SAA | Speech Accent Archive | Kho dữ liệu lời đọc tiếng Anh đa giọng |
| SiLU | Sigmoid Linear Unit | Hàm kích hoạt đơn vị tuyến tính sigmoid |
| SM-2 | SuperMemo 2 | Thuật toán lập lịch ôn tập ngắt quãng |
| STT | Speech-to-Text | Chuyển tiếng nói thành văn bản |
| TP | True Positive | Dương tính thật (dự đoán đúng cả vị trí và loại lỗi, hoặc đúng vị trí theo tiêu chuẩn nhị phân) |
| TTFA | Time to First Audio Frame | Thời gian chờ đến khung âm thanh phản hồi đầu tiên |
| TTS | Text-to-Speech | Tổng hợp tiếng nói từ văn bản |
| UC | Use Case | Ca sử dụng |
| UML | Unified Modeling Language | Ngôn ngữ mô hình hóa thống nhất |
| USD | United States Dollar | Đô la Mỹ |
| WER | Word Error Rate | Tỷ lệ lỗi từ so với văn bản tham chiếu |
| wPER | Weighted Phoneme Error Rate | Mật độ cảnh báo âm vị có trọng số (chỉ báo quy ước của khóa luận) |
| XLSR | Cross-Lingual Speech Representations | Biểu diễn tiếng nói tự giám sát xuyên ngôn ngữ (như XLSR-53) |

---

# TÓM TẮT KHÓA LUẬN

Một hệ thống nhận dạng tiếng nói có thể chép đúng từ dù người học lược bỏ phụ âm cuối; tương tự, câu hỏi sinh tự động đúng cấu trúc vẫn có thể mơ hồ về đáp án. Khóa luận xây dựng nền tảng tự học IELTS Langfens tích hợp trợ lý hội thoại, phản hồi phát âm, chấm viết và kiểm duyệt đề tự động, trao quyền kiểm soát bộ nhớ cá nhân và cố định bản chụp đề cho các bài thi có cấu trúc.

Về chẩn đoán lỗi âm vị, Conformer 18K vượt Koel0 nguyên bản (CTC–Levenshtein): tăng 8,00 điểm phần trăm micro-$F_1$ trên L2-ARCTIC Held-6 và giảm tương đối 95,1% cảnh báo giả/câu trên TIMIT Core, nhưng chưa có lợi thế thống kê trên lời nói tự phát nhỏ. Tuy nhiên, trên cùng đặc trưng Koel0 và tập 18K, chưa đủ bằng chứng Conformer vượt mạng hồi tiếp hai chiều có cổng (BiGRU): micro-$F_1$ trên EpaDB TEST thấp hơn (0,6954 so với 0,6960) và cả 8 KTC 95% của chênh lệch micro-$F_1$ ở bước chọn mô hình so với BiGRU và Interleaved đều chứa 0, dù $F_1$ chèn âm trên Held-6 tăng 4,94 điểm phần trăm. Trên 93 bản ghi thi thử IELTS Speaking ngoài miền, wPER chỉ tương quan nghịch mức trung bình với điểm phát âm (Spearman $\rho=-0{,}4467$), chưa đủ căn cứ quy đổi điểm IELTS.

Về sinh đề luyện tập, khóa luận so sánh ba phương án sinh trực tiếp (A), tự rà soát tuần tự (B) và đa tác nhân (C) trên 30 yêu cầu Reading và 30 yêu cầu Grammar qua hai đợt cơ sở (360 lượt). Ở đầu ra Reading ban đầu, C đạt 24/30 mỗi đợt còn A và B đạt 0/30 (McNemar hai phía, $p=1{,}192\times 10^{-7}$); tuy nhiên sau chuẩn hóa hai quy ước cấp nhóm ở đợt 2, B tăng lên 27/30 so với 25/30 của C ($p=0{,}727$). Khi chuẩn hóa siêu dữ liệu ngay từ đặc tả và lược đồ rồi kiểm chứng mở rộng trên 100 yêu cầu Reading và 100 yêu cầu Grammar cho mỗi phương án (600 lượt), phương án B đạt 98/100 đề Reading (98/100 đủ điều kiện nhập hệ thống) và 100/100 đề Grammar. Kết quả này ngang bằng tỷ lệ đạt kỹ thuật của C (98/100 và 100/100; 97/100 và 100/100 đủ điều kiện nhập), trong khi chi phí mỗi đề đạt của C gấp 5,17 lần B ở Reading, 3,47 lần ở Grammar và 4,63 lần khi gộp hai miền. Trên đợt kiểm chứng quy mô lớn gồm 100 đề Reading đầy đủ 40 câu ba đoạn văn cho mỗi phương án (300 đề), lợi thế đa tác nhân thể hiện rõ khi C đạt 84/100 so với 66/100 của B ($p=6{,}43\times 10^{-3}$) và 43/100 của A ($p=2{,}72\times 10^{-8}$). Tuy nhiên, chi phí mỗi đề đạt của C cao gấp 4,19 lần B; do đó ghép ba phiên sinh đơn đoạn của B vẫn có lợi thế hơn về cả độ tin cậy ước tính lẫn chi phí so với sinh nguyên khối 40 câu. Ở phân hệ chấm viết nội bộ 35 bài sau cải thiện điều tiết tần suất và đa dạng hóa dẫn chứng, tỷ lệ hoàn tất tăng từ 25/35 lên 35/35 (100,0%, MAE 0,7429 điểm) và độ phủ trích dẫn tăng từ 24,0% lên 50,7% tiêu chí (71/71 trích dẫn khớp nguồn).

Kết quả khẳng định cần tách bạch tiêu chuẩn kỹ thuật với giá trị sư phạm trong hệ thống học ngoại ngữ ứng dụng AI. Khóa luận chưa đánh giá hiệu quả học tập dài hạn trên người học và chưa có chuyên gia thẩm định mù chất lượng sư phạm của đề sinh tự động cùng phản hồi viết, ngữ pháp.

Báo cáo khóa luận gồm 6 chương chính và 2 phụ lục với nội dung cụ thể như sau:

- Chương 1. Tổng quan đề tài: trình bày bối cảnh bài toán tự luyện IELTS, mục tiêu, hai câu hỏi nghiên cứu cùng giả thuyết kiểm định, đối tượng và phạm vi triển khai, rà soát đạo đức và giấy phép bản quyền, phương pháp nghiên cứu và đóng góp của khóa luận.
- Chương 2. Cơ sở lý thuyết và các nghiên cứu liên quan: hệ thống hóa kiến thức về mô hình âm học tự giám sát, điều phối đa tác nhân sinh đề, truy xuất tri thức lai, hệ thống thước đo, phương pháp suy luận thống kê và khoảng trống nghiên cứu.
- Chương 3. Thiết kế và triển khai hệ thống Langfens: trình bày yêu cầu chức năng, các bất biến nghiệp vụ, kiến trúc 12 dịch vụ tách biệt, cơ chế cô lập khóa xác thực và lưu trữ hướng đa nút, bảo toàn bản chụp đề và tích hợp các phân hệ AI vào luồng học tập.
- Chương 4. Phương pháp và thực nghiệm chẩn đoán lỗi âm vị (RQ1): mô tả thuật toán Koel0–Conformer, minh bạch hóa dữ liệu huấn luyện và nguy cơ trùng dữ liệu mô hình nền, thiết kế đối chứng hai tầng, kết quả trên năm tập chuẩn và phân tích tương quan ngoài miền.
- Chương 5. Sinh đề đa tác nhân (RQ2) và đánh giá các phân hệ hỗ trợ: trình bày quy trình kiểm duyệt bốn tầng, thực nghiệm cơ sở 360 lượt, kiểm chứng mở rộng 600 lượt sau chuẩn hóa lược đồ, kiểm chứng đề Reading đầy đủ 40 câu và đánh giá các phân hệ hội thoại, truy xuất, chấm viết, sửa ngữ pháp.
- Chương 6. Kết luận và hướng phát triển: tổng hợp kết quả theo từng câu hỏi nghiên cứu và phạm vi áp dụng, phân tích các hạn chế còn tồn tại về thẩm định sư phạm, dữ liệu, kiến trúc và bản quyền, đồng thời đề xuất hướng phát triển tiếp theo.

---

# CHƯƠNG 1. TỔNG QUAN ĐỀ TÀI

*Chương này trình bày bối cảnh thực tế của việc tự luyện thi IELTS với công cụ trí tuệ nhân tạo, xác định mục tiêu, hai câu hỏi nghiên cứu (RQ1, RQ2) cùng các giả thuyết kiểm định tương ứng. Nội dung chương đồng thời khoanh vùng đối tượng sử dụng, rà soát vấn đề đạo đức dữ liệu và bản quyền phần mềm, mô tả phương pháp thực nghiệm, tổng hợp đóng góp chính và giới thiệu bố cục toàn khóa luận.*

## 1.1. Bối cảnh và lý do chọn đề tài

Khi tự luyện nói cho kỳ thi IELTS, người học thường mắc các sai lệch âm vị tinh tế mà công cụ nhận dạng tiếng nói tự động (ASR) [1] dễ bỏ qua. Chẳng hạn, khi đọc từ *booked* nhưng lược bỏ phụ âm cuối /t/, hệ thống ASR vẫn có thể chép đúng từ nhờ âm đầu và ngữ cảnh câu. Ngược lại, nếu công cụ đánh dấu mọi khác biệt so với một cách phát âm mẫu duy nhất, người học dễ nhận cảnh báo không cần thiết cho các biến thể tự nhiên. Ngoài phụ âm cuối đơn lẻ, người học còn thường mắc lỗi ở cụm phụ âm cuối, phụ âm tắc (/t/, /d/) và phụ âm xát (/s/, /z/, /θ/). Nếu phản hồi chỉ dừng ở điểm số tổng thể, họ không biết đã thay âm, bỏ âm hay chèn âm để điều chỉnh cấu âm. Vì vậy, bài toán phát hiện và chẩn đoán lỗi phát âm (MDD) cần đối chiếu biểu diễn âm học [2] với chuỗi âm vị tham chiếu [3] và được kiểm chứng trên dữ liệu có chú giải âm vị [4]. Trong hội thoại tự do, bản chép lời tự động đồng thời tạo ra chuỗi tham chiếu nên sai số nhận dạng ban đầu có thể làm lệch đối tượng đánh giá.

Tương tự, với phản hồi ngữ pháp, cần tách biệt độ chính xác của phép sửa lỗi [5] khỏi chất lượng lời giải thích [6]. Đồng thời, khi trợ lý lưu thông tin về những lỗi người học đã mắc qua nhiều buổi học, người học phải có quyền chủ động cho phép, thu hồi và xóa dữ liệu cá nhân.

Ở góc độ biên soạn học liệu, sinh đề luyện tập có cấu trúc đặt ra ranh giới rõ giữa tính hợp lệ hình thức và chất lượng sư phạm. Một câu điền khuyết đọc hiểu có đáp án xuất hiện nguyên văn trong đoạn văn vẫn có thể chấp nhận nhiều cách diễn đạt hợp lý khác, hoặc dễ bị đoán ra chỉ nhờ khớp từ khóa. Hệ thống có thể kiểm tra tự động số lượng câu, lược đồ, liên kết vị trí trống với đáp án và giới hạn số từ, nhưng người duyệt vẫn cần thẩm định độ rõ và khả năng trả lời của câu hỏi [7], cũng như độ hợp lý của phương án nhiễu và sự phù hợp trình độ. Việc phân công nhiều tác nhân đảm nhiệm riêng khâu viết đoạn, soạn câu hỏi và rà soát [8] có thể cải thiện mức tuân thủ cấu trúc nhưng làm tăng chi phí và thời gian xử lý.

Hai bài toán này tương ứng với hai khâu trong nền tảng tự học Langfens: tạo và kiểm duyệt học liệu trước khi luyện tập; hỗ trợ qua trợ lý hội thoại và phản hồi phát âm, ngữ pháp, bài viết trong hoặc sau quá trình thực hành. Khóa luận tập trung kiểm chứng định lượng hai câu hỏi nghiên cứu cốt lõi bằng các thiết kế đối chứng độc lập; phạm vi nghiên cứu chưa bao gồm cơ chế tự động sinh đề đọc hiểu dựa trên lịch sử lỗi phát âm cá nhân.

## 1.2. Mục tiêu, câu hỏi và giả thuyết nghiên cứu

Mục tiêu chung của khóa luận là thiết kế, xây dựng và đánh giá thực nghiệm nền tảng tự học IELTS Langfens tích hợp trợ lý trí tuệ nhân tạo (AI) hội thoại và quy trình sinh đề đa tác nhân. Mục tiêu này được cụ thể hóa thành ba nội dung chính:

- Xây dựng hệ thống luyện thi bảo đảm quyền kiểm soát bộ nhớ cá nhân và tính nhất quán giữa đề đã phê duyệt với căn cứ chấm điểm.
- Đánh giá khả năng chẩn đoán ba dạng lỗi âm vị gồm thay âm (S), bỏ âm (O) và chèn âm (I) của mô hình phát âm so với đối chứng nền và đối chứng kiến trúc, đồng thời khảo sát tương quan ngoài miền trên bài thi thử IELTS Speaking.
- Đối chiếu tỷ lệ tuân thủ cấu trúc, độ nhạy đối với quy ước biểu diễn, chi phí và thời gian giữa ba phương án sinh đề trên hai miền đọc hiểu (Reading) và ngữ pháp (Grammar).

**RQ1.** Khi có chuỗi âm vị tham chiếu, phương pháp chẩn đoán phát âm đạt mức độ chính xác đến đâu trong việc định vị và phân biệt ba dạng lỗi thay âm (S), bỏ âm (O) và chèn âm (I)? Trên tập bản ghi thi thử IELTS Speaking ngoài miền, mật độ cảnh báo âm vị có trọng số (wPER) liên hệ như thế nào với điểm phát âm được công bố?

**H1.** Trên cả hai tập lời đọc mục tiêu là L2-ARCTIC Held-6 và EpaDB TEST, bộ phân loại dựa trên Conformer trên nền đặc trưng Koel0 (gọi tắt là Koel0–Conformer) đạt micro-$F_1$ chẩn đoán cao hơn mạng hồi tiếp hai chiều có cổng (BiGRU) khi dùng chung biểu diễn nền và cùng quy trình hiệu chỉnh. Tiêu chuẩn xác nhận H1 yêu cầu Conformer có micro-$F_1$ (khớp đồng thời vị trí và loại lỗi) cao hơn BiGRU trên cả hai tập mục tiêu kèm cận dưới KTC 95% ghép cặp theo cụm người nói dương; chênh lệch riêng ở lỗi chèn âm và tương quan ngoài miền thuộc phần phân tích bổ trợ.

Khóa luận tổ chức hai tầng đối chứng để phân biệt mức cải thiện so với Koel0 nguyên bản với chênh lệch giữa các kiến trúc dùng chung đặc trưng và dữ liệu huấn luyện. Tầng thứ nhất giữ cố định Koel0 nguyên bản không huấn luyện thêm trên nhãn lỗi phát âm, gồm nhánh giải mã phân loại chuỗi theo thời gian (CTC–Levenshtein) cho S/O/I và chỉ số phù hợp phát âm (CTC-GOP) cho phát hiện nhị phân trên âm đích. Tầng thứ hai đối chiếu ba kiến trúc dùng chung đặc trưng Koel0 và cùng tập huấn luyện 18K (18.106 đoạn), gồm BiGRU 18K (đối chứng chính của H1), Interleaved 18K (xen kẽ BiGRU–Conformer) và Conformer 18K, kèm mốc tham khảo tinh chỉnh đầu cuối (chi tiết cấu hình trình bày tại Mục 4.2.2).

**RQ2.** Với cùng mô hình ngôn ngữ lớn (LLM) và cùng tập yêu cầu biên soạn, ba phương án gồm sinh trực tiếp (A), tự rà soát tuần tự (B) và điều phối đa tác nhân (C) khác nhau như thế nào về tỷ lệ tuân thủ cấu trúc, chi phí và thời gian? Trên đề Reading, thứ hạng tỷ lệ đạt có thay đổi khi chuẩn hóa quy ước biểu diễn cấp nhóm mà không đổi nội dung đề hay không?

**H2a.** Trên đầu ra Reading ban đầu, phương án C đạt tỷ lệ vượt đủ bốn tiêu chí kiểm định cao hơn cả A và B trong hai phép kiểm định McNemar chính xác hai phía (C–A và C–B) trên các cặp bất đồng ở mức ý nghĩa $\alpha=0{,}05$. Tái kiểm định sau chuẩn hóa quy ước biểu diễn là phân tích độ nhạy hậu nghiệm nhằm định lượng tác động của sai khác hình thức.

**H2b.** Ở cả Reading và Grammar, phương án C có chi phí mỗi yêu cầu và trung vị thời gian sinh đề cao hơn so với B. Trong các điều kiện cả hai phương án cùng có đề đạt, chi phí bình quân mỗi đề đạt của C cũng cao hơn B (trường hợp mẫu số bằng 0 mang giá trị không xác định).

Khóa luận không đưa chất lượng sư phạm của đề (độ rõ câu hỏi, độ hợp lý của phương án nhiễu và mức độ phù hợp trình độ) vào giả thuyết chính thức của RQ2, vì nội dung này cần chuyên gia khảo thí thẩm định mù (Mục 6.2 và Mục 6.3). Do chính sách tự sửa cú pháp của B khác nhau giữa hai đợt, H2a được kiểm định và H2b được đối chiếu riêng theo từng đợt. Bảng 1.1 tóm tắt mối liên hệ giữa hai câu hỏi nghiên cứu, các giả thuyết kiểm định, đơn vị quan sát và tiêu chí đánh giá chính (chi tiết thước đo trình bày tại Mục 2.4; các phân hệ hỗ trợ được đánh giá ở cấp thành phần theo Mục 1.4).

**Bảng 1.1.** Câu hỏi nghiên cứu, giả thuyết, đơn vị quan sát và tiêu chí đánh giá chính

| Hướng nghiên cứu | Giả thuyết | Đơn vị quan sát | Tiêu chí đánh giá chính |
| :--- | :---: | :--- | :--- |
| Chẩn đoán lỗi âm vị (RQ1) | H1 | Âm vị đích, khe chèn và bản thu | Chính: micro-$F_1$ khớp đồng thời vị trí và loại lỗi trên L2-ARCTIC Held-6 và EpaDB TEST. Bổ trợ: trung bình cộng ba điểm $F_1$ của S, O và I (Macro-SOI), $F_1$ chèn âm, số cảnh báo giả mỗi câu bản ngữ và tương quan Spearman với điểm phát âm ngoài miền |
| Tự động sinh đề luyện tập (RQ2) | H2a, H2b | Yêu cầu biên soạn ghép cặp theo ba phương án A, B, C | Chính: tỷ lệ đạt bốn tiêu chí trên đầu ra ban đầu, kiểm định McNemar hai phía, chi phí/yêu cầu, chi phí/đề đạt và trung vị thời gian. Bổ trợ: phân tích độ nhạy hậu nghiệm sau chuẩn hóa quy ước biểu diễn |

## 1.3. Đối tượng, phạm vi và giới hạn nghiên cứu

### 1.3.1. Người dùng và phạm vi triển khai

Langfens được thiết kế cho ba nhóm tác nhân có vai trò tách biệt trong chu trình luyện tập và quản trị học liệu. Người học là đối tượng sử dụng trung tâm, tham gia đánh giá trình độ đầu vào, luyện tập bốn kỹ năng IELTS cùng bài tập ngữ pháp, trao đổi với trợ lý hội thoại, tra cứu từ điển và ôn tập thẻ từ vựng theo lịch ngắt quãng.

Người duyệt nội dung phụ trách thẩm định học liệu trước khi sử dụng, bao gồm rà soát bản đề nháp do phân hệ sinh đề tạo ra, chỉnh sửa nội dung chuyên môn và phê duyệt bản đề đạt yêu cầu. Quản trị viên đảm nhiệm việc phát hành đề đã được phê duyệt, quản lý tài khoản, phân quyền người dùng và duy trì danh mục học liệu chung.

Trong thực nghiệm RQ2, phạm vi được giới hạn ở hai dạng bài có đáp án tham chiếu là Reading và Grammar. Sự lựa chọn này cho phép khảo sát hai mức độ phụ thuộc ngữ cảnh khác nhau. Cụ thể, đề đọc hiểu đòi hỏi đối chiếu từng nhóm câu hỏi với toàn bộ đoạn văn dài, trong khi đề ngữ pháp gồm các câu độc lập nhưng thường có hơn một phương án sửa hợp lệ. Mọi đề vượt qua bước kiểm định tự động vẫn chỉ đóng vai trò bản nháp phục vụ người duyệt thẩm định và chỉ sử dụng cho mục đích luyện tập, không có giá trị thay thế đề thi chuẩn hóa.

### 1.3.2. Dữ liệu tham chiếu, đạo đức nghiên cứu và bản quyền

Các thực nghiệm phát âm trong khóa luận sử dụng bốn nhóm dữ liệu bổ trợ cho nhau như tóm tắt tại Bảng 1.2. Nhóm thứ nhất là các kho lời đọc của người học có chú giải âm vị chuẩn gồm L2-ARCTIC [4], EpaDB [9] và Speech Accent Archive (SAA, tập con 27 bài SAA-27) [10]. Nhóm thứ hai là tập lời đọc bản ngữ TIMIT Core [11] dùng để ước lượng tần suất cảnh báo giả theo giả định không có lỗi phát âm. Nhóm thứ ba gồm 109 bản lời nói tự phát có sẵn chuỗi tham chiếu (nguồn dữ liệu trình bày tại Mục 4.2.2) và tập SpeechOcean762 [12] có điểm chính xác phát âm cấp câu do chuyên gia chấm. Nhóm thứ tư gồm 487 bản ghi thi thử IELTS Speaking công khai, trong đó 93 bản ghi từ 14 kênh có điểm phát âm tham chiếu được dùng cho phân tích tương quan ngoài miền với chuỗi âm đích suy ra từ bản chép lời tự động.

**Bảng 1.2.** Các nhóm dữ liệu âm thanh và vai trò trong nghiên cứu RQ1

| Nhóm dữ liệu | Nguồn tham chiếu | Quy mô sử dụng | Vai trò đánh giá |
| :--- | :--- | :--- | :--- |
| Lời đọc người học có chú giải | Văn bản đọc mẫu và chú giải S/O/I | L2-ARCTIC Held-6 (802 câu), EpaDB TEST (1.266 câu), SAA-27 (27 bài) | Đối chứng chính và phân tích sai số định vị, phân loại lỗi âm vị |
| Lời đọc bản ngữ | Văn bản đọc mẫu (giả định 0 lỗi) | TIMIT Core (192 câu) | Ước lượng tần suất cảnh báo giả trên lời đọc bản ngữ |
| Lời nói tự phát và chấm cấp câu | Chuỗi tham chiếu có sẵn; điểm chuyên gia cấp câu | 109 bản tự phát (24 bản tách riêng người nói), 2.500 câu SpeechOcean762 | Khảo sát khả năng chuyển miền sang lời nói tự phát và tương quan cấp câu |
| Bản ghi thi thử IELTS công khai | Bản chép tự động và điểm phát âm nêu trong video | 487 bản ghi (93 bản từ 14 kênh có điểm phát âm) | Khảo sát mối liên hệ ngoài miền giữa mật độ cảnh báo wPER và điểm phát âm |

Trong nhóm bản ghi thi thử ngoài miền, đơn vị quan sát là từng bản ghi chứ không phải từng thí sinh độc lập. Một thí sinh có thể xuất hiện ở nhiều video khác nhau và tín hiệu âm thanh còn lẫn giọng giám khảo hoặc người bình luận; do đó, 93 bản ghi đủ điều kiện từ 14 kênh không tương đương 93 người nói độc lập. Khóa luận phân tích bổ sung theo định dạng ghi âm và tương quan trong từng kênh nguồn, đồng thời giới hạn diễn giải ở mối liên hệ quan sát được chứ không suy luận quan hệ nhân quả hay quy đổi sang điểm IELTS.

Về quyền riêng tư của người học trong nền tảng Langfens, cơ chế lưu giữ và sử dụng dữ kiện cá nhân dài hạn được thiết kế theo nguyên tắc đồng ý chủ động, có tham khảo Luật Bảo vệ dữ liệu cá nhân số 91/2025/QH15 (có hiệu lực từ ngày 01/01/2026) [13]. Theo đó, người học có thể cho phép, thu hồi sự đồng ý hoặc yêu cầu xóa dữ liệu hội thoại của mình. Tuy nhiên, đây là định hướng thiết kế trong phạm vi khóa luận và chưa qua đánh giá tuân thủ pháp lý độc lập.

Đối với 487 bản ghi thi thử công khai thu thập cho nghiên cứu thứ cấp phi thương mại, cần nêu rõ các giới hạn về đạo đức và bản quyền dữ liệu. Nghiên cứu chưa qua quy trình xét duyệt của hội đồng đạo đức độc lập và chưa hoàn tất xác minh quyền tái sử dụng từng video gốc. Dù dữ liệu phân tích đã được tách khỏi thông tin định danh cá nhân, bản thân tín hiệu giọng nói vẫn có khả năng nhận diện người nói. Do đó, nhóm tác giả không tái phân phối công khai các bản ghi âm này và chỉ lưu trữ nội bộ phục vụ quá trình thẩm định học thuật trước khi xóa theo quy định lưu chiểu của nhà trường.

Các kho dữ liệu học thuật L2-ARCTIC [4], EpaDB [9], Speech Accent Archive [10], SpeechOcean762 [12] và TIMIT [11] chỉ được sử dụng trong phạm vi nghiên cứu khoa học. Kho học liệu lõi phục vụ truy xuất gồm 349 mục nội dung do nhóm tác giả tự biên soạn để kiểm soát nguồn gốc học liệu. Kết quả rà soát giấy phép toàn hệ thống trước vận hành thực tế phân chia các thành phần kế thừa thành ba mức rủi ro pháp lý. Nhóm rủi ro cao cần cấp phép thương mại hoặc thay thế sạch gồm mô hình nền Koel0 (giấy phép AGPL-3.0 [14] kèm dữ liệu tinh chỉnh phi thương mại) và bộ trọng số Conformer 18K (kế thừa dữ liệu CC BY-NC 4.0 từ L2-ARCTIC, EpaDB, dữ liệu LDC từ TIMIT và một tập lời nói tiếng Anh đa giọng chưa chuẩn hóa giấy phép). Nhóm này cũng bao gồm bộ tổng hợp eSpeak NG (GPL-3.0 [15]), máy chủ lưu trữ đối tượng mã nguồn mở (AGPL-3.0) và 487 bản ghi thi thử công khai chưa xác minh quyền tái sử dụng. Nhóm cần thực hiện nghĩa vụ ghi công hoặc rà soát điều khoản gồm danh mục từ điển lõi 5.000 mục từ phái sinh từ Wiktionary và danh sách từ vựng học thuật (CC BY-SA 4.0), máy chủ bộ nhớ đệm nguồn mở theo giấy phép kép hạn chế phân phối dịch vụ và điều khoản sử dụng các dịch vụ mô hình ngôn ngữ bên ngoài. Nhóm an toàn cho vận hành thương mại (giữ thông báo bản quyền theo quy định) gồm Whisper [1], BGE-M3, từ điển phiên âm CMUdict, ERRANT [5], tập SpeechOcean762 (CC BY 4.0) cùng toàn bộ 349 mục học liệu tự biên soạn.

Dù giai đoạn khóa luận chưa có giám khảo IELTS thẩm định mù, nhóm tác giả đã chuẩn bị sẵn bốn gói dữ liệu thẩm định mù có niêm phong toàn vẹn để bàn giao cho chuyên gia ở giai đoạn tiếp theo. Các gói này gồm phiếu đánh giá âm vị phát âm (21 mục chuẩn hóa), công cụ xuất ẩn danh đề Reading và Grammar theo khung QGEval [7], bảng chấm mù 35 bài luận (đã ẩn cả điểm tham chiếu lẫn điểm AI để tránh hiệu ứng neo điểm) và bảng rà soát lời giải thích lỗi ngữ pháp (27 dòng mục xuất từ 30 lời giải mẫu). Khóa luận không tự chấm thay chuyên gia và không dựng số liệu người học.

## 1.4. Phương pháp nghiên cứu

Khóa luận kết hợp phương pháp thiết kế kỹ thuật phần mềm với thực nghiệm đối chứng định lượng. Đối với mục tiêu xây dựng nền tảng Langfens, nhóm tác giả khảo sát tài liệu nghiệp vụ luyện thi IELTS, đặc tả các ca sử dụng bằng ngôn ngữ mô hình hóa thống nhất (UML), phân rã hệ thống theo ranh giới miền dữ liệu và kiểm chứng các bất biến toàn vẹn phiên bản. Hình 1.1 hệ thống hóa mối liên hệ giữa kiến trúc nền tảng Langfens, hai câu hỏi nghiên cứu và nguồn bằng chứng định lượng tương ứng. Trong sơ đồ, khung nét liền biểu thị phạm vi đánh giá của khóa luận, còn khung nét đứt là phần thẩm định mù về mặt sư phạm cần thực hiện ở giai đoạn tiếp theo.

![Chuỗi bài toán, câu hỏi nghiên cứu và phạm vi kiểm chứng trong Langfens](assets/fig1_1_overview.png)

**Hình 1.1.** Chuỗi bài toán, câu hỏi nghiên cứu và phạm vi kiểm chứng trong Langfens

*Nguồn: Nhóm tác giả.*

Trong thực nghiệm RQ1, các mô hình dùng chung bản thu, chuỗi âm đích và quy ước khe chèn. Để tránh làm hẹp giả tạo khoảng tin cậy do phụ thuộc giữa các câu cùng người nói, khóa luận dùng bootstrap ghép cặp theo cụm người nói (*cluster paired bootstrap*) để ước lượng khoảng tin cậy (KTC) 95% cho chênh lệch micro-$F_1$. Phép đánh giá trực tiếp trên tín hiệu âm thanh gốc (thay vì đặc trưng trích sẵn) nhằm kiểm tra tính nhất quán trên cùng dữ liệu chứ không phải xác nhận độc lập. Trên kho thi thử ngoài miền, khóa luận đối chiếu tương quan gộp với tương quan nội kênh, đồng thời so sánh mức liên hệ giữa chỉ báo âm vị với điểm phát âm và với điểm tổng trên cùng bản ghi.

Trong thực nghiệm RQ2, cùng 30 yêu cầu Reading và 30 yêu cầu Grammar được giao ghép cặp cho A, B và C qua hai đợt cơ sở (360 lượt); tỷ lệ đạt được tính trên toàn bộ 30 yêu cầu của từng miền và từng đợt, còn H2a được kiểm định riêng cho hai cặp C–A và C–B bằng kiểm định McNemar chính xác hai phía trên các cặp bất đồng ($\alpha=0{,}05$). Chi phí được báo cáo đồng thời theo từng yêu cầu và bình quân theo mỗi đề đạt (tính cả lượt hỏng), rồi đối chiếu riêng cho từng đợt. Sau khi chuẩn hóa siêu dữ liệu ngay từ đặc tả yêu cầu và lược đồ, khóa luận mở rộng kiểm chứng ghép cặp lên 100 yêu cầu mỗi miền (600 lượt) và bổ sung kiểm chứng quy mô 100 đề Reading đầy đủ 40 câu ba đoạn văn (300 đề) trên cùng ba phương án. Bên cạnh hai thực nghiệm chính, các phân hệ hỗ trợ gồm hội thoại giọng nói, truy xuất học liệu, đánh giá khả năng sửa ngữ pháp ở cấp phép sửa bằng bộ công cụ chú giải lỗi ERRANT (ERRor ANnotation Toolkit) [5] và chấm bài viết theo bốn tiêu chí IELTS Writing [16] được đánh giá thăm dò ở cấp thành phần; phạm vi hiện tại chưa bao gồm thực nghiệm sư phạm dài hạn với người học.

## 1.5. Đóng góp của khóa luận

Khóa luận mang lại ba nhóm đóng góp chính về thiết kế hệ thống và bằng chứng thực nghiệm. Về mặt hệ thống, Langfens kết hợp hoạt động luyện tập bốn kỹ năng, phản hồi tự động theo từng lượt thực hành và quy trình kiểm duyệt học liệu trên cùng một nền tảng. Kiến trúc hệ thống tách biệt quyền quản lý dữ liệu theo từng miền nghiệp vụ và trao quyền kiểm soát bộ nhớ dài hạn cho người học. Đồng thời, đối với các bài thi có cấu trúc (đọc hiểu, nghe hiểu và ngữ pháp), cơ chế cố định bản chụp đề khi giao bài theo Công thức (3.1) bảo đảm tính nhất quán giữa nội dung đề đã giao với căn cứ chấm điểm ngay cả khi ngân hàng đề tiếp tục được cập nhật.

Về câu hỏi nghiên cứu RQ1, khóa luận thực hiện đối chứng hai tầng trên dữ liệu lời đọc, lời nói tự phát và tiếng bản ngữ, báo cáo minh bạch cả mức cải thiện so với đối chứng nền lẫn kết quả không xác nhận giả thuyết H1. Trên EpaDB TEST, Conformer 18K đạt micro-$F_1$ thấp hơn BiGRU 18K (0,6954 so với 0,6960) nên H1 không được xác nhận; ở bước chọn mô hình, cả tám KTC 95% của chênh lệch micro-$F_1$ giữa Conformer 18K với từng đối chứng BiGRU 18K và Interleaved 18K đều chứa 0. So với giải mã trực tiếp CTC–Levenshtein từ Koel0 nguyên bản trên lời đọc có tham chiếu, mô hình tăng 8,00 điểm phần trăm micro-$F_1$ trên Held-6 và giảm 95,1% cảnh báo giả mỗi câu trên TIMIT Core. Trên 93 bản ghi thi thử IELTS Speaking ngoài miền, wPER tương quan nghịch mức trung bình với điểm phát âm (Spearman $\rho=-0{,}4467$); sự khác biệt về tương quan giữa các nhóm bản ghi theo định dạng và nguồn kênh cho thấy cần thận trọng khi diễn giải và chưa đủ căn cứ quy đổi wPER thành điểm IELTS.

Về câu hỏi nghiên cứu RQ2, đóng góp trọng tâm của khóa luận là định lượng tác động của quy ước biểu diễn dữ liệu đến kết luận so sánh giữa các phương án sinh đề và kiểm chứng giải pháp chuẩn hóa ngay từ bước đặc tả. Trên thực nghiệm cơ sở 360 lượt, phần lớn chênh lệch tỷ lệ đạt giữa tự rà soát tuần tự (B) và đa tác nhân (C) trên Reading xuất phát từ hai quy ước siêu dữ liệu cấp nhóm câu hỏi (ở đợt 2, B tăng từ 0/30 lên 27/30 sau chuẩn hóa so với 25/30 của C, $p=0{,}727$). Khi chuẩn hóa siêu dữ liệu ngay từ đặc tả yêu cầu và lược đồ rồi kiểm chứng mở rộng trên 600 lượt (100 yêu cầu Reading và 100 yêu cầu Grammar cho mỗi phương án), phương án B đạt 98/100 đề Reading và 100/100 đề Grammar (đều đạt 100% điều kiện nhập hệ thống trên các đề đạt), ngang bằng phương án C (98/100 và 100/100) nhưng giảm chi phí mỗi đề đạt tới 5,17 lần ở Reading và 3,47 lần ở Grammar. Kiểm chứng mở rộng trên 100 đề Reading đầy đủ 40 câu cho mỗi phương án (300 đề) đồng thời xác định rõ ngưỡng độ phức tạp: khi sinh nguyên khối 40 câu, C vượt có ý nghĩa thống kê so với B và A (84/100 so với 66/100 và 43/100) ở mức chi phí mỗi đề đạt cao gấp 4,19 lần B, qua đó củng cố thiết kế ghép đề đầy đủ từ ba phiên sinh đơn đoạn của B.

## 1.6. Phân công công việc

Bảng 1.3 trình bày phần việc và đầu ra phụ trách của hai sinh viên trong suốt quá trình thực hiện khóa luận. Cả hai thành viên cùng chịu trách nhiệm chung về tính trung thực của dữ liệu và toàn bộ nội dung báo cáo.

**Bảng 1.3.** Phân công công việc và tỷ lệ đóng góp của hai sinh viên

| Hạng mục | Nguyễn Bá Trọng Khôi (23520772) | Từ Minh Khoa (23520757) |
| :--- | :--- | :--- |
| Kiến trúc và nghiệp vụ | Phân tích ca sử dụng, đặc tả luồng tương tác người học và thiết kế giao tiếp giữa giao diện với hệ thống | Thiết kế ranh giới miền nghiệp vụ, kiến trúc dịch vụ, quản lý phiên bản đề, lượt làm và phân quyền |
| Chẩn đoán phát âm (RQ1) | Thiết kế giao diện hiển thị cảnh báo âm vị, vùng bất định và luồng luyện đọc theo mẫu | Tích hợp bộ suy luận Koel0–Conformer, tổ chức thực nghiệm hai tầng đối chứng và phân tích tương quan ngoài miền |
| Sinh đề đa tác nhân (RQ2) | Rà soát đặc tả đề Reading/Grammar, thiết kế quy trình duyệt và màn hình thẩm định đề | Thiết kế điều phối đa tác nhân, bộ tiêu chí kiểm định, tổng hợp thực nghiệm ghép cặp và phân tích độ nhạy lược đồ |
| Trợ lý hội thoại và phản hồi | Xây dựng luồng luyện nói nhập vai, giao diện trợ lý thoại và hiển thị nguồn trích dẫn | Thiết kế truy xuất học liệu lai, cơ chế kiểm soát bộ nhớ ba tầng, chấm bài viết hai giai đoạn và đánh giá phân hệ |
| Giao diện và trải nghiệm học tập | Phát triển các màn hình luyện tập kỹ năng, từ điển, thẻ ôn tập và theo dõi tiến độ | Phát triển màn hình quản trị duyệt đề, quản lý học liệu và đồng bộ trạng thái xử lý bất đồng bộ |
| Tổng hợp và biên soạn báo cáo | Xây dựng sơ đồ nghiệp vụ, minh họa giao diện, biên soạn và rà soát Chương 1, 3, 6 và Phụ lục A | Đối chiếu số liệu thống kê, biên soạn và rà soát Chương 2, 4, 5 và Phụ lục B |
| **Tổng tỷ lệ đóng góp** | **50%** | **50%** |

## 1.7. Bố cục khóa luận

Phần còn lại của khóa luận gồm năm chương tiếp theo và hai phụ lục. Chương 2 hệ thống hóa cơ sở lý thuyết về mô hình âm học tự giám sát, điều phối đa tác nhân, truy xuất tri thức và các phương pháp suy luận thống kê, đồng thời xác định khoảng trống nghiên cứu. Trên nền tảng đó, Chương 3 trình bày yêu cầu nghiệp vụ, các quyết định thiết kế kiến trúc, nguyên tắc bảo toàn dữ liệu và cách tích hợp các phân hệ trí tuệ nhân tạo vào quá trình tự học.

Tiếp theo, Chương 4 giải quyết RQ1 với thuật toán Koel0–Conformer, thiết kế đối chứng, kết quả trên các tập dữ liệu chuẩn và phân tích tương quan ngoài miền. Chương 5 tập trung vào RQ2 qua thực nghiệm đối chiếu ba phương án sinh đề đọc hiểu và ngữ pháp, kết hợp đánh giá các phân hệ hỗ trợ học tập. Chương 6 tổng hợp kết quả nghiên cứu, thảo luận các hạn chế và đề xuất hướng phát triển. Cuối cùng, hai phụ lục lần lượt trình bày đặc tả nghiệp vụ cùng mô hình hệ thống (Phụ lục A) và danh mục ký hiệu toán học (Phụ lục B).

---

# CHƯƠNG 2. CƠ SỞ LÝ THUYẾT VÀ CÁC NGHIÊN CỨU LIÊN QUAN

*Hai câu hỏi nghiên cứu dựa trên hai đơn vị đánh giá khác nhau: từng âm vị hoặc khe chèn trong chẩn đoán lỗi phát âm (RQ1), và toàn bộ cấu trúc đề trong sinh đề đa tác nhân (RQ2). Chương này trình bày cơ sở lý thuyết của hai bài toán, phân hệ truy xuất và phản hồi học thuật, hệ thống thước đo cùng các công trình liên quan.*

## 2.1. Mô hình âm học tự giám sát và chẩn đoán lỗi phát âm (RQ1)

### 2.1.1. Mô hình nền Koel0 và phương pháp giải mã chuỗi âm

Phát hiện và chẩn đoán lỗi phát âm (MDD) xác định sai lệch giữa phát ngôn của người học với chuỗi âm tham chiếu và phân loại bản chất sai lệch để gợi ý chỉnh sửa. Các mô hình học tự giám sát trên tín hiệu lời nói như wav2vec 2.0 [2] và biểu diễn xuyên ngôn ngữ XLSR-53 [17] cung cấp biểu diễn âm học theo khung thời gian giàu thông tin ngữ âm. Khóa luận sử dụng mô hình nền Koel0 do Koel Labs công bố [14], [18]. Mô hình gồm 7 lớp tích chập, 24 lớp Transformer chiều 1.024 (khoảng 315,5 triệu tham số) với không gian đầu ra 79 ký hiệu gồm 75 ký hiệu bảng ngữ âm quốc tế (IPA) và 4 ký hiệu đặc biệt (bao gồm ký hiệu trống *blank*), được tinh chỉnh trên 40,81 giờ tiếng Anh đa giọng từ TIMIT [11], Buckeye, L2-ARCTIC [4], EpaDB [9], SpeechOcean762 [12], DoReCo và PSST. Ở tầng đối chứng thứ nhất, trọng số Koel0 được giữ nguyên mà không huấn luyện thêm trên nhãn lỗi phát âm (gọi là Koel0 nguyên bản). Vì danh sách dữ liệu tinh chỉnh của Koel0 [14], [18] có các kho trùng tên với tập kiểm thử (L2-ARCTIC, EpaDB, SpeechOcean762, TIMIT), việc tách riêng người nói ở bộ phân loại phía sau không chứng minh Koel0 chưa từng tiếp xúc dữ liệu đánh giá. Mọi so sánh vì thế được diễn giải trong điều kiện dùng chung nền Koel0.

Ở nhánh đối chứng thứ nhất của Koel0 nguyên bản, chuỗi âm nhận dạng được giải mã tham lam từ ma trận xác suất $T \times \lvert \mathcal V \rvert$ (với $T$ khung thời gian và $\lvert \mathcal V \rvert=79$) theo cơ chế phân loại chuỗi theo thời gian (CTC) [19]. Cụ thể, thuật toán chọn nhãn có xác suất lớn nhất tại từng khung, gộp các nhãn trùng nhau liên tiếp rồi mới loại bỏ ký hiệu trống nhằm giữ lại hai âm giống nhau khi giữa chúng có ký hiệu này. Giải mã tham lam tuy không cần ranh giới thời gian nhưng dễ bỏ sót phụ âm tắc ngắn ở cuối từ. Chuỗi thu được sau đó được căn chỉnh với chuỗi âm đích bằng thuật toán Levenshtein có xét tập biến thể ngữ âm (*allophone-aware*, như [ɾ] của /t/ hay [kʰ] của /k/) để gán nhãn thay âm (S), bỏ âm (O) hoặc chèn âm (I), như minh họa tại Bảng 2.1. Khi tồn tại nhiều đường căn chỉnh đồng chi phí tối thiểu, quy tắc ưu tiên có thể làm dịch vị trí gán lỗi ở chuỗi âm lặp.

**Bảng 2.1.** Minh họa quy ước căn chỉnh và gán nhãn ba dạng lỗi phát âm S, O và I

| Trường hợp minh họa (từ mẫu /kæt/) | Chuỗi tham chiếu | Chuỗi nhận dạng | Nhãn gán | Diễn giải ngữ âm |
| :--- | :---: | :---: | :---: | :--- |
| Đọc đúng kèm biến thể (/kæt/ → [kʰæt]) | /k/ | [kʰ] | C (đúng) | Nằm trong tập biến thể hợp lệ của âm đích |
| Thay nguyên âm (/kæt/ → [kʰɛt]) | /æ/ | [ɛ] | S (thay âm) | Âm phát ra khác âm đích và ngoài tập biến thể |
| Bỏ phụ âm cuối (/kæt/ → [kʰæ]) | /t/ | (không có) | O (bỏ âm) | Âm đích cuối bị lược bỏ trong phát ngôn |
| Chèn nguyên âm cuối (/kæt/ → [kʰætə]) | (không có âm đích) | [ə] | I (chèn âm) | Xuất hiện nguyên âm dư tại khe sau phụ âm cuối |

Việc nhận diện một lỗi như lược bỏ phụ âm cuối phụ thuộc vào chuyển tiếp âm học giữa nguyên âm đứng trước và khoảng lặng kế tiếp. Do đó, bộ phân loại của Langfens lấy trung bình biểu diễn các lớp ẩn 14–22 của Koel0 [14], [18] (trên kiến trúc nền XLSR-53/wav2vec 2.0 [2], [17]), kết hợp phổ log-Mel, thống kê CTC và thông tin ngữ âm làm đầu vào cho bốn khối Conformer [20] (Hình 2.1; các bước căn chỉnh CTC–Viterbi, tổ chức chuỗi $2N+1$ và ngưỡng quyết định $\tau_t, \tau_g$ trong sơ đồ được chi tiết hóa ở Mục 2.1.2). Mỗi khối Conformer theo cấu trúc Macaron gồm hai mô-đun truyền thẳng nửa bước bao quanh nhánh tự chú ý đa đầu và mô-đun tích chập tách biệt theo chiều sâu kèm đơn vị tuyến tính có cổng (GLU). Trong cấu trúc này, tích chập nắm bắt biến đổi cục bộ quanh ranh giới âm, còn tự chú ý liên hệ các vị trí xa nhau. Khác biệt này so với BiGRU (vốn truyền ngữ cảnh tuần tự hai chiều qua trạng thái hồi tiếp) tạo cơ sở kiểm chứng giả thuyết H1 cùng cấu hình lai Interleaved trên cùng nguồn đặc trưng cố định.

![Trích đặc trưng từ Koel0 và phân loại lỗi âm vị bằng bốn khối Conformer](assets/fig2_3_conformer_koel0.png)

**Hình 2.1.** Trích đặc trưng từ Koel0 và phân loại lỗi âm vị bằng bốn khối Conformer

*Nguồn: Nhóm tác giả xây dựng dựa trên [14], [20].*

### 2.1.2. Căn chỉnh CTC–Viterbi và phát hiện lỗi nhị phân trên âm đích

Khi biết trước văn bản đọc mẫu, ranh giới thời gian từng âm vị được xác định bằng căn chỉnh cưỡng bức trên lưới trạng thái CTC dài $2N+1$ (ký hiệu trống xen kẽ giữa $N$ âm đích và ở hai đầu chuỗi) [19] thông qua thuật toán Viterbi [21]. Đường đi có tổng logarit xác suất cực đại xác định khung bắt đầu $s_j$, khung kết thúc $e_j$ và khung đỉnh $p_j$ (khung có xác suất hậu nghiệm biến thể lớn nhất $\max_{v\in \mathcal A_j} P_{\mathrm{CTC}}(v\mid t)$ trong $[s_j, e_j]$) của từng âm đích $j$. Tuy nhiên, ký hiệu trống không đồng nghĩa với khoảng lặng âm học, và ngay cả âm bị bỏ hẳn vẫn được gán tối thiểu một khung lân cận.

Vận dụng nguyên lý chỉ số phù hợp phát âm (GOP) [3] trực tiếp trên đầu ra Koel0, nhánh đối chứng thứ hai (CTC-GOP) tính điểm cho âm đích $j$ trên đoạn $[s_j, e_j]$. Điểm này là trung bình theo khung của hiệu giữa logarit xác suất cực đại trên tập biến thể hợp lệ $\mathcal A_j$ và trên tập nhãn cạnh tranh $\mathcal C_j$:

$$
\operatorname{GOP}_j = \frac{1}{e_j - s_j + 1}\sum_{t=s_j}^{e_j}\left[\max_{v\in \mathcal A_j}\,\log P_{\mathrm{CTC}}(v\mid t) - \max_{w\in \mathcal C_j}\,\log P_{\mathrm{CTC}}(w\mid t)\right]. \tag{2.1}
$$

Trong đó, $t\in[s_j, e_j]$ là chỉ số khung thời gian, $P_{\mathrm{CTC}}(\cdot\mid t)$ là xác suất hậu nghiệm CTC của ký hiệu tại khung $t$, còn $\mathcal C_j$ loại bỏ ký hiệu trống và $\mathcal A_j$ nhưng giữ ba ký hiệu đặc biệt (đầu chuỗi, cuối chuỗi, chưa xác định) theo không gian đầu ra Koel0. Giá trị $\operatorname{GOP}_j$ thấp báo hiệu nguy cơ lỗi tại âm đích. Do CTC-GOP không tách S khỏi O và không dự đoán trên khe chèn, Mục 4.3.4 đối chiếu nhị phân bằng cách gộp S với O tại âm đích, đồng thời bỏ qua khe chèn ở cả hai phương pháp.

Để chẩn đoán đủ S/O/I, bộ phân loại của Langfens tổ chức chuỗi xen kẽ độ dài $2N+1$ gồm $N$ âm đích và $N+1$ khe chèn (với khe trong $[e_g, s_{g+1}]$ cho $1\le g<N$ cùng hai khe biên $g_0$ trên $[0, s_1]$ và $g_N$ trên $[e_N, T-1]$, Hình 2.2). Tại mỗi khe, mô hình gán nhãn nhị phân không chèn ($\mathrm{N}$) hoặc có chèn ($\mathrm{I}$), trong đó nhiều âm chèn liên tiếp cùng khe được gom thành một sự kiện. Gọi $p_S, p_O$ lần lượt là xác suất dự đoán của thay âm, bỏ âm tại âm đích và $p_I$ là xác suất dự đoán chèn âm (đã hiệu chỉnh nhiệt độ và độ lệch) tại khe chèn, còn $\tau_t$ và $\tau_g$ là ngưỡng quyết định tại âm đích và khe chèn: tại âm đích, mô hình gán $\mathrm{C}$ nếu $p_S+p_O<\tau_t$, ngược lại gán $\mathrm{O}$ khi $p_O\ge p_S$ và $\mathrm{S}$ trong trường hợp còn lại; tại khe, gán $\mathrm{I}$ khi $p_I\ge\tau_g$. Tách hai ngưỡng cho phép điều chỉnh riêng quyết định tại âm đích và tại khe chèn, trong đó $\tau_g$ điều tiết sự đánh đổi giữa tỷ lệ cảnh báo giả trên khe ($\mathrm{FPR}_I$) với độ thu hồi lỗi chèn.

Trong phạm vi đánh giá của khóa luận, nhóm chỉ khai thác phiên âm, nhãn cấp âm vị hoặc điểm độ chính xác cấp câu tùy theo từng bộ dữ liệu (L2-ARCTIC [4], EpaDB [9], SpeechOcean762 [12], SAA [10] và TIMIT Core [11]). Các đại lượng này không bao quát đầy đủ tiêu chí Pronunciation của IELTS Speaking [22] vốn đánh giá thêm trọng âm, ngữ điệu, nhịp điệu và độ dễ hiểu tổng thể.

![Minh họa căn chỉnh CTC–Viterbi cùng hai nhánh phân loại âm đích và khe chèn](assets/fig2_4_ctc_viterbi_soi.png)

**Hình 2.2.** Minh họa căn chỉnh cưỡng bức CTC–Viterbi và hai nhánh phân loại lỗi thay âm, bỏ âm trên âm đích cùng lỗi chèn âm trên khe chèn

*Nguồn: Nhóm tác giả.*

## 2.2. Điều phối đa tác nhân và kiểm định đề luyện tập (RQ2)

### 2.2.1. Phân công tác nhân và bốn tiêu chí kiểm định kỹ thuật

Trong hệ đa tác nhân dựa trên LLM [8], mỗi tác nhân nắm giữ vai trò, ngữ cảnh và quyền thao tác riêng. Khi sinh đề đọc hiểu IELTS Reading dài gồm nhiều nhóm câu hỏi có ràng buộc đan xen, cách sinh một lượt duy nhất (phương án A) dễ bỏ sót định dạng và thiếu bước rà soát độc lập. Trong khi đó, phương án tự rà soát tuần tự bằng phản hồi nội tại (phương án B) [23] vẫn khó tự sửa ổn định nếu mô hình đã hiểu lệch yêu cầu từ đầu mà thiếu tín hiệu kiểm chứng từ bên ngoài [24]. Phương án điều phối đa tác nhân (phương án C) tách vai viết đoạn, soạn câu hỏi và rà soát độc lập kết hợp phản hồi từ bộ kiểm định tất định, nhưng làm tăng đáng kể chi phí token và thời gian xử lý. Ngoài ra, do dùng chung mô hình nền, các tác nhân vẫn có thể chia sẻ cùng một thiên lệch; vì ba phương án thay đổi đồng thời cách phân vai, công cụ và số lượt, đơn vị so sánh của RQ2 là từng quy trình hoàn chỉnh.

Bộ tiêu chí kiểm định kỹ thuật tất định (tầng thứ hai trong Mục 5.1.1) kiểm tra tuần tự bốn bước phụ thuộc nhau: (1) tính hoàn chỉnh của phiên sinh; (2) tính hợp lệ cú pháp cấu trúc; (3) mức tuân thủ đặc tả lược đồ JSON (JSON Schema) [25] cùng số lượng câu hỏi; và (4) các quy tắc nghiệp vụ kiểm tra tự động. Cụ thể, bước (4) rà soát sự khớp giữa vị trí trống với đáp án, giới hạn số từ và điều kiện không trùng phương án nhiễu. Khi một tiêu chí không đạt, các tiêu chí phụ thuộc phía sau dừng và ghi nhận trạng thái bỏ qua để xác định đúng khâu phát sinh lỗi.

### 2.2.2. Giới hạn của kiểm định tất định và độ nhạy đối với quy ước biểu diễn

Kiểm định tất định chỉ bảo đảm tính hợp lệ hình thức mà không thay thế thẩm định sư phạm về độ rõ và khả năng trả lời của câu hỏi [7]; chất lượng phương án nhiễu và sự phù hợp trình độ cũng cần được đánh giá riêng. Đồng thời, tỷ lệ đạt nguyên trạng rất nhạy với sai khác quy ước biểu diễn (*schema convention drift*): chỉ khác tên trường chỉ dẫn hoặc dư tiêu đề phụ cấp nhóm cũng đủ khiến bộ kiểm tra lược đồ nghiêm ngặt từ chối toàn bộ đề dù nội dung không đổi. Để định lượng riêng ảnh hưởng này mà không sinh lại đề, khóa luận định nghĩa phép chuẩn hóa tất định $\mathcal T$ áp dụng hậu nghiệm lên đầu ra cuối cùng $y_i$. Phép biến đổi này chỉ loại tiêu đề dư và thống nhất tên trường chỉ dẫn trong khi giữ nguyên nội dung, từ đó đo mức biến đổi tỷ lệ đạt $\Delta_{\mathcal T}$ theo Công thức (2.2):

$$
\Delta_{\mathcal T} = \frac{1}{n_{\mathrm{req}}}\sum_{i=1}^{n_{\mathrm{req}}}\big[V(\mathcal T(y_i))-V(y_i)\big] \qquad (n_{\mathrm{req}} \ge 1). \tag{2.2}
$$

Trong đó, $n_{\mathrm{req}}$ là số yêu cầu trong mỗi miền và hàm chỉ báo $V(\cdot)\in\{0,1\}$ biểu thị việc vượt đồng thời bốn tiêu chí kiểm định (các đầu ra thiếu hoặc sai cú pháp có $V(y_i)=V(\mathcal T(y_i))=0$). Giá trị $\Delta_{\mathcal T}>0$ đo phần tỷ lệ đạt tăng thêm thuần túy nhờ thống nhất quy ước biểu diễn, không phản ánh cải thiện sư phạm.

## 2.3. Truy xuất tri thức và đánh giá phản hồi học thuật

### 2.3.1. Truy xuất lai và hợp nhất thứ hạng tài liệu

Mô hình sinh văn bản có tăng cường truy xuất tri thức (RAG) [26] bổ sung các đoạn học liệu liên quan vào ngữ cảnh suy luận nhằm tăng tính căn cứ cho phản hồi học tập. Tuy nhiên, truy xuất chỉ dựa trên vectơ ngữ nghĩa thường gặp khó khăn với các cấu trúc ngữ pháp có hình thức gần giống nhau nhưng khác quy tắc sử dụng. Chẳng hạn, hai cụm từ *a number of* và *the number of* có hình thức gần giống nhau nhưng đòi hỏi cách hòa hợp động từ số nhiều và số ít trái ngược nhau.

Để khắc phục hạn chế này, Langfens kết hợp truy xuất ngữ nghĩa bằng mô hình biểu diễn đa ngôn ngữ BGE-M3 [27] với xếp hạng từ khóa theo hàm BM25 [28] trên tập ứng viên thu được. Vì điểm tương đồng cosin và điểm BM25 nằm trên hai thang đo khác nhau, hai danh sách thứ hạng được kết hợp bằng phương pháp hợp nhất nghịch đảo thứ hạng (RRF) [29] theo Công thức (2.3):

$$
\operatorname{RRF}(d) = \sum_{\ell\in\mathcal L(d)}\frac{1}{k_{\mathrm{RRF}}+r_\ell(d)}. \tag{2.3}
$$

Trong đó, $d$ là tài liệu thuộc tập ứng viên $C(u)$ của truy vấn $u$ với kích thước $N_C=\lvert C(u)\rvert>0$, $\mathcal L(d)$ là tập các danh sách xếp hạng có chứa $d$ và $r_\ell(d)\in\{1, \dots, N_C\}$ là thứ hạng của $d$ trong danh sách $\ell$. Hằng số làm mịn $k_{\mathrm{RRF}}=60$ giúp giảm chênh lệch trọng số quá lớn ở các vị trí đứng đầu, trong đó BM25 chỉ đóng góp khi có điểm dương.

Cơ chế xếp hạng lai này có hai giới hạn về phương pháp. Thứ nhất, do BM25 chỉ xếp hạng lại trên tập ứng viên ban đầu, một tài liệu bị bỏ sót ở khâu tìm kiếm ngữ nghĩa sẽ không thể phục hồi; đồng thời, bộ tiền xử lý từ khóa trong phạm vi nghiên cứu còn hạn chế với ký tự ngoài bảng chữ cái tiếng Anh. Thứ hai, dù hệ thống áp dụng điều kiện lọc $s_{\cos}\ge\tau$ (trong đó $s_{\cos}$ là điểm tương đồng cosin và $\tau$ là ngưỡng tối thiểu) để tránh việc tài liệu không liên quan vẫn đứng đầu khi toàn bộ tập ứng viên đều yếu, khả năng truy nguyên chỉ xác nhận nguồn đã được đưa vào ngữ cảnh sinh phản hồi. Cơ chế này chưa tự động chứng minh lời giải thích của mô hình ngôn ngữ hoàn toàn trung thành với quy tắc trong nguồn đó.

### 2.3.2. Thước đo sửa lỗi ngữ pháp và chấm bài viết IELTS

Đánh giá phản hồi ngữ pháp đòi hỏi phân biệt rõ ba mức độ: phát hiện đúng vùng chứa lỗi, thực hiện đúng thao tác sửa và giải thích đúng quy tắc ngôn ngữ. Ở tiêu chuẩn khớp chặt vùng ký tự, một đề xuất sửa chỉ được tính đúng khi trùng đồng thời vị trí ký tự, chuỗi gốc và nội dung thay thế, nên rất nhạy với những cách chia biên sửa khác nhau dù cùng tạo ra một câu đích đúng. Ngược lại, phương pháp ERRANT [5] căn chỉnh thao tác sửa ở cấp độ từ và phân loại theo nhóm lỗi ngôn ngữ học. Riêng đánh giá giải thích lỗi ngữ pháp (GEE) [6] đòi hỏi xem xét độ chính xác của lập luận sư phạm thay vì chỉ kiểm tra việc có trích dẫn hay không.

Đối với kỹ năng viết, thang điểm IELTS Writing [16] đánh giá độc lập bốn tiêu chí: mức độ hoàn thành yêu cầu đề (*Task Achievement* cho Task 1 và *Task Response* cho Task 2), tính mạch lạc và liên kết (*Coherence and Cohesion*), vốn từ vựng (*Lexical Resource*), cùng độ đa dạng và chính xác ngữ pháp (*Grammatical Range and Accuracy*). Khi đánh giá mô hình chấm tự động bằng sai số tuyệt đối trung bình (MAE) trên điểm tổng thể, các sai lệch ngược chiều giữa bốn tiêu chí có thể triệt tiêu lẫn nhau. Chẳng hạn, chấm cao hơn 1,0 điểm ở tiêu chí từ vựng nhưng thấp hơn 1,0 điểm ở tiêu chí ngữ pháp vẫn có thể cho điểm trung bình gần khớp. Bên cạnh đó, tỷ lệ bài nhận được điểm và tỷ lệ tiêu chí kèm trích dẫn lần lượt phản ánh mức độ hoàn tất chấm bài và độ phủ trích dẫn, không xác nhận độ chính xác điểm số hay độ trung thành của nhận xét với nguồn.

## 2.4. Thước đo và phương pháp suy luận thống kê

Trên dữ liệu có nhãn âm vị chuẩn (L2-ARCTIC, EpaDB và Speech Accent Archive), khả năng chẩn đoán lỗi phát âm được đo bằng độ chính xác dự đoán dương ($P$), độ thu hồi ($R$), micro-$F_1$ và Macro-SOI. Trong đó, micro-$F_1$ cộng dồn số đếm trên cả ba loại lỗi, còn Macro-SOI là trung bình cộng ba điểm $F_1$ riêng của S, O và I. Ở tiêu chuẩn chẩn đoán đầy đủ, một dự đoán chỉ được tính là dương tính thật ($\mathrm{TP}$) khi khớp đồng thời bản thu, vị trí (hoặc khe) và loại lỗi. Trường hợp xác định đúng vị trí nhưng nhầm giữa thay âm và bỏ âm sẽ tạo ra cả một dương tính giả ($\mathrm{FP}$) lẫn một âm tính giả ($\mathrm{FN}$).

Ngược lại, trên kho bản ghi thi thử IELTS Speaking không có chú giải âm vị chuẩn, không thể tính tỷ lệ lỗi âm vị thực tế (PER). Vì vậy, khóa luận xây dựng hai chỉ báo thực nghiệm đi cặp với nhau là độ phủ âm vị đủ điều kiện $q$ và mật độ cảnh báo có trọng số wPER theo Công thức (2.4):

$$
q = \frac{M}{N},\qquad \mathrm{wPER} = \frac{\hat S + 1{,}25\hat O + 0{,}75\hat I}{M}. \tag{2.4}
$$

Trong đó, $N$ là tổng số âm đích dựng được cho phát ngôn, $E$ là tập âm đích đủ điều kiện sau khi loại bỏ các vị trí bất định hoặc chưa đánh giá được, và $M=\lvert E\rvert$ (chỉ số $q$ xác định khi $N>0$, còn wPER xác định khi $M>0$). Các đại lượng $\hat S$ và $\hat O$ lần lượt là số cảnh báo thay âm và bỏ âm trên $E$, còn $\hat I$ là số cảnh báo chèn âm trên tập khe đủ điều kiện $G_{\mathrm{eval}}$ (không tính các khe kề với âm bị loại, kể cả khi rơi vào hai khe biên).

Về bản chất, wPER phản ánh mật độ cảnh báo do mô hình dự đoán chứ không phải tỷ lệ lỗi âm vị thực đã biết. Do mẫu số là $M$ trong khi tử số cộng thêm cảnh báo chèn có trọng số, giá trị wPER không bị chặn trên bởi 1. Bộ trọng số $(1{,}0;\;1{,}25;\;0{,}75)$ là quy ước thực nghiệm ưu tiên lỗi bỏ âm và được kiểm tra độ nhạy với trọng số đều tại Mục 4.4.2. Bên cạnh đó, chỉ báo bổ trợ $\bar p$ lấy trung bình xác suất dự đoán có lỗi $(p_S+p_O)$ trên các âm thuộc $E$ để bảo toàn thông tin dưới ngưỡng quyết định.

Khi khảo sát mối liên hệ giữa wPER và điểm phát âm trên tập bản ghi thu từ nhiều nguồn video khác nhau, hệ số tương quan hạng Spearman gộp [30] có thể bị chi phối bởi khác biệt giữa các kênh. Chẳng hạn, một kênh có thiết bị thu âm tốt hơn đồng thời có thể thu hút nhóm thí sinh trình độ cao hơn. Để đánh giá ảnh hưởng của yếu tố kênh nguồn, khóa luận tính chỉ báo tổng hợp tương quan nội kênh có trọng số theo Công thức (2.5):

$$
\rho_{\mathrm{in}} = \frac{\sum_h n_h\rho_h}{\sum_h n_h} \qquad \left(\sum_h n_h > 0\right). \tag{2.5}
$$

Trong đó, chỉ số $h$ chạy trên các kênh nguồn có số bản ghi $n_h\ge 3$ và có biến thiên ở cả hai đại lượng, còn $\rho_h$ là hệ số tương quan Spearman tính riêng trong kênh $h$. Chỉ báo $\rho_{\mathrm{in}}$ tổng hợp mức tương quan trung bình bên trong từng kênh, không đồng nhất với hệ số tương quan gộp sau khi đã kiểm soát đầy đủ các biến gây nhiễu.

Bên cạnh trung bình nội kênh có trọng số $\rho_{\mathrm{in}}$, khóa luận đối chiếu thêm phép tổng hợp xấp xỉ theo biến đổi Fisher-$z$ trên các kênh có $n_h\ge 4$ và $\lvert \rho_h\rvert < 1$: $\rho_z=\tanh\!\big(\sum_h w_h\,\operatorname{arctanh}(\rho_h)/\sum_h w_h\big)$ với trọng số xấp xỉ $w_h=n_h-3$. Do điều kiện $n_h\ge 4$ chặt hơn $n_h\ge 3$, hai phép tổng hợp được báo cáo rõ trên đúng tập kênh tương ứng tại Mục 4.4.3.

Bảng 2.2 và Bảng 2.3 lần lượt hệ thống hóa các thước đo đánh giá và các phương pháp suy luận thống kê sử dụng trong Chương 4 và Chương 5.

**Bảng 2.2.** Hệ thống thước đo đánh giá các nhiệm vụ nghiên cứu trong khóa luận

| Nhiệm vụ đánh giá | Thước đo chính | Quy ước áp dụng và giới hạn diễn giải |
| :--- | :--- | :--- |
| Chẩn đoán lỗi âm vị (S/O/I) | $P$, $R$, micro-$F_1$, Macro-SOI | Khớp đồng thời bản thu, vị trí (hoặc khe) và loại lỗi; nhầm loại lỗi tính cả $\mathrm{FP}$ lẫn $\mathrm{FN}$ |
| Phát hiện lỗi nhị phân trên âm đích | Độ chính xác trung bình (AP), ROC-AUC, $F_1$ nhị phân | AP và diện tích dưới đường cong đặc trưng hoạt động (ROC-AUC) đo chất lượng xếp hạng không phụ thuộc ngưỡng; ngưỡng chọn trực tiếp trên tập kiểm thử chỉ mang tính phân tích hậu nghiệm, có thể cho ước lượng lạc quan hơn so với khi áp dụng trên dữ liệu mới |
| Lời nói bản ngữ và hội thoại | Cảnh báo giả mỗi câu (FA/câu), WER, CER, TTFA, E2E | Phân biệt số cảnh báo giả mỗi câu với mật độ theo âm vị; tỷ lệ lỗi từ (WER), tỷ lệ lỗi ký tự (CER), thời gian tới khung âm thanh đầu tiên (TTFA) và độ trễ toàn trình (E2E) được báo cáo song song tỷ lệ hoàn tất lượt |
| Truy xuất học liệu | $\mathrm{Recall@}K$, $\mathrm{MRR@}5$ | Đo tỷ lệ tìm được nguồn tham chiếu trong $K$ kết quả đầu và trung bình nghịch đảo thứ hạng ($\mathrm{MRR@}5$) của nguồn đúng đầu tiên; tách riêng yêu cầu ngoài phạm vi |
| Sửa ngữ pháp và chấm viết | $F_{0{,}5}$ [31], $\mathrm{MAE}_A$ | $F_{0{,}5}$ nhấn mạnh độ chính xác thao tác sửa (tham số $\beta=0{,}5$); $\mathrm{MAE}_A$ tính có điều kiện trên tập $A$ gồm các bài nhận được điểm ở lượt gửi đầu và báo cáo kèm tỷ lệ hoàn tất |
| Sinh đề luyện tập (RQ2) | Tỷ lệ đạt, $\Delta_{\mathcal T}$, chi phí/yêu cầu, chi phí/đề đạt, trung vị thời gian (P50) | Mẫu số tỷ lệ đạt luôn gồm toàn bộ 30 yêu cầu; chi phí mỗi đề đạt bao gồm chi phí các lượt thất bại và không xác định khi mẫu số bằng 0 |

**Bảng 2.3.** Phương pháp ước lượng độ bất định và kiểm định giả thuyết thống kê

| Bài toán suy luận | Phương pháp sử dụng | Đơn vị lấy mẫu và phạm vi áp dụng |
| :--- | :--- | :--- |
| So sánh micro-$F_1$ giữa các mô hình RQ1 | Bootstrap ghép cặp theo cụm người nói [32] | Rút có hoàn lại theo cụm người nói để bảo toàn sự phụ thuộc giữa các câu của cùng người nói; báo cáo KTC 95% cho chênh lệch micro-$F_1$ |
| So sánh tỷ lệ đạt đề ghép cặp RQ2 | Kiểm định McNemar chính xác hai phía [33] | Dựa trên số cặp bất đồng $(b, c)$ trên cùng 30 yêu cầu; hai so sánh chính (C–A và C–B trên Reading ban đầu) xác lập cho H2a, các phép so sánh sau chuẩn hóa là phân tích độ nhạy hậu nghiệm dùng $p$ chưa hiệu chỉnh |
| So sánh hai tương quan phụ thuộc $\rho(X, S_{\mathrm{pron}})$ và $\rho(X, S_{\mathrm{tot}})$ | Bootstrap ghép cặp theo bộ ba [32], Holm–Bonferroni [34], Steiger [35] | Giữ nguyên bộ ba $(X, S_{\mathrm{pron}}, S_{\mathrm{tot}})$ trên cùng bản ghi với chỉ báo âm học $X\in\{\mathrm{wPER}, \bar p\}$; hiệu chỉnh Holm–Bonferroni cho bốn phép so sánh ở Bảng 4.11; dùng kiểm định Steiger trên Pearson làm đối chiếu bổ trợ; kết quả mang tính thăm dò vì chưa khử phụ thuộc theo thí sinh và kênh |

Trong thực nghiệm RQ2, giả thuyết H2a yêu cầu phương án C vượt đồng thời cả A và B trên đầu ra Reading ban đầu thông qua hai phép kiểm định McNemar (C–A và C–B) cùng đạt mức ý nghĩa $\alpha=0{,}05$ theo đúng chiều (do đó không cần hiệu chỉnh bội để bảo vệ tỷ lệ sai lầm loại I của tiêu chuẩn kết hợp này). Các phép so sánh sau chuẩn hóa được tách riêng vào nhóm phân tích độ nhạy hậu nghiệm và báo cáo giá trị $p$ chưa hiệu chỉnh ở mức từng cặp kèm số cặp bất đồng $(b, c)$.

## 2.5. Nghiên cứu liên quan và khoảng trống nghiên cứu

### 2.5.1. So sánh các công trình liên quan

Bảng 2.4 đối chiếu các công trình tiêu biểu giai đoạn 2021–2024 về chẩn đoán lỗi phát âm (RQ1) và sinh, đánh giá câu hỏi bằng LLM (RQ2), cùng các công trình nền tảng về sửa ngữ pháp, giải thích lỗi và truy xuất tri thức.

**Bảng 2.4.** Đối chiếu các công trình nghiên cứu liên quan theo đơn vị đánh giá và giới hạn áp dụng

| Công trình nghiên cứu | Dữ liệu và đơn vị đánh giá | Phương pháp và kết quả tiêu biểu | Giới hạn và mức độ liên quan đến nghiên cứu |
| :--- | :--- | :--- | :--- |
| Xu và cộng sự (2021) [36] | Phân đoạn âm vị trên L2-ARCTIC | Tinh chỉnh biểu diễn tự giám sát wav2vec 2.0 cho phát hiện lỗi nhị phân ($F_1=0{,}610$) | Chỉ phát hiện có/không có lỗi, chưa tách riêng S, O và I |
| Peng và cộng sự (2021) [37] | Chuỗi âm vị trên sáu người nói L2-ARCTIC | Nhận dạng chuỗi âm bằng CTC kết hợp dữ liệu bổ sung TIMIT ($F_1=0{,}6044$) | Tiêu chuẩn khớp chuỗi khác với phân loại cố định theo âm đích và khe chèn |
| Yang và cộng sự (2022) [38] | Lỗi âm vị trên L2-ARCTIC và lời nói chưa gán nhãn | Học bán giám sát bằng nhãn giả trên wav2vec 2.0 ($F_1=0{,}5616$) | Cho thấy cần kiểm soát quy mô dữ liệu huấn luyện khi so sánh kiến trúc |
| Ryu và cộng sự (2023) [39] | Cấp câu và âm vị trên SpeechOcean762 | Học đa nhiệm kết hợp dự đoán điểm phát âm và lỗi âm vị | Điểm cấp câu hữu ích cho tổng quan nhưng có thể che khuất lỗi cục bộ |
| Vidal và cộng sự (2023) [40] | Âm vị đích trên EpaDB và L2-ARCTIC | Phát hiện lỗi trực tiếp tại âm đích; đánh giá theo chi phí quyết định từng âm vị | Giao thức đánh giá khác biệt nên không xếp hạng trực tiếp bằng $F_1$ |
| Shahin và Ahmed (2024) [41] | 35 thuộc tính cấu âm trên L2-ARCTIC | Dự đoán sai lệch ở cấp thuộc tính âm vị học | Đơn vị thuộc tính khác với phân loại ba dạng lỗi S/O/I |
| Fu và cộng sự (QGEval, 2024) [7] | Câu hỏi sinh tự động | Đánh giá đa chiều về độ rõ, khả năng trả lời và sự phù hợp đáp án | Khẳng định tính hợp lệ cấu trúc chưa đồng nghĩa với giá trị sư phạm |
| Wu và cộng sự (AutoGen, 2024) [8] | Hệ đa tác nhân trao đổi thông điệp | Tổ chức tương tác nhiều vai chuyên trách cho tác vụ phức tạp | Chưa tách riêng ảnh hưởng của quy ước biểu diễn dữ liệu đến tỷ lệ tuân thủ |
| Madaan và cộng sự (2023) [23]; Huang và cộng sự (2024) [24] | Bản nháp và các vòng tự sửa của LLM | Khảo sát tự cải thiện bằng phản hồi nội tại và chỉ ra giới hạn khi thiếu phản hồi ngoài | Củng cố lý do bổ sung bộ tiêu chí kiểm định tất định bên ngoài cho phương án C |
| Xiao và cộng sự (2023) [42] | Đoạn đọc và câu hỏi đọc hiểu tiếng Anh | Kết hợp thước đo tự động với đánh giá của giáo viên về trình độ và tính hữu ích | Cho thấy thẩm định của giáo viên vẫn không thể thiếu với học liệu tự động |
| Säuberli và Clematide (2024) [43] | Câu hỏi trắc nghiệm đọc hiểu do LLM sinh | Đối chiếu tỷ lệ trả lời đúng khi có và không có đoạn văn | Chỉ ra nguy cơ câu hỏi đoán được đáp án mà không cần đọc ngữ liệu |
| Bryant và cộng sự (2017) [5]; Song và cộng sự (2024) [6]; Lewis và cộng sự (2020) [26] | Thao tác sửa ngữ pháp, lời giải thích và nguồn học liệu | ERRANT đánh giá cấp từ; GEE tách giải thích khỏi bản sửa; RAG gắn nguồn tri thức | Định hướng tách riêng đánh giá bản sửa, lời giải thích và căn cứ truy xuất |

Tổng hợp từ Bảng 2.4 định hướng ba nguyên tắc thiết kế thực nghiệm của khóa luận. Thứ nhất, các công trình MDD giai đoạn 2021–2024 [36]–[41] khác biệt về đơn vị dự đoán, tiêu chuẩn khớp lỗi và dữ liệu phụ trợ nên không thể xếp hạng bằng một chỉ số $F_1$ rời rạc; thực nghiệm RQ1 vì vậy đặt các mô hình chẩn đoán đầy đủ trên cùng tín hiệu, quy ước S/O/I và thủ tục ước lượng độ bất định, đồng thời đối chiếu riêng CTC-GOP theo tiêu chuẩn nhị phân trên âm đích (Mục 4.3.4).

Thứ hai, các nghiên cứu về điều phối đa tác nhân [8] và tự sửa [23], [24] đặt cơ sở phân biệt tự sửa nội tại với phản hồi kiểm chứng từ bên ngoài, trong khi các nghiên cứu đánh giá câu hỏi khẳng định cần thẩm định sư phạm độc lập về độ rõ và khả năng trả lời [7], cũng như phương án nhiễu và sự phù hợp trình độ [42], [43]. Thứ ba, các công trình về sửa ngữ pháp [5], giải thích lỗi [6] và RAG [26] đòi hỏi tách riêng ba tầng đánh giá: truy xuất nguồn, thao tác sửa và chất lượng sư phạm của lời giải thích.

### 2.5.2. Khoảng trống nghiên cứu và yêu cầu tích hợp hệ thống

Với RQ1, khoảng trống đặt ra là tách biệt hai câu hỏi trong cùng điều kiện kiểm soát: bộ phân loại chuyên biệt trên nền tự giám sát cải thiện bao nhiêu so với giải mã trực tiếp, và Conformer có vượt BiGRU trên cùng đặc trưng hay không, kèm báo cáo tách riêng lời đọc, lời nói tự phát, lỗi chèn âm, lời đọc bản ngữ và tương quan ngoài miền. Với RQ2, các công trình trước [7], [8], [23], [24], [42], [43] chưa lượng hóa tác động của quy ước biểu diễn đến thứ hạng giữa các phương án sinh đề IELTS; khóa luận giải quyết khoảng trống này bằng phép chuẩn hóa hậu nghiệm $\mathcal T$ kèm phân tích chi phí–thời gian ghép cặp.

Bên cạnh hai câu hỏi chính, các phân hệ hỗ trợ cần đánh giá tách biệt truy xuất nguồn với độ trung thành lời giải thích, và sai số từng tiêu chí với sai số điểm tổng. Ở cấp kỹ thuật phần mềm, Langfens cần bảo toàn phiên bản đề có cấu trúc từ giao đề đến chấm bài, lọc đáp án trước khi giao, ngăn kết quả tác vụ đã hủy ghi đè báo cáo và trao quyền kiểm soát bộ nhớ dài hạn cho người học.

## 2.6. Tiểu kết Chương 2

Chương 2 đã trình bày cơ sở lý thuyết, thống nhất hệ thống thước đo và xác định khoảng trống nghiên cứu cho cả hai câu hỏi của khóa luận. Với RQ1, chuỗi xen kẽ $2N+1$ trên nền Koel0 cho phép chẩn đoán đồng thời thay–bỏ–chèn âm kèm chỉ báo wPER và $\rho_{\mathrm{in}}$ ngoài miền. Với RQ2, bốn tiêu chí kiểm định tất định cùng độ nhạy quy ước $\Delta_{\mathcal T}$ cho phép định lượng mức thay đổi ròng của tỷ lệ đạt kiểm định kỹ thuật sau chuẩn hóa hai quy ước biểu diễn, không phản ánh chất lượng sư phạm của đề. Ngoài ra, chương đã trình bày truy xuất lai (BGE-M3, BM25, RRF), nguyên tắc đánh giá tách tầng cho sửa ngữ pháp–chấm viết và các phép suy luận thống kê ghép cặp. Tiếp theo, Chương 3 trình bày thiết kế hệ thống Langfens nhằm hiện thực hóa các yêu cầu nghiệp vụ và tích hợp các phân hệ AI.

---

# CHƯƠNG 3. THIẾT KẾ VÀ TRIỂN KHAI HỆ THỐNG LANGFENS

*Việc đưa các mô hình trí tuệ nhân tạo vào một nền tảng luyện thi ngoại ngữ đặt ra nhiều yêu cầu vượt ra ngoài độ chính xác riêng lẻ của từng thuật toán, từ bảo toàn phiên tương tác khi gián đoạn đến cố định căn cứ chấm điểm của đề đã giao. Chương này trình bày phân tích yêu cầu nghiệp vụ, các quyết định thiết kế kiến trúc, cơ chế cô lập xác thực nội bộ và lưu trữ hướng đa nút, cùng cách tích hợp các phân hệ AI vào hệ thống Langfens.*

## 3.1. Yêu cầu chức năng và phi chức năng

### 3.1.1. Tác nhân, ca sử dụng và quy trình nghiệp vụ

Giả sử người học bị mất kết nối khi đang làm dở một bài đọc hiểu và đúng lúc đó người duyệt nội dung chỉnh sửa một phương án trả lời trong ngân hàng đề. Khi kết nối lại, người học vẫn phải thấy đúng nội dung đề và các lựa chọn đã lưu trước đó để tránh tình trạng câu trả lời không còn khớp với câu hỏi. Tình huống này cho thấy hệ thống cần phân định rõ trách nhiệm và quyền thao tác của ba tác nhân nghiệp vụ. Cần phân biệt *tác nhân UML* đại diện cho vai trò người dùng tại chương này với *tác nhân AI* tham gia biên soạn đề ở Chương 2 và Chương 5.

Thứ nhất, *người học* giữ vai trò trung tâm: thực hiện đánh giá trình độ đầu vào, luyện tập các kỹ năng, trao đổi với trợ lý hội thoại, quản lý bộ nhớ cá nhân và sở hữu toàn bộ lượt làm bài cùng lịch sử ôn tập. Thứ hai, *người duyệt nội dung* chịu trách nhiệm kiểm tra chất lượng học liệu, tiếp nhận bản nháp từ phân hệ sinh đề, chỉnh sửa câu hỏi, phê duyệt đề đạt yêu cầu và rà soát các câu trả lời ngữ pháp dạng mở. Thứ ba, *quản trị viên* kế thừa vai trò của người duyệt nội dung và có thêm quyền phát hành đề đã phê duyệt, quản lý tài khoản, phân quyền người dùng và cập nhật danh mục học liệu dùng chung. Việc tách vai trò giúp phân định rõ trách nhiệm phê duyệt và phát hành, dù trong phạm vi triển khai hiện tại một tài khoản quản trị vẫn có thể đảm nhiệm cả hai thao tác.

Hình 3.1 biểu diễn mười ca sử dụng (UC) chính cùng bốn ca sử dụng phụ trợ theo quan hệ bao gồm (*include*) và mở rộng (*extend*) gắn với ba tác nhân trên (đặc tả chi tiết mười ca sử dụng chính trình bày tại Bảng A.2).

![Các tác nhân và ca sử dụng](assets/fig3_1_uml_usecase.png)

**Hình 3.1.** Biểu đồ ca sử dụng UML của người học, người duyệt nội dung và quản trị viên

*Nguồn: Nhóm tác giả.*

Sau khi đăng ký, xác minh và đăng nhập, người học có thể sử dụng đầy đủ chức năng học tập kể cả khi chưa bật bộ nhớ dài hạn. Hệ thống kiểm tra quyền sở hữu đối với các đề phân quyền riêng cả khi hiển thị khuyến nghị lẫn khi mở bài, đồng thời cố định bản chụp đề riêng cho mỗi lượt làm bài có cấu trúc nhằm tách biệt với ngân hàng đề. Với vai trò người duyệt, quyền phê duyệt đề và quyền rà soát câu ngữ pháp mở được tách riêng; riêng kết quả chấm viết và phân tích phát âm được trả về bất đồng bộ sau khi nộp bài.

Hai quy trình trọng tâm gắn với hai câu hỏi nghiên cứu diễn ra ở hai đầu của chu trình học tập. Trong quy trình phản hồi phát âm (RQ1), bản thu luyện đọc theo mẫu được tiếp nhận bất đồng bộ, phân tích S/O/I bằng Koel0–Conformer (Chương 4) rồi trả báo cáo theo từng từ và âm vị để người học nghe đối chiếu hoặc lưu thẻ ôn tập (Mục 3.3.4). Trong quy trình tạo và phát hành đề (RQ2), phân hệ sinh đề điều phối các tác nhân AI tạo bản nháp và thực hiện kiểm định theo bốn tiêu chí kỹ thuật (Chương 5). Sau đó, người duyệt tiếp nhận, thẩm định sư phạm rồi phê duyệt để khóa phiên bản trước khi quản trị viên phát hành; với đề nhập tự động, mọi chỉnh sửa sau phê duyệt đều hủy hiệu lực duyệt cũ.

### 3.1.2. Yêu cầu phi chức năng và các bất biến nghiệp vụ

Để bảo đảm các quy trình trên vận hành ổn định, thiết kế hệ thống tập trung vào bốn nhóm yêu cầu phi chức năng (NFR): quyền riêng tư và phân quyền (NFR-01); tính toàn vẹn phiên bản học liệu và căn cứ chấm điểm (NFR-02); khả năng phục hồi tác vụ kéo dài (NFR-03); tính giải trình và truy nguyên của phản hồi AI (NFR-04). Các yêu cầu này được cụ thể hóa thành những bất biến nghiệp vụ tại Bảng 3.1.

**Bảng 3.1.** Các nhóm yêu cầu chức năng, thuộc tính chất lượng và bất biến nghiệp vụ của hệ thống Langfens

| Nhóm nghiệp vụ | Thuộc tính chất lượng | Bất biến nghiệp vụ | Điều kiện cần bảo đảm |
| :--- | :--- | :--- | :--- |
| Tài khoản và bộ nhớ | Quyền riêng tư (NFR-01) | Dữ kiện dài hạn chỉ được dùng khi có sự đồng ý | Tài khoản mới mặc định tắt lưu dài hạn; khi rút lại sự đồng ý, trợ lý ngừng đọc và ghi dữ kiện dài hạn |
| Hội thoại trợ lý | Phục hồi, cô lập phiên (NFR-03) | Dữ liệu âm thanh lượt đang thu và ngữ cảnh phiên có vòng đời tách biệt | Gián đoạn trong lúc ghi âm không làm mất ngữ cảnh trao đổi trước đó của phiên hội thoại |
| Phân tích phát âm | Toàn vẹn, truy nguyên (NFR-02, NFR-04) | Chỉ yêu cầu còn hiệu lực mới được ghi nhận báo cáo | Kết quả của yêu cầu đã bị người học hủy hoặc thay thế không được ghi đè lên báo cáo hiện hành |
| Chấm viết và sửa ngữ pháp | Giải trình, phục hồi (NFR-03, NFR-04) | Tách biệt điểm số, bản sửa và căn cứ giải thích | Chỉ giữ lại trích dẫn nằm trong ngữ cảnh đã cung cấp, từ chối ghi nhận khi thiếu điểm tiêu chí bắt buộc và cho phép tra cứu lại tác vụ khi quá thời gian chờ |
| Sinh đề tự động | Truy nguyên (NFR-04) | Hoàn tất sinh nội dung chưa đồng nghĩa với đạt yêu cầu | Lưu báo cáo kiểm định theo phiên (đạt, không đạt, bỏ qua) và dừng các tiêu chí phụ thuộc phía sau khi lỗi cú pháp hoặc lược đồ |
| Duyệt và phát hành đề | Toàn vẹn phiên bản (NFR-02) | Phiên bản phát hành phải trùng khớp phiên bản đã phê duyệt | Với đề nhập tự động, mọi chỉnh sửa nội dung sau phê duyệt đều làm mất hiệu lực duyệt và chặn phát hành cho đến khi được duyệt lại |
| Khuyến nghị học liệu | Kiểm soát truy cập (NFR-01) | Đề phân quyền riêng chỉ dành cho đúng chủ sở hữu | Người học khác không nhìn thấy đề riêng trong danh sách và bị từ chối khi truy cập trực tiếp |
| Làm bài và chấm điểm | Bảo mật, nhất quán (NFR-01, NFR-02) | Với bài thi có cấu trúc, nội dung giao đề và căn cứ chấm xuất phát từ cùng một bản chụp | Đề giao cho người học không chứa đáp án; chỉnh sửa trên ngân hàng đề không làm đổi căn cứ chấm các bài có cấu trúc đang làm |
| Đánh giá trình độ đầu vào | Chính xác, phục hồi (NFR-02, NFR-03) | Phân biệt rõ kỹ năng chưa có điểm với điểm bằng 0 | Kết quả kỹ năng viết và nói trả về sau được cập nhật lại vào đúng lượt đánh giá đã tính tạm ban đầu |

Hai nhóm bất biến quan trọng nhất trong Bảng 3.1 là bảo toàn tính nhất quán của nội dung đề từ lúc giao bài đến lúc chấm điểm và bảo toàn quyền chủ động của người học đối với dữ liệu cá nhân cũng như phản hồi tự động. Toàn bộ kiến trúc hệ thống ở Mục 3.2 được thiết kế nhằm thực thi các bất biến này.

## 3.2. Kiến trúc hệ thống và toàn vẹn dữ liệu

### 3.2.1. Phân rã hệ thống và các quyết định kiến trúc

Khi người học nộp một bản thu phát âm hoặc một bài luận dài rồi chuyển sang làm bài đọc hiểu, hệ thống cần giao đề ngay mà không bị nghẽn do thời gian xử lý của các mô hình học sâu hay tiến trình sinh đề đa tác nhân. Do sự khác biệt rõ rệt về thời gian đáp ứng, nhu cầu tài nguyên tính toán và tần suất thay đổi giữa nghiệp vụ học tập và phân hệ suy luận AI, Langfens áp dụng kiến trúc phân tán theo miền nghiệp vụ gồm 12 dịch vụ độc lập, tách biệt với cổng truy cập chung. Cách phân rã này tham khảo nguyên lý thiết kế dịch vụ theo miền [44].

Cách tổ chức này giúp cô lập sự cố ở từng phân hệ chuyên sâu khỏi các thao tác làm bài cơ bản, đồng thời cho phép từng nhóm dữ liệu có một dịch vụ duy nhất chịu trách nhiệm cập nhật. Bảng 3.2 tóm tắt trách nhiệm chính và cơ sở lựa chọn của sáu nhóm thành phần kiến trúc trong Langfens (chi tiết 12 dịch vụ và phạm vi quản lý dữ liệu trình bày tại Bảng A.1).

**Bảng 3.2.** Phân tầng thành phần kiến trúc, trách nhiệm và cơ sở lựa chọn

| Thành phần kiến trúc | Trách nhiệm chính | Cơ sở lựa chọn |
| :--- | :--- | :--- |
| Giao diện người học và quản trị | Tổ chức luồng luyện tập, làm bài, theo dõi tiến độ tác vụ kéo dài và màn hình duyệt đề | Duy trì trải nghiệm thống nhất giữa hoạt động tự học và quy trình thẩm định học liệu |
| Cổng truy cập tập trung | Xác thực danh tính, phân tách phạm vi truy cập công khai–quản trị và điều phối yêu cầu | Giảm sự phụ thuộc trực tiếp giữa giao diện và các dịch vụ nghiệp vụ bên trong |
| Cụm dịch vụ nghiệp vụ (10 dịch vụ) | Quản lý tài khoản, thư thông báo, ngân hàng đề, lượt làm, bài viết, luyện nói, từ vựng, từ điển, khóa học và thành tích | Phân định rõ ranh giới miền nghiệp vụ và quyền ghi dữ liệu độc lập cho từng nhóm thông tin |
| Phân hệ suy luận AI | Chẩn đoán lỗi phát âm Koel0–Conformer, trợ lý hội thoại, truy xuất học liệu, chấm bài viết và sửa ngữ pháp | Tách tác vụ suy luận học sâu và gọi mô hình ngôn ngữ khỏi luồng giao đề tương tác nhanh |
| Phân hệ sinh đề đa tác nhân | Điều phối các tác nhân soạn–rà soát và thực hiện kiểm định theo bốn tiêu chí cho đề Reading, Grammar | Cô lập quy trình tạo bản nháp khỏi ngân hàng đề chính thức cho đến khi được người duyệt tiếp nhận |
| Hạ tầng lưu trữ và truyền thông | Lưu trữ dữ liệu nghiệp vụ tách theo miền, bộ nhớ phiên, kho học liệu ngữ nghĩa, bản thu âm và hàng đợi sự kiện | Đáp ứng đặc thù truy cập khác nhau giữa dữ liệu giao dịch, tìm kiếm ngữ nghĩa và tác vụ bất đồng bộ |

Trên nền phân tầng ở Bảng 3.2, năm quyết định kiến trúc trọng tâm cùng các phương án thay thế, lợi ích và đánh đổi được tổng hợp tại Bảng 3.3.

**Bảng 3.3.** Các quyết định kiến trúc chính và đánh đổi thiết kế của Langfens

| Quyết định thiết kế | Phương án đã cân nhắc | Lợi ích chính | Chi phí và giới hạn |
| :--- | :--- | :--- | :--- |
| Phân tách 12 dịch vụ theo miền nghiệp vụ | Ứng dụng nguyên khối chia mô-đun | Tách biệt vòng đời và tài nguyên giữa giao đề, phân tích âm thanh và sinh đề đa tác nhân | Gia tăng chi phí duy trì sự nhất quán giao tiếp và giám sát toàn hệ thống |
| Phân tách quyền quản lý dữ liệu theo 9 miền | Dùng chung một cơ sở dữ liệu nghiệp vụ | Xác lập duy nhất một dịch vụ có quyền cập nhật cho từng miền, tránh sửa chéo bảng | Tăng độ phức tạp khi tổng hợp dữ liệu liên miền và tạo điểm nghẽn nếu dùng chung hạ tầng vật lý |
| Xác thực tập trung tại cổng, phân quyền tại dịch vụ đích | Chỉ kiểm soát quyền tại cổng truy cập | Bảo đảm kiểm tra đồng thời danh tính người dùng, quyền sở hữu tài nguyên và tách khóa bí mật riêng cho từng kênh gọi nội bộ | Đòi hỏi đồng bộ quy tắc định tuyến và quản trị vòng đời luân chuyển tám khóa kênh nội bộ độc lập |
| Lưu bản chụp đầy đủ cho bài có cấu trúc và loại đáp án khi giao | Khóa không cho sửa đề hoặc đọc trực tiếp đề mới nhất | Cố định căn cứ chấm điểm cho đọc hiểu, nghe hiểu, ngữ pháp, không cản trở biên tập và ngăn lộ đáp án | Làm tăng dung lượng lưu trữ tỷ lệ thuận với số lượng lượt làm bài |
| Hàng đợi bền vững kèm khóa hàng không chặn và lưu trữ đối tượng dùng chung | Xử lý đồng bộ trực tiếp hoặc lưu tệp cục bộ đơn nút | Tiếp tục hoặc thu hồi an toàn tác vụ kéo dài, cho phép nhiều tiến trình chấm viết chạy song song không trùng lặp và chia sẻ bản thu qua lưu trữ đối tượng | Cần kiểm tra phiên bản quyền ghi khi cập nhật và bổ sung kiểm thử chịu tải đa nút thực tế trước vận hành diện rộng |

Do chưa xây dựng hệ thống nguyên khối tương đương để đối chiếu thực nghiệm, khóa luận không kết luận định lượng về ưu thế hiệu năng của kiến trúc nhiều dịch vụ. Hai đánh đổi thiết kế lớn nhất nằm ở toàn vẹn phiên bản đề và độ tin cậy tác vụ kéo dài. Để không cản trở biên tập mà vẫn cố định căn cứ chấm điểm, hệ thống lưu bản chụp đầy đủ khi bắt đầu các bài có cấu trúc (đọc hiểu, nghe hiểu và ngữ pháp) và loại bỏ đáp án trước khi giao. Riêng bài viết và bài nói hiện chỉ lưu văn bản đề tại thời điểm nộp hoặc chấm bài; đây là giới hạn thiết kế cần khắc phục nếu đề thay đổi trong lúc người học đang làm. Với các tác vụ kéo dài như chẩn đoán phát âm và chấm bài viết, hệ thống sử dụng hàng đợi bền vững kết hợp các cơ chế phát sự kiện tin cậy, chống gửi trùng và kiểm tra hiệu lực quyền ghi để loại bỏ kết quả đến muộn của yêu cầu đã hủy. Ngoài ra, luồng làm bài theo đáp án chuẩn được tách khỏi kho truy xuất nhằm duy trì hoạt động khi truy xuất gián đoạn, dù cách ứng xử chưa đồng nhất hoàn toàn: giải thích ngữ pháp phân biệt rõ trường hợp truy xuất gặp sự cố với trường hợp không có nguồn đáp ứng điều kiện lọc, còn trợ lý hội thoại trả nguồn rỗng cho cả hai trường hợp.

### 3.2.2. Kiến trúc thành phần, xác thực và bảo toàn nội dung giao đề

Hình 3.2 minh họa kiến trúc thành phần của Langfens, thể hiện ranh giới giữa giao diện người dùng, cổng truy cập, cụm dịch vụ nghiệp vụ, phân hệ AI và hạ tầng lưu trữ.

![Các thành phần Langfens](assets/fig3_2_architecture.png)

**Hình 3.2.** Kiến trúc thành phần và quan hệ giao tiếp giữa các phân hệ của Langfens

*Nguồn: Nhóm tác giả.*

Theo Hình 3.2, mọi yêu cầu từ giao diện đều đi qua cổng truy cập để chặn truy cập trái phép vào chức năng nội bộ; với các chức năng được bảo vệ, cổng xác thực danh tính và dịch vụ đích kiểm tra quyền truy cập (bao gồm quyền sở hữu tài nguyên khi cần). Về cơ chế trao đổi, các thao tác tức thời dùng giao tiếp đồng bộ, trong khi các tác vụ xử lý kéo dài được điều phối bất đồng bộ qua hàng đợi sự kiện tại cụm dịch vụ nghiệp vụ trước khi gọi đồng bộ sang phân hệ suy luận AI; riêng phân hệ sinh đề đa tác nhân được cô lập khỏi ngân hàng đề cho tới khi người duyệt tiếp nhận.

Để bảo đảm tính nhất quán giữa đề đã giao và căn cứ chấm điểm ở các bài thi có cấu trúc (đọc hiểu, nghe hiểu và ngữ pháp), dịch vụ quản lý lượt làm bài cố định toàn bộ nội dung đề thành bản chụp bất biến $S_a$ ngay khi người học bắt đầu lượt làm $a$. Từ cùng một nguồn $S_a$, hệ thống tạo bản giao đề $D_a$ cho giao diện người học và tính kết quả chấm điểm tự động $R_a$ sau khi nhận bài nộp $x_a$ theo Công thức (3.1):

$$
D_a = \Pi(S_a),\qquad R_a = \mathcal{G}(S_a, x_a). \tag{3.1}
$$

Trong đó, phép chiếu $\Pi$ loại bỏ toàn bộ đáp án chuẩn, mẫu đối sánh, lời giải thích, bài mẫu tham khảo và bản chép lời phần nghe. Đồng thời, phép chiếu này giữ nguyên định danh từng câu hỏi và ô điền khuyết để giao diện ánh xạ chính xác bài làm của người học. Phép chấm tất định $\mathcal{G}$ đối chiếu bài nộp $x_a$ trực tiếp với bản chụp gốc $S_a$ để sinh kết quả tự động $R_a$ (riêng câu ngữ pháp mở đang chờ rà soát mang điểm tạm tính cho đến khi người duyệt kết luận). Nhờ đó, nếu người duyệt sửa đáp án câu số 5 của đề đọc hiểu trong lúc bài đang làm dở, bài nộp vẫn được chấm nhất quán theo đúng phiên bản câu hỏi đã giao (chi tiết xem UC-02 ở Bảng A.2, Hình A.2 và Phụ lục B).

Trong quy trình đánh giá trình độ đầu vào, do điểm viết và nói trả về bất đồng bộ, hệ thống có thể công bố mức điểm tạm từ các kỹ năng chấm nhanh rồi tự động cập nhật vào đúng lượt làm bài khi nhận đủ kết quả (Hình A.3). Khi chưa có kỹ năng nào được chấm, giao diện hiển thị trạng thái chưa xác định trình độ thay vì gán điểm 0. Các mức phân loại trình độ sau khi có điểm chỉ mang tính tham khảo nội bộ để gợi ý lộ trình học và chưa qua kiểm định tương đương chính thức với Khung tham chiếu chung châu Âu về ngôn ngữ (CEFR) [45].

Về bảo mật kênh nội bộ và sẵn sàng mở rộng hạ tầng, hệ thống tách riêng tám khóa bí mật độc lập cho từng hướng giao tiếp giữa cổng truy cập, các dịch vụ nghiệp vụ và phân hệ suy luận AI thay vì dùng chung một khóa dự phòng, giúp giới hạn phạm vi ảnh hưởng nếu một kênh bị lộ khóa. Đồng thời, để vượt qua giới hạn mô hình đơn nút ban đầu, bản thu luyện đọc được chuyển sang kho lưu trữ đối tượng dùng chung, còn hàng đợi chấm bài viết áp dụng cơ chế khóa hàng không chặn cấp cơ sở dữ liệu cho phép nhiều bản sao tiến trình nhận và xử lý bài song song mà không chấm trùng. Cấu hình triển khai nhiều bản sao kèm cân bằng tải ngược đã được thiết lập và kiểm chứng tương thích ở mức kiểm thử ngoại tuyến, song đánh giá chịu tải thực tế trên cụm nhiều nút vẫn là hạng mục cần hoàn thiện trước khi vận hành diện rộng.

## 3.3. Tích hợp các phân hệ AI vào quá trình học

Trên nền kiến trúc phân tán ở Mục 3.2, mục này trình bày cách tích hợp bốn năng lực hỗ trợ học tập vào luồng tương tác của người học gồm trợ lý hội thoại, kho truy xuất học liệu lai, chấm bài viết cùng giải thích ngữ pháp, và phản hồi phát âm gắn với lịch ôn tập.

### 3.3.1. Trợ lý hội thoại bằng giọng nói và quyền kiểm soát bộ nhớ

Khi người học luyện phỏng vấn IELTS, những khoảng ngập ngừng suy nghĩ thường bị hệ thống tự động ngắt lượt nhận nhầm thành kết thúc câu trả lời. Do đó, trợ lý hội thoại của Langfens cho phép người học chủ động báo hiệu kết thúc lượt nói. Trợ lý hỗ trợ bốn chế độ tương tác: gia sư giải đáp kiến thức, nhập vai giao tiếp theo tình huống, mô phỏng thi thử nói (không tạo lượt đánh giá chính thức) và luyện phát âm. Để bảo đảm tính công bằng khi kiểm tra năng lực, trợ lý từ chối hỗ trợ nếu người học đang mở một lượt thi đánh giá.

Ở mỗi lượt hội thoại bằng giọng nói, hệ thống tiếp nhận lời nói của người học, chuyển thành văn bản bằng Whisper [1], sinh phản hồi học thuật qua mô hình ngôn ngữ lớn và chuyển lại thành giọng nói bằng eSpeak NG [15]. Nội dung phản hồi được chia nhỏ theo ranh giới câu hoặc mệnh đề trước khi tổng hợp nhằm giảm thời gian chờ khung âm thanh đầu tiên và tránh cắt xén phần cuối lời đáp ở các hướng dẫn dài.

Để duy trì mạch trao đổi và cá nhân hóa gợi ý mà vẫn tôn trọng quyền riêng tư theo định hướng của Luật Bảo vệ dữ liệu cá nhân số 91/2025/QH15 [13], bộ nhớ của trợ lý được tổ chức thành ba tầng với mục đích tách biệt. Tầng thứ nhất là *bộ nhớ ngắn hạn*, lưu trữ các lượt hỏi–đáp gần nhất trong phiên hiện tại nhằm bảo toàn ngữ cảnh đối thoại tức thời. Tầng thứ hai là *bộ nhớ tóm tắt phiên*, rút gọn nội dung chính của các lượt trao đổi trước đó khi cuộc hội thoại kéo dài, giúp duy trì mạch thảo luận mà không vượt giới hạn ngữ cảnh của mô hình. Tầng thứ ba là *bộ nhớ dài hạn*, lưu giữ mục tiêu học tập và các lỗi lặp lại qua nhiều phiên nhằm cá nhân hóa gợi ý luyện tập. Tầng này mặc định tắt với tài khoản mới và chỉ kích hoạt khi có sự đồng ý chủ động của người học.

Hệ thống phân tách rõ hai hành động bảo vệ dữ liệu. Khi người học rút lại sự đồng ý, trợ lý lập tức ngừng đọc và ngừng ghi dữ kiện dài hạn nhưng chưa tự động xóa lịch sử cũ. Khi người học gửi yêu cầu xóa dữ liệu, hệ thống xóa toàn bộ thông tin hội thoại trên mọi kho lưu trữ liên quan và thông báo để người học thử lại nếu thao tác chưa hoàn tất. Đối với dữ liệu tồn tại từ trước khi áp dụng cơ chế đồng ý mới, khi chưa xác minh được trạng thái đồng ý thì trợ lý tạm ngừng đọc và ghi bộ nhớ dài hạn (người học vẫn xem và chỉnh sửa được dữ kiện trong phần cài đặt, UC-01b), và trạng thái đồng ý chỉ được xác lập lại đầy đủ sau khi người học xác nhận.

Các công cụ hỗ trợ của trợ lý được phân tầng theo mức độ ảnh hưởng đến dữ liệu cá nhân. Những thao tác chỉ đọc thông tin phiên được thực thi trực tiếp, còn các thao tác thay đổi mục tiêu học tập, trọng tâm ôn luyện hoặc dữ kiện bộ nhớ dài hạn đều bắt buộc có xác nhận tường minh từ người học. Trong chế độ nhập vai, hệ thống xác thực nguồn gốc phản hồi để phân biệt điểm đánh giá do phân hệ AI tạo ra với dữ liệu từ phía giao diện. Giao diện cũng ghi chú rõ điểm nhập vai chỉ phục vụ luyện tập và không có giá trị quy đổi sang điểm IELTS (xem UC-01b và UC-03 ở Bảng A.2).

Hình 3.3 minh họa giao diện trợ lý hội thoại hai chiều của Langfens với khu vực hiển thị tài liệu tham khảo ngữ pháp đang mở.

![Trợ lý Langfens trong chế độ thi thử với nút bật thoại và ngăn trích dẫn đang mở](assets/ui_2_assistant_voice.png)

**Hình 3.3.** Giao diện trợ lý hội thoại hai chiều với bốn chế độ và khu vực hiển thị nguồn học liệu ngữ pháp

*Nguồn: Ảnh chụp giao diện hệ thống Langfens.*

Trong ví dụ tại Hình 3.3, bộ điều khiển thoại hai chiều và bộ đếm số dữ kiện đã ghi nhớ được bố trí song song cùng khu vực hiển thị nguồn học liệu để người học tự kiểm chứng căn cứ giải thích. Ở câu hỏi phân biệt *although* và *despite*, trong ba nguồn được hiển thị có hai nguồn bàn về cấu trúc so sánh tăng tiến và lỗi lặp chủ ngữ. Trường hợp truy xuất nhiễu này cho thấy giá trị thực tế của việc công khai nguồn tham khảo: người học có thể tự nhận ra nguồn dẫn chứng nào thực sự liên quan và nguồn nào không hỗ trợ trực tiếp cho lời giải thích.

### 3.3.2. Kho học liệu và truy xuất lai phục vụ phản hồi

Để kiểm soát chặt chẽ nguồn tài liệu tham khảo và hạn chế rò rỉ dữ liệu đánh giá, nhóm tác giả tự biên soạn kho học liệu lõi của Langfens gồm 349 mục nội dung theo cấu trúc thống nhất ở Bảng 3.4. Riêng 24 đoạn mô tả chi tiết các mức điểm theo bốn tiêu chí IELTS Writing [16] được quản lý như một tập tài liệu tham chiếu độc lập ngoài 349 mục này.

**Bảng 3.4.** Thành phần kho học liệu lõi phục vụ truy xuất tăng cường

| Loại học liệu | Số lượng mục | Vai trò trong các phân hệ phản hồi |
| :--- | ---: | :--- |
| Quy tắc ngữ pháp | 169 | Làm căn cứ cho lời giải thích lỗi ngữ pháp và câu hỏi của trợ lý |
| Đoạn trích bài mẫu Writing | 120 | Trích từ 30 bài mẫu nội bộ trải rộng trên dải điểm tham khảo 4,5–8,5 |
| Học liệu kỹ năng Reading | 35 | Hỗ trợ giải thích chiến lược đọc hiểu trong chế độ gia sư |
| Học liệu kỹ năng Listening | 25 | Hỗ trợ hướng dẫn kỹ năng nghe hiểu trong chế độ gia sư |
| **Tổng cộng** | **349** | **Tách biệt với dữ liệu bộ nhớ cá nhân của người học** |

Các bài mẫu Writing trong kho học liệu được biên soạn và gắn mức điểm tham khảo nội bộ để minh họa dải trình độ khi chấm bài, chưa qua giám khảo IELTS độc lập thẩm định. Để hạn chế rò rỉ dữ liệu đánh giá, tập bài mẫu này được tách biệt hoàn toàn với 35 bài dùng để đánh giá phân hệ chấm viết ở Mục 5.5.2. Khi nhận một truy vấn cần $K$ kết quả, hệ thống biểu diễn truy vấn và học liệu bằng mô hình BGE-M3 [27] trong không gian vectơ 1.024 chiều để thu thập tập ứng viên ngữ nghĩa: $\max(3K, 15)$ mục cho truy vấn chung, hoặc $4K$ đoạn cho bài viết rồi gom theo bài gốc. Sau đó, hệ thống xếp hạng bổ sung bằng BM25 [28] và hợp nhất kết quả bằng RRF [29] theo Công thức (2.3).

### 3.3.3. Chấm bài viết hai giai đoạn và giải thích lỗi ngữ pháp

Quá trình đánh giá bài luận theo bốn tiêu chí IELTS Writing [16] được tổ chức thành hai giai đoạn nối tiếp. Ở giai đoạn thứ nhất, hệ thống ước lượng trình độ sơ bộ chỉ dựa trên đề bài và bài viết của người học mà chưa đưa bài mẫu vào ngữ cảnh, nhằm hạn chế hiệu ứng neo từ một bài tham khảo cụ thể. Ở giai đoạn thứ hai, dựa trên mức trình độ sơ bộ này, hệ thống truy xuất các đoạn bài mẫu cùng dải điểm để chấm chi tiết từng tiêu chí và cung cấp nhận xét kèm dẫn chứng.

Nhằm hạn chế tình trạng mô hình nâng điểm quá mức ở giai đoạn chi tiết, hệ thống giới hạn điểm từng tiêu chí không cao hơn mức ước lượng sơ bộ quá 1,0 điểm và không vượt quá 9,0. Tuy nhiên, quy tắc giới hạn một phía này cũng tạo ra nguy cơ thiên lệch giảm điểm nếu giai đoạn sơ bộ ước lượng quá thấp đối với một bài viết chất lượng cao. Khi dung lượng ngữ cảnh bị giới hạn, hệ thống ưu tiên giữ trọn vẹn đề bài và bài làm của người học trước khi rút gọn các đoạn dẫn chứng bổ sung.

Mỗi trích dẫn xuất hiện trong nhận xét chấm bài chỉ được giữ lại khi nguồn thực sự có mặt trong ngữ cảnh đã cung cấp và đạt tỷ lệ trùng khớp từ mang nội dung tối thiểu theo quy ước sàng lọc tại Công thức (3.2):

$$
\frac{\lvert C_k \cap E_k \rvert}{\max\big(1,\; \min(\lvert C_k \rvert, \lvert E_k \rvert)\big)} \ge 0{,}08. \tag{3.2}
$$

Trong đó, với mỗi trích dẫn $k$, $C_k$ và $E_k$ lần lượt là tập các từ mang nội dung (không tính lặp) trong câu nhận định và trong đoạn bằng chứng được trích dẫn. Ngưỡng quy ước 0,08 giúp loại bỏ các trích dẫn có mức trùng khớp từ vựng quá thấp với câu nhận định nhưng khá dễ đạt ở câu ngắn, chẳng hạn chỉ cần một từ chung trong câu gồm 12 từ mang nội dung. Do đó, Công thức (3.2) chỉ dùng để sàng lọc trùng khớp từ vựng chứ chưa xác nhận bằng chứng hỗ trợ đúng về ngữ nghĩa hay lập luận. Để khắc phục tỷ lệ bỏ sót do giới hạn tần suất và độ phủ trích dẫn thấp ở cấu hình ban đầu mà vẫn giữ ngưỡng 0,08, phân hệ chấm viết bổ sung hai cơ chế vận hành. Thứ nhất, hệ thống giãn thời gian chờ có giới hạn theo từng mô hình khi chạm ngưỡng tần suất (tách biệt với ngắt mạch sự cố toàn cục) và thử lại có kiểm soát khi thiếu điểm tiêu chí bắt buộc. Thứ hai, bước truy xuất được đa dạng hóa theo từng tiêu chí bằng cách kết hợp đoạn bài mẫu cùng dải điểm với học liệu ngữ pháp liên quan.

Đối với phản hồi ngữ pháp, hệ thống tách biệt bước đề xuất bản sửa [5] khỏi bước giải thích quy tắc [6]. Khi truy xuất học liệu ngữ pháp, nếu bản sửa xác định rõ đoạn thay thế, hệ thống đưa phần thay đổi cụ thể này vào câu truy vấn. Ở bước lọc, hệ thống áp dụng ngưỡng tương đồng cosin tối thiểu $\tau=0{,}43$ cho ba nguồn dẫn đầu và loại bỏ những tài liệu mâu thuẫn với nhóm lỗi đã nhận diện. Cách thiết kế này cho phép phân biệt trường hợp truy xuất gặp sự cố với trường hợp truy xuất thành công nhưng không có nguồn đáp ứng điều kiện lọc.

### 3.3.4. Duy trì trạng thái bài làm, phản hồi phát âm và lịch ôn tập SM-2

Giao diện Langfens tách biệt khu vực tự học khỏi khu vực duyệt đề và quản trị. Trong quá trình làm bài, trạng thái trả lời tạm thời được lưu ở phía trình duyệt để phục hồi khi mất kết nối mạng, nhưng máy chủ luôn là nơi xác nhận trạng thái nộp bài cuối cùng và điểm số chính thức. Ở các câu hỏi điền khuyết nhiều vị trí, từng câu trả lời được gắn chặt với đúng định danh ô trống tương ứng. Với bài viết cần thời gian chấm kéo dài, người học có thể tiếp tục theo dõi tiến độ bằng mã tác vụ mà không phải nộp lại bài, hoặc hủy yêu cầu khi tác vụ chưa bắt đầu xử lý. Riêng các câu hỏi ngữ pháp dạng mở có câu trả lời gần khớp đáp án chuẩn, hệ thống tách biệt điểm tạm tính bằng 0 khỏi trạng thái chờ rà soát để không quy kết vội là câu sai; điểm chính thức được cập nhật sau khi người duyệt kết luận.

Trong hoạt động luyện đọc thành tiếng, phản hồi phát âm được trình bày trực tiếp trên từng từ của văn bản mẫu để người học dễ đối chiếu. Hình 3.4 minh họa giao diện luyện đọc theo mẫu hiển thị vị trí cần nghe lại và vùng bất định từ bộ chẩn đoán Koel0–Conformer.

![Giao diện luyện đọc](assets/ui_4_speaking_read_aloud.png)

**Hình 3.4.** Giao diện luyện đọc theo mẫu hiển thị cảnh báo âm vị và vùng bất định từ Koel0–Conformer

*Nguồn: Ảnh chụp giao diện hệ thống Langfens.*

Trên Hình 3.4, giao diện phân biệt trực quan giữa vị trí có cảnh báo cần nghe lại và vùng chưa đủ căn cứ đánh giá được biểu thị bằng đường nét đứt (nút nghe lại vùng lỗi làm tròn mốc thời gian về giây nguyên ở các đoạn âm vị dưới một giây). Chẳng hạn, từ *Hardly* hiển thị cảnh báo khả năng lược bỏ âm cuối âm tiết /d/, còn từ *our* nằm trong vùng bất định do có nhiều cách phát âm hợp lệ. Phản hồi luyện đọc được trình bày theo hướng gợi ý đối chiếu âm thanh mẫu và không quy đổi thành điểm IELTS.

Dựa trên các từ được cảnh báo hoặc gặp sai sót khi luyện tập, người học có thể tạo thẻ ghi nhớ để ôn tập theo biến thể của thuật toán lặp lại ngắt quãng SuperMemo 2 (SM-2) [46]. Theo nguyên lý của SM-2, khoảng cách giữa hai lần ôn liên tiếp tăng dần theo mức độ ghi nhớ tự đánh giá của người học và hệ số độ dễ riêng của từng thẻ. Cụ thể, khi mức nhớ dưới 3 trên thang đánh giá 0–5, khoảng ôn trở về 1 ngày để củng cố ngay; sau lần ôn đạt yêu cầu thứ nhất khoảng ôn là 1 ngày, sau lần thứ hai là 6 ngày rồi mới nhân theo hệ số độ dễ. Mỗi lượt hoàn thành hoạt động ôn tập chỉ được ghi nhận điểm kinh nghiệm một lần nhằm bảo đảm tính nhất quán giữa lịch sử học tập và hệ thống theo dõi tiến độ.

## 3.4. Tiểu kết Chương 3

Chương 3 đã trình bày kiến trúc 12 dịch vụ và 9 miền dữ liệu của Langfens nhằm bảo đảm các bất biến nghiệp vụ cốt lõi, trọng tâm là cố định bản chụp đề cho các bài thi có cấu trúc theo Công thức (3.1) và kiểm soát bộ nhớ ba tầng theo quyền riêng tư. Trên nền kiến trúc này, hệ thống tích hợp trợ lý hội thoại, kho truy xuất học liệu lai, chấm bài viết hai giai đoạn, phản hồi phát âm và lịch ôn tập SM-2 kèm giới hạn diễn giải tường minh. Hai chương kế tiếp trình bày thực nghiệm đối chứng cho RQ1 và RQ2 trên nền hệ thống này.

---

# CHƯƠNG 4. PHƯƠNG PHÁP VÀ THỰC NGHIỆM CHẨN ĐOÁN LỖI ÂM VỊ (RQ1)

*Khi người học phát âm sai âm cuối tiếng Anh, hướng dẫn chỉnh cấu âm phụ thuộc vào bản chất sai lệch: thay âm (S), bỏ âm (O) hay chèn âm (I). Chương này trình bày thuật toán Koel0–Conformer, nguồn dữ liệu huấn luyện cùng nguy cơ trùng nền, thiết kế đối chứng hai tầng trên năm tập chuẩn và kho thi thử IELTS ngoài miền.*

## 4.1. Thuật toán chẩn đoán lỗi âm vị Koel0–Conformer

### 4.1.1. Bài toán phân loại S/O/I, nguồn tham chiếu và độ phủ âm vị

Phân hệ chẩn đoán phát âm tiếp nhận tín hiệu lời nói đơn kênh ở tần số lấy mẫu 16 kHz cùng chuỗi $N$ âm vị đích thuộc bảng 39 âm vị ARPAbet của tiếng Anh. Trước khi trích xuất đặc trưng, tín hiệu được kiểm tra điều kiện độ dài tối thiểu (400 mẫu, không chứa giá trị dị thường), đưa về biên độ chuẩn và chuẩn hóa toàn phát ngôn theo trung bình và độ lệch chuẩn (cộng hằng số ổn định $10^{-5}$ trong phương sai) nhằm giảm chênh lệch cường độ thu âm giữa các thiết bị khác nhau.

Cách dựng chuỗi âm vị tham chiếu khác nhau rõ rệt giữa hai bối cảnh sử dụng. Ở chế độ luyện đọc theo văn bản mẫu, chuỗi tham chiếu được dựng trực tiếp từ văn bản đã biết thông qua từ điển phiên âm CMUdict [47] và bổ sung bằng bộ quy tắc ngữ âm eSpeak NG [15] cho các từ ngoài từ điển. Các ký hiệu biến thể trong tập nhãn chuẩn được quy chuẩn về 39 âm vị ARPAbet rồi ánh xạ sang tập biến thể ngữ âm (*allophone*) hợp lệ trong 79 đơn vị đầu ra của Koel0 (gồm 75 ký hiệu IPA và 4 ký hiệu đặc biệt). Ví dụ, âm vị /T/ ánh xạ sang năm biến thể hợp lệ (gồm âm bật chuẩn, âm vỗ lưỡi, âm vỗ mũi hóa, âm tắc thanh hầu và ký hiệu dùng chung với /TH/) và /AH/ cũng có năm biến thể (bao gồm [ʌ]), trong khi các âm như /S/, /F/ và /B/ chỉ tương ứng với một ký hiệu duy nhất. Cách ánh xạ nhận biết biến thể này giúp bước căn chỉnh không phạt nhầm các hiện tượng đồng hóa tự nhiên. Ngược lại, ở chế độ nói tự do, chuỗi đích phải suy ra từ bản chép lời tự động của Whisper [1], nên sai số nhận dạng ngay ở bước đầu có thể làm lệch chuỗi âm vị tham chiếu.

Tập biến thể dùng cho căn chỉnh khác biệt hoàn toàn với trạng thái *bất định* (*uncertain*). Với các từ có nhiều cách phát âm chuẩn trong từ điển cùng số lượng âm vị, chỉ những vị trí khác nhau giữa các biến thể mới được gắn nhãn bất định, còn các vị trí giống nhau vẫn được giữ lại để đánh giá; ngược lại, nếu các biến thể khác nhau về độ dài hoặc từ nằm ngoài từ điển thì toàn bộ từ được đánh dấu bất định. Ngoài ra, các đoạn có độ tin cậy nhận dạng thấp (dưới 0,5) hoặc không thể căn chỉnh hợp lệ được gán nhãn *chưa đánh giá được* (*unassessed*). Khi tính toán trong vận hành, tập $E$ chỉ gồm các âm đích đủ điều kiện sau khi loại bỏ các âm mang nhãn bất định hoặc chưa đánh giá được (tách biệt với các vị trí chưa rõ nhãn vốn có trong tập kiểm thử chuẩn); các khe chèn kề âm đích bị loại cũng không được tính vào số lỗi chèn, và chỉ báo wPER chỉ xác định khi $M=\lvert E \rvert > 0$. Để tránh suy diễn trên bản thu quá thưa dữ liệu, phản hồi luyện nói chỉ chuyển tóm tắt âm học sang mô hình ngôn ngữ khi báo cáo hợp lệ và đạt độ phủ tối thiểu $q\ge 0{,}25$.

### 4.1.2. Đặc trưng đa nguồn và kiến trúc Conformer trên chuỗi xen kẽ

Trên chuỗi xen kẽ gồm $N$ âm đích và $N+1$ khe chèn (bao gồm khe mở đầu trước âm thứ nhất và khe kết thúc sau âm cuối cùng), bộ phân loại gán mỗi âm đích vào một trong ba lớp đúng (C), thay âm (S) hoặc bỏ âm (O), đồng thời phân loại nhị phân mỗi khe vào nhóm không chèn (N) hoặc có chèn (I). Bảng 4.1 tóm tắt đặc tả hai thành phần chính của mô hình là bộ trích đặc trưng nền Koel0 giữ nguyên trọng số và bộ phân loại Conformer 18K ở định dạng số thực độ chính xác đơn 32 bit (FP32).

**Bảng 4.1.** Cấu hình Koel0–Conformer trong phân hệ chẩn đoán lỗi âm vị

| Thành phần | Kiến trúc | Dữ liệu và tham số quyết định | Dung lượng mô hình (FP32) |
| :--- | :--- | :--- | ---: |
| Koel0 | Nền XLSR-53 [17], 7 tầng tích chập, 24 lớp Transformer, 16 đầu chú ý, chiều ẩn 1.024, khoảng 315,5 triệu tham số | Tinh chỉnh trên 40,81 giờ tiếng Anh đa giọng (gồm TIMIT [11], L2-ARCTIC [4], EpaDB [9], SpeechOcean762 [12]). Giữ cố định trọng số, đầu ra 79 ký hiệu | 1.262,13 MB |
| Conformer 18K | 4 khối Conformer 1D trên chuỗi xen kẽ $2N+1$, chiều ẩn $d_{\mathrm{model}}=384$, 8 đầu chú ý, kích thước nhân tích chập 7, tỷ lệ dropout 0,30; tổng 27,59 triệu tham số cho ba mô hình hợp nhất | 18.106 đoạn (5.288 đoạn có nhãn lỗi và 12.818 đoạn lời nói người học chưa gán nhãn, gồm 2.065 đoạn giọng Việt). Ngưỡng quyết định $\tau_t=0{,}38$, $\tau_g=0{,}26$ | 111,31 MB |

Dung lượng 111,31 MB của gói phân loại Conformer 18K bao gồm ba mô hình thành phần (mỗi mô hình 9,20 triệu tham số ở định dạng FP32), các bộ phân loại tuyến tính phụ trợ và ma trận giảm chiều theo phép phân tích thành phần chính (PCA), không tính trọng số mô hình nền Koel0 (khoảng 1,26 GB). Từ tín hiệu âm thanh đã chuẩn hóa, quy trình suy luận thực hiện sáu bước liên tiếp:

1. Mã hóa âm học bằng Koel0 và ghép cửa sổ không nội suy: mô hình nền Koel0 [14], [18] mã hóa tín hiệu 16 kHz ở nhịp 50 khung mỗi giây (vùng tiếp nhận 400 mẫu, bước khung 320 mẫu). Khi bản thu vượt quá 192.080 mẫu (600 khung, xấp xỉ 12 giây), tín hiệu được cắt thành các cửa sổ trượt chồng lấn có độ dài 192.080 mẫu với bước trượt 128.000 mẫu (400 bước khung, xấp xỉ 8 giây). Vì bước trượt bằng đúng bội số của bước khung 320 mẫu ($128.000 = 400 \times 320$) còn độ dài cửa sổ khớp chính xác 600 khung hợp lệ ($192.080 = 400 + 599 \times 320$), phần lõi của từng cửa sổ được ghi trực tiếp vào đúng tọa độ khung toàn cục trên chuỗi dài $T=\lfloor(n_{\mathrm{samp}}-400)/320\rfloor+1$ khung, với $n_{\mathrm{samp}}$ là tổng số mẫu sóng âm của phát ngôn. Cụ thể, hệ thống giữ nguyên hai biên đầu–cuối phát ngôn, cắt bỏ 100 khung mép phải đối với cửa sổ chưa chạm cuối và cắt bỏ $\min(100, \lfloor L/3 \rfloor)$ khung mép trái từ cửa sổ thứ hai trở đi (với $L$ là số khung của cửa sổ đang xét); tại các khung còn chồng lấn sau khi cắt biên (khi cửa sổ cuối ngắn), kết quả của cửa sổ sau ghi đè kết quả của cửa sổ trước. Bước này xuất ra ma trận logarit xác suất CTC kích thước $T\times 79$ và biểu diễn ẩn $T\times 1.024$ lấy trung bình trên các lớp Transformer từ 14 đến 22.
2. Căn chỉnh cưỡng bức CTC–Viterbi nhận biết biến thể: trên lưới trạng thái dài $2N+1$ [19], [21], điểm phát xạ của âm đích $j$ tại mỗi khung được tính bằng cực đại logarit xác suất trong tập biến thể ngữ âm hợp lệ $\mathcal A_j$. Đường truy vết tối ưu trả về bộ ba tọa độ khung $(s_j, e_j, p_j)$ tương ứng với khung bắt đầu, khung kết thúc và khung đỉnh của âm đích $j$. Nếu số khung $T<N$, tổng điểm suy biến hoặc có âm đích không nhận được khung nào, thuật toán báo căn chỉnh thất bại và từ chối nội suy đều nhằm ngăn dự đoán sai vị trí.
3. Gộp đặc trưng hai tần số 50 Hz và 100 Hz: đối với mỗi âm đích $j$ ($1\le j\le N$), biểu diễn ẩn Koel0 được tổng hợp theo tỷ lệ trung bình bằng nhau giữa khung đỉnh $p_j$ và trung bình trên đoạn $[s_j, e_j]$. Đối với các khe chèn, mỗi khe bên trong lấy trung bình trên đoạn $[e_g, s_{g+1}]$ ($1\le g\le N-1$), còn hai khe biên đầu và cuối lần lượt lấy trên $[0, s_1]$ và $[e_N, T-1]$. Những âm đích quá ngắn (dưới ba khung) được mở rộng tối đa một khung về mỗi phía khi tính thống kê CTC và phổ log-Mel. Song song với biểu diễn 50 Hz của Koel0, hệ thống trích phổ log-Mel 80 băng tần (20–7.600 Hz, cửa sổ Hann 400 mẫu, bước nhảy 160 mẫu ứng với nhịp 100 Hz, chuẩn hóa theo băng trong phát ngôn), chia đều mỗi đoạn âm đích thành ba phân đoạn đầu–giữa–cuối và lấy trung bình theo băng trên từng phân đoạn để tạo vectơ 240 chiều và lấy trung bình cùng cực đại trên mỗi khe để tạo vectơ 160 chiều.
4. Nén ngân hàng đặc trưng đa nguồn và bổ sung thông tin ngữ âm: biểu diễn ẩn 1.024 chiều và phổ log-Mel được đưa qua các bộ phân loại tuyến tính phụ trợ (40 lớp gồm 39 âm vị cùng lớp bỏ âm cho âm đích; 2 lớp cho khe chèn) kết hợp phép chiếu PCA. Các đặc trưng nén này sau đó được ghép cùng thống kê CTC, thông tin thời lượng và ngữ cảnh đồng cấu âm ba khung kề. Toàn bộ đặc trưng liên tục được chuẩn hóa điểm $z$ và giới hạn trong đoạn $[-8; 8]$ trước khi ghép với vectơ nhúng âm vị và 26 thuộc tính cấu âm ARPAbet, tạo thành vectơ đầu vào 212 chiều cho mỗi âm đích và 162 chiều cho mỗi khe như phân rã tại Bảng 4.2.

**Bảng 4.2.** Cấu trúc phân rã 212 chiều đặc trưng âm đích và 162 chiều đặc trưng khe chèn trong Koel0–Conformer

| Nhóm đặc trưng | Số chiều âm đích | Số chiều khe chèn | Nội dung tín hiệu và mục đích mô hình hóa |
| :--- | :---: | :---: | :--- |
| Thống kê CTC, chuyển động và thời lượng | 28 | 14 | Âm đích dùng logarit tổng xác suất các biến thể hợp lệ (lấy cực đại, trung bình, đỉnh), âm cạnh tranh mạnh nhất, hiệu logarit xác suất dạng GOP, xác suất ký hiệu trống, entropy, độ biến thiên phổ qua ba phân đoạn đầu–giữa–cuối (CTC và log-Mel), độ dài tương đối, khoảng cách hai khe kề và ngữ cảnh đồng cấu âm 3 khung. Khe tính tổng xác suất ngoài ký hiệu trống và ngoài hai âm kề, entropy, độ dài khe, chỉ báo vị trí biên đầu–cuối cùng trung bình và độ lệch chuẩn phổ log-Mel |
| Tóm tắt bộ phân loại tuyến tính tầng ẩn Koel0 | 11 | 2 | Xác suất và logarit xác suất của âm đích, lớp bỏ âm và âm thay thế mạnh nhất; hai hiệu logarit xác suất (âm đích so với thay thế mạnh nhất và so với bỏ âm), logarit tổng xác suất thay thế, entropy và khoảng cách hai lớp lớn nhất. Khe gồm xác suất và logit chèn âm |
| Tóm tắt bộ phân loại tuyến tính phổ log-Mel 100 Hz | 11 | 2 | Cùng 11 chỉ số tóm tắt trên âm đích (từ ba phân đoạn phổ đầu–giữa–cuối) và 2 chỉ số trên khe ở tần số 100 Hz nhằm bổ sung độ phân giải thời gian cho các phụ âm ngắn |
| Phân phối đầy đủ bộ phân loại tầng ẩn Koel0 | 40 | 0 | Phân phối xác suất đầy đủ 40 lớp (39 âm vị và lớp bỏ âm) lưu giữ thông tin về loại âm thay thế cụ thể |
| Thành phần chính (PCA) tầng ẩn Koel0 | 32 | 32 | Nén biểu diễn ẩn 1.024 chiều (trung bình lớp 14–22) giữ các chiều biến thiên âm học chính với số tham số gọn |
| Thành phần chính (PCA) phổ log-Mel 100 Hz | 16 | 16 | Nén phổ 240 chiều (âm đích) và 160 chiều (khe) giữ biến thiên năng lượng cục bộ theo tần số |
| Vectơ nhúng âm vị và thuộc tính cấu âm | 74 | 96 | Âm đích ghép vectơ nhúng 48 chiều của âm vị đích với 26 thuộc tính cấu âm ARPAbet (48 + 26); khe ghép vectơ nhúng 48 chiều của âm kề trái và 48 chiều của âm kề phải (48 + 48, dùng hai mã biên riêng cho đầu và cuối câu) |
| **Tổng chiều đầu vào từng vị trí** | **212** | **162** | **Chiếu tuyến tính riêng về cùng chiều ẩn $d_{\mathrm{model}}=384$ trước khi xếp xen kẽ thành chuỗi $2N+1$** |

5. Mô hình hóa ngữ cảnh trên chuỗi xen kẽ $2N+1$: hai tầng chiếu tuyến tính riêng biệt (kèm chuẩn hóa lớp và hàm kích hoạt đơn vị tuyến tính sai số Gauss, GELU) đưa đặc trưng âm đích và khe chèn về chung không gian $d_{\mathrm{model}}=384$. Chuỗi xen kẽ $[g_0, t_1, g_1, \dots, t_N, g_N]$ (Hình 2.2) sau đó đi qua bốn khối Macaron Conformer 1D [20] ($d_{\mathrm{model}}=384$, 8 đầu tự chú ý có che vị trí đệm, kích thước nhân tích chập 7, tỷ lệ dropout 0,30 khi huấn luyện). Trong mỗi khối, nhánh tích chập mở rộng chiều lên $2d_{\mathrm{model}}$ qua tích chập điểm, rút về $d_{\mathrm{model}}$ bằng cổng GLU, tiếp theo là tích chập tách biệt theo chiều sâu, chuẩn hóa nhóm (8 nhóm, giữ ổn định khi suy luận từng phát ngôn đơn lẻ), hàm kích hoạt đơn vị tuyến tính sigmoid (SiLU) và tầng tích chập điểm đầu ra giữ nguyên chiều $d_{\mathrm{model}}$ giữa hai nửa tầng truyền thẳng. Sau khối thứ tư, hai đầu phân loại tách riêng các vị trí âm đích và khe chèn tương ứng để xuất phân bố lớp C/S/O cho âm đích và N/I cho khe chèn.
6. Hợp nhất mô hình, hiệu chỉnh xác suất và áp ngưỡng quyết định: đầu ra của ba mô hình Conformer thành phần được hợp nhất theo trung bình logarit xác suất đồng trọng số. Cụ thể, với âm đích, hệ thống tính trung bình logarit xác suất rồi chuẩn hóa softmax; với khe chèn, hệ thống lấy trung bình logit, cộng độ lệch hiệu chỉnh $-2{,}231482$, chia cho hệ số nhiệt độ $1{,}054914$ rồi đưa qua hàm sigmoid. Cuối cùng, hệ thống áp cặp ngưỡng $(\tau_t=0{,}38, \tau_g=0{,}26)$ theo quy tắc quyết định ở Mục 2.1.2 để xuất nhãn C/S/O cho từng âm đích và N/I cho từng khe.

### 4.1.3. Nguồn gốc bộ trọng số, hiệu chỉnh ngưỡng và xử lý bản thu dài

Khóa luận tiếp nhận, tích hợp và đánh giá bộ trọng số Conformer 18K đã huấn luyện sẵn (Bảng 4.1), đồng thời truy xuất hồ sơ và quy trình huấn luyện gốc để minh bạch hóa nguồn 18.106 đoạn lời nói (gồm 5.288 đoạn có nhãn lỗi và 12.818 đoạn chưa gán nhãn). Phần 12.818 đoạn chưa gán nhãn được tổng hợp từ hai nguồn tách biệt. Nhánh thứ nhất lấy các câu đọc chưa chú giải lỗi từ L2-ARCTIC [4], giới hạn chặt trong 11 người nói tập huấn luyện (gồm 2 người nói tiếng Việt) và áp dụng lọc ba lớp: loại tuyệt đối người nói thuộc nhóm kiểm thử, hiệu chỉnh, bảo vệ; loại trùng mã băm âm thanh với tập có nhãn; và loại toàn bộ câu trùng văn bản mẫu với Held-6. Nhánh thứ hai lấy tối đa 4.000 câu từ một tập lời nói tiếng Anh đa giọng, ưu tiên toàn bộ giọng Việt cùng 16 giọng không bản ngữ khác (giới hạn 260 câu mỗi giọng ngoài tiếng Việt). Sau căn chỉnh Koel0, hai nhánh đóng góp 12.818 đoạn, trong đó có 2.065 đoạn giọng Việt.

Về phương pháp học bán giám sát, Conformer 18K không dùng nhãn giả cứng mà áp dụng chưng cất tri thức nhãn mềm theo hướng Noisy-Student trên tập chưa gán nhãn. Một hội đồng mô hình giáo viên đa kiến trúc (kết hợp cây quyết định tăng cường độ dốc và mạng chuỗi) tạo phân bố xác suất mềm cho ba lớp C/S/O tại âm đích và xác suất chèn tại khe. Mỗi phát ngôn chưa gán nhãn $u$ nhận trọng số tin cậy $w_u \in [0{,}25;\; 0{,}85]$ tính từ độ bất đồng trung bình $\bar d_u$ giữa các nhánh giáo viên độc lập, luôn nhỏ hơn trọng số 1,0 của dữ liệu gán nhãn thủ công; thống kê trên 12.818 đoạn cho trọng số tin cậy trung bình 0,737 và độ bất đồng trung bình 0,0454. Quá trình huấn luyện chạy ba hạt giống bằng bộ tối ưu AdamW trong 16 chu kỳ, kết hợp trung bình hóa trọng số ngẫu nhiên (*Stochastic Weight Averaging*) trên 4 chu kỳ cuối với nhiễu đầu vào gồm tỷ lệ dropout đặc trưng 0,18 và nhiễu Gauss độ lệch chuẩn 0,04. Các đoạn chưa gán nhãn không dùng hàm mất mát nhãn cứng mà chỉ đóng góp qua phân kỳ Kullback–Leibler ở nhiệt độ chưng cất 2,0 cho âm đích (hệ số 0,70) và hàm mất mát entropy chéo nhị phân mềm cho khe chèn (hệ số 0,45), đều nhân với trọng số tin cậy $w_u$; đồng thời mọi người nói trùng fold kiểm định đều bị loại trong kiểm định chéo 4 fold. Tuy cơ chế huấn luyện đã rõ ràng, bộ trọng số này vẫn còn ràng buộc pháp lý vì nhánh dữ liệu tiếng Anh đa giọng chưa chuẩn hóa điều khoản cấp phép thương mại và phần L2-ARCTIC mang giấy phép phi thương mại, cần huấn luyện lại trên nguồn dữ liệu sạch trước khi vận hành thương mại.

Đối với điểm vận hành, khóa luận giữ nguyên cặp ngưỡng quyết định $(\tau_t=0{,}38, \tau_g=0{,}26)$ cùng hai tham số hiệu chỉnh khe ($-2{,}231482$ và $1{,}054914$) đã được khóa trước trên hai tập hiệu chỉnh tách biệt người nói gồm 635 câu có nhãn lỗi của người học và 240 câu bản ngữ sạch (kèm ràng buộc bảo vệ tiếng bản ngữ ở mức tối đa 4,3 cảnh báo trên 1.000 âm đích và 8 cảnh báo chèn giả). Khóa luận không tối ưu lại các ngưỡng này trên dữ liệu kiểm thử nhằm tránh thiên lệch chọn ngưỡng. Giới hạn 4,3 cảnh báo trên 1.000 âm chỉ được áp đặt trên 240 câu hiệu chỉnh; khi kiểm chứng trên tập bản ngữ TIMIT Core, tổng mật độ cảnh báo (gồm cả âm đích và khe chèn) quy đổi trên 1.000 âm đích đạt 6,90 ở bước lựa chọn mô hình và 6,75 (43/6.374; riêng âm đích là 6,12 tương ứng 39/6.374) khi đánh giá trực tiếp trên tín hiệu âm thanh gốc.

Đối với phát ngôn dài, cơ chế trượt cửa sổ 12 giây (bước trượt 8 giây) ở Mục 4.1.2 phục vụ trực tiếp quá trình mã hóa Koel0 trên từng đoạn lời nói, đảm bảo khung đầu ra không bị trượt pha ở vùng tiếp giáp. Cơ chế này độc lập với bước cắt các bài thi thử IELTS Speaking kéo dài nhiều phút theo các khoảng lặng tự nhiên trước khi nhận dạng tiếng nói trong thực nghiệm ngoài miền ở Mục 4.4. Khi tích hợp cơ chế phân tích bản thu dài này vào hệ thống Langfens, tầng quản lý tác vụ gắn phiên bản quyền xử lý và thời hạn hiệu lực cho từng yêu cầu nhằm tránh việc tác vụ đã bị hủy hoặc thay thế ghi đè báo cáo hiện hành (UC-04 tại Bảng A.2 và Hình A.3). Phần tiếp theo trình bày thiết kế thực nghiệm hai tầng đối chứng để đánh giá thuật toán trên.

## 4.2. Thiết kế thực nghiệm chẩn đoán lỗi âm vị

### 4.2.1. Đơn vị quan sát và tiêu chuẩn khớp lỗi

Trên lời nói có văn bản đọc mẫu biết trước, bộ chẩn đoán phải đồng thời định vị sai lệch và xác định đúng loại lỗi thay âm (S), bỏ âm (O) hay chèn âm (I). Theo tiêu chuẩn đánh giá chẩn đoán đầy đủ, mọi vị trí chưa rõ nhãn trong tập chuẩn đều bị loại trước khi chấm điểm, và một dự đoán chỉ được tính là dương tính thật ($\mathrm{TP}$) khi khớp đồng thời bản thu, vị trí (âm đích hoặc khe chèn) và đúng loại lỗi. Nếu người học lược bỏ một phụ âm cuối nhưng mô hình lại cảnh báo là thay âm, tiêu chuẩn chẩn đoán ghi nhận đồng thời một dương tính giả ($\mathrm{FP}$) ở lớp S và một âm tính giả ($\mathrm{FN}$) ở lớp O vì gợi ý chỉnh sửa cấu âm sẽ lệch hướng; ngược lại, ở tiêu chuẩn định vị nhị phân, dự đoán đó vẫn được tính đúng vì vị trí cần nghe lại là chính xác. Việc báo cáo song song hai tiêu chuẩn giúp phân tách rõ sai số định vị với sai số phân loại.

Để bao quát cả tỷ trọng thực tế lẫn các lỗi hiếm gặp, khóa luận sử dụng đồng thời hai thước đo tổng hợp. Thứ nhất, micro-$F_1$ cộng dồn số đếm $\mathrm{TP}$, $\mathrm{FP}$ và $\mathrm{FN}$ của cả ba loại lỗi trên toàn tập nên phản ánh sát tần suất xuất hiện thực tế (tuy nhiên dễ chịu ảnh hưởng nhiều hơn bởi các người nói có mật độ lỗi cao). Thứ hai, Macro-SOI lấy trung bình cộng ba chỉ số $F_1$ riêng của S, O và I nhằm làm nổi bật hiệu năng ở lỗi chèn âm vốn có tần suất thấp. Trên tập tiếng Anh bản ngữ sạch TIMIT Core [11] giả định không có lỗi phát âm, chỉ số đánh giá chính là số cảnh báo giả trung bình mỗi câu (FA/câu) vì độ thu hồi lỗi thực không xác định.

### 4.2.2. Hai tầng đối chứng và bộ dữ liệu kiểm thử

Thiết kế thực nghiệm tách biệt hai câu hỏi khoa học thông qua hai tầng đối chứng trên cùng quy ước gán nhãn và cùng nguồn dữ liệu đánh giá. Tầng đối chứng thứ nhất đánh giá trực tiếp mô hình nền Koel0 nguyên bản [14], [18] (không huấn luyện thêm bộ phân loại MDD) thông qua hai nhánh: nhánh giải mã CTC–Levenshtein nhận biết biến thể ngữ âm cho bài toán chẩn đoán đầy đủ S/O/I, và nhánh CTC-GOP [3] (Công thức (2.1)) cho bài toán phát hiện lỗi nhị phân trên âm đích (tách riêng ở Mục 4.3.4 vì CTC-GOP không ra quyết định tại các khe chèn).

Tầng đối chứng thứ hai giữ cố định nguồn dữ liệu 18.106 đoạn, ngân hàng đặc trưng Koel0 và quy trình hiệu chỉnh ngưỡng để so sánh ba kiến trúc phân loại là BiGRU 18K (đối chứng chính để kiểm định giả thuyết H1), Interleaved 18K (kiến trúc lai xen kẽ BiGRU–Conformer nhằm cân bằng dung lượng và độ chính xác) và Conformer 18K [20]. Bên cạnh ba phương án trên nền đặc trưng cố định, nhóm tác giả còn khảo sát thêm phương án tinh chỉnh đầu cuối từ lớp Transformer thứ 16 (E2E U16 18K) làm mốc đối chiếu về đánh đổi dung lượng và hành vi trên lời nói tự phát. Số lượng mô hình thành phần không đồng đều giữa các cấu hình: Conformer gồm ba mô hình, BiGRU và Interleaved gồm năm mô hình, còn E2E U16 là một mô hình đơn lẻ. Cấu hình triển khai được chọn sau khi khảo sát 31 ứng viên với cặp ngưỡng âm đích và khe cố định sẵn từ tập hiệu chỉnh (lần lượt là 0,36/0,36 cho BiGRU, 0,36/0,29 cho Interleaved và 0,38/0,26 cho Conformer). Vì quá trình khảo sát nhiều ứng viên có thể gây thiên lệch lạc quan, Bảng 4.5 báo cáo KTC 95% ghép cặp theo cụm người nói cho các chênh lệch micro-$F_1$ đã chọn (các khoảng này chưa hiệu chỉnh thiên lệch do lựa chọn mô hình).

Toàn bộ các mô hình được kiểm chứng trên năm bộ dữ liệu chuẩn có nhãn âm vị thuộc cả ba bối cảnh: lời đọc của người học, lời nói tự phát của người học và lời đọc bản ngữ sạch (Bảng 4.3). Bên cạnh đó, nhóm tác giả bổ sung 50 lượt đối chứng thay đổi chủ động âm tham chiếu trên câu bản ngữ nhằm kiểm tra độ nhạy của mô hình trước sai lệch văn bản mẫu.

**Bảng 4.3.** Tổng hợp các bộ dữ liệu chuẩn sử dụng trong thực nghiệm chẩn đoán lỗi âm vị

| Bộ dữ liệu | Loại lời nói và nguồn | Số bản thu | Số người nói | Số âm đích | Vai trò trong thực nghiệm |
| :--- | :--- | ---: | ---: | ---: | :--- |
| L2-ARCTIC Held-6 [4] | Lời đọc tiếng Anh không bản ngữ (6 tiếng mẹ đẻ, gồm 1 người Việt) | 802 | 6 | 26.347 | Tập mục tiêu kiểm định giả thuyết H1 và phân tích sai số |
| EpaDB TEST [9] | Lời đọc tiếng Anh của người học có tiếng mẹ đẻ là tiếng Tây Ban Nha | 1.266 | 20 | 20.915 | Tập mục tiêu thứ hai kiểm định giả thuyết H1 (19.983 âm rõ nhãn) |
| Speech Accent Archive (SAA-27) [10] | Lời đọc đoạn văn chuẩn đa giọng (gồm 3 người nói tiếng Việt) | 27 | 27 | 5.994 | Tập đánh giá mở rộng đa giọng, độ dài trung bình 222 âm/bản |
| Lời nói tự phát L2-ARCTIC [4] (và tập con Tự phát H6) | Lời nói tự do có chú giải âm vị (24 bản thuộc 5 người tách riêng của Held-6) | 109 (24) | 18 (5) | 7.494 (1.794) | Khảo sát độ suy giảm khi chuyển từ lời đọc sang lời nói tự phát |
| TIMIT Core [11] | Lời đọc tiếng Anh Mỹ bản ngữ (giả định 0 lỗi) | 192 | 24 | 6.374 | Đo mức cảnh báo giả trung bình mỗi câu (FA/câu) |

Để ước lượng độ bất định của chênh lệch micro-$F_1$ giữa Conformer 18K và từng đối chứng mà không bỏ qua sự phụ thuộc giữa các câu do cùng một người đọc, khóa luận áp dụng phương pháp bootstrap ghép cặp theo cụm người nói với 1.000 lượt rút mẫu có hoàn lại [32]. Trong từng lượt, hai mô hình được chấm trên cùng một tổ hợp người nói rút ra. Đồng thời, như đã lưu ý ở Mục 2.1.1, cần phân định rõ mức độ nguy cơ trùng dữ liệu của mô hình nền Koel0 [14], [18] trên từng tập đánh giá. Bốn tập L2-ARCTIC (bao gồm cả Held-6 và lời nói tự phát, vì hồ sơ dữ liệu công khai của Koel Labs cho thấy tập tinh chỉnh phủ đủ 24 người nói L2-ARCTIC), EpaDB TEST, TIMIT Core và SpeechOcean762 đều thuộc danh sách bảy kho tinh chỉnh Koel0 mà không công bố mã chia người nói, nên dù bộ phân loại Conformer 18K tách người nói tuyệt đối, kết quả trên bốn tập này vẫn chỉ được diễn giải chặt chẽ trong điều kiện dùng chung nền Koel0. Ngược lại, Speech Accent Archive (SAA-27) không nằm trong bảy kho tinh chỉnh của Koel0 (tạo bằng chứng tổng quát hóa đa giọng độc lập hơn với mô hình nền, nơi Conformer 18K vượt Koel0 nguyên bản 4,06 điểm phần trăm ở Bảng 4.5), còn kho 487 bản ghi thi thử IELTS Speaking (Mục 4.4) độc lập hoàn toàn với cả Koel0 lẫn Conformer 18K.

## 4.3. Kết quả trên các tập chuẩn và phân tích lỗi

### 4.3.1. Lựa chọn mô hình và khoảng tin cậy bootstrap ghép cặp

Bảng 4.4 tổng hợp kết quả đối chứng hai tầng ở bước lựa chọn mô hình (dung lượng liệt kê ở tầng hai là phần gói phân loại bổ sung ngoài mô hình nền Koel0).

**Bảng 4.4.** Hai tầng đối chứng chẩn đoán âm vị trên lời đọc, lời nói tự phát và tiếng bản ngữ

| Tầng và cấu hình | Held-6 | Macro-SOI | I | EpaDB TEST | SAA-27 | Tự phát H6 | TIMIT Core (FA/câu) |
| :--- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 1. Koel0 nguyên bản (CTC–Levenshtein) | 0,5938 | 0,5574 | 0,4692 | 0,6831 | 0,3963 | 0,6502 | 4,6354 |
| 2. BiGRU 18K (5 mô hình, 46,82 MB) | 0,6703 | 0,6586 | 0,6012 | 0,6960 | 0,4325 | 0,6444 | 0,2135 |
| 2. Interleaved 18K (5 mô hình, 85,91 MB) | 0,6734 | 0,6753 | 0,6491 | 0,6956 | 0,4398 | 0,6437 | 0,2292 |
| 2. Conformer 18K (được chọn, 3 mô hình, 111,31 MB) | 0,6738 | 0,6756 | 0,6506 | 0,6954 | 0,4368 | 0,6378 | 0,2292 |
| 2. E2E U16 18K (1 mô hình, 430,18 MB) | 0,6564 | 0,6000 | 0,4467 | 0,7005 | 0,4403 | 0,6660 | 0,1406 |

*Ghi chú: Tầng 1 sử dụng Koel0 nguyên bản; tầng 2 dùng dữ liệu 18K (E2E U16 là phương án tinh chỉnh đầu cuối từ lớp Transformer thứ 16). Các cột Held-6, EpaDB TEST, SAA-27 và Tự phát H6 báo cáo micro-$F_1$ chẩn đoán S/O/I. Macro-SOI và $F_1$ chèn âm (I) được tính riêng trên Held-6. TIMIT Core báo cáo FA/câu, giá trị thấp hơn biểu thị ít cảnh báo giả hơn.*

Kết quả ở tầng thứ nhất cho thấy việc bổ sung bộ phân loại chuyên biệt trên nền Koel0 mang lại cải thiện đáng kể cho bài toán luyện đọc có văn bản mẫu. So với Koel0 nguyên bản dùng CTC–Levenshtein, Conformer 18K tăng 8,00 điểm phần trăm micro-$F_1$ và tăng 18,14 điểm phần trăm $F_1$ chèn âm trên Held-6, đồng thời giảm tương đối 95,1% số cảnh báo giả mỗi câu trên tập bản ngữ TIMIT Core (từ 4,6354 xuống 0,2292 FA/câu). Cụ thể, Koel0 nguyên bản phát 779 cảnh báo âm đích và 111 cảnh báo khe, tuy phép đối chiếu này chưa tách riêng đóng góp của bước giải mã, căn chỉnh hay biến thể ngữ âm vào từng cảnh báo giả. Ngược lại, trên tập lời nói Tự phát H6 (24 bản của 5 người), Koel0 nguyên bản đạt 0,6502 so với 0,6378 của Conformer; khi người nói ngập ngừng hoặc tự sửa giữa chừng, chuỗi âm đích kém sát tín hiệu hơn và cỡ mẫu nhỏ chưa đủ căn cứ kết luận nguyên nhân cụ thể.

Để kiểm định chính thức giả thuyết H1, Bảng 4.5 báo cáo chênh lệch micro-$F_1$ (Conformer 18K trừ đối chứng) kèm khoảng tin cậy (KTC) 95% ghép cặp theo cụm người nói giữa Conformer 18K với Koel0 nguyên bản ở tầng thứ nhất và hai đối chứng dùng chung ngân hàng đặc trưng cố định ở tầng thứ hai (BiGRU 18K và Interleaved 18K). Các hiệu số được tính trực tiếp từ giá trị chưa làm tròn nên có thể chênh 0,0001 so với hiệu các ô tại Bảng 4.4. Phương án E2E U16 tinh chỉnh trực tiếp các lớp Transformer phía sau không thuộc nhóm cố định đặc trưng, do đó chỉ nêu tại Bảng 4.4 làm mốc tham khảo.

**Bảng 4.5.** Chênh lệch micro-$F_1$ và khoảng tin cậy 95% ghép cặp theo cụm người nói của Conformer 18K so với từng đối chứng ở bước lựa chọn mô hình

| Đối chứng | Held-6 | EpaDB TEST | SAA-27 | Tự phát H6 |
| :--- | ---: | ---: | ---: | ---: |
| Koel0 nguyên bản (CTC–Levenshtein) | +0,0800 [+0,0603; +0,0991] | +0,0123 [+0,0032; +0,0222] | +0,0406 [+0,0168; +0,0619] | −0,0123 [−0,0622; +0,0381] |
| BiGRU 18K | +0,0035 [−0,0015; +0,0068] | −0,0005 [−0,0032; +0,0024] | +0,0043 [−0,0001; +0,0095] | −0,0065 [−0,0161; +0,0046] |
| Interleaved 18K | +0,0005 [−0,0031; +0,0032] | −0,0002 [−0,0026; +0,0021] | −0,0030 [−0,0078; +0,0013] | −0,0059 [−0,0130; +0,0006] |

*Ghi chú: KTC 95% tính theo phân vị 2,5% và 97,5% từ 1.000 mẫu bootstrap ghép cặp theo cụm người nói [32]. Do Held-6 chỉ có 6 cụm và Tự phát H6 chỉ có 5 cụm người nói, độ bao phủ của KTC trên các tập ít cụm có thể kém ổn định.*

Ở tầng đối chứng thứ nhất, Conformer 18K vượt Koel0 nguyên bản trên cả ba tập lời đọc với toàn bộ cận dưới KTC 95% lớn hơn 0, còn trên tập Tự phát H6 thì KTC chứa 0. Tuy nhiên, ở tầng đối chứng kiến trúc, kết quả thực nghiệm **không xác nhận giả thuyết H1**: micro-$F_1$ của Conformer 18K thấp hơn BiGRU 18K trên EpaDB TEST (0,6954 so với 0,6960, không đạt điều kiện vượt đồng thời hai tập lời đọc mục tiêu). Đồng thời, cả tám KTC 95% của chênh lệch micro-$F_1$ giữa Conformer 18K với BiGRU 18K và Interleaved 18K đều chứa giá trị 0. Trên Held-6, ưu thế của Conformer so với BiGRU chủ yếu tập trung ở lỗi chèn âm (+4,94 điểm phần trăm $F_1$, so với chỉ +0,11 ở thay âm và +0,05 ở bỏ âm), nâng Macro-SOI thêm 1,70 điểm phần trăm nhưng chỉ làm micro-$F_1$ tăng 0,35 điểm phần trăm do tần suất lỗi chèn thấp.

Xét theo yêu cầu triển khai, kết quả đối chứng còn làm rõ sự đánh đổi về dung lượng mô hình và hành vi trên từng loại lời nói. Cấu hình Interleaved 18K nhỏ gọn hơn Conformer khoảng 23% về dung lượng, giữ cùng mức cảnh báo giả trên TIMIT Core và nhỉnh hơn trên EpaDB TEST, SAA-27 lẫn Tự phát H6. Trong số năm cấu hình trình bày tại Bảng 4.4, E2E U16 đạt điểm cao nhất trên lời nói tự phát và ít cảnh báo giả nhất trên tiếng bản ngữ, nhưng có dung lượng gần gấp bốn lần Conformer và $F_1$ chèn âm giảm mạnh còn 0,4467. Bên cạnh đó, KTC ghép cặp theo người nói mới phản ánh biến thiên chọn người nói, chưa phản ánh biến thiên huấn luyện giữa các cấu hình có số mô hình hợp nhất khác nhau (3 so với 5) hay độ lạc quan từ quá trình khảo sát 31 ứng viên. Do đó, việc chọn Conformer 18K làm cấu hình mặc định cho chế độ luyện đọc theo mẫu là quyết định triển khai ưu tiên điểm $F_1$ chèn âm cao nhất trong năm cấu hình tại Bảng 4.4 trên Held-6 (vượt BiGRU 4,94 điểm phần trăm, dù chỉ nhỉnh hơn Interleaved 0,15 điểm phần trăm), không thay thế kết luận không xác nhận H1.

### 4.3.2. Đánh giá trực tiếp trên tín hiệu âm thanh gốc

Sau bước lựa chọn mô hình trên đặc trưng trích xuất sẵn, nhóm tác giả đánh giá trực tiếp toàn bộ quy trình suy luận của Conformer 18K từ tín hiệu âm thanh gốc 16 kHz và văn bản tham chiếu (không qua nhận dạng tiếng nói) trên năm tập dữ liệu chuẩn tại Bảng 4.3 để kiểm chứng tính nhất quán của hệ thống suy luận toàn trình. Bảng 4.6 trình bày chi tiết độ chính xác cảnh báo ($P$), độ thu hồi ($R$), micro-$F_1$ cùng phân rã theo từng loại lỗi S, O, I và số cảnh báo giả mỗi bản thu (FA/bản thu).

**Bảng 4.6.** Độ chính xác cảnh báo, độ thu hồi, micro-$F_1$ và cảnh báo giả khi đánh giá trực tiếp trên tín hiệu âm thanh gốc

| Tập dữ liệu (bản thu / người / âm đích) | Cấu hình | $P$ / $R$ / micro-$F_1$ | S ($P$ / $R$) | O ($P$ / $R$) | I ($P$ / $R$) | FA/bản thu |
| :--- | :--- | :---: | :---: | :---: | :---: | ---: |
| Held-6 (802 / 6 / 26.347) | Koel0 nguyên bản (CTC–Levenshtein) | 0,6497 / 0,5468 / 0,5938 | 0,6655 / 0,5465 | 0,6331 / 0,5752 | 0,5130 / 0,4322 | 1,4314 |
| Held-6 (802 / 6 / 26.347) | Conformer 18K | 0,6395 / 0,7125 / 0,6740 | 0,6365 / 0,6899 | 0,6446 / 0,8039 | 0,6579 / 0,6410 | 2,2905 |
| EpaDB TEST (1.266 / 20 / 20.915) | Koel0 nguyên bản (CTC–Levenshtein) | 0,7237 / 0,6468 / 0,6831 | 0,7383 / 0,6810 | 0,6400 / 0,5229 | 0,5944 / 0,3664 | 0,8412 |
| EpaDB TEST (1.266 / 20 / 20.915) | Conformer 18K | 0,6605 / 0,7346 / 0,6956 | 0,6746 / 0,7798 | 0,5595 / 0,5839 | 0,5618 / 0,3425 | 1,2946 |
| SAA-27 (27 / 27 / 5.994) | Koel0 nguyên bản (CTC–Levenshtein) | 0,4236 / 0,3723 / 0,3963 | 0,4174 / 0,3490 | 0,4269 / 0,6416 | 0,4762 / 0,1935 | 19,1111 |
| SAA-27 (27 / 27 / 5.994) | Conformer 18K | 0,4133 / 0,4644 / 0,4374 | 0,4164 / 0,4513 | 0,3839 / 0,7457 | 0,5231 / 0,2194 | 25,8148 |
| Tự phát (109 / 18 / 7.494) | Koel0 nguyên bản (CTC–Levenshtein) | 0,7165 / 0,5784 / 0,6401 | 0,7608 / 0,5573 | 0,6383 / 0,6726 | 0,5000 / 0,4426 | 2,9266 |
| Tự phát (109 / 18 / 7.494) | Conformer 18K | 0,6177 / 0,6427 / 0,6299 | 0,6616 / 0,6460 | 0,5161 / 0,6573 | 0,4915 / 0,4754 | 4,8899 |
| Tự phát H6 (24 / 5 / 1.794) | Koel0 nguyên bản (CTC–Levenshtein) | 0,7330 / 0,5841 / 0,6502 | 0,7847 / 0,5499 | 0,6260 / 0,7264 | 0,6667 / 0,5000 | 3,1667 |
| Tự phát H6 (24 / 5 / 1.794) | Conformer 18K | 0,6300 / 0,6422 / 0,6360 | 0,6801 / 0,6471 | 0,4964 / 0,6509 | 0,6250 / 0,5000 | 5,4583 |

*Ghi chú: $P$, $R$ và micro-$F_1$ tính trên thang [0; 1]; FA/bản thu đếm số cảnh báo giả tại các vị trí không có lỗi tham chiếu (tương ứng FA/câu trên Held-6 và EpaDB TEST; còn SAA-27 gồm các bản đọc đoạn văn trung bình 222 âm mỗi bản). Tập Tự phát H6 là tập con tách riêng người nói thuộc tập Tự phát 109 bản, không cộng dồn; riêng EpaDB TEST chấm trên 19.983 âm đích rõ nhãn sau khi loại 932 âm đích và 17 khe chưa rõ nhãn.*

Trên Held-6, Conformer 18K phát hiện đúng 175 trong 273 lỗi chèn âm (so với 118/273 của Koel0 nguyên bản), đưa $F_1$ chèn âm từ 0,4692 lên 0,6494 và nâng micro-$F_1$ lên 0,6740. Trên EpaDB TEST (sau khi loại 932 âm đích và 17 khe chưa rõ nhãn, còn 19.983 âm đích rõ nhãn), ưu thế micro-$F_1$ của Conformer (0,6956 so với 0,6831) đến chủ yếu từ độ thu hồi cao ở nhóm thay âm vốn chiếm tới 84,38% tổng số lỗi tham chiếu (4.056 trong 4.807 lỗi). Tuy nhiên, độ thu hồi lỗi chèn trên 292 vị trí chèn của EpaDB TEST lại thấp hơn Koel0 nguyên bản (0,3425 so với 0,3664), làm Macro-SOI giảm nhẹ xuống 0,5734 so với 0,5791. Ràng buộc khống chế cảnh báo giả trong quá trình hiệu chỉnh ngưỡng có thể đã góp phần thu hẹp độ thu hồi chèn âm trên tập này, song cần đối chiếu trực tiếp điều kiện có và không có ràng buộc để khẳng định.

Trên 192 câu bản ngữ sạch TIMIT Core (6.374 âm đích), đánh giá trực tiếp trên tín hiệu gốc xác nhận mức giảm 95,2% cảnh báo giả: từ 890 cảnh báo của Koel0 nguyên bản (779 âm đích và 111 khe; 4,6354 FA/câu) xuống còn 43 cảnh báo của Conformer 18K (39 âm đích và 4 khe; 0,2240 FA/câu). Ngược lại, trên lời nói tự phát, độ chính xác cảnh báo của Conformer 18K thấp hơn Koel0 nguyên bản (từ 0,7165 xuống 0,6177 trên toàn tập và từ 0,7330 xuống 0,6300 trên Tự phát H6), khiến micro-$F_1$ thấp hơn ở cả toàn tập 109 bản (0,6299 so với 0,6401) lẫn tập con 24 bản tách riêng Tự phát H6 (0,6360 so với 0,6502, chênh lệch −1,41 điểm phần trăm tính từ giá trị chưa làm tròn); cần lưu ý toàn tập 109 bản bao gồm 85 bản thuộc nhóm người nói tập phát triển. Các chỉ số đánh giá trực tiếp từ tín hiệu âm thanh gốc khớp rất sát với bước lựa chọn mô hình ở Bảng 4.4 (chênh lệch 0,0002–0,0006 ở micro-$F_1$ trên ba tập lời đọc, 0,0018 trên Tự phát H6 và 1 cảnh báo trên 192 câu TIMIT Core); tuy vậy, phép kiểm này khẳng định tính nhất quán của quy trình suy luận trên cùng dữ liệu chứ không đóng vai trò xác nhận độc lập trên dữ liệu mới.

### 4.3.3. Sai số định vị và sai số phân loại lỗi

Hình 4.1 đặt kết quả $F_1$ từng loại lỗi ở bước lựa chọn mô hình bên cạnh ma trận nhầm lẫn của Conformer 18K khi đánh giá trực tiếp trên 802 câu Held-6 (26.347 âm đích và 27.149 khe chèn; số khe nhiều hơn số âm đích đúng 802 vì mỗi câu có thêm một khe biên).

![Điểm F1 của Koel0 nguyên bản (CTC–Levenshtein), BiGRU 18K và Conformer 18K cùng ma trận nhầm lẫn của Conformer tại âm đích và khe chèn](assets/fig4_1_soi_confusion_breakdown.png)

**Hình 4.1.** So sánh chỉ số $F_1$ giữa các cấu hình chẩn đoán âm vị và ma trận nhầm lẫn của Conformer 18K trên L2-ARCTIC Held-6

*Nguồn: Nhóm tác giả tổng hợp từ kết quả thực nghiệm trên 802 câu Held-6.*

Phân rã ma trận nhầm lẫn trên Hình 4.1 làm rõ cơ chế tạo ra sự khác biệt giữa tiêu chuẩn chẩn đoán đầy đủ và tiêu chuẩn định vị lỗi. Trong tổng số 5.736 cảnh báo của Conformer 18K, có 3.668 dự đoán đúng cả vị trí lẫn loại lỗi (2.579 S, 914 O và 175 I) và 231 trường hợp định vị đúng âm có lỗi nhưng nhầm lẫn giữa thay âm và bỏ âm (S↔O). Theo tiêu chuẩn chẩn đoán đầy đủ, mỗi trường hợp nhầm loại vừa làm tăng dương tính giả ($\mathrm{FP}=1.837+231=2.068$, trong đó 1.837 là cảnh báo tại vị trí không có lỗi dùng để tính FA/bản thu (tương ứng FA/câu trên Held-6) ở Bảng 4.6) vừa làm tăng âm tính giả ($\mathrm{FN}=1.249+231=1.480$), dẫn tới micro-$F_1$ theo Công thức (4.1):

$$
F_{1,\mathrm{micro}}=\frac{2\,\mathrm{TP}}{2\,\mathrm{TP}+\mathrm{FP}+\mathrm{FN}}=\frac{2\times 3.668}{2\times 3.668+2.068+1.480}\approx 0{,}6740. \tag{4.1}
$$

Nếu chuyển sang tiêu chuẩn định vị (coi 231 ca nhầm S↔O là đúng vị trí cần sửa), $F_1$ định vị tăng lên 0,7165 khi tính cả âm đích lẫn khe chèn. Riêng trên âm đích để đối chiếu trực tiếp với CTC-GOP (3.724 phát hiện đúng trong 5.470 cảnh báo và 4.875 lỗi tham chiếu), $F_1$ nhị phân đạt $2\times 3.724/(5.470+4.875)\approx 0{,}7200$. Trên tập các âm đọc đúng (21.472 âm), hướng sai phổ biến nhất là phát cảnh báo giả dạng thay âm (1.388 ca C→S so với 358 ca C→O). Ở nhóm lỗi bỏ âm, dù độ thu hồi vượt 80%, chỉ khoảng hai phần ba số cảnh báo bỏ âm khớp nhãn tham chiếu; do đó, giao diện luyện đọc nên hiển thị gợi ý nghe lại thay vì kết luận cứng nhắc từ một cảnh báo đơn lẻ.

### 4.3.4. Kết quả phát hiện lỗi nhị phân trên âm đích so với CTC-GOP

Khi mục tiêu phản hồi chỉ dừng ở việc chỉ ra từ hoặc âm vị cần nghe lại mà chưa phân biệt thay âm với bỏ âm, hai lớp S và O được gộp thành lớp có lỗi trên âm đích để đối chiếu Conformer 18K với nhánh CTC-GOP của Koel0 nguyên bản [3] (Công thức (2.1)). Trong phép quy đổi nhị phân của Conformer trên âm đích, dự đoán S hoặc O tại vị trí mang nhãn S hoặc O tính là dương tính thật ($\mathrm{TP}$), dự đoán S hoặc O tại vị trí đúng tính là dương tính giả ($\mathrm{FP}$), và dự đoán C tại vị trí S hoặc O tính là âm tính giả ($\mathrm{FN}$). Các khe chèn được bỏ qua ở cả hai phương pháp vì CTC-GOP không ra quyết định tại khe. Bảng 4.7 trình bày kết quả trên bốn tập có nhãn lỗi (EpaDB TEST giữ 19.983 âm rõ nhãn), còn tập bản ngữ TIMIT Core được báo cáo riêng theo FA/câu.

**Bảng 4.7.** Phát hiện lỗi nhị phân trên âm đích của Koel0 nguyên bản (CTC-GOP) và Conformer 18K

| Tập dữ liệu | Âm đích | AP | ROC-AUC | $F_1$ mặc định | $F_1$ hậu nghiệm | FA/bản thu (CTC-GOP / Conformer) | $F_1$ Conformer |
| :--- | ---: | ---: | ---: | ---: | ---: | :---: | ---: |
| Held-6 | 26.347 | 0,6974 | 0,8804 | 0,4785 | 0,6436 | 0,3441 / 2,1771 | 0,7200 |
| EpaDB TEST | 19.983 | 0,7903 | 0,9160 | 0,6209 | 0,7179 | 0,3112 / 1,2330 | 0,7450 |
| SAA-27 | 5.994 | 0,4437 | 0,7994 | 0,3312 | 0,4909 | 7,9630 / 24,6667 | 0,4993 |
| Tự phát H6 | 1.794 | 0,7967 | 0,9041 | 0,5237 | 0,7308 | 0,6667 / 5,2083 | 0,7659 |

*Ghi chú: Các cột AP đến $F_1$ hậu nghiệm thuộc nhánh CTC-GOP của Koel0 nguyên bản (ngưỡng mặc định −1,5; $F_1$ hậu nghiệm chọn điểm tối ưu trong 161 ngưỡng trên chính tập kiểm thử). Cột FA/bản thu đối chiếu CTC-GOP mặc định với Conformer 18K trên cùng phạm vi âm đích (tương ứng FA/câu trên Held-6 và EpaDB TEST; còn SAA-27 và Tự phát H6 tính theo từng bản thu).*

Hai chỉ số xếp hạng không phụ thuộc ngưỡng là AP và ROC-AUC cho thấy CTC-GOP vẫn có khả năng xếp hạng âm lỗi trước âm đúng tương đối tốt, nhưng rất nhạy với lựa chọn ngưỡng quyết định. Tại ngưỡng mặc định −1,5 trên Held-6, CTC-GOP chỉ phát 1.896 cảnh báo (1.620 đúng, 276 cảnh báo giả; $P=0{,}8544$), giúp giảm đáng kể số lượt nghe lại giả nhưng lại bỏ sót tới 3.255 trong 4.875 lỗi ($R=0{,}3323$). Tương tự, trên EpaDB TEST và Tự phát H6, độ thu hồi ở ngưỡng mặc định lần lượt chỉ đạt 0,4895 và 0,3662 (trên Tự phát H6 chỉ phát 16 cảnh báo giả nhưng bỏ sót 315/497 lỗi), chứng tỏ việc không xuất hiện cảnh báo ở điểm vận hành chặt không đồng nghĩa với phát âm chính xác.

Khi quét hậu nghiệm 161 ngưỡng từ −6 đến 2 (bước 0,05) trực tiếp trên từng tập kiểm thử, ngưỡng tối ưu dịch chuyển mạnh theo ngữ liệu (0,90 trên Held-6, 1,05 trên EpaDB TEST, 1,65 trên SAA-27 và 1,85 trên Tự phát H6). Phép chọn ngưỡng hậu nghiệm này giúp CTC-GOP thu hẹp khoảng cách $F_1$ với Conformer từ 24,15 xuống 7,64 điểm phần trăm trên Held-6 và còn 0,84 điểm phần trăm trên SAA-27. Tuy nhiên, đây chỉ là ước lượng hậu nghiệm mang tính lạc quan trên chính tập kiểm thử; một phép đối chứng công bằng giữa hiệu chỉnh ngưỡng CTC-GOP và Conformer cần cố định ngưỡng của cả hai trên cùng tập hiệu chỉnh trước khi đo trên người nói mới. Trên 192 câu bản ngữ TIMIT Core (6.374 âm đích), CTC-GOP mặc định phát 395 cảnh báo giả (2,0573 FA/câu), cao gấp hơn mười lần mức 39 cảnh báo tại âm đích của Conformer 18K (0,2031 FA/câu; tổng cộng 43 cảnh báo hay 0,2240 FA/câu nếu tính thêm bốn cảnh báo khe).

### 4.3.5. Sai số theo loại lỗi, người nói và âm vị trên Held-6 và SAA-27

So sánh trực tiếp ma trận nhầm lẫn trên Held-6 giữa Koel0 nguyên bản (CTC–Levenshtein) với Conformer 18K (ma trận của Conformer 18K trình bày tại Hình 4.1) cho thấy hai hướng cải thiện chính ở âm đích. Thứ nhất, Conformer giảm 657 lỗi bị bỏ sót (S→C giảm từ 1.516 xuống 1.013 trong 3.738 lỗi thay âm; O→C giảm từ 292 xuống 138 trong 1.137 lỗi bỏ âm). Thứ hai, số trường hợp nhầm lẫn giữa hai loại lỗi S↔O giảm 139 ca (từ 370 xuống 231, gồm S→O giảm từ 179 xuống 146 và O→S giảm từ 191 xuống 85). Nhờ đó, tổng số chẩn đoán đúng loại tăng thêm 796 trường hợp (S đúng tăng từ 2.043 lên 2.579 và O đúng tăng từ 654 lên 914).

Tuy nhiên, cải thiện về độ thu hồi đi kèm sự đánh đổi rõ trên các vị trí phát âm đúng của người học. Trên 21.472 âm đúng của Held-6, số cảnh báo giả của Conformer tăng thêm 710 trường hợp (C→S tăng từ 836 lên 1.388 và C→O tăng từ 200 lên 358). Tại các khe chèn, mô hình đạt cải thiện đồng thời cả hai chiều: số lỗi chèn phát hiện đúng tăng thêm 57 (từ 118 lên 175) trong khi số cảnh báo giả giảm 21 (từ 112 xuống 91). Vì hệ quả của việc bỏ sót một lỗi phát âm so với việc yêu cầu người học nghe lại một âm đọc đúng phụ thuộc vào mục tiêu luyện tập, không thể trừ thẳng hai số đếm này để kết luận lợi ích sư phạm khi chưa có thực nghiệm đánh giá trực tiếp cùng người học.

Bảng 4.8 phân rã hiệu năng của Conformer 18K trên người nói tiếng Việt (tại Held-6 và SAA-27) cùng hai âm vị tiêu biểu (/R/ và /OW/) trên toàn tập Held-6 nhằm khảo sát mức độ ổn định theo người nói và loại âm.

**Bảng 4.8.** Phân tích hiệu năng của Conformer 18K theo nhóm người nói tiếng Việt và theo hai âm vị tiêu biểu trên Held-6

| Phạm vi phân tích | Quy mô mẫu | Độ chính xác cảnh báo ($P$) | Độ thu hồi ($R$) | Điểm $F_1$ | Nhận xét chính |
| :--- | :--- | ---: | ---: | ---: | :--- |
| Người nói tiếng Việt trên Held-6 (HQTV, toàn bộ S/O/I) | 149 câu (4.996 âm đích) | 0,7431 | 0,7768 | 0,7595 | Hiệu năng cao nhất trong các phân nhóm khảo sát; riêng nhóm bỏ âm đạt $P=0{,}7601$, $R=0{,}8674$, $F_1=0{,}8102$ |
| Gộp 3 người nói tiếng Việt trên SAA-27 (toàn bộ S/O/I) | 3 bản (666 âm đích) | 0,4867 | 0,6145 | 0,5432 | Biến thiên cá nhân từ 0,4965 đến 0,5960; riêng bỏ âm đạt $R=0{,}8571$ nhưng $P=0{,}4719$ ($F_1=0{,}6087$) |
| Phụ âm /R/ trên 6 người Held-6 (xét S và O) | 1.094 vị trí | 0,6952 | 0,6329 | 0,6626 | 219 đúng loại, 96 dương tính giả và 127 lỗi chưa nhận đúng (cả hai đều gồm các ca nhầm loại S↔O) |
| Nguyên âm đôi /OW/ trên 6 người Held-6 (xét S và O) | 431 vị trí | 0,3989 | 0,7143 | 0,5119 | Nhận đúng 75/105 lỗi nhưng phát 188 cảnh báo (113 dương tính giả, gồm 1 ca nhầm S→O) |

*Ghi chú: Nhóm ba người nói tiếng Việt trên SAA-27 được cộng gộp số đếm (110 TP, 116 FP và 69 FN theo loại lỗi, trong đó 13 trường hợp nhầm S↔O tính đồng thời vào FP và FN) trước khi tính $P$, $R$ và $F_1$ thay vì lấy trung bình cộng vì mật độ lỗi khác nhau giữa từng người; điểm $F_1$ cá nhân lần lượt là 0,5960, 0,4965 và 0,5310.*

Dữ liệu ở Bảng 4.8 cho thấy độ tin cậy cảnh báo biến thiên mạnh theo cả tập dữ liệu lẫn loại âm vị. Giữa người nói tiếng Việt trên Held-6 (HQTV) và nhóm ba người nói tiếng Việt trên SAA-27, độ thu hồi lỗi bỏ âm đều vượt 0,85 nhưng độ chính xác cảnh báo giảm từ 0,7601 xuống còn 0,4719 (chưa tới một nửa cảnh báo khớp nhãn tham chiếu). Vì hai bộ dữ liệu khác nhau đồng thời về người nói, ngữ liệu và số câu mỗi người, không thể suy rộng kết quả của một người nói đơn lẻ cho toàn bộ người học Việt Nam, cũng chưa có bằng chứng gán kết quả này cho 2.065 đoạn giọng Việt trong tập huấn luyện khi chưa thực hiện thí nghiệm loại bỏ dữ liệu có kiểm soát. Tương tự, trên nguyên âm đôi /OW/, độ chính xác cảnh báo ($P$) chỉ đạt 0,3989 tại điểm vận hành hiện tại, cho thấy tỷ lệ cảnh báo giả cao nhưng chưa xác định được nguyên nhân âm học cụ thể.

Các phát hiện về sai số này định hướng trực tiếp ba nguyên tắc trình bày phản hồi trên giao diện luyện đọc (Hình 3.4), dù tác động sư phạm thực tế vẫn cần kiểm chứng với người học. Thứ nhất, giao diện hiển thị lời nhắc nghe lại đối chiếu thay vì khẳng định dứt khoát người học đọc sai, xuất phát từ tỷ lệ nhầm 6,46% C→S, 1,67% C→O trên Held-6 và độ chính xác cảnh báo 0,3989 ở âm /OW/. Thứ hai, vị trí nghi vấn luôn được neo trong ngữ cảnh toàn bộ từ để người học tự lắng nghe (chẳng hạn âm cuối âm tiết /d/ trong từ *Hardly*), do độ chính xác cảnh báo bỏ âm dao động rộng giữa hai tập dữ liệu. Thứ ba, giao diện dùng đường nét đứt tách biệt các vị trí bất định và loại chúng khỏi wPER, đồng thời vẫn giữ các vị trí đồng nhất trong từ đa biến thể cùng độ dài (chiếm 352.857 trong 1.977.605 âm đủ điều kiện trên kho IELTS ở Mục 4.4).

### 4.3.6. Đối chiếu giao thức với các nghiên cứu trước

Bảng 4.9 đặt kết quả của Langfens cạnh sáu công trình MDD tiêu biểu giai đoạn 2021–2024. Vì các nghiên cứu sử dụng đơn vị dự đoán, tiêu chuẩn khớp lỗi, cách phân chia người nói và nguồn dữ liệu phụ trợ khác nhau, bảng này phục vụ đối chiếu bối cảnh giao thức chứ không nhằm xếp hạng trực tiếp bằng một chỉ số duy nhất.

**Bảng 4.9.** Đối chiếu giao thức của Langfens với các công trình MDD giai đoạn 2021–2024

| Công trình | Phương pháp và dữ liệu | Kết quả và phạm vi đối chiếu |
| :--- | :--- | :--- |
| Xu và cộng sự (2021) [36] | Phân loại đoạn âm vị bằng wav2vec 2.0 trên L2-ARCTIC | $F_1$ nhị phân 0,610, chưa tách riêng S, O và I |
| Peng và cộng sự (2021) [37] | Nhận dạng chuỗi âm bằng CTC trên 6 người thuộc L2-ARCTIC | $F_1$ 0,6044 có sử dụng thêm dữ liệu TIMIT |
| Yang và cộng sự (2022) [38] | Học bán giám sát bằng nhãn giả trên wav2vec 2.0 bản cơ sở | $F_1$ 0,5616 trên lời nói tiếng Anh ngoại ngữ |
| Ryu và cộng sự (2023) [39] | Học đa nhiệm dự đoán điểm và lỗi âm vị trên SpeechOcean762 | Mức tăng $F_1$ trung bình 0,004 so với mô hình đơn nhiệm |
| Vidal và cộng sự (2023) [40] | Phát hiện trực tiếp lỗi âm vị trên EpaDB và L2-ARCTIC | Đánh giá theo đường cong và chi phí quyết định từng âm |
| Shahin và Ahmed (2024) [41] | Dự đoán 35 thuộc tính âm vị và cấu âm trên L2-ARCTIC | Đánh giá sai lệch ở cấp thuộc tính cấu âm |
| Langfens | Koel0–Conformer trên chuỗi âm đích cho trước | Micro-$F_1$ chẩn đoán S/O/I (đánh giá trực tiếp trên tín hiệu âm thanh gốc) đạt 0,6740 trên Held-6 và 0,6956 trên EpaDB TEST |

Bên cạnh khác biệt về kiến trúc và tập con đánh giá tại Bảng 4.9, việc có sẵn văn bản đọc mẫu cũng tạo ra nguồn sai số hoàn toàn khác so với bài toán suy chuỗi đích từ lời nói tự do. Trong 50 lượt đối chứng thay đổi chủ động 279 âm vị tham chiếu trên các câu tiếng Anh bản ngữ, Conformer 18K phát cảnh báo tại 267 trong 279 vị trí bị đổi và chỉ phát cảnh báo giả tại 6 trong 1.372 vị trí âm đích giữ nguyên. Kết quả này khẳng định bộ phân loại bám sát sự sai khác giữa tín hiệu âm học và chuỗi tham chiếu; đồng thời cũng cảnh báo rằng bất kỳ sai lệch nào ở khâu chép lời tự động trong chế độ nói tự do đều có thể chuyển thẳng thành cảnh báo giả.

## 4.4. Tương quan với điểm phát âm trong bài thi thử IELTS Speaking

### 4.4.1. Nguồn điểm tham chiếu và đơn vị quan sát

Trước khi bước sang kho bài thi thử IELTS tự do, nhóm tác giả đánh giá mức tương quan ban đầu trên 2.500 câu đọc của 125 người trong tập SpeechOcean762 TEST [12]. Kết quả cho thấy tương quan hạng Spearman [30] giữa mật độ cảnh báo wPER và điểm chính xác phát âm cấp câu (*Accuracy*) đạt $\rho=-0{,}5793$. Tuy nhiên, đây là điểm độ chính xác trên câu đọc ngắn chứ không phải điểm IELTS, đồng thời chưa thể loại trừ khả năng mô hình nền Koel0 đã tiếp xúc với kho dữ liệu này trong quá trình tinh chỉnh.

Trong bối cảnh thi thử IELTS Speaking tự do, thí sinh tự chọn từ vựng, có nhiều đoạn ngập ngừng và bản ghi thường bao gồm cả giọng giám khảo. Khi không có nhãn âm vị thủ công, mục tiêu khảo sát ngoài miền là kiểm tra liệu các bài nói có mật độ cảnh báo âm vị cao hơn có xu hướng nhận điểm phát âm tham chiếu thấp hơn hay không.

Từ danh sách 500 video thi thử công khai ban đầu, nhóm tác giả thu thập được 487 bản ghi hợp lệ (gồm 392 bản đủ ba phần thi, 83 bản có hai phần và 12 bản có một phần; không nội suy dữ liệu thiếu). Do một thí sinh có thể xuất hiện trong nhiều video khác nhau, đơn vị phân tích của toàn bộ mục này là *bản ghi* thay vì số thí sinh độc lập. Nhóm tác giả rà soát các nhận xét bằng lời về phát âm kết hợp sàng lọc bán tự động và đối chiếu nguyên văn (loại bỏ mọi điểm minh họa, giả định, điểm tổng thể hoặc nhận xét tự mâu thuẫn), thu được 93 bản ghi thuộc 14 kênh có điểm Pronunciation tham chiếu $S_{\mathrm{pron}}$. Tập này gồm 87 điểm đơn và 6 giá trị lấy trung điểm của khoảng điểm; quy trình trích xuất chưa có hai người gán nhãn độc lập kiểm tra chéo.

Song song đó, điểm Speaking tổng thể $S_{\mathrm{tot}}$ được trích xuất nhất quán từ hồ sơ mô tả video cho 412 bản ghi (trong 21 bản có đồng thời điểm tổng trong phần nhận xét chi tiết, có 3 trường hợp chênh lệch với hồ sơ video). Phân rã tổ hợp dữ liệu điểm trên toàn bộ 487 bản ghi cho thấy: 88 bản có đầy đủ cả $S_{\mathrm{pron}}$ và $S_{\mathrm{tot}}$, 5 bản chỉ có $S_{\mathrm{pron}}$, 324 bản chỉ có $S_{\mathrm{tot}}$ và 70 bản không có điểm tham chiếu. Toàn bộ 487 bản ghi được dùng để khảo sát độ phủ âm vị và phân phối wPER, còn từng phép đo tương quan chỉ thực hiện trên đúng nhóm bản ghi có điểm tương ứng.

### 4.4.2. Độ phủ âm vị và mật độ cảnh báo theo bản ghi

Quy trình đánh giá ngoài miền trên kho bài thi thử gồm bốn chặng nối tiếp. Ở chặng đầu tiên, 1.354 phần thi từ 487 bản ghi (tổng thời lượng 89,80 giờ) được cắt tại các khoảng lặng tự nhiên thành 2.820 cửa sổ âm thanh phù hợp giới hạn xử lý của mô hình nhận dạng. Ở chặng thứ hai, mô hình Whisper large-v3 [1] chép lời kèm mốc thời gian và độ tin cậy của từng đoạn, sau đó dựng chuỗi âm đích tiếng Anh Mỹ thông qua CMUdict [47] và eSpeak NG [15]; các sai sót chép lời do giọng vùng miền, ngập ngừng hoặc chất lượng thu âm có thể làm lệch chuỗi tham chiếu ngay từ bước này. Ở chặng thứ ba, hệ thống vận hành Koel0 (với cửa sổ nội bộ 12 giây ở Mục 4.1.2) và Conformer 18K để chẩn đoán S/O/I, đồng thời loại các vị trí bất định và chưa đánh giá được. Ở chặng cuối cùng, hệ thống tổng hợp độ phủ $q$ và mật độ cảnh báo wPER cấp bản ghi theo Công thức (2.4).

Trong 51.084 đoạn lời nói được chép lời, hệ thống phân tích thành công 50.670 đoạn. Trong 414 đoạn không phân tích được, 231 đoạn chứa từ không hỗ trợ chuyển sang bảng âm vị ARPAbet nên không đóng góp vào mẫu số tổng. Còn lại 183 đoạn (gồm 172 đoạn có độ tin cậy nhận dạng thấp, 6 đoạn lệch tham chiếu và 5 đoạn lỗi căn chỉnh hoặc suy luận) vẫn giữ nguyên số âm đích đã dựng trong mẫu số tổng 2.380.644 âm, nhưng bị loại khỏi tập 1.977.605 âm đủ điều kiện và không tính là phát âm đúng. Ba ngữ cảnh sử dụng áp dụng các điều kiện khai thác kết quả khác nhau: đánh giá ngoại tuyến tính wPER ngay khi $M>0$, luồng hỗ trợ luyện nói chỉ chuyển tóm tắt âm học sang mô hình ngôn ngữ khi báo cáo hợp lệ và đạt $q\ge 0{,}25$ (toàn bộ 2.820 cửa sổ đều vượt ngưỡng này), còn giao diện người học chỉ hiển thị chỉ số định lượng khi báo cáo hoàn tất và hợp lệ.

Khi tổng hợp ở cấp độ bản ghi, nhóm tác giả cộng dồn số âm đủ điều kiện $M$ cùng tổng số cảnh báo $\hat S$, $\hat O$ và $\hat I$ qua mọi cửa sổ của cùng bản ghi rồi mới áp Công thức (2.4) với bộ trọng số $(1{,}0; 1{,}25; 0{,}75)$, tránh trường hợp một cửa sổ ngắn chi phối ngang một phần trả lời dài. Trên toàn kho 487 bản ghi, độ phủ tổng hợp đạt $q=1.977.605/2.380.644=0{,}8307$ (tính trên mẫu số đã loại 231 đoạn không chuyển được sang ARPAbet). Từ 219.019 cảnh báo thay âm, 197.496 cảnh báo bỏ âm và 45.515 cảnh báo chèn âm, mật độ cảnh báo gộp toàn kho đạt $\mathrm{wPER}=0{,}2528$, còn trung vị theo từng bản ghi là 0,2421. Phân tích độ nhạy với bộ trọng số cho thấy nếu thay bằng trọng số đều $(1{,}0; 1{,}0; 1{,}0)$, tương quan Spearman gần như không đổi (−0,4514 trên 93 bản và −0,7311 trên 71 bài thi liên tục ở Mục 4.4.3); chiều tương quan nghịch cũng giữ nguyên khi tăng trọng số bỏ âm lên 1,5 hoặc chèn âm lên 1,25, song chưa có bằng chứng cho phép xem bộ trọng số mặc định là tối ưu đối với người học.

### 4.4.3. Ảnh hưởng của định dạng ghi âm và kênh thu

Khảo sát trên 93 bản ghi có điểm phát âm tham chiếu $S_{\mathrm{pron}}$ (đến từ 14 kênh khác nhau về chất lượng micro và phân bố trình độ thí sinh) cho thấy bản ghi không đồng nhất về định dạng biên tập. Phân tầng hậu nghiệm sau khi quan sát kết quả gộp tách 93 bản này thành hai nhóm: 71 bài thi diễn ra liên tục (phần nhận xét nằm ở cuối video) và 22 video thuộc một kênh duy nhất có lời bình luận xen kẽ ngay sau từng câu trả lời của thí sinh. Kênh này đồng thời có 1 bài thi liên tục trong nhóm 71 bài, nên trên toàn tập đóng góp 23 bản vào 5 kênh đủ biến thiên gồm 81 bản. Để đánh giá mức độ ảnh hưởng của khác biệt giữa các kênh, khóa luận tính thêm tương quan nội kênh có trọng số $\rho_{\mathrm{in}}$ theo Công thức (2.5) và đối chiếu với phép tổng hợp sau biến đổi Fisher-$z$ (Bảng 4.10; các hàng trong bảng có thể giao nhau trên kho 487 bản nên không cộng dồn).

**Bảng 4.10.** Tương quan giữa wPER và điểm thi thử theo nguồn điểm, định dạng ghi âm và cách tổng hợp

| Điều kiện xét | Nguồn điểm | Số bản có điểm / số bản xét | Spearman $\rho$ | Cách tổng hợp |
| :--- | :---: | :---: | ---: | :--- |
| Toàn bộ kho bản ghi có điểm tổng | $S_{\mathrm{tot}}$ | 412/487 | −0,4404 | Gộp bản ghi |
| Toàn bộ bản ghi có điểm phát âm bằng lời | $S_{\mathrm{pron}}$ | 93/93 | −0,4467 | Gộp bản ghi |
| Năm kênh có đủ biến thiên trên toàn tập | $S_{\mathrm{pron}}$ | 81/81 | −0,4422 | Trung bình nội kênh có trọng số ($\rho_{\mathrm{in}}$) |
| Thi thử liên tục có điểm phát âm (hậu nghiệm) | $S_{\mathrm{pron}}$ | 71/71 | −0,7166 | Gộp bản ghi |
| Ba kênh đủ điều kiện Fisher-$z$ ($n_h \ge 4$) trong nhóm thi liên tục | $S_{\mathrm{pron}}$ | 55/55 | −0,5597 | Trung bình nội kênh có trọng số $\rho_{\mathrm{in}}$ (Fisher-$z$: −0,5612) |
| Video bình luận xen kẽ (một kênh, hậu nghiệm) | $S_{\mathrm{pron}}$ | 22/22 | +0,0461 | Gộp bản ghi |

Kết quả trên Bảng 4.10 cho thấy sự chênh lệch rất lớn giữa hai định dạng ghi âm. Trên 71 bài thi diễn ra liên tục, hệ số tương quan hạng Spearman đạt −0,7166 với KTC 95% [−0,8293; −0,5611] (nếu loại 6 bản dùng trung điểm khoảng điểm, 65 bản có điểm đơn đạt −0,6888). Khi chuyển sang tổng hợp nội kênh trên nhóm thi liên tục để kiểm soát khác biệt giữa các kênh, mười kênh chỉ có 1–2 bản (dưới ngưỡng $n_h\ge 3$ để loại các trường hợp tương quan không xác định hoặc mặc nhiên bằng $\pm 1$ khi chỉ có hai quan sát phân biệt). Nếu áp dụng ngưỡng $n_h\ge 3$ (4 kênh, 58 bản), trung bình nội kênh có trọng số $\rho_{\mathrm{in}}$ đạt −0,5825, song kênh thứ tư chỉ có 3 bản ghi mang tương quan bằng −1 khiến trọng số Fisher-$z$ ($w_h=n_h-3$) bằng 0 và giá trị biến đổi không hữu hạn. Khi áp dụng điều kiện trọng số dương $n_h\ge 4$ (3 kênh gồm 35, 12 và 8 bản, tổng 55 bản), cả ba kênh đều có tương quan nghịch (lần lượt −0,5334, −0,4771 và −0,7991); trên cùng 55 bản này, tương quan gộp đạt −0,6957 trong khi trung bình có trọng số $\rho_{\mathrm{in}}$ (−0,5597) và tổng hợp Fisher-$z$ (−0,5612) gần như trùng khớp và có trị tuyệt đối nhỏ hơn mức gộp.

Ngược lại, trên 22 video có lời bình luận xen kẽ, tương quan gần bằng 0 ($\rho=+0{,}0461$, KTC 95% [−0,3256; +0,4389]). Do nhóm này đồng thời tập trung trong một kênh duy nhất, có dải điểm hẹp hơn đáng kể (5,0–7,0 so với 4,0–9,0 ở nhóm thi liên tục) và mật độ cảnh báo wPER bị pha trộn bởi giọng người bình luận, dữ liệu hiện có chưa tách biệt được tác động riêng của từng yếu tố. Hai KTC 95% nêu trên được ước lượng bằng bootstrap phân vị theo bản ghi (10.000 lượt lấy mẫu) và chỉ mang ý nghĩa thăm dò vì chưa khử sự phụ thuộc giữa nhiều bản ghi của cùng thí sinh hoặc cùng kênh.

Hình 4.2 minh họa biểu đồ phân tán giữa wPER và điểm phát âm trên toàn bộ 93 bản ghi kèm phân phối wPER theo bốn nhóm điểm của 71 bài thi liên tục.

![Biểu đồ phân tán wPER theo điểm Pronunciation tham chiếu và biểu đồ hộp phân phối theo bốn nhóm điểm](assets/fig4_2_wper_band_scatter_boxplot.png)

**Hình 4.2.** Quan hệ giữa wPER và điểm phát âm trên 93 bản ghi và phân phối wPER theo nhóm điểm của 71 bài thi liên tục

*Nguồn: Nhóm tác giả tổng hợp từ dữ liệu thực nghiệm ngoài miền của khóa luận.*

Quan sát Hình 4.2 cho thấy trung vị wPER giảm dần đều qua bốn nhóm điểm của 71 bài thi liên tục (0,3711 → 0,3090 → 0,2265 → 0,1896), với hệ số tương quan tuyến tính Pearson $r=-0{,}6677$ ($R^2=0{,}45$) trên 71 bài này. Đối với tương quan Spearman gộp $\rho=-0{,}4467$ trên toàn bộ 93 bản ghi ở chú thích Hình 4.2, phép kiểm hai phía theo xấp xỉ Student với 91 bậc tự do cho $p<0{,}0001$, nhưng chỉ mang tính thăm dò do giả định độc lập giữa các bản ghi. Dù xu hướng chung rõ ràng, độ phân tán trong cùng một nhóm điểm lại rất lớn: chẳng hạn có một bản ghi đạt mức điểm 8,0 nhưng vẫn ghi nhận wPER bằng 0,4581, cao hơn cả giá trị lớn nhất (0,4305) của nhóm điểm thấp nhất. Sự chồng lấn này cho thấy chưa đủ cơ sở để sử dụng riêng wPER nhằm dự đoán điểm phát âm của từng thí sinh.

Để kiểm tra xem phần nhận xét của giám khảo ở cuối bài thi có làm méo kết quả nhóm thi liên tục hay không (có 8 trong 71 bài xuất hiện phần chồng lấn trên 20 giây), nhóm tác giả phân tích độ nhạy bằng cách loại bỏ dần phần cuối. Khi loại bỏ 19 cửa sổ nằm hoàn toàn sau mốc bắt đầu nhận xét, tương quan trên 71 bài thay đổi rất ít thành −0,7198 (trên 93 bản là −0,4428); nếu loại tiếp 8 cửa sổ cắt ngang mốc nhận xét, tương quan là −0,7298 (trên 93 bản là −0,4515). Như vậy, phần nhận xét cuối bài ít làm thay đổi xu hướng chính, song lời hỏi–đáp của giám khảo xen giữa các phần thi vẫn hiện diện trong tín hiệu đầu vào.

### 4.4.4. So sánh tương quan với điểm phát âm và điểm tổng

Để kiểm tra liệu mật độ cảnh báo âm vị phản ánh đặc thù tiêu chí phát âm mạnh hơn điểm nói tổng thể hay chỉ phản ánh năng lực nói chung của thí sinh, nhóm tác giả xét 88 bản ghi có đầy đủ cả hai điểm tham chiếu (gồm 66 bài thi liên tục). Hai chỉ báo âm học $X$ được đánh giá là mật độ cảnh báo có trọng số wPER (bao gồm khe chèn sau ngưỡng) và xác suất lỗi trung bình $\bar p$ trên các âm đích đủ điều kiện (không áp ngưỡng quyết định). Hiệu giữa hai tương quan phụ thuộc $\Delta\rho=\rho(X, S_{\mathrm{pron}})-\rho(X, S_{\mathrm{tot}})$ (giá trị âm biểu thị tương quan nghịch mạnh hơn với phát âm) được ước lượng qua 10.000 lượt bootstrap ghép cặp giữ nguyên từng bộ ba $(X, S_{\mathrm{pron}}, S_{\mathrm{tot}})$ [32]. Trong mỗi lượt, các quan sát đồng hạng nhận thứ hạng trung bình, KTC 95% xác định bằng nội suy tuyến tính tại phân vị 2,5% và 97,5%, còn trị số $p$ hai phía được tính theo phương pháp định tâm $p=(m+1)/(10.000+1)$ với $m$ là số mẫu thỏa $\lvert \Delta\rho^*-\Delta\rho\rvert\ge\lvert \Delta\rho\rvert$. Bảng 4.11 trình bày kết quả tính từ giá trị chưa làm tròn.

**Bảng 4.11.** So sánh hai tương quan phụ thuộc giữa chỉ báo âm vị với điểm phát âm và điểm nói tổng thể trên cùng bản ghi thi thử

| Mẫu xét | Chỉ báo $X$ | $\rho(X, S_{\mathrm{pron}})$ | $\rho(X, S_{\mathrm{tot}})$ | $\Delta\rho$ | KTC 95% của $\Delta\rho$ | $p$ hai phía |
| :--- | :---: | ---: | ---: | ---: | :---: | ---: |
| Toàn tập đủ hai điểm ($n=88$) | wPER | −0,3872 | −0,3500 | −0,0372 | [−0,1368; +0,0546] | 0,448 |
| Toàn tập đủ hai điểm ($n=88$) | $\bar p$ | −0,3738 | −0,3409 | −0,0329 | [−0,1326; +0,0593] | 0,500 |
| Thi liên tục đủ hai điểm ($n=66$) | wPER | −0,6758 | −0,6780 | +0,0021 | [−0,0927; +0,0906] | 0,961 |
| Thi liên tục đủ hai điểm ($n=66$) | $\bar p$ | −0,6531 | −0,6667 | +0,0137 | [−0,0785; +0,1026] | 0,758 |

*Ghi chú: KTC 95% và $p$ hai phía (chưa hiệu chỉnh) tính từ 10.000 lượt bootstrap ghép cặp [32]; tương quan Spearman giữa $S_{\mathrm{pron}}$ và $S_{\mathrm{tot}}$ đạt 0,8772 ($n=88$) và 0,8800 ($n=66$).*

Trên cả bốn phép kiểm ở Bảng 4.11, toàn bộ KTC 95% của $\Delta\rho$ đều chứa 0, mọi giá trị $p$ sau hiệu chỉnh Holm–Bonferroni [34] đều bằng 1,000, và kiểm định Steiger bổ trợ trên hệ số Pearson [35] cho kết quả nhất quán ($p$ dao động từ 0,6232 đến 0,7650). Do điểm phát âm và điểm nói tổng thể vốn có mức tương quan rất cao (0,8772 đến 0,8800) và phép lấy mẫu theo bản ghi chưa khử sự phụ thuộc theo thí sinh hoặc kênh, kết quả trên chỉ mang tính thăm dò và chưa chứng minh được rằng wPER hay $\bar p$ mang tính đặc hiệu riêng cho tiêu chí phát âm vượt trội so với trình độ nói tổng thể.

## 4.5. Tiểu kết Chương 4

Ba kết luận chính của câu hỏi nghiên cứu RQ1 được rút ra từ thực nghiệm. Thứ nhất, bổ sung bộ phân loại chuyên biệt Conformer 18K trên nền Koel0 cải thiện rõ micro-$F_1$ so với giải mã trực tiếp CTC–Levenshtein của Koel0 nguyên bản ở bước lựa chọn mô hình trên cả ba tập lời đọc: Held-6 (0,6738 so với 0,5938), EpaDB TEST (0,6954 so với 0,6831) và SAA-27 (0,4368 so với 0,3963), với toàn bộ KTC 95% nằm trên 0. Số cảnh báo giả mỗi câu trên tiếng bản ngữ TIMIT Core đồng thời giảm tương đối 95,1%. Kết quả ủng hộ sử dụng bộ phân loại chuyên biệt khi luyện đọc theo văn bản mẫu.

Thứ hai, ở tầng đối chứng kiến trúc trên cùng ngân hàng đặc trưng 18K, **giả thuyết H1 không được xác nhận**: micro-$F_1$ của Conformer 18K thấp hơn BiGRU 18K trên EpaDB TEST (0,6954 so với 0,6960), dù $F_1$ lỗi chèn âm trên Held-6 cao hơn 4,94 điểm phần trăm. Cả tám KTC 95% của chênh lệch micro-$F_1$ giữa Conformer 18K với BiGRU 18K và Interleaved 18K đều chứa 0. Vì vậy, lựa chọn Conformer cho chế độ luyện đọc theo mẫu cần lưu ý gia tăng cảnh báo giả trên âm đúng của người học; trên lời nói tự phát tách riêng (24 bản từ 5 người), Koel0 nguyên bản đạt điểm cao hơn nhưng KTC chứa 0 nên chưa đủ cơ sở kết luận.

Thứ ba, trên kho bài thi thử IELTS Speaking ngoài miền, wPER tương quan nghịch mức trung bình với điểm phát âm trên 93 bản ghi ($\rho=-0{,}4467$). Trong phân tích hậu nghiệm, tương quan mạnh hơn trên 71 bài thi liên tục ($\rho=-0{,}7166$; trên 55 bản thuộc 3 kênh đủ điều kiện, trung bình nội kênh có trọng số $\rho_{\mathrm{in}}=-0{,}5597$ và tổng hợp Fisher-$z$ đạt −0,5612), nhưng gần như triệt tiêu ở 22 video bình luận xen kẽ ($\rho=+0{,}0461$). Do độ phân tán lớn trong từng nhóm điểm, chưa kiểm soát đầy đủ nguồn giọng nói, chưa chứng minh được tính đặc hiệu riêng so với điểm nói tổng thể và không bao quát trọng âm, ngữ điệu [22], phân hệ chẩn đoán âm vị chỉ hỗ trợ gợi ý luyện tập chứ không quy đổi thành điểm IELTS. Chương 5 tiếp tục trình bày thực nghiệm sinh đề đa tác nhân (RQ2) và đánh giá thăm dò các phân hệ AI hỗ trợ khác của Langfens.

---

# CHƯƠNG 5. SINH ĐỀ ĐA TÁC NHÂN (RQ2) VÀ ĐÁNH GIÁ CÁC PHÂN HỆ HỖ TRỢ

*Một đề đọc hiểu hoàn chỉnh vẫn có thể bị từ chối chỉ vì sai quy ước tên trường chỉ dẫn hoặc dư tiêu đề phụ cấp nhóm. Chương này trình bày quy trình sinh đề đa tác nhân bốn tầng, thực nghiệm cơ sở 360 lượt, kiểm chứng mở rộng 600 lượt cùng kiểm chứng đề 40 câu sau chuẩn hóa lược đồ, và đánh giá các phân hệ hỗ trợ.*

## 5.1. Quy trình sinh đề đa tác nhân và kiểm duyệt phiên bản

### 5.1.1. Điều phối tác nhân và bốn tầng xử lý nghiệp vụ

Khác với các ứng dụng đưa thẳng câu hỏi vừa sinh lên giao diện người học, Langfens tổ chức vòng đời đề luyện tập tự động theo bốn tầng xử lý nghiệp vụ liên tiếp như minh họa tại Hình 5.1. Ở tầng thứ nhất, người duyệt gửi yêu cầu sinh đề Reading (13 câu) hoặc Grammar (10 câu); phân hệ sinh đề điều phối các tác nhân chuyên trách [8] với phạm vi thông tin tách biệt. Cụ thể, miền Reading tách vai viết đoạn, soạn câu gắn vị trí chứng cứ và rà soát đáp án, còn miền Grammar tách soạn câu–đáp án với kiểm chứng quy tắc.

Tiếp đó, tầng thứ hai đưa bản đề qua bốn tiêu chí kiểm định kỹ thuật tất định lần lượt xét tính hoàn chỉnh phiên sinh, cú pháp, đặc tả lược đồ JSON (JSON Schema) [25] và quy tắc miền; mỗi tiêu chí chỉ ghi nhận trạng thái đạt, không đạt hoặc bỏ qua (tách biệt với đánh giá sư phạm). Tại tầng thứ ba, người duyệt thẩm định bắt buộc về độ rõ, phương án nhiễu và sự phù hợp trình độ trước khi phê duyệt. Cuối cùng, ở tầng thứ tư, ngân hàng đề cố định phiên bản đã duyệt bằng dấu vết toàn vẹn và chỉ cho phép quản trị viên phát hành đúng phiên bản nguyên vẹn đó.

![Bốn tầng từ sinh đề đến phát hành](assets/fig3_7_multiagent_publish.png)

**Hình 5.1.** Quy trình sinh đề đa tác nhân với bốn tầng xử lý nghiệp vụ từ thực thi đến phát hành

*Nguồn: Nhóm tác giả.*

### 5.1.2. Kiểm định tất định, cơ chế sửa lỗi và quản lý phiên bản

Bốn tiêu chí kiểm định chạy tuần tự theo thứ tự phụ thuộc: hoàn chỉnh phiên sinh, hợp lệ cú pháp, đặc tả lược đồ JSON (JSON Schema) [25] (đúng 13 câu Reading hoặc 10 câu Grammar) và quy tắc miền tất định. Ở bộ kiểm định ban đầu của RQ2, Reading kiểm tra khớp mã ô trống–đáp án, giới hạn số từ và cấu trúc nhóm câu, còn Grammar yêu cầu điểm cấu trúc tối thiểu 80/100, loại câu hợp lệ, không trùng phương án nhiễu và không lỗi nghiêm trọng (chưa ràng buộc kiểm tra đủ cả bốn dạng câu trong cùng một đề).

Cơ chế sửa lỗi được phân tầng rõ theo ba phương án: sinh trực tiếp (A) không có vòng rà soát bổ sung; tự rà soát tuần tự (B) cho phép tối đa hai vòng tự kiểm tra nội tại không dùng công cụ kiểm định miền; điều phối đa tác nhân (C) nhận danh sách lỗi cụ thể từ bộ kiểm định để chỉnh sửa cục bộ trong phiên. Sau khi nhập vào ngân hàng đề, hệ thống kiểm soát toàn vẹn theo ba lớp gồm định danh bộ quy tắc kiểm định, định danh gói đề nhập (chống trùng) và dấu vết nội dung khi phê duyệt (phát hiện chỉnh sửa sau duyệt). Bảng 5.1 tóm tắt phân quyền và điều kiện chuyển trạng thái của đề nhập tự động.

**Bảng 5.1.** Quyền biên tập và điều kiện chuyển trạng thái của đề nhập tự động

| Thao tác | Quản trị viên | Người duyệt | Điều kiện và hiệu lực nghiệp vụ |
| :--- | :---: | :---: | :--- |
| Nhập bản nháp | Có | Có | Kiểm tra tính hợp lệ của gói đề, lưu nguồn gốc phiên sinh ở trạng thái nháp, chưa công bố |
| Phê duyệt phiên bản | Có | Có | Yêu cầu xác nhận khớp đúng phiên bản đang lưu; ghi nhận dấu vết phiên bản đã duyệt và lịch sử biên tập |
| Phát hành từng đề | Có | Không | Đối chiếu lại toàn vẹn phiên bản đã phê duyệt; từ chối nếu nội dung vừa bị thay đổi đồng thời |
| Phát hành theo lô | Có | Không | Kiểm tra toàn bộ từng đề trong giao dịch cô lập; từ chối cả lô nếu có đề chưa duyệt hoặc đề riêng sai chủ sở hữu |

Theo Bảng 5.1, mọi thao tác chỉnh sửa nội dung trên đề nhập tự động sau thời điểm phê duyệt đều làm mất hiệu lực phê duyệt cũ; nếu đề đang phát hành, hệ thống tự động thu hồi về trạng thái bản nháp để chờ duyệt lại. Quy tắc thu hồi này không ảnh hưởng đến các lượt làm bài đã khởi tạo vì đề thi đã được cố định bản chụp theo Công thức (3.1). Đối với đề biên soạn thủ công, quy trình phát hành đơn lẻ không áp dụng kiểm tra khóa phiên bản tự động, song phát hành theo lô vẫn kiểm tra đầy đủ mọi đề (xem UC-07, UC-08a và UC-08b ở Bảng A.2 cùng máy trạng thái tại Hình A.3).

## 5.2. Thiết kế thực nghiệm đối chiếu ba phương án sinh đề

### 5.2.1. Điều kiện chung và đặc điểm của ba phương án

Trên nền quy trình kiểm duyệt bốn tầng và ba cơ chế sửa lỗi ở Mục 5.1, thực nghiệm RQ2 so sánh ba phương án sinh đề trên cùng một mô hình ngôn ngữ nền (gpt-6-luna) và cùng bộ 60 yêu cầu biên soạn cố định gồm 30 yêu cầu Reading và 30 yêu cầu Grammar. Toàn bộ 60 yêu cầu được đưa vào thực nghiệm ghép cặp trên ba phương án A, B và C qua hai đợt thực nghiệm độc lập với tối đa ba yêu cầu xử lý đồng thời (tổng cộng $2\times 60\times 3=360$ lượt sinh đề). Hai đợt chỉ khác biệt có kiểm soát ở chính sách của phương án B: đợt 1 không tự sửa khi sai cú pháp, còn đợt 2 cho phép phương án B tự sửa lỗi cú pháp trong giới hạn hai vòng tự rà soát; do đó kết quả được báo cáo tách riêng cho từng đợt.

Bảng 5.2 đối chiếu đặc điểm tổ chức tác nhân, quyền dùng công cụ kiểm định và vai trò thực nghiệm của ba phương án A, B và C.

**Bảng 5.2.** Đối chiếu cấu trúc điều phối, công cụ và chính sách sửa lỗi của ba phương án sinh đề A, B và C

| Thuộc tính thực thi | Phương án A (Sinh trực tiếp) | Phương án B (Tự rà soát tuần tự) | Phương án C (Điều phối đa tác nhân) |
| :--- | :--- | :--- | :--- |
| Mô hình nền và tập yêu cầu | gpt-6-luna, cùng 60 yêu cầu | gpt-6-luna, cùng 60 yêu cầu | gpt-6-luna, cùng 60 yêu cầu |
| Tổ chức tác nhân và chia sẻ ngữ cảnh | Một tác nhân thực hiện trong một phiên sinh trực tiếp | Một phiên sinh ban đầu và tối đa hai phiên tự rà soát độc lập; mỗi phiên đọc lại bản đề đã lưu, không chia sẻ lịch sử trao đổi | Nhiều vai chuyên trách (Reading: viết đoạn, soạn câu hỏi, rà soát đáp án; Grammar: soạn câu và kiểm chứng độc lập) |
| Quyền gọi công cụ kiểm định miền | Không gọi công cụ kiểm định miền | Không gọi công cụ kiểm định miền | Được gọi công cụ kiểm định miền trong quá trình biên soạn |
| Chính sách sửa lỗi | Không có vòng tự rà soát bổ sung do bộ điều phối khởi tạo | Tối đa 2 vòng tự rà soát; đợt 1 dừng khi đầu ra đầu tiên sai cú pháp, đợt 2 cho phép sửa cú pháp | Tiếp nhận danh sách lỗi từng tiêu chí để tạo bản sửa kế tiếp trong giới hạn phiên |
| Vai trò trong thiết kế đối chứng | Mốc cơ sở về chi phí và thời gian | Đối chứng đơn tác nhân có tự rà soát nội tại | Phương án đa tác nhân kiểm định giả thuyết H2a và H2b |

Ở cả hai đợt Reading, toàn bộ yêu cầu đầu vào dùng chung đặc tả các dạng câu hỏi nhưng chưa quy định tường minh hai quy ước siêu dữ liệu ở cấp nhóm câu hỏi (không gắn tiêu đề phụ và tên thống nhất cho trường chỉ dẫn). Thiết kế này tạo điều kiện quan sát sự khác biệt giữa phương án được tiếp cận phản hồi kiểm định (C) với các phương án không có phản hồi ngoài (A và B). Trong tất cả 30 yêu cầu Reading ở mỗi đợt, phương án C đều ghi nhận phân công giữa các vai chuyên trách (27/30 yêu cầu ở mỗi đợt gọi đủ từ ba lượt tác nhân con trở lên); riêng ở đợt 2, 23/30 yêu cầu lưu đầy đủ siêu dữ liệu biên nhóm và xác nhận hoàn tất để nhập hệ thống vận hành (Bảng 5.5). Do số lượng vai, quyền gọi công cụ kiểm định và cơ chế sửa lỗi thay đổi đồng thời giữa A, B và C, kết quả thực nghiệm đánh giá hiệu quả tổng thể của từng quy trình thay vì cô lập tác động riêng của số lượng tác nhân.

### 5.2.2. Tiêu chí đánh giá, chi phí và suy luận thống kê

Toàn bộ 360 đầu ra cuối cùng được đánh giá thống nhất qua bốn tiêu chí kiểm định tuần tự của bộ kiểm định ban đầu (Mục 5.1.2) với mẫu số cố định là 30 yêu cầu trong từng miền và từng đợt nhằm tránh thổi phồng tỷ lệ đạt khi bỏ qua các bản lỗi. Tổng hợp 360 lượt cho thấy 338 lượt đạt hợp lệ cú pháp cấu trúc, 214 lượt vượt tiêu chí lược đồ và 211 lượt vượt đồng thời cả bốn tiêu chí (48 đề Reading và 163 đề Grammar). Tiêu chí lược đồ là nơi loại nhiều bản nhất (124 bản, bên cạnh 22 bản sai cú pháp và chỉ 3 bản bị loại trực tiếp tại tiêu chí quy tắc miền sau khi đã đạt tiêu chí lược đồ).

Về nguồn lực, *chi phí mỗi yêu cầu* bằng tổng chi phí quy đổi của cả 30 yêu cầu chia cho 30. Trong khi đó, *chi phí mỗi đề đạt* chia tổng chi phí đó (bao gồm cả các lượt thất bại) cho số đề vượt đủ bốn tiêu chí kiểm định và không xác định khi mẫu số bằng 0; mọi tổng, hiệu và tỷ số chi phí đều tính từ giá trị chưa làm tròn trước khi hiển thị. *Thời gian trung vị (P50)* được tính riêng theo từng phương án và đợt thực nghiệm, chưa bao gồm thời gian thẩm định sư phạm của người duyệt. Bảng 5.3 tổng hợp vai trò và đơn giá quy đổi theo lượng token sử dụng cho bốn mô hình ngôn ngữ trong các thực nghiệm của Chương 5.

**Bảng 5.3.** Vai trò và đơn giá quy đổi của các mô hình ngôn ngữ trong thực nghiệm (USD trên một triệu token)

| Mô hình ngôn ngữ | Vai trò trong hệ thống | Đầu vào | Đầu ra | Ghi chú quy đổi |
| :--- | :--- | ---: | ---: | :--- |
| gpt-6-luna | Sinh đề ở cả ba phương án A, B và C | 0,10 | 0,50 | Đọc bộ nhớ đệm 0,01; ghi bộ nhớ đệm 0,125 |
| gpt-oss-20b | Trợ lý hội thoại, RAG, chấm viết chi tiết và sửa ngữ pháp | 0,10 | 0,20 | Đơn giá quy đổi thống nhất nội bộ cho suy luận |
| gpt-oss-120b | Ước lượng trình độ bài viết ở giai đoạn sơ bộ | 0,10 | 0,20 | Đơn giá quy đổi thống nhất nội bộ cho suy luận |
| Llama 3.1 8B | Tóm tắt ngữ cảnh phiên hội thoại kéo dài | 0,10 | 0,20 | Đơn giá quy đổi thống nhất nội bộ cho suy luận |

Toàn bộ 360 lượt sinh đề bằng gpt-6-luna không phát sinh token ghi bộ nhớ đệm, tiêu thụ tổng cộng 23.366.364 token đầu vào mới, 1.888.788 token đầu ra và 69.737.344 token đọc bộ nhớ đệm, tương đương 3,9784 USD. Khi tổng hợp chi phí đợt 1, mỗi lượt tiêu thụ token chỉ được tính một lần (loại trừ phần ghi nhận trùng giữa bộ điều phối và tác nhân con). Chẳng hạn, yêu cầu Reading đầu tiên của phương án A ở đợt 2 dùng 19.797 token đầu vào mới, 3.889 token đầu ra và 46.208 token đọc bộ nhớ đệm, tương ứng 0,00439 USD. Đối với các phân hệ hỗ trợ ở Mục 5.5, hệ thống áp dụng mức quy đổi thống nhất ở Bảng 5.3 thay cho hóa đơn dịch vụ thực tế.

Để so sánh tỷ lệ đạt giữa hai phương án trên cùng 30 yêu cầu ghép cặp trong mỗi miền và mỗi đợt, khóa luận sử dụng kiểm định McNemar chính xác hai phía [33] dựa trên phân bố nhị thức của hai số cặp bất đồng $(b, c)$, trong đó $b$ là số yêu cầu chỉ phương án thứ nhất đạt và $c$ là số yêu cầu chỉ phương án thứ hai đạt. Hai phép so sánh chính để kiểm định giả thuyết H2a là C với A và C với B trên đầu ra Reading ban đầu; các phép so sánh sau chuẩn hóa lược đồ thuộc nhóm phân tích độ nhạy hậu nghiệm và được báo cáo kèm trị số $p$ chưa hiệu chỉnh cùng cặp số liệu $(b, c)$ cụ thể.

## 5.3. Kết quả thực nghiệm sinh đề Reading và phân tích lỗi cấu trúc

### 5.3.1. Tỷ lệ đạt và chi phí trước và sau chuẩn hóa lược đồ Reading

Theo đặc tả thực nghiệm, mỗi yêu cầu Reading hướng tới tạo một bài đọc mô phỏng một phần của đề IELTS Reading ở trình độ B2–C1 theo khung CEFR [45], với đoạn văn dài 750–950 từ và 13 câu hỏi phân theo nhóm (5 câu đúng/sai/không có thông tin, 4 câu điền tóm tắt và 4 câu trắc nghiệm). Ở đợt 2, số đầu ra hợp lệ cú pháp của A, B và C lần lượt đạt 28/30, 30/30 và 29/30 yêu cầu. Tuy nhiên, toàn bộ 30 bản của phương án B đều gắn thêm trường tiêu đề phụ ở cấp nhóm câu hỏi và 22 bản đặt tên trường chỉ dẫn theo quy ước khác lược đồ, khiến tiêu chí lược đồ từ chối toàn bộ 30 bản.

Để lượng hóa chính xác mức độ ảnh hưởng của hai quy ước biểu diễn này mà không sinh lại nội dung, khóa luận áp dụng phép chuẩn hóa tất định $\mathcal T$ (Mục 2.2.2) trên bản sao các đầu ra nguyên trạng (đầu ra ban đầu chưa qua chuẩn hóa) rồi đánh giá lại bằng cùng bộ kiểm định. Phép chuẩn hóa này chỉ loại trường tiêu đề phụ dư thừa và thống nhất tên trường chỉ dẫn ở cấp nhóm, giữ nguyên toàn bộ đoạn văn, câu hỏi và đáp án. Bảng 5.4 tổng hợp kết quả trước và sau chuẩn hóa qua cả hai đợt thực nghiệm.

**Bảng 5.4.** Tỷ lệ đạt và chi phí mỗi đề Reading qua hai đợt trước và sau chuẩn hóa lược đồ

| Phương án và đợt | Đạt nguyên trạng | Đạt sau chuẩn hóa | P50 (s) | Tổng (USD) | USD/yêu cầu | USD/đề đạt sau chuẩn hóa |
| :--- | :---: | :---: | ---: | ---: | ---: | ---: |
| A, đợt 1 | 0/30 (0,000) | 18/30 (0,600) | 98,3 | 0,1697 | 0,00566 | 0,00943 |
| B, đợt 1 | 0/30 (0,000) | 23/30 (0,767) | 131,0 | 0,2982 | 0,00994 | 0,01296 |
| C, đợt 1 | 24/30 (0,800) | 24/30 (0,800) | 252,7 | 1,0468 | 0,03489 | 0,04362 |
| A, đợt 2 | 0/30 (0,000) | 13/30 (0,433) | 89,4 | 0,1593 | 0,00531 | 0,01225 |
| B, đợt 2 | 0/30 (0,000) | 27/30 (0,900) | 125,6 | 0,2870 | 0,00957 | 0,01063 |
| C, đợt 2 | 24/30 (0,800) | 25/30 (0,833) | 296,9 | 1,1406 | 0,03802 | 0,04562 |

*Ghi chú: Trên đầu ra nguyên trạng, chi phí mỗi đề đạt của A và B không xác định do mẫu số bằng 0 (0/30 đề đạt), còn của C lần lượt là 0,04362 USD ở đợt 1 và 0,04752 USD ở đợt 2.*

Từ Bảng 5.4 có thể rút ra hai nhận định chính. Thứ nhất, trên đầu ra nguyên trạng (đối chứng chính cho H2a), phương án C đạt **24/30 (80,0%)** ở cả hai đợt trong khi cả A và B đều đạt **0/30** (kiểm định McNemar chính xác hai phía cho $b=24, c=0$; $p=1{,}192\times 10^{-7}$ đối với cả hai cặp C–A và C–B), **ủng hộ giả thuyết H2a**.

Thứ hai, phép kiểm tra độ nhạy bằng chuẩn hóa tất định $\mathcal T$ (Công thức (2.2), giữ nguyên toàn bộ đoạn đọc, câu hỏi và đáp án) cho thấy chênh lệch giữa B và C ở mức nguyên trạng chủ yếu bắt nguồn từ hai quy ước siêu dữ liệu cấp nhóm câu hỏi. Cụ thể, độ nhạy $\Delta_{\mathcal T}$ ở đợt 2 đạt 0,4333 với A, 0,9000 với B và chỉ 0,0333 với C. Khi hai quy ước này được thống nhất, tỷ lệ đạt ở đợt 2 lần lượt là **13/30 (A)**, **27/30 (B)** và **25/30 (C)**. Trên 30 yêu cầu ghép cặp, B và C cùng đạt ở 22 yêu cầu ($b=5$ chỉ B đạt, $c=3$ chỉ C đạt; $p=0{,}727$, chưa có ý nghĩa thống kê); ba đề còn lại của B không đạt do lỗi thực chất ở câu điền khuyết gồm lệch khóa ô trống, lặp từ và đáp án không nguyên văn. Xu hướng thu hẹp khoảng cách cũng lặp lại ở đợt 1 (18/30, 23/30 và 24/30).

Hình 5.2 minh họa tỷ lệ đạt của đề Reading trước và sau chuẩn hóa, đồng thời thể hiện sự đánh đổi giữa chi phí và thời gian sinh đề trên cả hai miền Reading và Grammar ở đợt 2.

![Biểu đồ tuân thủ Reading trước và sau chuẩn hóa hai trường và chi phí, độ trễ của Reading và Grammar](assets/fig4_3_rq2_tradeoff_pareto.png)

**Hình 5.2.** Tỷ lệ đạt của đề Reading trước và sau chuẩn hóa lược đồ cùng chi phí và thời gian sinh đề ở đợt thực nghiệm thứ hai

*Nguồn: Nhóm tác giả tổng hợp từ dữ liệu thực nghiệm RQ2 của khóa luận.*

Về nguồn lực trên Reading sau chuẩn hóa, chi phí bình quân mỗi đầu ra đạt của C cao gấp **4,29 lần** B ở đợt 2 (0,04562 so với 0,01063 USD; ở đợt 1 gấp 3,36 lần: 0,04362 so với 0,01296 USD) và thời gian trung vị cao gấp **2,36 lần** B (296,9 so với 125,6 giây). Phương án A có thời gian xử lý thấp nhất, song chi phí mỗi đề đạt ở đợt 2 (0,01225 USD) lại cao hơn B do phải cộng dồn chi phí phát sinh từ 17 bản bị loại. Các tỷ số chi phí trên mới đo theo bộ kiểm định cấu trúc ban đầu và tách biệt với chi phí tạo một đề đủ trọn bộ điều kiện đưa vào vận hành.

### 5.3.2. Nghiệm thu theo quy tắc mở rộng và điều kiện nhập hệ thống

Việc một bản đề vượt qua bộ kiểm định cấu trúc sau chuẩn hóa chưa đồng nghĩa với việc đề đó đủ điều kiện đưa thẳng vào ngân hàng đề để người duyệt thẩm định. Để đánh giá toàn diện 30 yêu cầu Reading ở đợt 2, khóa luận đối chiếu đồng thời hai tiêu chuẩn nghiệm thu độc lập trên cùng mẫu số này (Bảng 5.5). Tiêu chuẩn thứ nhất là *bộ quy tắc mở rộng*, áp dụng giới hạn chặt độ dài đoạn văn 750–950 từ cùng các ràng buộc nhất quán cấu trúc câu hỏi; tiêu chuẩn thứ hai là *điều kiện nhập hệ thống vận hành*, yêu cầu đủ cặp chỉ số câu đầu–cuối xác định biên mỗi nhóm câu hỏi và xác nhận hoàn tất rà soát.

**Bảng 5.5.** Kết quả nghiệm thu theo quy tắc mở rộng và điều kiện sử dụng thực tế trên 30 yêu cầu Reading ở đợt 2

| Tiêu chuẩn nghiệm thu (trên tổng 30 yêu cầu) | Phương án A | Phương án B | Phương án C | Nhận xét chính |
| :--- | :---: | :---: | :---: | :--- |
| Đạt kiểm định nguyên trạng | 0/30 (0,0%) | 0/30 (0,0%) | 24/30 (80,0%) | C đạt tỷ lệ vượt kiểm định cao hơn rõ rệt trên đầu ra nguyên trạng (H2a) |
| Đạt kiểm định sau chuẩn hóa $\mathcal T$ | 13/30 (43,3%) | 27/30 (90,0%) | 25/30 (83,3%) | Chênh lệch giữa B và C không có ý nghĩa thống kê ($p=0{,}727$) |
| Đạt bộ quy tắc mở rộng (sau chuẩn hóa $\mathcal T$) | 10/30 (33,3%) | 21/30 (70,0%) | 21/30 (70,0%) | B và C cân bằng (21/30) khi áp thêm giới hạn 750–950 từ và nhất quán cấu trúc câu hỏi |
| Đủ điều kiện nhập hệ thống vận hành (độc lập quy tắc mở rộng) | 0/30 (0,0%) | 0/30 (0,0%) | 23/30 (76,7%) | Xét trên đầu ra thực tế: không đề đạt nào của A, B đủ biên nhóm; C có 24/30 đạt nguyên trạng và đủ biên nhóm, trong đó 23/30 đủ xác nhận hoàn tất |

Bảng 5.5 làm rõ giới hạn vận hành của từng phương án trên hai tiêu chuẩn độc lập. Khi áp dụng bộ quy tắc mở rộng lên đầu ra đã chuẩn hóa $\mathcal T$, ngoài các đoạn có độ dài nằm ngoài khoảng 750–950 từ (1 đoạn của A dài 990 từ; 3 đoạn của B dài 704, 963, 977 từ; 2 đoạn của C dài 953, 963 từ), các ràng buộc nhất quán cấu trúc câu hỏi lọc tiếp 2 đề của A, 3 đề của B và 2 đề của C, đưa B và C về mức tương đương (21/30 so với 10/30 của A). Ngược lại, khi xét độc lập ngưỡng nghiệm thu vận hành trên đầu ra thực tế (không áp bộ quy tắc mở rộng), chỉ phương án C tạo được các gói đề hợp lệ đầy đủ để nhập trực tiếp vào ngân hàng đề (**23/30**, chiếm 76,7%, thuộc nhóm 24/30 đề đạt nguyên trạng và đủ biên nhóm), trong khi toàn bộ đầu ra đạt kiểm định (sau chuẩn hóa) của A và B đều thiếu siêu dữ liệu biên nhóm bắt buộc. Điều này cho thấy phép chuẩn hóa $\mathcal T$ chỉ có vai trò chẩn đoán ảnh hưởng biểu diễn; trong cấu hình đã thử nghiệm, riêng phép $\mathcal T$ chưa đủ để A và B đáp ứng điều kiện nhập hệ thống vận hành.

### 5.3.3. Phân tích trường hợp sửa câu điền khuyết điển hình

Để minh họa cụ thể ranh giới giữa tuân thủ kỹ thuật và chất lượng khảo thí ở cấp từng câu hỏi, mục này phân tích một trường hợp sửa lỗi điển hình dựa trên chỉ số chẩn đoán quy ước $S_{\mathrm{diag}}$. Bên cạnh kết quả kiểm định tuần tự với ba trạng thái đạt, không đạt hoặc bỏ qua, đối với các bản Reading hợp lệ cú pháp, bộ kiểm định tính điểm chẩn đoán $S_{\mathrm{diag}}$ trên thang 0–100 theo Công thức (5.1) nhằm định lượng mức độ sai sót cấu trúc (khác ngưỡng đạt 80/100 của Grammar ở Mục 5.1.2):

$$
S_{\mathrm{diag}} = \max(0;\; 100 - 30\,n_{\mathrm{crit}} - 10\,n_{\mathrm{maj}}). \tag{5.1}
$$

Trong đó, $n_{\mathrm{crit}}$ và $n_{\mathrm{maj}}$ lần lượt là tổng số lượt cảnh báo nghiêm trọng và cảnh báo chính ghi nhận được (chưa gộp các cảnh báo cùng nguyên nhân, khác cách đếm tối đa một lần mỗi nhóm lỗi ở Mục 5.3.4). Một đề Reading đạt yêu cầu khi có đủ 13 câu hỏi, không có lỗi cấu trúc và thỏa $n_{\mathrm{crit}}=n_{\mathrm{maj}}=0$.

Trường hợp yêu cầu Reading thứ hai về chủ đề giải mã bia Rosetta ở đợt 1 minh họa rõ ranh giới giữa đạt chuẩn kỹ thuật với chất lượng sư phạm. Cụ thể, câu điền khuyết số 9 ban đầu đặt đáp án *Treaty of Alexandria* gồm ba từ, vi phạm giới hạn tối đa hai từ nên kích hoạt hai cảnh báo nghiêm trọng làm $S_{\mathrm{diag}}=40$. Tiếp nhận phản hồi từ bộ kiểm định, phương án C điều chỉnh câu hỏi sang hỏi năm ký kết hiệp ước với đáp án *1801*, qua đó đạt $S_{\mathrm{diag}}=100$ và vượt toàn bộ bốn tiêu chí kiểm định mà không ảnh hưởng đến 12 câu còn lại. Tuy nhiên, xét về mặt khảo thí, việc đổi mục tiêu từ cụm danh từ sang một con số có thể làm giảm độ khó của thao tác dò tìm thông tin và đòi hỏi người duyệt kiểm tra xem chỉ dẫn đề có cho phép ghi số hay không. Ví dụ này củng cố lý do tầng thẩm định sư phạm của người duyệt (Mục 5.1.1) luôn là điều kiện bắt buộc trước khi phê duyệt.

### 5.3.4. Phân loại lỗi cấu trúc theo phương án sinh đề

Để chẩn đoán đầy đủ nguyên nhân thất bại của ba phương án ngay cả với các bản đã dừng sớm ở tiêu chí lược đồ, khóa luận thực hiện kiểm tra chẩn đoán đồng thời toàn bộ quy tắc trên các đầu ra Reading ban đầu hợp lệ cú pháp (mỗi nhóm lỗi được đếm tối đa một lần trên mỗi đề, độc lập với trạng thái bỏ qua khi kiểm định tuần tự). Kết quả phân loại thành bốn nhóm lỗi chính được tổng hợp tại Bảng 5.6.

**Bảng 5.6.** Phân loại bốn nhóm lỗi cấu trúc trên đầu ra Reading ban đầu hợp lệ cú pháp qua hai đợt

| Nhóm lỗi cấu trúc (đếm tối đa 1 lần/đề) | A, đợt 1 ($n=29$) | B, đợt 1 ($n=28$) | C, đợt 1 ($n=29$) | A, đợt 2 ($n=28$) | B, đợt 2 ($n=30$) | C, đợt 2 ($n=29$) | Khả năng xử lý |
| :--- | ---: | ---: | ---: | ---: | ---: | ---: | :--- |
| 1. Thành phần ngoài lược đồ (tiêu đề phụ / sai khóa) | 29 | 28 | 0 | 27 | 30 | 1 | Chuẩn hóa tất định không cần gọi lại LLM |
| 2. Thiếu chỉ dẫn giới hạn từ cấp nhóm | 20 | 17 | 0 | 12 | 18 | 1 | Phần lớn biến mất sau chuẩn hóa tên trường |
| 3. Lệch mã ô trống và đáp án điền khuyết | 8 | 2 | 0 | 10 | 1 | 0 | Cần sửa có chủ đích, tránh tự đánh lại số |
| 4. Thiếu số lượng câu hoặc đáp án không nguyên văn | 0 | 0 | 5 | 3 | 1 | 4 | Cần phản hồi theo từng câu hoặc người duyệt |

*Ghi chú: Mẫu số $n$ là số đầu ra hợp lệ cú pháp trong 30 yêu cầu (A có 1 bản đợt 1 và 2 bản đợt 2 sai cú pháp; B có 2 bản đợt 1 sai cú pháp; C có 1 bản đợt 1 và 1 bản đợt 2 sai cú pháp). Một đề có thể xuất hiện đồng thời ở nhiều nhóm, còn các lỗi lẻ ngoài bốn nhóm chính (như lỗi lặp từ trên một đề B ở đợt 2) không gom vào bảng. Với C ở đợt 2, sáu đề không đạt nguyên trạng gồm 1 đề sai cú pháp, 3 đề thiếu số câu, 1 đề lệch quy ước nhóm (đồng thời kích hoạt nhóm 1–2 và đạt sau chuẩn hóa) và 1 đề có đáp án không nguyên văn.*

Kết quả phân loại ở Bảng 5.6 chỉ ra hai bài học thiết kế rõ rệt. Thứ nhất, các lỗi quy ước biểu diễn ở nhóm 1 và phần lớn nhóm 2 chiếm áp đảo ở cả A và B, xác nhận rằng tự rà soát nội tại không có công cụ kiểm định khó tự sửa sai lệch lược đồ. Chẳng hạn ở đợt 2, sau khi chuẩn hóa hai trường cấp nhóm, toàn bộ lỗi nhóm 1–2 của B biến mất và chỉ còn 3 bản lỗi ở câu điền khuyết. Thứ hai, các lỗi cấu trúc nội dung ở nhóm 3 (lệch mã ô trống) và nhóm 4 (thiếu câu hỏi hoặc đáp án không trích nguyên văn) không được xử lý bởi phép $\mathcal T$ mà cần phản hồi kiểm định chỉ rõ từng câu hoặc sự can thiệp của người duyệt. Đơn cử, câu 6 đề đồng hồ cơ của C ở đợt 2 đưa đáp án *thirteenth century* hợp nghĩa nhưng không khớp nguyên văn đoạn đọc.

## 5.4. Kết quả thực nghiệm sinh đề Grammar, độ ổn định và tổng hợp RQ2

### 5.4.1. Tỷ lệ đạt, thời gian và chi phí sinh đề Grammar qua hai đợt

Khác với Reading vốn có đoạn văn dài và cấu trúc nhóm câu hỏi lồng nhau, mỗi đề Grammar gồm 10 câu độc lập thuộc bốn dạng bài (4 câu trắc nghiệm, 2 câu biến đổi câu, 2 câu sửa lỗi và 2 câu điền khuyết) với lược đồ phẳng hơn đáng kể. Bảng 5.7 tổng hợp tỷ lệ đạt kiểm định, thời gian trung vị và chi phí quy đổi của ba phương án qua hai đợt thực nghiệm.

**Bảng 5.7.** Kết quả kiểm định, thời gian và chi phí sinh đề Grammar qua hai đợt

| Phương án và đợt | Đạt kiểm định | P50 (s) | Tổng (USD) | USD/yêu cầu | USD/đề đạt |
| :--- | :---: | ---: | ---: | ---: | ---: |
| A, đợt 1 | 27/30 (0,900) | 41,4 | 0,0556 | 0,00185 | 0,00206 |
| B, đợt 1 | 25/30 (0,833) | 74,0 | 0,0927 | 0,00309 | 0,00371 |
| C, đợt 1 | 30/30 (1,000) | 165,2 | 0,2742 | 0,00914 | 0,00914 |
| A, đợt 2 | 21/30 (0,700) | 38,0 | 0,0481 | 0,00160 | 0,00229 |
| B, đợt 2 | 30/30 (1,000) | 78,8 | 0,1078 | 0,00359 | 0,00359 |
| C, đợt 2 | 30/30 (1,000) | 165,7 | 0,2985 | 0,00995 | 0,00995 |

*Ghi chú: Bảng báo cáo kết quả nghiệm thu cuối cùng của mỗi phương án trên 30 yêu cầu. Tổng chi phí quy đổi đã tính tỷ trọng đọc bộ nhớ đệm (0,01 USD/1 triệu token) theo Bảng 5.3.*

Kết quả nghiệm thu tại Bảng 5.7 cho thấy trên miền có lược đồ phẳng như Grammar (không có tầng nhóm gắn đoạn văn dài), khoảng cách tuân thủ giữa đơn tác nhân và đa tác nhân thu hẹp rõ rệt. Ở cấu hình cho phép tự sửa cú pháp (đợt 2), phương án B đạt **30/30 (100%)**, ngang bằng phương án C, trong khi chi phí mỗi đề đạt và thời gian trung vị của C lần lượt gấp **2,77 lần** (0,00995 so với 0,00359 USD) và **2,10 lần** B (165,7 so với 78,8 giây). Ở đợt 1 khi B không được phép sửa cú pháp, B đạt 25/30 và chi phí mỗi đề đạt của C gấp **2,46 lần** B (0,00914 so với 0,00371 USD). Phương án sinh trực tiếp A có chi phí mỗi đề đạt thấp nhất (0,00206–0,00229 USD), song chỉ đạt 27/30 ở đợt 1 (ba bản không đạt gồm một bản sai cú pháp và hai bản trùng nội dung phương án trả lời) và giảm xuống 21/30 ở đợt 2 (cả chín bản không đạt đều sai cú pháp).

### 5.4.2. Đối chiếu hai miền và giới hạn điều kiện nhập đề Grammar

Đối chiếu hai miền Reading và Grammar làm rõ ranh giới lựa chọn phương án điều phối. Trên Grammar, toàn bộ các bản không đạt của phương án A ở đợt 2 (9/9 bản) và của phương án B ở đợt 1 (5/5 bản) đều bắt nguồn từ lỗi cú pháp, trong khi trên Reading có cấu trúc phân tầng phức tạp, tự rà soát nội tại không có phản hồi kiểm định vẫn chưa đáp ứng được quy ước lược đồ và siêu dữ liệu vận hành. Để cô lập riêng đóng góp của công cụ kiểm định trong nghiên cứu tiếp theo, cần giữ cố định kiến trúc điều phối, lược đồ và ngân sách rà soát, chỉ thay đổi duy nhất quyền gọi công cụ kiểm định.

Tương tự miền Reading, việc vượt qua bộ kiểm định ban đầu ở Grammar vẫn chưa bảo đảm đầy đủ điều kiện nhập đề vào hệ thống. Qua hai đợt thực nghiệm, có 22 câu điền khuyết thuộc 18 đề Grammar đạt kiểm định nhưng vi phạm quy cách nhập đề mỗi câu một ô trống (gồm 20 câu chứa nhiều hơn một ô trống trên 17 đề và 2 câu chỉ dùng hai dấu gạch dưới chưa đạt quy cách đánh dấu ô trống trên 1 đề), đòi hỏi rà soát bổ sung trước khi công bố.

### 5.4.3. Độ ổn định theo yêu cầu và tổng hợp kết luận cho RQ2

Kiểm tra tính lặp lại ở cấp từng chủ đề cho thấy kết quả sinh đề trên cùng một yêu cầu vẫn có biến thiên giữa hai đợt thực nghiệm. Dù phương án C đạt đúng 24/30 trên Reading nguyên trạng ở mỗi đợt, có 19/30 chủ đề đạt ổn định ở cả hai đợt (năm chủ đề chỉ đạt đợt 1, năm chủ đề chỉ đạt đợt 2 và một chủ đề không đạt ở cả hai đợt). Ở góc độ hiệu quả nguồn lực, xét chi phí biên trên Grammar đợt 2, việc nâng toàn bộ lô 30 chủ đề từ A (21 đề đạt, tổng 0,0481 USD) sang B (30 đề đạt, tổng 0,1078 USD) tăng thêm 0,0596 USD cho chín đề đạt thêm (bình quân 0,00663 USD mỗi đề đạt thêm).

Tổng hợp kết quả nghiệm thu ở Mục 5.3 và Mục 5.4 trên 360 lượt cơ sở cho phép rút ra kết luận ban đầu đối với hai giả thuyết của RQ2 như sau:

1. Đối với giả thuyết H2a, kết quả cơ sở **ủng hộ H2a trên đầu ra Reading nguyên trạng**: phương án C đạt 24/30 ở cả hai đợt so với 0/30 của A và B ($p=1{,}192\times 10^{-7}$), đồng thời là phương án duy nhất đáp ứng điều kiện nhập hệ thống vận hành (23/30 ở đợt 2, Bảng 5.5). Tuy nhiên, lợi thế tuân thủ cấu trúc phụ thuộc mạnh vào hai quy ước nhóm câu hỏi: sau phép chuẩn hóa $\mathcal T$ ở đợt 2, B đạt 27/30 so với 25/30 của C ($p=0{,}727$, không có ý nghĩa thống kê).
2. Đối với giả thuyết H2b, kết quả cơ sở **ủng hộ H2b trong mọi điều kiện có chi phí xác định**: ở cả hai miền và cả hai đợt, chi phí mỗi yêu cầu của C cao gấp 2,77–3,97 lần B, thời gian trung vị cao gấp 1,93–2,36 lần B và chi phí bình quân mỗi đề đạt cao gấp 2,46–4,29 lần B. Cụ thể, tỷ số chi phí mỗi đề đạt nằm trong khoảng 2,46–2,77 lần ở Grammar và 3,36–4,29 lần ở Reading sau chuẩn hóa (trên Reading nguyên trạng, chi phí mỗi đề đạt của B không xác định do tỷ lệ đạt là 0/30).

Từ bài học ở thực nghiệm cơ sở, nhóm tác giả chuẩn hóa siêu dữ liệu ngay từ đặc tả yêu cầu và lược đồ kiểm định dùng chung cho cả ba phương án A, B và C. Lược đồ thống nhất bắt buộc đủ biên nhóm câu hỏi, chuẩn hóa tên trường chỉ dẫn, loại bỏ tiêu đề phụ dư thừa ở Reading và áp đặt quy cách một ô trống ở Grammar; đồng thời lỗi lưu trữ khi bàn giao giữa các tác nhân trong phương án C được khắc phục để phần lỗi còn lại phản ánh đúng giới hạn năng lực mô hình. Trên cấu hình đã chuẩn hóa, nhóm tác giả thực hiện hai đợt kiểm chứng mở rộng với cùng mô hình gpt-6-luna và ba phương án ban đầu. Đợt thứ nhất là kiểm chứng ghép cặp 600 lượt trên 100 yêu cầu Reading và 100 yêu cầu Grammar (mỗi miền gồm 30 yêu cầu gốc của thực nghiệm cơ sở, 10 yêu cầu kiểm thử bền vững và 60 yêu cầu mở rộng độc lập; tổng 172.481.659 token, tương đương 5,7016 USD, 0 sự cố treo hoặc sập tiến trình và 0 sai lệch khi kiểm định mù). Đợt thứ hai là kiểm chứng ghép cặp 300 đề Reading đầy đủ 40 câu gồm 100 đề ba đoạn văn, mỗi đề có 9 nhóm câu hỏi và 40 vị trí chấm độc lập (13, 13 và 14 câu mỗi đoạn) trên cả ba phương án (tổng 238.590.414 token, tương đương 6,7968 USD, không có lượt sập tiến trình và 0 lượt tự rà soát làm hỏng nháp đạt ở phương án B). Bảng 5.8 tổng hợp kết quả toàn bộ 900 lượt kiểm chứng trên ba mức độ phức tạp.

**Bảng 5.8.** Kết quả kiểm chứng mở rộng sau chuẩn hóa lược đồ ở ba mức độ phức tạp (900 lượt: 100 Grammar, 100 Reading 13 câu và 100 Reading đầy đủ 40 câu)

| Miền, quy mô và phương án | Đạt kiểm định chặt | Đủ điều kiện nhập | P50 (s) | Token/yêu cầu | Tổng (USD) | USD/yêu cầu | USD/đề đạt |
| :--- | :---: | :---: | ---: | ---: | ---: | ---: | ---: |
| Reading 13 câu ($n=100$), A | 81/100 (81,0%) | 81/100 (81,0%) | 89,1 | 86.021 | 0,4018 | 0,00402 | 0,00496 |
| Reading 13 câu ($n=100$), B | 98/100 (98,0%) | 98/100 (98,0%) | 123,8 | 135.961 | 0,6262 | 0,00626 | 0,00639 |
| Reading 13 câu ($n=100$), C | 98/100 (98,0%) | 97/100 (97,0%) | 245,4 | 1.229.178 | 3,2390 | 0,03239 | 0,03305 |
| Grammar 10 câu ($n=100$), A | 96/100 (96,0%) | 96/100 (96,0%) | 35,8 | 12.244 | 0,1306 | 0,00131 | 0,00136 |
| Grammar 10 câu ($n=100$), B | 100/100 (100,0%) | 100/100 (100,0%) | 74,4 | 36.363 | 0,2914 | 0,00291 | 0,00291 |
| Grammar 10 câu ($n=100$), C | 100/100 (100,0%) | 100/100 (100,0%) | 199,8 | 225.050 | 1,0126 | 0,01013 | 0,01013 |
| Reading 40 câu ($n=100$), A | 43/100 (43,0%) | 43/100 (43,0%) | 146,8 | 167.270 | 0,6550 | 0,00655 | 0,01523 |
| Reading 40 câu ($n=100$), B | 66/100 (66,0%) | 66/100 (66,0%) | 213,1 | 247.377 | 0,9691 | 0,00969 | 0,01468 |
| Reading 40 câu ($n=100$), C | 84/100 (84,0%) | 84/100 (84,0%) | 311,8 | 1.971.257 | 5,1727 | 0,05173 | 0,06158 |

*Ghi chú: Đợt kiểm chứng áp dụng đồng thời bộ quy tắc chặt gồm giới hạn độ dài đoạn đọc (750–950 từ ở đề đơn đoạn, 700–950 từ mỗi đoạn ở đề 40 câu) và quy cách một ô trống ở Grammar; trên 30 yêu cầu Reading gốc, tỷ lệ đạt của A, B và C lần lượt tăng lên 25/30, 30/30 và 30/30 (đủ điều kiện nhập 100% trên các đề đạt). Mọi tỷ số chi phí và độ trễ tính từ giá trị chưa làm tròn theo đơn giá ở Bảng 5.3.*

Kết quả tại Bảng 5.8 xác nhận ba phát hiện quan trọng. Thứ nhất, khi siêu dữ liệu được chuẩn hóa ngay từ đầu vào thay vì dựa vào sửa lỗi hậu nghiệm, toàn bộ lỗi tên trường ngoài lược đồ biến mất ở cả ba phương án. Trên 100 yêu cầu Reading đơn đoạn, phương án B đạt 98/100 (tự rà soát phục hồi 17/19 bản lỗi ban đầu, gồm cả 7/7 bản sai cú pháp JSON ban đầu), ngang bằng phương án C (98/100; kiểm định McNemar chính xác hai phía cho C–B có $b=2, c=2, p=1{,}000$) và vượt rõ phương án A (81/100; B–A có $b=18, c=1, p=7{,}63\times 10^{-5}$; C–A có $b=19, c=2, p=2{,}21\times 10^{-4}$). Về điều kiện nhập hệ thống vận hành, toàn bộ 98/98 đề đạt của B đều đủ siêu dữ liệu nhập trực tiếp, trong khi C có 1 đề đạt kiểm định nhưng thiếu trường chỉ dẫn cấp nhóm (97/100 đủ điều kiện nhập). Trên 100 yêu cầu Grammar kèm kiểm soát quy cách một ô trống, cả B và C đều đạt 100/100 và 100% đủ điều kiện nhập (không còn lỗi nhiều ô trống hay sai dấu gạch dưới như ở Mục 5.4.2), so với 96/100 của A ($b=4, c=0, p=0{,}125$). Khi gộp 200 yêu cầu hai miền, cả B và C cùng đạt 198/200 (99,0%) so với 177/200 (88,5%) của A (B–A có $b=22, c=1, p=5{,}72\times 10^{-6}$; C–A có $b=23, c=2, p=1{,}94\times 10^{-5}$).

Thứ hai, về hiệu quả nguồn lực ở quy mô đề đơn đoạn và đề ngữ pháp, chuẩn hóa lược đồ sớm giúp phương án B giữ độ tin cậy ngang C nhưng tiết kiệm đáng kể chi phí, tiếp tục củng cố giả thuyết H2b. Tính trên mỗi đề đạt, chi phí của C cao gấp 5,17 lần B ở Reading (B tiết kiệm 80,7% chi phí và 88,9% token với tỷ số 9,04 lần), gấp 3,47 lần ở Grammar (B tiết kiệm 71,2% chi phí và 83,8% token với tỷ số 6,19 lần) và gấp 4,63 lần khi gộp hai miền (tiết kiệm 78,4% chi phí và 88,2% token). Thời gian trung vị của C đồng thời cao gấp 1,98 lần ở Reading và 2,68 lần ở Grammar so với B. Kiểm tra từng bản thất bại trong 27/600 lượt (19 lượt Reading A, 2 Reading B, 2 Reading C và 4 Grammar A) xác nhận toàn bộ xuất phát từ giới hạn thực chất của mô hình như vượt giới hạn hai từ của đáp án, sai cú pháp JSON khi sinh một lượt hoặc dừng phiên thiếu câu hỏi, không ghi nhận lỗi cấu hình quy trình.

Thứ ba, đợt kiểm chứng trên 100 đề Reading đầy đủ 40 câu (gấp ba dung lượng ngữ liệu và số câu so với đề đơn đoạn) làm lộ rõ ngưỡng độ phức tạp mà tại đó phân rã đa tác nhân kèm bộ kiểm định tất định mới tạo lợi thế đáng kể. Cả ba cặp so sánh đều có ý nghĩa thống kê ở mức $\alpha=0{,}01$: phương án A giảm còn 43/100 (43,0%), phương án B đạt 66/100 (tự rà soát cứu được 23/57 nháp lỗi từ mốc ban đầu 43/100 mà không làm hỏng bản nào; B–A có $b=35, c=12, p=1{,}09\times 10^{-3}$), và phương án C đạt 84/100 (C–A có $b=49, c=8, p=2{,}72\times 10^{-8}$; C–B có $b=29, c=11, p=6{,}43\times 10^{-3}$), với toàn bộ các đề đạt đều đủ điều kiện nhập hệ thống. Tuy nhiên, về nguồn lực trên đề 40 câu, chi phí bình quân mỗi đề đạt của C cao gấp 4,19 lần B (0,06158 so với 0,01468 USD; lượng token mỗi đề gấp 7,97 lần và P50 gấp 1,46 lần), còn B thậm chí rẻ hơn A 3,6% trên mỗi đề đạt (0,01468 so với 0,01523 USD) nhờ tỷ lệ đạt cao hơn (66% so với 43%). Đặt cạnh kết quả 13 câu, dữ liệu 900 lượt dẫn đến một khuyến nghị kiến trúc thực tiễn cho vận hành. Thay vì sinh nguyên khối đề 40 câu bằng C (84,0%, 0,06158 USD mỗi đề đạt, 1,97 triệu token), hệ thống nên ghép đề đầy đủ từ ba phiên sinh đơn đoạn độc lập của B (13, 13 và 14 câu), vừa đạt xác suất hợp lệ ước tính cao hơn ($0{,}98^3 \approx 94{,}1\%$), vừa giảm chi phí khoảng 3,21 lần (xấp xỉ 0,019 USD) và giảm token khoảng 4,83 lần (xấp xỉ 408 nghìn token).

Bên cạnh đó, về phương diện khảo thí, mọi tỷ lệ đạt ở cả hai đợt thực nghiệm mới xác nhận tuân thủ cấu trúc kỹ thuật và điều kiện nhập đề; chất lượng sư phạm thực tế của các đề vượt kiểm định (độ rõ ràng và khả năng trả lời [7], chất lượng phương án nhiễu cùng độ tương thích trình độ) vẫn chưa được xác nhận bằng thẩm định mù của chuyên gia khảo thí và là hướng hoàn thiện trọng tâm ở Chương 6.

## 5.5. Đánh giá thăm dò các phân hệ hỗ trợ học tập

Bên cạnh hai thực nghiệm trọng tâm cho RQ1 và RQ2, khóa luận đánh giá thăm dò bốn phân hệ hỗ trợ trên các tập mẫu nội bộ gồm trợ lý hội thoại giọng nói, truy xuất học liệu lai, chấm bài viết hai giai đoạn và sửa lỗi ngữ pháp nhằm xác định giới hạn vận hành thực tế của từng phân hệ trong Langfens. Vì các tập mẫu này có cỡ nhỏ và xây dựng nội bộ, kết quả chỉ mang tính thăm dò và không dùng để suy rộng ra quần thể người học rộng lớn.

### 5.5.1. Đánh giá thăm dò trợ lý hội thoại bằng giọng nói

Phân hệ trợ lý hội thoại bằng giọng nói (Mục 3.3.1) được đánh giá trên 24 lượt đầu vào. Tập này gồm 8 lượt giọng đọc người thật (mỗi lượt dài 8 giây, không có bản chép mẫu để tính WER) và 16 lượt thoại thuộc bốn kịch bản hội thoại đa lượt (thi thử nói, nhập vai tình huống, gia sư kiến thức và luyện phát âm; mỗi kịch bản gồm 4 lượt sinh bằng giọng tổng hợp eSpeak NG [15] để có văn bản tham chiếu đo WER). Toàn bộ 24 lượt sử dụng cấu hình chia đoạn tổng hợp tiếng nói (TTS) theo ranh giới câu nhằm bảo toàn phần cuối các lời đáp dài, đồng thời ghi nhận thời gian tới khung âm thanh đầu tiên (TTFA), độ trễ toàn trình (E2E) ở cả trung vị (P50) lẫn phân vị thứ 95 (P95) và đối chiếu qua nhận dạng tiếng nói thành văn bản (STT). Kết quả đánh giá được tổng hợp tại Bảng 5.9.

**Bảng 5.9.** Kết quả đánh giá thăm dò 24 lượt hội thoại giọng nói của trợ lý Langfens

| Chỉ tiêu đánh giá | Phạm vi mẫu | Kết quả ghi nhận | Ghi chú diễn giải |
| :--- | :--- | :---: | :--- |
| Tỷ lệ hoàn tất lượt thoại | 24 lượt đầu vào | 24/24 (100%) | Hoàn tất đủ 8/8 lượt giọng người và 16/16 lượt thuộc các kịch bản hội thoại nhiều lượt |
| Lời đáp bị cắt phần cuối | 24 lượt hoàn tất | 0/24 (0%) | Nhận dạng lại âm thanh đầu ra (STT) khớp trọn phần cuối ở cả 24 lượt |
| Thời gian tới khung âm thanh đầu (TTFA) | 24 lượt hoàn tất | P50: 1.819,3 ms; P95: 2.369,5 ms | Giá trị cực đại đạt 2.491,6 ms tính từ mốc kết thúc lời nói |
| Độ trễ toàn trình (E2E) từ kết thúc lời nói | 24 lượt hoàn tất | P50: 1.883,3 ms; P95: 2.482,2 ms | Giá trị cực đại đạt 2.597,4 ms |
| Tỷ lệ lỗi nhận dạng từ (WER) trên hội thoại | 16 lượt tổng hợp có mẫu | Trung bình: 0,1890; P50: 0,1579 | Phép đo độc lập Whisper trên 151 bản đọc mẫu đạt WER 0,0877, CER 0,0388 (P50: 834,28 ms) |
| Gợi nhớ từ khóa ngữ cảnh ở lượt cuối | 4 kịch bản × 3 từ khóa | 9/12 (75,0%) | Ba kịch bản đạt 3/3; kịch bản nhập vai khách sạn bị từ chối nhầm ở lượt cuối |
| Tổng chi phí suy luận mô hình ngôn ngữ | 24 lượt hoàn tất | 0,003603 USD | Quy đổi theo đơn giá nội bộ ở Bảng 5.3, chưa gồm STT và TTS cục bộ |

Kết quả tại Bảng 5.9 cho thấy cơ chế chia đoạn tổng hợp tiếng nói theo ranh giới câu giúp hoàn tất trọn vẹn 24/24 lượt thoại mà không làm mất phần cuối của các phản hồi dài, với thời gian phản hồi trung vị dưới 2 giây và độ trễ cực đại dưới 2,6 giây. Tuy nhiên, đánh giá cũng chỉ ra một điểm cần tinh chỉnh về hành vi sư phạm. Trong khi ba kịch bản thi thử, gia sư và luyện phát âm duy trì đầy đủ mạch ngữ cảnh ở lượt cuối (3/3 từ khóa mỗi kịch bản), lượt cuối của kịch bản nhập vai tình huống khách sạn bị bộ lọc chống lạc đề từ chối nhầm là nằm ngoài phạm vi luyện thi IELTS, kéo tỷ lệ gợi nhớ từ khóa chung xuống 9/12. Điều này cho thấy ranh giới phân biệt giữa hội thoại đời thường phục vụ nhập vai giao tiếp với yêu cầu lạc đề cần được thiết kế linh hoạt hơn theo từng chế độ trợ lý. Bên cạnh đó, tỷ lệ WER trên 16 lượt tổng hợp eSpeak NG (0,1890) cao hơn gấp đôi mức đo độc lập của Whisper trên 151 bản đọc mẫu (0,0877), cho thấy sự khác biệt về hiệu năng nhận dạng giữa hai tập mẫu nhưng chưa đủ căn cứ quy nguyên nhân cho chất lượng giọng tổng hợp và giới hạn khả năng suy rộng của phép đo thoại tự động.

### 5.5.2. Truy xuất học liệu, chấm bài viết và sửa lỗi ngữ pháp

Đối với phân hệ truy xuất học liệu lai (kho 349 mục ở Bảng 3.4), khóa luận đánh giá trên 20 truy vấn có nguồn tham chiếu kỳ vọng (12 truy vấn ngữ pháp và 8 truy vấn bài viết) cùng 8 truy vấn nằm ngoài phạm vi học liệu (OOS, bốn truy vấn cho mỗi miền). Với $K=5$, truy vấn được mã hóa bằng BGE-M3 [27] để lấy tập ứng viên ngữ nghĩa, xếp hạng bổ sung bằng BM25 [28] rồi hợp nhất theo Công thức (2.3) [29]. Do nhánh sinh lời giải ngữ pháp truy vấn bổ sung theo bối cảnh câu lỗi và gắn trực tiếp nguồn đã lọc (trong khi nhánh bài viết để mô hình ngôn ngữ tự chọn trích dẫn), chỉ số xếp hạng $\mathrm{Recall@}5=0{,}750$ không mâu thuẫn với 10/12 lời giải khớp đúng nguồn kỳ vọng ở Bảng 5.10.

**Bảng 5.10.** Kết quả truy xuất, truy nguyên nguồn và kiểm soát căn cứ đối với truy vấn ngoài phạm vi

| Miền đánh giá | $\mathrm{Recall@}1$ | $\mathrm{Recall@}3$ | $\mathrm{Recall@}5$ | $\mathrm{MRR@}5$ | Truy nguyên / Khớp nguồn | Kiểm soát OOS |
| :--- | ---: | ---: | ---: | ---: | :---: | :---: |
| Ngữ pháp (12 truy vấn; 4 OOS) | 0,333 | 0,667 | 0,750 | 0,5069 | 12/12 · 10/12 | 4/4 |
| Bài viết (8 truy vấn; 4 OOS) | 0,875 | 1,000 | 1,000 | 0,9375 | 8/8 · 8/8 | 4/4 |
| Hai miền gộp (20 truy vấn; 8 OOS) | 0,550 | 0,800 | 0,850 | 0,6792 | 20/20 · 18/20 | 8/8 |

*Ghi chú: $\mathrm{Recall@}K$ và $\mathrm{MRR@}5$ tính trên 20 truy vấn có nguồn kỳ vọng; tiêu chí OOS kiểm tra khả năng nhận diện thiếu bằng chứng và không gắn trích dẫn trên 8 truy vấn ngoài phạm vi (tổng hợp sau khi áp dụng ngưỡng lọc $\tau=0{,}43$ và kiểm tra lại nhánh ngữ pháp).*

Sau khi áp dụng ngưỡng lọc và kiểm tra lại nhánh ngữ pháp, kết quả tổng hợp hai miền đạt 8/8 truy vấn ngoài phạm vi đều ghi nhận trạng thái thiếu bằng chứng và không phát sinh trích dẫn giả. Cụ thể, 4/4 truy vấn OOS ngữ pháp bị chặn ngay tại ngưỡng tương đồng cosin tối thiểu $\tau=0{,}43$ với cực đại quan sát là 0,4263 (khoảng đệm quan sát chỉ 0,0037 trên mẫu nhỏ, cho thấy cần kiểm tra thêm độ ổn định của ngưỡng trên tập OOS độc lập lớn hơn), trong khi 4/4 truy vấn OOS bài viết có điểm cosin tối đa 0,5668 (vượt 0,43) và được từ chối tại bước kiểm tra căn cứ ở tầng sinh. Tuy nhiên, hai miền vẫn khác nhau về cách phản hồi: nhánh bài viết từ chối sinh đoạn phân tích cho cả 4/4 truy vấn OOS, còn nhánh ngữ pháp vẫn sinh lời giải thích chung không gắn trích dẫn. Hơn nữa, việc 18/20 phản hồi khớp nguồn kỳ vọng mới xác nhận tính truy nguyên nguồn học liệu, chưa thay thế thẩm định chuyên gia về tính chính xác của lập luận sư phạm.

Đối với phân hệ chấm bài viết hai giai đoạn (Mục 3.3.3), khóa luận đánh giá trực tiếp trên tập 35 bài luận nội bộ gồm 15 bài Task 1 và 20 bài Task 2; điểm tham chiếu nội bộ của tập này chưa có giám khảo IELTS độc lập chấm mù. Quy trình dùng gpt-oss-120b cho giai đoạn ước lượng sơ bộ và gpt-oss-20b cho giai đoạn chấm chi tiết bốn tiêu chí IELTS Writing [16], kết hợp ràng buộc ngân sách ngữ cảnh cùng quy tắc sàng lọc trùng khớp từ vựng tại Công thức (3.2). Tập $A$ ký hiệu tập các bài nhận được điểm ở lượt gửi đầu tiên. Để đối chiếu hiệu quả của cơ chế điều tiết giới hạn tần suất và đa dạng hóa truy xuất dẫn chứng (Mục 3.3.3), Bảng 5.11 trình bày song song kết quả đo trước cải thiện và sau cải thiện trên cùng tập 35 bài (kiểm tra chống rò rỉ xác nhận 0 đoạn trùng dài từ 12 từ trở lên giữa 35 bài kiểm thử với 120 đoạn bài mẫu trong kho học liệu).

**Bảng 5.11.** Kết quả đánh giá phân hệ chấm bài viết hai giai đoạn trên 35 bài luận nội bộ trước và sau cải thiện ổn định và trích dẫn

| Giai đoạn và nhiệm vụ | Hoàn tất có điểm | $\mathrm{MAE}_A$ (điểm) | Lệch ≤ 0,5 trên tập có điểm | Hoàn tất và lệch ≤ 0,5 (toàn tập) | Tiêu chí có trích dẫn |
| :--- | :---: | ---: | :---: | :---: | :---: |
| Trước cải thiện: Task 1 (15 bài) | 13/15 (86,7%) | 0,8077 | 7/13 (53,8%) | 7/15 (46,7%) | 10/52 (19,2%) |
| Trước cải thiện: Task 2 (20 bài) | 12/20 (60,0%) | 0,5000 | 8/12 (66,7%) | 8/20 (40,0%) | 14/48 (29,2%) |
| Trước cải thiện: Gộp 35 bài | 25/35 (71,4%) | 0,6600 | 15/25 (60,0%) | 15/35 (42,9%) | 24/100 (24,0%) |
| Sau cải thiện: Task 1 (15 bài) | 15/15 (100,0%) | 0,9333 | 9/15 (60,0%) | 9/15 (60,0%) | 36/60 (60,0%) |
| Sau cải thiện: Task 2 (20 bài) | 20/20 (100,0%) | 0,6000 | 14/20 (70,0%) | 14/20 (70,0%) | 35/80 (43,8%) |
| **Sau cải thiện: Gộp toàn tập (35 bài)** | **35/35 (100,0%)** | **0,7429** | **23/35 (65,7%)** | **23/35 (65,7%)** | **71/140 (50,7%)** |

Ở cấu hình trước cải thiện, chỉ 25/35 bài hoàn tất ở lượt gửi đầu với $\mathrm{MAE}_A=0{,}6600$ điểm và 80,0% lệch không quá 1,0 điểm (riêng 13 bài Task 1 đạt $\mathrm{MAE}_A=0{,}8077$, thấp hơn mức $\mathrm{MAE}=1{,}0385$ của mốc dự đoán hằng số 7,0 trên cùng tập bài). Độ trễ toàn tập đạt 9,63 giây ở P50 và 14,67 giây ở P95 (riêng 25 bài có điểm đạt P95 bằng 13,63 giây), còn tỷ lệ phủ trích dẫn mới đạt 24/100 tiêu chí (6, 4, 7 và 7 bài trên bốn tiêu chí; tổng 25/25 trích dẫn hợp lệ). Đáng chú ý, 10 bài trải trên dải điểm 6,0–9,0 bị bỏ sót do giới hạn tần suất (mức 9,0 chỉ có 3/5 bài nhận được điểm), tạo nguy cơ thiên lệch chọn mẫu do dữ liệu khuyết.

Sau khi áp dụng cơ chế điều tiết tần suất và đa dạng hóa dẫn chứng, tỷ lệ hoàn tất đạt 35/35 bài (100,0%, loại bỏ dữ liệu khuyết). Tỷ lệ bài vừa hoàn tất vừa lệch không quá 0,5 điểm trên toàn tập tăng từ 42,9% (15/35) lên 65,7% (23/35), còn tỷ lệ lệch không quá 1,0 điểm đạt 71,4% (25/35). Sai số tuyệt đối trung bình trên đủ 35 bài đạt 0,7429 điểm (Task 2 đạt 0,6000; Task 1 đạt 0,9333; bốn tiêu chí lần lượt là 0,7714 cho hoàn thành yêu cầu, 0,7571 cho mạch lạc, 0,8857 cho từ vựng và 0,7857 cho ngữ pháp). Phân tách riêng nhóm 10 bài từng thất bại trước đây cho thấy sai số trung bình đạt 0,7000 điểm, thấp hơn mức 0,7600 của nhóm 25 bài từng hoàn tất, xác nhận nhóm bị khuyết không có sai lệch cao hơn bất thường. Độ phủ trích dẫn tăng hơn gấp đôi từ 24,0% (24/100) lên 50,7% (71/140 tiêu chí, gồm 60,0% ở Task 1 và 43,8% ở Task 2) với toàn bộ 71/71 trích dẫn khớp nguồn truy xuất và không dùng dẫn chứng dự phòng; độ trễ chỉ tăng nhẹ từ 9,63 lên 10,14 giây ở P50 và từ 14,67 lên 15,97 giây ở P95. Dù vậy, hai giới hạn sư phạm vẫn cần giữ rõ khi diễn giải Bảng 5.11: điểm tham chiếu vẫn là mốc nội bộ chưa qua giám khảo IELTS chấm mù độc lập, và tỷ lệ trích dẫn khớp nguồn mới xác nhận tính truy nguyên từ vựng theo Công thức (3.2) chứ chưa thay thế thẩm định chuyên gia về độ trung thành lập luận.

Cuối cùng, đối với phân hệ sửa lỗi và giải thích ngữ pháp trên 36 văn bản nội bộ (28 văn bản có lỗi và 8 văn bản không lỗi) sử dụng gpt-oss-20b, Bảng 5.12 đối chiếu chỉ số $F_{0{,}5}$ [31] theo ba tiêu chuẩn khớp lỗi từ chặt đến lỏng.

**Bảng 5.12.** Kết quả sửa lỗi ngữ pháp trên 36 văn bản nội bộ theo ba tiêu chuẩn đối chiếu

| Tiêu chuẩn đối chiếu | Chỉ số $F_{0{,}5}$ | Chi tiết số đếm và hành vi |
| :--- | ---: | :--- |
| Khớp chặt đồng thời vùng ký tự, chuỗi gốc và nội dung thay thế | 0,3974 | 12 thao tác đúng, 18 sai, 19 bỏ sót; nhạy mạnh với cách chia biên ký tự |
| Đối chiếu thao tác sửa ở cấp độ từ theo ERRANT [5] | 0,9006 | 29 thao tác đúng, 3 sai, 4 bỏ sót trên tổng 33 thao tác tham chiếu |
| Định vị giao vùng ký tự chứa lỗi | 0,9603 | Định vị chính xác phần lớn vùng lỗi; ghi nhận 1 cảnh báo giả trên 8 văn bản không lỗi |

Chênh lệch rất lớn giữa khớp chặt vùng ký tự (0,3974) và đối chiếu cấp từ theo ERRANT (0,9006) xác nhận nhận định lý thuyết ở Mục 2.3.2. Khi mô hình tạo câu đích đúng ngữ pháp nhưng mở rộng biên sửa hơn đáp án mẫu, tiêu chuẩn khớp chặt vẫn phạt nặng; do đó mọi báo cáo sửa lỗi ngữ pháp cần nêu rõ tiêu chuẩn đối chiếu và kiểm tra tính đúng đắn của toàn câu sau khi áp dụng bản sửa. Ở nhiệm vụ giải thích lỗi ngữ pháp (GEE) [6], toàn bộ 30/30 lời giải thích mẫu đều đáp ứng quy tắc kiểm tra cấu trúc trích dẫn tự động, nhưng chưa có lượt nào (0/30) được chuyên gia ngôn ngữ chấm mù về tính đúng đắn sư phạm.

## 5.6. Tiểu kết Chương 5

Chương 5 đã trình bày thực nghiệm đối chứng cho RQ2 qua hai giai đoạn cùng đánh giá thăm dò các phân hệ hỗ trợ của Langfens. Với RQ2, đợt cơ sở 360 lượt xác nhận phương án C vượt A và B trên đầu ra Reading nguyên trạng (24/30 so với 0/30, ủng hộ H2a), nhưng phép chuẩn hóa $\mathcal T$ cho thấy chênh lệch này chủ yếu xuất phát từ hai quy ước cấp nhóm câu hỏi (B tăng lên 27/30 so với 25/30 của C ở đợt 2). Đợt kiểm chứng mở rộng 600 lượt sau chuẩn hóa siêu dữ liệu ngay từ đặc tả và lược đồ đã củng cố trực tiếp nhận định đó. Phương án B đạt 98/100 đề Reading (98/100 đủ điều kiện nhập) và 100/100 đề Grammar, ngang bằng tỷ lệ đạt kỹ thuật của phương án C (98/100 và 100/100; 97/100 và 100/100 đủ điều kiện nhập) nhưng giảm chi phí mỗi đề đạt tới 5,17 lần ở Reading, 3,47 lần ở Grammar và 4,63 lần khi gộp hai miền (ủng hộ H2b). Trên kiểm chứng 100 đề Reading đầy đủ 40 câu ba đoạn văn (300 đề), phương án C tách biệt rõ so với B và A (84/100 so với 66/100 và 43/100; $p=6{,}43\times 10^{-3}$ cho C–B) nhưng có chi phí mỗi đề đạt cao gấp 4,19 lần B, cho thấy ghép ba phiên sinh đơn đoạn của B vẫn tối ưu hơn sinh nguyên khối 40 câu.

Ở các phân hệ hỗ trợ, đánh giá thăm dò ghi nhận 24/24 lượt thoại không bị cắt phần cuối, kiểm soát 8/8 OOS trong RAG và $F_{0{,}5}=0{,}9006$ theo ERRANT. Sau cải thiện điều tiết tần suất và đa dạng hóa dẫn chứng, phân hệ chấm viết nâng tỷ lệ hoàn tất từ 25/35 lên 35/35 (100,0%, MAE 0,7429 điểm, 65,7% lệch không quá 0,5 điểm) và nâng độ phủ trích dẫn từ 24,0% lên 50,7% tiêu chí (71/71 trích dẫn khớp nguồn); tuy nhiên, hệ thống vẫn còn hạn chế về từ chối nhầm khi nhập vai, sai số Task 1 lớn hơn Task 2 và thiếu thẩm định mù của chuyên gia IELTS. Đặt cạnh kết quả RQ1 ở Chương 4, cả hai nhánh thực nghiệm đều củng cố nhận định trung tâm của khóa luận rằng tiêu chuẩn kỹ thuật tự động chỉ là màng lọc sơ bộ và không thể thay thế thẩm định chuyên môn. Tiếp theo, Chương 6 tổng kết toàn bộ kết quả nghiên cứu, các hạn chế chính và hướng phát triển cho đề tài.

---

# CHƯƠNG 6. KẾT LUẬN VÀ HƯỚNG PHÁT TRIỂN

*Chương này tổng hợp các kết quả nghiên cứu chính của nền tảng Langfens đối chiếu theo từng câu hỏi nghiên cứu và phạm vi áp dụng. Trên cơ sở bằng chứng thực nghiệm và kết quả rà soát hệ thống, chương làm rõ các hạn chế còn tồn tại về thẩm định sư phạm, dữ liệu, kiến trúc và bản quyền, đồng thời đề xuất các hướng phát triển khả thi cho giai đoạn tiếp theo.*

## 6.1. Kết quả nghiên cứu

Khóa luận đã thiết kế, triển khai và đánh giá nền tảng tự học IELTS Langfens trên kiến trúc bảo toàn phiên bản đề có cấu trúc và quyền kiểm soát bộ nhớ cá nhân của người học. Nền tảng tích hợp trợ lý hội thoại giọng nói, chẩn đoán lỗi phát âm cấp âm vị, phản hồi bài viết và ngữ pháp có căn cứ học liệu, cùng quy trình sinh đề đa tác nhân gắn với thẩm định thủ công trước khi phát hành. Trên nền hệ thống này, khóa luận đã thực hiện hai chuỗi thực nghiệm đối chứng để trả lời RQ1 và RQ2; Bảng 6.1 tổng hợp các kết quả chính theo ba mục tiêu và phạm vi áp dụng.

**Bảng 6.1.** Tổng hợp kết quả nghiên cứu chính và phạm vi áp dụng của Langfens

| Nội dung nghiên cứu | Bằng chứng thực nghiệm chính | Phạm vi áp dụng và ý nghĩa |
| :--- | :--- | :--- |
| Kiến trúc hệ thống và bất biến nghiệp vụ | Triển khai 12 dịch vụ tách biệt trên 9 miền dữ liệu; cố định bản chụp đề bất biến $S_a$ khi giao bài có cấu trúc (Công thức (3.1)); tách riêng tám khóa bí mật kênh nội bộ; chuyển bản thu phát âm sang lưu trữ đối tượng dùng chung và áp dụng khóa hàng không chặn cho hàng đợi chấm viết cùng bộ nhớ cá nhân ba tầng. | Đáp ứng mục tiêu nền tảng kỹ thuật; tách biệt trạng thái làm bài, cô lập rủi ro bảo mật nội bộ và mở đường mở rộng đa nút (cần kiểm thử chịu tải cụm thực tế) |
| RQ1: đối chứng với Koel0 nguyên bản | So với Koel0 nguyên bản (CTC–Levenshtein), Conformer 18K tăng 8,00 điểm phần trăm micro-$F_1$ trên Held-6 (0,6738 so với 0,5938), tăng 4,06 điểm phần trăm trên SAA-27 ngoài danh sách kho tinh chỉnh Koel0 và giảm tương đối 95,1% FA/câu trên TIMIT Core (0,2292 so với 4,6354) (Mục 4.3). | Có cơ sở sử dụng bộ phân loại chuyên biệt trên nền Koel0 cho chế độ luyện đọc theo văn bản mẫu, đồng thời minh bạch hóa nguồn và cơ chế nhãn mềm của 12.818 đoạn chưa gán nhãn |
| RQ1: kiểm định giả thuyết H1 (kiến trúc) | Trên cùng đặc trưng Koel0 và tập 18K, Conformer 18K có micro-$F_1$ thấp hơn BiGRU 18K trên EpaDB TEST (0,6954 so với 0,6960), dù $F_1$ chèn âm trên Held-6 cao hơn 4,94 điểm phần trăm; cả 8 KTC 95% so với BiGRU và Interleaved đều chứa 0 (Mục 4.3.1). | Không xác nhận giả thuyết H1; lựa chọn Conformer chỉ dựa trên ưu thế phát hiện lỗi chèn ở chế độ luyện đọc theo mẫu, không suy rộng sang lời nói tự do |
| RQ1: tương quan ngoài miền IELTS | Trên 93 bản ghi độc lập với cả Koel0 và Conformer 18K, Spearman đạt −0,4467; phân tầng hậu nghiệm đạt −0,7166 trên 71 bài thi liên tục (nội kênh 55 bản/3 kênh: $\rho_{\mathrm{in}}=-0{,}5597$; Fisher-$z$ −0,5612), nhưng gần 0 ở 22 video bình luận xen kẽ (+0,0461) (Mục 4.4). | Chỉ dùng wPER làm tín hiệu gợi ý luyện tập và cần kiểm soát nguồn giọng nói; không bao quát trọng âm, ngữ điệu [22] và không đủ căn cứ quy đổi sang điểm IELTS |
| RQ2: kiểm định giả thuyết H2a và kiểm chứng mở rộng | Cơ sở 360 lượt: Reading nguyên trạng C đạt 24/30 mỗi đợt, A và B đạt 0/30 ($p=1{,}192\times 10^{-7}$); sau chuẩn hóa đợt 2, B đạt 27/30 so với C 25/30 ($p=0{,}727$). Mở rộng 600 lượt sau chuẩn hóa lược đồ: B đạt 98/100 Reading (98/100 sẵn sàng nhập) và 100/100 Grammar, ngang C (98/100, 97/100 sẵn sàng nhập; 100/100 Grammar) và vượt A (81/100; 96/100). Đề đầy đủ 40 câu ($n=100$, 300 đề): C đạt 84/100, vượt có ý nghĩa B (66/100, $p=6{,}43\times 10^{-3}$) và A (43/100, $p=2{,}72\times 10^{-8}$) (Mục 5.3–5.4). | Ủng hộ H2a trên đầu ra Reading nguyên trạng và xác định ngưỡng độ phức tạp: chuẩn hóa siêu dữ liệu giúp B ngang C ở đề đơn đoạn và ngữ pháp, còn C chỉ vượt khi sinh nguyên khối 40 câu; tuy nhiên ghép ba phiên đơn đoạn của B vẫn có lợi thế hơn về cả xác suất hợp lệ lẫn chi phí |
| RQ2: kiểm định giả thuyết H2b (nguồn lực) | Đợt cơ sở: chi phí mỗi đề đạt của C gấp 2,46–4,29 lần B. Đợt mở rộng 600 lượt: chi phí mỗi đề đạt của C gấp 5,17 lần B ở Reading (0,03305 so với 0,00639 USD), 3,47 lần ở Grammar (0,01013 so với 0,00291 USD) và 4,63 lần khi gộp hai miền (tiết kiệm 78,4% chi phí, 88,2% token); thời gian trung vị cao gấp 1,98–2,68 lần. Trên 100 đề 40 câu, chi phí mỗi đề đạt của C gấp 4,19 lần B (0,06158 so với 0,01468 USD; token gấp 7,97 lần) (Mục 5.3–5.4). | Ủng hộ H2b trong mọi điều kiện có chi phí xác định; phương án tự rà soát tuần tự (B) kết hợp lược đồ chuẩn hóa và ghép đơn đoạn là lựa chọn tối ưu chi phí cho vận hành |
| Các phân hệ hỗ trợ học tập (thăm dò) | Trợ lý thoại: 24/24 lượt không cắt cuối (TTFA P50 = 1.819,3 ms; E2E P50 = 1.883,3 ms), gợi nhớ từ khóa 9/12. RAG: khớp nguồn 18/20, kiểm soát 8/8 OOS. Chấm viết sau cải thiện: 35/35 hoàn tất (100,0%), MAE 0,7429 điểm (Task 2: 0,6000; Task 1: 0,9333), 65,7% lệch ≤ 0,5 điểm, 50,7% tiêu chí có trích dẫn (71/71 khớp nguồn). Sửa ngữ pháp: $F_{0{,}5}=0{,}9006$ theo ERRANT và GEE đạt 30/30 cấu trúc trích dẫn (Mục 5.5). | Xác nhận tính khả thi tích hợp và khắc phục được hai điểm nghẽn chính của chấm viết (tỷ lệ hoàn tất và độ phủ trích dẫn), song vẫn cần thẩm định mù của chuyên gia IELTS |

Kết quả của hai hướng nghiên cứu cùng khẳng định một nguyên tắc xuyên suốt: *tính hợp lệ kỹ thuật không đồng nghĩa với giá trị sư phạm*. Với chẩn đoán phát âm, tăng độ thu hồi lỗi trên tập chuẩn kéo theo gia tăng cảnh báo giả trên các âm đọc đúng và biến thiên mạnh giữa từng nhóm âm vị; giao diện vì thế cần giúp người học nghe đối chiếu thay vì đưa ra phán quyết cứng nhắc. Với sinh đề luyện tập, vượt qua bốn tiêu chí kiểm định giúp sàng lọc nhanh sai sót hình thức nhưng vẫn có thể tạo ra câu hỏi kém giá trị đo lường, như ví dụ về bia Rosetta. Do đó, người duyệt vẫn phải thẩm định chất lượng và cố định phiên bản trước khi phát hành. Ở cấp hệ thống, Langfens giữ nguyên phiên bản đề đã giao cho các bài thi có cấu trúc (Công thức (3.1)) và chỉ kích hoạt bộ nhớ dài hạn khi người học đồng ý tường minh.

## 6.2. Hạn chế của nghiên cứu

Bên cạnh các kết quả đạt được, khóa luận còn tồn tại bốn nhóm hạn chế chính về thẩm định sư phạm, dữ liệu và mô hình, kiến trúc và các phân hệ hỗ trợ, cùng bản quyền và tuân thủ pháp lý:

1. Thẩm định sư phạm và thiết kế đối chứng: khóa luận chưa thực hiện thực nghiệm can thiệp mù dài hạn trên người học thực tế để đo tiến bộ phát âm hay kỹ năng làm bài. Dù bốn gói thẩm định mù có niêm phong toàn vẹn đã được chuẩn bị sẵn cho phát âm, sinh đề, chấm viết và giải thích lỗi ngữ pháp (Mục 1.3.2), các sản phẩm sinh ra vẫn chưa có chuyên gia khảo thí IELTS chấm mù ghép cặp. Trong thực nghiệm RQ2, cơ chế phân vai, quyền gọi công cụ kiểm định và ngân sách sửa lỗi thay đổi đồng thời giữa A, B và C nên chưa tách biệt được đóng góp độc lập của từng yếu tố, và kịch bản ghép đề 40 câu từ ba phiên đơn đoạn mới được ước lượng độc lập từ tỷ lệ đạt đơn đoạn thay vì đánh giá liên đoạn.
2. Dữ liệu và mô hình trong RQ1: do hồ sơ mô hình nền Koel0 [14], [18] liệt kê L2-ARCTIC (đủ 24 người nói), EpaDB, TIMIT và SpeechOcean762 trong bảy kho tinh chỉnh nhưng không công bố danh sách chia người nói, chưa thể loại trừ khả năng mô hình nền đã tiếp xúc với một phần bốn tập kiểm thử này (trừ SAA-27 và kho thi thử IELTS ngoài miền). Bộ trọng số Conformer 18K kế thừa có số mô hình hợp nhất khác BiGRU (3 so với 5), được chọn qua khảo sát 31 ứng viên và bài toán cấp âm vị S/O/I chưa bao quát trọng âm hay ngữ điệu [22]. Tập lời nói tự phát tách riêng người nói mới gồm 5 người (24 bản). Trên kho 487 bản ghi thi thử IELTS, tín hiệu chưa tách giọng thí sinh khỏi giám khảo hoặc bình luận viên, điểm phát âm chưa có hai người chấm độc lập và phép phân tích chưa khử phụ thuộc giữa nhiều bản ghi của cùng thí sinh hay cùng kênh.
3. Các phân hệ hỗ trợ và thiết kế hệ thống: đánh giá các phân hệ hỗ trợ vẫn dừng ở mẫu nội bộ cỡ nhỏ, chưa đại diện cho người học thực tế. Điểm tham chiếu của 35 bài luận chưa có giám khảo IELTS chấm mù và sai số Task 1 (MAE 0,9333 điểm) vẫn cao hơn Task 2 (0,6000 điểm) do chưa xử lý trực tiếp hình ảnh biểu đồ; tương tự, 30 lời giải thích lỗi ngữ pháp (GEE) chưa có chuyên gia chấm mù. Ở trợ lý hội thoại, bộ lọc chống lạc đề vẫn từ chối nhầm ở lượt cuối kịch bản nhập vai tình huống (gợi nhớ từ khóa chung 9/12) và cách ứng xử với truy vấn ngoài phạm vi (OOS) chưa đồng nhất giữa nhánh ngữ pháp và bài viết. Về kiến trúc, bài viết và bài nói vẫn lưu văn bản đề tại thời điểm nộp hoặc chấm bài thay vì cố định bản chụp ngay khi mở bài. Đồng thời, cấu hình triển khai nhiều bản sao hướng đa nút mới dừng ở kiểm chứng ngoại tuyến, chưa qua thử tải trên cụm vận hành thực tế.
4. Bản quyền dữ liệu, giấy phép mô hình và tuân thủ pháp lý: kết quả rà soát giấy phép (Mục 1.3.2) chỉ rõ năm thành phần rủi ro cao cần xử lý trước khi vận hành thương mại. Nhóm này gồm Koel0 (AGPL-3.0 [14]), bộ trọng số Conformer 18K (kế thừa L2-ARCTIC và EpaDB theo điều khoản CC BY-NC 4.0 [4], [9], TIMIT thuộc LDC [11] cùng nguồn tiếng Anh đa giọng chưa chuẩn hóa giấy phép), eSpeak NG (GPL-3.0 [15]), máy chủ lưu trữ đối tượng (AGPL-3.0) và 487 bản ghi thi thử công khai chưa xác minh quyền tái sử dụng; kho đánh giá mở rộng SAA cũng chịu điều khoản phi thương mại CC BY-NC-SA 4.0 [10]. Ngoài ra, hệ thống cần bổ sung trang ghi công cho từ điển lõi phái sinh từ Wiktionary và danh sách từ vựng học thuật (CC BY-SA 4.0), rà soát điều khoản máy chủ bộ nhớ đệm nguồn mở cùng dịch vụ mô hình ngôn ngữ bên ngoài, và hoàn thiện hồ sơ tuân thủ Luật Bảo vệ dữ liệu cá nhân số 91/2025/QH15 [13] về thời hạn lưu trữ bản thu và quyền dữ liệu của người học.

## 6.3. Hướng phát triển

Từ các hạn chế đã phân tích, khóa luận đề xuất ba hướng phát triển trọng tâm cho các giai đoạn tiếp theo:

1. Thực thi thẩm định mù chuyên gia và thực nghiệm trên người học thực tế: bàn giao bốn gói thẩm định mù đã niêm phong cho đội ngũ giảng viên hoặc giám khảo IELTS độc lập nhằm đánh giá độ rõ, phương án nhiễu và tính phù hợp trình độ của đề sinh tự động theo khung QGEval [7], độ chính xác điểm và độ trung thành trích dẫn của chấm viết, cùng tính sư phạm của lời giải thích ngữ pháp và phản hồi phát âm. Đồng thời, tổ chức thực nghiệm can thiệp có nhóm đối chứng trên người học thực tế (đo trước, sau và duy trì trên cả câu đã luyện lẫn câu mới) để kiểm chứng hiệu quả học tập thực sự. Với RQ2, bổ sung thiết kế đối chứng cô lập riêng từng yếu tố công cụ kiểm định và phân vai, đồng thời triển khai cơ chế ghép đề Reading đầy đủ 40 câu từ ba phiên đơn đoạn của phương án B.
2. Nâng cao chất lượng phản hồi học thuật và thử tải đa nút: tinh chỉnh bộ lọc phạm vi cho chế độ nhập vai tình huống của trợ lý thoại, thống nhất cách phản hồi truy vấn ngoài phạm vi giữa nhánh ngữ pháp và bài viết, bổ sung năng lực đọc hiểu biểu đồ cho chấm bài viết Task 1 để thu hẹp khoảng cách sai số so với Task 2. Về hạ tầng, thực hiện kiểm thử chịu tải và chuyển đổi dự phòng thực tế trên cụm nhiều nút cho hàng đợi chấm viết cùng kho lưu trữ đối tượng dùng chung, bổ sung chính sách xóa bản thu định kỳ và cố định bản chụp đề ngay khi mở bài cho cả bài viết lẫn bài nói.
3. Thay thế thành phần vướng giấy phép và mở rộng học liệu có kiểm soát: trước khi vận hành thương mại, huấn luyện lại mô hình chẩn đoán phát âm theo quy trình sạch chỉ dùng nền tảng và dữ liệu cho phép thương mại (như SpeechOcean762 CC BY 4.0 [12] và dữ liệu tự thu có đồng thuận), thay thế bộ tổng hợp giọng nói GPL-3.0 bằng mô hình giấy phép mở thoáng và tái đánh giá đối chứng trên cùng bộ dữ liệu chuẩn. Khi mở rộng kho học liệu cho RAG, cần tách nguồn bổ sung khỏi 349 mục lõi tự biên soạn, chuẩn hóa siêu dữ liệu, cân bằng dải điểm và kiểm tra trùng lặp với tập đánh giá.

Khóa luận đã xây dựng nền tảng tự học IELTS Langfens và thực hiện hai nghiên cứu đối chứng về chẩn đoán phát âm và sinh đề luyện tập, kèm đánh giá thăm dò các phân hệ hỗ trợ. Kết quả cho thấy chuẩn hóa đặc tả và cải thiện kiến trúc kỹ thuật giúp nâng tỷ lệ hoàn tất và giảm đáng kể chi phí vận hành, nhưng các chỉ số tự động chỉ là màng lọc sơ bộ và chưa thể thay thế thẩm định chuyên môn hay thực nghiệm trên người học trước khi triển khai rộng rãi.

---

# TÀI LIỆU THAM KHẢO

[1] A. Radford, J. W. Kim, T. Xu, G. Brockman, C. McLeavey, and I. Sutskever, “Robust speech recognition via large-scale weak supervision,” in *Proc. 40th Int. Conf. Mach. Learn. (ICML)*, PMLR, vol. 202, Honolulu, HI, USA, July 2023, pp. 28492–28518.

[2] A. Baevski, Y. Zhou, A. Mohamed, and M. Auli, “wav2vec 2.0: A framework for self-supervised learning of speech representations,” in *Adv. Neural Inf. Process. Syst.*, vol. 33, Dec. 2020, pp. 12449–12460.

[3] S. M. Witt and S. J. Young, “Phone-level pronunciation scoring and assessment for interactive language learning,” *Speech Commun.*, vol. 30, nos. 2–3, pp. 95–108, Feb. 2000, doi: 10.1016/S0167-6393(99)00044-8.

[4] G. Zhao *et al.*, “L2-ARCTIC: A non-native English speech corpus,” in *Proc. Interspeech*, Hyderabad, India, Sept. 2018, pp. 2783–2787, doi: 10.21437/Interspeech.2018-1110.

[5] C. Bryant, M. Felice, and T. Briscoe, “Automatic annotation and evaluation of error types for grammatical error correction,” in *Proc. 55th Annu. Meeting Assoc. Comput. Linguist. (ACL)*, vol. 1, Vancouver, BC, Canada, July 2017, pp. 793–805, doi: 10.18653/v1/P17-1074.

[6] Y. Song, K. Krishna, R. Bhatt, K. Gimpel, and M. Iyyer, “GEE! Grammar error explanation with large language models,” in *Findings Assoc. Comput. Linguist.: NAACL*, Mexico City, Mexico, June 2024, pp. 754–781, doi: 10.18653/v1/2024.findings-naacl.49.

[7] W. Fu, B. Wei, J. Hu, Z. Cai, and J. Liu, “QGEval: Benchmarking multi-dimensional evaluation for question generation,” in *Proc. Conf. Empirical Methods Natural Lang. Process. (EMNLP)*, Miami, FL, USA, Nov. 2024, pp. 11783–11803, doi: 10.18653/v1/2024.emnlp-main.658.

[8] Q. Wu *et al.*, “AutoGen: Enabling next-gen LLM applications via multi-agent conversations,” in *Proc. Conf. Lang. Modeling (COLM)*, Philadelphia, PA, USA, Oct. 2024, pp. 6490–6535, doi: 10.52202/087200-0266.

[9] J. Vidal, L. Ferrer, and L. Brambilla, “EpaDB: A database for development of pronunciation assessment systems,” in *Proc. Interspeech*, Graz, Austria, Sept. 2019, pp. 589–593, doi: 10.21437/Interspeech.2019-1839.

[10] S. Weinberger, *Speech Accent Archive*. Fairfax, VA, USA: George Mason University, 2015. Accessed: Dec. 28, 2026. [Online]. Available: [https://accent.gmu.edu/](https://accent.gmu.edu/)

[11] J. S. Garofolo *et al.*, 1993, “TIMIT Acoustic-Phonetic Continuous Speech Corpus,” distributed by Linguistic Data Consortium, dataset LDC93S1, doi: 10.35111/17gk-bn40.

[12] J. Zhang *et al.*, “speechocean762: An open-source non-native English speech corpus for pronunciation assessment,” in *Proc. Interspeech*, Brno, Czechia, Aug. 2021, pp. 3710–3714, doi: 10.21437/Interspeech.2021-1259.

[13] Quốc hội nước Cộng hòa xã hội chủ nghĩa Việt Nam, *Luật Bảo vệ dữ liệu cá nhân số 91/2025/QH15*, ban hành ngày 26/06/2025, có hiệu lực từ ngày 01/01/2026. Accessed: Dec. 28, 2026. [Online]. Available: [https://vanban.chinhphu.vn/?pageid=27160&docid=214590](https://vanban.chinhphu.vn/?pageid=27160&docid=214590)

[14] Koel Labs, “KoelLabs/xlsr-english-01: English phonetic transcription model,” Hugging Face, 2025. Accessed: Dec. 28, 2026. [Online]. Available: [https://huggingface.co/KoelLabs/xlsr-english-01](https://huggingface.co/KoelLabs/xlsr-english-01)

[15] eSpeak NG Project, “eSpeak NG: Open source speech synthesizer,” GitHub. Accessed: Dec. 28, 2026. [Online]. Available: [https://github.com/espeak-ng/espeak-ng](https://github.com/espeak-ng/espeak-ng)

[16] IELTS, “Writing band descriptors,” IELTS Partners, 2023. Accessed: Dec. 28, 2026. [Online]. Available: [https://ielts.org/cdn/ielts-downloadable-assets/ielts-guidance-and-support/ielts-guides/ielts-writing-band-descriptors.pdf](https://ielts.org/cdn/ielts-downloadable-assets/ielts-guidance-and-support/ielts-guides/ielts-writing-band-descriptors.pdf)

[17] A. Conneau, A. Baevski, R. Collobert, A. Mohamed, and M. Auli, “Unsupervised cross-lingual representation learning for speech recognition,” in *Proc. Interspeech*, Brno, Czechia, Aug. 2021, pp. 2426–2430, doi: 10.21437/Interspeech.2021-329.

[18] A. Metzger, A. Srivastava, and R. Mukhamedvaleev, “Scaling human and G2P supervision for robust phonetic transcription,” in *Proc. Interspeech*, Sydney, Australia, Sept. 2026, pp. 575–580, doi: 10.21437/Interspeech.2026-3271.

[19] A. Graves, S. Fernández, F. Gomez, and J. Schmidhuber, “Connectionist temporal classification: Labelling unsegmented sequence data with recurrent neural networks,” in *Proc. 23rd Int. Conf. Mach. Learn. (ICML)*, Pittsburgh, PA, USA, June 2006, pp. 369–376, doi: 10.1145/1143844.1143891.

[20] A. Gulati *et al.*, “Conformer: Convolution-augmented Transformer for speech recognition,” in *Proc. Interspeech*, Shanghai, China, Oct. 2020, pp. 5036–5040, doi: 10.21437/Interspeech.2020-3015.

[21] A. J. Viterbi, “Error bounds for convolutional codes and an asymptotically optimum decoding algorithm,” *IEEE Trans. Inf. Theory*, vol. 13, no. 2, pp. 260–269, Apr. 1967, doi: 10.1109/TIT.1967.1054010.

[22] IELTS, “Speaking band descriptors,” IELTS Partners, 2023. Accessed: Dec. 28, 2026. [Online]. Available: [https://ielts.org/cdn/ielts-downloadable-assets/ielts-guidance-and-support/ielts-guides/ielts-speaking-band-descriptors.pdf](https://ielts.org/cdn/ielts-downloadable-assets/ielts-guidance-and-support/ielts-guides/ielts-speaking-band-descriptors.pdf)

[23] A. Madaan *et al.*, “Self-Refine: Iterative refinement with self-feedback,” in *Adv. Neural Inf. Process. Syst.*, vol. 36, Dec. 2023, pp. 46534–46594, doi: 10.52202/075280-2019.

[24] J. Huang *et al.*, “Large language models cannot self-correct reasoning yet,” in *Proc. Int. Conf. Learn. Represent. (ICLR)*, Vienna, Austria, May 2024.

[25] A. Wright, H. Andrews, B. Hutton, and G. Dennis, “JSON Schema: A media type for describing JSON documents (Draft 2020-12),” IETF Internet-Draft draft-bhutton-json-schema-01, June 2022. Accessed: Dec. 28, 2026. [Online]. Available: [https://json-schema.org/draft/2020-12/json-schema-core](https://json-schema.org/draft/2020-12/json-schema-core)

[26] P. Lewis *et al.*, “Retrieval-augmented generation for knowledge-intensive NLP tasks,” in *Adv. Neural Inf. Process. Syst.*, vol. 33, Dec. 2020, pp. 9459–9474.

[27] J. Chen, S. Xiao, P. Zhang, K. Luo, D. Lian, and Z. Liu, “M3-Embedding: Multi-linguality, multi-functionality, multi-granularity text embeddings through self-knowledge distillation,” in *Findings Assoc. Comput. Linguist.: ACL*, Bangkok, Thailand, Aug. 2024, pp. 2318–2335, doi: 10.18653/v1/2024.findings-acl.137.

[28] S. Robertson and H. Zaragoza, “The probabilistic relevance framework: BM25 and beyond,” *Found. Trends Inf. Retr.*, vol. 3, no. 4, pp. 333–389, 2009, doi: 10.1561/1500000019.

[29] G. V. Cormack, C. L. A. Clarke, and S. Buettcher, “Reciprocal rank fusion outperforms Condorcet and individual rank learning methods,” in *Proc. 32nd Int. ACM SIGIR Conf. Res. Develop. Inf. Retr.*, Boston, MA, USA, July 2009, pp. 758–759, doi: 10.1145/1571941.1572114.

[30] C. Spearman, “The proof and measurement of association between two things,” *Amer. J. Psychol.*, vol. 15, no. 1, pp. 72–101, Jan. 1904, doi: 10.2307/1412159.

[31] H. T. Ng, S. M. Wu, T. Briscoe, C. Hadiwinoto, R. H. Susanto, and C. Bryant, “The CoNLL-2014 shared task on grammatical error correction,” in *Proc. 18th Conf. Comput. Natural Lang. Learn.: Shared Task (CoNLL)*, Baltimore, MD, USA, June 2014, pp. 1–14, doi: 10.3115/v1/W14-1701.

[32] B. Efron and R. J. Tibshirani, *An Introduction to the Bootstrap*, ser. Monographs on Statistics and Applied Probability, no. 57. New York, NY, USA: Chapman & Hall, 1993.

[33] Q. McNemar, “Note on the sampling error of the difference between correlated proportions or percentages,” *Psychometrika*, vol. 12, no. 2, pp. 153–157, June 1947, doi: 10.1007/BF02295996.

[34] S. Holm, “A simple sequentially rejective multiple test procedure,” *Scand. J. Stat.*, vol. 6, no. 2, pp. 65–70, 1979. Accessed: Dec. 28, 2026. [Online]. Available: [https://www.jstor.org/stable/4615733](https://www.jstor.org/stable/4615733)

[35] J. H. Steiger, “Tests for comparing elements of a correlation matrix,” *Psychol. Bull.*, vol. 87, no. 2, pp. 245–251, Mar. 1980, doi: 10.1037/0033-2909.87.2.245.

[36] X. Xu, Y. Kang, S. Cao, B. Lin, and L. Ma, “Explore wav2vec 2.0 for mispronunciation detection,” in *Proc. Interspeech*, Brno, Czechia, Aug. 2021, pp. 4428–4432, doi: 10.21437/Interspeech.2021-777.

[37] L. Peng, K. Fu, B. Lin, D. Ke, and J. Zhang, “A study on fine-tuning wav2vec2.0 model for the task of mispronunciation detection and diagnosis,” in *Proc. Interspeech*, Brno, Czechia, Aug. 2021, pp. 4448–4452, doi: 10.21437/Interspeech.2021-1344.

[38] M. Yang, K. Hirschi, S. D. Looney, O. Kang, and J. H. L. Hansen, “Improving mispronunciation detection with wav2vec2-based momentum pseudo-labeling for accentedness and intelligibility assessment,” in *Proc. Interspeech*, Incheon, South Korea, Sept. 2022, pp. 4481–4485, doi: 10.21437/Interspeech.2022-11039.

[39] H. Ryu, S. Kim, and M. Chung, “A joint model for pronunciation assessment and mispronunciation detection and diagnosis with multi-task learning,” in *Proc. Interspeech*, Dublin, Ireland, Aug. 2023, pp. 959–963, doi: 10.21437/Interspeech.2023-337.

[40] J. Vidal, P. Riera, and L. Ferrer, “Mispronunciation detection using self-supervised speech representations,” in *Proc. 9th Workshop Speech Lang. Technol. Educ. (SLaTE)*, Dublin, Ireland, Aug. 2023, pp. 71–75, doi: 10.21437/SLaTE.2023-15.

[41] M. Shahin and B. Ahmed, “Phonological-level mispronunciation detection and diagnosis,” in *Proc. Interspeech*, Kos, Greece, Sept. 2024, pp. 307–311, doi: 10.21437/Interspeech.2024-2217.

[42] C. Xiao, S. X. Xu, K. Zhang, Y. Wang, and L. Xia, “Evaluating reading comprehension exercises generated by LLMs: A showcase of ChatGPT in education applications,” in *Proc. 18th Workshop Innov. Use NLP Building Educ. Appl. (BEA)*, Toronto, ON, Canada, July 2023, pp. 610–625, doi: 10.18653/v1/2023.bea-1.52.

[43] A. Säuberli and S. Clematide, “Automatic generation and evaluation of reading comprehension test items with large language models,” in *Proc. 3rd Workshop Tools Resources People REAding DIfficulties (READI)*, Torino, Italy, May 2024, pp. 22–37. Accessed: Dec. 28, 2026. [Online]. Available: [https://aclanthology.org/2024.readi-1.3/](https://aclanthology.org/2024.readi-1.3/)

[44] C. Richardson, *Microservices Patterns: With Examples in Java*. Shelter Island, NY, USA: Manning Publications, 2018.

[45] Council of Europe, *Common European Framework of Reference for Languages: Learning, Teaching, Assessment – Companion Volume*. Strasbourg, France: Council of Europe Publishing, 2020.

[46] P. A. Woźniak, “Optimization of learning,” M.S. thesis, University of Technology in Poznań, Poznań, Poland, 1990, sec. 3.2, SuperMemo algorithm SM-2. Accessed: Dec. 28, 2026. [Online]. Available: [https://super-memory.org/english/ol/sm2.htm](https://super-memory.org/english/ol/sm2.htm)

[47] Speech Group, Carnegie Mellon University, “The Carnegie Mellon University Pronouncing Dictionary (CMUdict),” GitHub. Accessed: Dec. 28, 2026. [Online]. Available: [https://github.com/cmusphinx/cmudict](https://github.com/cmusphinx/cmudict)

---

# PHỤ LỤC A. ĐẶC TẢ NGHIỆP VỤ VÀ MÔ HÌNH HỆ THỐNG

## A.1. Phân công trách nhiệm nghiệp vụ và phạm vi quản lý dữ liệu

Hệ thống Langfens được phân rã thành 12 dịch vụ nghiệp vụ và trí tuệ nhân tạo; mỗi miền trong chín miền dữ liệu nghiệp vụ độc lập có đúng một dịch vụ chịu trách nhiệm quản lý cập nhật (tách biệt với tầng giao diện và cổng truy cập chung). Bảng A.1 tóm tắt phạm vi trách nhiệm nghiệp vụ và miền dữ liệu tương ứng của từng dịch vụ.

**Bảng A.1.** Danh mục 12 dịch vụ, phân hệ AI và phạm vi dữ liệu của Langfens

| STT | Dịch vụ | Trách nhiệm nghiệp vụ chính | Miền dữ liệu sở hữu |
| :---: | :--- | :--- | :--- |
| 1 | Dịch vụ tài khoản | Đăng ký, xác minh danh tính, đăng nhập, quản lý hồ sơ và trạng thái đồng ý lưu bộ nhớ dài hạn | Hồ sơ tài khoản và trạng thái quyền riêng tư |
| 2 | Dịch vụ thư thông báo | Gửi thư xác minh tài khoản và thông báo đặt lại mật khẩu cho người học | Không lưu trữ miền dữ liệu nghiệp vụ riêng |
| 3 | Ngân hàng đề | Lưu trữ đề luyện tập, quản lý phiên bản, phê duyệt khóa phiên bản và phân quyền đề riêng | Ngân hàng đề, phiên bản và lịch sử phê duyệt |
| 4 | Dịch vụ lượt làm | Khởi tạo bản chụp đề, lưu tiến trình làm bài, chấm điểm tự động, đánh giá đầu vào và khuyến nghị | Lượt làm bài, bản chụp đề và kết quả đầu vào |
| 5 | Dịch vụ bài viết | Tiếp nhận bài luận, quản lý hàng đợi chấm bất đồng bộ và lưu kết quả đánh giá bốn tiêu chí | Bài nộp viết, lịch sử sửa và kết quả chấm |
| 6 | Dịch vụ luyện nói | Quản lý bản thu phát âm, tác vụ phân tích âm vị, phiên nhập vai và lưu trữ dữ kiện bộ nhớ dài hạn | Bản thu, báo cáo phát âm, nhập vai và bộ nhớ dài hạn |
| 7 | Dịch vụ từ vựng | Quản lý bộ thẻ ghi nhớ, nhật ký ôn tập và lịch nhắc ôn theo biến thể thuật toán SM-2 [46] | Bộ thẻ từ vựng và lịch sử ôn tập cá nhân |
| 8 | Dịch vụ từ điển | Tra cứu mục từ, gợi ý tìm kiếm gần đúng và quản trị danh mục từ điển dùng chung | Danh mục từ điển |
| 9 | Dịch vụ khóa học | Quản lý danh mục khóa học, bài học, ghi danh và theo dõi tiến độ hoàn thành | Khóa học, bài học và tiến độ học tập |
| 10 | Dịch vụ thành tích | Ghi nhận điểm kinh nghiệm, huy hiệu thành tích và thông báo học tập không trùng lặp | Điểm kinh nghiệm, thành tích và thông báo |
| 11 | Phân hệ suy luận AI | Trợ lý hội thoại giọng nói, chẩn đoán lỗi âm vị Koel0–Conformer, truy xuất học liệu, chấm viết và sửa ngữ pháp | Không sở hữu dữ liệu giao dịch cốt lõi (dùng kho học liệu và ngữ cảnh phiên) |
| 12 | Phân hệ sinh đề đa tác nhân | Điều phối tác nhân soạn–rà soát, thực hiện kiểm định theo bốn tiêu chí kỹ thuật và xuất gói đề nháp | Không ghi trực tiếp vào ngân hàng đề (chỉ xuất bản nháp chờ duyệt) |

## A.2. Đặc tả nghiệp vụ các ca sử dụng trọng tâm

Bảng A.2 đặc tả chi tiết mười ca sử dụng trọng tâm thuộc tám nhóm nghiệp vụ tương ứng với biểu đồ ca sử dụng ở Hình 3.1, trình bày nhất quán theo góc nhìn tác nhân, điều kiện nghiệp vụ và luồng xử lý.

**Bảng A.2.** Đặc tả nghiệp vụ các ca sử dụng trọng tâm của hệ thống Langfens (UC-01a đến UC-08b)

| Mã và tên ca sử dụng | Tác nhân | Điều kiện trước và sau | Luồng sự kiện chính | Luồng thay thế và ngoại lệ |
| :--- | :--- | :--- | :--- | :--- |
| UC-01a. Đăng ký, xác minh tài khoản và quản lý hồ sơ | Người học | Trước: Chưa có phiên làm việc hoặc đã đăng nhập hợp lệ. Sau: Tài khoản được xác minh, đăng nhập thành công hoặc cập nhật hồ sơ cá nhân. | Người học đăng ký tài khoản, xác minh danh tính qua mã xác nhận một lần rồi đăng nhập (hoặc đăng nhập qua tài khoản liên kết); người học đã đăng nhập chuyển trực tiếp đến bước cập nhật mục tiêu học tập tại trang hồ sơ. | Nhập sai thông tin đăng nhập hoặc mã xác minh bị từ chối; phát hiện phiên làm mới không hợp lệ sẽ thu hồi toàn bộ chuỗi phiên đang hoạt động; người học có thể khôi phục mật khẩu qua mã xác minh. |
| UC-01b. Quản lý quyền riêng tư và xóa bộ nhớ trợ lý | Người học | Trước: Đã đăng nhập hợp lệ. Sau: Cập nhật trạng thái đồng ý lưu bộ nhớ dài hạn, xem/cập nhật dữ kiện đã ghi nhớ hoặc hoàn tất xóa dữ liệu hội thoại cá nhân. | Người học mở trang cài đặt quyền riêng tư để chủ động bật hoặc tắt quyền lưu bộ nhớ dài hạn, xem danh sách dữ kiện đã ghi nhớ hoặc gửi yêu cầu xóa toàn bộ dữ liệu hội thoại cá nhân. | Khi không xác minh được sự đồng ý, trợ lý tự động tạm ngừng đọc và ghi bộ nhớ dài hạn nhưng vẫn cho phép người học xem và chỉnh sửa dữ kiện tại trang cài đặt. Nếu thao tác xóa chỉ hoàn tất một phần, hệ thống báo lỗi để người học thực hiện lại và không xóa dữ liệu lưu tạm chờ đồng bộ phía trình duyệt trước khi có xác nhận. |
| UC-02. Đánh giá trình độ đầu vào và làm bài theo bản chụp đề | Người học | Trước: Đã đăng nhập; đề đã phát hành và thuộc quyền truy cập của người học. Sau: Khởi tạo bản chụp đề bất biến cho bài thi có cấu trúc và chấm điểm độc lập với ngân hàng đề. | Người học bắt đầu lượt làm; với bài đọc hiểu, nghe hiểu và ngữ pháp, hệ thống cố định nội dung đề hiện hành thành bản chụp riêng của lượt làm, loại bỏ đáp án và lời giải trước khi giao bài; người học làm bài, lưu nháp định kỳ, nộp bài và xem kết quả. | Truy cập đề phân quyền riêng của người học khác bị từ chối. Trong đánh giá trình độ đầu vào, nếu kết quả viết hoặc nói trả về chậm, hệ thống công bố mức điểm tạm từ các kỹ năng chấm nhanh và tự động cập nhật lại vào đúng lượt đánh giá khi có đủ điểm. |
| UC-03. Hội thoại AI bằng văn bản, giọng nói và luyện nhập vai | Người học | Trước: Đã đăng nhập hợp lệ. Sau: Nhận phản hồi văn bản kèm nguồn học liệu liên quan (nếu có), phản hồi giọng nói chia đoạn hoặc nhận xét luyện nhập vai. | Người học chọn chế độ trợ lý (gia sư, thi thử hoặc luyện âm), gửi câu hỏi bằng văn bản hoặc giọng nói và nhận phản hồi kèm trích dẫn nguồn (nếu có); chế độ nhập vai giao tiếp vận hành trên luồng luyện tập riêng. | Nếu người học đang mở lượt thi đánh giá, trợ lý hội thoại từ chối hỗ trợ để giữ tính công bằng. Người học có thể ngắt lời bất kỳ lúc nào để bắt đầu lượt nói mới; khi gặp lỗi tổng hợp giọng nói, hệ thống chuyển sang tín hiệu dự phòng; khi mất kết nối, lịch sử nhập vai được lưu tạm để đồng bộ lại sau. |
| UC-04. Chẩn đoán lỗi phát âm theo âm vị (luyện đọc theo mẫu) | Người học (Người duyệt và Quản trị viên dùng cùng chức năng khi luyện tập) | Trước: Đã đăng nhập hợp lệ. Sau: Lưu tác vụ xử lý bất đồng bộ, phân tích S/O/I bằng Koel0–Conformer và trả báo cáo gắn theo từ và âm vị. | Người học chọn đoạn văn mẫu, ghi âm và gửi yêu cầu phân tích. Khi tiếp nhận, hệ thống kiểm tra độ dài và nội dung bản thu, chuẩn hóa tín hiệu âm thanh, đưa vào hàng đợi xử lý có quản lý quyền ghi và thời hạn hiệu lực, sau đó trả báo cáo gồm các vị trí cần nghe lại và vùng bất định. | Gửi trùng cùng một bản thu trả lại tác vụ hiện có; tác vụ gián đoạn giữa chừng được thu hồi tự động có giới hạn số lần. Khi người học hủy yêu cầu, bản ghi và bản thu liên quan bị xóa và mọi kết quả đến muộn đều bị loại bỏ. |
| UC-05. Chấm bài viết bất đồng bộ, sửa ngữ pháp và xử lý câu ngữ pháp mở | Người học | Trước: Đã đăng nhập và có bài luận, câu ngữ pháp cần sửa hoặc bài làm hợp lệ. Sau: Lưu kết quả chấm bốn tiêu chí kèm trích dẫn hợp lệ, trả bản sửa kèm giải thích ngữ pháp từ kho học liệu hoặc đánh dấu câu ngữ pháp mở chờ rà soát. | Người học nộp bài luận; hệ thống xếp vào hàng đợi chấm hai giai đoạn (ước lượng sơ bộ rồi chấm chi tiết theo bốn tiêu chí kèm dẫn chứng) và lưu trọn bộ kết quả trong một giao dịch nhất quán. Với yêu cầu sửa ngữ pháp, hệ thống đề xuất bản sửa và truy xuất học liệu ngữ pháp để giải thích; với câu trả lời gần khớp đáp án của câu hỏi ngữ pháp dạng mở, hệ thống ghi nhận trạng thái chờ duyệt. | Nếu thời gian chờ vượt ngưỡng giao diện, người học vẫn giữ mã theo dõi để kiểm tra lại hoặc hủy khi tác vụ chưa thực hiện; bài vượt giới hạn xử lý được từ chối trước khi gọi mô hình. Điểm câu ngữ pháp mở tạm tính bằng 0 cho đến khi người duyệt kết luận ở UC-08a. |
| UC-06. Ôn thẻ từ vựng SM-2, tra từ điển và ghi nhận thành tích | Người học | Trước: Tra từ điển mở tự do; người học đăng nhập để ôn bộ thẻ có quyền truy cập và thêm thẻ vào bộ thẻ mình sở hữu. Sau: Nếu hoàn tất lượt ôn, cập nhật lịch theo biến thể SM-2 [46] và cộng điểm kinh nghiệm đúng một lần. | Người học tra cứu mục từ điển, lưu từ mới từ trợ lý hoặc trang học liệu vào bộ thẻ cá nhân và thực hiện ôn tập; hệ thống tự động tính khoảng cách ngày ôn tiếp theo dựa trên mức độ ghi nhớ và cập nhật điểm kinh nghiệm. | Thêm thẻ vào bộ thẻ của người khác bị từ chối. Hệ thống kiểm tra chống lặp sự kiện để mỗi lượt ôn tập chỉ cộng điểm kinh nghiệm một lần; phiên luyện nhập vai không cộng điểm kinh nghiệm. |
| UC-07. Sinh đề đa tác nhân và kiểm định qua bốn tiêu chí | Người duyệt nội dung, Quản trị viên | Trước: Có quyền biên tập nội dung. Sau: Tạo gói đề nháp kèm báo cáo kết quả bốn tiêu chí kiểm định kỹ thuật. | Người duyệt gửi chủ đề và yêu cầu sinh đề Reading hoặc Grammar, theo dõi tiến trình điều phối các tác nhân và nhận gói đề kèm báo cáo bốn tiêu chí (hoàn chỉnh phiên, cú pháp, lược đồ, quy tắc miền). | Khi một tiêu chí tiên quyết không đạt, các tiêu chí phụ thuộc phía sau chuyển sang trạng thái bỏ qua và hệ thống chặn tiếp nhận đầu ra chưa hợp lệ; người duyệt có thể xem lại báo cáo các phiên đã lưu ở chế độ chỉ đọc. |
| UC-08a. Nhập nháp, phê duyệt đề, biên tập học liệu và rà soát ngữ pháp | Người duyệt nội dung, Quản trị viên | Trước: Có quyền tương ứng (phê duyệt đề, quản lý học liệu hoặc rà soát câu ngữ pháp mở) cùng gói đề đạt kiểm định hoặc câu đang chờ duyệt. Sau: Lưu bản đề nháp, cố định phiên bản phê duyệt, cập nhật kho học liệu hoặc tính lại điểm bài làm. | Người duyệt tiếp nhận bản nháp từ phân hệ sinh đề, thẩm định nội dung sư phạm, chỉnh sửa và phê duyệt để khóa phiên bản; biên tập học liệu Speaking/Writing, đồng bộ kho tri thức hoặc chấp thuận/từ chối câu ngữ pháp mở. | Phê duyệt trên phiên bản đã bị sửa đổi đồng thời sẽ bị từ chối do xung đột phiên bản; chỉ cho phép rà soát các câu đang ở trạng thái chờ duyệt; hệ thống cảnh báo nếu kho học liệu chưa đồng bộ và không tác động tới bộ nhớ nhập vai của người học. |
| UC-08b. Phát hành đề và quản trị tài khoản | Quản trị viên | Trước: Có quyền quản trị; riêng khi phát hành đề nhập tự động, phiên bản hiện hành phải được phê duyệt. Sau: Phát hành đúng phiên bản đề đã phê duyệt hoặc cập nhật vai trò người dùng và học liệu dùng chung. | Quản trị viên phát hành đơn lẻ hoặc theo lô các đề đã phê duyệt, quản lý danh sách tài khoản, trạng thái xác minh và phân quyền vai trò, đồng thời quản trị danh mục từ vựng, từ điển, khóa học và lịch sử biên tập. | Mọi chỉnh sửa trên đề nhập tự động sau phê duyệt làm mất hiệu lực phê duyệt cũ và chặn phát hành cho đến khi được duyệt lại; phát hành theo lô từ chối toàn bộ lô nếu có bất kỳ đề nào chưa duyệt hoặc sai chủ sở hữu đề riêng; vai trò thấp hơn bị từ chối quyền. |

## A.3. Mô hình dữ liệu miền và vòng đời trạng thái nghiệp vụ

Các sơ đồ từ Hình A.1 đến Hình A.4 trình bày mô hình dữ liệu khái niệm, cấu trúc lớp nghiệp vụ và vòng đời trạng thái của những thực thể cốt lõi trong hệ thống Langfens, nhất quán với các quyết định thiết kế ở Chương 3 và Chương 5.

Hình A.1 trình bày các thực thể và mối liên kết nghiệp vụ của năm miền dữ liệu cốt lõi gồm tài khoản, ngân hàng đề, lượt làm bài, luyện nói và bài viết. Các đường nét đứt biểu thị liên kết tham chiếu logic giữa các miền độc lập; mỗi dịch vụ chỉ chịu trách nhiệm cập nhật dữ liệu trong phạm vi miền của mình.

![Cơ sở dữ liệu tài khoản, đề, lượt làm, nói và viết](assets/fig3_4_uml_er_domain.png)

**Hình A.1.** Mô hình thực thể–liên kết khái niệm của năm miền dữ liệu cốt lõi

*Nguồn: Nhóm tác giả.*

Hình A.2 minh họa biểu đồ lớp miền chọn lọc cho hai cụm quyết định kiến trúc cốt lõi ở Mục 3.2.2: cụm thứ nhất cố định bản chụp đề bất biến khi giao các bài thi có cấu trúc làm căn cứ chấm điểm theo Công thức (3.1); cụm thứ hai quản lý vòng đời tác vụ bất đồng bộ cho chẩn đoán phát âm và chấm bài viết.

![Hai cụm lớp nghiệp vụ](assets/fig3_14_uml_class_domain.png)

**Hình A.2.** Biểu đồ lớp miền cho cụm giao đề bất biến và xử lý tác vụ bất đồng bộ

*Nguồn: Nhóm tác giả.*

Hình A.3 mô tả vòng đời trạng thái nghiệp vụ của bốn thực thể cốt lõi gồm đề luyện tập, lượt làm bài, tác vụ chẩn đoán phát âm và tác vụ chấm bài viết. Sơ đồ phân biệt rõ trạng thái phê duyệt bản nháp với trạng thái phát hành chính thức, đồng thời thể hiện các nhánh hoàn tất, hủy bỏ và thu hồi xử lý khi gặp gián đoạn.

![Vòng đời của đề, lượt làm, phân tích phát âm và chấm viết](assets/fig3_15_uml_state_machines.png)

**Hình A.3.** Vòng đời trạng thái nghiệp vụ của bốn thực thể cốt lõi

*Nguồn: Nhóm tác giả.*

Hình A.4 mở rộng mô hình dữ liệu khái niệm ở Hình A.1 cho bốn miền dữ liệu còn lại (thẻ từ vựng ôn tập SM-2, từ điển, khóa học và thành tích học tập) cùng hai phân vùng mở rộng thuộc miền lượt làm bài (đánh giá trình độ đầu vào) và miền luyện nói (luyện nhập vai hội thoại), qua đó bao quát cả chín miền dữ liệu nghiệp vụ. Các thực thể có yêu cầu nhất quán cao áp dụng kiểm soát cập nhật đồng thời lạc quan để tránh ghi đè ngoài ý muốn.

![Bốn miền dữ liệu còn lại và hai phân vùng mở rộng của Langfens](assets/figA_1_erd_extended_domains.png)

**Hình A.4.** Mô hình thực thể–liên kết mở rộng cho bốn miền còn lại cùng phân vùng đánh giá đầu vào và nhập vai

*Nguồn: Nhóm tác giả.*

---

# PHỤ LỤC B. DANH MỤC KÝ HIỆU TOÁN HỌC

Phụ lục này hệ thống hóa toàn bộ ký hiệu toán học và thống kê được sử dụng xuyên suốt Chương 2 đến Chương 6, phân nhóm theo hai bài toán nghiên cứu chính (RQ1, RQ2) và các thành phần thiết kế hệ thống nhằm bảo đảm tính nhất quán theo ngữ cảnh sử dụng.

## B.1. Ký hiệu trong bài toán chẩn đoán lỗi âm vị (RQ1)

**Bảng B.1.** Danh mục ký hiệu toán học cho bài toán chẩn đoán lỗi âm vị

| Ký hiệu | Ý nghĩa | Phạm vi sử dụng |
| :--- | :--- | :--- |
| $n_{\mathrm{samp}}, T, L, \mathcal V$ | Tổng số mẫu sóng âm của phát ngôn, tổng số khung thời gian, số khung của cửa sổ hiện tại và tập 79 ký hiệu đầu ra CTC (kích thước $\lvert \mathcal V \rvert$) | Mục 2.1.1, Mục 4.1.2 |
| $t, j, s_j, e_j, p_j$ | Chỉ số khung, chỉ số âm đích và khung bắt đầu, kết thúc, đạt đỉnh hậu nghiệm biến thể lớn nhất của âm đích $j$; biên khe trong $[e_g, s_{g+1}]$ ($1\le g<N$), khe biên $[0, s_1]$ và $[e_N, T-1]$ | Công thức (2.1), Mục 2.1.2, Mục 4.1.2 |
| $\mathcal A_j, \mathcal C_j, P_{\mathrm{CTC}}(\cdot\mid t), \operatorname{GOP}_j$ | Tập biến thể ngữ âm hợp lệ, tập nhãn cạnh tranh, xác suất hậu nghiệm CTC tại khung $t$ và chỉ số phù hợp phát âm của âm đích $j$ | Công thức (2.1), Mục 2.1.2, Mục 4.1.2 |
| $g, g_0, \dots, g_N, t_j, d_{\mathrm{model}}, z$ | Chỉ số khe chèn, các phần tử khe và âm đích trong chuỗi xen kẽ $2N+1$, chiều biểu diễn ẩn của Conformer ($d_{\mathrm{model}}=384$) và điểm chuẩn hóa $z$ | Hình 2.2, Bảng 4.1, Mục 4.1.2, Bảng 4.2 |
| $p_S, p_O, p_I, \tau_t, \tau_g, \mathrm{FPR}_I$ | Xác suất dự đoán thay âm, bỏ âm tại âm đích và xác suất chèn âm sau hiệu chỉnh tại khe; ngưỡng quyết định ($\tau_t$, $\tau_g$) và tỷ lệ cảnh báo giả khe ($\mathrm{FPR}_I$) | Mục 2.1.2, Bảng 4.1, Mục 4.1.2–4.1.3 |
| $N, E, M, G_{\mathrm{eval}}$ | Tổng số âm vị đích, tập âm đích đủ điều kiện, số lượng âm đủ điều kiện ($M=\lvert E \rvert$) và tập khe chèn đủ điều kiện | Mục 2.1.2, Công thức (2.4), Mục 2.4, Mục 4.1.1, Mục 4.1.2, Mục 4.4.2 |
| $q, \mathrm{wPER}, \hat S, \hat O, \hat I, \bar p$ | Độ phủ âm vị ($q=M/N$), mật độ cảnh báo có trọng số (wPER), số cảnh báo thay–bỏ–chèn và xác suất lỗi trung bình trên $E$ | Công thức (2.4), Mục 2.4, Mục 4.4.1–4.4.4, Bảng 4.10 |
| $\mathrm{TP}, \mathrm{FP}, \mathrm{FN}$ | Số dương tính thật, dương tính giả và âm tính giả theo tiêu chuẩn đối chiếu áp dụng | Mục 2.4, Công thức (4.1) |
| $P, R, F_1, F_{1,\mathrm{micro}}$ | Độ chính xác dự đoán dương, độ thu hồi, trung bình điều hòa và chỉ số micro-$F_1$ cộng dồn toàn tập | Mục 2.4, Công thức (4.1), Chương 4 |
| $h, n_h, \rho, \rho_h, \rho_{\mathrm{in}}, \rho_z, w_h$ | Kênh nguồn video, số bản ghi kênh $h$, tương quan Spearman gộp ($\rho$), tương quan riêng kênh ($\rho_h$), trung bình nội kênh có trọng số ($\rho_{\mathrm{in}}$), tổng hợp Fisher-$z$ ($\rho_z$) và trọng số xấp xỉ Fisher-$z$ ($w_h=n_h-3$) | Công thức (2.5), Mục 2.4, Mục 4.4.3, Bảng 4.10 |
| $S_{\mathrm{pron}}$, $S_{\mathrm{tot}}$, $X$, $\Delta\rho$, $\Delta\rho^*$, $r$, $R^2$, $p$, $n$, $m$ | Điểm phát âm, điểm nói tổng, chỉ báo âm học ($X \in \{\mathrm{wPER}, \bar p\}$), hiệu tương quan phụ thuộc ($\Delta\rho$), hiệu bootstrap ($\Delta\rho^*$), tương quan Pearson ($r$), hệ số xác định ($R^2$), trị số $p$, cỡ mẫu ($n$) và số mẫu bootstrap cực trị ($m$) | Bảng 2.3, Mục 4.4.1, Mục 4.4.3–4.4.4, Hình 4.2, Bảng 4.10–4.11; riêng $p, n$ dùng thêm ở Chương 5 |

## B.2. Ký hiệu trong bài toán sinh đề đa tác nhân (RQ2)

**Bảng B.2.** Danh mục ký hiệu toán học cho bài toán sinh đề đa tác nhân

| Ký hiệu | Ý nghĩa | Phạm vi sử dụng |
| :--- | :--- | :--- |
| $n_{\mathrm{req}}, i, y_i, V(\cdot)$ | Số lượng yêu cầu biên soạn trong mỗi miền ($n_{\mathrm{req}}\ge 1$), chỉ số yêu cầu, đầu ra cuối cùng thứ $i$ và hàm chỉ báo đạt đủ bốn tiêu chí kiểm định | Công thức (2.2), Mục 2.2.2 |
| $\mathcal T, \Delta_{\mathcal T}$ | Phép chuẩn hóa tất định hai quy ước cấp nhóm và mức thay đổi tỷ lệ đạt sau chuẩn hóa so với ban đầu | Công thức (2.2), Mục 2.2.2, Bảng 2.2, Mục 5.3.1–5.3.2, Bảng 5.5, Mục 5.4.3, Mục 5.6 |
| $b, c, \alpha$ | Số cặp kết quả trên cùng một yêu cầu mà chỉ phương án thứ nhất đạt ($b$) hoặc chỉ phương án thứ hai đạt ($c$), và mức ý nghĩa thống kê ($\alpha=0{,}05$) trong kiểm định McNemar | Mục 1.2, Mục 1.4, Mục 2.4, Bảng 2.3, Mục 5.2.2, Mục 5.3.1, Bảng 6.1 |
| $S_{\mathrm{diag}}, n_{\mathrm{crit}}, n_{\mathrm{maj}}$ | Chỉ số chẩn đoán quy ước trên thang 0–100 cho đề Reading, tổng số cảnh báo nghiêm trọng và số cảnh báo chính | Công thức (5.1), Mục 5.3.3 |

## B.3. Ký hiệu trong thiết kế hệ thống và phản hồi học thuật

**Bảng B.3.** Danh mục ký hiệu toán học cho thiết kế hệ thống và phản hồi học thuật

| Ký hiệu | Ý nghĩa | Phạm vi sử dụng |
| :--- | :--- | :--- |
| $a, S_a, D_a, x_a, R_a, \Pi, \mathcal{G}$ | Lượt làm bài, bản chụp đề bất biến, bản giao đề đã loại đáp án và lời giải, bài nộp của người học, kết quả chấm tự động, phép chiếu loại đáp án–lời giải ($\Pi$) và phép chấm tất định ($\mathcal{G}$) | Công thức (3.1), Mục 3.2.2, Bảng 6.1 |
| $u, C(u), N_C, d$ | Truy vấn tìm kiếm, tập tài liệu ứng viên của truy vấn $u$, số lượng ứng viên ($N_C=\lvert C(u)\rvert$) và một tài liệu $d$ trong tập ứng viên | Công thức (2.3), Mục 2.3.1 |
| $\mathcal L(d)$, $\ell$, $r_\ell(d)$, $\operatorname{RRF}(d)$, $k_{\mathrm{RRF}}$ | Tập các danh sách xếp hạng chứa tài liệu $d$, chỉ số danh sách, thứ hạng của $d$ trong danh sách $\ell$, điểm hợp nhất RRF và hằng số làm mịn ($k_{\mathrm{RRF}}=60$) | Công thức (2.3), Mục 2.3.1 |
| $s_{\cos}$, $\tau$, $K$, $\mathrm{Recall@}K$, $\mathrm{MRR@}5$ | Điểm tương đồng cosin, ngưỡng lọc tối thiểu ($\tau$), số kết quả truy xuất, độ thu hồi trong $K$ kết quả đầu và trung bình nghịch đảo thứ hạng nguồn đúng đầu tiên trong 5 kết quả đầu (0 nếu không có) | Mục 2.3.1, Bảng 2.2, Mục 3.3.2, Mục 3.3.3, Mục 5.5.2, Bảng 5.10 |
| $k, C_k, E_k$ | Chỉ số trích dẫn, tập các từ mang nội dung (không tính lặp) trong câu nhận định và trong đoạn bằng chứng của trích dẫn $k$ | Công thức (3.2), Mục 3.3.3 |
| $A, \mathrm{MAE}_A, F_{0{,}5}, \beta$ | Tập bài viết hoàn tất có điểm ở lượt gửi đầu, sai số tuyệt đối trung bình tính có điều kiện trên $A$, và chỉ số sửa lỗi ngữ pháp ưu tiên độ chính xác dự đoán dương (tham số $\beta=0{,}5$) | Bảng 2.2, Mục 5.5.2, Bảng 5.11–5.12, Mục 5.6, Bảng 6.1, Mục 6.2 |

