# ADR 0005: Refresh token xoay vòng và phiên có `sid`

## Context

[ADR 0004](0004-jwt-revocation-auth-version.md) thu hồi access token bằng `auth_version` được kiểm tra mỗi request, nhưng
mỗi token vẫn sống đến khi hết hạn, và không có cách nào thu hồi riêng một lần đăng nhập. Hệ thống cần ba điều: access
token ngắn để giới hạn thời gian dùng một token bị lộ; một cách giữ đăng nhập mà không phải gửi mật khẩu lại; và đăng xuất
có hiệu lực ngay trên đúng thiết bị đăng xuất. Dùng `auth_version` cho việc đăng xuất sẽ đăng xuất mọi thiết bị của người
dùng, nên cần một khái niệm phiên riêng.

Các cách đã cân nhắc:

- Refresh token là JWT tự chứa: không thu hồi được nếu không lưu trạng thái ở server.
- Danh sách chặn theo `jti` của access token: phải lưu từng access token và vẫn cần kiểm tra mỗi request; logout vẫn
  không gắn với một phiên.
- Refresh token ngẫu nhiên, chỉ lưu hash, gắn với một phiên và xoay vòng mỗi lần dùng: được chọn.

## Decision

- Mỗi lần đăng nhập tạo một phiên (`auth_sessions`) cùng một refresh token. Server chỉ lưu hash của refresh token.
- Mỗi lần refresh, token cũ được đánh dấu đã dùng và token mới thuộc cùng phiên. Phiên có hạn tuyệt đối, không gia hạn
  khi xoay vòng.
- Dùng lại một refresh token đã xoay vòng được coi là token đã bị lộ: thu hồi cả phiên.
- Access token mang claim `sid`. Mỗi request kiểm phiên trong cùng truy vấn kiểm người dùng của ADR 0004; phiên đã thu hồi
  hoặc hết hạn thì access token không còn hiệu lực.
- Số phiên hoạt động của mỗi người có trần; đăng nhập khi đã đủ thì phiên cũ nhất bị thu hồi.
- Con số (thời hạn, trần, rate limit) và hành vi chi tiết nằm trong [SECURITY, mục Phiên và refresh token](../SECURITY.md#phiên-và-refresh-token).
  ADR này không lặp lại chúng.

## Consequences

- Mỗi request có token vẫn chỉ một truy vấn tới database: kiểm phiên được gộp vào truy vấn kiểm người dùng của ADR 0004.
- Không có grace period. Client mất response của một lần refresh thì token mới không nhận được và token cũ đã dùng, nên phải
  đăng nhập lại. Không có cửa sổ nào để token cũ còn dùng được, đổi lại trải nghiệm kém khi mạng chập chờn.
- Đăng xuất một thiết bị không ảnh hưởng thiết bị khác; `logout-all` mới thu hồi mọi phiên.
- Hai refresh cùng một token: chỉ khi cả hai đọc token trước lúc một bên lưu xong thì một request thắng, request kia nhận
  401 `invalid_refresh_token`, không ghi gì, và phiên còn nguyên. Request trùng đến sau khi bên thắng đã lưu thì gặp token
  đã xoay vòng, bị coi là dùng lại và làm thu hồi phiên (`reuse_detected`). Client vì vậy phải gom refresh thành một
  request tại một thời điểm (single-flight).
- Rủi ro đã biết: nếu lần lưu việc thu hồi do dùng lại gặp xung đột với một thay đổi khác trên cùng phiên, request đó vẫn
  nhận 401 nhưng việc thu hồi bị mất, cho tới lần dùng lại sau.
- Token phát trước khi triển khai (không có `sid`) nhận 401, nên mọi người dùng phải đăng nhập lại một lần, giống ADR 0004.
- Bảng phiên và refresh token tăng theo số lần đăng nhập; việc dọn dòng hết hạn được ghi trong [nợ kỹ thuật](../tech-debt.md).

## Status

Status: Accepted
