# Bảo mật

Nguồn quy tắc: các mã BE-1 đến BE-10 và C-30, C-31 trong `plans/scholarship-review/SYSTEM-CONTEXT.md` (§ Review standards).

## Xác thực (JWT)

- Đăng nhập: `POST /api/auth/login` với `{email, password}`. Response gồm `accessToken` và `refreshToken` (xem [Phiên và refresh token](#phiên-và-refresh-token)). Token JWT được kiểm tra chữ ký, issuer, audience và hạn, với ClockSkew 30 giây.
- Khóa ký đọc từ biến môi trường `Jwt__SigningKey`. Khóa phải dài ít nhất 32 byte, và được kiểm tra khi khởi động; thiếu hoặc ngắn thì ứng dụng không chạy.
- Khóa dev nằm trong `appsettings.Development.json`, ghi rõ "DEV ONLY". Không đặt khóa thật hay mật khẩu thật trong `appsettings.json`.
- Mật khẩu băm bằng `PasswordHasher<User>` của ASP.NET Core Identity.
- Rate limit theo IP trên `POST /api/auth/login`. Sai email và sai mật khẩu trả cùng một 401 `invalid_credentials`, để không lộ tài khoản nào tồn tại. Tài khoản bị vô hiệu (`users.is_active = false`) đăng nhập cũng nhận đúng 401 `invalid_credentials` đó.
- Đăng nhập đúng mật khẩu có thể trả 409 `concurrency_conflict` khi tài khoản đang bị các request khác ghi liên tục (hiếm, ví dụ nhiều lần đăng nhập song song). Khi đó không phiên nào được tạo. `retryable` vẫn là `false` như mọi `concurrency_conflict` ([RELIABILITY](RELIABILITY.md#xung-đột-đồng-thời)): client không tự gửi lại, người dùng bấm đăng nhập lại.
- Token mang các claim `sub`, `role`, `auth_version` (giá trị `users.auth_version` lúc đăng nhập) và `sid` (id của phiên, `auth_sessions.id`). Thiếu hoặc đọc không được một claim nào thì 401 `unauthorized`.
- Thu hồi token ([ADR 0004](design-docs/0004-jwt-revocation-auth-version.md)) và phiên ([ADR 0005](design-docs/0005-refresh-token-rotation.md)): mỗi request có token hợp lệ đọc lại từ database, trong một truy vấn, `is_active`, `role` và `auth_version` của người dùng cùng trạng thái của phiên `sid`. Tài khoản bị vô hiệu (`is_active = false`), đã bị xóa, role khác, `auth_version` khác, hoặc phiên đã thu hồi hay hết hạn thì 401 `unauthorized`. Database không trả lời được thì request là 500 `internal_error`, không bao giờ được cho qua.
- Đổi role, mật khẩu hay trạng thái vô hiệu (`is_active`) phải đi qua `User.ChangeRole`, `User.ChangePasswordHash`, `User.Deactivate`, `User.Activate`: các hàm này tăng `auth_version`, nên mọi token cũ hết hiệu lực ngay. Đổi thẳng `password_hash` trong database mà không tăng `auth_version` thì token cũ vẫn chạy đến khi hết hạn.
- Sau khi triển khai thay đổi này, mọi token phát ra trước đó (không có `auth_version` hoặc `sid`) nhận 401: người dùng phải đăng nhập lại.

### Khóa đăng nhập

- Số lần và thời gian lấy từ `Auth:Lockout:MaxFailedAttempts` (mặc định 5, từ 1 đến 100), `Auth:Lockout:FailureWindowMinutes` (mặc định 15, từ 1 đến 1440) và `Auth:Lockout:LockoutMinutes` (mặc định 15, từ 1 đến 1440). Giá trị ngoài khoảng thì ứng dụng không khởi động.
- Sai mật khẩu được đếm từ lần sai đầu tiên trong cửa sổ `FailureWindowMinutes`; đủ số lần thì tài khoản bị khóa tạm `LockoutMinutes` phút. Hết cửa sổ mà chưa đủ số lần thì bộ đếm bắt đầu lại. Đang bị khóa thì lần thử thêm không kéo dài khóa. Đăng nhập đúng sẽ xóa bộ đếm.
- Tài khoản đang khóa, email không tồn tại, sai mật khẩu và tài khoản bị vô hiệu đều nhận cùng một 401 `invalid_credentials` với cùng nội dung (chỉ khác `traceId`). Mọi trường hợp vẫn chạy kiểm tra mật khẩu để thời gian phản hồi giống nhau.
- Khóa tạm không tăng `auth_version` và không thu hồi phiên: access token và refresh token đang có vẫn dùng được. Chỉ đăng nhập bị chặn.
- Rate limit theo IP trên login (`RateLimiting:LoginPermitPerMinute`) vẫn áp dụng song song với khóa theo tài khoản.

### Phiên và refresh token

- Mỗi lần đăng nhập tạo một phiên. Access token sống 15 phút (`Jwt:AccessTokenMinutes`) và mang claim `sid`.
- Refresh token là 43 ký tự base64url từ 32 byte của `RandomNumberGenerator`. Server chỉ lưu SHA-256 dạng hex của token, không lưu token thô ở cột, log hay thông báo lỗi nào.
- `POST /api/auth/refresh` với `{refreshToken}`, không cần access token, có rate limit `refresh` theo IP (`RateLimiting:RefreshPermitPerMinute`, mặc định 30 mỗi phút). Thành công thì trả 200 với cặp token mới; refresh token vừa dùng không dùng lại được.
- Mỗi refresh token chỉ dùng một lần: mỗi lần refresh thành công thì xoay vòng, token mới thuộc cùng phiên.
- Hạn phiên là tuyệt đối: `Auth:Sessions:RefreshTokenDays` (mặc định 14, từ 1 đến 90) tính từ lúc đăng nhập. Xoay vòng không gia hạn. Hết hạn thì phải đăng nhập lại.
- Dùng lại một refresh token đã xoay vòng thì thu hồi cả phiên (lý do `reuse_detected`); mọi access token của phiên đó mất hiệu lực ngay.
- Mọi refresh thất bại (sai định dạng, không tồn tại, đã dùng, phiên đã thu hồi hoặc hết hạn, tài khoản bị vô hiệu) đều trả 401 `invalid_refresh_token`, không cho biết lý do cụ thể. Phiên còn dùng được nhưng tài khoản bị vô hiệu hoặc đổi `auth_version` thì phiên bị thu hồi (lý do `auth_state_changed`).
- Không có grace period: client mất response của một lần refresh thì token mới không nhận được, token cũ đã dùng, và client phải đăng nhập lại.
- Hai refresh cùng một token: chỉ khi cả hai request đọc token trước lúc một bên lưu xong thì đúng một request thành công, request kia nhận 401 `invalid_refresh_token` và phiên vẫn còn. Request trùng đến sau khi bên kia đã lưu thì gặp token đã xoay vòng, bị coi là dùng lại, và phiên bị thu hồi (`reuse_detected`). Vì vậy client phải gom refresh thành một request tại một thời điểm (single-flight) và không gửi lại token đã gửi.
- Rủi ro đã biết: nếu lần lưu việc thu hồi do dùng lại gặp xung đột với một thay đổi khác trên cùng phiên, request đó vẫn nhận 401 nhưng việc thu hồi bị mất; phiên chỉ bị thu hồi ở lần dùng lại sau.
- Mỗi người dùng có tối đa `Auth:Sessions:MaxActiveSessionsPerUser` phiên (mặc định 10, từ 1 đến 100) chưa thu hồi và chưa hết hạn. Đăng nhập khi đã đủ thì thu hồi phiên cũ nhất (lý do `session_limit`).
- `POST /api/auth/logout` với `{refreshToken}` và access token: thu hồi phiên của refresh token đó, trả 204. Luôn 204, kể cả token lạ hoặc token của người khác (khi đó không làm gì); ngoại lệ duy nhất là xung đột ghi hai lần liên tiếp, trả 409 `concurrency_conflict` (`retryable` = `false`). Access token của phiên bị thu hồi mất hiệu lực ngay.
- `POST /api/auth/logout-all` với access token, không body: thu hồi mọi phiên còn hiệu lực của người dùng, trả 204. Nếu gặp xung đột ghi thì trả 409 `concurrency_conflict` (`retryable` = `false`) và không gì thay đổi; người dùng gọi lại.

## Quyền truy cập

- **Theo vai trò**: mọi controller yêu cầu `[Authorize]`, trừ login và refresh. Endpoint của người duyệt thêm `[Authorize(Roles = "Lecturer,Dean")]`. Role không xác định bị từ chối.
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
