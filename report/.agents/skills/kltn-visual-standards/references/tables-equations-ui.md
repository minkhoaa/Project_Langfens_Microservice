# Chuẩn Bảng Biểu Khoa Học, Công Thức, Thuật Toán & Ảnh Giao Diện

## 1. Bảng biểu khoa học (Publication-Grade Tables — Phong cách Booktabs)

### 1.1 Cấu trúc & Hình thức (Markdown / Word / LaTeX)
- **Tiêu đề bảng (Caption):** Luôn đặt **PHÍA TRÊN** bảng theo định dạng `**Bảng X.Y:** <Mô tả tự đủ nghĩa>` (người đọc hiểu bảng nói gì mà không cần đọc ngược lại 2 trang văn bản).
- **Phong cách 3 đường ngang (Booktabs — áp dụng khi dàn Word/LaTeX):**
  - Đường kẻ đậm (`1.5 pt`) ở mép trên cùng và mép dưới cùng bảng.
  - Đường kẻ mảnh (`0.75 pt`) ngăn giữa hàng tiêu đề và phần thân bảng.
  - **Không kẻ lưới dọc dày đặc**; chỉ tô nền xám rất nhạt (`#F8FAFC`) ở hàng tiêu đề hoặc hàng tổng kết/phương pháp đề xuất.
- **Độ rộng bảng:** Tối đa 5–7 cột cho trang đứng A4; nếu nhiều hơn, cân nhắc tách bảng, gộp chỉ số dạng `Mean ± SD`, hoặc chuyển sang bảng ngang (landscape) / Phụ lục.

### 1.2 Quy chuẩn căn lề, số liệu & đơn vị
- **Căn lề cột trong Markdown:**
  - Cột chữ / mô tả: căn trái (`:---`).
  - Cột số liệu / phần trăm / độ trễ: căn phải (`---:`) để thẳng hàng chữ số thập phân.
  - Cột mã ngắn / trạng thái (`Đạt`, `✓`, `Có`/`Không`): căn giữa (`:---:`).
- **Đơn vị ở tiêu đề cột:** Đưa đơn vị lên tiêu đề cột (`Độ trễ p95 (ms)`, `F1-score (%)`, `RAM (GB)`) thay vì lặp lại `ms` hoặc `%` trong từng ô.
- **Độ chính xác đồng nhất:** Mọi số trong cùng một cột phải có **cùng số chữ số thập phân** (vd `91,40` và `88,00`, không viết `91,4` xen `88` và `90,25`). Dùng chung 1 dấu thập phân toàn bài (`,`).
- **Làm nổi bật kết quả tốt nhất:** In **đậm** giá trị tốt nhất trong mỗi cột chỉ số (kèm dấu `↑` nếu cao hơn là tốt, `↓` nếu thấp hơn là tốt ở tiêu đề cột, vd `wPER (%) ↓`, `F1 (%) ↑`).
- **Ghi chú bảng (Footnote):** Đặt ngay dưới bảng bằng chữ nghiêng nhỏ (`*Ghi chú: Giá trị in đậm là tốt nhất; dấu "—" biểu thị không áp dụng.*`). Không để ô trống trơn — dùng `—` cho không áp dụng hoặc `N/A` nếu chưa đo.

### 1.3 Mẫu bảng chuẩn Markdown

```markdown
**Bảng 4.2:** So sánh hiệu năng và độ trễ giữa các cấu hình truy xuất trên tập 349 bản ghi tri thức.

| Cấu hình truy xuất | Recall@5 (%) ↑ | MRR@10 ↑ | Độ trễ p95 (ms) ↓ | Tỷ lệ từ chối đúng OOS (%) ↑ |
|:---|---:|---:|---:|---:|
| BM25 thuần | 74,20 | 0,681 | **42** | 81,50 |
| Vector BGE-M3 thuần | 86,50 | 0,804 | 118 | 88,20 |
| **Lai BGE-M3 + BM25 + RRF (Đề xuất)** | **92,10** | **0,867** | 134 | **95,40** |

*Ghi chú: Giá trị in đậm thể hiện kết quả tốt nhất theo từng tiêu chí; mũi tên ↑/↓ chỉ chiều tối ưu.*
```

---

## 2. Công thức toán học (Equations)

- **Đánh số & căn lề:** Công thức độc lập đặt trong khối `$$ ... $$` (hoặc `\begin{equation}`), đánh số theo chương lề phải `(\tag{2.1})`.
- **Giải thích ký hiệu ngay sau công thức:** Mọi biến/tham số xuất hiện lần đầu phải được liệt kê sau từ *"trong đó:"*, nhất quán kiểu chữ in nghiêng cho đại lượng vô hướng ($k, s_{\cos}$), in đậm cho vector/ma trận ($\mathbf{q}, \mathbf{d}$), chữ đứng cho toán tử/chỉ số văn bản ($\mathrm{RRF}, \mathrm{BM25}$).
- **Ngắt câu đúng ngữ pháp:** Công thức là một phần của câu văn; đặt dấu phẩy `,` cuối công thức nếu theo sau là *"trong đó..."*, đặt dấu chấm `.` nếu kết thúc câu.

---

## 3. Khối Thuật toán (Pseudocode / Algorithm)

Khi trình bày quy trình xử lý phức tạp (RRF, CTC-Viterbi, vòng sửa JSON Patch), trình bày theo khuôn chuẩn học thuật (không dán nguyên 100 dòng code thô vào thân chương):

```markdown
**Thuật toán 3.1:** Hợp nhất thứ hạng cục bộ RRF và kiểm định cổng bằng chứng.

- **Đầu vào:** Truy vấn $q$, tập ứng viên $C(q)$, hằng số làm mượt $k = 60$, ngưỡng $\tau$.
- **Đầu ra:** Danh sách bằng chứng hợp lệ $E$ hoặc tín hiệu từ chối `OOS`.
1. Tính hạng vector $r_{\mathrm{vec}}(d)$ và độ tương đồng $s_{\cos}(q, d)$ với mọi $d \in C(q)$.
2. Tính điểm từ khóa cục bộ $\mathrm{BM25}(q, d)$ chỉ trên tập $C(q)$ để lấy hạng $r_{\mathrm{BM25}}(d)$.
3. Với mỗi $d \in C(q)$, tính $\mathrm{RRF}(d) = \frac{1}{k + r_{\mathrm{vec}}(d)} + \frac{1}{k + r_{\mathrm{BM25}}(d)}$ (bỏ hạng thứ hai nếu $\mathrm{BM25} = 0$).
4. Sắp xếp giảm dần theo $\mathrm{RRF}(d)$ và lọc giữ các tài liệu thỏa $s_{\cos}(q, d) \ge \tau$.
5. Nếu tập kết quả rỗng, trả về `OOS`; ngược lại trả về top-$m$ tài liệu kèm trích dẫn nguồn.
```

---

## 4. Ảnh chụp giao diện (UI Screenshots)

1. **Cắt gọn & ẩn thông tin nhạy cảm:** Cắt bỏ thanh tab trình duyệt, bookmark bar, đồng hồ máy tính; che email/token/API key thật nếu có.
2. **Viền phân tách nền trắng:** Vì giao diện web thường có nền trắng giống trang giấy A4, **luôn thêm viền mảnh `1 px` màu `#CBD5E1`** xung quanh ảnh chụp (dùng hàm `frame_screenshot()` trong `report_style.py` hoặc border mảnh trong Word).
3. **Chú thích bằng huy hiệu số (Callouts):** Khi cần chỉ vùng chức năng trên UI, gắn vòng tròn số `① ② ③` màu `#1E3A5F` (hoặc `#B91C1C`) chữ trắng trên ảnh và giải thích tương ứng trong văn bản, tránh viết chữ dài đè lên giao diện.
4. **Độ sắc nét:** Ảnh chụp giao diện tối thiểu `1280 px` chiều ngang (tốt nhất chụp ở zoom 100–125% trên viewport ~1440px) để chữ trên UI đọc rõ khi xuất PDF.
