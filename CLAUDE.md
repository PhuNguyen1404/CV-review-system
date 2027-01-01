# CvReview

Hệ thống nộp và duyệt hồ sơ xin học bổng: sinh viên nộp, giảng viên duyệt trước, trưởng khoa duyệt sau (ASP.NET Core Web API + PostgreSQL).

## Start here

1. Đọc `ARCHITECTURE.md`.
2. Đọc `docs/product-specs/scholarship-review.md` trước khi đụng tới trạng thái hồ sơ.
3. Chạy `powershell -NoProfile -ExecutionPolicy Bypass -File scripts/init.ps1`.
4. Baseline đỏ thì sửa baseline trước.
5. Kế hoạch đang chạy nằm ở `plans/<slug>/PLAN.md`, tiến độ ở `plans/<slug>/PROGRESS.md`.

## Commands

- Build: `dotnet build CvReview.slnx --nologo`
- Format một file: `dotnet format CvReview.slnx --include <path> --verify-no-changes` (sửa: bỏ `--verify-no-changes`)
- Test: `dotnet test CvReview.slnx --nologo`
- Một test class: `dotnet test tests/CvReview.Api.Tests --filter "FullyQualifiedName~<ClassName>"`
- Migration: `dotnet tool restore` rồi `dotnet ef migrations add <Name> -p src/CvReview.Api -o Data/Migrations`
- Chạy app: PostgreSQL chạy ở localhost:5432, rồi `dotnet run --project src/CvReview.Api` → Swagger UI `http://localhost:5080/swagger`

Test tích hợp cần biến môi trường `CVR_TEST_PG` (chi tiết trong `scripts/init.ps1`).
`CvReview.slnx`, `src/` và `tests/` là code do các task đầu tiên tạo; trước đó các lệnh này chưa chạy được.

## Hard rules

- Quy tắc nghiệp vụ chỉ nằm trong `CvReview.Domain`, không nằm ở controller ([ADR 0001](docs/design-docs/0001-rules-in-entity.md)).
- Controller không truy vấn DbContext, không kiểm tra trạng thái.
- Một use case gọi `SaveChangesAsync` đúng một lần ([RELIABILITY](docs/RELIABILITY.md#transaction)).
- Mọi truy vấn hồ sơ qua `VisibleTo`; người khác nhận 404 ([SECURITY](docs/SECURITY.md#quyền-truy-cập)).
- Không `DateTime.Now`, dùng `TimeProvider`.
- Migration đã tạo thì không sửa; thay đổi schema = migration mới.
- Không bí mật trong `appsettings.json` ([SECURITY](docs/SECURITY.md#xác-thực-jwt)).
- Không đánh dấu xong khi chưa chạy `dotnet test` xanh.

## Where things are

| File | Nội dung |
|---|---|
| `ARCHITECTURE.md` | Hình dạng hệ thống, các project, quy tắc phụ thuộc giữa các layer |
| `docs/product-specs/` | Nghiệp vụ: vai trò, quy tắc, bảng chuyển trạng thái, phạm vi |
| `docs/SECURITY.md` | JWT, quyền theo vai trò và theo dữ liệu, file tải lên, log |
| `docs/RELIABILITY.md` | Mã lỗi và HTTP, `rowVersion`, transaction, outbox |
| `docs/design-docs/` | ADR: mỗi quyết định kiến trúc một file, danh sách trong `index.md` |
| `docs/tech-debt.md` | Việc đã hoãn và điều kiện để làm |
| `plans/` | Kế hoạch từng tính năng: `PLAN.md`, `PROGRESS.md`, task, testcase |

## Feature-workflow host contract

- Language: Vietnamese
- Plans root: plans/
- Write guard: none
- After merge: update docs/tech-debt.md if something was deferred
