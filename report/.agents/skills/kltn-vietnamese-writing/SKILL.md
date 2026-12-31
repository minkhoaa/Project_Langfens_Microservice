---
name: kltn-vietnamese-writing
description: >-
  Viết, chỉnh sửa, làm sạch và rà soát báo cáo Khóa luận tốt nghiệp (KLTN),
  luận văn và báo cáo nghiên cứu khoa học bằng tiếng Việt (.docx, .tex, .md).
  Sử dụng khi người dùng yêu cầu viết nháp chương/mục KLTN từ dữ liệu thực,
  sửa văn phong học thuật tiếng Việt, khử "mùi AI/GPT" và lỗi dịch word-by-word,
  chuẩn hóa thuật ngữ/trích dẫn/hình bảng, hoặc rà soát lỗi trước khi nộp hội đồng.
---

# Kỹ năng Viết, Chỉnh sửa & Làm sạch KLTN (Tiếng Việt)

Bộ hướng dẫn chuẩn hóa báo cáo Khóa luận tốt nghiệp (KLTN) tiếng Việt theo phong cách bài báo khoa học: mạch lạc, khách quan, khóa dữ liệu, không sáo ngữ AI.

## Nguyên tắc bất di bất dịch (Hard Guardrails)

1. **Khóa dữ liệu & trích dẫn (Evidence Lock):**
   - Tuyệt đối **không bịa đặt** số liệu, kết quả thực nghiệm, kích thước tập dữ liệu, cấu hình, tên tác giả, năm xuất bản, DOI hoặc nguồn trích dẫn.
   - Khi chỉnh sửa hoặc làm sạch, giữ nguyên 100% mọi con số, đơn vị, công thức, tên biến và khóa trích dẫn (`[1]`, `\cite{...}`, `(Tác giả, 2024)`).
   - Nếu bản thảo thiếu bằng chứng/số liệu, chèn `[CẦN BỔ SUNG: mô tả ngắn]` thay vì tự suy diễn.
2. **Bảo toàn nghĩa khoa học & tính chừng mực:**
   - Không phóng đại kết quả (*"vượt trội tuyệt đối"*, *"giải quyết triệt để"*). Luôn gắn nhận định với phạm vi thí nghiệm và con số cụ thể.
3. **Bảo toàn cấu trúc định dạng nguồn:**
   - Với `.tex`: giữ nguyên các lệnh `\cite{}`, `\ref{}`, `\label{}`, môi trường toán học và macro.
   - Với `.docx`: không phá hủy style Heading, Caption, mục lục tự động hoặc field trích dẫn (Zotero/Mendeley/EndNote).

## Chọn chế độ làm việc (4 Modes)

| Mode | Khi nào dùng | Tài liệu tham khảo cần đọc |
|---|---|---|
| **`draft`** | Viết chương/mục mới từ đề cương, code, kết quả chạy thực nghiệm hoặc ghi chú thô | [references/structure-kltn.md](./references/structure-kltn.md) + [references/style-and-deai.md](./references/style-and-deai.md) |
| **`edit`** | Chỉnh sửa cấu trúc lập luận, tăng độ chặt chẽ khoa học, nối mạch giữa các mục/chương | [references/structure-kltn.md](./references/structure-kltn.md) + [references/style-and-deai.md](./references/style-and-deai.md) |
| **`clean`** | Làm sạch văn bản có sẵn: khử mùi AI/GPT, khử văn dịch word-by-word, chuyển bullet-spam sang văn xuôi, chuẩn hóa dấu câu & thuật ngữ | [references/style-and-deai.md](./references/style-and-deai.md) + [references/formatting-citations.md](./references/formatting-citations.md) |
| **`audit`** | Rà soát tổng thể trước khi nộp/bảo vệ (đối chiếu Mục tiêu–Kết quả, Hình/Bảng, trích dẫn, checklist hội đồng) | Chạy [scripts/audit_kltn.py](./scripts/audit_kltn.py) + [references/structure-kltn.md](./references/structure-kltn.md) + [references/formatting-citations.md](./references/formatting-citations.md) |

## Quy trình thực hiện chuẩn

1. **Xác định bối cảnh (tối thiểu hóa câu hỏi):**
   - Nhận diện mode (`draft` / `edit` / `clean` / `audit`), phạm vi (đoạn văn, 1 chương hay toàn bài), định dạng (`.md`/`.tex`/`.docx`).
   - Chuẩn trích dẫn mặc định: **IEEE** cho khối CNTT/Kỹ thuật, **APA 7** cho Kinh tế/Xã hội, **TCVN 6909** nếu theo mẫu Bộ GD&ĐT (hỏi lại chỉ khi cần xuất danh mục tài liệu tham khảo mà chưa rõ chuẩn).
2. **Đo trạng thái đầu vào (với file có sẵn):**
   - Chạy script rà soát nhanh:
     ```bash
     python3 .agents/skills/kltn-vietnamese-writing/scripts/audit_kltn.py <duong_dan_file>
     ```
3. **Nạp đúng file hướng dẫn trong `references/`:**
   - Chỉ đọc đúng file cần cho mode hiện tại để tiết kiệm ngữ cảnh.
4. **Thực thi theo từng khối logic (mục/tiểu mục):**
   - Trong `clean`/`edit`: sửa dứt điểm câu dài rối, sáo ngữ AI, lỗi dịch máy, chuẩn hóa thuật ngữ nhất quán theo bảng Glossary của bài.
   - Trong `draft`: bám sát cấu trúc 1 đoạn = 1 ý chính (`Câu chủ đề → Bằng chứng/Cơ chế → Diễn giải/Liên kết`).
5. **Kiểm chứng sau khi sửa (Bắt buộc với `edit`/`clean`):**
   - So sánh khóa dữ liệu giữa bản gốc và bản đã sửa để chắc chắn không rơi/lệch bất kỳ con số hay trích dẫn nào:
     ```bash
     python3 .agents/skills/kltn-vietnamese-writing/scripts/audit_kltn.py --diff <file_goc> <file_sau_sua>
     ```
   - Báo cáo ngắn gọn: nhóm lỗi đã xử lý, các vị trí `[CẦN BỔ SUNG]` (nếu có), và kết quả đối chiếu số liệu/trích dẫn.
