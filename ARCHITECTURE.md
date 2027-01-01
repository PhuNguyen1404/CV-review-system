# Kiến trúc

## System shape

- Web API monolith: một process ASP.NET Core chạy API và worker outbox (worker nền chạy cùng process).
- Một PostgreSQL là nguồn dữ liệu duy nhất. Trạng thái, review, audit và outbox nằm chung một database để giữ transaction đơn giản.
- Lý do không tách microservice: [ADR 0003](docs/design-docs/0003-outbox-for-email.md).

## Projects

| Project | Vai trò |
|---|---|
| `src/CvReview.Domain` | Entity, enum, quy tắc chuyển trạng thái. Không phụ thuộc EF hay ASP.NET. |
| `src/CvReview.Api` | ASP.NET Core Web API: controller, use case, EF Core + PostgreSQL, JWT, lưu file, outbox worker, email. |
| `tests/CvReview.Domain.Tests` | xUnit, thuần domain, không cần database. |
| `tests/CvReview.Api.Tests` | xUnit + `WebApplicationFactory<Program>` + PostgreSQL thật. Kiểm tra quyền theo dữ liệu, concurrency, outbox. |

## Layer model

`Domain` ← `Data` ← `Features` (use case) ← `Controllers`

Quy tắc phụ thuộc:

- Domain không tham chiếu gì ngoài BCL. Mọi quy tắc nghiệp vụ (ai, trạng thái nào, lý do bắt buộc, có tài liệu) nằm trong entity `Application` và ném `DomainException`. Xem [ADR 0001](docs/design-docs/0001-rules-in-entity.md).
- Controller chỉ: bind request DTO, gọi use case, trả DTO. Không truy vấn DbContext, không kiểm tra trạng thái.
- Use case là class `sealed` implement marker `IUseCase`, được đăng ký scoped tự động. Use case tải dữ liệu, gọi method domain, thêm audit, review và outbox, rồi gọi `SaveChangesAsync` đúng một lần.
- Không bao giờ bind request vào entity, và không bao giờ trả entity ra ngoài.

## Cross-cutting

| Mối quan tâm | Nơi đặt code |
|---|---|
| Xác thực, current user | `src/CvReview.Api/Auth` |
| Lỗi và ProblemDetails | `src/CvReview.Api/Errors` |
| Thời gian | inject `TimeProvider` (đăng ký `TimeProvider.System`), không dùng đồng hồ hệ thống trực tiếp |
| File tải lên | `src/CvReview.Api/Storage` |
| Email và outbox | `src/CvReview.Api/Outbox` + `src/CvReview.Api/Email` |

Chi tiết về bảo mật: [docs/SECURITY.md](docs/SECURITY.md). Chi tiết về lỗi, transaction, outbox: [docs/RELIABILITY.md](docs/RELIABILITY.md).

## Change checklist

- Đổi layer, thêm project, hoặc đổi quy tắc phụ thuộc: sửa mục Layer model và Projects trong file này.
- Đổi một quyết định kiến trúc: thêm ADR mới trong `docs/design-docs/` và liệt kê trong `docs/design-docs/index.md`.
- Hoãn một việc: ghi vào [docs/tech-debt.md](docs/tech-debt.md).
