# Chuẩn Vẽ Biểu Đồ Số Liệu Khoa Học (Data Charts)

## 1. Chọn đúng loại biểu đồ theo câu hỏi nghiên cứu

| Mục đích trực quan | Biểu đồ chuẩn | Tránh |
|---|---|---|
| So sánh hiệu năng giữa các mô hình / cấu hình (ablation) | Grouped Bar Chart (có error bar ± SD hoặc 95% CI) hoặc Lollipop Chart | Pie chart, 3D bar |
| So sánh phân phối giữa các nhóm (Band IELTS, độ trễ theo tải) | Boxplot kết hợp jittered scatter points (như Hình 4.2) hoặc Violin + Box | Chỉ vẽ trung bình mà giấu phương sai |
| Mối tương quan 2 biến liên tục | Scatter plot + đường hồi quy/xu hướng + ghi rõ `n, ρ/r, p` | Nối các điểm rời rạc thành đường gấp khúc |
| Đánh đổi đa mục tiêu (Độ chính xác vs Độ trễ / Chi phí) | Scatter Pareto frontier (tô nổi đường biên Pareto, gắn nhãn trực tiếp từng điểm) | 2 trục Y đối nghịch khó đối chiếu |
| Phân loại / Lỗi phát âm / Confusion Matrix | Heatmap có giá trị số + phần trăm ngay trong từng ô, thang màu đơn sắc (Blues/Teal) | Thang màu cầu vồng (`jet`/`rainbow`) |
| Độ trễ hệ thống (p50, p95, p99) | Grouped bar hoặc ECDF / Percentile curve có đường ngưỡng SLA nét đứt | Chỉ báo trung bình (mean che giấu tail latency) |

## 2. Quy chuẩn thẩm mỹ & đọc rõ khi in ấn

1. **Khung trục tối giản:** Tắt đường viền trên và phải (`top`, `right`); chỉ giữ trục trái và dưới màu `#334155`, nét `0.9pt`.
2. **Lưới phụ (Grid):** Chỉ bật lưới nét đứt mảnh (`--`, `#E2E8F0`, `alpha=0.8`), đặt phía sau dữ liệu (`ax.set_axisbelow(True)`).
3. **Tiêu đề & Nhãn trục:**
   - Biểu đồ nhiều panel dùng tiền tố `(a) ...`, `(b) ...` in đậm, căn giữa trên từng panel.
   - Luôn ghi rõ **đơn vị đo trong ngoặc** ở nhãn trục: `Độ trễ phản hồi (ms)`, `Mật độ cảnh báo wPER (%)`.
   - Trục số luôn dùng **dấu phẩy thập phân** (qua `apply_vi_decimal_axis(ax)` trong `report_style.py`) nếu toàn bài dùng chuẩn dấu phẩy.
4. **Gắn nhãn trực tiếp & Chú thích:**
   - Ưu tiên ghi giá trị chốt trực tiếp trên đỉnh cột/box (`Med: 37,11%`, `p95: 420 ms`) để người chấm không phải dóng mắt.
   - Chú giải (legend) đặt ở góc trống, khung mảnh `#CBD5E1`, nền trắng `alpha=0.92`, **tuyệt đối không đè lên dữ liệu**.
5. **Thân thiện mù màu & in trắng đen:** Kết hợp màu trong `chart_cycle` với khác biệt hình dạng marker (`o`, `^`, `s`, `D`) hoặc kiểu nét (`-`, `--`, `:`, `-.`).
6. **Xuất file chuẩn in:** Luôn xuất `PNG` **300 DPI** (và tùy chọn giữ `SVG`), `bbox_inches="tight"`, `pad_inches=0.12`, nền `#FFFFFF`, kích thước chiều ngang chuẩn 6,5–7,2 inch (1 cột lớn) hoặc 11–12 inch (2 panel ngang).

## 3. Mẫu chạy chuẩn bằng `uv` + `report_style.py`

```bash
uv run --with matplotlib --with numpy python3 /tmp/plot_chart.py
```

```python
import sys
sys.path.insert(0, ".agents/skills/kltn-visual-standards/scripts")
import matplotlib.pyplot as plt
import report_style as rs

rs.apply_matplotlib_style()
fig, ax = plt.subplots(figsize=(6.8, 4.2))
# ... vẽ dữ liệu dùng rs.COLORS["chart_cycle"] / rs.SEMANTIC["teal"]["solid"] ...
rs.apply_vi_decimal_axis(ax, axis="y", decimals=1)
rs.save_chart(fig, "assets/fig4_x_ten_bieu_do.png")
```
