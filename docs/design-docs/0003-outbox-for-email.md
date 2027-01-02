# ADR 0003: Gửi email qua outbox trong cùng transaction

## Context

Khi duyệt hồ sơ, hệ thống cần báo cho người nộp qua email. Có hai cách làm sai:

- Gửi email ngay trong request: gửi lỗi hoặc chậm sẽ ảnh hưởng đến việc duyệt, và transaction đang mở trong khi gọi mạng.
- Gửi email trước khi lưu: nếu lưu thất bại, người nộp nhận email báo một kết quả không tồn tại.

## Decision

- Không gửi email trong request. Use case lưu một `outbox_message` trong cùng transaction với thay đổi của hồ sơ.
- Một worker nền chạy cùng process đọc `outbox_messages` và gửi email sau khi transaction đã commit.
- Quy tắc transaction và cách worker lấy, gửi, thử lại message: [docs/RELIABILITY.md](../RELIABILITY.md) (mục Transaction và Outbox).

### Vì sao không tách microservice

Quy mô bài toán nhỏ: một đơn vị triển khai, một database. Một database giữ transaction đơn giản: trạng thái, review,
audit và outbox cùng commit hoặc cùng hủy. Tách service sẽ đòi hỏi transaction phân tán hoặc saga cho một luồng chỉ có
hai bước duyệt, trong khi chưa có nhu cầu mở rộng độc lập.

## Consequences

- Email có thể đến trễ vài giây so với thao tác duyệt, chấp nhận được cho bản đầu.
- Người nhận có thể nhận email hai lần trong trường hợp hiếm (worker giao hai lần), nên nội dung email phải đủ để nhận biết trạng thái.
- Cần thêm bảng `outbox_messages` và một worker nền chạy cùng process.
- SMTP được tích hợp; môi trường phát triển có thể dùng Mailpit. Cấu hình SMTP production được theo dõi trong [docs/tech-debt.md](../tech-debt.md).

## Status

Status: Accepted
