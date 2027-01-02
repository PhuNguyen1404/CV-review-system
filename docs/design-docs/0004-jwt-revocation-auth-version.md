# ADR 0004: Thu hồi JWT bằng `auth_version` kiểm tra mỗi request

## Context

JWT tự chứa: khi đã ký, token còn hiệu lực đến khi hết hạn, dù người dùng đã bị khóa, bị đổi role hay đã đổi mật khẩu.
Với một hệ thống duyệt hồ sơ, điều đó có nghĩa một giảng viên vừa bị chuyển role hay một tài khoản vừa bị khóa vẫn
đọc và duyệt được hồ sơ cho đến hết thời hạn token. Kế hoạch `plans/cvreview-next-capabilities/PLAN.md` (giả định 5)
yêu cầu mọi đổi role, khóa tài khoản hay thu hồi phiên phải có hiệu lực ngay, không chờ token hết hạn.

Các cách đã cân nhắc:

- Token ngắn hạn kèm refresh token: vẫn còn một khoảng trễ bằng thời hạn access token, và cần thêm luồng refresh.
- Danh sách token bị thu hồi (deny list theo `jti`): phải lưu từng token, dọn khi hết hạn, và vẫn cần một truy vấn mỗi request.
- Một số phiên bản trên mỗi người dùng: một cột, không cần lưu token, thu hồi mọi token của người đó bằng một lần tăng số.

## Decision

- Bảng `users` có thêm `is_active` (mặc định `true`) và `auth_version` (mặc định `0`).
- Khi đăng nhập, token mang claim `auth_version` bằng giá trị hiện tại trong database. Tài khoản bị khóa không đăng
  nhập được (401 `invalid_credentials`, giống sai mật khẩu).
- Khi token đã qua kiểm tra chữ ký, issuer, audience và hạn, `JwtBearerEvents.OnTokenValidated` đọc `sub`, `role`,
  `auth_version` rồi gọi `IAuthTokenStateValidator`. Bản cài đặt `DatabaseAuthTokenStateValidator` đọc `is_active`,
  `role`, `auth_version` của người dùng bằng một truy vấn. Token chỉ được nhận khi tài khoản tồn tại, đang hoạt động,
  cùng role và cùng `auth_version`; ngược lại 401 `unauthorized`.
- Quy tắc tăng `auth_version` nằm trong entity `User` ([ADR 0001](0001-rules-in-entity.md)): `ChangeRole`,
  `ChangePasswordHash`, `Deactivate`, `Activate` tăng một khi trạng thái thật sự đổi.

## Consequences

- Mỗi request có xác thực tốn thêm một truy vấn theo khóa chính vào `users`. Chấp nhận được ở quy mô hiện tại; nếu
  thành điểm nghẽn thì có thể thêm cache ngắn hạn, đổi lại một khoảng trễ khi thu hồi.
- Database không trả lời được thì request có token là 500 `internal_error`; token không bao giờ được cho qua khi chưa
  kiểm tra được.
- Khóa tài khoản, đổi role hay đổi mật khẩu có hiệu lực ngay với mọi token đã phát.
- Mọi thay đổi role, mật khẩu, trạng thái khóa phải đi qua các hàm của `User`; sửa thẳng `password_hash` trong database
  mà không tăng `auth_version` thì không thu hồi được token cũ.
- Token phát trước khi triển khai không có `auth_version` nên nhận 401 sau khi triển khai: mọi người dùng đăng nhập lại
  một lần.
- Chi tiết vận hành: [docs/SECURITY.md](../SECURITY.md#xác-thực-jwt).

## Status

Status: Accepted
