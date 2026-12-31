# Quy Chuẩn Trích Dẫn, Hình/Bảng/Công Thức & An Toàn Định Dạng (.docx / .tex)

## 1. Chuẩn trích dẫn phổ biến tại đại học Việt Nam

Chỉ dùng **một** chuẩn duy nhất trong toàn bộ KLTN theo quy định của khoa/trường:

### 1.1 Chuẩn IEEE (Phổ biến nhất khối CNTT / Kỹ thuật)
- **Trong văn bản:** Đánh số trong ngoặc vuông theo thứ tự xuất hiện lần đầu: `[1]`, `[2], [3]`, `[4]–[6]`. Đặt trước dấu chấm câu: `...được đề xuất bởi Vaswani và cộng sự [1].`
- **Trong Danh mục TLTK:**
  - *Bài báo tạp chí:* `[1] A. B. Author and C. D. Author, "Title of paper," Abbrev. Journal Name, vol. x, no. x, pp. xxx–xxx, Year.`
  - *Hội nghị:* `[2] A. B. Author, "Title of paper," in Proc. Conf. Name, City, Year, pp. xxx–xxx.`
  - *Tài liệu tiếng Việt:* Giữ nguyên họ tên đầy đủ không đảo ngược (hoặc theo mẫu trường): `[3] Nguyễn Văn A và Trần Thị B, "Tên bài báo," Tạp chí Khoa học và Công nghệ, tập 10, số 2, tr. 15–24, 2024.`

### 1.2 Chuẩn APA 7 (Phổ biến khối Kinh tế / Xã hội / Quản trị)
- **Trong văn bản:** `(Họ tác giả, Năm)` — ví dụ `(Nguyễn Văn A, 2023)` hoặc `(Smith et al., 2024)`. Với 2 tác giả: `(Nguyễn & Trần, 2023)` trong ngoặc, `Nguyễn và Trần (2023)` ngoài ngoặc.
- **Danh mục TLTK:** Xếp theo thứ tự alphabet (tác giả Việt Nam theo **Tên** nếu theo quy định trường VN, tác giả nước ngoài theo **Họ**).

### 1.3 Chuẩn TCVN 6909 / Bộ GD&ĐT
- Tách thành 2 mục: **Tiếng Việt** trước, **Tiếng Anh** (hoặc tiếng nước ngoài) sau; đánh số liên tục `[1], [2], ...` xuyên suốt cả 2 phần.
- Sắp xếp theo thứ tự alphabet: tài liệu tiếng Việt xếp theo **Tên** tác giả (nhưng vẫn giữ nguyên trật tự *Họ đệm Tên*); tài liệu nước ngoài xếp theo **Họ**.
- Định dạng: `Tên tác giả (Năm), Tên tài liệu (in nghiêng với sách/luận văn; trong ngoặc kép với bài báo), Nhà xuất bản / Tên tạp chí, nơi xuất bản / số trang.`

---

## 2. Quy chuẩn Hình, Bảng và Công thức

| Thành phần | Vị trí tiêu đề (Caption) | Quy tắc đánh số & dẫn chiếu |
|---|---|---|
| **Bảng (Table)** | Đặt **phía trên** bảng | `Bảng <chương>.<stt>: <Mô tả ngắn gọn>` (vd: `Bảng 4.1: So sánh hiệu năng các mô hình trên tập kiểm thử`). Dẫn chiếu: *"Bảng 4.1 trình bày..."* |
| **Hình (Figure)** | Đặt **phía dưới** hình | `Hình <chương>.<stt>: <Mô tả ngắn gọn>` (vd: `Hình 3.2: Kiến trúc tổng thể của hệ thống đề xuất`). Dẫn chiếu: *"Như minh họa ở Hình 3.2..."* |
| **Công thức (Equation)** | Số thứ tự căn lề phải | Đánh số `(<chương>.<stt>)`, vd `(3.1)`. Dẫn chiếu: *"theo Công thức (3.1)"*. Ngay bên dưới dùng *"trong đó:"* để giải thích từng ký hiệu. |

- **Tuyệt đối tránh:** *"bảng dưới đây"*, *"hình trên"*, *"biểu đồ sau đây"* — khi dàn trang Word/LaTeX, bảng/hình có thể trôi sang trang khác làm sai ngữ nghĩa.
- **Nguồn hình/bảng kế thừa:** Nếu hình hoặc bảng lấy/điều chỉnh từ tài liệu khác, ghi rõ `(Nguồn: [5])` hoặc `(Điều chỉnh từ [5])` ở cuối caption.

---

## 3. Quy tắc xử lý file an toàn

### 3.1 Với LaTeX (`.tex`)
- Không sửa nội dung bên trong `\label{...}`, `\ref{...}`, `\eqref{...}`, `\cite{...}`, `\includegraphics{...}`, `\url{...}`, `\texttt{...}` và các khối toán học `$ ... $`, `\[ ... \]`, `\begin{equation}...\end{equation}`.
- Giữ nguyên cấu trúc macro trích dẫn tiếng Việt (dùng `~` không ngắt dòng trước `\cite{}` và `\ref{}`, ví dụ: `Hình~\ref{fig:arch}`, `theo nghiên cứu~\cite{vaswani2017}`).
- Dùng dấu nháy kép chuẩn LaTeX (```` ``...'' ````) thay vì `"..."` nếu toàn bộ tài liệu đang dùng chuẩn này.

### 3.2 Với Microsoft Word (`.docx`)
- Khi chỉnh sửa trực tiếp văn bản rút từ `.docx`, giữ nguyên ranh giới đoạn văn (paragraph boundaries) để dễ dán lại mà không vỡ Heading/Caption.
- Nếu thao tác tự động trên XML `.docx`, **không** ghi đè các thẻ `<w:fldChar>`, `<w:instrText>` (chứa Mục lục, Cross-reference, Zotero/Mendeley/EndNote citations) và `<m:oMath>` (công thức Word).
- Khuyến nghị bật **Track Changes** khi biên tập trực tiếp trong Word để giảng viên hướng dẫn dễ theo dõi các thay đổi.
