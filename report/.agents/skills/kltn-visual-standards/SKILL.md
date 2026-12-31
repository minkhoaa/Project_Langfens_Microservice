---
name: kltn-visual-standards
description: >-
  Thiết kế, sinh, chuẩn hóa và kiểm định toàn bộ thành phần phi văn bản trong
  báo cáo KLTN/luận văn/bài báo khoa học tiếng Việt: biểu đồ số liệu (charts),
  flowchart/pipeline, sơ đồ kiến trúc, biểu đồ UML/ERD, bảng biểu khoa học
  (tables), công thức toán, khối thuật toán và ảnh chụp giao diện (UI screenshots).
  Sử dụng khi cần vẽ mới, vẽ lại đồng bộ giao diện (màu sắc, font, nét, DPI),
  chuẩn hóa bảng biểu hoặc kiểm định chất lượng toàn bộ hình/bảng trong report.
---

# Tiêu Chuẩn Hình Ảnh, Sơ Đồ & Bảng Biểu Đồng Nhất Cho Báo Cáo KLTN

Đảm bảo **mọi yếu tố phi văn bản** trong báo cáo dùng chung một hệ thiết kế duy nhất (Single Source of Truth tại [references/design-tokens.json](./references/design-tokens.json)): cùng hệ chữ tiếng Việt, cùng bảng màu học thuật thân thiện mù màu/in trắng đen, cùng độ phân giải 300 DPI và quy chuẩn số liệu.

## Nguyên tắc bất di bất dịch (Hard Guardrails)

1. **Một nguồn thiết kế duy nhất:** Mọi biểu đồ và sơ đồ đều phải nạp màu, font, kích thước và nét vẽ từ [references/design-tokens.json](./references/design-tokens.json) (qua [scripts/report_style.py](./scripts/report_style.py)). Không chọn màu ngẫu hứng hay trộn lẫn font Serif và Sans trong cùng báo cáo.
2. **Khóa dữ liệu (Data Lock):** Không bịa hay làm tròn tùy tiện giá trị trên biểu đồ/bảng. Mọi số liệu trong hình và bảng phải khớp 100% với văn bản và dữ liệu thực nghiệm gốc.
3. **Bắt buộc tự kiểm tra bằng mắt (Visual QA):** Sau khi render bất kỳ file `.png` nào, **bắt buộc dùng `read_file` xem ảnh thực tế** để xác nhận không có chữ đè mũi tên, không cắt mép, không vỡ dấu tiếng Việt, không lệch căn lề.
4. **In ấn & truy cập:** Nền luôn trắng thuần (`#FFFFFF`), độ tương phản chữ ≥ 7:1, dùng song song màu + nét đứt/ký hiệu hình học để đọc tốt ngay cả khi in đen trắng.

## Định tuyến theo loại thành phần (6 nhóm phi văn bản)

| Nhóm thành phần | Công cụ chuẩn trên máy | Tài liệu cần đọc |
|---|---|---|
| **1. Biểu đồ số liệu** (bar, line, scatter, boxplot, Pareto, heatmap, latency) | `uv run --with matplotlib --with numpy` + `scripts/report_style.py` | [references/charts-guide.md](./references/charts-guide.md) |
| **2. Flowchart, Pipeline & Kiến trúc hệ thống** | `SvgCanvas` trong `scripts/report_style.py` → `rsvg-convert` (300 DPI) | [references/diagrams-uml-guide.md](./references/diagrams-uml-guide.md) |
| **3. Biểu đồ UML & ERD** (Use Case, Sequence, Class, State, Deployment, ERD) | `SvgCanvas` (`uml_card`, `arrow`) hoặc `dot` (Graphviz) cùng token màu | [references/diagrams-uml-guide.md](./references/diagrams-uml-guide.md) |
| **4. Bảng biểu khoa học** (Markdown / Word / LaTeX booktabs) | Chuẩn bảng 3 đường ngang, căn phải số liệu, đơn vị ở tiêu đề cột | [references/tables-equations-ui.md](./references/tables-equations-ui.md) |
| **5. Công thức toán & Thuật toán (Pseudocode)** | Đánh số `(X.Y)`, giải thích đầy đủ ký hiệu ngay sau công thức | [references/tables-equations-ui.md](./references/tables-equations-ui.md) |
| **6. Ảnh chụp giao diện (UI Screenshots)** | Viền mảnh `1px #CBD5E1`, chú thích đánh số `①②③`, ≥ 150–300 DPI | [references/tables-equations-ui.md](./references/tables-equations-ui.md) |

## Quy trình chuẩn 4 bước

1. **Đọc đúng tài liệu tham khảo & token:** Nạp [references/design-tokens.json](./references/design-tokens.json) và đúng 1 file hướng dẫn tương ứng trong `references/`.
2. **Sinh / Chuẩn hóa tài nguyên:**
   - *Biểu đồ:* viết script tạm trong `/tmp/` import `report_style.py`, gọi `apply_matplotlib_style()`, xuất PNG 300 DPI vào `assets/fig<ch>_<stt>_<ten>.png`.
   - *Flowchart / Kiến trúc / UML / ERD:* dùng `SvgCanvas` trong `report_style.py`, luôn đặt nhãn mũi tên có nền trắng (`pill`) để chống đè nét, gọi `render_png(..., dpi=300)`.
   - *Bảng / Công thức:* áp dụng quy chuẩn trong [references/tables-equations-ui.md](./references/tables-equations-ui.md).
3. **Tự kiểm định thị giác (Visual QA):** Mở ảnh vừa xuất bằng `read_file` kiểm tra 5 lỗi phổ biến: cắt chữ, chữ đè mũi tên/viền, dấu tiếng Việt chồng nhau, nhãn trục quá nhỏ, chú giải đè dữ liệu. Nếu có bất kỳ lỗi nào → sửa tọa độ/kích thước và render lại ngay.
4. **Chạy kiểm định tự động toàn báo cáo:**
   ```bash
   python3 .agents/skills/kltn-visual-standards/scripts/audit_visuals.py KLTN0127_Langfens_Full_Thesis.md
   ```
   Xác nhận: 0 ảnh vỡ link, 0 ảnh độ phân giải thấp, 0 bảng lệch cột/trộn dấu thập phân, 0 Hình/Bảng mồ côi.
