---
id: task-011
title: Hoàn thiện README, file .http và ghi nợ kỹ thuật
group: 3
depends_on: [task-008, task-009]
files:
  - README.md
  - src/CvReview.Api/CvReview.Api.http   # new
  - docs/RELIABILITY.md
  - docs/tech-debt.md
model: haiku
risk: low
ui_verify: none
status: todo
---

## Objective
Để một người mới (hoặc một phiên agent mới) dựng được môi trường, chạy app, thử toàn bộ luồng hồ sơ bằng file `.http`
và biết những gì còn để sau.

## Definition of Done
- [ ] `README.md` có các mục: `## Yêu cầu`, `## Cài đặt PostgreSQL và biến CVR_TEST_PG`, `## Chạy ứng dụng`, `## Mailpit`, `## Tài khoản seed`, `## Luồng thử nhanh`, `## Mã lỗi`, `## Tài liệu khác`.
- [ ] `CvReview.Api.http` chạy được từ đầu tới cuối trên app dev mới seed: login student1 → tạo nháp → tải PDF → nộp → login lecturer1 → hàng chờ → claim → approve → login dean1 → claim → approve → xem lịch sử.
- [ ] `docs/RELIABILITY.md` § Outbox ghi đúng giá trị mặc định thực tế trong `src/CvReview.Api/Outbox/OutboxOptions.cs` (đọc file, không chép từ spec).
- [ ] Mọi lệnh trong README đã chạy thử được (trừ cài PostgreSQL/Mailpit).

## Wiring
- Adds: tài liệu và file `.http`; không có code.
- Called from: `CLAUDE.md` (task-012) dẫn tới README và docs.
- Reachable from: mở repo; Visual Studio / VS Code REST Client chạy file `.http`.

## Context
- Nguồn sự thật: code thực tế sau nhóm 1–2 và `plans/scholarship-review/SYSTEM-CONTEXT.md` § HTTP contract. Đọc controller để lấy đúng route và body.
- PostgreSQL: hướng dẫn cài bản Windows (installer chính thức) hoặc `winget install PostgreSQL.PostgreSQL.16`; tạo biến người dùng bằng `[Environment]::SetEnvironmentVariable('CVR_TEST_PG', 'Host=localhost;Port=5432;Username=postgres;Password=<mật khẩu>', 'User')`; mở terminal mới.
- Mailpit: tải bản Windows từ trang phát hành chính thức của Mailpit, chạy `mailpit.exe` → SMTP `localhost:1025`, giao diện `http://localhost:8025`.
- Tài khoản seed (chỉ Development): 5 email `@example.edu` và mật khẩu `Passw0rd!` từ `appsettings.Development.json`; ghi rõ "chỉ cho máy dev".
- `## Mã lỗi`: bảng `code → HTTP status → ý nghĩa` lấy từ `ApiExceptionHandler` thực tế.
- File `.http`: dùng biến `@baseUrl = http://localhost:5080`, `# @name login` và `{{login.response.body.$.accessToken}}`, `{{create.response.body.$.id}}`, `{{…$.rowVersion}}` để nối các bước; phần upload dùng `multipart/form-data` với nội dung PDF tối thiểu nhúng trực tiếp trong body (dòng `%PDF-1.4` rồi `%%EOF`), không tham chiếu file ngoài.
- `docs/tech-debt.md`: thêm dòng nào phát sinh trong lúc thực hiện nhóm 1–3 (đọc `plans/scholarship-review/ISSUES.md` nếu có, các dòng `left`).

## Constraints / Do NOT touch
- Không sửa code trong `src/` ngoài file `.http` mới. Không sửa `CLAUDE.md`.

## Self-check
- Ở gốc repo: `dotnet build CvReview.slnx --nologo` (file `.http` không ảnh hưởng build)
- Đọc lại README: mọi đường dẫn nhắc tới tồn tại (`Test-Path` từng đường dẫn).
