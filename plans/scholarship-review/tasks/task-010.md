---
id: task-010
title: Gửi email qua outbox với worker nền và gửi lại khi lỗi
group: 3
depends_on: [task-008]
files:
  - src/CvReview.Domain/OutboxMessage.cs   # new
  - src/CvReview.Api/CvReview.Api.csproj
  - src/CvReview.Api/appsettings.json
  - src/CvReview.Api/Program.cs
  - src/CvReview.Api/Data/AppDbContext.cs
  - src/CvReview.Api/Data/Configurations/OutboxMessageConfiguration.cs   # new
  - src/CvReview.Api/Data/Migrations/   # new — generated: AddOutbox + updated AppDbContextModelSnapshot
  - src/CvReview.Api/Features/Workflow/TransitionRecorder.cs
  - src/CvReview.Api/Outbox/OutboxOptions.cs   # new
  - src/CvReview.Api/Outbox/OutboxMessageTypes.cs   # new
  - src/CvReview.Api/Outbox/StatusChangedPayload.cs   # new
  - src/CvReview.Api/Outbox/StatusEmailComposer.cs   # new
  - src/CvReview.Api/Outbox/IOutboxDispatcher.cs   # new
  - src/CvReview.Api/Outbox/OutboxDispatcher.cs   # new
  - src/CvReview.Api/Outbox/OutboxWorker.cs   # new
  - src/CvReview.Api/Outbox/OutboxSetup.cs   # new
  - src/CvReview.Api/Email/EmailOptions.cs   # new
  - src/CvReview.Api/Email/IEmailSender.cs   # new
  - src/CvReview.Api/Email/SmtpEmailSender.cs   # new
  - tests/CvReview.Api.Tests/Infrastructure/ApiFactory.cs
  - tests/CvReview.Api.Tests/Outbox/FakeEmailSender.cs   # new
  - tests/CvReview.Api.Tests/Outbox/OutboxEnqueueTests.cs   # new
  - tests/CvReview.Api.Tests/Outbox/OutboxDispatcherTests.cs   # new
  - tests/CvReview.Api.Tests/Outbox/OutboxWorkerTests.cs   # new
  - tests/CvReview.Api.Tests/Outbox/EmailConfigTests.cs   # new
model: sonnet
risk: high
ui_verify: none
status: todo
---

## Objective
Báo kết quả cho người nộp bằng email mà không để việc gửi ảnh hưởng tới việc duyệt: chuyển trạng thái ghi một
`outbox_messages` trong cùng transaction, worker nền lấy message theo lease, gửi qua SMTP (Mailpit khi dev), lỗi thì
thử lại với backoff có trần, quá số lần thì dừng.

## Definition of Done
- [ ] TC-90, TC-91 xanh trong `OutboxEnqueueTests`.
- [ ] TC-92, TC-93, TC-94, TC-95, TC-96 xanh trong `OutboxDispatcherTests` (PostgreSQL thật, `FakeTimeProvider`, `FakeEmailSender`).
- [ ] TC-98 xanh trong `OutboxWorkerTests`; TC-97 xanh trong `EmailConfigTests`.
- [ ] `dotnet ef migrations add AddOutbox -p src/CvReview.Api -o Data/Migrations` đã chạy; chỉ tạo bảng `outbox_messages` + index lọc; `has-pending-model-changes` sạch.
- [ ] Chạy app ở Development cùng Mailpit (`localhost:1025`, UI `http://localhost:8025`): duyệt xong bước cuối → trong ~5 giây thấy email trong Mailpit.

## Wiring
- Adds: `OutboxMessage`, `OutboxDispatcher : IOutboxDispatcher`, `OutboxWorker : BackgroundService`, `SmtpEmailSender : IEmailSender`, `OutboxSetup.AddOutbox(this IServiceCollection, IConfiguration)`.
- Called from: `Program.cs` thêm `builder.Services.AddOutbox(builder.Configuration);` ngay sau `AddCvReviewInfrastructure`; `TransitionRecorder.Record` thêm outbox message.
- Reachable from: mọi `POST …/approve` (bước cuối), `…/reject`, `…/request-info`; worker chạy cùng app khi `Outbox:Enabled = true`.

## Context
**`OutboxMessage`** (Domain): `Guid Id; string Type; string Payload; DateTimeOffset CreatedAt; DateTimeOffset? ProcessedAt; int Attempts; DateTimeOffset? NextAttemptAt; string? LastError`. `static OutboxMessage Create(string type, string payloadJson, DateTimeOffset now)` → `Id = Guid.CreateVersion7(now)`, `NextAttemptAt = now`. `void MarkProcessed(DateTimeOffset now)` → `ProcessedAt = now; NextAttemptAt = null; LastError = null`. `void MarkFailed(string error, DateTimeOffset? nextAttemptAt)` → `Attempts += 1; LastError = error` (cắt 1000 ký tự)`; NextAttemptAt = nextAttemptAt`. `NextAttemptAt == null && ProcessedAt == null` nghĩa là đã bỏ cuộc.

**`OutboxMessageConfiguration`**: `Type` 100; `Payload` `jsonb`; `LastError` 1000; `Id` `ValueGeneratedNever()`; index `(NextAttemptAt)` với `HasFilter("processed_at IS NULL")`.

**Ghi outbox — `TransitionRecorder.Record`**: sau khi thêm audit/review, nếu `app.Status` là `Approved`, `Rejected` hoặc `NeedsInfo` → `db.OutboxMessages.Add(OutboxMessage.Create(OutboxMessageTypes.StatusChanged, JsonSerializer.Serialize(new StatusChangedPayload(app.Id, app.ApplicantId, app.Status.ToString(), reason), JsonSerializerOptions.Web), now))` với `reason = app.Status == Approved ? null : detail`. `OutboxMessageTypes.StatusChanged = "application.status_changed"`. `StatusChangedPayload(long ApplicationId, long ApplicantId, string ToStatus, string? Reason)`. Không gọi `SaveChanges` (use case làm, một lần).

**`OutboxOptions`** (section `Outbox`): `Enabled` true, `PollIntervalSeconds` 5 (1..300), `BatchSize` 20 (1..100), `LeaseSeconds` 120 (10..3600), `MaxAttempts` 8 (1..50), `BaseDelaySeconds` 30 (1..3600), `MaxDelaySeconds` 3600 (≥ BaseDelay). **`EmailOptions`** (section `Email`): `SmtpHost` "localhost", `SmtpPort` 1025 (1..65535), `UseStartTls` false, `FromAddress` "no-reply@cvreview.local", `FromName` "CvReview", `TimeoutSeconds` 15 (1..120). Cả hai `Bind` + `Validate` với message nêu đúng key (ví dụ `"Email:SmtpHost is required."`, `"Email:SmtpPort must be between 1 and 65535."`) + `ValidateOnStart`. Thêm hai section với đúng các giá trị mặc định này vào `appsettings.json`.

**`OutboxSetup.AddOutbox`**: đăng ký options; `AddScoped<IOutboxDispatcher, OutboxDispatcher>()`; `AddSingleton<IEmailSender, SmtpEmailSender>()`; `AddSingleton<StatusEmailComposer>()`; `AddHostedService<OutboxWorker>()` **chỉ khi** `config.GetValue("Outbox:Enabled", true)`.

**`OutboxDispatcher(AppDbContext, IEmailSender, StatusEmailComposer, IOptions<OutboxOptions>, TimeProvider, ILogger<OutboxDispatcher>)`**, `Task<int> ProcessBatchAsync(CancellationToken ct)` trả số message đã lấy:
1. `now = clock.GetUtcNow()`; lấy và lease trong **một câu lệnh**, tự commit (không mở transaction, không giữ khóa khi gửi — BE-14, BE-29):
   ```csharp
   var leaseUntil = now.AddSeconds(o.LeaseSeconds);
   var batch = await db.OutboxMessages.FromSql($"""
       UPDATE outbox_messages SET next_attempt_at = {leaseUntil}
       WHERE id IN (SELECT id FROM outbox_messages
                    WHERE processed_at IS NULL AND next_attempt_at IS NOT NULL AND next_attempt_at <= {now}
                    ORDER BY created_at, id LIMIT {o.BatchSize}
                    FOR UPDATE SKIP LOCKED)
       RETURNING *
       """).ToListAsync(ct);
   ```
   Gọi thẳng `ToListAsync`, không nối thêm LINQ nào (SQL không-compose được).
2. Từng message, độc lập (C-6): `try` → `composer.ComposeAsync(db, message, ct)` trả `EmailMessage` (đọc email người nộp và tiêu đề hồ sơ `AsNoTracking`; payload hỏng, `Type` lạ, `ToStatus` lạ, người hoặc hồ sơ không có → `InvalidOperationException`) → `using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct); cts.CancelAfter(TimeSpan.FromSeconds(email.TimeoutSeconds));` → `sender.SendAsync(email, cts.Token)` → `message.MarkProcessed(clock.GetUtcNow())`.
   `catch (Exception ex) when (!ct.IsCancellationRequested)` → `attempts = message.Attempts + 1`; `next = attempts >= MaxAttempts ? null : clock.GetUtcNow() + min(BaseDelay × 2^(attempts−1), MaxDelay) + jitter` với `jitter = delay × Random.Shared.NextDouble() × 0.1`; `message.MarkFailed($"{ex.GetType().Name}: {ex.Message}", next)`; log `Warning` "Outbox message {MessageId} failed (attempt {Attempts})" hoặc `Error` "Outbox message {MessageId} gave up after {Attempts} attempts" khi `next == null`. Không log địa chỉ email.
   Hủy do `ct` (app tắt) → để exception bay lên; lease hết hạn thì message được lấy lại.
3. `await db.SaveChangesAsync(ct)` sau **mỗi** message (một message lỗi không làm mất kết quả của cái khác).

**`StatusEmailComposer`**: `EmailMessage(string To, string Subject, string TextBody, string MessageId)` với `MessageId = $"{message.Id}@cvreview.local"` (người nhận lọc trùng khi bị gửi hai lần). Nội dung: Approved — tiêu đề `Hồ sơ #{id} đã được duyệt`, thân `Hồ sơ "{title}" của bạn đã được duyệt.`; Rejected — `Hồ sơ #{id} bị từ chối`, thân có `Lý do: {reason}`; NeedsInfo — `Hồ sơ #{id} cần bổ sung`, thân có `Lý do: {reason}` và `Vui lòng cập nhật hồ sơ và nộp lại.`

**`SmtpEmailSender(IOptions<EmailOptions>)`** (MailKit 5.2.1, thêm `PackageReference` vào csproj): mỗi lần gửi `using var client = new SmtpClient { Timeout = TimeoutSeconds * 1000 }`; `ConnectAsync(host, port, UseStartTls ? SecureSocketOptions.StartTls : SecureSocketOptions.None, ct)`; `SendAsync(mime, ct)`; `DisconnectAsync(true, ct)`. `MimeMessage.MessageId = email.MessageId`, thân `TextPart("plain")`.

**`OutboxWorker(IServiceScopeFactory, IOptions<OutboxOptions>, TimeProvider, ILogger<OutboxWorker>) : BackgroundService`**: vòng `while (!stoppingToken.IsCancellationRequested)`: tạo scope, `ProcessBatchAsync(stoppingToken)`; `catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }`; `catch (Exception ex) { log Error; processed = 0; }`; nếu `processed < BatchSize` → `await Task.Delay(TimeSpan.FromSeconds(PollIntervalSeconds), timeProvider, stoppingToken)` (OCE khi dừng → `break`).

**Test**
- `ApiFactory`: thêm `Outbox:Enabled = "false"` vào các `UseSetting` mặc định (trước `ExtraSettings`) để worker không chạy ngầm trong test khác.
- `FakeEmailSender : IEmailSender`: `ConcurrentQueue<EmailMessage> Sent`; `Func<EmailMessage, Exception?> FailWith` (null = thành công). `OutboxFactory : ApiFactory` đăng ký `FakeEmailSender` singleton thay `IEmailSender` và `FailingSaveInterceptor` (cho TC-91); thêm `ExtraSettings` `Outbox:MaxAttempts = "3"` cho TC-94 bằng một factory con riêng.
- Gọi dispatcher trực tiếp: `using var scope = factory.Services.CreateScope(); scope.ServiceProvider.GetRequiredService<IOutboxDispatcher>().ProcessBatchAsync(ct)`. Tiến thời gian bằng `factory.Clock.Advance(...)`.
- TC-93: sau lần 1, `next_attempt_at` ∈ `[now + 30s, now + 33s]`; tiến 10 giây → chạy → sender không được gọi; tiến thêm 30 giây → chạy → gửi được.
- TC-96 (hai phần): (a) đang gửi thì không ai lấy lại — `FakeEmailSender.FailWith` chờ một `TaskCompletionSource` trước khi trả về; dispatcher A chạy trên một scope (không await ngay); khi sender đã được gọi, dispatcher B trên scope thứ hai chạy → trả 0; giải phóng sender, await A → message đã xử lý. (b) lease của một instance đã chết — tạo message, đặt thẳng `next_attempt_at = now + 120s` bằng `ExecuteSqlInterpolatedAsync`; chạy → 0; `Clock.Advance(121s)`; chạy → 1.
- TC-98: `IOutboxDispatcher` giả ném lần gọi 1, trả 0 lần 2, báo qua `TaskCompletionSource`; dựng `OutboxWorker` bằng `ServiceCollection` nhỏ (scope factory trả dispatcher giả), `PollIntervalSeconds = 1`, `FakeTimeProvider`; `StartAsync`, đợi lần 1 (timeout 5 s), `Advance(1s)`, đợi lần 2 (timeout 5 s), `StopAsync`.
- TC-97: `WebApplicationFactory<Program>` thường với `ConnectionStrings:Default = "Host=localhost;Database=unused"`, khóa JWT test, `Storage:RootPath` tạm, và `Email:SmtpHost = ""` (rồi `Email:SmtpPort = "0"`) → `CreateClient()` ném, message chứa đúng key. Không cần PostgreSQL.

## Constraints / Do NOT touch
- Không gửi email ở bất cứ đâu ngoài `OutboxDispatcher`. Không sửa use case nhóm 2 ngoài `TransitionRecorder`.
- Không sửa migration cũ.

## Self-check
- Ở gốc repo: `dotnet tool restore` rồi `dotnet ef migrations has-pending-model-changes -p src/CvReview.Api`
- Ở gốc repo (cần `CVR_TEST_PG`): `dotnet test tests/CvReview.Api.Tests --nologo --filter "FullyQualifiedName~CvReview.Api.Tests.Outbox"`
- Ở gốc repo: `dotnet format CvReview.slnx --include src/CvReview.Api src/CvReview.Domain tests/CvReview.Api.Tests --verify-no-changes`
