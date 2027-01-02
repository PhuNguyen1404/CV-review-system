# Nộp và duyệt hồ sơ học bổng

## Mục tiêu

Sinh viên nộp hồ sơ xin học bổng qua hệ thống. Hồ sơ được duyệt theo hai bước: giảng viên duyệt trước, trưởng khoa duyệt sau.
Mỗi hồ sơ có đúng một người xử lý tại một thời điểm, và mọi thay đổi trạng thái đều được ghi lại.

## Vai trò

- **Student**: nộp hồ sơ của mình, sửa khi hồ sơ còn ở nháp hoặc đang yêu cầu bổ sung, nộp lại khi được yêu cầu bổ sung.
- **Lecturer**: duyệt bước 1. Xem hồ sơ của chính mình và mọi hồ sơ không còn là nháp.
- **Dean** (trưởng khoa): duyệt bước 2. Xem hồ sơ của chính mình và mọi hồ sơ không còn là nháp.
- Ai cũng nộp được hồ sơ của chính mình, kể cả Lecturer và Dean. Không ai được duyệt hồ sơ của chính mình.

## Quy tắc nghiệp vụ

1. Người nộp chỉ sửa được hồ sơ ở trạng thái Draft hoặc NeedsInfo.
2. Phải có ít nhất một tài liệu mới được nộp.
3. Mỗi hồ sơ chỉ có một người xử lý tại một thời điểm.
4. Không ai được duyệt hồ sơ của chính mình.
5. Từ chối hoặc yêu cầu bổ sung phải có lý do.
6. Bổ sung xong, hồ sơ quay lại đúng bước đang dở, không duyệt lại từ đầu.
7. Hồ sơ đã Approved hoặc Rejected thì không đổi được nữa.

## Bảng chuyển trạng thái

| Từ | Hành động | Ai làm | Sang |
|---|---|---|---|
| Draft | Nộp | Người nộp | Submitted, bước 1 |
| Submitted | Nhận xử lý | Người duyệt đúng vai trò | InReview |
| InReview | Duyệt, còn bước sau | Người đang xử lý | Submitted, bước kế tiếp |
| InReview | Duyệt, bước cuối | Người đang xử lý | Approved |
| InReview | Từ chối | Người đang xử lý | Rejected |
| InReview | Yêu cầu bổ sung | Người đang xử lý | NeedsInfo |
| NeedsInfo | Nộp lại | Người nộp | Submitted, bước cũ |

Mọi chuyển đổi không có trong bảng đều bị từ chối và báo lỗi.

`Submitted` nghĩa là "đang chờ người nhận": hồ sơ đã nằm ở bước hiện tại, chưa có ai nhận xử lý.

Cách kiểm tra thứ tự và mã lỗi của từng trường hợp nằm trong code của entity `Application` (xem [ADR 0001](design-docs/0001-rules-in-entity.md)).

## Quyền xem

- Sinh viên chỉ xem hồ sơ của chính mình.
- Lecturer và Dean xem hồ sơ của chính mình và mọi hồ sơ không còn là nháp.
- Hồ sơ không được xem trả về "không tìm thấy" (HTTP 404 `not_found`, không phải 403), để không lộ việc hồ sơ có tồn tại.

## Tài liệu đính kèm

- Định dạng: pdf, png, jpg, jpeg, docx.
- Dung lượng: mỗi file tối đa 10 MB.
- Số lượng: tối đa 10 file cho mỗi hồ sơ.

## Thông báo email

Hệ thống gửi email cho người nộp khi hồ sơ được **Approved**, **Rejected** hoặc **NeedsInfo**.
Email được gửi sau khi trạng thái đã được lưu, qua outbox (xem [ADR 0003](design-docs/0003-outbox-for-email.md)).

## Phạm vi bản đầu

- 1 loại hồ sơ, 2 bước duyệt (Lecturer, rồi Dean) được tạo sẵn.
- Lưu file trên ổ đĩa cục bộ.
- Email trạng thái được gửi qua SMTP; Mailpit dùng làm SMTP cục bộ trong môi trường phát triển. Cấu hình SMTP production chưa có.
- Danh sách hồ sơ có phân trang và bộ lọc.
- Không có endpoint "trả lại hồ sơ đã nhận".

## Làm sau

Các mục này được ghi trong [docs/tech-debt.md](tech-debt.md): giao diện cấu hình quy trình, lưu file trên cloud, SMTP production, dashboard và hạn xử lý, trả lại hồ sơ đã nhận, dọn file mồ côi khi xóa file lỗi.
