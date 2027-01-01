---
id: task-012
title: Viết knowledge base và harness cho agent
group: 1
depends_on: []
files:
  - CLAUDE.md   # new
  - ARCHITECTURE.md   # new
  - docs/product-specs/scholarship-review.md   # new
  - docs/SECURITY.md   # new
  - docs/RELIABILITY.md   # new
  - docs/design-docs/index.md   # new
  - docs/design-docs/0001-rules-in-entity.md   # new
  - docs/design-docs/0002-optimistic-concurrency.md   # new
  - docs/design-docs/0003-outbox-for-email.md   # new
  - docs/tech-debt.md   # new
  - scripts/init.ps1   # new
model: haiku
risk: low
ui_verify: none
status: done
---

## Objective
Biến repo thành "system of record" cho agent và người: một `CLAUDE.md` ngắn chỉ làm nhiệm vụ định tuyến, các tài liệu
chi tiết nằm riêng theo chủ đề, và một script khởi động/kiểm tra chuẩn. Một phiên mới chỉ cần đọc `CLAUDE.md` và chạy
`scripts/init.ps1` là biết trạng thái và cách làm tiếp.

## Definition of Done
- [x] `CLAUDE.md` ≤ 60 dòng, chỉ gồm các mục ở § Context 1, mọi đường dẫn nó nhắc đến đều tồn tại sau task này (trừ các đường dẫn code do task khác tạo, được ghi rõ).
- [x] `docs/product-specs/scholarship-review.md` chứa đủ 7 quy tắc nghiệp vụ và bảng chuyển trạng thái (nguyên văn nội dung ở § Context 3).
- [x] Mỗi ADR có đủ bốn mục `Context`, `Decision`, `Consequences`, `Status: Accepted`.
- [x] `powershell -NoProfile -ExecutionPolicy Bypass -File scripts/init.ps1 -SkipTests` chạy được khi solution chưa tồn tại: in ra `CvReview.slnx not found` và thoát mã 1, không ném lỗi PowerShell.
- [x] Không lặp lại cùng một quy tắc ở hai tài liệu: tài liệu khác dẫn link tới nơi định nghĩa.

## Wiring
- Adds: tài liệu và `scripts/init.ps1`.
- Called from: `CLAUDE.md` ở gốc repo được Claude Code nạp tự động cho mọi phiên và mọi agent; nó dẫn tới các file còn lại.
- Reachable from: mở repo bằng Claude Code; `scripts/init.ps1` chạy bằng PowerShell.

## Context
Tài liệu viết bằng tiếng Việt, heading tiếng Anh. Lấy sự thật từ `plans/scholarship-review/SYSTEM-CONTEXT.md` (đọc
nó — nó là nguồn), không phát minh thêm.

1. **`CLAUDE.md`** (gốc repo), các mục theo thứ tự:
   - `# CvReview` + một câu mô tả sản phẩm.
   - `## Start here`: 1) đọc `ARCHITECTURE.md`; 2) đọc `docs/product-specs/scholarship-review.md` trước khi đụng tới trạng thái hồ sơ; 3) chạy `powershell -File scripts/init.ps1`; 4) baseline đỏ thì sửa baseline trước; 5) kế hoạch đang chạy nằm ở `plans/<slug>/PLAN.md`, tiến độ ở `plans/<slug>/PROGRESS.md`.
   - `## Commands`: build, format, test, một test class, migration, chạy app (lấy nguyên văn từ SYSTEM-CONTEXT § Per repo › Commands và Running the app).
   - `## Hard rules` (tối đa 8 gạch đầu dòng): quy tắc nghiệp vụ chỉ nằm trong `CvReview.Domain`; controller không truy vấn DbContext; một use case gọi `SaveChangesAsync` đúng một lần; mọi truy vấn hồ sơ qua `VisibleTo`; không `DateTime.Now`, dùng `TimeProvider`; migration đã tạo thì không sửa; không bí mật trong `appsettings.json`; không đánh dấu xong khi chưa chạy `dotnet test` xanh.
   - `## Where things are`: bảng 2 cột (file → nội dung) cho `ARCHITECTURE.md`, `docs/product-specs/`, `docs/SECURITY.md`, `docs/RELIABILITY.md`, `docs/design-docs/`, `docs/tech-debt.md`, `plans/`.
   - `## Feature-workflow host contract`: `Language: Vietnamese`; `Plans root: plans/`; `Write guard: none`; `After merge: update docs/tech-debt.md if something was deferred`.
2. **`ARCHITECTURE.md`**: § System shape (Web API monolith, một PostgreSQL, worker outbox chạy cùng process); § Projects (bảng 4 project, vai trò); § Layer model `Domain ← Data ← Features (use case) ← Controllers` và quy tắc phụ thuộc (chép từ SYSTEM-CONTEXT § Layers); § Cross-cutting (Auth → `src/CvReview.Api/Auth`, lỗi → `src/CvReview.Api/Errors`, thời gian → `TimeProvider`, file → `src/CvReview.Api/Storage`, email → `src/CvReview.Api/Outbox` + `Email`); § Change checklist (sửa file này khi đổi layer; thêm ADR khi đổi quyết định).
3. **`docs/product-specs/scholarship-review.md`**: mục tiêu, vai trò (Student/Lecturer/Dean, ai cũng nộp được hồ sơ), 7 quy tắc nghiệp vụ, bảng chuyển trạng thái, ý nghĩa `Submitted` = "đang chờ người nhận", quyền xem (sinh viên chỉ hồ sơ của mình; Lecturer/Dean xem mọi hồ sơ không còn là nháp), giới hạn tài liệu (pdf/png/jpg/jpeg/docx, ≤ 10 MB, ≤ 10 file), email gửi khi Approved / Rejected / NeedsInfo, phạm vi bản đầu và "làm sau". Quy tắc và bảng chép từ SYSTEM-CONTEXT § Domain methods, diễn đạt cho người đọc nghiệp vụ.
4. **`docs/SECURITY.md`**: JWT (cách cấu hình khóa qua biến môi trường `Jwt__SigningKey`), quyền theo vai trò + quyền theo dữ liệu (404 cho hồ sơ người khác), file tải lên, rate limit đăng nhập, audit chỉ thêm, không log PII. Nguồn: SYSTEM-CONTEXT § Review standards.
5. **`docs/RELIABILITY.md`**: mã lỗi và ánh xạ HTTP (bảng từ SYSTEM-CONTEXT § HTTP contract), `rowVersion`/409, transaction một lần, outbox: lease, backoff, MaxAttempts (ghi "chi tiết ở nhóm 3"), cách đọc log theo `traceId`.
6. **`docs/design-docs/`**: `index.md` liệt kê 3 ADR; `0001-rules-in-entity.md` (quy tắc trong entity, không ở controller — test domain không cần DB); `0002-optimistic-concurrency.md` (ít khi hai người sửa cùng hồ sơ, phát hiện xung đột rẻ hơn khóa; xmin làm rowVersion; trả 409); `0003-outbox-for-email.md` (gửi trong request thì lỗi/chậm ảnh hưởng việc duyệt, gửi trước khi lưu có thể báo sai; outbox trong cùng transaction + worker). Thêm một đoạn "Vì sao không tách microservice" vào 0003: quy mô nhỏ, một database giữ transaction đơn giản.
7. **`docs/tech-debt.md`**: bảng `Item | Vì sao hoãn | Điều kiện để làm`: giao diện cấu hình quy trình; lưu file trên cloud; email thật; dashboard và hạn xử lý; trả lại hồ sơ đã nhận; dọn file mồ côi khi xóa file lỗi.
8. **`scripts/init.ps1`** (PowerShell 5.1 tương thích, `param([switch]$SkipTests)`, `$ErrorActionPreference = 'Stop'`):
   - `Set-Location` về thư mục cha của `$PSScriptRoot`; in `==> Repo root: <path>`.
   - Không có `CvReview.slnx` → `Write-Host "CvReview.slnx not found"`; `exit 1`.
   - `dotnet tool restore`, `dotnet restore CvReview.slnx`, `dotnet build CvReview.slnx --nologo --no-restore`; mỗi lệnh kiểm `$LASTEXITCODE` và `exit $LASTEXITCODE` nếu khác 0.
   - Nếu không `-SkipTests`: biến `CVR_TEST_PG` rỗng → in hướng dẫn đặt biến (ví dụ `Host=localhost;Port=5432;Username=postgres;Password=...`) và `exit 2`; ngược lại chạy `dotnet test CvReview.slnx --nologo --no-build`.
   - Cuối cùng in lệnh chạy app: `dotnet run --project src/CvReview.Api` và `http://localhost:5080/swagger`.

## Rules for this task
- Tài liệu nói sự thật của bản đầu, không hứa tính năng chưa có trong plan.
- Đường dẫn trong tài liệu là đường dẫn tương đối từ gốc repo.

## Constraints / Do NOT touch
- Không sửa `README.md` (task-011 làm), không sửa file nào trong `plans/`.
- Không tạo `AGENTS.md`, `feature_list.json`, `claude-progress.md`: vai trò của chúng đã do `CLAUDE.md`, `plans/<slug>/PLAN.md` + `testcases.md` và `PROGRESS.md` đảm nhận.

## Self-check
- Ở gốc repo: `powershell -NoProfile -ExecutionPolicy Bypass -File scripts/init.ps1 -SkipTests` (trước task-001: mong đợi `CvReview.slnx not found`, exit 1; sau task-001: build xanh)
- Ở gốc repo: `(Get-Content CLAUDE.md | Measure-Object -Line).Lines` ≤ 60
