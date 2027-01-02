# CV Review System

## Tổng quan

CV Review System là Web API quản lý việc nộp và xét duyệt hồ sơ xin học bổng. Hệ thống chuẩn hóa quy trình từ lúc sinh viên tạo hồ sơ, bổ sung giấy tờ đến khi hồ sơ được giảng viên và trưởng khoa xem xét. Mỗi hồ sơ có trạng thái, người xử lý hiện tại và lịch sử thao tác để hỗ trợ theo dõi minh bạch.

Đây là backend API, chưa có giao diện người dùng riêng. Các chức năng được cung cấp qua REST API; Swagger được bật trong môi trường Development.

## Người dùng

| Vai trò | Chức năng |
|---|---|
| **Student** | Tạo hồ sơ, tải tài liệu, nộp hồ sơ; chỉnh sửa và nộp lại khi được yêu cầu bổ sung. |
| **Lecturer** | Nhận và xử lý hồ sơ ở bước duyệt thứ nhất. |
| **Dean** | Nhận và xử lý hồ sơ ở bước duyệt cuối cùng. |

Giảng viên và trưởng khoa cũng có thể nộp hồ sơ của mình, nhưng không được duyệt hồ sơ do chính mình nộp. Mỗi hồ sơ đang được xử lý chỉ có một người được giao tại một thời điểm.

## Quy trình nghiệp vụ

```text
Draft
  → Submitted (chờ giảng viên)
  → InReview (giảng viên đang xử lý)
  → Submitted (chờ trưởng khoa)
  → InReview (trưởng khoa đang xử lý)
  → Approved
```

Ở bất kỳ bước xử lý nào, người duyệt có thể từ chối hồ sơ (`Rejected`) hoặc yêu cầu bổ sung (`NeedsInfo`). Sau khi bổ sung, sinh viên nộp lại và hồ sơ quay về đúng bước đã yêu cầu bổ sung. Hồ sơ đã được duyệt hoặc từ chối là trạng thái kết thúc.

## Chức năng chính

- **Quản lý hồ sơ:** tạo nháp, sửa hồ sơ còn được phép chỉnh sửa, xem danh sách hồ sơ của mình và lọc theo trạng thái.
- **Tài liệu đính kèm:** tải lên, tải xuống và xóa tài liệu khi hồ sơ còn cho phép; hỗ trợ PDF, PNG, JPG, JPEG và DOCX, tối đa 10 MB mỗi file và 10 file mỗi hồ sơ.
- **Xét duyệt hai bước:** nhận hồ sơ, duyệt, từ chối hoặc yêu cầu bổ sung; danh sách chờ duyệt được lọc theo vai trò và bước hiện tại.
- **Theo dõi:** ghi audit cho các chuyển trạng thái và lưu quyết định của người duyệt; cung cấp lịch sử hồ sơ.
- **Thông báo:** xếp email báo kết quả vào outbox cùng giao dịch duyệt; worker gửi qua SMTP và tự thử lại khi gặp lỗi. Mailpit có thể được dùng làm SMTP cục bộ.
- **Bảo vệ truy cập:** xác thực JWT, phân quyền theo vai trò và quyền xem theo hồ sơ. Người không có quyền xem hồ sơ nhận phản hồi `404` để không tiết lộ hồ sơ có tồn tại hay không.
- **Chống cập nhật đồng thời:** các thao tác thay đổi nhận `rowVersion`; version cũ bị từ chối để tránh ghi đè thay đổi mới.

## Kiến trúc và công nghệ

- **ASP.NET Core 10 Web API** với PostgreSQL và Entity Framework Core.
- **Domain-driven workflow:** các quy tắc trạng thái và nghiệp vụ nằm trong project Domain; use case điều phối truy cập dữ liệu, audit và review; controller chỉ nhận request và trả response.
- **JWT** cho xác thực; lỗi API được trả theo định dạng ProblemDetails.
- **Lưu trữ file cục bộ** trong phạm vi phiên bản hiện tại.
- **Kiểm thử:** unit tests cho domain và integration tests cho API sử dụng PostgreSQL thật.

## Phạm vi hiện tại

- Một loại hồ sơ học bổng (`SCHOLARSHIP`) với hai bước duyệt được cấu hình sẵn: Lecturer rồi Dean.
- Chỉ có API, chưa có frontend hoặc giao diện quản trị.
- File lưu trên ổ đĩa cục bộ; chưa hỗ trợ lưu trữ cloud.
- Email trạng thái được gửi qua SMTP; môi trường phát triển có thể dùng Mailpit. SMTP production và thông tin xác thực thật chưa được cấu hình.

## Cấu trúc dự án

| Đường dẫn | Nội dung |
|---|---|
| `src/CvReview.Domain` | Entity, trạng thái và quy tắc nghiệp vụ. |
| `src/CvReview.Api` | REST API, xác thực, use case, truy cập PostgreSQL và lưu file. |
| `tests/CvReview.Domain.Tests` | Unit tests cho các quy tắc domain. |
| `tests/CvReview.Api.Tests` | Integration tests cho API và quyền truy cập. |
| `docs/` | Đặc tả sản phẩm, kiến trúc, bảo mật, độ tin cậy và quyết định thiết kế. |

## Thử nhanh

1. Chạy PostgreSQL ở `localhost:5432`, rồi chạy API: `dotnet run --project src/CvReview.Api`. Swagger ở `http://localhost:5080/swagger`.
2. Mở `src/CvReview.Api/CvReview.Api.http` bằng client hỗ trợ file `.http` (VS Code REST Client, JetBrains, Visual Studio) và chạy lần lượt các request. Các request có `# @name` được nối với nhau qua biến `{{tên.response.body.$.field}}`.
3. Phần cuối file là luồng phiên: `login` lấy `refreshToken`; `/api/auth/refresh` đổi lấy cặp token mới; `/api/auth/logout` thu hồi phiên; `/api/auth/logout-all` thu hồi mọi phiên của người dùng. Chi tiết và quy tắc phiên: [Bảo mật](./docs/SECURITY.md#phiên-và-refresh-token).

## Tài liệu dự án

- [Kiến trúc](./ARCHITECTURE.md)
- [Đặc tả nộp và duyệt hồ sơ](./docs/product-specs/scholarship-review.md)
- [Bảo mật](./docs/SECURITY.md)
- [Độ tin cậy](./docs/RELIABILITY.md)
- [Các quyết định kiến trúc](./docs/design-docs/index.md)
- [Nợ kỹ thuật](./docs/tech-debt.md)
