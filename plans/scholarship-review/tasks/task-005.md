---
id: task-005
title: Thêm tạo, sửa, xem hồ sơ và danh sách hồ sơ của tôi
group: 1
depends_on: [task-004]
files:
  - src/CvReview.Api/Features/Paging.cs   # new
  - src/CvReview.Api/Features/EnumQuery.cs   # new
  - src/CvReview.Api/Features/Applications/ApplicationDtos.cs   # new
  - src/CvReview.Api/Features/Applications/FormDataInput.cs   # new
  - src/CvReview.Api/Features/Applications/CreateApplicationUseCase.cs   # new
  - src/CvReview.Api/Features/Applications/UpdateApplicationUseCase.cs   # new
  - src/CvReview.Api/Features/Applications/GetApplicationUseCase.cs   # new
  - src/CvReview.Api/Features/Applications/ListMyApplicationsUseCase.cs   # new
  - src/CvReview.Api/Features/Applications/ApplicationsController.cs   # new
  - tests/CvReview.Api.Tests/Applications/CreateUpdateApplicationTests.cs   # new
  - tests/CvReview.Api.Tests/Applications/ApplicationReadAccessTests.cs   # new
  - tests/CvReview.Api.Tests/Applications/MyApplicationsTests.cs   # new
model: haiku
risk: high
ui_verify: none
status: needs-human
---

## Objective
Cho người nộp tạo hồ sơ nháp, sửa nháp (có `rowVersion`), xem chi tiết hồ sơ và xem danh sách hồ sơ của mình có lọc
và phân trang, với quyền theo dữ liệu: không ai thấy hồ sơ của người khác khi đổi ID trên URL.

## Definition of Done
- [ ] TC-50, TC-51, TC-52 xanh trong `CreateUpdateApplicationTests`.
- [ ] TC-53, TC-54 xanh trong `ApplicationReadAccessTests`.
- [ ] TC-55 xanh trong `MyApplicationsTests`.
- [ ] Mọi endpoint trả lỗi dạng ProblemDetails có `code` (kiểm bằng `ProblemAssert.AssertProblemAsync`).

## Wiring
- Adds: `ApplicationsController` với 4 action; 4 use case (tự đăng ký qua `IUseCase`).
- Called from: routing controller (`MapControllers` đã có trong `Program.cs`). Không sửa `Program.cs`.
- Reachable from: `POST /api/applications`, `GET /api/applications/{id}`, `PUT /api/applications/{id}`, `GET /api/me/applications`.

## Context
**DTO (`ApplicationDtos.cs`, namespace `CvReview.Api.Features.Applications`):**
```csharp
public sealed record CreateApplicationRequest(string? TypeCode, string? Title, JsonElement? FormData);
public sealed record UpdateApplicationRequest(string? Title, JsonElement? FormData, uint RowVersion);
public sealed record ApplicationDetailDto(long Id, string TypeCode, long ApplicantId, string Title, JsonElement FormData,
    string Status, int? CurrentStepOrder, string? CurrentStepName, long? AssigneeId, int Round, uint RowVersion,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, DateTimeOffset? SubmittedAt, IReadOnlyList<DocumentDto> Documents);
```
Field nullable có chủ đích: thiếu `title`/`formData`/`typeCode` phải ra 422 như TC-51, không phải 400 của model binding. Không thêm data annotation nào lên các field này.

**`FormDataInput.ToJsonText(JsonElement? formData)`**: null hoặc `ValueKind != Object` → `DomainException(invalid_input, "formData must be a JSON object.")`; `GetRawText()` dài > 65 536 ký tự → `invalid_input` "formData must not exceed 64 KB."; trả `GetRawText()`.

**Use case** (mỗi cái `sealed class … : IUseCase`, nhận `AppDbContext`, `ICurrentUser`, `TimeProvider`, `ApplicationLoader` khi cần; truyền `CancellationToken` xuống mọi lời gọi EF):
- `CreateApplicationUseCase.ExecuteAsync(CreateApplicationRequest r, ct)` → `ApplicationStateDto`: tìm `ApplicationType` theo `Code == r.TypeCode?.Trim().ToUpperInvariant()`; không có → `ApiException(422, unknown_application_type, "Unknown application type.")`. `Application.Create(user.Id, type.Id, r.Title ?? "", FormDataInput.ToJsonText(r.FormData), now)`; `db.Applications.Add(app)`; `db.AuditLogs.Add(AuditLog.Record(app, user.Id, AuditActions.Created, null, now))`; **một** `SaveChangesAsync`; `loader.ToStateAsync(app, ct)`.
- `UpdateApplicationUseCase.ExecuteAsync(long id, UpdateApplicationRequest r, ct)`: `loader.GetForChangeAsync(id, r.RowVersion, includeDocuments: false, ct)` → `app.UpdateDraft(user.Id, r.Title ?? "", FormDataInput.ToJsonText(r.FormData), now)` → `SaveChangesAsync` → `ToStateAsync`. Không ghi audit (không đổi trạng thái).
- `GetApplicationUseCase.ExecuteAsync(long id, ct)` → `ApplicationDetailDto`: `db.Applications.AsNoTracking().VisibleTo(user).Include(a => a.Documents)`; không thấy → `ApiException(404, not_found, "Application not found.")`; đọc `TypeCode` và bước hiện tại (`StepOrder`, `Name`) bằng truy vấn theo id; `FormData` = `JsonDocument.Parse(app.FormData).RootElement.Clone()` (dispose document); documents sắp theo `UploadedAt`, `Id`, đổi bằng `DocumentDto.From` (task-004).
- `ListMyApplicationsUseCase.ExecuteAsync(string? status, int? page, int? pageSize, ct)` → `PagedResult<ApplicationSummaryDto>`: `Paging.Validate` và `EnumQuery.Parse<ApplicationStatus>(status, "status")` **trước** khi truy vấn; lọc `ApplicantId == user.Id` (+ `Status` nếu có); `Total = CountAsync`; thứ tự `UpdatedAt` giảm dần rồi `Id` giảm dần; `Skip((page-1)*pageSize).Take(pageSize)`; chiếu sang một record trung gian giữ `ApplicationStatus` và `CurrentStepOrder` (subquery `db.WorkflowSteps.Where(s => s.Id == a.CurrentStepId).Select(s => (int?)s.StepOrder).FirstOrDefault()`), rồi đổi `Status.ToString()` trong bộ nhớ (không gọi `ToString()` trong LINQ to SQL).

**`Paging.Validate(int? page, int? pageSize)`**: mặc định 1 và 20; `page < 1` hoặc `pageSize` ngoài 1..100 → `ApiException(400, validation_failed, "page must be >= 1 and pageSize between 1 and 100.")`.
**`EnumQuery.Parse<TEnum>`**: như SYSTEM-CONTEXT § Shared names; so khớp với `Enum.GetNames<TEnum>()` bằng `StringComparison.OrdinalIgnoreCase`, không dùng `Enum.TryParse` (nó nhận `"1"`).

**Controller** `[ApiController] [Route("api")] [Authorize]`, inject use case qua `[FromServices]` trên từng action:
- `[HttpPost("applications")]` → `CreatedAtAction(nameof(GetById), new { id = state.Id }, state)` (201).
- `[HttpGet("applications/{id:long}", Name = …)] GetById` → 200 `ApplicationDetailDto`.
- `[HttpPut("applications/{id:long}")]` → 200 `ApplicationStateDto`.
- `[HttpGet("me/applications")]` với `[FromQuery] string? status, [FromQuery] int? page, [FromQuery] int? pageSize` → 200. Query `pageSize=abc` tự ra 400 nhờ `[ApiController]`.
- Mỗi action nhận `CancellationToken ct` và truyền xuống. Thêm `[ProducesResponseType]` cho 2xx và `ProblemDetails` cho 4xx để OpenAPI đúng.

**Test** (dùng `IClassFixture<ApiFactory>`; `factory.LoginAsAsync(SeedUsers.Student1)`; đọc JSON bằng `ReadFromJsonAsync<T>` với `JsonSerializerOptions.Web`):
- TC-50 kiểm thêm qua `WithDbAsync`: đúng một `AuditLog` với `Action == "created"`, `FromStatus == null`, `ToStatus == Draft` cho id vừa tạo.
- TC-52: rowVersion mới phải khác rowVersion cũ (chứng minh `xmin` được đọc lại).
- TC-55: một `[Fact]` duy nhất tạo 3 hồ sơ cho student1 và 1 cho student2 rồi kiểm mọi điều kiện, vì các test cùng class dùng chung DB; đặt test này trong class riêng `MyApplicationsTests` để không lẫn dữ liệu.

## Constraints / Do NOT touch
- Không sửa `ApplicationLoader`, `ApplicationAccess`, DTO của task-004, `Program.cs`, Domain.
- Không thêm endpoint tài liệu hay nộp (task-006).

## Self-check
- Ở gốc repo (cần `CVR_TEST_PG`): `dotnet test tests/CvReview.Api.Tests --nologo --filter "FullyQualifiedName~CvReview.Api.Tests.Applications"`
- Ở gốc repo: `dotnet format CvReview.slnx --include src/CvReview.Api/Features tests/CvReview.Api.Tests/Applications --verify-no-changes`
