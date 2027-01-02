# Độ tin cậy

## Lỗi và ánh xạ HTTP

Mọi lỗi trả về ProblemDetails (`application/problem+json`) với `title`, `status`, `detail` (tiếng Anh, không stack trace),
extension `code`, `traceId` và `retryable`. `retryable` là `true` chỉ với `rate_limited` và `internal_error`.
Lỗi nghiệp vụ không bao giờ thành 500.

| HTTP | Mã lỗi (`code`) |
|---|---|
| 409 | `invalid_transition`, `application_closed`, `concurrency_conflict`, `duplicate` |
| 403 | `not_applicant`, `not_assignee`, `wrong_role`, `own_application`, `forbidden` |
| 422 | `reason_required`, `no_documents`, `too_many_documents`, `invalid_input`, `unsupported_file_type`, `empty_file`, `unknown_application_type` |
| 404 | `document_not_found`, `not_found`, `file_missing` |
| 413 | `file_too_large` |
| 400 | `validation_failed` (lỗi model binding, phân trang, enum trong query) |
| 401 | `unauthorized`, `invalid_credentials`, `invalid_refresh_token` |
| 429 | `rate_limited` |
| 500 | `internal_error` (mọi lỗi còn lại) |

- Dữ liệu PostgreSQL từ chối lưu (SqlState lớp `22`, ví dụ `\u0000` trong JSON hay số vượt giới hạn) là 422 `invalid_input`, không phải 500.
- Lỗi khi server đọc body request (`BadHttpRequestException`): body quá lớn là 413 `file_too_large`; lỗi 4xx khác giữ mã HTTP của nó, với `validation_failed`.

Danh sách mã đầy đủ và tên hằng số: `src/CvReview.Domain/DomainErrors.cs` và `src/CvReview.Api/Errors/ApiErrorCodes.cs`.

## Xung đột đồng thời

Mọi hành động thay đổi trạng thái nhận `rowVersion` đã thấy. Lệch version thì trả 409 `concurrency_conflict`.
Chi tiết và lý do: [ADR 0002](design-docs/0002-optimistic-concurrency.md).

Một số use case không nhận `rowVersion` mà tự kiểm xung đột (`xmin`) và tự thử lại: đăng nhập, logout, logout-all
(refresh thì trả 401, xem SECURITY). Hết số lần thử thì cũng trả 409 `concurrency_conflict`.
Với mọi 409 `concurrency_conflict`, `retryable` là `false`: client không tự gửi lại request y nguyên. Hành động có
`rowVersion` thì tải lại rồi quyết định; đăng nhập, logout và logout-all thì để người dùng làm lại.
Chi tiết: [SECURITY](SECURITY.md#xác-thực-jwt).

## Transaction

Transition, review, audit và outbox của một hành động nằm trong đúng một `SaveChangesAsync`. Không gọi mạng trong transaction.

File đã ghi lên đĩa mà DB lỗi thì use case xóa file trong `catch` rồi `throw;`.

## Outbox

- Worker lấy message theo lease, nên hai instance không gửi trùng cùng một message cùng lúc. Lấy bằng `SKIP LOCKED`.
- Mặc định: polling mỗi 5 giây, batch tối đa 20 message, lease 120 giây, tối đa 8 lần gửi; backoff bắt đầu ở 30 giây, tăng theo cấp số nhân, tối đa 3600 giây và thêm jitter tối đa 10%.
- Gửi lỗi: tăng `attempts`, ghi `last_error` tối đa 1000 ký tự, đặt `next_attempt_at` theo backoff. Hết số lần thử thì `next_attempt_at` thành `null`; message không được lấy lại tự động.
- SMTP mặc định là `localhost:1025`, không bật STARTTLS, timeout 15 giây; địa chỉ gửi mặc định là `no-reply@cvreview.local`. Có thể dùng Mailpit ở môi trường phát triển.
- Gửi lỗi không làm hồ sơ mất kết quả duyệt.

## Đọc log theo traceId

Mỗi response lỗi có `traceId`. Log của server ghi cùng `traceId` kèm id liên quan (applicationId, documentId, outbox id).
Để điều tra một lỗi, lấy `traceId` từ response rồi tìm trong log của process chạy API.
Những gì không được ghi vào log: [SECURITY](SECURITY.md#nhật-ký-và-dữ-liệu-cá-nhân).
