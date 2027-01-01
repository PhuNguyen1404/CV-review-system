---
id: task-013
title: Viết lưu file cục bộ và danh sách loại file cho phép
group: 1
depends_on: [task-001]
files:
  - src/CvReview.Api/Storage/IFileStorage.cs   # new
  - src/CvReview.Api/Storage/LocalFileStorage.cs   # new
  - src/CvReview.Api/Storage/FileTypes.cs   # new
  - src/CvReview.Api/Storage/StorageOptions.cs   # new
  - tests/CvReview.Api.Tests/Storage/LocalFileStorageTests.cs   # new
  - tests/CvReview.Api.Tests/Storage/FileTypesTests.cs   # new
model: haiku
risk: high
ui_verify: none
status: done
---

## Objective
Lưu tài liệu tải lên vào một thư mục trên đĩa với tên ngẫu nhiên, không bao giờ dùng tên người dùng gửi, và một danh
sách duy nhất các loại file được phép kèm magic bytes để kiểm nội dung.

## Definition of Done
- [x] TC-49: `LocalFileStorageTests` — Save rồi OpenRead trả đúng bytes; Delete xong OpenRead trả `null`; Delete file không tồn tại không ném lỗi; `SaveAsync`/`OpenRead`/`Delete` với tên `../x.pdf`, `a/b.pdf`, `a\b.pdf`, `C:\x.pdf`, `abc.pdf`, `<32 hex>.exe` ném `ArgumentException`; `SaveAsync` hai lần cùng tên ném `IOException`, file đầu giữ nguyên.
- [x] `SaveAsync` lỗi giữa chừng (stream nguồn ném exception) → không để lại file dở (test với stream ném lỗi sau 4 byte).
- [x] `FileTypesTests`: `.pdf` với `%PDF-` khớp; `.PDF` (hoa) được nhận; `.png` với 8 byte PNG khớp; `.jpg`/`.jpeg` với `FF D8 FF` khớp; `.docx` với `50 4B 03 04` khớp; `.pdf` với `MZ` không khớp; `.exe`, `""`, `.pdf.exe` → `TryGet` false.
- [x] `NewStoredFileName(".PDF")` trả 32 ký tự hex thường + `.pdf`, khớp mẫu của `LocalFileStorage`; hai lần gọi trả hai tên khác nhau.

## Wiring
- Adds: `IFileStorage`, `LocalFileStorage`, `FileTypes`, `FileTypeInfo`, `StorageOptions`.
- Called from: task-004 đăng ký `IFileStorage` và `StorageOptions` trong `InfrastructureSetup`; task-006 dùng khi tải lên/tải xuống.
- Reachable from: `POST /api/applications/{id}/documents` (task-006).

## Context
- Namespace `CvReview.Api.Storage`. Shape đúng SYSTEM-CONTEXT § Shared names.
- `FileTypes` là nơi **duy nhất** định nghĩa loại file (C-26): `.pdf` → `application/pdf`, chữ ký `%PDF-` (`25 50 44 46 2D`); `.png` → `image/png`, `89 50 4E 47 0D 0A 1A 0A`; `.jpg` và `.jpeg` → `image/jpeg`, `FF D8 FF`; `.docx` → `application/vnd.openxmlformats-officedocument.wordprocessingml.document`, `50 4B 03 04`. `TryGet` so phần mở rộng không phân biệt hoa thường, phải bắt đầu bằng `.`. `HeaderBytes = 8`.
- `LocalFileStorage(string rootDirectory)`: `rootDirectory` phải là đường dẫn tuyệt đối (`Path.IsPathFullyQualified`, không thì `ArgumentException`); tạo thư mục nếu chưa có. Tên lưu hợp lệ khớp regex `^[0-9a-f]{32}\.(pdf|png|jpg|jpeg|docx)$` (dùng `[GeneratedRegex]`); sai → `ArgumentException("Invalid stored file name.", nameof(storedFileName))`. Đường dẫn = `Path.Combine(root, storedFileName)`, sau đó kiểm thêm `Path.GetFullPath(path).StartsWith(root + Path.DirectorySeparatorChar)` (phòng thủ hai lớp, BE-10).
- `SaveAsync`: mở `FileMode.CreateNew`, `FileShare.None`, copy bằng `CopyToAsync(stream, ct)`; exception trong lúc copy → đóng file, xóa file dở, `throw;`.
- `OpenRead`: không có file → `null`; có → `FileStream` đọc, `FileShare.Read`, `useAsync: true`.
- `Delete`: `File.Delete` (không có thì thôi).
- `NewStoredFileName(string extension)`: `FileTypes.TryGet` false → `ArgumentException`; trả `$"{Guid.NewGuid():N}{info.Extension}"` với extension chuẩn hóa chữ thường.
- `StorageOptions`: `public const string SectionName = "Storage"; public string RootPath { get; set; } = ""; public long MaxFileBytes { get; set; } = 10 * 1024 * 1024;`.
- Test dùng thư mục `Path.Combine(Path.GetTempPath(), "cvr-storage-tests", Guid.NewGuid().ToString("N"))` và xóa trong `Dispose`.

## Constraints / Do NOT touch
- Không đăng ký DI ở đây (task-004 làm). Không sửa `Program.cs`.

## Self-check
- Ở gốc repo: `dotnet build src/CvReview.Api --nologo`
- Ở gốc repo: `dotnet test tests/CvReview.Api.Tests --nologo --filter "FullyQualifiedName~CvReview.Api.Tests.Storage"`
- Ở gốc repo: `dotnet format CvReview.slnx --include src/CvReview.Api/Storage tests/CvReview.Api.Tests/Storage --verify-no-changes`
