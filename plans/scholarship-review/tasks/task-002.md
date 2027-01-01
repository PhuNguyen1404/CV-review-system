---
id: task-002
title: Viết model domain và quy tắc nháp/nộp
group: 1
depends_on: [task-001]
files:
  - src/CvReview.Domain/ApplicationStatus.cs   # new
  - src/CvReview.Domain/User.cs   # new
  - src/CvReview.Domain/ApplicationType.cs   # new
  - src/CvReview.Domain/WorkflowStep.cs   # new
  - src/CvReview.Domain/Application.cs   # new
  - src/CvReview.Domain/Document.cs   # new
  - src/CvReview.Domain/AuditLog.cs   # new
  - src/CvReview.Domain/AuditActions.cs   # new
  - tests/CvReview.Domain.Tests/ApplicationDraftTests.cs   # new
  - tests/CvReview.Domain.Tests/ApplicationSubmitTests.cs   # new
  - tests/CvReview.Domain.Tests/DomainTestData.cs   # new
  - tests/CvReview.Domain.Tests/ArchitectureTests.cs   # new
model: sonnet
risk: low
ui_verify: none
status: done
---

## Objective
Viết các entity domain dùng cho nhóm 1 và quy tắc của giai đoạn người nộp (tạo, sửa nháp, thêm/xóa tài liệu, nộp),
kèm unit test. Domain thuần C#, EF Core sẽ ánh xạ được mà không cần attribute.

## Definition of Done
- [x] TC-1 … TC-10 là unit test xanh trong `tests/CvReview.Domain.Tests`.
- [x] Mỗi test lỗi kiểm `DomainException.Code` bằng hằng trong `DomainErrors`, không so chuỗi message.
- [x] Sau một lỗi, trạng thái entity không đổi (test kiểm `Status` và `UpdatedAt` giữ nguyên).
- [x] `ArchitectureTests`: assembly `CvReview.Domain` không tham chiếu assembly nào có tên bắt đầu bằng `Microsoft.EntityFrameworkCore` hoặc `Microsoft.AspNetCore` (dùng `typeof(Application).Assembly.GetReferencedAssemblies()`).
- [x] Các entity có đúng property và kiểu ở SYSTEM-CONTEXT § Shared names; tất cả setter `private set`.

## Wiring
- Adds: entity, enum, method domain.
- Called from: task-004 (ánh xạ EF, seeder), task-005/006 (use case) cùng nhóm 1.
- Reachable from: qua các endpoint của task-005/006.

## Context
**Kiểu ánh xạ được cho EF:** mỗi entity có constructor `private` không tham số (cho EF) với `= null!` trên property
string bắt buộc; property `{ get; private set; }`. `Application.Documents` là
`private readonly List<Document> _documents = []; public IReadOnlyList<Document> Documents => _documents;`.
`Application.Version` là `uint`, domain không bao giờ gán (DB cấp qua `xmin`).

**`Application`:**
- `public static Application Create(long applicantId, int applicationTypeId, string title, string formDataJson, DateTimeOffset now)`:
  title `Trim()`; rỗng hoặc dài > `MaxTitleLength` (200) → `invalid_input`. `formDataJson` không null (null →
  `ArgumentNullException`; API đã kiểm là JSON object). Status Draft, Round 0, CreatedAt = UpdatedAt = now.
- `public void UpdateDraft(long actorId, string title, string formDataJson, DateTimeOffset now)`.
- `public Document AddDocument(long actorId, string originalFileName, string storedFileName, string contentType, long sizeBytes, DateTimeOffset now)`:
  đã có `MaxDocuments` (10) tài liệu → `too_many_documents`. Tạo `Document` với `ApplicationId = Id`, `UploadedById = actorId`, `UploadedAt = now`, thêm vào `_documents`, trả về nó.
- `public Document RemoveDocument(long actorId, long documentId, DateTimeOffset now)`: không có → `document_not_found`; bỏ khỏi `_documents`, trả về tài liệu đã bỏ.
- `public void Submit(long actorId, WorkflowStep firstStep, DateTimeOffset now)`: chỉ từ Draft. `firstStep.ApplicationTypeId != ApplicationTypeId` → `ArgumentException` (lỗi lập trình, không phải DomainException). 0 tài liệu → `no_documents`. Kết quả ở SYSTEM-CONTEXT § Domain methods.
- Thứ tự kiểm và việc đặt `UpdatedAt` theo SYSTEM-CONTEXT § Domain methods. Ba method sửa (UpdateDraft/AddDocument/RemoveDocument) cho phép Draft và NeedsInfo; `Submitted`/`InReview` → `invalid_transition`; `Approved`/`Rejected` → `application_closed`. `actorId != ApplicantId` → `not_applicant`.
- Một method private `EnsureNotClosed()` và `EnsureApplicant(long actorId)` để khỏi lặp.
- Message của `DomainException` là câu tiếng Anh ngắn, ví dụ `"Only Draft or NeedsInfo applications can be edited."`.

**`Document`:** constructor `internal Document(long applicationId, string originalFileName, string storedFileName, string contentType, long sizeBytes, long uploadedById, DateTimeOffset uploadedAt)` + constructor private rỗng.

**`User`:** ctor public theo shape; email lưu `Trim().ToLowerInvariant()`.

**`ApplicationType`:** ctor `public ApplicationType(int id, string code, string name)`.

**`AuditLog.Record`:** như Shared names; `Detail` cắt còn tối đa 2000 ký tự.

**`AuditActions`:** chỉ `Created` và `Submitted` ở task này.

**Test:** `DomainTestData` có `Now = new DateTimeOffset(2027, 1, 1, 8, 0, 0, TimeSpan.Zero)`, `Step1 = new WorkflowStep(1, 1, 1, "Giảng viên duyệt", UserRole.Lecturer)`, `Step2 = new WorkflowStep(2, 1, 2, "Trưởng khoa duyệt", UserRole.Dean)`, `NewDraft(long applicantId = 1)`, `WithDocument(Application app)`. Để đưa hồ sơ vào trạng thái Approved/Rejected cho TC-4 thì ở nhóm 1 chưa có method — dùng reflection đặt `Status` trong helper `DomainTestData.ForceStatus(Application app, ApplicationStatus status)` (ghi comment vì sao; task-007 sẽ đổi sang đi qua method thật). Dùng `[Theory]` + `[InlineData]` cho các ma trận trạng thái.

## Pattern to mirror
Repo trống. Viết file-scoped namespace `CvReview.Domain`, mỗi kiểu một file, `sealed` cho class.

## Constraints / Do NOT touch
- Không method nào của nhóm 2 (`Claim`, `Approve`, `Reject`, `RequestInfo`, `Resubmit`) và không `Review`, `OutboxMessage`.
- Không package mới. Không attribute EF/DataAnnotations trong Domain.
- Không đọc đồng hồ hệ thống: thời gian luôn là tham số `now`.

## Self-check
- Ở gốc repo: `dotnet build src/CvReview.Domain --nologo`
- Ở gốc repo: `dotnet test tests/CvReview.Domain.Tests --nologo`
- Ở gốc repo: `dotnet format CvReview.slnx --include src/CvReview.Domain tests/CvReview.Domain.Tests --verify-no-changes`
