---
id: task-003
title: "Dựng nền API: JWT, ProblemDetails, rate limit, OpenAPI"
group: 1
depends_on: [task-001]
files:
  - src/CvReview.Api/Program.cs
  - src/CvReview.Api/Auth/JwtOptions.cs   # new
  - src/CvReview.Api/Auth/JwtTokenService.cs   # new
  - src/CvReview.Api/Auth/ICurrentUser.cs   # new
  - src/CvReview.Api/Auth/HttpCurrentUser.cs   # new
  - src/CvReview.Api/Auth/AuthSetup.cs   # new
  - src/CvReview.Api/Errors/ApiException.cs   # new
  - src/CvReview.Api/Errors/ApiErrorCodes.cs   # new
  - src/CvReview.Api/Errors/ApiExceptionHandler.cs   # new
  - src/CvReview.Api/Errors/ProblemSetup.cs   # new
  - src/CvReview.Api/Features/IUseCase.cs   # new
  - src/CvReview.Api/Features/UseCaseRegistration.cs   # new
  - tests/CvReview.Api.Tests/Auth/JwtTokenServiceTests.cs   # new
  - tests/CvReview.Api.Tests/Errors/ApiExceptionHandlerTests.cs   # new
model: sonnet
risk: high
ui_verify: none
status: done
---

## Objective
Dựng khung chạy của Web API: xác thực JWT, một dạng lỗi duy nhất (ProblemDetails + `code`), ánh xạ exception → HTTP,
rate limit cho đăng nhập, OpenAPI + Swagger UI, đăng ký use case tự động. Chưa có database (task-004 thêm).

## Definition of Done
- [x] TC-44: `Jwt:SigningKey` thiếu hoặc < 32 byte UTF-8 → app ném `OptionsValidationException` khi khởi động, message chứa `Jwt:SigningKey` (unit test gọi validator `JwtOptionsValidator` trực tiếp).
- [x] TC-48 (phần ánh xạ): unit test `ApiExceptionHandlerTests` dùng `DefaultHttpContext` với body là `MemoryStream`, gọi `TryHandleAsync` cho từng trường hợp và kiểm `StatusCode` + `code` trong JSON: mỗi mã `DomainErrors` → đúng status ở SYSTEM-CONTEXT § HTTP contract; `ApiException(404, not_found)` → 404; `DbUpdateConcurrencyException` → 409 `concurrency_conflict`; `DbUpdateException` bọc `PostgresException` SqlState 23505 → 409 `duplicate`; `InvalidOperationException` → 500 `internal_error` và body không chứa tên exception hay stack trace.
- [x] `JwtTokenServiceTests`: token có claim `sub` = userId, `role` = tên role, `jti`; `ExpiresAt` = clock + `AccessTokenMinutes` (dùng `FakeTimeProvider`); token kiểm được bằng cùng `TokenValidationParameters` mà `AuthSetup` dùng.
- [x] Một mã trong `DomainErrors` không có trong bảng ánh xạ → 500 `internal_error` và log error (không bao giờ để lọt ra như thành công). Có test cho một mã lạ tạo bằng `new DomainException("made_up", "x")`.
- [x] `dotnet run --project src/CvReview.Api` (Development) → `http://localhost:5080/swagger` mở được, `/openapi/v1.json` trả 200.

## Wiring
- Adds: `AuthSetup.AddJwtAuth(this IServiceCollection, IConfiguration)`, `ProblemSetup.AddApiProblems(this IServiceCollection)`, `UseCaseRegistration.AddUseCases(this IServiceCollection)`, `ApiExceptionHandler : IExceptionHandler`, `JwtTokenService`, `HttpCurrentUser : ICurrentUser`.
- Called from: `src/CvReview.Api/Program.cs` (task này viết lại toàn bộ).
- Reachable from: mọi request HTTP; task-004 thêm endpoint đăng nhập đầu tiên.

## Context
**`Program.cs`** theo đúng thứ tự:
```csharp
var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddJwtAuth(builder.Configuration);
builder.Services.AddApiProblems();
builder.Services.AddUseCases();
builder.Services.AddControllers().AddJsonOptions(o =>
    o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false)));
builder.Services.AddOpenApi();
// task-004 thêm: builder.Services.AddCvReviewInfrastructure(builder.Configuration);

var app = builder.Build();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.Use(async (ctx, next) => { ctx.Response.Headers.XContentTypeOptions = "nosniff"; await next(); });
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
    app.UseSwaggerUI(o => o.SwaggerEndpoint("/openapi/v1.json", "CvReview API v1"));
}
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();
app.MapControllers();
// task-004 thêm: khởi tạo DB khi Development
app.Run();

public partial class Program;
```
Để lại hai comment `// task-004 thêm:` đúng chỗ đó.

**`JwtOptions`** (`SectionName = "Jwt"`): `Issuer`, `Audience`, `SigningKey` (string), `AccessTokenMinutes` (int, 5..1440).
`JwtOptionsValidator : IValidateOptions<JwtOptions>` trả `Fail` với message nêu đúng key: `"Jwt:SigningKey must be at least 32 bytes."`, `"Jwt:Issuer is required."`, `"Jwt:Audience is required."`, `"Jwt:AccessTokenMinutes must be between 5 and 1440."`. Đăng ký `AddOptions<JwtOptions>().Bind(config.GetSection("Jwt")).ValidateOnStart()` + `AddSingleton<IValidateOptions<JwtOptions>, JwtOptionsValidator>()`.

**`AuthSetup.AddJwtAuth`**: `AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer()`; cấu hình `JwtBearerOptions` bằng
`services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme).Configure<IOptions<JwtOptions>>((o, jwt) => …)`:
`MapInboundClaims = false`; `TokenValidationParameters`: `ValidateIssuer/Audience/Lifetime/IssuerSigningKey = true`, `ValidAlgorithms = [SecurityAlgorithms.HmacSha256]`, `ClockSkew = TimeSpan.FromSeconds(30)`, `NameClaimType = "sub"`, `RoleClaimType = "role"`, khóa `SymmetricSecurityKey(Encoding.UTF8.GetBytes(SigningKey))`. Tách việc dựng `TokenValidationParameters` thành `internal static TokenValidationParameters CreateValidationParameters(JwtOptions o)` để test dùng lại. `AddAuthorization()`.
Cũng trong `AddJwtAuth`: `AddScoped<ICurrentUser, HttpCurrentUser>()`, `AddHttpContextAccessor()`, `AddSingleton<JwtTokenService>()`, và `AddAuthorization(o => o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())` — endpoint nào quên `[Authorize]` vẫn bị khóa (BE-1); endpoint công khai phải ghi `[AllowAnonymous]`.
Rate limiter (tên policy là hằng `public static class RateLimitPolicies { public const string Login = "login"; }` trong `AuthSetup.cs`): `AddRateLimiter(o => { o.RejectionStatusCode = 429; o.AddPolicy(RateLimitPolicies.Login, ctx => RateLimitPartition.GetFixedWindowLimiter(ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions { PermitLimit = <RateLimiting:LoginPermitPerMinute, mặc định 10>, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 })); o.OnRejected = … })`. `OnRejected` ghi header `Retry-After: 60` và viết ProblemDetails 429 `code = rate_limited`, `retryable = true` qua `IProblemDetailsService`. Đọc `PermitLimit` từ `IConfiguration` bên trong delegate policy (`ctx.RequestServices.GetRequiredService<IConfiguration>()`), để test đổi được bằng cấu hình.

**`HttpCurrentUser`**: đọc `sub` (parse `long`) và `role` (so đúng một trong `Enum.GetNames<UserRole>()`, không phân biệt hoa thường, không nhận chuỗi số). Thiếu/sai → `throw new ApiException(401, ApiErrorCodes.Unauthorized, "Invalid token claims.")`. Đọc lười khi truy cập property.

**`JwtTokenService(IOptions<JwtOptions>, TimeProvider)`**: `Create(userId, role)` dùng `Microsoft.IdentityModel.JsonWebTokens.JsonWebTokenHandler.CreateToken(SecurityTokenDescriptor)` (có sẵn qua JwtBearer) với claims `sub`, `role`, `jti = Guid.NewGuid()`, `IssuedAt/NotBefore = now`, `Expires = now + AccessTokenMinutes` (chuyển `UtcDateTime`).

**`ProblemSetup.AddApiProblems`**: `AddProblemDetails(o => o.CustomizeProblemDetails = ctx => { … })`: luôn thêm `traceId = Activity.Current?.Id ?? ctx.HttpContext.TraceIdentifier`; nếu chưa có `code` thì suy từ status: 400 `validation_failed`, 401 `unauthorized`, 403 `forbidden`, 404 `not_found`, 405 `method_not_allowed`, 413 `file_too_large`, 429 `rate_limited`, ≥ 500 `internal_error`; nếu chưa có `retryable` thì `true` khi status 429 hoặc ≥ 500, ngược lại `false`. Thêm `AddExceptionHandler<ApiExceptionHandler>()`. Cấu hình `ApiBehaviorOptions.InvalidModelStateResponseFactory` trả `ValidationProblemDetails` 400 có `code = validation_failed` (đi qua `ProblemDetailsFactory` để có `traceId`).

**`ApiExceptionHandler(IProblemDetailsService, ILogger<ApiExceptionHandler>)`**: ánh xạ theo SYSTEM-CONTEXT § HTTP contract; bảng ánh xạ mã domain → status là một `static readonly Dictionary<string,int>` duy nhất (C-26). Lỗi 4xx: log `Information` với `code`; 500: log `Error` kèm exception. `detail` của 500 = `"An unexpected error occurred."`; của lỗi khác = message exception. Viết qua `problemDetailsService.TryWriteAsync(new ProblemDetailsContext { HttpContext, ProblemDetails = …, Exception = ex })` với extension `code`. Trả `true`. `OperationCanceledException` khi `RequestAborted` đã hủy → trả `true` không viết body (client đã đi).

**`UseCaseRegistration.AddUseCases`**: quét `typeof(Program).Assembly`, mọi class không abstract implement `IUseCase` → `AddScoped(type)`.

Test project tham chiếu Api, có `Npgsql` transitively; tạo `PostgresException` cho test bằng constructor public `new PostgresException("dup", "ERROR", "ERROR", "23505")`.

## Constraints / Do NOT touch
- Chưa thêm DbContext, controller hay endpoint nào (task-004).
- Không package mới.

## Self-check
- Ở gốc repo: `dotnet build CvReview.slnx --nologo`
- Ở gốc repo: `dotnet test tests/CvReview.Api.Tests --nologo --filter "FullyQualifiedName~JwtTokenServiceTests|FullyQualifiedName~ApiExceptionHandlerTests"`
- Ở gốc repo: `dotnet format CvReview.slnx --include src/CvReview.Api tests/CvReview.Api.Tests --verify-no-changes`
