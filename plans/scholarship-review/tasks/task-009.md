---
id: task-009
title: Thêm hàng chờ duyệt và lịch sử hồ sơ
group: 2
depends_on: [task-007]
files:
  - src/CvReview.Api/Features/Workflow/ReviewQueueController.cs   # new
  - src/CvReview.Api/Features/Workflow/ListReviewQueueUseCase.cs   # new
  - src/CvReview.Api/Features/Workflow/GetApplicationHistoryUseCase.cs   # new
  - src/CvReview.Api/Features/Workflow/HistoryDtos.cs   # new
  - tests/CvReview.Api.Tests/Workflow/ReviewQueueTests.cs   # new
  - tests/CvReview.Api.Tests/Workflow/ApplicationHistoryTests.cs   # new
model: haiku
risk: high
ui_verify: none
status: needs-human
---

## Objective
Cho người duyệt xem danh sách hồ sơ đang chờ ở bước của vai trò mình (trừ hồ sơ của chính họ), và cho người được
phép xem hồ sơ đọc lịch sử chuyển trạng thái. Chỉ đọc, không sửa gì.

## Definition of Done
- [ ] TC-80, TC-82 xanh trong `ReviewQueueTests`.
- [ ] TC-81 xanh trong `ApplicationHistoryTests`.
- [ ] Không có action `PUT`/`PATCH`/`DELETE` nào trên `…/history` (kiểm 405 trong TC-81).

## Wiring
- Adds: `ReviewQueueController` với 2 action; 2 use case.
- Called from: routing controller. Không sửa `WorkflowController` (task-008 đang sửa nó song song).
- Reachable from: `GET /api/me/review-queue`, `GET /api/applications/{id}/history`.

## Context
**`HistoryDtos.cs`**: `public sealed record AuditEntryDto(long Id, string Action, string? FromStatus, string ToStatus, long ActorId, string? Detail, DateTimeOffset CreatedAt);`

**`ListReviewQueueUseCase.ExecuteAsync(string? status, bool? assignedToMe, int? page, int? pageSize, ct)`** → `PagedResult<ApplicationSummaryDto>`:
- `Paging.Validate`; `EnumQuery.Parse<ApplicationStatus>(status, "status")`; giá trị khác `Submitted`/`InReview` → `ApiException(400, validation_failed, "status must be Submitted or InReview.")`.
- Truy vấn `AsNoTracking`: `from a in db.Applications join s in db.WorkflowSteps on a.CurrentStepId equals s.Id where s.RequiredRole == user.Role && a.ApplicantId != user.Id && (a.Status == Submitted || a.Status == InReview)`; thêm `a.Status == parsed` nếu có; `assignedToMe == true` → `a.AssigneeId == user.Id`.
- Thứ tự: `UpdatedAt` tăng dần (chờ lâu nhất lên đầu), rồi `Id` tăng dần. `Total = CountAsync` trên cùng truy vấn đã lọc.
- Chiếu ra record trung gian giữ enum + `s.StepOrder`, đổi `Status.ToString()` trong bộ nhớ (như `ListMyApplicationsUseCase` của task-005).

**`GetApplicationHistoryUseCase.ExecuteAsync(long id, ct)`** → `IReadOnlyList<AuditEntryDto>`: hồ sơ phải nằm trong `db.Applications.AsNoTracking().VisibleTo(user)` (không → `ApiException(404, not_found, "Application not found.")`); `db.AuditLogs.AsNoTracking().Where(l => l.ApplicationId == id).OrderBy(l => l.CreatedAt).ThenBy(l => l.Id).Take(500)` (C-18); enum đổi sang chuỗi trong bộ nhớ.

**Controller** `[ApiController] [Authorize] [Route("api")]`:
- `[HttpGet("me/review-queue")] [Authorize(Roles = "Lecturer,Dean")]` với `[FromQuery] string? status, [FromQuery] bool? assignedToMe, [FromQuery] int? page, [FromQuery] int? pageSize`.
- `[HttpGet("applications/{id:long}/history")]` → 200.

**Test**
- Dựng mọi trạng thái trước bằng domain qua `WithDbAsync` (không gọi endpoint của task-008, vì task đó chạy song song): tạo hồ sơ với `ApplicationFlow.CreateSubmittedAsync`, rồi trong `WithDbAsync` tải hồ sơ (`Include(Documents)`), gọi `app.Claim(...)`, `app.Approve(...)`, `app.RequestInfo(...)`, `app.Resubmit(...)` với id người dùng đọc từ bảng `users` theo email, rồi `SaveChangesAsync`.
- `ReviewQueueTests.Queue_shows_only_own_role_step_and_not_own_applications` (TC-80, một `[Fact]`): hồ sơ A của student1 ở bước 1 (Submitted); hồ sơ B của student2 đưa tới bước 2 (Claim + Approve bởi lecturer2); hồ sơ C của lecturer1 ở bước 1. lecturer1 thấy A, không thấy B, C; sau khi lecturer1 Claim A, `assignedToMe=true` trả đúng A; `status=Approved` → 400 `validation_failed`; student1 gọi → 403 `forbidden`.
- TC-82: hồ sơ ở bước 2, dean1 Claim + RequestInfo, student Resubmit → có trong hàng chờ của dean1, không có ở lecturer1.
- TC-81: student1 và lecturer1 đọc được (thứ tự `created`, `submitted`, …); student2 → 404; `PUT` và `DELETE` `…/history` → 405 `method_not_allowed`.

## Constraints / Do NOT touch
- Không sửa `WorkflowController`, use case của task-008, Domain, migration.

## Self-check
- Ở gốc repo (cần `CVR_TEST_PG`): `dotnet test tests/CvReview.Api.Tests --nologo --filter "FullyQualifiedName~ReviewQueueTests|FullyQualifiedName~ApplicationHistoryTests"`
- Ở gốc repo: `dotnet format CvReview.slnx --include src/CvReview.Api/Features/Workflow tests/CvReview.Api.Tests/Workflow --verify-no-changes`
