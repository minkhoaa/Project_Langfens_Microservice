# PHỤ LỤC A. DANH MỤC DỊCH VỤ, CƠ SỞ DỮ LIỆU VÀ TUYẾN GIAO DIỆN

## A.1. Dịch vụ và quyền sở hữu cơ sở dữ liệu

Bảng A.1 liệt kê 12 dịch vụ của Langfens. Chín dịch vụ sở hữu cơ sở dữ liệu (CSDL) PostgreSQL riêng. Các dịch vụ 1–10 dùng nền tảng của Microsoft (.NET 10), dịch vụ 11 dùng Python 3.12 và FastAPI, dịch vụ 12 dùng Node.js 24 và TypeScript. Cổng YARP và Aspire AppHost thuộc hạ tầng định tuyến và điều phối nên được tính riêng.

**Bảng A.1.** Dịch vụ, dữ liệu thuộc quyền quản lý và kênh giao tiếp chính

| STT | Dịch vụ | Trách nhiệm chính | CSDL PostgreSQL | Outbox EF Core | Giao tiếp và lưu trữ bổ trợ |
| ---: | :--- | :--- | :--- | :---: | :--- |
| 1 | auth-service | Tài khoản, OTP, JWT, phiên, lựa chọn ConsentAiMemory | auth-db | Có | HTTP, Redis, RabbitMQ |
| 2 | email-service | Gửi thư và chuyển yêu cầu xác minh thư điện tử | Không | – | HTTP, RabbitMQ, giao thức truyền thư đơn giản (SMTP) |
| 3 | exam-service | Ngân hàng đề, phiên bản ExamRevision, phê duyệt, quyền giao đề | exam-db | Không | HTTP, gRPC, RabbitMQ |
| 4 | attempt-service | Lượt làm, bản chụp chấm PaperJson, Placement, phân tích và khuyến nghị | attempt-db | Có | HTTP, gRPC, RabbitMQ |
| 5 | writing-service | Bài viết, phiên bản, hàng đợi chấm bền vững (lease/retry) và kết quả chấm | writing-db | Có | HTTP (/ready), RabbitMQ, Channel kiểu Guid đánh thức nhanh |
| 6 | speaking-service | Bản thu, chép lời, tác vụ phát âm (Outbox/lease), nhập vai (HMAC), dữ kiện M3 | speaking-db | Có | HTTP (/ready), WebSocket, RabbitMQ, MinIO S3 (bản thu Speaking), đĩa WAV cục bộ đơn nút (Read-Aloud) |
| 7 | vocabulary-service | Bộ thẻ, nhật ký và lịch ôn SM-2 [46] | vocabulary-db | Có | HTTP, RabbitMQ |
| 8 | dictionary-service | Nhập từ, tra cứu và gợi ý | dictionary-db | Không | HTTP, chỉ mục GIN pg_trgm |
| 9 | course-service | Khóa học, bài học, ghi danh và tiến độ | course-db | Có | HTTP, RabbitMQ |
| 10 | gamification-service | Điểm kinh nghiệm, thành tích và thông báo | gamification-db | Có | HTTP, RabbitMQ |
| 11 | ai-service | Hội thoại, tiếng nói (TTS chia đoạn), âm vị, RAG (đối chiếu đồng bộ KB), phản hồi | Không | – | HTTP (/api/ready), WebSocket, Redis, Qdrant, Ollama, Groq |
| 12 | generation-harness | Điều phối tác nhân, kiểm định, quản lý bản đề và biên nhận | Không | – | HTTP (/ready), SSE, API mô hình, tệp phiên sinh |

*Ghi chú: Ký hiệu "–" biểu thị dịch vụ không sở hữu CSDL PostgreSQL riêng. Trong 9 CSDL PostgreSQL, 7 CSDL cài đặt bảng Outbox/Inbox của MassTransit (OutboxMessage, OutboxState, InboxState); hai CSDL không cài Outbox gồm exam-db (kết nối RabbitMQ cho UserErasureRequestedConsumer mà không dùng bảng Outbox) và dictionary-db (CSDL tra cứu chỉ đọc và nhập từ điển, không sử dụng RabbitMQ).*

Cột CSDL chỉ phản ánh quyền sở hữu PostgreSQL. Chẳng hạn, ai-service sử dụng Redis và Qdrant nhưng ghi dữ kiện dài hạn M3 qua API của speaking-service; speaking-service lưu bản thu Speaking thông thường trên MinIO S3 và giữ riêng tệp WAV của đường Read-Aloud trên đĩa cục bộ đơn nút (PronunciationAudioStore). Ngoài ra, generation-harness lưu tệp phiên sinh cục bộ, còn bản đề đã nhập thuộc exam-service. Hợp nhất máy chủ PostgreSQL không làm thay đổi quyền sở hữu giữa các dịch vụ.

## A.2. Phân nhóm các tuyến giao diện Next.js

Trong 64 điểm định tuyến page.tsx, trang giới thiệu / được tính riêng. Bảng A.2 liệt kê 63 tuyến còn lại, gồm 46 tuyến người học và 17 tuyến quản trị (15 mẫu động được tính mỗi mẫu một lần). Ký hiệu (1) chỉ chuyển hướng phía máy chủ bằng redirect(); (2) chỉ chuyển hướng phía trình duyệt bằng router.replace().

**Bảng A.2.** Phân nhóm 63 tuyến giao diện ngoài trang giới thiệu

| Khu vực | Nhóm chức năng | Số tuyến | Đường dẫn |
| :--- | :--- | ---: | :--- |
| Người học | Khởi đầu và hồ sơ | 3 | /home, /onboarding, /profile |
| Người học | Xác thực | 5 | /auth/login, /auth/register, /auth/verify, /auth/reset-password, /auth/verify-forgot-password |
| Người học | Luyện tập | 2 | /practice (1), /practice/[group] |
| Người học | Làm bài | 3 | /do-test/[skill] (1), /do-test/[skill]/start/[examId], /do-test/[skill]/[attemptId] |
| Người học | Kết quả và lịch sử | 3 | /attempts/[attemptId], /attempts/[attemptId]/review (1), /history |
| Người học | Đánh giá đầu vào | 3 | /placement (1), /placement/[attemptId], /placement/[attemptId]/result |
| Người học | Trợ lý và bộ nhớ | 2 | /assistant, /settings/memory-privacy |
| Người học | Speaking | 3 | /speaking, /speaking/roleplay, /speaking/read-aloud |
| Người học | Writing và Grammar | 4 | /writing (1), /grammar, /grammar/explainer, /grammar/practice/[attemptId] |
| Người học | Thẻ từ vựng | 5 | /flashcards, /flashcards/create, /flashcards/explore, /flashcards/[deckId], /flashcards/[deckId]/edit |
| Người học | Từ điển | 2 | /dictionary, /dictionary/[id] |
| Người học | Khóa học | 3 | /courses, /courses/[id], /courses/[id]/learn |
| Người học | Tiến trình và ôn tập | 5 | /analytics, /study-plan, /error-review, /bookmarks, /notes |
| Người học | Thành tích và thông báo | 3 | /achievements, /leaderboard, /notifications |
| Quản trị | Truy cập và người dùng | 4 | /admin (1), /admin/login, /admin/dashboard, /admin/users |
| Quản trị | Đề thi và câu hỏi | 4 | /admin/exams, /admin/exams/[id], /admin/exams/reading-paper (2), /admin/questions |
| Quản trị | Sinh đề, rà soát và kho tri thức | 3 | /admin/generate, /admin/ai-workbench, /admin/kb |
| Quản trị | Quản lý học liệu | 4 | /admin/speaking, /admin/writing, /admin/vocabulary, /admin/courses |
| Quản trị | Nhật ký và giám sát | 2 | /admin/audit-logs, /admin/telemetry |

Máy chủ thực hiện sáu chuyển hướng thuộc nhóm (1). Tuyến /placement dẫn về /home, /writing dẫn đến /practice/writing và /admin dẫn đến /admin/dashboard. Tuyến /practice dẫn đến /practice/reading với tham số item=reading_full. Với /do-test/[skill], đích đến là trang luyện kỹ năng hợp lệ hoặc /practice. Tuyến /attempts/[attemptId]/review dẫn về /attempts/[attemptId].

Trình duyệt thực hiện một chuyển hướng thuộc nhóm (2). Tuyến /admin/exams/reading-paper gọi router.replace("/admin/generate") sau khi gắn giao diện và hiển thị liên kết dự phòng đến cùng đích.

## A.3. Đặc tả các ca sử dụng chính

Bảng A.3 mô tả điều kiện thực hiện, luồng chính và các trường hợp ngoại lệ của mười ca sử dụng thuộc tám nhóm. Cách tách hai cặp UC-01a và UC-01b, UC-08a và UC-08b tương ứng với các quyền và tác nhân trong Hình 3.1.

**Bảng A.3.** Đặc tả chi tiết các ca sử dụng trọng tâm của hệ thống Langfens (UC-01a đến UC-08b)

| Mã và ca sử dụng | Tác nhân | Điều kiện trước và sau | Luồng sự kiện chính | Luồng thay thế và ngoại lệ |
| :--- | :--- | :--- | :--- | :--- |
| UC-01a. Đăng ký OTP, đăng nhập JWT/Google và quản lý hồ sơ tài khoản | USER | Tiền: Chưa đăng nhập hoặc có JWT hợp lệ. Hậu: Xác minh tài khoản, cấp phiên JWT và cập nhật hồ sơ người học. | Đăng ký/OTP hoặc đăng nhập Google → cấp phiên JWT → người dùng quản lý hồ sơ, mục tiêu học tập và cài đặt tài khoản tại /profile. | Sai mật khẩu/OTP → chưa xác thực; phát hiện gửi lại mã làm mới cũ (PrevJti) → thu hồi toàn bộ họ phiên của tài khoản; người dùng có thể đặt lại mật khẩu qua OTP. |
| UC-01b. Quản lý quyền riêng tư và xóa M1–M3 (ConsentAiMemory, Qdrant và Roleplay Outbox) | USER | Tiền: Có JWT hợp lệ. Hậu: Cập nhật cờ ConsentAiMemory (*opt-in*) hoặc yêu cầu xóa M1–M3. | Người dùng truy cập /settings/memory-privacy → bật/tắt ConsentAiMemory trên auth-service hoặc kích hoạt xóa dữ liệu bộ nhớ trợ lý AI. | Mất kết nối auth-service khi bật bảo vệ → ai-service chặn đọc/ghi M3 (*fail-closed*); yêu cầu xóa áp dụng cho Redis, PostgreSQL và Qdrant, có thể phải thử lại nếu chỉ xóa được một phần. Trình duyệt xóa roleplayOutbox. |
| UC-02. Đánh giá đầu vào và làm bài theo bản chụp PaperJson | USER | Tiền: Có JWT; đề ở trạng thái PUBLISHED và đúng OwnerUserId nếu riêng tư. Hậu: Lưu Attempt (PaperJson bất biến) và điểm chấm độc lập ngân hàng đề. | Gọi POST /api/attempt/attempts:start (qua YARP /api-attempts/attempt/attempts:start) → gRPC GetInternalExam → lưu PaperJson → chiếu lọc đáp án GrpcSnapshotSanitizer → lưu nháp định kỳ → nộp bài và chấm điểm. | Truy cập đề PRIVATE_LEARNER của người khác → gRPC PermissionDenied (không đủ quyền); Placement quá hạn 120 giây → chấm tạm kỹ năng sẵn có và cập nhật lại khi điểm Writing/Speaking về muộn. |
| UC-03. Hội thoại AI văn bản, thoại WebSocket và Roleplay | USER | Tiền: JWT hợp lệ, không trong lượt thi đang mở. Hậu: Trả reply_text + nguồn RAG + âm thanh PCM16 chia đoạn; cập nhật M1–M2 cuộn. | Kết nối /ws/assistant/voice → gửi PCM16 + audio_end → faster-whisper:base → kiểm tra lượt thi và ConsentAiMemory trước khi đọc M3 → gọi Groq → kiểm lại quyền khi ghi M3 → phát TTS chia đoạn theo câu. | Đang làm bài thi → EXAM_IN_PROGRESS (không đủ quyền); barge_in xóa đệm thu; lỗi tổng hợp bằng espeak-ng → sóng sin 220 Hz (pcm16_fallback); mất mạng Roleplay → lưu hàng đợi roleplayOutbox theo userId (TTL 24 giờ). |
| UC-04. Chẩn đoán phát âm cấp âm vị (Read-Aloud) | USER | Tiền: Tệp âm thanh ≤ 25 MiB (26,2 MB), thời lượng 0,25–180 giây. Hậu: Tạo tác vụ Outbox nguyên tử, suy luận Koel0–Conformer và lưu báo cáo not_human_validated. | Nộp WAV kèm requestId → lưu CSDL + Outbox trong 1 giao dịch → trả đã tiếp nhận → consumer cấp lease 3 phút kèm nhịp tim gia hạn 1 phút theo Version, gọi ai-service → kiểm Version/hạn → lưu báo cáo S/O/I. | Trùng requestId cùng nội dung → trả tác vụ cũ (lệch nội dung → xung đột); tác vụ chạy > 3 phút được gia hạn lease an toàn; consumer dừng giữa chừng → nhả lease hoặc RecoverStaleProcessingAsync thu hồi tối đa 2 lần; tác vụ bị hủy → loại kết quả cũ. |
| UC-05. Nộp Writing bất đồng bộ và sửa lỗi Grammar | USER | Tiền: Bài viết hoặc câu trả lời hợp lệ. Hậu: Lưu WritingGradingJob, chấm bốn tiêu chí kèm RagFeedbackCard, hoặc gắn cờ rà soát câu Grammar mở không treo bài. | Nộp Writing kèm requestId → lưu PENDING trên PostgreSQL → worker giành lease nguyên tử, cắt tỉa ngân sách token và gọi AI → giao dịch 1-TX ghi bản chấm + SUCCEEDED + trích dẫn khớp prompt. | Quá 180 giây trên trình duyệt → giữ jobId để kiểm tra (GET /api/writing/jobs/{jobId}) hoặc hủy PENDING (POST /api/writing/jobs/{jobId}/cancel); đầu vào tối thiểu vượt ngân sách → yêu cầu quá lớn trước khi gọi mô hình; gặp giới hạn tần suất/dịch vụ tạm không khả dụng → backoff hữu hạn; câu Grammar mở cần rà soát → hoàn tất GRADED tạm 0 điểm chờ duyệt ở UC-08a. |
| UC-06. Ôn thẻ SM-2, từ điển và tiến trình sự kiện | USER | Tiền: Có JWT; sở hữu bộ thẻ khi thêm thẻ qua công cụ AI. Hậu: Cập nhật lịch ôn SM-2 và cộng XP lũy đẳng qua RabbitMQ. | Tạo thẻ qua create_sm2_flashcard (frontMd/backMd/hintMd). Khi ôn thẻ tại /flashcards, hệ thống lưu lịch ôn và CardReviewedEvent vào Outbox để gamification-service cộng XP. | Thêm thẻ vào bộ thẻ không thuộc sở hữu → không đủ quyền; giao lại sự kiện RabbitMQ → XpTransactions khử trùng qua chỉ mục duy nhất (UserId, Source, SourceId); Roleplay đặt AwardsXp = false. |
| UC-07. Sinh đề đa tác nhân và kiểm định qua bốn cổng | CONTENT_REVIEWER, ADMIN | Tiền: Quyền biên tập; chế độ native để sinh mới, evidence để đọc bản lưu. Hậu: Xuất gói đề kèm báo cáo bốn cổng và mã băm ArtifactSha256. | Gửi POST /api-generation/jobs → theo dõi SSE /api-generation/jobs/{id}/events → xem bốn cổng kiểm định (execution, json, contract, rules) và mã băm SHA-256 trên /admin/generate. | Chế độ evidence từ chối sinh mới và báo dịch vụ tạm không khả dụng (chỉ đọc bản lưu niêm phong); lỗi cổng trước làm cổng quy tắc ghi SKIPPED; mất luồng SSE → chuyển sang truy vấn 2,5 giây. |
| UC-08a. Nhập nháp, phê duyệt đề, quản trị học liệu và rà soát Grammar | CONTENT_REVIEWER, ADMIN. Riêng rà soát Grammar cần attempt.review, mặc định chỉ ADMIN có quyền này. | Cần gói đề hợp lệ, quyền quản trị kho hoặc câu đang chờ duyệt tùy thao tác. Kết quả tương ứng là bản đề đã duyệt, trạng thái kho hoặc điểm cập nhật. | Nhập qua POST /api/admin/exam/import-draft, duyệt qua POST /api/admin/exam/{id}/approve và ghi editorial_audit_logs. Kiểm tra kho tại GET /api-ai/v1/kb/status, làm mới qua POST /api-ai/v1/kb/reingest. Rà soát Grammar qua POST /api-attempts/admin/attempt/{id}/answers/{qid}/review (Bảng A.4). | Thiếu hoặc lệch expectedRevisionSha256 dẫn đến yêu cầu không hợp lệ hoặc xung đột. Chỉ duyệt được câu ở trạng thái pending_review. Kho lệch nội dung hoặc phiên bản báo DRIFT. Lỗi nạp kích hoạt hoàn tác ở mức nỗ lực tối đa, không tác động speaking_memory. |
| UC-08b. Phát hành đề riêng/lô (SHA-256) và quản trị tài khoản, phân vai | ADMIN | Tiền: Quyền ADMIN độc quyền; đề nhập đã có ApprovedRevisionSha256 khi phát hành. Hậu: Phát hành đúng bản đề đã duyệt hoặc cập nhật trạng thái tài khoản, phân vai và học liệu. | ADMIN phát hành riêng (PUT /api/admin/exam/update/{id}) hoặc duyệt phát hành lô đề đã phê duyệt (batch-approve); quản trị tài khoản và phân vai tại /admin/users, quản lý học liệu (/admin/speaking, /admin/writing, /admin/vocabulary, /admin/courses) và theo dõi nhật ký tại /admin/audit-logs. | Sửa nội dung sau duyệt rồi phát hành hoặc gọi batch-approve với đề chưa duyệt → xung đột; vai trò thấp hơn ADMIN gọi tuyến độc quyền → không đủ quyền; đề tạo thủ công (IsImported = false) hiện miễn khóa ExamRevision. |

## A.4. Sơ đồ triển khai, mô hình dữ liệu và trạng thái nghiệp vụ

Hình A.1 đối chiếu môi trường phát triển với hai cấu hình Docker Compose. Số container bao gồm cả hai container khởi tạo. Cấu hình hợp nhất giữ chín cơ sở dữ liệu logic trên cùng máy chủ PostgreSQL.

![Ba cấu hình triển khai Langfens](assets/fig3_16_uml_deployment.png)

**Hình A.1.** Biểu đồ triển khai UML của Aspire, Compose tách biệt 31 container và Compose hợp nhất 23 container

*Nguồn: Nhóm thực hiện tự xây dựng.*

Hình A.2 trình bày các bảng và khóa được chọn từ năm cơ sở dữ liệu. Nét đứt giữa các miền biểu thị tham chiếu logic. Mỗi dịch vụ chỉ quản lý khóa ngoại trong cơ sở dữ liệu của mình.

![Cơ sở dữ liệu tài khoản, đề, lượt làm, nói và viết](assets/fig3_4_uml_er_domain.png)

**Hình A.2.** Lược đồ ERD vật lý của năm cơ sở dữ liệu miền cốt lõi

*Nguồn: Nhóm thực hiện tự xây dựng.*

Trong attempt-db, PaperJson dùng kiểu jsonb. Trong speaking-db, SummaryJson và FeedbackJson của nhập vai cũng dùng jsonb, còn PronunciationAnalysis.ResultJson dùng text. Trong writing-db, 12 cột có hậu tố Json dùng text. Danh sách ModelAnswers được ánh xạ riêng sang jsonb. Bảy cột của bảng đánh giá gồm ComparativeAnalysisJson, GrammarErrorsJson, GrammarRulesJson, ProvenanceJson, RagFeedbackJson, RawLlmJson và SuggestionsJson. Hai cột ChartDataSpecJson và ProvenanceJson thuộc writing_exams. Hai cột RequestJson và ResultJson thuộc writing_grading_jobs. Cột RevisionDiffJson thuộc writing_submissions.

Hình A.3 thể hiện quan hệ giữa các lớp thực hiện hai nhóm quyết định ở Mục 3.2.2. Cụm thứ nhất xác định nội dung được giao và căn cứ chấm. Cụm thứ hai quản lý quyền xử lý tác vụ và nguồn kết quả.

![Hai cụm lớp nghiệp vụ](assets/fig3_14_uml_class_domain.png)

**Hình A.3.** Biểu đồ lớp UML chọn lọc cho hai cụm miền giao đề bất biến và xử lý tác vụ bất đồng bộ

*Nguồn: Nhóm thực hiện tự xây dựng.*

Hình A.4 phân biệt trạng thái của đề với trạng thái lượt làm, đồng thời chỉ ra các nhánh hoàn tất, thất bại và thu hồi quyền xử lý ở hai loại tác vụ. Phê duyệt bản nháp chỉ lưu dấu phiên bản, chưa chuyển đề sang trạng thái phát hành.

![Vòng đời của đề, lượt làm, phân tích phát âm và chấm viết](assets/fig3_15_uml_state_machines.png)

**Hình A.4.** Biểu đồ máy trạng thái UML của bốn thực thể lõi

*Nguồn: Nhóm thực hiện tự xây dựng.*

Hình A.5 bổ sung sáu miền dữ liệu cho Hình A.2. Bốn miền học liệu và thành tích có cơ sở dữ liệu riêng. Kết quả đánh giá đầu vào liên kết với lượt làm trong attempt-db. Kịch bản, phiên và lượt nhập vai thuộc speaking-db. Cột hệ thống xmin của PostgreSQL hỗ trợ kiểm soát cập nhật đồng thời trên các bản ghi có ánh xạ phiên bản.

![Sáu miền dữ liệu mở rộng của Langfens](assets/figA_1_erd_extended_domains.png)

**Hình A.5.** Lược đồ ERD vật lý mở rộng cho sáu miền từ vựng, từ điển, khóa học, thành tích, đánh giá đầu vào và nhập vai

*Nguồn: Nhóm thực hiện tự xây dựng.*

## A.5. Hợp đồng giao tiếp qua REST, gRPC, WebSocket, SSE và MassTransit

Bảng A.4 mô tả dữ liệu trao đổi qua từng kênh giao tiếp của Langfens. Mỗi dòng nêu cách xác thực, nội dung yêu cầu và phản hồi, điều kiện thử lại và cơ chế kiểm soát phiên bản khi có thay đổi đồng thời.

**Bảng A.4.** Đặc tả hợp đồng giao tiếp cốt lõi (REST, gRPC, WebSocket, SSE và MassTransit)

| Kênh và điểm cuối | Xác thực | Lược đồ yêu cầu / phản hồi chính | Trạng thái và lỗi | Thử lại và phiên bản |
| :--- | :--- | :--- | :--- | :--- |
| POST /api/attempt/attempts:start (YARP: /api-attempts/attempt/attempts:start) và POST /api/admin/attempt/{id}/answers/{qid}/review (YARP: /api-attempts/admin/attempt/{id}/answers/{qid}/review) | JWT (biên) + X-Internal-Key (gRPC); /review đi qua tuyến chuyển tiếp /api-attempts/{**catch-all} của YARP, yêu cầu quyền attempt.review (mặc định ADMIN; hiện chưa xây dựng màn hình quản trị riêng) | Start: examId, requester_user_id → phép chiếu $\Pi(S_a)$ không đáp án, lưu PaperJson. Review: approve, note → cập nhật manualReview trong RagFeedbackJson, tính lại RawScore/ScaledScore. | thành công, không đủ quyền (PermissionDenied), không tìm thấy, xung đột. | Không tự thử lại tạo lượt; hợp đồng exam_internal.proto v1; chỉ duyệt câu đang chờ của lượt Grammar đã chấm, báo xung đột nếu duyệt lại. |
| POST /api/admin/exam/{id}/approve, PUT /api/admin/exam/update/{id} và batch-approve | JWT CONTENT_REVIEWER/ADMIN (duyệt); chỉ ADMIN (phát hành riêng và batch-approve) | Req: expectedRevisionSha256 / trạng thái PUBLISHED. Res: ApprovedRevisionSha256 kèm bản ghi editorial_audit_logs. | thành công, yêu cầu không hợp lệ, không đủ quyền, xung đột (lệch SHA-256 hoặc chưa duyệt). | Không thử lại khi xung đột; niêm phong theo SHA-256 nội dung CSDL; đề tạo thủ công (IsImported = false) hiện miễn khóa ExamRevision. |
| POST /api/writing/grade/async, GET /api/writing/jobs/{jobId}, POST /api/writing/jobs/{jobId}/cancel | JWT USER + tiêu đề/trường tùy chọn Idempotency-Key / requestId | Req: đề, bài viết, requestId. Res: jobId, status, attemptCount, result kèm envelope camelCase (RagFeedbackJson). | đã tiếp nhận, thành công, không tìm thấy, xung đột (yêu cầu hủy khi đang PROCESSING hoặc trạng thái đã đổi), dịch vụ tạm không khả dụng. | Lũy đẳng qua (UserId, RequestId) và chỉ mục duy nhất GradingJobId; giao dịch 1-TX submission/eval/job kèm khóa Version; tối đa 3 lần tính cả lần đầu. Khi mất quyền ghi, tiến trình hoàn tác giao dịch nội bộ. |
| POST /api/speaking/pronunciation → MassTransit PronunciationRequested | JWT USER + Outbox nguyên tử + X-Gateway-Internal-Secret | Req: WAV 16 kHz (≤ 25 MiB), requestId, mode. Res: đã tiếp nhận + báo cáo schema_version=2 (not_human_validated, Version, ExpiresAt). | đã tiếp nhận, thành công, xung đột requestId, yêu cầu quá lớn, dịch vụ tạm không khả dụng. | Outbox phát sau commit; lease 3 phút + nhịp tim gia hạn 1 phút theo Version; thu hồi tối đa 2 lần; chặn ghi đè theo Version. |
| WS /ws/assistant/voice và POST /api/v1/writing/grade | YARP kiểm JWT, gắn X-Authenticated-User-Id + X-Gateway-Internal-Secret | WS: khung PCM16 16 kHz, audio_end, barge_in, config(session_id: null) → reply_text + chuỗi PCM16 chia đoạn. Writing: 4 tiêu chí + evidence_ids khớp prompt sau cắt tỉa. | WS 1008, EXAM_IN_PROGRESS, EMPTY_AUDIO; thành công, chưa xác thực/không đủ quyền, yêu cầu quá lớn, giới hạn tần suất, dịch vụ tạm không khả dụng. | Từ chối trước khi gọi LLM nếu vượt ngân sách sau cắt tối đa; groq_service tắt retry SDK, khi bị giới hạn tần suất thì đọc Retry-After + jitter, khi dịch vụ tạm ngừng thì thử lại hữu hạn. |
| POST /api-generation/jobs, GET /api-generation/jobs/{id}/events (SSE), GET /api-generation/jobs/{id}/artifact | YARP giới hạn ADMIN / CONTENT_REVIEWER; trích W3C traceparent | Req: miền (reading/grammar), cấu hình, prompt. Res: đã tạo + luồng SSE + JSON đề kèm 4 cổng kiểm định và ArtifactSha256. | đã tạo, thành công, yêu cầu không hợp lệ, không đủ quyền, dịch vụ tạm không khả dụng (chế độ evidence). | Mất SSE tự quay lui truy vấn 2,5 giây; hợp đồng contractHash theo JSON Schema Draft 2020-12 [22]. |
| GET /ready, GET /api/ready, GET /api-ai/v1/kb/status, POST /api-ai/v1/kb/reingest | /ready (.NET/Node, gồm kiểm tra RabbitMQ do AddMassTransit đăng ký tại email-service) và /api/ready (ai-service) miễn xác thực nội bộ; YARP chỉ mở anonymous cho /api-ai/health; /api-ai/v1/kb/* gán generation-admin (ADMIN/CONTENT_REVIEWER) | Ready: trạng thái phụ thuộc (ai-service:/api/ready báo sẵn sàng khi qdrant == ok, báo trạng thái Redis trong JSON). KB: overall_status (SYNCED/DRIFT/OFFLINE), source_file_sha256, live_payload_digest, manifest_version_match. Mặc định force=True ở kb.py, nạp lại toàn bộ học liệu. | thành công (sẵn sàng), chưa xác thực/không đủ quyền, dịch vụ tạm không khả dụng (phụ thuộc lỗi / Qdrant ngoại tuyến). | Chỉ đọc, lũy đẳng cho /ready và /status; đồng bộ X-Correlation-Id và X-Trace-Id; khuyến nghị tách kb-admin thu hẹp về chỉ ADMIN. |

Tại biên YARP, middleware chặn trực tiếp ba tiền tố nội bộ /api-exams/internal, /api-ai/v1/assistant/insights và /api-ai/internal. Riêng tuyến nội bộ /api-auth/internal/* hiện dựa vào kiểm tra tiêu đề X-Gateway-Internal-Secret tại auth-service (YARP gỡ tiêu đề này từ ứng dụng khách bên ngoài) và được ghi nhận khuyến nghị bổ sung chặn tiền tố tại biên.

## A.6. Ma trận truy vết yêu cầu và phạm vi xác minh kiến trúc Nhóm 2

Bảng A.5 liên kết chín yêu cầu trong Bảng 3.1 (FR-01–FR-09) và bốn nhóm thuộc tính theo thứ tự ở Mục 3.1.2 (NFR-01–NFR-04) với ca sử dụng, thành phần/API và bằng chứng kiểm thử. Bảng A.6 phân loại 39 hạng mục kiến trúc Nhóm 2 theo môi trường kiểm chứng và giới hạn còn lại.

**Bảng A.5.** Ma trận truy vết yêu cầu, ca sử dụng, thành phần và phạm vi kiểm thử

| Yêu cầu | Ca sử dụng | Thành phần và API chính | Kiểm thử và phạm vi xác minh |
| :--- | :---: | :--- | :--- |
| FR-01 / NFR-01 Tài khoản, xác thực và ConsentAiMemory | UC-01a, UC-01b | auth-service (AuthService, memory-consent), ai-service (assistant_memory_service), giao diện /settings/memory-privacy | platform-security.Tests (9/9 đạt ở mốc khóa Nhóm 2: JwtTokenFactory_SignsRs256AndPublishesValidJwks, AuthService_RefreshReplayDetectedViaPrevJti_RevokesEntireUserSessionFamily; MemoryConsentDefaultsTests bổ sung sau hiệu chỉnh *opt-in*); ai-service pytest (408 đạt, 2 bỏ qua ở mốc khóa Nhóm 2; kiểm thử mặc định *opt-in* và *fail-closed* bổ sung sau hiệu chỉnh); giao diện Vitest (423/423: xóa sạch roleplayOutbox khi đăng xuất/xóa dữ liệu). Luồng gửi OTP SMTP, Google OAuth và khôi phục mật khẩu chưa chạy kiểm thử tích hợp với dịch vụ ngoài. |
| FR-02 / NFR-01, 03 Hội thoại đa lượt, Roleplay và TTS | UC-03 | YARP Gateway, ai-service (/ws/assistant/voice, assistant_tts.py, assistant_orchestrator.py), speaking-service (RoleplayHistoryFeature) | Đo 24 lượt lịch sử qua YARP (23/24 hoàn tất, trước sửa TTS); ai-service pytest ngoại tuyến xác minh con trỏ M2 đơn điệu, TTS chia đoạn trọn câu và barge_in/session_id: null; speaking-service.Tests (RoleplayHistoryTests: kiểm chứng HMAC và bảo toàn phiên khi không thể xóa hết bộ nhớ). |
| FR-03 / NFR-02, 04 Chẩn đoán lỗi âm vị và Outbox/lease | UC-04 | speaking-service (PronunciationFeature, PronunciationConsumer), ai-service (Koel0–Conformer) | speaking-service.Tests đạt 111/113, bỏ qua 2. Trong đó 14 ca chạy trên PostgreSQL 16 dùng một lần, kiểm tra di trú, Outbox, gia hạn và thu hồi lease (OutboxScopingRegressionTests). Các ca hủy hoặc xóa kiểm tra việc ngăn ghi kết quả muộn. |
| FR-04 / NFR-03, 04 Writing bền vững, RAG và Grammar | UC-05 | writing-service (WritingGradingJobWorker, WritingService), ai-service (grade_service, groq_service, grammar_service, kb), attempt-service (GrammarShortAnswerMatcher, ReviewAnswer), giao diện WritingResultView | writing-service.Tests đạt 12/12, gồm 1 ca PostgreSQL 16 (WritingPostgresDurabilityTests) kiểm tra di trú, giao dịch đơn, hoàn tác nội bộ khi mất lease và khóa duy nhất GradingJobId. Bộ thử mô phỏng IPublishEndpoint nên chưa xác minh bảng OutboxMessage. Kiểm tra tiếp tục tác vụ ở WritingResultView và so khớp câu mở ở GrammarShortAnswerD04Tests. |
| FR-05, FR-06 / NFR-02, 04 Sinh đề, bốn cổng và ExamRevision | UC-07, UC-08a, UC-08b | generation-harness (/jobs, /jobs/{id}/events, /jobs/{id}/artifact), exam-service (import-draft, approve, update, batch-approve) | generation-harness đạt 3.861 ca trong tổ hợp QA-01. Đợt khóa Nhóm 2 ghi riêng 3.544 ca lõi và 20/20 ca máy chủ đạt. QA-01 đạt 91/91: 58 phép kiểm trên đề lưu sẵn (37 Reading, 21 Grammar) và 33 phép kiểm về nhập vai, kho học liệu và gián đoạn Qdrant. EditorialReviewRegressionTests và GeneratedDraftLifecycleTests kiểm tra ApprovedRevisionSha256 và chặn phát hành khi thay đổi bản đã duyệt. |
| FR-07, FR-08 / NFR-01, 02 Giao đề PaperJson, chấm bài và chống tham chiếu đối tượng trực tiếp không an toàn (IDOR) | UC-02, UC-06 | exam-service (gRPC), attempt-service (PaperJson, GrpcSnapshotSanitizer), vocabulary-service, course-service, gamification-service | attempt-service.Tests đạt 388/388, gồm SnapshotSanitizerTests, InternalExamSecurityTests và AttemptSnapshotPrivacyTests. Bộ platform-security.Tests đạt 9/9 ở đợt khóa Nhóm 2. |
| FR-09 / NFR-02, 03 Placement và theo dõi tiến trình | UC-02, UC-06 | attempt-service (PlacementWorkflow, placement_result, study_goals), gamification-service | attempt-service.Tests (P0AndMuc2RegressionTests, WaveARegressionTests, CleanupRegressionTests: cập nhật điểm Writing/Speaking đến muộn bằng khóa lạc quan xmin, dự phòng quá hạn 120 giây PlacementWorkflow_TimeoutFallback_*, ánh xạ nội bộ từ điểm IELTS sang các mức tham chiếu CEFR [43], chưa được chuẩn hóa độc lập). |
| NFR-03 (Vận hành) Dấu vết và trạng thái sẵn sàng | Toàn hệ thống | Shared.ServiceDefaults (MassTransit OTel, /ready), YARP, ai-service (/api/ready), generation-harness (/ready) | api-gateway.Tests đạt 11/11, gồm cây 6 span OTel trên MassTransit InMemory. Kiểm tra chuyển tiếp tiêu đề Python/Node và trạng thái sẵn sàng khi mất phụ thuộc. |

**Bảng A.6.** Phân loại 39 hạng mục kiến trúc Nhóm 2 theo phạm vi thực thi và mức bằng chứng

| Phạm vi xác minh | Mã hạng mục | Bằng chứng và giới hạn xác minh |
| :--- | :--- | :--- |
| Hồ sơ thiết kế, kiểm tra dữ liệu và tích hợp (30/39) | A01–A09, B01–B02, B04, C01–C07, D01, D04–D10, E01–E03 | Hồ sơ phân tích và quyết định kiến trúc, phân quyền, di trú, bảo vệ phiên bản, quy trình chấm viết và nói, đồng bộ kho học liệu. Phạm vi PostgreSQL 16 giới hạn ở 14 ca dịch vụ nói và 1 ca dịch vụ viết tại Bảng A.5. Kết quả biên dịch và cảnh báo phụ thuộc được phân tích ở Mục 5.5.3. |
| Đã sửa và xác minh trong phạm vi cô lập / ngoại tuyến (8/39) | B03, B05–B09 và D02–D03 | Dấu vết OTel, điều kiện sẵn sàng, xử lý lỗi và giới hạn tài nguyên được kiểm tra trong từng môi trường riêng. Kiểm thử ngoại tuyến việc chia đoạn TTS không thay thế phép đo trực tuyến 24 lượt tại Mục 5.5.1. |
| Giới hạn kiến trúc được chấp nhận có chủ đích (1/39 + ghi chú D10) | C08 (và giới hạn hoàn tác D10) | C08: giữ tệp WAV phát âm Read-Aloud độc lập trên đĩa cục bộ (PronunciationAudioStore, quyền 0700, TTL 24 giờ, kiểm SHA-256) theo mô hình đơn nút (không chuyển MinIO/S3, không tuyên bố mở rộng ngang nhiều nút). D10: hoàn tác làm mới đa bộ sưu tập Qdrant bảo đảm ở mức nỗ lực tối đa (*best-effort*), không phải giao dịch ACID phân tán nhiều bộ sưu tập. |

## A.7. Thuật ngữ nghiệp vụ và định danh trong mã nguồn

Bảng A.7 liên kết các quyết định trong Chương 3–5 với định danh trong mã nguồn. Mã trạng thái ở cột cuối chỉ áp dụng cho thao tác tương ứng.

**Bảng A.7.** Ánh xạ thuật ngữ nghiệp vụ của Chương 3–5 sang định danh triển khai

| Mục và thuật ngữ | Định danh triển khai | Điều kiện đối chiếu |
| :--- | :--- | :--- |
| 3.2.2. Xác thực biên | X-Authenticated-User-Id, X-Gateway-Internal-Secret, GATEWAY_INTERNAL_AUTH_SECRET | Trong deploy/compose.local.yaml, auth-service có giá trị dự phòng, speaking-service yêu cầu khai báo. |
| 3.2.2. Quyền giao đề riêng | PrivateExamAccess.CanDeliver, OwnerUserId, requester_user_id | Sai chủ sở hữu ở luồng người học dẫn đến PermissionDenied qua gRPC hoặc không đủ quyền. |
| 3.2.2. Bản chụp và phép lọc | Attempt.PaperJson, GrpcSnapshotSanitizer.Sanitize | POST /api/attempt/attempts:start lưu bản đầy đủ. Bản giao giữ mã ô, bỏ đáp án và mẫu đối sánh. |
| 3.2.2. Hàng đợi chấm viết | WritingGradingJobWorker, WritingGradingJob.Version, LeaseUntilUtc, Channel kiểu Guid | Kênh trong bộ nhớ chỉ đánh thức tiến trình. WritingService hoàn tác khi cập nhật không khớp phiên bản. Xung đột phiên bản nội bộ làm tiến trình dừng nhận kết quả. |
| 3.3.1. Thoại theo lượt | /ws/assistant/voice, energy_vad, audio_end, faster-whisper:base, Groq, espeak-ng | barge_in xóa đệm. session_id: null mở phiên mới. pcm16_fallback là âm báo. |
| 3.3.1. Đồng ý tường minh và xóa bộ nhớ | UserProfile.ConsentAiMemory, LearnerMemoryFact, DELETE /api/v1/assistant/memory | Mặc định false. Khi xóa lỗi từng phần, hệ thống thông báo dịch vụ tạm không khả dụng để người học thử lại. |
| 3.3.1. Xác nhận hành động và nguồn điểm | claim_pending_action, Redis SET NX EX, RoleplayHistoryFeature.VerifyTurnProvenance | score_provenance_sig gắn với người dùng, phiên, lượt và các chỉ số. AwardsXp và CountsTowardOfficialIeltsBand đều bằng false. |
| 4.1.3. Điều kiện tiếp nhận kết quả | PronunciationConsumer, ExecuteUpdateAsync, Id, Version, Status, ExpiresAt | Kiểm tra Deadline ở ứng dụng. Khi ghi, yêu cầu processing, đúng mã và phiên bản, còn hạn lưu. |
| 4.1.2. Cấu hình phát âm | PRONUNCIATION_ENGINE mặc định là p2b_prod_conformer | Bảng 4.1 mô tả Koel0–Conformer. Cấu hình p2b_e2e_u16 chỉ dùng cho nghiên cứu. Các đối chứng của Bảng 4.3 được định danh tại Mục B.1. |
| 5.1.2. Giới hạn sửa cục bộ | apply_rfc6902_patch, HARD_MAX_REPAIRS, roundsUsed (.repair-budget.json) | Tối đa hai lần vá RFC 6902 thành công trên hồ sơ có đăng ký (ghi tại roundsUsed trong repair-budget.ts). Phân biệt với repairRoundsUsed trong run-rq2-benchmark.mjs (bằng số phiên bản trung gian trừ một, bao gồm cả bước lắp ghép). |
| 5.1.2. Ba mã toàn vẹn | contractHash, ArtifactSha256, ApprovedRevisionSha256 | ExamRevision đối chiếu phiên bản. Khi duyệt, thiếu expectedRevisionSha256 khiến yêu cầu không hợp lệ; lệch mã gây xung đột. |
| 3.3.2. Làm mới học liệu | kb_reingest(force=True), run_ingestion, _rollback_collections | POST /api-ai/v1/kb/reingest nạp lại toàn bộ. Nếu lỗi, ghi chi tiết hoàn tác vào nhật ký và báo dịch vụ tạm không khả dụng. |
| 3.3.2. Chấm hai tầng | openai/gpt-oss-120b ước lượng, openai/gpt-oss-20b chấm chi tiết theo cấu hình mặc định | writing_prompt_token_budget=7600, writing_grade_max_tokens=2200. Khi bị giới hạn tần suất, xét Retry-After; nếu yêu cầu quá lớn thì thu gọn một lần; khi máy chủ lỗi thì chờ tăng dần với số lần thử hữu hạn. |
| 3.3.2 và 3.3.3. Giải thích và rà soát Grammar | min_grammar_rag_score, GrammarShortAnswerMatcher, RagFeedbackJson, ReviewAnswer | Ngưỡng 0,43 dành cho truy xuất. pending_review thuộc luồng chấm câu trả lời, tách khỏi giải thích. |
| 3.3.3. Lịch ôn và thưởng điểm | Sm2Scheduler.Apply, CardReviewedEvent, XpTransactions | Chỉ mục duy nhất (UserId, Source, SourceId) ngăn cộng điểm lặp. |

Các cổng kiểm định ở Mục 5.1.1 dùng bốn nhãn trạng thái: PASS (đạt), FAIL (vi phạm), SKIPPED (bỏ qua do cổng tiên quyết chưa đạt) và UNVERIFIED (chưa đủ bằng chứng xác minh).

Trong cấu hình ở Mục 3.3, M2 lưu bản tóm tắt phiên trên Redis trong 4 giờ. Mô hình nhỏ trên Groq tóm tắt phần hội thoại trước đó trong tối đa 120 từ. Phương án dự phòng trích tối đa 1.100 ký tự, gồm 70% nội dung mới và 30% bản tóm tắt cũ. Hệ thống bảo vệ yêu cầu xác nhận bằng HMAC-SHA-256 dùng một lần, có hiệu lực 600 giây. Ngân sách 7.600 token khi chấm Writing gồm tối đa 2.200 token đầu ra và 120 token dự phòng hệ thống. Giao diện Next.js 16 phân nhóm 63 tuyến ngoài trang giới thiệu (46 tuyến người học và 17 tuyến quản trị, Bảng A.2).

---

# PHỤ LỤC B. ĐỊNH DANH PHIÊN BẢN, TÍNH TÁI LẬP VÀ KHÓA TOÀN VẸN THỰC NGHIỆM

## B.1. Phiên bản mã nguồn và mô hình

Bảng B.1 phân biệt phiên bản mã nguồn và mô hình dùng khi sinh dữ liệu, chấm lại và kiểm thử tích hợp.

**Bảng B.1.** Định danh phiên bản mã nguồn, mô hình và phạm vi sử dụng

| Đối tượng và phạm vi | Định danh phiên bản và mã băm cây nếu có | Trạng thái hoặc giới hạn |
| :--- | :--- | :--- |
| Máy chủ, mốc mã nguồn khi sinh đề đợt 2 | 2ba12e5488ec81dfbee97cf74fdf31dd9609eb48 | Có thay đổi chưa ghi nhận phiên bản tại thời điểm thực thi; khớp 3/23 tệp của bản kê thực thi. |
| Máy chủ, đợt đánh giá AI ngày 21/12/2026 | 162a96cbfb17a28b469d7709efc616a3a0aab390 | Truy xuất, Writing và Grammar. Bốn tệp kết quả lưu trong gói ngoài Git tại Bảng B.2. |
| Máy chủ, tái chấm RQ2 | c1fca73f3e6790cdc0d2eaea6a08c9dfbd0eb4cb | Khớp 17/23 tệp thực thi đợt 2, gồm hai bộ chấm miền. |
| Máy chủ, hiệu chỉnh truy xuất Grammar ngoài phạm vi và hiệu chỉnh nhận diện thiết bị thực thi CTC-GOP | 7441a72573acbbb51d787c6fc0967e54f20aea1c | Mốc kiểm tra riêng truy xuất Grammar. Đối chứng Koel gốc trên toàn bộ tập chuẩn có biên nhận riêng ở Bảng B.2. |
| Máy chủ, phiên bản hợp nhất cục bộ + tập thay đổi Nhóm 2 | c777c2775f85076d161f6d78bc817d76d57eb333 + tree-sha256: 077d9759d50ae2d5ba5ff4c4ff8433e4008cbb7ce48c80f533f9bfd6928cc955 | Hồ sơ ghi 75 tệp đã băm. Thiếu bản kê từng tệp và quy tắc chuẩn hóa để dựng lại mã băm cây lịch sử. Bảng B.2 ghi riêng mã băm nhật ký kiểm thử. |
| Giao diện, mốc đối chiếu + tập thay đổi Nhóm 2 | 5de3793182a391c3e4344b401a22288dd9821126 + tree-sha256: 416437f2ae9c3f030a877675b9f856fd32f9b85faeeffc9a2f71343f5dffa6a2 | Mốc lịch sử ghi nhận 14 tệp sửa/bổ sung Nhóm 2 (0 lỗi TypeScript, 423/423 Vitest), nhưng thiếu công thức chuẩn hóa và bản kê từng tệp; không phải bằng chứng đã đo micro trên trình duyệt. |
| Kho trọng số mô hình âm học Koel0–Conformer, mốc trọng số gốc | 3763ecfae34e38ec8b84ac23f91f14f919882f8d | Mốc đối chiếu các tệp trọng số. |
| Cùng kho trọng số mô hình âm học, cập nhật tài liệu và bản kê | 33f3dde3122a3b3c3941e25db0367d7931a2ad54 | Cả 10 tệp trọng số (.pt) không đổi; không phải một lần huấn luyện mới. |

Ở đợt 2, bản kê mã thực thi ghi nhận 23 tệp dùng để sinh đề. Tại thời điểm chạy, một phần mã nằm trong thư mục làm việc và chưa được ghi nhận thành phiên bản cố định, nên mốc khi sinh chỉ khớp 3/23 tệp và mốc tái chấm khớp 17/23 tệp. Trong đó, 6 tệp khác biệt liên quan đến chạy thử nghiệm, tự rà soát, chấm cổng, phân tích kết quả và thành phần Grammar. Chưa thể tái tạo đầy đủ đợt 2 từ một phiên bản mã nguồn duy nhất. Việc chấm lại 180 đầu ra đã lưu chỉ xác minh kết quả kiểm định trên các tệp đó.

Đối với RQ1, đối chứng ban đầu dùng KoelLabs/xlsr-english-01 mà không huấn luyện thêm bộ phân loại MDD. Tệp koel_raw_baseline_20261227.json lưu hai nhánh koel_ctc_levenshtein (Bảng 4.3 và Bảng 4.5) và koel_ctc_gop (Bảng 4.6), mỗi nhánh chạy trên cùng 2.446 câu chuẩn. Trong BENCH21_SUMMARY.json, bốn cấu hình 18K ở Bảng 4.3 lần lượt là P2B_Prod_SingleKoel0_BiGRU_d384_18K, P2B_Prod_SingleKoel0_Inter_d320_18K, P2B_Prod_SingleKoel0_Conf_d384_18K và P2B_E2E_Koel0_U16_Single_18K. Cả hai tệp có cùng eval_gold_sha256 là f496efbb7736a6ed3bbd4f6918cd18cf205505a01f9717f04ed7c121e53ed22a. Cơ cấu dữ liệu ở Bảng 4.1 lấy từ REPORT_VI.md và mục training_data trong BUNDLE_CARD.json của gói p2b_koel0_18k_v2. Hai tệp này không đặc tả tín hiệu giám sát cho 12.818 đoạn không nhãn. Dung lượng và số hạt giống tra theo checkpoints trong p2b_koel0_18k_v2/BUNDLE_CARD.json.

Cơ chế phân quyền đề riêng tư kiểm tra OwnerUserId qua gRPC, HTTP nội bộ và khuyến nghị. Với bộ nhớ người học, ConsentAiMemory ở bản chụp Nhóm 2 thực thi *opt-out* (các số đếm 9/9 của platform-security.Tests và 408 đạt của ai-service pytest trong Bảng 5.9 và Bảng A.5 thuộc mốc khóa này); hiệu chỉnh sau rà soát chuyển sang chỉ cho phép đọc/ghi dữ kiện M3 khi có đồng ý tường minh (*opt-in*) và bổ sung riêng bộ kiểm thử mặc định *opt-in* kèm cơ chế khóa khi không xác minh được.

Giao thức WebSocket đặt lại phiên bằng session_id: null. Trong đợt đo 24 lượt thoại, espeak-ng giới hạn lời đáp ở 600 ký tự sau khi làm sạch. Sau đợt hoàn thiện Nhóm 2 (D03), tầng TTS chia đoạn theo ranh giới câu (≤ 280 ký tự/đoạn, trần 2.000 ký tự) và giữ dự phòng sóng sin 220 Hz. Nhãn nguồn bằng chứng âm học trên sự kiện không định danh riêng bộ suy luận đã chạy. Cấu hình mặc định được ghi ở Bảng A.7.

## B.2. Khóa SHA-256 của dữ liệu và hiện vật thực nghiệm

Bảng B.2 ghi mã băm SHA-256 của 41 hiện vật. Các tệp trong gói KLTN-Dataset dùng đường dẫn rút gọn như mô tả ở Mục B.3. Khi đối chiếu, cần tính mã băm trên nội dung tệp gốc trước khi đổi định dạng hoặc xử lý lại.

**Bảng B.2.** Khóa SHA-256 kiểm tra toàn vẹn đầu vào, đầu ra, bản kê và dữ liệu dẫn xuất

| Hiện vật thực nghiệm | Tên tệp / Nhóm lưu trữ | SHA-256 |
| :--- | :--- | :--- |
| RQ1 · Bộ trích đặc trưng âm học Koel0 dùng chung | KoelLabs/xlsr-english-01, tệp koel/model.safetensors trong gói cục bộ *(ngoài Git)* | b657c0cfec7f8eea35ed025d1ad7b3375e7f44ad748499371b7d0ae83ec8463c |
| RQ1 · Bộ phân loại âm vị Conformer FP32 (cấu hình mặc định) | services/ai-service/models/koel0-18k-v2/checkpoints/prod_heads/langfens-mdd-koel0-head-conformer-d384-18k-fp32.pt *(trọng số cục bộ ngoài Git)* | 309fb048416c3d3def94d574b0189408d19ebb62ee36e63cbc9f9dd94dbb4c35 |
| RQ1 · Benchmark số 21, nguồn của bốn cấu hình 18K ở Bảng 4.3 | research/pronunciation-rq1/evidence/p2b_koel0_18k_v2/BENCH21_SUMMARY.json *(kho Git)* | f754f9562b001e0b3723e89f4c019d8b11bd905ce97202d43edac09ea23963ba |
| RQ1 · Koel gốc, CTC–Levenshtein và CTC-GOP trên 2.446 câu chuẩn; KTC 95% ghép cặp ở Bảng 4.4 (Mục 4.3.1) | research/pronunciation-rq1/evidence/koel_raw_baseline_20261227.json | 0bc99c52d0a3bbd6c1f97ce25e3f7162714529f75cbfdb2857e59b308fafccae |
| RQ1 · Kết quả chạy lại từ WAV trên các kho tiếng nói | data/bench_p2b_full_datasets/benchmark_results.json *(kho Git và KLTN-Dataset/03_RQ1_.../)* | 2174963c7055c09fce7345189130a420d53d0c4e8c846afaea6104d4f2f3d14a |
| RQ1 · Bảng đối soát 93 bản ghi có điểm phát âm sau rà soát ngữ nghĩa | KLTN-Dataset/02_RQ1_.../pron93_recovery_audit/pron93_recovered_audit.csv *(ngoài Git)* | 2f82db18e1304b9199827586d3ce740415f57f92db8dca04b9278a23559a6b49 |
| RQ1 · Kết quả tái phân tích thống kê trên 93 bản ghi (71 liên tục, 22 xen kẽ) | KLTN-Dataset/02_RQ1_.../pron93_recovery_audit/rq1_pron93_full_reanalysis.json *(ngoài Git)* | 3dcaf67776165e4b32ff248fb6182efd955822a11875a5308f05884d2d374c9f |
| RQ2 · Bản kê mã thực thi đợt 2 (23 tệp) | services/generation-harness/benchmarks/runs/rq2-main-gpt-6-luna-syntax-repair-20261119T072439Z-EKop/implementation.sha256 *(thư mục thực nghiệm)* | 203db414a89e5f76e170b9db16ea444c0ba6315afd9560e3cd342b955a0d334d |
| RQ2 · Bản kê toàn vẹn bộ dữ liệu đầu vào | services/generation-harness/.generation/manifests/datasets-manifest.v1.json *(kho Git)* | ee100056f1143e778eb532936488a2c22772d359dfdeb7c04bdfdd01b0a86b2f |
| RQ2 · Tập yêu cầu sinh đề Reading (30 yêu cầu) | services/generation-harness/.generation/reading/requests/reading-blueprints.v1.json *(kho Git)* | 0dd3340e24fa5ccc84db93953f5af91d91cfa60e61c463d17aaa21c4c966afa9 |
| RQ2 · Lược đồ loại câu Reading | services/generation-harness/.generation/contracts/question-types.v1.schema.json *(kho Git)* | 6345070a86b3271bc2ae348a0afcb33c928b42a1b55346809cb566a21c6478c5 |
| RQ2 · Tập yêu cầu sinh đề Grammar (30 yêu cầu) | services/generation-harness/.generation/grammar/requests/grammar-blueprints.v1.json *(kho Git)* | 95e0119c232898d075810fd3cafe14ab50835ede2458ed8c1f02daa081b74def |
| RQ2 · Lược đồ loại câu Grammar | services/generation-harness/.generation/grammar/contracts/grammar-types.v1.schema.json *(kho Git)* | f91971ca707b3efd06a286f2d4c67c669e24ffd1dc35118769ab1b29d0fc825b |
| RQ2 · Bộ kiểm thử hồi quy bộ kiểm định (120 mẫu) | services/generation-harness/.generation/verifier/test/fixtures/verifier-corpus-120.v1.json *(kho Git)* | b4f95c87ef52fc09e547b0a9cdbed9a9457ae60cadd8811881f60baf5d563e16 |
| RQ2 · Kết quả ghép cặp cấu hình A/B/C, đợt 1 | services/generation-harness/benchmarks/runs/rq2-all-main-live-lO1pTFax/paired-results.json *(thư mục thực nghiệm)* | 1d04b8867d6be4d41e64df0acc44a7418e29baad2e6fdd861d640aec2b485793 |
| RQ2 · Kết quả ghép cặp cấu hình A/B/C, đợt 2 | services/generation-harness/benchmarks/runs/rq2-main-gpt-6-luna-syntax-repair-20261119T072439Z-EKop/paired-results.json *(thư mục thực nghiệm)* | 3b2c777e2c2fe31b9e8a4a8d32245eb89560bad12f28863038ae19231601f04d |
| RQ2 · Đợt 1 sau loại trùng theo mã phản hồi | services/generation-harness/benchmarks/RQ2_MAIN_LIVE_REPORT.md | 5665db6ddfed1b840a1278869d760490bffa8a099dccbf85592d586fd47bfb07 |
| RQ2 · Danh mục giá mô hình sinh | services/generation-harness/packages/ai/src/providers/data/openai-codex.json | 533e0ddd7d212fa8433b974b19613301b093f171541e4f4e1fea1962e68928ad |
| Đánh giá AI (21/12/2026) · Kết quả đánh giá chấm Writing (20 bài Task 2) | KLTN-Dataset/05_AI_RAG_.../live_campaign_20261221/writing_eval_results.json *(ngoài Git)* | 0e9663f11b4a055665c4071f454353dc27942b09f3b9b41d0ae5247f447213f3 |
| Đánh giá AI (21/12/2026) · Chấm Writing đủ 35 bài, nguồn của Bảng 5.8 | live_campaign_20261221/writing_all_35/writing_eval_results.json *(ngoài Git)* | ed5619594beffa89b3dc9808e01253d24feaca56991b619605d93a982dda8921 |
| Đánh giá AI (21/12/2026) · 20/20 ca đối kháng ngoại tuyến của trợ lý | live_campaign_20261221/redteam_pinned.log *(ngoài Git)* | 45ad30af57f255b5337d008604e6282a731e5b350b05aafb0d034cccaff28754 |
| Đánh giá AI (21/12/2026) · Vết thử lại chấm Writing (yêu cầu quá lớn hoặc dịch vụ tạm không khả dụng) | KLTN-Dataset/05_AI_RAG_.../live_campaign_20261221/writing_retry_trace.json *(ngoài Git)* | c2de6e7aa055dffbed34021368876bd0260b0e57ab4720781b6bfc85bc0097c8 |
| Đánh giá AI (21/12/2026) · Kết quả đánh giá truy xuất RAG (20 truy vấn + 8 OOS) | KLTN-Dataset/05_AI_RAG_.../live_campaign_20261221/rag_eval_results.json *(ngoài Git)* | 3e14952a38a5db1a563e100c0bc0cffc07973112d25506b4de54b4278fc1042d |
| Đánh giá AI (21/12/2026) · Kết quả đánh giá Grammar (36 văn bản nội bộ) | KLTN-Dataset/05_AI_RAG_.../live_campaign_20261221/grammar_eval_results.json *(ngoài Git)* | 23f85627de19d84ab7eca83494b047aa193973f1dae5ef0722a31bb11ddf4946 |
| Truy xuất tri thức · Kết quả kiểm thử hồi quy từ chối ngoài phạm vi Grammar | KLTN-Dataset/05_AI_RAG_.../live_campaign_20261221/raw_logs_table410/grammar_oos_fix_live.json *(ngoài Git)* | c04edcdd29da6436f2eb66bfaed8c8195a8f3f8c06a65c49d4066a0ef75447c2 |
| GEE · 27 giải thích, chưa có người chấm độc lập | research/eval-reports/grammar_gee_review.csv | a308fffd13c9038b91103056951dcc4768d69a94fdb292b384c6826e430c13bc |
| Hội thoại WebSocket · Hồ sơ đo 24 lượt qua cổng API YARP (.NET 10) | research/eval-reports/voice_ws_gateway_24turns_benchmark.json *(kho Git)* | 7323559d0d98e89222a37b0b78d8cc9c482c9a411a4b08369522a9300c966354 |
| QA-01 · 3.861 ca bộ sinh đề đạt | research/eval-reports/QA01_INTEGRATION_REPORT.md | 627a5707d50ebbbb5544f183700daf3b26f07843891ad8cffac0b9b9eb04f92d |
| Kiểm thử phần mềm · Nhật ký kiểm thử Generation Harness (3.544 đạt) | KLTN-Dataset/05_AI_RAG_.../live_campaign_20261221/raw_logs_table410/03_generation_harness_tests.log *(ngoài Git)* | 59a24b4a91e7649188bd891fb91858f0e247ed067ecee67c74d511bc310e228a |
| Kiến trúc Nhóm 2 · Bản ghi cây 6 span OTel và chuyển tiếp tiêu đề (B03) | research/eval-reports/group2_trace_example.json *(kho Git)* | b023c250de93217cfe0bce95004ce0ec8714c444508d15c53e7df8ba0a67be15 |
| Kiến trúc Nhóm 2 · Hồ sơ phân loại 39 hạng mục và mã băm thư mục làm việc (E02) | research/eval-reports/group2_verification_summary.json *(kho Git)* | 636df42cbab01185bf4cdd25bdeee74360d6b06d5b8963428ed4ced6ac873b18 |
| Nói · 111/113 đạt, 2 bỏ qua, 14 ca PostgreSQL 16 | research/eval-reports/group2_raw_logs/speaking_tests_pg16.log | c37cb815d3934af20de81a2e22cdfa3ff2537ec7f18f239919e02802c928b160 |
| Viết · 12/12 đạt, 1 ca PostgreSQL 16 | research/eval-reports/group2_raw_logs/writing_tests_pg16.log | 08a398f9d0840dff2f3bcc0e7d89d6c7036e08f58ebd9fa29dc3dbefc4ce469f |
| Làm bài · 388/388 đạt | research/eval-reports/group2_raw_logs/attempt_tests.log | ce61049acb5c39a7ee0c1965660db031cee19c3c945bc0b38ba968b70d7614c5 |
| Cổng biên · 11/11 đạt | research/eval-reports/group2_raw_logs/gateway_tests.log | c13e47ae193a4fcd29fde7925d8de6c11aeb1deba6afc6c30fd49ab23cb3f2be |
| Bảo mật · 9/9 đạt | research/eval-reports/group2_raw_logs/security_tests.log | ba439889ba55f7125de904b24020c8cf0adae3888fcf1b5c1f4202199819f9e3 |
| AI · 408 đạt, 2 bỏ qua | research/eval-reports/group2_raw_logs/ai_pytest.log | 45da4821c81df35374629ce0f761694c6ae3ad5083f56fb048a09f50a5ac8f76 |
| Máy chủ sinh đề · 20/20 đạt | research/eval-reports/group2_raw_logs/harness_server_test.log | 822269b6018bda6ac87284e88bcf8aeb74570dbf94ed77af0537b8b27c8dc7e6 |
| Giao diện · 423/423 đạt | research/eval-reports/group2_raw_logs/fe_tsc_vitest.log | f5111913e970c014821f508dbadb2d8973719b89fec5d8ed5cb27b57c8b1fa1d |
| Compose · 3/3 hợp lệ | research/eval-reports/group2_raw_logs/docker_compose_config.log | 17061982d61506b71af9f0f6dfefd9361a7a6ef7b75f6a07637826fbc635abee |
| Biên dịch · 0 lỗi, cảnh báo theo gói tại Mục 5.5.3 | research/eval-reports/group2_raw_logs/dotnet_build.log | bb7f92f8c5037604c1f078139d09f6f88c192da671b87f01c07e14aad0f8a715 |

## B.3. Điều kiện đối soát và giới hạn của khóa toàn vẹn

### B.3.1. Đối soát kết quả chẩn đoán lỗi âm vị và tương quan ngoài miền

Để kiểm tra chênh lệch ở bước chọn mô hình, nhóm sử dụng tệp koel_raw_baseline_20261227.json và đọc paired_bootstrap_95ci.comparisons với ba khóa Conformer_18K_vs_Koel_Raw_Lev, Conformer_18K_vs_BiGRU_18K và Conformer_18K_vs_Interleaved_18K. Các trường delta_01 và ci95_01 cho chênh lệch micro-$F_1$ và KTC 95% trong Bảng 4.4 (Mục 4.3.1). Phép bootstrap ghép cặp theo cụm người nói sử dụng 1.000 mẫu với hạt giống 42. Không lấy hiệu hai điểm đã làm tròn hoặc dùng các khoảng này cho lượt chạy lại từ WAV.

Mục 4.1.1 quy định cách xác định âm đích và khe đủ điều kiện; Mục 4.1.3 phân biệt điều kiện tiếp nhận kết quả với cách tính điểm. Để đối soát kết quả chạy lại từ WAV ở Bảng 4.5, nhóm ghép koel_ctc_levenshtein của Koel gốc với cohorts trong benchmark_results.json của Conformer 18K theo các khóa held6, epadb_test, saa27, spontaneous và spont_h6. Chia các trường điểm dạng phần trăm cho 100 rồi làm tròn đến bốn chữ số thập phân. Kiểm tra lại bằng số đếm $\mathrm{TP}, \mathrm{FP}, \mathrm{FN}$ cho từng loại lỗi và cho cả ba loại gộp. Không cộng lại spont_h6 vào spontaneous.

Phép đối chiếu trên âm đích ở Bảng 4.6 (bốn tập có nhãn lỗi) và phần phân tích riêng trên TIMIT Core sử dụng trường koel_ctc_gop trong koel_raw_baseline_20261227.json cho năm nhóm held6, epadb_test, saa27, spont_h6 và timit_core. Chia hai trường điểm $F_1$ dạng phần trăm cho 100. Với Conformer, trong benchmark_results.json, cộng các ô SS, SO, OS, OO làm số dương tính thật, CS, CO làm số dương tính giả và SC, OC làm số âm tính giả. Chữ đầu là nhãn tham chiếu. Tách riêng by_speaker, by_l1 và by_phone khi đọc Mục 4.3.5. Các nhóm âm vị chỉ tính S và O.

Với dữ liệu ngoài miền, hồ sơ xác nhận 12/12 tệp gốc khớp bản kê và 18.537/18.537 tệp giữ nguyên đường dẫn cùng nội dung. Hai tệp đối soát và tái phân tích 93 bản ghi được tạo tách biệt mà không sửa tệp gốc. Ở phép đo ASR 151 WAV, các cặp văn bản đã lưu cho phép tính lại khoảng cách, nhưng mã đánh giá cũ còn tham chiếu thuộc tính kích thước mô hình đã thay đổi.

Trong Bảng 4.8, dòng 412/487 bản có điểm nói tổng lấy từ data/mock_collector/real_full_20261218/examiner_stratified_analysis.json. Các nhóm 93, 71 và 22 bản dùng rq1_pron93_full_reanalysis.json. Bảng 4.9 chỉ đối chiếu hai tương quan phụ thuộc trên các bản ghi có đủ cả hai loại điểm. Khi gộp ba kênh có ít nhất bốn bản thi liên tục, tính lại tương quan từ pron93_recovered_audit.csv trước khi lấy trung bình theo cỡ kênh hoặc biến đổi Fisher, không dùng các hệ số đã làm tròn.

Để đối soát Bảng 4.9, đọc các cận ci95 và giá trị p_centered của hiệu tương quan, không dùng khoảng wPER_ci95 của một tương quan đơn. Để kiểm tra cách tính, có thể tham chiếu quy trình bootstrap định tâm trong scientific_stats.py của đợt phân tích trước (54 bản). Đây không phải mã chạy lại tập 93 bản. Theo quy trình này, mỗi mẫu giữ nguyên bộ ba số đo của một bản ghi và tính lại hạng, lấy trung bình hạng khi trùng. Khoảng phân vị lấy hai cận 2,5% và 97,5%. Với hiệu quan sát $d$ và hiệu lấy mẫu lại $d^*$, đếm $m$ lần $\lvert d^*-d\rvert\geq\lvert d\rvert$ ở cả hai đuôi, kể cả trường hợp bằng nhau (do đó có cả $d^*=0$). Giá trị $p$ hai phía xấp xỉ bằng $(m+1)/(10.000+1)$ nếu cả 10.000 mẫu đều hợp lệ. Tệp tổng hợp trên 93 bản ghi không lưu chuỗi chỉ số lấy mẫu hoặc mã tính cận để kiểm chứng độc lập quy ước xử lý trường hợp bằng nhau và nội suy phân vị của lần chạy này. Không suy cách tính khoảng của từng tương quan đơn từ quy trình so sánh hiệu.

### B.3.2. Đối soát kết quả sinh đề và chi phí thực nghiệm

Đối với RQ2, hai đợt có cùng 60 yêu cầu và 180 biên nhận mỗi đợt. Ở đợt 1, dùng bảng chi tiết trong RQ2_MAIN_LIVE_REPORT.md đã loại các bản ghi trùng giữa nhật ký phiên và sự kiện tác nhân con theo mã phản hồi. Không cộng lặp các khoản của C trong paired-results.json gốc. Tổng sau loại trùng là 1,93714760 USD, trong đó Grammar C dùng 3.958.854 token với chi phí 0,27417708 USD. Ở đợt 2, cộng các khoản generationStats.costUsd của 180 biên nhận cho 2,04125624 USD. Yêu cầu READ-MAIN-01 nhánh A đợt 2 minh họa cách tính ở Mục 5.2.3. Cả hai đợt đều có cacheWrite bằng 0. P50 của Reading đợt 1 ở Bảng 5.4 là trung vị của 30 thời gian từng lượt theo cấu hình, không phải trung bình các trung vị theo mức song song. Tính tổng chi phí từ số token từng loại trước khi làm tròn. Đợt 2 đối soát mức song song ở executionConcurrency trong paired-results.json và giới hạn tiến trình ở experiment-config.json.

Để kiểm tra kết quả Reading sau chuẩn hóa ở Mục 5.3.1 (Bảng 5.4), nhóm áp dụng cùng bộ chấm RQ2 lịch sử (evaluate-rq2-gates.mjs ở mốc tái chấm trong Bảng B.1; phân biệt với hồ sơ mở rộng rq2-v2) trên bản sao exam.json của cả đợt 1 và đợt 2. Tại từng nhóm câu, bỏ trường title và đổi instructionsMd thành instructionMd, giữ nguyên đoạn văn, câu hỏi và đáp án. Ba đề B đợt 2 còn bị loại là READ-MAIN-30 (lệch khóa giữa ô trống và đáp án), READ-MAIN-26 (lặp từ khi ghép câu điền) và READ-MAIN-25 (đáp án không xuất hiện nguyên văn trong đoạn văn). Với READ-MAIN-06-arm-c ở đợt 2, đối chiếu kết quả đạt trong paired-results.json với jobs/READ-MAIN-06-arm-c/exam.json: cấp đề thiếu trường complete mà ReadReading trong AdminDraftImport.cs yêu cầu có giá trị đúng.

Mục 5.3.3 đối chiếu READ-MAIN-02 trong báo cáo đợt 1 với các bản rev-0 đến rev-2 ở revisions/READ-MAIN-02-arm-c/ và các tệp đánh giá tương ứng (.eval.json). Đợt 2 có thêm rev-3. Mục 5.3.4 đếm mỗi mã lỗi tối đa một lần mỗi đề từ evaluation.flaws trong paired-results.json. Nếu tệp cuối sai cú pháp, ưu tiên trạng thái thực thi cuối. Với READ-MAIN-14-arm-c đợt 1, điểm 70 của bản trung gian không thay thế điểm 0 của đầu ra cuối. Bốn chuỗi sửa Grammar ở Mục 5.4.2 thuộc nhánh B đợt 2, các yêu cầu GRAM-MAIN-10, GRAM-MAIN-14, GRAM-MAIN-19 và GRAM-MAIN-28.

Khóa chat:gpt-6-luna trong openai-codex.json quy định đơn giá input/output/cacheRead/cacheWrite lần lượt là 0,10/0,50/0,01/0,125 USD trên một triệu token. Tại services/ai-service/app/services/groq_service.py, các cỡ large, xlarge và small tương ứng với openai/gpt-oss-20b, openai/gpt-oss-120b và llama-3.1-8b-instant theo cấu hình dùng trong báo cáo. Bảng 5.3 dùng mức quy đổi nội bộ 0,10/0,20 USD trên một triệu token đầu vào/đầu ra theo app/config.py và app/core/cost_guardrails.py. Mức tham chiếu 0,15/0,60 USD cho gpt-oss-120b trong hồ sơ ban đầu không dùng để tổng hợp chi phí. Trang https://console.groq.com/docs/models cập nhật theo thời gian, không thay thế bản chụp đơn giá tại thời điểm đo.

### B.3.3. Phạm vi kiểm chứng tích hợp và giới hạn lưu trữ

Bảng 5.8 dùng live_campaign_20261221/writing_all_35/writing_eval_results.json cho cả hai nhiệm vụ và đối chiếu riêng Task 2 với tệp 20 bài ở Bảng B.2. Bảng A.6 dùng phân nhóm hạng mục của group2_verification_summary.json. Khi phần tổng hợp khác với nhật ký gốc, Bảng A.5 và Bảng 5.9 dùng số ca trong nhật ký gốc. Tổ hợp QA-01 ghi 117 + 253 + 3.491 ca bộ sinh đề đạt. Ở đợt khóa Nhóm 2, phân biệt 3.544 ca lõi ngoại tuyến và 20 ca máy chủ. Với speaking-service.Tests và writing-service.Tests, đếm các dòng Passed có phương thức Postgres_ để xác định số ca chạy trên PostgreSQL 16. Ca Postgres_Migrations_AtomicCommit_LostLeaseRollback_AndDuplicateGradingJobIdGuard kiểm tra hoàn tác nội bộ. Khi đếm gói theo cảnh báo NuGet, dùng NU1904 cho mức nghiêm trọng và NU1903 cho mức cao. Đối với GEE, evidence_status ghi grounded ở 27 hàng, còn reviewer và các cột điểm đều trống.

Nhật ký redteam_pinned.log ghi 20 ca của scripts/e2e/test_va_redteam_and_privacy.py, mỗi nhóm 5 ca về chèn chỉ dẫn, truy cập trái quyền, từ chối khi thiếu căn cứ và quyền riêng tư. Nhật ký harness_server_test.log ghi 20 ca máy chủ sinh đề. Hai bộ khác nhau cả về đối tượng và chương trình kiểm thử.

Trong voice_ws_gateway_24turns_benchmark.json, direct_ai_without_secret_detail ghi máy chủ từ chối ngay khi bắt tay WebSocket do thiếu quyền, còn direct_ai_without_secret_rejected lại là false. Mục 5.5.1 mô tả phản hồi giao thức, không tính cờ này là một phép kiểm tự động đạt. Cần đối chiếu điều kiện gán cờ trước khi dùng nó để tổng hợp. Ở Hình 5.3, mốc kết thúc lời nói ứng với audio_end; mô hình nhận dạng là faster-whisper:base.

Các đường dẫn rút gọn 02_RQ1_..., 03_RQ1_... và 05_AI_RAG_... lần lượt chỉ nhóm dữ liệu bản chép và đối soát điểm, gói âm thanh và kết quả đối chứng, cùng hồ sơ đánh giá trực tuyến. Mã băm chỉ dùng để kiểm tra tính toàn vẹn của hiện vật. Việc sử dụng lại bản thu cần tuân theo phạm vi ở Mục 1.3.2 và Luật Bảo vệ dữ liệu cá nhân số 91/2025/QH15 [9].

---

# PHỤ LỤC C. DANH MỤC KÝ HIỆU TOÁN HỌC

| Ký hiệu | Ý nghĩa | Phạm vi sử dụng |
| :--- | :--- | :--- |
| $C(q), N_C, d$ | Tập ứng viên của truy vấn $q$, số ứng viên và một tài liệu trong tập | Mục 2.3.1 |
| $\mathcal L(d), \ell, r_\ell(d)$ | Tập danh sách đóng góp cho tài liệu, một danh sách và thứ hạng của tài liệu trong danh sách đó | Công thức (2.2) |
| $\operatorname{RRF}(d), k_{\mathrm{RRF}}$ | Điểm hợp nhất và hằng số làm mịn bằng 60 | Công thức (2.2) |
| $s_{\cos}, \tau, K$ | Độ tương đồng cosine, ngưỡng chấp nhận và số kết quả cần truy xuất | Mục 2.3.1 và Mục 3.3.2 |
| $n, i, z_i, V$ | Số yêu cầu, chỉ số yêu cầu, đầu ra tương ứng và chỉ báo đạt cả bốn cổng | Công thức (2.1) |
| $\mathcal T, \Delta_{\mathcal T}$ | Phép chuẩn hóa lược đồ và chênh lệch tỷ lệ đạt sau và trước chuẩn hóa | Công thức (2.1), Mục 5.3.1 |
| $p_S, p_O, p_I$ | Xác suất thay âm, xác suất bỏ âm và xác suất chèn đã hiệu chỉnh | Mục 2.1.2 |
| $\tau_t, \tau_g$ | Ngưỡng lỗi trên âm đích và ngưỡng chèn âm tại khe | Mục 2.1.2 và Bảng 4.1 |
| $N, E, M, G_{\mathrm{eval}}$ | Tổng số âm đích, tập âm đủ điều kiện, số âm đủ điều kiện và tập khe đủ điều kiện | Công thức (2.3) |
| $q, \mathrm{wPER}$ | Độ phủ âm đích và mật độ cảnh báo có trọng số trên mỗi âm đủ điều kiện | Công thức (2.3), Mục 4.4 |
| $\hat S, \hat O, \hat I, \bar p$ | Số cảnh báo thay, bỏ, chèn và xác suất lỗi trung bình trên các âm đủ điều kiện | Công thức (2.3), Mục 4.4 |
| $g, n_g, \rho_g$ | Kênh ghi hình, số bản ghi và tương quan thứ hạng trong kênh | Công thức (2.4) |
| $\rho, \rho_{\mathrm{in}}, \rho_z, w_g$ | Tương quan Spearman gộp, trung bình nội kênh, hệ số tổng hợp qua biến đổi Fisher và trọng số $n_g-3$ | Công thức (2.4), Mục 4.4 |
| $S_{\mathrm{pron}}, S_{\mathrm{tot}}, \Delta\rho$ | Điểm phát âm, điểm nói tổng và chênh lệch giữa hai tương quan dùng chung chỉ báo âm học | Mục 4.4.4 |
| $\mathrm{TP}, \mathrm{FP}, \mathrm{FN}$ | Số dương tính thật, dương tính giả và âm tính giả theo đơn vị đối chiếu | Công thức (4.2), Bảng 4.6 |
| $P, R, F_1, F_{1, \mathrm{micro}}$ | Độ chính xác cảnh báo, độ thu hồi, trung bình điều hòa và điểm gộp tính từ số đếm toàn tập | Bảng 2.1, Công thức (4.2) |
| $b, c$ | Số cặp chỉ cấu hình thứ nhất đạt ($b$) và chỉ cấu hình thứ hai đạt ($c$) trong kiểm định McNemar | Bảng 2.1, Mục 5.2.4 và Mục 5.3.1 |
| $\mathrm{Recall@}K, \mathrm{MRR@}5$ | Độ thu hồi trong $K$ kết quả đầu và trung bình nghịch đảo thứ hạng nguồn đúng đầu tiên trong 5 kết quả | Bảng 2.1, Mục 5.5.2 |
| $\mathrm{MAE}_A, F_{0{,}5}$ | Sai số tuyệt đối trung bình của tập bài viết đã chấm $A$ và điểm sửa ngữ pháp ưu tiên độ chính xác | Bảng 2.1, Mục 5.5.2 |
| $a, S_a, x_a$ | Lượt làm bài, bản chụp đề bất biến và câu trả lời đã nộp | Công thức (3.1) |
| $\Pi, \mathcal{G}$ | Phép lọc đáp án trước khi giao và phép chấm tất định trên bản chụp đầy đủ | Công thức (3.1) |
| $a, v, a', v'$ | Mã và phiên bản tác vụ phát âm lúc nhận việc và lúc kiểm tra cập nhật | Công thức (4.1) |
| $s', s_{\mathrm{xl}}$ | Trạng thái hiện tại và trạng thái đang xử lý | Công thức (4.1) |
| $t, t_{\mathrm{lưu}}, t_{\mathrm{hạn}}$ | Thời điểm kiểm tra, hạn lưu bản thu và hạn xử lý tác vụ | Công thức (4.1) |
