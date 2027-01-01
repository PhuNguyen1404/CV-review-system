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
| Bổ sung kiểm thử truy vấn hàng chờ và đồng thời | Còn các trường hợp lọc hàng chờ chưa loại dữ liệu nhiễu và tranh chấp claim cần kiểm tra lặp lại với PostgreSQL | Có PostgreSQL trong môi trường kiểm thử; hoàn tất cùng các test đã ghi trong kế hoạch cục bộ |
| Chuẩn hóa phản hồi API ít phổ biến | Một số mã 4xx ngoài danh sách chuẩn có thể trả text/plain; controller chưa khai báo đầy đủ response metadata | Khi tích hợp client cần schema lỗi/OpenAPI ổn định cho mọi route |
| Nhật ký append-only ngoài ChangeTracker | Cơ chế hiện tại ngăn sửa/xóa audit qua ChangeTracker của EF Core | Có code truy cập DB bỏ qua EF Core hoặc yêu cầu bảo đảm ở tầng cơ sở dữ liệu |
