# Chuẩn Vẽ Flowchart, Sơ Đồ Kiến Trúc, UML & ERD

## 1. Quy ước nhất quán xuyên suốt toàn bộ sơ đồ

1. **Một ngôn ngữ thị giác chung:** Tất cả Flowchart, Pipeline, Kiến trúc, UML và ERD đều dùng chung hệ màu `semantic` và font `Noto Serif` (kèm `Noto Sans Mono` cho tên API, route, tên bảng DB, trường dữ liệu) trong [design-tokens.json](./design-tokens.json).
2. **Ý nghĩa màu sắc cố định (không tự đổi giữa các chương):**
   - `primary` (Xanh navy nhạt `#EFF6FF` / viền `#1E3A5F`): Đầu vào, ứng dụng khách, cổng vào (Next.js, Gateway), luồng chính.
   - `teal` (Xanh ngọc `#E6F4F1` / viền `#0F766E`): Mô hình/thuật toán đề xuất, RAG/RRF, thành phần xử lý cốt lõi.
   - `purple` (Tím nhạt `#F5F3FF` / viền `#6D28D9`): Dịch vụ AI/LLM, tác nhân sinh đề, tác vụ bất đồng bộ.
   - `amber` (Vàng hổ phách `#FEF9EE` / viền `#B45309`): Nhánh phụ/BM25, bộ đệm, cổng kiểm tra điều kiện.
   - `success` (Xanh lục `#ECFDF5` / viền `#15803D`): Nhánh Đạt (PASS), trạng thái hoàn tất/phát hành.
   - `danger` (Đỏ nhạt `#FEF2F2` / viền `#B91C1C`): Nhánh Không đạt (FAIL/OOS), từ chối, xử lý lỗi.
   - `neutral` (Xám sáng `#F8FAFC` / viền `#475569`): Hạ tầng (PostgreSQL, Redis, MinIO, RabbitMQ, Qdrant), thực thể nền.
3. **Ý nghĩa kiểu mũi tên cố định:**
   - **Nét liền (`solid`):** Luồng dữ liệu chính, gọi đồng bộ (HTTP/gRPC), chuyển tiếp bắt buộc.
   - **Nét đứt (`dashed`):** Sự kiện bất đồng bộ (RabbitMQ/Outbox), gọi tùy chọn, phản hồi trả về (trong Sequence), ranh giới nhóm (subgraph).
   - **Mũi tên màu `success` / `danger`:** Chỉ dùng cho nhánh phân luồng quyết định (Đạt / Không đạt).

## 2. Quy tắc bố cục chống rối & chống chồng chéo (Anti-Overlap)

- **Hướng đọc duy nhất:** Từ trái sang phải (`LR`) cho pipeline/flowchart hoặc từ trên xuống dưới (`TB`) cho kiến trúc phân tầng — tránh trộn đảo chiều liên tục.
- **Khoảng trống an toàn:** Khoảng cách tối thiểu giữa hai khối lân cận là `36–48 px` theo trục chính và `24–32 px` theo trục phụ.
- **Nhãn mũi tên bắt buộc có nền trắng (`pill`):** Mọi nhãn gắn trên mũi tên phải ngắn (≤ 4–5 từ), nằm trên hình chữ nhật trắng đệm `4–6 px` (`SvgCanvas.arrow(..., label=...)` tự động vẽ pill trắng) và đặt cách đầu mũi tên ít nhất `18 px` để **tuyệt đối không chạm đầu mũi tên hay viền hộp**.
- **Giới hạn mật độ mỗi hình:** Tối đa ~12–15 khối có chữ trên 1 sơ đồ. Nếu quá dày (vd ERD toàn hệ thống), tách thành 1 hình tổng quan ở Chương 3 và 1 hình mở rộng ở Phụ lục.
- **Tỷ lệ khung hình cho trang A4:** Chiều ngang chuẩn `1000–1300 px` (tỷ lệ rộng:cao từ `16:9` đến `4:3` cho hình ngang; tối đa `1:1.25` cho hình dọc để vừa 1 trang A4 kèm caption).

## 3. Quy chuẩn riêng cho từng loại UML & ERD

| Loại sơ đồ | Quy chuẩn bắt buộc |
|---|---|
| **Flowchart / Pipeline** | Hình chữ nhật bo góc (`rx=8`) cho bước xử lý; khung nét đứt nhạt gom cụm giai đoạn; gắn nhãn rõ điều kiện rẽ nhánh (`Đạt` / `Không đạt`). |
| **Kiến trúc hệ thống** | Phân tầng rõ ràng (Client → API Gateway → Microservices → AI Services → Hạ tầng dữ liệu); có chú thích giao thức (`REST`, `gRPC`, `WS`, `AMQP`) trên đường nối. |
| **Use Case** | Actor đặt ngoài biên hệ thống (trái: người dùng chính; phải: hệ thống ngoài/LLM); ranh giới hệ thống là khung chữ nhật lớn; ghi rõ `«include»` / `«extend»` bằng nét đứt. |
| **Sequence Diagram** | Lifeline nét đứt dọc; thanh kích hoạt (activation bar) mảnh; mũi tên liền đầu đặc cho request, mũi tên đứt đầu mở cho response; dùng khung `alt`/`opt`/`loop` cho nhánh điều kiện. |
| **Class / ERD** | Dùng `SvgCanvas.uml_card()` có 2–3 ngăn (Tiêu đề tô màu nhạt + Thuộc tính `Noto Sans Mono` + Phương thức/Ràng buộc); đánh dấu rõ `PK`, `FK` và lực lượng (`1`, `0..*`, `1..*`) ở 2 đầu đường nối. |
| **State Machine** | Điểm bắt đầu (hình tròn đen đặc) và kết thúc (hình tròn 2 vòng); trạng thái là hộp bo góc lớn (`rx=12`); nhãn chuyển trạng thái theo khuôn `sự_kiện [điều_kiện] / hành_động`. |
| **Deployment** | Hộp 3D hoặc khung node có stereotype `«container»` / `«host»` / `«database»`, ghi rõ tên dịch vụ và cổng/giao thức kết nối. |

## 4. Mẫu sinh sơ đồ sắc nét bằng `SvgCanvas` + `rsvg-convert`

```python
import sys
sys.path.insert(0, ".agents/skills/kltn-visual-standards/scripts")
from report_style import SvgCanvas

c = SvgCanvas(width=1160, height=440, title="Kiến trúc truy xuất lai hai tầng")
c.container(250, 60, 560, 340, "Truy xuất lai & hợp nhất thứ hạng cục bộ trên C(q)")
b1 = c.box(30, 175, 175, 105, "Truy vấn q", ["(Tiếng Việt /", "Tiếng Anh)"], tone="primary")
b2 = c.box(280, 110, 215, 100, "Mã hóa BGE-M3", ["(1.024 chiều)", "& Tìm kiếm Qdrant"], tone="teal")
b3 = c.box(550, 175, 235, 110, "Hợp nhất RRF (k = 60)", ["Σ 1 / (k + r_ℓ(d))", "(giữ nguyên s_cos gốc)"], tone="teal")
c.arrow(b1.right(), b2.left(), label="vector")
c.arrow(b2.right(), b3.left(offset_y=-15), label="r_vec, s_cos")
c.render_png("assets/fig2_1_rag_bm25_rrf.png", dpi=300)
```
