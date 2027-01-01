---
id: task-008
title: Thêm endpoint nhận, duyệt, từ chối, yêu cầu bổ sung, nộp lại
group: 2
depends_on: [task-007]
files:
  - src/CvReview.Api/Features/Workflow/WorkflowController.cs
  - src/CvReview.Api/Features/Workflow/SubmitApplicationUseCase.cs
  - src/CvReview.Api/Features/Workflow/TransitionRecorder.cs   # new
  - src/CvReview.Api/Features/Workflow/WorkflowStepQueries.cs   # new
  - src/CvReview.Api/Features/Workflow/WorkflowDtos.cs   # new
  - src/CvReview.Api/Features/Workflow/ClaimApplicationUseCase.cs   # new
  - src/CvReview.Api/Features/Workflow/ApproveApplicationUseCase.cs   # new
  - src/CvReview.Api/Features/Workflow/RejectApplicationUseCase.cs   # new
  - src/CvReview.Api/Features/Workflow/RequestInfoUseCase.cs   # new
  - src/CvReview.Api/Features/Workflow/ResubmitApplicationUseCase.cs   # new
  - tests/CvReview.Api.Tests/Workflow/ReviewFlowTests.cs   # new
  - tests/CvReview.Api.Tests/Workflow/ReviewPermissionTests.cs   # new
  - tests/CvReview.Api.Tests/Workflow/ReviewConcurrencyTests.cs   # new
model: sonnet
risk: high
ui_verify: none
status: needs-human
---

## Objective
Đưa máy trạng thái ra HTTP: người duyệt đúng vai trò nhận hồ sơ, duyệt (sang bước sau hoặc hoàn tất), từ chối, yêu
cầu bổ sung; người nộp nộp lại. Mỗi hành động ghi review + audit trong đúng một transaction và chống xung đột bằng
`rowVersion`.

## Definition of Done
- [ ] TC-70, TC-71, TC-72 xanh trong `ReviewFlowTests`.
- [ ] TC-73, TC-74, TC-76, TC-77 xanh trong `ReviewPermissionTests`.
- [ ] TC-75, TC-78 xanh trong `ReviewConcurrencyTests`.
- [ ] TC-66, TC-67 (submit) vẫn xanh sau khi submit chuyển sang dùng `TransitionRecorder`.
- [x] Mỗi use case gọi `SaveChangesAsync` đúng một lần (đọc code), không bắt exception nào.

## Wiring
- Adds: 5 action mới trên `WorkflowController`, 5 use case, `TransitionRecorder`, `WorkflowStepQueries`.
- Called from: `WorkflowController` (đã có từ task-006, route `api/applications/{id:long}`).
- Reachable from: `POST /api/applications/{id}/claim`, `/approve`, `/reject`, `/request-info`, `/resubmit`.

## Context
**DTO (`WorkflowDtos.cs`)**: `public sealed record ApproveRequest(uint RowVersion, string? Comment);` `public sealed record ReasonRequest(uint RowVersion, string? Reason);` Claim và resubmit dùng `RowVersionRequest` (task-004).

**`TransitionRecorder(AppDbContext db, TimeProvider clock) : IUseCase`** — nơi **duy nhất** ghi hệ quả của một chuyển trạng thái (nhóm 3 thêm outbox vào đây):
```csharp
public void Record(Application app, ApplicationStatus fromStatus, long actorId, string action,
    string? detail = null, Review? review = null)
```
thêm `AuditLog.Record(app, actorId, action, fromStatus, now, detail)` và `review` (nếu có) vào DbContext; không gọi `SaveChanges`.
Sửa `SubmitApplicationUseCase` để dùng `recorder.Record(app, from, user.Id, AuditActions.Submitted)` thay vì tự thêm `AuditLog`.

**`WorkflowStepQueries`** (static extension trên `AppDbContext`): `Task<WorkflowStep> GetCurrentStepAsync(Application app, CancellationToken ct)` — `CurrentStepId` null hoặc không thấy → `DomainException(invalid_transition, "Application is not at a workflow step.")`; `Task<WorkflowStep?> FindNextStepAsync(Application app, WorkflowStep current, CancellationToken ct)` — cùng `ApplicationTypeId`, `StepOrder > current.StepOrder`, nhỏ nhất.

**Use case** (đều `sealed : IUseCase`, nhận `ApplicationLoader`, `AppDbContext`, `ICurrentUser`, `TimeProvider`, `TransitionRecorder`; mỗi cái: load với `rowVersion` → ghi `from = app.Status` → gọi domain → `recorder.Record` → `SaveChangesAsync` một lần → `loader.ToStateAsync`):
- Claim: `step = await db.GetCurrentStepAsync(app, ct)` (với Draft, `CurrentStepId` null → `invalid_transition`, đúng kết quả mong muốn); `app.Claim(user.Id, user.Role, step, now)`; action `claimed`, không review.
- Approve: `current = GetCurrentStepAsync`; `next = FindNextStepAsync`; `Comment` > 2000 ký tự → `DomainException(invalid_input)`; `app.Approve(user.Id, next, now)`; review `Review.Record(app, current.Id, user.Id, ReviewDecision.Approved, r.Comment, now)`; action `approved`, detail = comment.
- Reject: `current`; `app.Reject(user.Id, r.Reason, now)`; review `Rejected` với comment = reason; action `rejected`, detail = reason đã trim.
- RequestInfo: như Reject với `app.RequestInfo`, `ReviewDecision.NeedsInfo`, action `info_requested`.
- Resubmit: load `includeDocuments: true`; `app.Resubmit(user.Id, now)`; action `resubmitted`, không review.
- Review phải dùng `current.Id` đọc **trước** khi gọi domain (Approve đổi `CurrentStepId`).
- Hồ sơ đã chốt phải ra `application_closed` chứ không phải lỗi "không có bước": với Approved/Rejected, `CurrentStepId` vẫn còn giá trị nên `GetCurrentStepAsync` trả bước cũ, rồi domain ném `application_closed`. Giữ nguyên hành vi đó, không thêm nhánh riêng.

**Controller** (thêm vào `WorkflowController`): `[HttpPost("claim")]`, `[HttpPost("approve")]`, `[HttpPost("reject")]`, `[HttpPost("request-info")]` có `[Authorize(Roles = "Lecturer,Dean")]`; `[HttpPost("resubmit")]` chỉ `[Authorize]`. Tất cả trả 200 `ApplicationStateDto`. Student gọi endpoint người duyệt → 403 `forbidden` do ProblemDetails của task-003.

**Test**
- Tạo hồ sơ nộp bằng `ApplicationFlow.CreateSubmittedAsync`; TC-70 tạo bằng `POST /api/applications` (để có audit `created` đi qua API) rồi upload + submit.
- TC-70 kiểm audit qua `WithDbAsync`: theo `CreatedAt, Id`: `created(null→Draft)`, `submitted(Draft→Submitted)`, `claimed(Submitted→InReview)`, `approved(InReview→Submitted)`, `claimed(Submitted→InReview)`, `approved(InReview→Approved)`; `reviews` có 2 dòng (step 1 và 2, round 1).
- TC-74: lecturer1 tự tạo + nộp hồ sơ (`CreateSubmittedAsync(f, lecturerClient, SeedUsers.Lecturer1)`).
- TC-75: hai client (lecturer1, lecturer2) gửi `claim` cùng rowVersion bằng `Task.WhenAll`; đúng một 200 và một 409 (`concurrency_conflict` hoặc `invalid_transition`, tùy thứ tự commit); qua DB: `AssigneeId` là người có 200, đúng một audit `claimed`.
- TC-78: claim xong, approve với rowVersion **trước** khi claim → 409 `concurrency_conflict`; số review và audit không đổi.
- TC-77: dựng Approved bằng luồng TC-70 và Rejected bằng reject; thử claim/approve/reject/request-info (lecturer1), resubmit/`PUT`/upload (student1) → 409 `application_closed`.

## Constraints / Do NOT touch
- Không sửa Domain, migration, `ApplicationLoader`, controller khác.
- Không thêm endpoint "trả lại hồ sơ" (ngoài bảng chuyển trạng thái).

## Self-check
- Ở gốc repo (cần `CVR_TEST_PG`): `dotnet test tests/CvReview.Api.Tests --nologo --filter "FullyQualifiedName~CvReview.Api.Tests.Workflow"`
- Ở gốc repo: `dotnet format CvReview.slnx --include src/CvReview.Api/Features/Workflow tests/CvReview.Api.Tests/Workflow --verify-no-changes`
