# CV Review System

Web API nộp và duyệt hồ sơ học bổng. Sinh viên nộp hồ sơ; giảng viên xử lý bước 1, trưởng khoa xử lý bước 2. API dùng ASP.NET Core 10, PostgreSQL và JWT.

## Yêu cầu

- .NET SDK 10.0.300 (repo có `global.json`).
- PostgreSQL 16+ chạy tại `localhost:5432`.
- PowerShell trên Windows để chạy script khởi tạo.

## Cài đặt PostgreSQL và biến CVR_TEST_PG

1. Cài PostgreSQL, khởi động dịch vụ và tạo database `cvreview` (có thể dùng pgAdmin).
2. Cấu hình tài khoản PostgreSQL trong `src/CvReview.Api/appsettings.Development.json` hoặc đặt `ConnectionStrings__Default`.
   Mặc định dev là `Host=localhost;Port=5432;Database=cvreview;Username=postgres;Password=postgres`.
3. Integration tests tạo/xóa database tạm riêng cho từng fixture. Đặt `CVR_TEST_PG` thành connection string có quyền tạo database và **không có `Database=`**:

   ```powershell
   $env:CVR_TEST_PG = "Host=localhost;Port=5432;Username=postgres;Password=<mật-khẩu>"
   ```

   Biến trên chỉ có hiệu lực trong terminal hiện tại. Mở terminal mới thì cần đặt lại.

## Cài đặt và kiểm tra

Tại thư mục gốc repo:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/init.ps1
```

Script restore tool/dependency, build và chạy toàn bộ test. Nếu chỉ cần restore và build khi chưa cấu hình PostgreSQL:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/init.ps1 -SkipTests
```

Chạy riêng domain tests (không cần database) và toàn bộ tests:

```powershell
dotnet test tests/CvReview.Domain.Tests --nologo
dotnet test CvReview.slnx --nologo
```

Lệnh thứ hai cần `CVR_TEST_PG` và một PostgreSQL thật.

## Chạy ứng dụng

Đảm bảo database `cvreview` tồn tại và PostgreSQL đang chạy, sau đó:

```powershell
dotnet run --project src/CvReview.Api
```

Ở môi trường Development, ứng dụng tự chạy migration và seed dữ liệu. API và Swagger UI:

- API: `http://localhost:5080`
- Swagger UI: `http://localhost:5080/swagger`

`appsettings.Development.json` chỉ dành cho máy dev. Không dùng khóa JWT, mật khẩu seed hoặc mật khẩu database mặc định ở môi trường thật. Production phải cấu hình các giá trị qua environment variables hoặc secret manager, ví dụ `Jwt__SigningKey` và `ConnectionStrings__Default`.

## Tài khoản seed

Chỉ dùng trên môi trường Development; mật khẩu mặc định cho các tài khoản là `Passw0rd!`.

| Vai trò | Email |
|---|---|
| Student | `student1@example.edu`, `student2@example.edu` |
| Lecturer | `lecturer1@example.edu`, `lecturer2@example.edu` |
| Dean | `dean1@example.edu` |

Đổi `Seed__DefaultPassword` nếu cần mật khẩu seed khác. Seeder chỉ tạo các tài khoản này khi database chưa có user.

## Luồng thử nhanh

Thử qua Swagger UI hoặc HTTP client:

1. Gọi `POST /api/auth/login` với email/mật khẩu seed. Dùng `accessToken` làm Bearer token cho các request tiếp theo.
2. Đăng nhập `student1`, gọi `POST /api/applications` với `{"typeCode":"SCHOLARSHIP","title":"Hồ sơ học bổng","formData":{"gpa":3.7}}`.
3. Tải ít nhất một file (field multipart tên `file`) PDF/PNG/JPG/JPEG/DOCX lên `POST /api/applications/{id}/documents`. Sau đó gọi `GET /api/applications/{id}` để lấy `rowVersion` mới nhất và gửi version đó tới `POST /api/applications/{id}/submit`.
4. Đăng nhập `lecturer1`. Mở `GET /api/me/review-queue`, đọc chi tiết hồ sơ, rồi `POST /api/applications/{id}/claim` và `/approve`, gửi `rowVersion` mới nhất ở mỗi lần thay đổi.
5. Đăng nhập `dean1`, nhận hồ sơ ở bước 2 và approve lần nữa. Xem lịch sử tại `GET /api/applications/{id}/history`.

Mỗi thao tác cập nhật trạng thái cần `rowVersion` hiện tại; version cũ trả `409 concurrency_conflict`. Từ chối và yêu cầu bổ sung cần trường `reason`.

Các endpoint chính: `GET/PUT /api/applications/{id}`, `GET /api/me/applications`, `GET /api/me/review-queue`, và các thao tác `submit`, `claim`, `approve`, `reject`, `request-info`, `resubmit` dưới `/api/applications/{id}`. File người khác không được truy cập; hồ sơ không hiển thị trả `404`.

## Tệp đính kèm

Cho phép PDF, PNG, JPG, JPEG và DOCX; tối đa 10 MB mỗi file và 10 file mỗi hồ sơ. File dev được lưu dưới `src/CvReview.Api/App_Data/uploads`.

## Mailpit

Gửi email qua outbox và tích hợp Mailpit **chưa có trong phiên bản hiện tại**; không cần chạy Mailpit để thử luồng duyệt nhóm 1–2. Tính năng này sẽ được bổ sung sau.

## Mã lỗi thường gặp

| HTTP | Mã lỗi | Ý nghĩa |
|---:|---|---|
| 400 | `validation_failed` | Request hoặc tham số phân trang không hợp lệ |
| 401 | `unauthorized`, `invalid_credentials` | Thiếu/sai thông tin xác thực |
| 403 | `forbidden`, `wrong_role`, `own_application`, `not_assignee`, `not_applicant` | Không đủ quyền thao tác |
| 404 | `not_found`, `document_not_found`, `file_missing` | Không tìm thấy tài nguyên |
| 409 | `invalid_transition`, `application_closed`, `concurrency_conflict`, `duplicate` | Trạng thái không hợp lệ hoặc xung đột dữ liệu |
| 413 | `file_too_large` | File vượt giới hạn |
| 422 | `invalid_input`, `reason_required`, `no_documents`, `too_many_documents`, `unsupported_file_type`, `empty_file`, `unknown_application_type` | Dữ liệu nghiệp vụ không hợp lệ |
| 429 | `rate_limited` | Vượt giới hạn đăng nhập |
| 500 | `internal_error` | Lỗi không dự kiến |

Response lỗi dùng ProblemDetails (`application/problem+json`) và có trường `code`.

## Tài liệu khác

- [Kiến trúc](./ARCHITECTURE.md)
- [Đặc tả nộp và duyệt hồ sơ](./docs/product-specs/scholarship-review.md)
- [Bảo mật](./docs/SECURITY.md)
- [Độ tin cậy](./docs/RELIABILITY.md)
- [Các quyết định kiến trúc](./docs/design-docs/index.md)
- [Nợ kỹ thuật](./docs/tech-debt.md)
