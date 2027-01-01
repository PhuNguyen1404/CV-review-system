# Testcases: Nộp và duyệt hồ sơ học bổng

_Viết TRƯỚC khi code. Mọi case phải được đồng ý trước khi bắt đầu._

Người dùng seed: `student1`, `student2` (Student), `lecturer1`, `lecturer2` (Lecturer), `dean1` (Dean), email `@example.edu`.
Bước 1 = Giảng viên duyệt (Lecturer), bước 2 = Trưởng khoa duyệt (Dean).

## Cases

### CvReview.Domain — unit (nhóm 1)
| # | Scenario | Precondition | Input / action | Expected result | Verified by |
| --- | --- | --- | --- | --- | --- |
| TC-1 | Tạo nháp | — | `Create(applicantId 1, type 1, "  Học bổng A  ", "{}", now)` | Draft, Round 0, `CurrentStepId` null, `AssigneeId` null, Title = "Học bổng A", CreatedAt = UpdatedAt = now | commands |
| TC-2 | Tiêu đề không hợp lệ | — | Title rỗng, toàn khoảng trắng, hoặc 201 ký tự | `DomainException` `invalid_input` | commands |
| TC-3 | Sửa nháp | Draft của user 1 | `UpdateDraft(1, "Mới", "{\"gpa\":3.5}", later)` | Title, FormData đổi; UpdatedAt = later | commands |
| TC-4 | Sửa khi không còn ở Draft/NeedsInfo (QT1, QT7) | hồ sơ ở Submitted / InReview; ở Approved / Rejected | `UpdateDraft` | `invalid_transition`; với Approved/Rejected: `application_closed` | commands |
| TC-5 | Người khác sửa | Draft của user 1 | `UpdateDraft(2, …)` | `not_applicant` | commands |
| TC-6 | Thêm tài liệu | Draft | `AddDocument` lần 1..10 thành công; lần 11; khi Submitted; bởi user khác | 10 tài liệu; lần 11 `too_many_documents`; Submitted `invalid_transition`; user khác `not_applicant` | commands |
| TC-7 | Xóa tài liệu | Draft có 1 tài liệu | `RemoveDocument(1, idĐúng)`; `RemoveDocument(1, 999)` | Trả về tài liệu đã xóa, còn 0; id lạ `document_not_found` | commands |
| TC-8 | Nộp (QT2) | Draft có 1 tài liệu | `Submit(1, step1, now)` | Submitted, `CurrentStepId` = step1.Id, Round 1, SubmittedAt = now | commands |
| TC-9 | Nộp khi chưa có tài liệu (QT2) | Draft, 0 tài liệu | `Submit` | `no_documents`, trạng thái vẫn Draft | commands |
| TC-10 | Nộp sai người / sai trạng thái | Draft của user 1; hồ sơ đã Submitted | `Submit(2, …)`; `Submit` lần 2 | `not_applicant`; `invalid_transition` | commands |

### CvReview.Domain — unit (nhóm 2)
| # | Scenario | Precondition | Input / action | Expected result | Verified by |
| --- | --- | --- | --- | --- | --- |
| TC-20 | Nhận xử lý | Submitted ở bước 1 | `Claim(lecturerId, Lecturer, step1, now)` | InReview, `AssigneeId` = lecturerId | commands |
| TC-21 | Nhận sai vai trò | Submitted ở bước 1 | `Claim(deanId, Dean, step1, now)` | `wrong_role` | commands |
| TC-22 | Nhận hồ sơ của chính mình (QT4) | hồ sơ của lecturer 7, Submitted bước 1 | `Claim(7, Lecturer, step1, now)` | `own_application` | commands |
| TC-23 | Nhận hồ sơ đã có người nhận (QT3) | InReview, assignee lecturer1 | `Claim(lecturer2, …)` | `invalid_transition`, assignee không đổi | commands |
| TC-24 | Duyệt, còn bước sau | InReview bước 1 | `Approve(assignee, step2, now)` | Submitted, `CurrentStepId` = step2.Id, `AssigneeId` null | commands |
| TC-25 | Duyệt bước cuối | InReview bước 2 | `Approve(assignee, null, now)` | Approved, `AssigneeId` null | commands |
| TC-26 | Người không được giao thao tác | InReview, assignee lecturer1 | `Approve`/`Reject`/`RequestInfo` bởi lecturer2 | `not_assignee` | commands |
| TC-27 | Từ chối | InReview | `Reject(assignee, "  Thiếu bảng điểm  ", now)` | Rejected, `AssigneeId` null | commands |
| TC-28 | Lý do bắt buộc (QT5) | InReview | `Reject`/`RequestInfo` với null, "", "   "; với 2001 ký tự | `reason_required`; 2001 ký tự `invalid_input`; trạng thái không đổi | commands |
| TC-29 | Yêu cầu bổ sung | InReview bước 2 | `RequestInfo(assignee, "Bổ sung CV", now)` | NeedsInfo, `CurrentStepId` vẫn = step2.Id, `AssigneeId` null | commands |
| TC-30 | Sửa khi NeedsInfo (QT1) | NeedsInfo | `UpdateDraft`, `AddDocument`, `RemoveDocument` bởi người nộp | Thành công | commands |
| TC-31 | Nộp lại về đúng bước (QT6) | NeedsInfo ở bước 2, Round 1 | `Resubmit(applicant, now)` | Submitted, `CurrentStepId` = step2.Id, Round 2 | commands |
| TC-32 | Nộp lại sai | NeedsInfo | không còn tài liệu; bởi người khác | `no_documents`; `not_applicant` | commands |
| TC-33 | Hồ sơ đã chốt (QT7) | Approved; Rejected | mọi method thay đổi | `application_closed` | commands |
| TC-34 | Chuyển đổi ngoài bảng | mỗi cặp (trạng thái, hành động) không có trong bảng | gọi method | `invalid_transition` (Approved/Rejected: `application_closed`) | commands |

### CvReview.Api — integration, PostgreSQL thật (nhóm 1)
| # | Scenario | Precondition | Input / action | Expected result | Verified by |
| --- | --- | --- | --- | --- | --- |
| TC-40 | Đăng nhập đúng | seed | `POST /api/auth/login` student1 / mật khẩu đúng | 200 `accessToken`, `expiresAt` ≈ now + 60 phút | commands |
| TC-41 | Đăng nhập sai | seed | sai mật khẩu; email không tồn tại | cả hai 401 `invalid_credentials`, body giống hệt nhau (trừ `traceId`) | commands |
| TC-42 | Rate limit đăng nhập | giới hạn 3/phút | 4 lần login liên tiếp | lần 4: 429 `rate_limited`, có header `Retry-After` | commands |
| TC-43 | Không có / token sai | — | `GET /api/auth/me` không token; token chữ ký sai; token hết hạn | 401 ProblemDetails `unauthorized`; có token đúng → 200 `{id, fullName, role}` | commands |
| TC-44 | Cấu hình JWT sai | — | `Jwt:SigningKey` thiếu hoặc < 32 byte | app không khởi động; lỗi nêu `Jwt:SigningKey` | commands |
| TC-45 | Thiếu chuỗi kết nối | — | `ConnectionStrings:Default` rỗng | app không khởi động; lỗi nêu `ConnectionStrings:Default` | commands |
| TC-46 | Migration + seed | DB trống | migrate + seeder | có `SCHOLARSHIP`, 2 bước (1 Lecturer, 2 Dean), 5 user; seeder chạy lần 2 không nhân đôi | commands |
| TC-47 | Audit chỉ thêm | có 1 audit log | sửa hoặc xóa qua `AppDbContext` rồi `SaveChangesAsync` | `InvalidOperationException`, DB không đổi | commands |
| TC-48 | Lỗi không lường trước | — | exception bất kỳ trong handler; `DomainException` từng mã | 500 `internal_error`, không có stack trace trong body; mỗi mã domain → đúng status ở § HTTP contract | commands |
| TC-49 | Lưu file cục bộ | thư mục tạm | Save/Open/Delete; tên chứa `..`, `/`, `\`, không khớp mẫu GUID | round-trip đúng; tên xấu → `ArgumentException`; Open file không có → null | commands |
| TC-50 | Tạo nháp | student1 | `POST /api/applications` `{typeCode:"SCHOLARSHIP", title, formData:{...}}` | 201, `Location` `/api/applications/{id}`, status Draft, rowVersion > 0; audit `created` (null → Draft) | commands |
| TC-51 | Dữ liệu tạo sai | student1 | title rỗng; `formData` là mảng/chuỗi; formData > 64 KB; typeCode lạ | 422 `invalid_input`; 422 `invalid_input`; 422 `invalid_input`; 422 `unknown_application_type` | commands |
| TC-52 | Sửa có rowVersion | Draft của student1 | `PUT` với rowVersion đang có; rồi `PUT` lại với rowVersion cũ | 200 với rowVersion mới ≠ cũ; lần hai 409 `concurrency_conflict` | commands |
| TC-53 | Quyền theo dữ liệu — hồ sơ | Draft của student1 | student2 `GET` và `PUT` `/api/applications/{id}` | 404 `not_found` | commands |
| TC-54 | Người duyệt không thấy nháp | Draft của student1 | lecturer1 `GET` | 404 `not_found` | commands |
| TC-55 | Hồ sơ của tôi | student1 có 3 hồ sơ, student2 có 1 | `GET /api/me/applications`, `?status=Draft`, `?pageSize=2&page=2`, `?pageSize=0`, `?pageSize=101`, `?status=Foo`, `?status=1` | chỉ của student1; lọc đúng; trang 2 có 1 dòng, total 3; các tham số sai → 400 `validation_failed` | commands |
| TC-59 | File mất trên đĩa | tài liệu có trong DB, file bị xóa | tải xuống | 404 `file_missing`, có log lỗi kèm documentId | commands |
| TC-60 | Tải lên PDF | Draft của student1 | multipart `file` = `TestFiles.Pdf`, tên `bang diem.pdf` | 201 `{id, fileName:"bang diem.pdf", contentType:"application/pdf", sizeBytes}`; file trên đĩa tên GUID `.pdf`, khác tên gốc | commands |
| TC-61 | Tải lên sai | Draft | `.exe`; `.pdf` nhưng nội dung `MZ`; file 0 byte / không có file; file > `Storage:MaxFileBytes` | 422 `unsupported_file_type`; 422 `unsupported_file_type`; 422 `empty_file`; 413 `file_too_large`; không có file nào trên đĩa | commands |
| TC-62 | Quá 10 tài liệu | Draft có 10 tài liệu | tải lên lần 11 | 422 `too_many_documents`, không có file mới trên đĩa | commands |
| TC-63 | Quyền theo dữ liệu — tài liệu | tài liệu của student1 | student2 tải lên / tải xuống / xóa | 404 `not_found` | commands |
| TC-64 | Tải xuống | tài liệu của student1 | student1 `GET …/content` | 200, bytes giống hệt, `Content-Disposition: attachment; filename=…`, `X-Content-Type-Options: nosniff` | commands |
| TC-65 | Xóa tài liệu | Draft có 1 tài liệu; hồ sơ đã nộp | `DELETE` | 204, file biến mất khỏi đĩa; hồ sơ đã nộp → 409 `invalid_transition` | commands |
| TC-66 | Nộp hồ sơ (QT2) | Draft 0 tài liệu; Draft 1 tài liệu | `POST …/submit {rowVersion}` | 422 `no_documents`; 200 Submitted, `currentStepOrder` 1, round 1; audit `submitted` Draft → Submitted; sau đó lecturer1 `GET /api/applications/{id}` → 200 | commands |
| TC-67 | Bấm nộp hai lần | Draft 1 tài liệu | hai lần `submit` cùng rowVersion | lần 1: 200; lần 2: 409 (`invalid_transition`); hồ sơ chỉ có đúng một audit `submitted` | commands |
| TC-68 | DB lỗi sau khi ghi file | interceptor làm `SaveChanges` ném lỗi | tải lên PDF | 500 `internal_error`; không còn file nào trong thư mục lưu | commands |

### CvReview.Api — integration (nhóm 2)
| # | Scenario | Precondition | Input / action | Expected result | Verified by |
| --- | --- | --- | --- | --- | --- |
| TC-70 | Luồng đủ 2 bước | hồ sơ student1 Submitted | lecturer1 claim → approve → dean1 claim → approve | Approved; 2 dòng `reviews` (step 1 và 2, round 1, Approved); audit: created, submitted, claimed, approved, claimed, approved với from/to đúng | commands |
| TC-71 | Từ chối | lecturer1 đang xử lý | `reject {reason}`; `reject {reason:""}` | Rejected, review Rejected có comment = lý do; lý do rỗng → 422 `reason_required` | commands |
| TC-72 | Bổ sung ở bước 2 (QT6) | dean1 đang xử lý bước 2 | `request-info` → student1 sửa, tải thêm file, `resubmit` → dean1 claim | NeedsInfo; sau resubmit Submitted `currentStepOrder` 2, round 2; dean1 claim thành công | commands |
| TC-73 | Sai vai trò | hồ sơ Submitted bước 1 | dean1 claim; student2 claim | 403 `wrong_role`; 403 `forbidden` | commands |
| TC-74 | Tự duyệt (QT4) | lecturer1 tạo và nộp hồ sơ của mình | lecturer1 claim | 403 `own_application` | commands |
| TC-75 | Hai người cùng nhận (QT3) | hồ sơ Submitted bước 1 | lecturer1 và lecturer2 claim song song, cùng rowVersion | đúng một 200, một 409; `assigneeId` = người thắng; đúng 1 audit `claimed` | commands |
| TC-76 | Không phải người được giao | lecturer1 đang xử lý | lecturer2 approve / reject / request-info | 403 `not_assignee` | commands |
| TC-77 | Hồ sơ đã chốt (QT7) | Approved; Rejected | claim, approve, reject, request-info, resubmit, `PUT`, tải lên | 409 `application_closed` | commands |
| TC-78 | rowVersion cũ | lecturer1 đang xử lý | approve với rowVersion cũ | 409 `concurrency_conflict`; không thêm review, audit | commands |
| TC-79 | Chặn review trùng | có review (app, step 1, round 1) | thêm trực tiếp review trùng qua DbContext | `DbUpdateException` với `PostgresException.SqlState` 23505 (ánh xạ sang 409 `duplicate` đã kiểm ở TC-48) | commands |
| TC-80 | Hàng chờ duyệt | hồ sơ Submitted bước 1 của student1, bước 2 của student2, hồ sơ của lecturer1 | lecturer1 `GET /api/me/review-queue`; `?assignedToMe=true`; `?status=Approved`; student1 gọi | chỉ hồ sơ bước 1 không phải của mình; lọc đúng; status khác Submitted/InReview → 400; student → 403 `forbidden` | commands |
| TC-81 | Lịch sử | hồ sơ đã qua vài bước | student1 và lecturer1 `GET …/history`; student2; `PUT`/`DELETE …/history` | danh sách theo thời gian; student2 → 404; PUT/DELETE → 405 | commands |
| TC-82 | Hàng chờ sau bổ sung | như TC-72 sau resubmit | lecturer1 và dean1 xem hàng chờ | có trong hàng chờ của dean1, không có ở lecturer1 | commands |

### CvReview.Api — integration (nhóm 3: email qua outbox)
| # | Scenario | Precondition | Input / action | Expected result | Verified by |
| --- | --- | --- | --- | --- | --- |
| TC-90 | Ghi outbox cùng transaction | — | duyệt bước cuối; từ chối; yêu cầu bổ sung; duyệt bước 1; claim | 3 hành động đầu mỗi cái đúng 1 `outbox_messages` type `application.status_changed`; 2 cái sau: 0 | commands |
| TC-91 | Lưu thất bại thì không có gì | interceptor làm `SaveChanges` ném lỗi khi duyệt | approve | 500; hồ sơ vẫn InReview; 0 review, 0 audit mới, 0 outbox | commands |
| TC-92 | Gửi email | 1 message đến hạn | `ProcessBatchAsync` | fake sender nhận 1 email tới email của người nộp, tiêu đề theo trạng thái; `processed_at` có; chạy lại → 0 email | commands |
| TC-93 | Gửi lỗi rồi gửi lại | fake sender ném lỗi lần 1 | `ProcessBatchAsync`; tiến đồng hồ 40 giây; chạy lại | hồ sơ vẫn Approved; lần 1: attempts 1, `last_error` có, `next_attempt_at` ∈ [now+30s, now+33s], không gửi lại trước hạn; lần 2: gửi thành công | commands |
| TC-94 | Bỏ cuộc sau MaxAttempts | sender luôn lỗi, `MaxAttempts` 3 | chạy 3 lần (tiến đồng hồ mỗi lần) | sau lần 3: `next_attempt_at` null; lần 4 không gọi sender | commands |
| TC-95 | Một message lỗi không chặn cái khác | 3 message, sender lỗi với cái thứ 2 | `ProcessBatchAsync` | message 1 và 3 đã xử lý; message 2 attempts 1 | commands |
| TC-96 | Lease chống gửi trùng | 1 message | hai dispatcher lấy batch đồng thời; lấy lại trước khi lease hết hạn; sau khi hết hạn | chỉ một dispatcher lấy được; trước hạn: không ai lấy; sau hạn: lấy lại được | commands |
| TC-97 | Cấu hình email sai | — | `Email:SmtpHost` rỗng hoặc `Email:SmtpPort` = 0 | app không khởi động; lỗi nêu đúng key | commands |
| TC-98 | Worker không chết | dispatcher ném lỗi lần 1 | chạy `OutboxWorker` với dispatcher giả | lỗi được log, vòng lặp chạy lần 2 | commands |

## Failure sweep

| what | fails / times out | null, empty, malformed | twice, or out of order | user leaves / app backgrounds | limits & volume | retry / recovery |
| --- | --- | --- | --- | --- | --- | --- |
| `POST /api/auth/login` | TC-48 (DB lỗi → 500) | TC-41, TC-43 | n/a — không có trạng thái, chỉ đọc | n/a — request hủy thì EF hủy theo `CancellationToken` | TC-42 | n/a — client tự đăng nhập lại |
| Cấu hình khi khởi động | TC-44, TC-45, TC-97 | TC-44, TC-45, TC-97 | n/a — đọc một lần | n/a | TC-44 (khóa < 32 byte) | n/a — sửa cấu hình rồi khởi động lại |
| `POST/PUT /api/applications` | TC-48 | TC-51 | TC-52 | n/a — hủy trước `SaveChanges` thì không ghi gì | TC-51 (64 KB) | TC-52 (đọc lại, gửi lại) |
| Danh sách `me/applications`, `review-queue` | TC-48 | TC-55, TC-80 | n/a — chỉ đọc | n/a | TC-55 (pageSize ≤ 100) | n/a |
| Tải lên tài liệu (đĩa + DB) | TC-68 | TC-61 | TC-67 (nộp trong lúc sửa dùng chung rowVersion), TC-52 | n/a — request hủy giữa chừng: chưa `SaveChanges` thì xóa file như TC-68 | TC-61, TC-62 | TC-68 |
| Tải xuống tài liệu | TC-59 | TC-63 | n/a — chỉ đọc | n/a | n/a — tối đa 10 MB/file, đã giới hạn khi tải lên | n/a |
| Xóa tài liệu (DB rồi file) | TC-65 (file xóa lỗi chỉ log cảnh báo, không lỗi request) | TC-7 | TC-65 | n/a | n/a | n/a — file mồ côi chấp nhận được, ghi nhận trong tech-debt |
| Nộp / nộp lại | TC-48 | TC-9, TC-32 | TC-67 | n/a | n/a | TC-67 |
| Claim / approve / reject / request-info | TC-91 | TC-28, TC-71 | TC-75, TC-78, TC-79 | n/a | n/a | TC-78 |
| Quyền theo dữ liệu (mọi `{id}`) | n/a | TC-53, TC-63, TC-81 | n/a | n/a | n/a | n/a |
| Role không xác định trong token | TC-43 | TC-43 (claim `role` lạ → 401) | n/a | n/a | n/a | n/a |
| Outbox dispatcher → SMTP | TC-93 | TC-92 (hồ sơ/người nộp không tồn tại xử lý như lỗi gửi) | TC-96 | TC-98 (app tắt giữa chừng → lease hết hạn, gửi lại) | TC-95 (batch 20) | TC-93, TC-94 |
| Audit log | TC-47 | n/a | n/a | n/a | TC-81 (tối đa 500 dòng) | n/a |

## Definition of done
- [ ] Mọi case `commands` là một test tự động, fail khi hành vi hỏng.
- [ ] Không có case `UI` (bản đầu chỉ có API + Swagger).
