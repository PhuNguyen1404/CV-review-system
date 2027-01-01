# Bảo mật

Nguồn quy tắc: các mã BE-1 đến BE-10 và C-30, C-31 trong `plans/scholarship-review/SYSTEM-CONTEXT.md` (§ Review standards).

## Xác thực (JWT)

- Đăng nhập: `POST /api/auth/login`. Token JWT được kiểm tra chữ ký, issuer, audience và hạn, với ClockSkew 30 giây.
- Khóa ký đọc từ biến môi trường `Jwt__SigningKey`. Khóa phải dài ít nhất 32 byte, và được kiểm tra khi khởi động; thiếu hoặc ngắn thì ứng dụng không chạy.
- Khóa dev nằm trong `appsettings.Development.json`, ghi rõ "DEV ONLY". Không đặt khóa thật hay mật khẩu thật trong `appsettings.json`.
- Mật khẩu băm bằng `PasswordHasher<User>` của ASP.NET Core Identity.
- Rate limit theo IP trên `POST /api/auth/login`. Sai email và sai mật khẩu trả cùng một 401 `invalid_credentials`, để không lộ tài khoản nào tồn tại.

## Quyền truy cập

- **Theo vai trò**: mọi controller yêu cầu `[Authorize]`, trừ login. Endpoint của người duyệt thêm `[Authorize(Roles = "Lecturer,Dean")]`. Role không xác định bị từ chối.
- **Theo dữ liệu**: mọi truy vấn hồ sơ đi qua `VisibleTo(currentUser)`. Tài liệu và lịch sử kiểm tra quyền qua hồ sơ cha.
- Ai được xem hồ sơ nào, và hồ sơ không được xem thì trả về gì: [product spec, mục Quyền xem](product-specs/scholarship-review.md#quyền-xem).
- Request DTO chỉ chứa các field được liệt kê. `ApplicantId`, `Status`, `AssigneeId` luôn do server đặt. Response DTO không có `PasswordHash` và không có email của người khác.

## File tải lên

- Chỉ nhận các đuôi trong allow-list, giới hạn dung lượng và số file theo [product spec](product-specs/scholarship-review.md) (mục Tài liệu đính kèm).
- Kiểm tra magic bytes của file, không chỉ đuôi.
- Tên file lưu trên đĩa là GUID ngẫu nhiên kèm đuôi trong allow-list. Không bao giờ dùng tên người dùng trên đĩa.
- Tải xuống luôn kèm `Content-Disposition: attachment` và `X-Content-Type-Options: nosniff`.
- Tải xuống kiểm tra quyền qua hồ sơ cha trước khi đọc file.

## Nhật ký và dữ liệu cá nhân

- Không log email, mật khẩu, token, nội dung form.
- Audit log chỉ thêm. `AppDbContext` ném lỗi nếu có bản ghi `AuditLog` ở trạng thái Modified hoặc Deleted, và không có endpoint nào sửa hay xóa audit.
