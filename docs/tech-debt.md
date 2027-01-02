# Nợ kỹ thuật và việc đã hoãn

Ghi lại những gì đã quyết định làm sau. Khi xong một mục thì xóa dòng khỏi bảng. Sau mỗi lần merge, nếu có việc bị hoãn thì cập nhật bảng này.

| Item | Vì sao hoãn | Điều kiện để làm |
|---|---|---|
| Giao diện cấu hình quy trình | Bản đầu chỉ có 1 loại hồ sơ với 2 bước duyệt tạo sẵn | Có loại hồ sơ thứ hai hoặc cần đổi bước duyệt mà không sửa code |
| Lưu file trên cloud | Bản đầu lưu file trên ổ đĩa cục bộ, đủ để chạy và demo | Cần chạy nhiều máy chủ hoặc cần lưu trữ lâu dài ngoài máy chủ |
| SMTP production | Email trạng thái đã đi qua outbox và SMTP; môi trường phát triển có thể dùng Mailpit | Có tài khoản SMTP production, thông tin xác thực an toàn và quyết định gửi cho người dùng thật |
| Dashboard và hạn xử lý | Ngoài phạm vi bản đầu, bản đầu chỉ có danh sách và bộ lọc | Người duyệt cần thấy hồ sơ quá hạn hoặc tổng quan số liệu |
| Trả lại hồ sơ đã nhận | Nằm ngoài bảng chuyển trạng thái của bản đầu | Có yêu cầu nghiệp vụ và bổ sung dòng vào bảng chuyển trạng thái |
| Dọn file mồ côi khi xóa file lỗi | Khi xóa file trên đĩa thất bại, bản đầu chỉ ghi log | Có bằng chứng file mồ côi tích lũy, cần job dọn định kỳ |
| Chuyển tiếp IP client qua reverse proxy | Rate limit hiện dựa trên địa chỉ IP mà ứng dụng nhìn thấy | Đặt API sau reverse proxy và cần giới hạn theo IP client thực |
| Phân trang/quan sát dữ liệu lịch sử lớn | Lịch sử trả tối đa 500 dòng cũ nhất, không báo còn dữ liệu; hàng chờ chưa có index theo `updated_at` | Có nhu cầu xem tiếp lịch sử hoặc dữ liệu đủ lớn để cần index hàng chờ |
| Một số kiểm tra và chuẩn hóa còn trùng lặp | Bộ giới hạn độ dài được khai báo ở nhiều nơi; `Review.Normalize` lặp logic với `AuditLog` | Khi sửa quy tắc liên quan hoặc phát sinh lỗi không đồng nhất |
| Làm cho kiểm thử tranh chấp nhận hồ sơ xác định hơn | TC-75 gửi hai request đồng thời nhưng chưa đồng bộ hóa để bảo đảm hai transaction chồng lấn | Khi cần kiểm chứng chắc chắn đường đua ở tầng cơ sở dữ liệu |
| Chuẩn hóa phản hồi API ít phổ biến | Một số mã 4xx ngoài danh sách chuẩn có thể trả text/plain; controller chưa khai báo đầy đủ response metadata | Khi tích hợp client cần schema lỗi/OpenAPI ổn định cho mọi route |
| Nhật ký append-only ngoài ChangeTracker | Cơ chế hiện tại ngăn sửa/xóa audit qua ChangeTracker của EF Core | Có code truy cập DB bỏ qua EF Core hoặc yêu cầu bảo đảm ở tầng cơ sở dữ liệu |
| Dọn `auth_sessions` và `refresh_tokens` đã hết hạn | Phiên hết hạn hoặc đã thu hồi vẫn nằm trong bảng; truy vấn vẫn đúng nhưng bảng lớn dần. `RefreshUseCase` nạp mọi token của phiên (`Include(Tokens)`), nên số dòng đọc mỗi lần refresh tăng theo số lần xoay vòng của phiên | Bảng phiên và refresh token đủ lớn để ảnh hưởng truy vấn, refresh chậm đi ở phiên xoay vòng nhiều lần, hoặc cần job dọn định kỳ |
| MFA (xác thực nhiều yếu tố) | Cần quyết định sản phẩm và phương thức (TOTP, email, ...) trước khi thiết kế | Có quyết định sản phẩm về MFA và phương thức được chọn |
| Trần phiên có thể vượt 1 khi hai lần đăng nhập song song | Kiểm trần và thêm phiên không khóa dòng người dùng, nên hai lần đăng nhập song song của cùng một người có thể cùng thấy còn chỗ | Cần trần nghiêm ngặt: khi đó khóa dòng người dùng khi đăng nhập, hoặc kiểm số phiên ở tầng cơ sở dữ liệu |
| DB lỗi lúc kiểm token → 500 | Mỗi request có token đều gọi DB để kiểm phiên và tài khoản; DB không trả lời thì request là 500 `internal_error`, không được cho qua ([ADR 0004](design-docs/0004-jwt-revocation-auth-version.md)) | DB không ổn định hoặc lỗi 500 do kiểm token đo được; khi đó cân nhắc cache ngắn hạn, đổi lại khoảng trễ khi thu hồi |
