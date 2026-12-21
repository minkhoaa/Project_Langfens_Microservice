# Kế hoạch điều chỉnh phản hồi phát âm trên toàn bản thu

> **Cập nhật tiến độ `15/12/2026`:** Nghiên cứu mô hình thế hệ mới **Phase 2 Wave P2-B (`langfens-mdd-koel0-18k-v2`)** đã hoàn tất Clean-Room Benchmark #21 và **đã wire + bật mặc định `p2b_prod_conformer`** trên toàn stack BE/FE (`services/ai-service/` + `AppHost` + `deploy/compose*.yaml` + `langfens-fe-app`, giữ tùy chọn `p2b_e2e_u16` và rollback tức thì `ens3`; `ai-service` pytest `373 passed`, HTTP smoke thật `/internal/pronunciation/analyze` trả `200 OK` `1006.56 ms` CPU). Các cổng còn lại của kế hoạch này là kiểm chứng E2E trình duyệt với WAV người Việt thật (`G1.3`) và đánh giá mù độc lập trên người học Việt Nam (**SPEECH-03/06 · Protocol H1 / EXP-6 · `G1.2`**). Xem chi tiết tại [CHECKPOINT.md](CHECKPOINT.md), [REPORT_VI.md](pronunciation-rq1/evidence/p2b_koel0_18k_v2/REPORT_VI.md) và [P2B.md](../services/ai-service/P2B.md).

**Trạng thái nền (`28–30/11/2026`, lịch sử): ĐÃ TRIỂN KHAI LUỒNG KỸ THUẬT — CHƯA XÁC NHẬN CHẤT LƯỢNG.** Bản đầu đã có worker động, job/ownership/history/retention của Speaking và UI toàn bài; runbook và phép kiểm thực trong [CHECKPOINT.md](CHECKPOINT.md). SPEECH-00/02/04/05 đã có mã/kiểm offline; riêng Speaking exam đã nhúng report ngay trang làm bài/kết quả và kiểm Chromium desktop/mobile với API fixture, không yêu cầu chuyển sang trang phân tích riêng. SPEECH-01 mới kiểm kỹ thuật bằng WAV tổng hợp, SPEECH-03/06 vẫn thiếu người thu/chấm và chưa chứng minh đạt mục tiêu chính xác. Không đánh dấu toàn bộ kế hoạch hoàn tất. Yêu cầu mới thay phạm vi sản phẩm chỉ kiểm `/t,d/` hoặc một câu mẫu trong [kế hoạch tổng](KE_HOACH_HOAN_THIEN_KLTN.md). Không sửa kết quả, bundle hoặc quyết định nghiên cứu lịch sử. Đã rà working tree backend tại `a0023fe`, frontend tại `354983b` và engine nghiên cứu tại `f220461`; cả hai checkout ứng dụng còn thay đổi chưa commit.

## 1. Đích nghiệm thu: người học nhận nhận xét về chính audio của mình

Người học thu hoặc upload **một bài nói nhiều câu** → hệ thống phân tích toàn bản thu → chỉ ra **từ/vị trí nào, âm nào nghi sai hoặc thiếu, căn cứ gì, nên luyện lại thế nào** → bấm nghe đúng vùng liên quan → thu lại và xem kết quả mới. Người học không phải tự tìm lỗi sau một lời nhắc chung “nghe lại”.

- Không còn `REFERENCE`, `PHONES`, `WORD`, `FOCUS` cố định trong đường suy luận người dùng. Văn bản và chuỗi âm được tạo từ đầu vào của phiên hiện tại.
- Mọi câu, từ, âm và khe thuộc phạm vi xử lý đều có kết quả hoặc lý do không phân tích được; không chỉ chọn một âm đẹp để trình diễn. Một đoạn thất bại không được biến thành đoạn đúng.
- Model phải chạy trên audio vừa nhận. Corpus, TTS, fixture và seed chỉ dùng kiểm thử/đối chứng, không tra kết quả có sẵn để trả cho người học. Giữ trọng số/hash và seed để tái lập **không phải** vấn đề cần loại bỏ.
- “Toàn bài” là độ phủ xử lý; “chính xác” phải được đo riêng. Không đồng nghĩa phát hiện 100% lỗi, phân tích được mọi ngôn ngữ, hay đã đánh giá trọng âm/ngữ điệu bằng model 39 âm hiện tại.

### Hai trường hợp đầu vào — không dùng chung một giả định sai

| Chế độ | Đầu vào và cách xử lý | Được kết luận về phần thiếu khi nào? |
|---|---|---|
| **Đọc theo văn bản** | Audio + toàn văn bản bài đọc do bài tập hoặc người dùng cung cấp. Cho phép đoạn mới, không cần có trong dataset hay danh sách seed. | Có chuẩn nội dung để đối chiếu thiếu từ/câu và chuẩn âm để xét thiếu âm. Sai khác transcript chỉ là ứng viên; cần kiểm audio/căn chỉnh trước khi báo lỗi. |
| **Bài nói tự do / chỉ upload audio** | ASR tạo transcript có mốc thời gian; hệ thống phân tích âm học các từ nhận diện đủ tin cậy trên toàn bản thu. Transcript được ghi rõ là máy nhận dạng và có thể sửa khi nhận dạng nhầm. | Không thể biết người nói **định nói nhưng bỏ hẳn từ/câu nào** nếu không có văn bản dự định. Có thể xét nghi thiếu âm trong từ đã xác định đủ chắc. Từ mơ hồ phải ghi chưa xác định, không lấy ASR tự đoán làm chuẩn đúng tuyệt đối. |

Không lấy câu hỏi IELTS hoặc câu trả lời trước của chatbot làm bài mà người học phải đọc lại. Không bắt người học tự nhập ARPAbet hoặc tự đánh dấu âm sai. Nếu thêm/sửa văn bản tham chiếu, tạo revision và phân tích lại; không giữ lỗi của revision cũ.

## 2. Khoảng cách trước khi triển khai — bản khảo sát lịch sử

Bảng này ghi hiện trạng lúc lập kế hoạch, không phải mã sau triển khai; xem trạng thái đầu tài liệu và [CHECKPOINT hiện tại](CHECKPOINT.md).

| Vị trí đã rà | Hiện trạng trước sửa / việc cần thay |
|---|---|
| [`app/read_aloud.py`](../services/ai-service/app/read_aloud.py) | Cố định `Please wait.`, 7 âm, `FOCUS=6`; chỉ lấy một target, bỏ các target/khe khác; giới hạn 10 giây, 2 MiB. API chưa nhận văn bản tham chiếu động. |
| `../langfens-fe-app/src/app/speaking/read-aloud/page.tsx` | Một nhãn C/S/O cho `/t/`, phát cả file; chưa có kết quả toàn bài, highlight từng vị trí hoặc phát vùng nghi vấn. |
| Engine `deploy/koel_ens3_mdd/engine.py` tại workspace nghiên cứu | Đã nhận chuỗi âm tùy đầu vào và trả **N target C/S/O + N+1 khe N/I**. Chưa xuất word map và timestamp trong response. `realized_top1` không xác nhận được âm thực phát; không dùng nó để khẳng định “đọc /a/ thành /b/”. |
| [`speech_eval_service.py`](../services/ai-service/app/services/speech_eval_service.py) và [`speech_eval.py`](../services/ai-service/app/routers/speech_eval.py) | ASR chỉ trả text; lỗi từ được suy từ so khớp tham lam, không phải chẩn đoán âm vị. `compute_score()` còn gán acoustic score `1.0` khi scorer lỗi. Phải tách sai khác nội dung khỏi lỗi phát âm và bỏ thành công giả. |
| [`speaking.py`](../services/ai-service/app/routers/speaking.py) và frontend roleplay | Có caller dùng score/lỗi cũ để tạo feedback và lưu memory. Phải chuyển cả caller; không chỉ sửa endpoint demo rồi để lời sửa thiếu căn cứ ở luồng khác. |
| [`SpeakingService.cs`](../services/speaking-service/Features/Services/User/SpeakingService.cs), [`SpeakingGradingConsumer.cs`](../services/speaking-service/Features/RabbitMq/SpeakingGradingConsumer.cs), [`AiSpeakingGrader.cs`](../services/speaking-service/Features/Services/Helper/AiSpeakingGrader.cs) | Các đường chấm hiện đưa **transcript**, không đưa bằng chứng âm vị, vào grader. Pronunciation trong [`prompt`](../services/ai-service/app/prompts/speaking_grade.py) hiện là ước lượng từ transcript; không được giới thiệu như nhận xét phát âm dựa trên audio. |

**Rủi ro mô hình đã biết:** [scorecard](pronunciation-rq1/evidence/scorecard_v1/REPORT_VI.md) ghi strict F1 Held‑6 **66,24%**, EpaDB **69,02%**, SAA‑27 **43,92%**; lớp chèn âm yếu hơn. Đây không phải “độ chính xác sản phẩm”. Mở rộng output không tự làm model chính xác hơn; có thể phải bổ sung tín hiệu/mô hình sau cổng khả thi, không được chỉ đổi UI rồi báo đạt.

## 3. Pipeline đề xuất — dùng hạ tầng hiện có

```text
Web: audio + chế độ + văn bản nếu có
  → Gateway xác thực
  → speaking-service: sở hữu submission, quyền xem và trạng thái xử lý
  → worker phát âm hiện có trong ai-service:
      kiểm audio / chuẩn hóa / chia đoạn
      ASR + mốc từ (bản nói tự do; hỗ trợ đối chiếu ở bài đọc)
      văn bản → từ điển/G2P đa biến thể → âm chuẩn + ánh xạ về từ
      căn chỉnh audio–văn bản, đánh dấu đoạn không khớp
      ENS3 trên mọi target/khe trong từng đoạn hợp lệ
      đối soát bằng chứng + chính sách phản hồi
  → speaking-service lưu kết quả gắn đúng audio và revision
  → Web: báo cáo toàn bài, nghe vùng liên quan, thu lại
```

Giữ entrypoint/model phát âm riêng khỏi grader band hiện tại để không xung đột môi trường. Không tạo thêm microservice, bộ điều phối hoặc hệ job riêng. Nếu phải xử lý nền, dùng MassTransit/RabbitMQ và trạng thái submission hiện có làm nền; event mới chỉ thêm khi hợp đồng hiện tại không phù hợp. Endpoint demo cũ giữ dưới nhãn diagnostic trong thời gian chuyển, không còn là đường sử dụng chính.

### A. Nhận audio và chia đoạn mà không làm mất bài

- Đề xuất bản đầu: WAV/WebM/MP3 được decoder hỗ trợ, tối đa **3 phút / 25 MiB**, chốt sau spike tài nguyên. Đồng bộ giới hạn frontend–Gateway–.NET–worker; không chỉ nâng giới hạn WAV 10 giây.
- Kiểm kích thước khi stream, thời lượng sau decode, tiếng nói/rỗng, clipping, nhiễu, ngôn ngữ và nhiều người nói. Không tự khẳng định chất lượng tốt khi không đo được; đoạn không đủ tin cậy có trạng thái riêng.
- Chuẩn hóa mono 16 kHz, giữ offset về bản gốc. Chia theo khoảng nghỉ/cụm từ trong giới hạn phần cứng; thử vùng chồng lấn khi cần, gộp theo ID/offset để không mất hoặc đếm đôi từ/âm ở biên.
- Bài đọc có từ/câu bị bỏ hoặc lặp không được ép căn chỉnh để “tạo ra” âm không có. Tách đối chiếu nội dung và căn chỉnh âm; đoạn lệch phải được xác định lại hoặc đánh dấu chưa phân tích được, không làm trượt mọi lỗi về cuối bài.

### B. Chuỗi âm động và căn chỉnh

- Tái sử dụng quy tắc word mapping/CMUDict đã có ở repo nghiên cứu sau khi rà tính phù hợp; đóng gói tài nguyên được phép dùng với phiên bản/hash, không phụ thuộc đường dẫn dataset của máy phát triển.
- Bổ sung một G2P cho từ ngoài từ điển sau spike tương thích **ARPAbet 39** và giấy phép. Xử lý dấu câu, số, viết tắt, từ lặp, co rút, tên riêng, từ đồng hình và biến thể hợp lệ. OOV chưa chắc phải có trạng thái riêng, không âm thầm dùng âm gần nhất.
- Tách offset ký tự, thứ tự từ và thứ tự âm; không dùng nội dung từ làm ID vì cùng từ có thể xuất hiện nhiều lần.
- Xuất timestamp từ chính căn chỉnh dùng để tính đặc trưng, hoặc một đường căn chỉnh đã kiểm tương đương. Engine hiện chưa trả timestamp; đây là hạng mục cần triển khai/kiểm, không giả định sẵn có.
- Căn chỉnh cưỡng bức không phải bằng chứng âm đó đã được phát. Với âm/từ thiếu, không bịa khoảng thời gian của âm không tồn tại; trả neo giữa các từ lân cận và phát cả cụm để đối chiếu.

### C. Chẩn đoán và phản hồi có căn cứ

- Giữ toàn bộ target/khe, không giới hạn `/t,d/`. Phân biệt **nghi thay âm, nghi thiếu âm, nghi thêm âm**, **thiếu/thay/lặp từ so với bài đọc**, **ASR/căn chỉnh không chắc**. Không đếm cùng một từ bị bỏ thành cả một lỗi từ và hàng loạt lỗi âm độc lập trong tổng kết.
- Sai khác ASR–reference tạo ứng viên nội dung, không tự biến thành lỗi phát âm. Thay greedy hiện tại bằng căn chỉnh chuỗi có phép thêm/bớt/thay rõ ràng; đưa đủ offset và âm thanh vào bước kiểm.
- Chính sách hiển thị có hai mức: **đủ bằng chứng để nêu lời sửa cụ thể** và **nghi vấn có vị trí/căn cứ nhưng chưa xác quyết**. Chưa rõ phải báo chưa rõ; không coi C là chắc chắn đúng và không coi toàn bộ `error_prob` là xác suất đúng của lời nhận xét.
- Muốn nói “bạn thiếu /t/” hoặc “/θ/ thành /s/”, phải chứng minh cơ chế xác minh âm học runtime trên dữ liệu mới. Spike đánh giá một nguồn tín hiệu bổ sung khi ENS3/`realized_top1` chưa đủ; không dùng nhãn gold, từ điển hay một câu LLM làm nguồn xác minh audio.
- Hướng dẫn luyện tập lấy từ mẫu hướng dẫn đã rà, gắn **âm chuẩn + từ + ngữ cảnh của lỗi**. Có thể chỉ cách tạo âm chuẩn ngay cả khi chưa biết âm thực phát, nhưng không khẳng định lỗi thay thế chưa được xác minh.
- LLM chỉ diễn đạt/tổng hợp issue đã có bằng chứng; không tự nghe qua transcript, tự thêm lỗi hoặc tự chấm lại âm. Bản đầu có thể dùng template, không cần thêm LLM.

## 4. Hợp đồng kết quả cần có

Thiết kế version mới/additive; không thay response một cờ thành danh sách mà không chuyển frontend/caller. Chốt wire DTO ở P0 trước khi viết triển khai.

| Nhóm | Nội dung tối thiểu |
|---|---|
| Định danh và tái lập | `analysis_id`, chủ sở hữu từ JWT, hash audio gốc/chuẩn hóa, reference text/source/revision, phiên bản model, ASR, từ điển/G2P, căn chỉnh và policy. Hash không thay cho kiểm quyền. |
| Trạng thái | `processing / completed / partial / failed`, lý do và trạng thái từng đoạn. `completed` nghĩa xử lý xong, không nghĩa phát âm đúng. |
| Độ phủ | Thời lượng và số từ/âm/khe tổng; phần phân tích hợp lệ, phần không chắc, phần chưa hỗ trợ. Phần bỏ qua phải xuất hiện trong báo cáo. Bài tự do không có mẫu số âm/từ dự định để tự công bố recall. |
| Từ/âm | ID theo vị trí, span trong reference/transcript, âm chuẩn/biến thể, timestamp hoặc neo nếu bị bỏ, kết quả các target và khe. |
| Issue | ID từ/âm/khe, loại, mức bằng chứng, lý do, nguồn tín hiệu, hướng dẫn sửa, vùng nghe lại. Âm thực phát để `null` khi không đủ căn cứ; không lấp bằng `realized_top1`. |
| Tổng kết | Số vị trí cần luyện theo loại, phần chưa kết luận và ưu tiên luyện. Không đổi trực tiếp % target C hoặc WER thành IELTS band. |

Không dùng `[]` đồng thời cho “không tìm thấy lỗi” và “không phân tích được”. Kết quả lịch sử/heuristic hiện có giữ nguồn và phiên bản cũ; không hồi tố gắn nhãn “đã phân tích âm học toàn bài”.

## 5. Giao diện theo hành vi người học

1. Chọn **đọc theo văn bản** hoặc **bài nói tự do**; thu/upload là hành động chính. Mẫu tổng hợp chuyển khỏi luồng chính sang diagnostic, không phải cách dùng mặc định.
2. Hiện audio và văn bản của phiên, trạng thái từng bước. Không yêu cầu người học biết trước lỗi; nếu ASR mơ hồ thì hiển thị vùng chưa chắc, việc sửa transcript là tùy chọn.
3. Kết quả hiện toàn bài; tô từ theo mức bằng chứng, phân biệt thiếu từ với chưa nhận dạng được. Cho xem tất cả issue, không chỉ ba lỗi đầu hoặc một âm cuối.
4. Mỗi issue cho biết **vị trí → âm chuẩn → điều phát hiện được → hướng dẫn**, kèm nghe vùng bản thu gốc có ngữ cảnh. Nếu chỉ đủ biết nghi sai âm chuẩn thì nói đúng mức đó, không bịa âm đã phát.
5. Có tổng kết độ phủ và vùng chưa kết luận; không biến một bài `partial` thành thông báo “không có lỗi”. Có thao tác thu lại từ/cụm hoặc cả bài.
6. Bản thu lại là analysis mới. Chỉ đối chiếu cùng văn bản/đơn vị tương thích; không báo tiến bộ chỉ vì lần hai không phát hiện lỗi hoặc model đổi phiên bản.

Ví dụ bố cục, **không phải output model đã kiểm**: “Từ *worked*, câu 3 · nghi thiếu /t/ cuối từ · nghe cụm 00:18–00:20 · luyện /wɜːrkt/”. Thời gian/loại lỗi trong sản phẩm phải lấy từ bản thu thực, không từ ví dụ này.

## 6. Backlog, thứ tự và cổng dừng

Ước lượng dưới đây là **ngày công kỹ thuật**, chưa gồm chờ thu/chấm, xử lý quyền dữ liệu hoặc nghiên cứu model mới. A/B là vai trò đề xuất, không giả định có thêm nhân lực. Không cam kết lịch tích hợp toàn bài đạt chất lượng chỉ từ tiến độ UI.

| ID / ưu tiên | Việc và nơi thay đổi | Ước lượng / chủ | Đạt khi |
|---|---|---|---|
| **SPEECH-00 · P0** | Chốt hai mode, DTO, mục tiêu chất lượng, dữ liệu/retention và profile benchmark; sửa ý nghĩa lỗi/score trong `speech_eval_service.py`, các router, schema, frontend roleplay và tests. | 1–2 ngày · A+B | Lỗi scorer trả unavailable/null, không `1.0`; nội dung khác transcript không được mô tả là lỗi âm học; không lấy lời chatbot làm reference. Khóa protocol trước tập xác nhận. |
| **SPEECH-01 · P0** | Spike động trên **bản thu mới nhiều câu**: reference → G2P/map → ENS3 toàn chuỗi; thử timestamp, đoạn lệch và free-speech. Thu pilot/chấm mù bắt đầu song song từ bước này. | 2–3 ngày kỹ thuật · A | Có báo cáo cụ thể khả năng định vị, S/O/I, thiếu từ, OOV, tài nguyên và lỗi còn lại. Không chỉ thay một seed khác. Chỉ đi tiếp như sản phẩm khi có đường xác minh lời sửa khả thi; nếu không, ghi blocker mô hình. |
| **SPEECH-02 · P0** | Hoàn thiện chuẩn hóa/chia đoạn, word/phone map, biến thể, căn chỉnh, full target/khe và schema kết quả trong worker. Pin dependency/tài nguyên và kiểm parity baseline. | 4–6 ngày · A | Câu/đoạn mới không cần sửa mã, không mất đầu/giữa/cuối; lỗi hoặc từ bị bỏ không làm lệch toàn bài. Bản rõ/bản không rõ đều được phản hồi đúng trạng thái. |
| **SPEECH-03 · P0** | Policy bằng chứng và lời sửa, kiểm thay âm thực phát nếu đủ cơ sở. Không thêm model mặc định khi spike chưa chứng minh lợi ích. | Trong SPEECH-01/02; nghiên cứu mới tách riêng · A + người chấm | Phản hồi cụ thể có mức chất lượng đã đo, không chỉ lời nhắc. Nếu model chưa qua cổng thì **chưa đạt**, không hoàn thành bằng cách đổi tất cả thành “nghe lại”. |
| **SPEECH-04 · P0** | Nối submission/status/history có quyền trong `speaking-service`; HTTP worker, Gateway/AppHost, timeout/hủy/idempotency; schema persistence riêng cho analysis, không nhét issue vào band. | 2–3 ngày · B | Reload còn kết quả đúng phiên/người; lỗi/retry không trộn audio/revision hoặc tạo kết quả giả. Chạy nền qua hạ tầng sẵn có nếu cần, không giữ HTTP dài vượt timeout 45 giây hiện tại. |
| **SPEECH-05 · P0** | Thay trang read-aloud và nối hiển thị feedback cho audio roleplay/Speaking; typed API client, highlight/vùng nghe lại/coverage. Gắn rõ nguồn của score transcript cũ. | 2–3 ngày · B | Một người mới upload bài của họ và nhận báo cáo cả bài, mở từng lỗi nghe đúng vùng; UI phân biệt suspected/unsupported/failed. Chưa suy band từ ENS3; hợp đồng attempt hiện tại giữ tương thích. |
| **SPEECH-06 · P0** | Chạy xác nhận tách người/câu, kiểm tích hợp và bàn giao lỗi/giới hạn. | 3–5 ngày kỹ thuật + thời gian người chấm · A+B | Qua cổng mục 7 hoặc ghi chưa đạt với số đo, không dùng fixture thay dữ liệu mới. Có bản thu ngoài tập mẫu chạy từ trình duyệt đến kết quả. |

**Tổng sơ bộ: 14–22 ngày công**, SPEECH-03 nằm trong spike/pipeline nếu không cần nghiên cứu mới. Sau SPEECH-01 phải cập nhật ước lượng theo dữ liệu và máy chạy thật. B có thể làm shell UI/contract tests song song, nhưng không xây lớn trước khi rõ chất lượng âm học.

### Những chỗ phải đi cùng thay đổi

- **AI:** `app/read_aloud.py`, `app/services/speech_eval_service.py`, `app/routers/{speech_eval,speaking}.py`, schema, dependency và các test `test_read_aloud.py`, `test_speech_eval.py`/roleplay. Tách acoustic feedback khỏi prompt `speaking_grade.py`; không quảng bá transcript-only là nghe phát âm.
- **Model:** adapter xuất mapping/timestamp, đóng gói tài nguyên G2P, test parity. Không sửa bundle hay hiện vật nghiên cứu đóng băng; thay engine/API thì version mới, không ghi đè `f220461`.
- **.NET:** `speaking-service` endpoints/services/consumer, entities/DTO/client, storage và tests. Không đọc DB của service khác. Nếu phải đổi message dùng chung thì đọc guide `_shared` và `attempt-service`, kiểm producer/consumer, giữ correlation và wire cũ.
- **Web checkout riêng:** trang `speaking/read-aloud`, roleplay, `src/services/{speaking,roleplay}.ts`, types/tests; kiểm `SpeakingScreen` và `SpeakingResultView` để không còn suy “nghe audio” từ score transcript.
- **Vận hành:** Gateway routes/auth/timeout, AppHost endpoint injection, test config và cấu hình tích hợp tại [CHECKPOINT.md](CHECKPOINT.md). Không chạy Aspire/migrate/seed trên DB dùng chung để xác nhận.

## 7. Đo “chính xác” — chốt trước, không chọn vài ca đúng

### Dữ liệu và cách chấm

- Bộ hồi quy cũ giữ để bảo toàn, **không thay tập nghiệm thu**. Bổ sung audio người dùng mới có đồng ý sử dụng, cả mic thật và upload; câu/đoạn không có trong seed hoặc tập chọn model.
- Pilot đề xuất **6–10 người Việt**, mỗi người **2 bài đọc 30–90 giây và 1 bài nói tự do 30–90 giây**. Có bài đọc đúng, lỗi tự nhiên, thiếu từ/cụm, lặp, nhiều lỗi và audio khó; ca cố ý cài lỗi báo riêng. Pilot chỉ tìm lỗ hổng/quy ước, không xác nhận cuối.
- Hai người nghe độc lập có năng lực ngữ âm, không thấy model/feedback, gán vị trí/loại và `uncertain`; phân xử và báo đồng thuận. Chấm nội dung lời sửa đúng–rõ–hữu ích riêng với nhãn phát âm.
- Khóa cấu hình/policy trên dữ liệu phát triển; tập xác nhận có **người và bài đọc mới**, cỡ mẫu/support được chốt sau pilot **trước khi xem dự đoán xác nhận**. Không tune trên Eval lịch sử, không mở `test_sealed`, không dùng gold làm input runtime.

### Cổng chất lượng đề xuất để duyệt ở SPEECH-00

Các số sau là **mục tiêu**, không phải kết quả đã đạt hoặc bảo đảm khả thi với ENS3. Đề xuất cho từng mode/nhóm lỗi được quảng bá, không chỉ một micro-F1 đẹp:

| Cổng | Tiêu chí dự kiến |
|---|---|
| Lời nhận xét cụ thể | Precision đúng **vị trí + loại** ≥ **90%**, recall trên **toàn bộ lỗi gold đủ xác định** ≥ **70%**. Issue bị policy giấu/chuyển unknown vẫn là bỏ sót khi gold xác định được; không nâng precision bằng cách gần như im lặng. |
| Âm thay thế được nêu đích danh | Đo riêng độ đúng “/a/ thành /b/”, mục tiêu precision ≥ **95%** trước khi mở lời khẳng định. Nếu không đủ support thì không mở nhãn đó. Không lấy F1 S nói chung thay phép đo này. |
| Độ phủ | Mọi đoạn có trạng thái; với audio rõ nằm trong giới hạn đã công bố, ≥ **90%** từ/âm đủ điều kiện có phân tích hợp lệ. Báo thêm phần OOV, ASR mơ hồ, alignment lỗi và phần gold cũng chưa xác định. Không coi từ/câu thật sự bị bỏ là audio không rõ để loại khỏi recall. |
| Định vị/phát lại | Đo sai số biên/độ khớp đoạn và tỷ lệ vùng phát chứa đúng từ/cụm mà người chấm xác định; mục tiêu ≥ **90%** vùng phát hợp lệ. Với omission dùng neo/ngữ cảnh, không đòi interval âm không tồn tại. |
| Support và bất định | Đề xuất ít nhất **50 lỗi gold/nhóm** trên **≥5 người mới** cho nhóm muốn công bố, có đủ ca đúng để đo báo oan. Báo TP/FP/FN và KTC theo người; đây là sàn pilot cho quyết định thử nghiệm, không chứng nhận production. Không đủ support thì nhóm đó chưa được xác nhận. |
| Bài nói tự do | Đo WER/độ tin cậy word map và lỗi âm học trên từ xác định được; báo riêng phần ASR làm sai. Không báo recall thiếu từ/câu dự định khi không có chuẩn ý định. |

Báo cả precision/recall/F1 strict từng S/O/I, báo oan trên âm/từ đúng, lỗi bị bỏ sót, unknown và độ phủ, đúng loại thiếu từ, WER riêng, P50/P95/peak RAM–VRAM trên bài đầy đủ. Không dùng WER thấp để kết luận phát âm đúng; không dùng score band để thay bảng này.

**Nếu trượt:** phân loại nguyên nhân ASR, G2P/biến thể, alignment, head hay wording. Sửa đúng tầng và xác nhận trên dữ liệu tách biệt. Nếu bottleneck là model thì mở một kế hoạch nghiên cứu có ngân sách/dữ liệu được duyệt; không sweep tiếp các tập đã xem, không thay bằng audio đã biết nhãn để demo đạt. Bản chỉ phủ vài âm hoặc chỉ có “nghe lại” vẫn là diagnostic chưa đáp ứng yêu cầu này.

## 8. Kiểm thử bắt buộc và an toàn dữ liệu

- **Logic/API offline:** reference mới, số/tên riêng/từ lặp, biến thể, thiếu âm, chèn âm, thiếu nguyên từ/câu, lệch đầu/cuối bài, im lặng/nhiễu, OOV, transcript sai, alignment fail, model unavailable. Mock để kiểm nhánh, không gọi đó là chứng minh độ chính xác.
- **Toàn bài:** ca dài nhiều đoạn có lỗi đầu/giữa/cuối, không mất/đếm đôi ở biên, không cắt âm cuối; mọi offset hợp lệ về audio gốc. Không có timestamp thì không hiện nút phát vùng giả.
- **Không hardcode:** kiểm model nhận đúng nội dung audio/phones của request; đổi reference phải sinh lại map, đổi audio phải chạy lại đúng audio. Đổi tên file không thay dự đoán. Không bắt hai audio khác nhau luôn phải có nhãn khác nhau vì cả hai có thể hợp lệ.
- **Caller/tương thích:** API/schema, roleplay memory/prompt, .NET client/history và UI cùng version. Không lưu nghi vấn ASR thành lỗi âm học đã xác nhận. Dữ liệu/score cũ không bị ghi đè hoặc tính band lại tự động.
- **Tích hợp cô lập:** Browser → Gateway JWT → service → worker; `401/403`, truy cập chéo user, hết hạn, timeout/hủy/retry/restart, upload lặp, một đoạn hỏng và storage unavailable. DB test disposable, provider giả cho nhánh không cần AI; phép đo chất lượng dùng inference thật và nhãn nghe độc lập.
- **Quyền riêng tư:** danh tính từ JWT, giới hạn file/thời lượng/concurrency, chỉ tải audio từ nguồn storage do service kiểm soát; không fetch URL tùy ý. Lưu private có quyền xem/xóa và thời hạn giữ được chốt; không mặc định URL Cloudinary công khai là đủ an toàn. Dọn temp khi lỗi/hủy, không log audio/transcript cá nhân hoặc commit dữ liệu người dùng.

## 9. Quyết định thực hiện

1. **Làm trước SPEECH-00/01**, đồng thời đặt lịch thu/chấm mới. Đầu ra đầu tiên là pipeline động và báo cáo khả thi trên audio người học, không phải thêm bộ mẫu hoặc UI đẹp hơn.
2. Chốt khả năng xác minh và điều kiện “được nói người học sai/thiếu âm gì” rồi triển khai SPEECH-02–05; không hạ mục tiêu về lại một seed để kết thúc.
3. Chỉ nghiệm thu sau SPEECH-06. Mã chạy được, toàn bài có output và phản hồi đủ chính xác là **ba cổng khác nhau**.

Lượt lập kế hoạch ban đầu không chạy compute hoặc mutation. Lượt triển khai tiếp theo đã chạy inference cục bộ trên WAV tổng hợp mới và sinh migration bằng design-time factory, **không apply DB**, không train/deploy/provider trả phí hoặc sửa bundle. Khả năng đạt cổng chính xác trên người học mới vẫn là rủi ro lớn nhất; chưa có dữ liệu/người chấm thì không được coi UI/pipeline hoàn thành là SPEECH-03/06 đạt.
