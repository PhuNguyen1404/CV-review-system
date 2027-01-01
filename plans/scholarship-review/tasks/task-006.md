---
id: task-006
title: Thêm tải lên, tải xuống, xóa tài liệu và nộp hồ sơ
group: 1
depends_on: [task-004]
files:
  - src/CvReview.Api/Features/Documents/DocumentsController.cs   # new
  - src/CvReview.Api/Features/Documents/UploadDocumentUseCase.cs   # new
  - src/CvReview.Api/Features/Documents/DownloadDocumentUseCase.cs   # new
  - src/CvReview.Api/Features/Documents/DeleteDocumentUseCase.cs   # new
  - src/CvReview.Api/Features/Workflow/WorkflowController.cs   # new
  - src/CvReview.Api/Features/Workflow/SubmitApplicationUseCase.cs   # new
  - tests/CvReview.Api.Tests/Infrastructure/ApplicationFlow.cs   # new
  - tests/CvReview.Api.Tests/Infrastructure/FailingSaveInterceptor.cs   # new
  - tests/CvReview.Api.Tests/Documents/UploadDocumentTests.cs   # new
  - tests/CvReview.Api.Tests/Documents/DownloadDeleteDocumentTests.cs   # new
  - tests/CvReview.Api.Tests/Documents/DocumentAccessTests.cs   # new
  - tests/CvReview.Api.Tests/Workflow/SubmitApplicationTests.cs   # new
model: sonnet
risk: high
ui_verify: none
status: needs-human
---

## Objective
Cho người nộp tải tài liệu lên (giới hạn loại, dung lượng, số lượng, tên lưu ngẫu nhiên), tải xuống, xóa, và nộp hồ
sơ sang bước 1. File chỉ tồn tại trên đĩa khi bản ghi DB đã lưu; người khác không chạm được vào tài liệu.

## Definition of Done
- [ ] TC-60, TC-61, TC-62, TC-68 xanh trong `UploadDocumentTests`.
- [ ] TC-59, TC-64, TC-65 xanh trong `DownloadDeleteDocumentTests`.
- [ ] TC-63 xanh trong `DocumentAccessTests`.
- [ ] TC-66, TC-67 xanh trong `SubmitApplicationTests`.
- [ ] Sau mọi lần tải lên bị từ chối (TC-61, TC-62, TC-68), `Directory.GetFiles(factory.StorageRoot)` không có file mới.

## Wiring
- Adds: `DocumentsController` (3 action), `WorkflowController` (action `submit`), 4 use case.
- Called from: routing controller. Không sửa `Program.cs`.
- Reachable from: `POST /api/applications/{id}/documents`, `GET /api/applications/{id}/documents/{documentId}/content`, `DELETE /api/applications/{id}/documents/{documentId}`, `POST /api/applications/{id}/submit`.

## Context
**Tải lên — `UploadDocumentUseCase.ExecuteAsync(long id, IFormFile? file, CancellationToken ct)` → `DocumentDto`**, theo đúng thứ tự (kiểm rẻ trước, chạm đĩa sau cùng):
1. `file` null hoặc `Length == 0` → `ApiException(422, empty_file, "A non-empty file is required.")`.
2. `Length > StorageOptions.MaxFileBytes` → `ApiException(413, file_too_large, "File exceeds the size limit.")`.
3. Tên gốc = `Path.GetFileName(file.FileName)`, bỏ ký tự điều khiển (`char.IsControl`), `Trim()`; rỗng hoặc > 255 ký tự → `DomainException(invalid_input, "Invalid file name.")`.
4. `FileTypes.TryGet(Path.GetExtension(tên))` false → `ApiException(422, unsupported_file_type, "File type is not allowed.")`.
5. Đọc tối đa `FileTypes.HeaderBytes` byte đầu bằng một `file.OpenReadStream()` riêng (`ReadAtLeastAsync(buffer, HeaderBytes, throwOnEndOfStream: false, ct)`); `!MatchesSignature` → cùng lỗi `unsupported_file_type`. `ContentType` lưu = `info.ContentType`, **không** dùng `file.ContentType` của client.
6. `loader.GetForChangeAsync(id, null, includeDocuments: true, ct)`.
7. `storedName = LocalFileStorage.NewStoredFileName(info.Extension)`; `doc = app.AddDocument(user.Id, tên, storedName, info.ContentType, file.Length, now)` — quy tắc domain (trạng thái, chủ hồ sơ, tối đa 10) chạy **trước** khi ghi đĩa.
8. `await using var s = file.OpenReadStream(); await storage.SaveAsync(storedName, s, ct);`
9. `try { await db.SaveChangesAsync(ct); } catch { storage.Delete(storedName); throw; }` (C-7). Log `Information` "Document {DocumentId} uploaded to application {ApplicationId}".
10. Trả `DocumentDto.From(doc)`.

Việc thêm tài liệu cập nhật `UpdatedAt` của hồ sơ nên `xmin` đổi: một lần nộp đang dùng rowVersion cũ sẽ bị 409.

**Tải xuống — `DownloadDocumentUseCase.ExecuteAsync(long id, long documentId, ct)`** → `record DownloadResult(Stream Content, string ContentType, string FileName)`: hồ sơ phải nằm trong `db.Applications.AsNoTracking().VisibleTo(user)` (không → 404 `not_found`); tài liệu `Id == documentId && ApplicationId == id` (không → 404 `not_found`); `storage.OpenRead` null → log `Error` "Stored file missing for document {DocumentId}" rồi `ApiException(404, file_missing, "The file is no longer available.")`. Controller trả `File(result.Content, result.ContentType, result.FileName)` (ASP.NET đặt `Content-Disposition: attachment`; header `nosniff` đã có toàn cục).

**Xóa — `DeleteDocumentUseCase.ExecuteAsync(long id, long documentId, ct)`**: `loader.GetForChangeAsync(id, null, true, ct)` → `doc = app.RemoveDocument(user.Id, documentId, now)` → `SaveChangesAsync` → `try { storage.Delete(doc.StoredFileName); } catch (IOException or UnauthorizedAccessException ex) { log Warning kèm DocumentId; }` (file mồ côi chấp nhận được, đã ghi trong tech-debt). 204.

**Nộp — `SubmitApplicationUseCase.ExecuteAsync(long id, RowVersionRequest r, ct)`** → `ApplicationStateDto`: `loader.GetForChangeAsync(id, r.RowVersion, includeDocuments: true, ct)`; bước đầu = `WorkflowSteps` cùng `ApplicationTypeId`, `OrderBy(StepOrder)`, `FirstOrDefaultAsync`; không có → `InvalidOperationException("No workflow steps configured for application type {id}.")` (lỗi cấu hình → 500); `from = app.Status`; `app.Submit(user.Id, step, now)`; `db.AuditLogs.Add(AuditLog.Record(app, user.Id, AuditActions.Submitted, from, now))`; **một** `SaveChangesAsync`; `loader.ToStateAsync`.

**Controller**
- `DocumentsController` `[ApiController] [Authorize] [Route("api/applications/{id:long}/documents")]`: `[HttpPost] [Consumes("multipart/form-data")] [RequestSizeLimit(53_000_000)] [RequestFormLimits(MultipartBodyLengthLimit = 53_000_000)]` nhận `IFormFile? file` (form field tên `file`) → 201 `DocumentDto` (`Created($"/api/applications/{id}/documents/{dto.Id}/content", dto)`); `[HttpGet("{documentId:long}/content")]`; `[HttpDelete("{documentId:long}")]` → 204.
- `WorkflowController` `[ApiController] [Authorize] [Route("api/applications/{id:long}")]`: `[HttpPost("submit")]` body `RowVersionRequest` → 200. Nhóm 2 sẽ thêm action vào controller này; để class `public sealed` và mỗi action inject use case bằng `[FromServices]`.

**Test helper** (đúng shape ở SYSTEM-CONTEXT § Shared names):
- `ApplicationFlow.CreateDraftInDbAsync`: qua `f.WithDbAsync` tìm user theo email, `Application.Create(user.Id, 1, title, "{}", f.Clock.GetUtcNow())`, thêm `AuditLog.Record(..., AuditActions.Created, null, …)`, lưu, trả id. (Không gọi `POST /api/applications` để không phụ thuộc task-005 chạy song song.)
- `UploadPdfAsync`: `MultipartFormDataContent` với `ByteArrayContent(TestFiles.Pdf)` tên field `file`, tên file `bang-diem.pdf`; `EnsureSuccessStatusCode`; đọc `DocumentDto`.
- `GetRowVersionAsync`: đọc `Version` của hồ sơ qua `WithDbAsync` (`AsNoTracking`).
- `SubmitAsync`: lấy rowVersion hiện tại rồi `POST …/submit`; `EnsureSuccessStatusCode`.
- `CreateSubmittedAsync`: `CreateDraftInDbAsync` → `UploadPdfAsync` → `SubmitAsync` → trả id.
- `FailingSaveInterceptor` override `SavingChangesAsync` (và `SavingChanges`): khi `FailNext` → đặt `FailNext = false` rồi ném. `FailingSaveFactory` override `ConfigureTestServices` để `AddSingleton<IInterceptor>(Interceptor)`.
- TC-61 "file > MaxFileBytes": dùng một factory con `SmallUploadLimitFactory : ApiFactory` với `ExtraSettings` `Storage:MaxFileBytes = "1024"` và file PDF 2 048 byte (`TestFiles.Pdf` + đệm 0), để không phải gửi 10 MB.
- TC-59: xóa file trên đĩa bằng `File.Delete(Path.Combine(factory.StorageRoot, storedName))` (đọc `StoredFileName` qua `WithDbAsync`).
- TC-66 bước cuối: `lecturer1` `GET /api/applications/{id}` → 200 (endpoint của task-005; nếu chạy self-check trước khi task-005 xong thì phần này có thể fail — chấp nhận, gate của nhóm chạy sau khi cả hai xong).

## Constraints / Do NOT touch
- Không sửa `ApplicationsController`, DTO của task-004/005, `Storage/*`, Domain, `Program.cs`.
- Không dùng `file.FileName` làm đường dẫn ở bất cứ đâu.

## Self-check
- Ở gốc repo (cần `CVR_TEST_PG`): `dotnet test tests/CvReview.Api.Tests --nologo --filter "FullyQualifiedName~CvReview.Api.Tests.Documents|FullyQualifiedName~CvReview.Api.Tests.Workflow"`
- Ở gốc repo: `dotnet format CvReview.slnx --include src/CvReview.Api/Features tests/CvReview.Api.Tests --verify-no-changes`
