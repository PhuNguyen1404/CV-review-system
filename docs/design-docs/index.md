# Quyết định kiến trúc (ADR)

Mỗi ADR ghi lại một quyết định, lý do và hệ quả. Khi đổi một quyết định, thêm ADR mới thay vì sửa ADR cũ.

| Số | Tiêu đề | Trạng thái |
|---|---|---|
| [0001](0001-rules-in-entity.md) | Quy tắc nghiệp vụ nằm trong entity | Accepted |
| [0002](0002-optimistic-concurrency.md) | Chống xung đột bằng optimistic concurrency | Accepted |
| [0003](0003-outbox-for-email.md) | Gửi email qua outbox trong cùng transaction | Accepted |
| [0004](0004-jwt-revocation-auth-version.md) | Thu hồi JWT bằng `auth_version` kiểm tra mỗi request | Accepted |
| [0005](0005-refresh-token-rotation.md) | Refresh token xoay vòng và phiên có `sid` | Accepted |
