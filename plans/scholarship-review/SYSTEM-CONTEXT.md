# System Context — Nộp và duyệt hồ sơ học bổng

Repo mới hoàn toàn (greenfield). Mọi đường dẫn dưới đây tính từ gốc repo `C:/Coding/CV review system`.
Ngôn ngữ văn bản cho người đọc: tiếng Việt. Tên định danh, mã lỗi, commit, comment code: tiếng Anh.

## Affected repos / modules
| Repo or module | Role in this feature | Why |
| --- | --- | --- |
| `src/CvReview.Domain` | Entity, enum, quy tắc chuyển trạng thái | Quy tắc nghiệp vụ nằm trong entity, không phụ thuộc EF/ASP.NET |
| `src/CvReview.Api` | ASP.NET Core Web API: controller, use case, EF Core + PostgreSQL, JWT, file, outbox worker | Monolith một database |
| `tests/CvReview.Domain.Tests` | xUnit, thuần domain | Mỗi dòng bảng chuyển trạng thái + chuyển đổi sai |
| `tests/CvReview.Api.Tests` | xUnit + `WebApplicationFactory<Program>` + PostgreSQL thật | Quyền theo dữ liệu, concurrency, outbox |

## Tech stack (đã chốt — không đổi, không thêm package ngoài danh sách)
- .NET SDK 10.0.300, `net10.0`, solution `CvReview.slnx`. `Directory.Build.props`: `Nullable` enable, `ImplicitUsings` enable, `TreatWarningsAsErrors` true.
- Api: `Npgsql.EntityFrameworkCore.PostgreSQL` 10.0.4 · `EFCore.NamingConventions` 10.0.1 (snake_case) · `Microsoft.EntityFrameworkCore.Design` 10.0.16 · `Microsoft.AspNetCore.Authentication.JwtBearer` 10.0.16 · `Microsoft.AspNetCore.OpenApi` 10.0.16 · `Swashbuckle.AspNetCore.SwaggerUI` 10.3.1 · `Microsoft.Bcl.Cryptography` 10.0.16 (ghim trực tiếp: JwtBearer kéo bản 10.0.2 có lỗ hổng GHSA-jhxf-6qff-p2jg; không bao giờ tắt NuGetAudit hay NoWarn NU19xx) · (nhóm 3) `MailKit` 5.2.1.
- Tests: `Microsoft.NET.Test.Sdk` 18.13.0 · `xunit` 2.9.3 · `xunit.runner.visualstudio` 3.1.5 · (Api.Tests) `Microsoft.AspNetCore.Mvc.Testing` 10.0.16 · `Microsoft.Extensions.TimeProvider.Testing` 10.11.1. Chỉ `Assert` của xUnit, không FluentAssertions, không Moq.
- Tool cục bộ: `.config/dotnet-tools.json` có `dotnet-ef` 10.0.16 → chạy `dotnet tool restore` rồi `dotnet ef ...`.
- Mật khẩu băm bằng `Microsoft.AspNetCore.Identity.PasswordHasher<User>` (có sẵn trong shared framework ASP.NET Core).
- Thời gian: luôn inject `TimeProvider` (đăng ký `TimeProvider.System`), không bao giờ `DateTime.Now/UtcNow` hay `DateTimeOffset.UtcNow` trong code sản phẩm. Lưu `DateTimeOffset` UTC (`timestamptz`).
- Controller (`[ApiController]`), không minimal API. Route luôn bắt đầu `api/`.

## Layers và quy tắc phụ thuộc
`Domain` ← `Api/Data` ← `Api/Features/*` (use case) ← `Api/Features/*/…Controller`.
- Domain không tham chiếu gì ngoài BCL. Mọi quy tắc nghiệp vụ (ai, trạng thái nào, lý do bắt buộc, có tài liệu) nằm trong `Application` và ném `DomainException`.
- Controller chỉ: bind request DTO → gọi use case → trả DTO. Không truy vấn DbContext, không kiểm tra trạng thái.
- Use case = class `sealed` implement marker `IUseCase`, được đăng ký scoped tự động (không sửa Program.cs khi thêm use case). Use case tải dữ liệu, gọi method domain, thêm audit/review/outbox, gọi `SaveChangesAsync` **đúng một lần**.
- Không bao giờ bind request vào entity; không bao giờ trả entity ra ngoài (BE-3, BE-4).

## Shared names (import these, never declare them again)
| name | kind and exact shape | file | written by |
| --- | --- | --- | --- |
| `DomainException` | `public sealed class DomainException(string code, string message) : Exception(message) { public string Code { get; } = code; }` | `src/CvReview.Domain/DomainException.cs` | task-001 |
| `DomainErrors` | `public static class` với `const string`: `InvalidTransition="invalid_transition"`, `ApplicationClosed="application_closed"`, `NotApplicant="not_applicant"`, `NotAssignee="not_assignee"`, `WrongRole="wrong_role"`, `OwnApplication="own_application"`, `ReasonRequired="reason_required"`, `NoDocuments="no_documents"`, `TooManyDocuments="too_many_documents"`, `DocumentNotFound="document_not_found"`, `InvalidInput="invalid_input"` | `src/CvReview.Domain/DomainErrors.cs` | task-001 |
| `ApplicationStatus` | `enum { Draft, Submitted, InReview, NeedsInfo, Approved, Rejected }` | `src/CvReview.Domain/ApplicationStatus.cs` | task-002 |
| `UserRole` | `enum { Student, Lecturer, Dean }` | `src/CvReview.Domain/UserRole.cs` | task-001 |
| `User` | `long Id; string Email; string FullName; string PasswordHash; UserRole Role; DateTimeOffset CreatedAt`; ctor `User(string email, string fullName, string passwordHash, UserRole role, DateTimeOffset now)`; `void SetPasswordHash(string hash)` | `src/CvReview.Domain/User.cs` | task-002 |
| `ApplicationType` | `int Id; string Code; string Name` (chỉ đọc, seed) | `src/CvReview.Domain/ApplicationType.cs` | task-002 |
| `WorkflowStep` | `int Id; int ApplicationTypeId; int StepOrder; string Name; UserRole RequiredRole`; ctor `WorkflowStep(int id, int applicationTypeId, int stepOrder, string name, UserRole requiredRole)` | `src/CvReview.Domain/WorkflowStep.cs` | task-002 |
| `Application` | `long Id; int ApplicationTypeId; long ApplicantId; string Title; string FormData; ApplicationStatus Status; int? CurrentStepId; long? AssigneeId; int Round; uint Version; DateTimeOffset CreatedAt; DateTimeOffset UpdatedAt; DateTimeOffset? SubmittedAt; IReadOnlyList<Document> Documents` (backing field `_documents`); `const int MaxDocuments = 10; const int MaxTitleLength = 200; const int MaxReasonLength = 2000`. Methods: xem § Domain methods | `src/CvReview.Domain/Application.cs` | task-002 (nhóm 2: task-007 thêm method) |
| `Document` | `long Id; long ApplicationId; string OriginalFileName; string StoredFileName; string ContentType; long SizeBytes; long UploadedById; DateTimeOffset UploadedAt` (chỉ `Application.AddDocument` tạo) | `src/CvReview.Domain/Document.cs` | task-002 |
| `AuditLog` | `long Id; long ApplicationId; Application? Application; long ActorId; string Action; ApplicationStatus? FromStatus; ApplicationStatus ToStatus; string? Detail; DateTimeOffset CreatedAt`; `static AuditLog Record(Application app, long actorId, string action, ApplicationStatus? fromStatus, DateTimeOffset now, string? detail = null)` (đặt `Application = app`, `ToStatus = app.Status`) | `src/CvReview.Domain/AuditLog.cs` | task-002 |
| `AuditActions` | `public static class`, `const string Created="created"`, `Submitted="submitted"` (nhóm 2 thêm `Claimed="claimed"`, `Approved="approved"`, `Rejected="rejected"`, `InfoRequested="info_requested"`, `Resubmitted="resubmitted"`) | `src/CvReview.Domain/AuditActions.cs` | task-002, task-007 |
| `ReviewDecision` | `enum { Approved, Rejected, NeedsInfo }` | `src/CvReview.Domain/ReviewDecision.cs` | task-007 |
| `Review` | `long Id; long ApplicationId; Application? Application; int StepId; int Round; long ReviewerId; ReviewDecision Decision; string? Comment; DateTimeOffset CreatedAt`; `static Review Record(Application app, int stepId, long reviewerId, ReviewDecision decision, string? comment, DateTimeOffset now)` (`Round = app.Round`) | `src/CvReview.Domain/Review.cs` | task-007 |
| `OutboxMessage` | nhóm 3 — định nghĩa trong task-010 | `src/CvReview.Domain/OutboxMessage.cs` | task-010 |
| `ApiException` | `public sealed class ApiException(int statusCode, string code, string message) : Exception(message) { int StatusCode; string Code; }` | `src/CvReview.Api/Errors/ApiException.cs` | task-003 |
| `ApiErrorCodes` | `public static class`, `const string`: `NotFound="not_found"`, `Unauthorized="unauthorized"`, `Forbidden="forbidden"`, `MethodNotAllowed="method_not_allowed"`, `ValidationFailed="validation_failed"`, `InvalidCredentials="invalid_credentials"`, `RateLimited="rate_limited"`, `ConcurrencyConflict="concurrency_conflict"`, `Duplicate="duplicate"`, `InternalError="internal_error"`, `UnsupportedFileType="unsupported_file_type"`, `FileTooLarge="file_too_large"`, `EmptyFile="empty_file"`, `FileMissing="file_missing"`, `UnknownApplicationType="unknown_application_type"` | `src/CvReview.Api/Errors/ApiErrorCodes.cs` | task-003 |
| `ICurrentUser` | `interface { long Id { get; } UserRole Role { get; } }` — scoped, đọc claim `sub`/`role`; thiếu hoặc sai → `ApiException(401, unauthorized)` | `src/CvReview.Api/Auth/ICurrentUser.cs` | task-003 |
| `IUseCase` | `public interface IUseCase { }` (marker) | `src/CvReview.Api/Features/IUseCase.cs` | task-003 |
| `JwtTokenService` | `AccessToken Create(long userId, UserRole role)`; `public sealed record AccessToken(string Token, DateTimeOffset ExpiresAt)` | `src/CvReview.Api/Auth/JwtTokenService.cs` | task-003 |
| `AppDbContext` | DbSets `Users, ApplicationTypes, WorkflowSteps, Applications, Documents, AuditLogs` (+ `Reviews` task-007, `OutboxMessages` task-010) | `src/CvReview.Api/Data/AppDbContext.cs` | task-004 |
| `ApplicationLoader` | `IUseCase`. `Task<Application> GetForChangeAsync(long id, uint? expectedRowVersion, bool includeDocuments, CancellationToken ct)` (lọc `VisibleTo`, không thấy → `ApiException(404, not_found)`, có `expectedRowVersion` → gán `OriginalValue` của `Version`); `Task<ApplicationStateDto> ToStateAsync(Application app, CancellationToken ct)` | `src/CvReview.Api/Features/Applications/ApplicationLoader.cs` | task-004 |
| `ApplicationAccess.VisibleTo` | `static IQueryable<Application> VisibleTo(this IQueryable<Application> q, ICurrentUser user)`: Student → `ApplicantId == user.Id`; Lecturer/Dean → `ApplicantId == user.Id \|\| Status != Draft`; role khác → không dòng nào | `src/CvReview.Api/Features/Applications/ApplicationAccess.cs` | task-004 |
| `ApplicationStateDto` | `public sealed record ApplicationStateDto(long Id, string Status, int? CurrentStepOrder, long? AssigneeId, int Round, uint RowVersion)` — mọi endpoint thay đổi hồ sơ trả về cái này | `src/CvReview.Api/Features/Applications/ApplicationStateDto.cs` | task-004 |
| `RowVersionRequest` | `public sealed record RowVersionRequest(uint RowVersion)` | `src/CvReview.Api/Features/Applications/ApplicationStateDto.cs` | task-004 |
| `DocumentDto` | `public sealed record DocumentDto(long Id, string FileName, string ContentType, long SizeBytes, DateTimeOffset UploadedAt)`; `static DocumentDto From(Document d)` (`FileName = OriginalFileName`) | `src/CvReview.Api/Features/Applications/ApplicationStateDto.cs` | task-004 |
| `PagedResult<T>` | `public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int Total)` | `src/CvReview.Api/Features/PagedResult.cs` | task-004 |
| `ApplicationSummaryDto` | `public sealed record ApplicationSummaryDto(long Id, string Title, string Status, int? CurrentStepOrder, long? AssigneeId, int Round, DateTimeOffset UpdatedAt, DateTimeOffset? SubmittedAt)` | `src/CvReview.Api/Features/Applications/ApplicationSummaryDto.cs` | task-004 |
| `IFileStorage` | `Task SaveAsync(string storedFileName, Stream content, CancellationToken ct)`; `Stream? OpenRead(string storedFileName)`; `void Delete(string storedFileName)`; `LocalFileStorage(string rootDirectory) : IFileStorage` có `public static string NewStoredFileName(string extension)` | `src/CvReview.Api/Storage/IFileStorage.cs`, `LocalFileStorage.cs` | task-013 |
| `FileTypes` | `public static class FileTypes { static bool TryGet(string extension, [NotNullWhen(true)] out FileTypeInfo? info); static bool MatchesSignature(FileTypeInfo info, ReadOnlySpan<byte> header); const int HeaderBytes = 8; }`; `public sealed record FileTypeInfo(string Extension, string ContentType, byte[][] Signatures)` | `src/CvReview.Api/Storage/FileTypes.cs` | task-013 |
| `StorageOptions` | `RootPath` (string), `MaxFileBytes` (long), section `Storage` | `src/CvReview.Api/Storage/StorageOptions.cs` | task-013 |
| `RateLimitPolicies.Login` | `const string Login = "login"` | `src/CvReview.Api/Auth/AuthSetup.cs` | task-003 |
| `Paging` | `public static class Paging { const int MaxPageSize = 100; static (int Page, int PageSize) Validate(int? page, int? pageSize); }` — sai → `ApiException(400, validation_failed)` | `src/CvReview.Api/Features/Paging.cs` | task-005 |
| `EnumQuery` | `public static class EnumQuery { static TEnum? Parse<TEnum>(string? value, string parameterName) where TEnum : struct, Enum; }` — null/rỗng → null; không khớp đúng tên (không phân biệt hoa thường, chuỗi số bị từ chối) → `ApiException(400, validation_failed, "Unknown value for '<param>'.")` | `src/CvReview.Api/Features/EnumQuery.cs` | task-005 |
| Test: `ApiFactory` | `WebApplicationFactory<Program>, IAsyncLifetime`; `FakeTimeProvider Clock`; `string StorageRoot`; `Task<HttpClient> LoginAsAsync(string email)`; `Task WithDbAsync(Func<AppDbContext, Task> action)`; `protected virtual void ConfigureTestServices(IServiceCollection services)`; `protected virtual IDictionary<string,string?> ExtraSettings` | `tests/CvReview.Api.Tests/Infrastructure/ApiFactory.cs` | task-004 |
| Test: `SeedUsers`, `TestFiles` | `SeedUsers.Student1="student1@example.edu"`, `Student2`, `Lecturer1="lecturer1@example.edu"`, `Lecturer2`, `Dean1="dean1@example.edu"`, `Password="Test-Passw0rd!"`; `TestFiles.Pdf`, `TestFiles.Png`, `TestFiles.FakeExe` (`byte[]`) | `tests/CvReview.Api.Tests/Infrastructure/TestData.cs` | task-004 |
| Test: `ApplicationFlow` | `static Task<long> CreateDraftInDbAsync(ApiFactory f, string applicantEmail, string title = "Hồ sơ test")`; `static Task<DocumentDto> UploadPdfAsync(HttpClient c, long id)`; `static Task<uint> GetRowVersionAsync(ApiFactory f, long id)`; `static Task<ApplicationStateDto> SubmitAsync(ApiFactory f, HttpClient c, long id)`; `static Task<long> CreateSubmittedAsync(ApiFactory f, HttpClient applicant, string applicantEmail)` | `tests/CvReview.Api.Tests/Infrastructure/ApplicationFlow.cs` | task-006 |
| Test: `FailingSaveInterceptor`, `FailingSaveFactory` | `sealed class FailingSaveInterceptor : SaveChangesInterceptor { public bool FailNext { get; set; } }` (ném `InvalidOperationException("Simulated save failure")` một lần rồi tự tắt); `class FailingSaveFactory : ApiFactory { public FailingSaveInterceptor Interceptor { get; } }` đăng ký interceptor là `IInterceptor` singleton | `tests/CvReview.Api.Tests/Infrastructure/FailingSaveInterceptor.cs` | task-006 |
| Test: `ProblemAssert` | `static Task AssertProblemAsync(HttpResponseMessage r, HttpStatusCode status, string code)` | `tests/CvReview.Api.Tests/Infrastructure/ProblemAssert.cs` | task-004 |

## Domain methods (thứ tự kiểm tra cố định)
Mọi method thay đổi kiểm tra theo thứ tự: (1) `Status` là `Approved`/`Rejected` → `application_closed`; (2) trạng thái hiện tại không cho phép hành động → `invalid_transition`; (3) người làm sai → `not_applicant` / `wrong_role` / `own_application` / `not_assignee`; (4) dữ liệu sai → `reason_required` / `no_documents` / `too_many_documents` / `invalid_input`. Mọi method đặt `UpdatedAt = now`.

Bảng chuyển trạng thái (mọi cặp khác → lỗi):

| Từ | Method | Ai | Sang |
|---|---|---|---|
| Draft | `Submit(actorId, firstStep, now)` | người nộp | Submitted, `CurrentStepId = firstStep.Id`, `Round = 1`, `SubmittedAt = now` |
| Submitted | `Claim(reviewerId, reviewerRole, currentStep, now)` | role == `currentStep.RequiredRole`, không phải người nộp | InReview, `AssigneeId = reviewerId` |
| InReview | `Approve(reviewerId, nextStep, now)` | `AssigneeId` | nextStep != null → Submitted, `CurrentStepId = nextStep.Id`; null → Approved. `AssigneeId = null` |
| InReview | `Reject(reviewerId, reason, now)` | `AssigneeId` | Rejected, `AssigneeId = null` |
| InReview | `RequestInfo(reviewerId, reason, now)` | `AssigneeId` | NeedsInfo, `CurrentStepId` giữ nguyên, `AssigneeId = null` |
| NeedsInfo | `Resubmit(actorId, now)` | người nộp | Submitted, `CurrentStepId` giữ nguyên, `Round += 1` |

`UpdateDraft`, `AddDocument`, `RemoveDocument`: chỉ người nộp, chỉ ở Draft hoặc NeedsInfo. `Submit`/`Resubmit` cần ≥ 1 tài liệu.

## HTTP contract
- Lỗi luôn là ProblemDetails (`application/problem+json`): `title`, `status`, `detail` (tiếng Anh, không stack trace), và extension `code` (mã trong `DomainErrors`/`ApiErrorCodes`), `traceId`, `retryable` (`true` chỉ với `rate_limited` và `internal_error`).
- Ánh xạ: `invalid_transition`, `application_closed`, `concurrency_conflict` (`DbUpdateConcurrencyException`), `duplicate` (`PostgresException.SqlState == "23505"`) → 409 · `not_applicant`, `not_assignee`, `wrong_role`, `own_application`, `forbidden` → 403 · `reason_required`, `no_documents`, `too_many_documents`, `invalid_input`, `unsupported_file_type`, `empty_file`, `unknown_application_type` → 422 · `document_not_found`, `not_found`, `file_missing` → 404 · `file_too_large` → 413 · `validation_failed` (model binding) → 400 · `unauthorized`/`invalid_credentials` → 401 · `rate_limited` → 429 · khác → 500 `internal_error`.
- Hồ sơ người khác không được xem → **404 `not_found`** (không lộ sự tồn tại).
- `rowVersion` = `uint` (cột hệ thống `xmin` của PostgreSQL). Client gửi lại giá trị đã thấy; server gán `OriginalValue`; lệch → 409 `concurrency_conflict`.
- Endpoints (nhóm): `POST /api/auth/login`, `GET /api/auth/me` (1) · `POST /api/applications`, `GET|PUT /api/applications/{id}`, `GET /api/me/applications` (1) · `POST /api/applications/{id}/documents`, `GET /api/applications/{id}/documents/{documentId}/content`, `DELETE /api/applications/{id}/documents/{documentId}`, `POST /api/applications/{id}/submit` (1) · `POST /api/applications/{id}/claim|approve|reject|request-info|resubmit`, `GET /api/me/review-queue`, `GET /api/applications/{id}/history` (2).
- Phân trang: `page` ≥ 1 (mặc định 1), `pageSize` 1..100 (mặc định 20), ngoài khoảng → 400 `validation_failed`. Luôn có thứ tự ổn định kết thúc bằng `Id`.
- Enum trong query/JSON: so khớp đúng tên (không phân biệt hoa thường), từ chối chuỗi số như `"1"`.

## Per repo: CvReview
- Rule files that do not load by themselves: không có. (`CLAUDE.md` gốc repo do task-012 viết sẽ tự nạp.)
- Modules: `src/CvReview.Api/Auth` (JWT, current user) · `Errors` (ProblemDetails, exception handler) · `Data` (DbContext, configurations, migrations, seeder) · `Storage` (file cục bộ) · `Features/Applications|Documents|Workflow` (use case + controller + DTO) · `Outbox`, `Email` (nhóm 3).
- Cấu hình: `appsettings.json` (không bí mật) + `appsettings.Development.json` (chỉ cho dev, có khóa JWT dev và mật khẩu seed dev, ghi rõ "DEV ONLY"). Mọi options bind bằng `AddOptions<T>().Bind(...).Validate(...).ValidateOnStart()`; lỗi nêu đúng tên key (C-34).
- Database: dev `Host=localhost;Port=5432;Database=cvreview;Username=postgres;Password=postgres`. Dev tự `Migrate()` + seed khi `Environment == Development`. Test: biến môi trường `CVR_TEST_PG` = chuỗi kết nối **không có** `Database=`, mỗi test class tạo DB `cvr_test_<guid>` rồi xóa.
- When something fails: use case không bắt exception; để `ApiExceptionHandler` (task-003) ánh xạ. Không catch-rồi-nuốt. File đã ghi mà DB lỗi → xóa file trong `catch` rồi `throw;`. Log lỗi có `traceId` và id liên quan (applicationId, documentId, outbox id), **không** log email, mật khẩu, token, nội dung form.
- Commands (gốc repo): build `dotnet build CvReview.slnx --nologo` · format một file `dotnet format CvReview.slnx --include <path> --verify-no-changes` (sửa: bỏ `--verify-no-changes`) · một test class `dotnet test tests/CvReview.Api.Tests --filter "FullyQualifiedName~<ClassName>"` · migration `dotnet tool restore` rồi `dotnet ef migrations add <Name> -p src/CvReview.Api -o Data/Migrations`.
- Running the app: PostgreSQL chạy ở localhost:5432, rồi `dotnet run --project src/CvReview.Api` → Swagger UI `http://localhost:5080/swagger`.

## Review standards
- BE-1/C-17: mọi controller `[Authorize]` (trừ login). Endpoint người duyệt thêm `[Authorize(Roles = "Lecturer,Dean")]`. Role không xác định → từ chối.
- BE-2: mọi truy vấn hồ sơ đi qua `VisibleTo(currentUser)`; tài liệu và lịch sử kiểm tra qua hồ sơ cha. Người khác → 404.
- BE-3/BE-4: request DTO riêng, chỉ các field liệt kê; `ApplicantId`, `Status`, `AssigneeId` luôn do server đặt. Response DTO không có `PasswordHash`, email người khác.
- BE-5: `POST /api/auth/login` có rate limit theo IP; sai email và sai mật khẩu trả cùng một 401 `invalid_credentials`.
- BE-6: JWT kiểm tra chữ ký, issuer, audience, hạn (ClockSkew 30 giây). Khóa ≥ 32 byte, kiểm tra khi khởi động.
- BE-10: tên file lưu = GUID ngẫu nhiên + phần mở rộng trong allow-list, không bao giờ dùng tên người dùng trên đĩa; giới hạn dung lượng và kiểm tra magic bytes; tải xuống `Content-Disposition: attachment` + `X-Content-Type-Options: nosniff`.
- BE-14/BE-15: transition + review + audit + outbox trong một `SaveChangesAsync`; không gọi mạng trong transaction; email chỉ qua outbox.
- BE-16/C-9/C-10: mọi hành động thay đổi trạng thái nhận `rowVersion`; nộp hai lần cùng version → lần hai 409.
- BE-17: unique `(application_id, step_id, round)` trên `reviews` do DB quyết định; vi phạm → 409 `duplicate`.
- BE-20/BE-21/C-18: danh sách có phân trang giới hạn, thứ tự ổn định; index `applications(status, current_step_id)`, `applications(applicant_id)`.
- BE-26/BE-38/BE-39: một dạng lỗi duy nhất (ProblemDetails + `code`); lỗi nghiệp vụ không bao giờ thành 500.
- BE-29/C-5: outbox worker chịu được giao hai lần, nhiều instance (lease + `SKIP LOCKED`), backoff có trần và jitter.
- BE-33/C-20: `async` xuyên suốt, truyền `CancellationToken`, không `.Result`, `TimeProvider` thay cho đồng hồ hệ thống.
- C-30/C-31: không bí mật trong `appsettings.json`; không PII trong log.
- C-38/C-39/C-40: test phải fail khi hành vi hỏng; không sleep cố định; đồng hồ giả (`FakeTimeProvider`) cho thời gian.

## Constraints / do-not-break
- Không thêm package ngoài § Tech stack. Không tạo project mới ngoài 4 project đã liệt kê.
- Migration đã tạo thì không sửa; thay đổi schema = migration mới (nhóm 2: `AddReviews`, nhóm 3: `AddOutbox`).
- `AuditLog` chỉ thêm: `AppDbContext` ném `InvalidOperationException` nếu có `AuditLog` ở trạng thái Modified/Deleted; không có endpoint sửa/xóa.
- Không có endpoint "trả lại hồ sơ đã nhận" trong bản đầu (nằm ngoài bảng chuyển trạng thái).
- Test tích hợp **cần PostgreSQL thật** qua `CVR_TEST_PG`; thiếu biến → fixture ném lỗi ghi rõ cách đặt, không skip im lặng.
- Assumed, not proven: `IsRowVersion()` trên `uint` ánh xạ sang `xmin` và được đọc lại sau `SaveChanges` (Npgsql docs) — được chứng minh bởi TC-52 chạy trên PostgreSQL thật.
- Assumed, not proven: `FromSqlRaw("UPDATE … RETURNING *")` không bị EF bọc thêm SELECT khi gọi thẳng `ToListAsync` — chứng minh bởi TC-96 trên PostgreSQL thật.

## Lessons learned
- Sau mỗi `dotnet ef migrations add` chạy `dotnet format CvReview.slnx --include <đường dẫn từng file migration mới>` (file sinh ra sai charset so với `.editorconfig`; truyền tên thư mục thì format không sửa gì). Không sửa tay nội dung migration.
- Mẫu trong `.gitignore` luôn neo từ gốc (`/src/...`); Windows không phân biệt hoa thường nên `storage/` từng nuốt cả thư mục code `Storage/`. Thư mục upload là `src/CvReview.Api/App_Data/uploads`.
- Attribute validation trên record DTO đặt ở tham số constructor (`[Required]`), không dùng `[property: ...]` (gây 500 khi binding).
- Trong LINQ to EF không đọc property của `ICurrentUser`: gán ra biến cục bộ trước (exception 401 bị EF bọc thành 500).
- Test dựa vào "đổi dữ liệu thì rowVersion cũ hết hiệu lực" phải thật sự đổi một cột; `ApiFactory.Clock` tự tiến 1 ms mỗi lần đọc.
- Mã lỗi dữ liệu PostgreSQL (SqlState `22xxx`) là 422 `invalid_input`, không bao giờ 500.
