# RQ1 · Chạy thử P2B Conformer trên 487 video thi thử IELTS Speaking

**Ngày chạy: 18–19/12/2026 (ICT).** Mô hình trả được chẩn đoán cho 1.354 phần thi hiện có. Trên 412 video có nhãn Speaking dạng số, band cao hơn đi cùng tỷ lệ cảnh báo có trọng số thấp hơn (Spearman ρ = −0,440). Đây là phân tích thăm dò ở cấp video, không phải phép đo độ chính xác hay công thức chấm band Pronunciation.

## Mẫu và quy trình

- Trong 500 đường dẫn, 13 video chưa tải được đã được rút trước khi chạy. Lô chính còn 487 video: 399 có hình, 88 chỉ có âm thanh. Có 392 video xác định được mốc cả ba Part, 83 có hai và 12 có một. Không điền giả phần thiếu.
- Trong lô chính, 31 video đã vào Data và từng tham gia lượt thử Part 2; 456 vẫn là bản nháp chờ duyệt. Lần chạy này không thay đổi trạng thái duyệt. Không coi 487 video là 487 thí sinh độc lập.
- Dùng WAV đã chốt hoặc trích theo mốc nháp, mono PCM16 16 kHz. Chia phần dài thành các đoạn liên tiếp tối đa 165 giây, chọn ranh giới gần khoảng lặng. Chạy lại `faster-whisper` large-v3 trên GPU với mốc từ, rồi [phân tích lời nói tự do](../../../../services/ai-service/app/services/pronunciation_analysis.py) bằng `p2b_prod_conformer` FP32 trên CPU, tham chiếu phát âm US. Chuỗi âm đích suy từ ASR, không phải lời đọc chuẩn do người chấm cung cấp.
- [Bộ tổng hợp](../../../../services/ai-service/app/services/pronunciation_band.py) yêu cầu ít nhất 25% âm vị đủ điều kiện trong mỗi đoạn. Không gọi LLM, không huấn luyện lại và không dùng nhãn band làm đầu vào.

## Kết quả lô chính

| Phần | Số phần thi | Giờ âm thanh | Âm vị đánh giá / âm vị đích | Độ phủ | wPER gộp |
|---|---:|---:|---:|---:|---:|
| Part 1 | 481 | 32,50 | 721.806 / 875.671 | 82,43% | 24,88% |
| Part 2 | 456 | 24,66 | 517.688 / 622.069 | 83,22% | 26,15% |
| Part 3 | 417 | 32,63 | 738.111 / 882.904 | 83,60% | 25,08% |
| **Tổng** | **1.354** | **89,80** | **1.977.605 / 2.380.644** | **83,07%** | **25,28%** |

Cả 2.820 đoạn đều đủ điều kiện tổng hợp nhưng đều có trạng thái `partial`: còn vùng âm thanh, âm vị hoặc khe chưa đánh giá được. Có 5/51.084 phân đoạn ASR lỗi căn chỉnh hoặc suy luận cục bộ, không làm hỏng cả đoạn. **Độ phủ 83,07% không phải độ chính xác.**

Mô hình cảnh báo 219.019 lượt thay âm (S), 197.496 lượt bỏ âm (O) và 45.515 lượt chèn âm (I). Tính `wPER = (S + 1,25 × O + 0,75 × I) / số âm vị được đánh giá` sau khi cộng các số đếm trong từng nhóm. Đây là cảnh báo chưa được chuyên gia xác nhận; phần không đánh giá được không tính là đúng.

## So sánh thăm dò theo band Speaking

| Nhãn Speaking trong Studio | Video | wPER trung vị theo video |
|---|---:|---:|
| 4.0–5.5 | 93 | 30,70% |
| 6.0–6.5 | 119 | 26,40% |
| 7.0–7.5 | 120 | 23,24% |
| 8.0–9.0 | 80 | 20,23% |

Mỗi video đóng góp một quan sát. Loại riêng 75 video chưa có nhãn số khỏi phép so sánh, không loại khỏi thống kê độ phủ. Tương quan Spearman giữa band Speaking và wPER là **−0,440** (n = 412); giới hạn ở video có nhãn và đủ ba mốc Part thì **−0,494** (n = 332). Các trung vị trên không phải tỷ lệ gộp theo số âm vị ở bảng trước.

**Giới hạn:** Chưa tách chắc chắn lời thí sinh khỏi giám khảo, kiểm hết ranh giới Part hay đối chiếu người nói trùng. Chỉ 14 video có trường Pronunciation riêng không trống, chưa xác minh. Không dùng Speaking thay cho Pronunciation. Cần nghe kiểm tra và thu nhãn độc lập trước khi đánh giá khả năng phát hiện lỗi hoặc chất lượng phản hồi. Kết quả này không thay thế [Benchmark #21](../p2b_koel0_18k_v2/REPORT_VI.md), EXP-6 hay nghiệm thu sản phẩm.

## Đối chiếu lần chạy

Ngoài lô chính, kiểm tra riêng 83 phần của 29 video cũ (23 thuộc danh sách loại, 6 ngoài danh sách) và 1.603 đoạn ngoài mốc Part. Toàn lượt kết thúc lúc 20:01 ngày 19/12: **133,44 giờ, 4.544 đoạn có trạng thái cuối**. Trong đó 4.323 đoạn đủ điều kiện tổng hợp. Cả 221 đoạn không chấm đều nằm ngoài Part: 172 được ASR nhận diện là ngôn ngữ khác tiếng Anh, 34 thiếu bằng chứng, 8 không nhận ra lời và 7 không có tín hiệu nghe được.

- Mã nền: `93ff66d3a0a1be9c479c269f11c112f189babe47` kèm thay đổi cục bộ. Phiên bản mã và trọng số thực dùng được đối chiếu qua `pinned.sha256`. SHA-256 của checkpoint P2B: `309fb048416c3d3def94d574b0189408d19ebb62ee36e63cbc9f9dd94dbb4c35`.
- [Biên nhận SHA-256](SHA256SUMS.txt) dùng với thư mục cục bộ `data/mock_collector/real_full_20261218/`. Không đưa vào Git âm thanh, transcript, ID nguồn, nhãn từng video hoặc dự đoán chi tiết.
- Để tính lại, lọc `cohort=main` trong `parts.csv` và `recordings.csv`. Cộng số đếm theo Part cho bảng đầu. Với bảng sau, nối `recordings.csv` với `snapshot.json → videos` theo `video_id`; lấy `band` không trống, tính trung vị `wPER` theo nhóm và tương quan thứ hạng có xử lý đồng hạng. Lọc thêm `parts=3` cho phép so sánh thứ hai.

Kiểm tra tệp khi có bản lưu cục bộ, từ gốc repo:

```sh
cd data/mock_collector/real_full_20261218
sha256sum -c ../../../research/pronunciation-rq1/evidence/ielts_mock_20261219/SHA256SUMS.txt
sha256sum -c pinned.sha256
```
