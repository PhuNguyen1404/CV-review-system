# ADR 0001: Quy tắc nghiệp vụ nằm trong entity

## Context

Quy tắc "ai được làm gì, ở trạng thái nào, có lý do hay tài liệu chưa" rất dễ bị rải vào controller và use case.
Khi đó mỗi endpoint kiểm tra một kiểu, và một đường đi mới có thể bỏ sót kiểm tra. Test cũng phải dựng cả DB để kiểm tra một
quy tắc đơn giản.

## Decision

- Mọi quy tắc chuyển trạng thái và kiểm tra dữ liệu nằm trong method của entity `Application` và các entity liên quan,
  thuộc project `src/CvReview.Domain`. Sai quy tắc thì ném `DomainException` với mã trong `DomainErrors`.
- Domain không tham chiếu gì ngoài BCL (không EF, không ASP.NET).
- Controller chỉ bind DTO, gọi use case, trả DTO. Use case tải dữ liệu, gọi method domain, rồi lưu.
- Bảng chuyển trạng thái và quy tắc nghiệp vụ: xem [docs/product-specs/scholarship-review.md](../product-specs/scholarship-review.md).

## Consequences

- Test domain (`tests/CvReview.Domain.Tests`) chạy thuần trong bộ nhớ, không cần PostgreSQL, và kiểm tra được mọi dòng
  bảng chuyển trạng thái cùng các chuyển đổi sai.
- Thêm một endpoint mới không thể bỏ qua quy tắc, vì quy tắc nằm ở method mà endpoint phải gọi.
- Use case mỏng hơn, nhưng mỗi use case phải nhớ tải đủ dữ liệu trước khi gọi method domain.

## Status

Status: Accepted
