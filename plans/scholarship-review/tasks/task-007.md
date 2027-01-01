---
id: task-007
title: Thêm chuyển trạng thái duyệt vào domain và bảng reviews
group: 2
depends_on: [task-006]
files:
  - src/CvReview.Domain/Application.cs
  - src/CvReview.Domain/AuditActions.cs
  - src/CvReview.Domain/ReviewDecision.cs   # new
  - src/CvReview.Domain/Review.cs   # new
  - src/CvReview.Api/Data/AppDbContext.cs
  - src/CvReview.Api/Data/Configurations/ReviewConfiguration.cs   # new
  - src/CvReview.Api/Data/Migrations/   # new — generated: AddReviews + updated AppDbContextModelSnapshot
  - tests/CvReview.Domain.Tests/DomainTestData.cs
  - tests/CvReview.Domain.Tests/ApplicationDraftTests.cs
  - tests/CvReview.Domain.Tests/ApplicationSubmitTests.cs
  - tests/CvReview.Domain.Tests/ApplicationReviewTests.cs   # new
  - tests/CvReview.Domain.Tests/TransitionMatrixTests.cs   # new
  - tests/CvReview.Api.Tests/Data/ReviewUniquenessTests.cs   # new
model: sonnet
risk: high
ui_verify: none
status: needs-human
---

## Objective
Hoàn thiện máy trạng thái trong `Application` (nhận, duyệt, từ chối, yêu cầu bổ sung, nộp lại) đúng bảng chuyển trạng
thái và 7 quy tắc nghiệp vụ, thêm entity `Review` và bảng `reviews` với unique `(application_id, step_id, round)`.

## Definition of Done
- [x] TC-20 … TC-33 xanh trong `ApplicationReviewTests`.
- [x] TC-34 xanh trong `TransitionMatrixTests`: một `[Theory]` với `MemberData` sinh **mọi** cặp (trạng thái × hành động) không có trong bảng — 6 trạng thái × 9 hành động (UpdateDraft, AddDocument, RemoveDocument, Submit, Claim, Approve, Reject, RequestInfo, Resubmit) trừ 12 cặp hợp lệ = 42 cặp — mỗi cặp gọi với đúng người để lỗi duy nhất còn lại là chuyển đổi.
- [ ] TC-79 xanh trong `ReviewUniquenessTests` (PostgreSQL thật).
- [x] `DomainTestData.ForceStatus` (reflection) bị xóa; mọi trạng thái trong test được dựng bằng method thật qua `DomainTestData.InStatus(ApplicationStatus status, int atStep = 1)`; TC-1 … TC-10 vẫn xanh.
- [x] `dotnet ef migrations add AddReviews -p src/CvReview.Api -o Data/Migrations` đã chạy; migration chỉ tạo bảng `reviews` + index; `InitialCreate` không đổi; `has-pending-model-changes` sạch.

## Wiring
- Adds: `Claim`, `Approve`, `Reject`, `RequestInfo`, `Resubmit` trên `Application`; `Review`, `ReviewDecision`; `DbSet<Review> Reviews`.
- Called from: use case của task-008 (cùng nhóm 2).
- Reachable from: `POST /api/applications/{id}/claim|approve|reject|request-info|resubmit` (task-008).

## Context
**Method mới** (chữ ký và kết quả ở SYSTEM-CONTEXT § Domain methods; thứ tự kiểm cố định ở đó):
- `Claim(long reviewerId, UserRole reviewerRole, WorkflowStep currentStep, DateTimeOffset now)`: `currentStep.Id != CurrentStepId` → `ArgumentException` (lỗi lập trình). Sau kiểm closed và `Status == Submitted`: `reviewerRole != currentStep.RequiredRole` → `wrong_role`; rồi `reviewerId == ApplicantId` → `own_application` (QT4).
- `Approve(long reviewerId, WorkflowStep? nextStep, DateTimeOffset now)`: đúng đoạn code mẫu của đề bài, thêm kiểm closed, `UpdatedAt`, và `nextStep.ApplicationTypeId != ApplicationTypeId` → `ArgumentException`. `AssigneeId != reviewerId` → `not_assignee`.
- `Reject(long reviewerId, string? reason, DateTimeOffset now)` và `RequestInfo(long reviewerId, string? reason, DateTimeOffset now)`: lý do `Trim()`; null/rỗng → `reason_required`; > `MaxReasonLength` (2000) → `invalid_input`. Domain không lưu lý do (nó nằm ở `Review.Comment` và `AuditLog.Detail`).
- `Resubmit(long actorId, DateTimeOffset now)`: chỉ từ NeedsInfo; `not_applicant`; 0 tài liệu → `no_documents`; `Round += 1`; `CurrentStepId` giữ nguyên (QT6).
- Cũng phải kiểm `AssigneeId != reviewerId` ở `Approve/Reject/RequestInfo` dù Claim đã chặn tự duyệt — phòng hai lớp.

**`Review`** (shape ở Shared names): constructor private rỗng cho EF; `Record` đặt `Application = app`, `ApplicationId = app.Id`, `Round = app.Round`, `Comment` = `comment?.Trim()` (rỗng → null, cắt 2000).

**`AuditActions`**: thêm `Claimed`, `Approved`, `Rejected`, `InfoRequested`, `Resubmitted` với giá trị ở SYSTEM-CONTEXT.

**`ReviewConfiguration`**: `Decision` string 20; `Comment` 2000; unique `(ApplicationId, StepId, Round)`; `HasOne(r => r.Application).WithMany().HasForeignKey(r => r.ApplicationId).OnDelete(Restrict)`; FK `StepId` → `WorkflowStep` Restrict; FK `ReviewerId` → `User` Restrict.

**`DomainTestData.InStatus`**: Draft (có 1 tài liệu) → Submitted (Submit step1) → InReview (Claim bởi lecturer id 100) → Approved (approve step1 với next step2, claim dean id 200, approve null) → Rejected (reject) → NeedsInfo (request-info). `atStep: 2` đưa Submitted/InReview/NeedsInfo sang bước 2. Applicant id 1. Thêm hằng `LecturerId = 100`, `DeanId = 200`.

**TC-79**: qua `ApiFactory.WithDbAsync`, tạo hồ sơ Submitted bằng domain (lưu), thêm `Review.Record(app, 1, lecturerId, Approved, null, now)` hai lần trong hai lần `SaveChangesAsync` riêng; lần hai `Assert.ThrowsAsync<DbUpdateException>` và `((PostgresException)ex.InnerException!).SqlState == "23505"`.

## Constraints / Do NOT touch
- Không sửa migration `InitialCreate`. Không sửa use case hay controller của nhóm 1.
- Không đổi chữ ký các method của nhóm 1.

## Self-check
- Ở gốc repo: `dotnet test tests/CvReview.Domain.Tests --nologo`
- Ở gốc repo: `dotnet tool restore` rồi `dotnet ef migrations has-pending-model-changes -p src/CvReview.Api`
- Ở gốc repo (cần `CVR_TEST_PG`): `dotnet test tests/CvReview.Api.Tests --nologo --filter "FullyQualifiedName~ReviewUniquenessTests"`
- Ở gốc repo: `dotnet format CvReview.slnx --include src/CvReview.Domain src/CvReview.Api/Data tests/CvReview.Domain.Tests tests/CvReview.Api.Tests/Data --verify-no-changes`
