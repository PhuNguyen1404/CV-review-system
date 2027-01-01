# ADR 0002: Chống xung đột bằng optimistic concurrency

## Context

Hai người có thể cùng thao tác trên một hồ sơ, ví dụ hai giảng viên cùng bấm nhận xử lý, hoặc người nộp sửa trong khi
người duyệt đang duyệt. Ít khi điều này xảy ra, nên khóa hồ sơ trước khi đọc sẽ làm chậm mọi thao tác chỉ để phòng một
trường hợp hiếm.

## Decision

- Mỗi response thay đổi hồ sơ trả về `rowVersion`. Client gửi lại đúng giá trị đã thấy trong mọi hành động thay đổi trạng thái.
- `rowVersion` là kiểu `uint`, ánh xạ sang cột hệ thống `xmin` của PostgreSQL. EF Core dùng nó làm `OriginalValue` của `Version`.
- Nếu hồ sơ đã đổi, EF Core ném `DbUpdateConcurrencyException` và API trả về 409 `concurrency_conflict`.
- Chi tiết mã lỗi và ánh xạ HTTP: xem [docs/RELIABILITY.md](../RELIABILITY.md).

## Consequences

- Không cần khóa hàng khi đọc, nên thao tác không chờ nhau.
- Client phải xử lý 409 bằng cách tải lại hồ sơ rồi thử lại. Người dùng thấy thông báo "hồ sơ đã thay đổi".
- Hai lần nộp cùng một version: lần đầu thành công, lần hai nhận 409.
- Cột `xmin` gắn với từng dòng, nên không cần cột version riêng trong migration.

## Status

Status: Accepted
