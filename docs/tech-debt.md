# Nợ kỹ thuật và việc đã hoãn

Ghi lại những gì đã quyết định làm sau. Khi xong một mục thì xóa dòng khỏi bảng. Sau mỗi lần merge, nếu có việc bị hoãn thì cập nhật bảng này.

| Item | Vì sao hoãn | Điều kiện để làm |
|---|---|---|
| Giao diện cấu hình quy trình | Bản đầu chỉ có 1 loại hồ sơ với 2 bước duyệt tạo sẵn | Có loại hồ sơ thứ hai hoặc cần đổi bước duyệt mà không sửa code |
| Lưu file trên cloud | Bản đầu lưu file trên ổ đĩa cục bộ, đủ để chạy và demo | Cần chạy nhiều máy chủ hoặc cần lưu trữ lâu dài ngoài máy chủ |
| Email thật | Bản đầu dùng email giả lập, xem bằng Mailpit | Có tài khoản SMTP thật và quyết định gửi cho người dùng thật |
| Dashboard và hạn xử lý | Ngoài phạm vi bản đầu, bản đầu chỉ có danh sách và bộ lọc | Người duyệt cần thấy hồ sơ quá hạn hoặc tổng quan số liệu |
| Trả lại hồ sơ đã nhận | Nằm ngoài bảng chuyển trạng thái của bản đầu | Có yêu cầu nghiệp vụ và bổ sung dòng vào bảng chuyển trạng thái |
| Dọn file mồ côi khi xóa file lỗi | Khi xóa file trên đĩa thất bại, bản đầu chỉ ghi log | Có bằng chứng file mồ côi tích lũy, cần job dọn định kỳ |
