---
id: task-001
title: Tạo solution, project, cấu hình build và lỗi domain
group: 1
depends_on: []
files:
  - CvReview.slnx   # new
  - global.json   # new
  - Directory.Build.props   # new
  - .editorconfig   # new
  - .gitignore   # new
  - .config/dotnet-tools.json   # new
  - src/CvReview.Domain/CvReview.Domain.csproj   # new
  - src/CvReview.Domain/DomainException.cs   # new
  - src/CvReview.Domain/DomainErrors.cs   # new
  - src/CvReview.Domain/UserRole.cs   # new
  - src/CvReview.Api/CvReview.Api.csproj   # new
  - src/CvReview.Api/Program.cs   # new
  - src/CvReview.Api/appsettings.json   # new
  - src/CvReview.Api/appsettings.Development.json   # new
  - src/CvReview.Api/Properties/launchSettings.json   # new
  - tests/CvReview.Domain.Tests/CvReview.Domain.Tests.csproj   # new
  - tests/CvReview.Api.Tests/CvReview.Api.Tests.csproj   # new
model: haiku
risk: low
ui_verify: none
status: done
---

## Objective
Tạo khung solution .NET 10 gồm 4 project, cấu hình build chung, tool `dotnet-ef` cục bộ, file cấu hình ứng dụng, và
hai kiểu lỗi domain mà mọi task sau dùng. Không có logic nghiệp vụ.

## Definition of Done
- [x] `dotnet build CvReview.slnx --nologo` thành công, 0 warning, 0 error.
- [x] `dotnet format CvReview.slnx --verify-no-changes` thành công.
- [x] `dotnet tool restore` rồi `dotnet ef --version` in ra `10.0.16`.
- [x] `DomainException`, `DomainErrors` và `UserRole` đúng y hệt shape ở SYSTEM-CONTEXT § Shared names.
- [x] Không có file `Class1.cs`, `WeatherForecast*`, `UnitTest1.cs` hay test giả nào.

## Wiring
- Adds: solution và 4 project. `Program.cs` tạm thời chỉ khởi động app trống (task-003 sẽ thay).
- Called from: `CvReview.slnx` chứa cả 4 project; `CvReview.Api` tham chiếu `CvReview.Domain`; `CvReview.Domain.Tests` tham chiếu `CvReview.Domain`; `CvReview.Api.Tests` tham chiếu `CvReview.Api`.
- Reachable from: `dotnet run --project src/CvReview.Api`.

## Context
Viết tay nội dung các file dưới đây (không dùng `dotnet new webapi`/`xunit` để khỏi phải dọn file mẫu). Chỉ dùng
`dotnet new sln` để tạo solution.

1. Ở gốc repo: `dotnet new sln -n CvReview --format slnx` → `CvReview.slnx`. Sau khi tạo 4 csproj:
   `dotnet sln CvReview.slnx add src/CvReview.Domain src/CvReview.Api tests/CvReview.Domain.Tests tests/CvReview.Api.Tests`.
2. `global.json`: `{ "sdk": { "version": "10.0.300", "rollForward": "latestFeature" } }`.
3. `Directory.Build.props`:
   ```xml
   <Project>
     <PropertyGroup>
       <TargetFramework>net10.0</TargetFramework>
       <Nullable>enable</Nullable>
       <ImplicitUsings>enable</ImplicitUsings>
       <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
       <LangVersion>latest</LangVersion>
     </PropertyGroup>
   </Project>
   ```
4. `src/CvReview.Domain/CvReview.Domain.csproj`: `<Project Sdk="Microsoft.NET.Sdk">` không có PackageReference.
5. `src/CvReview.Api/CvReview.Api.csproj`: `<Project Sdk="Microsoft.NET.Sdk.Web">`, `ProjectReference` tới Domain,
   `PackageReference`: `Npgsql.EntityFrameworkCore.PostgreSQL` 10.0.4, `EFCore.NamingConventions` 10.0.1,
   `Microsoft.EntityFrameworkCore.Design` 10.0.16 (với `<PrivateAssets>all</PrivateAssets>` và
   `<IncludeAssets>runtime; build; native; contentfiles; analyzers; buildtransitive</IncludeAssets>`),
   `Microsoft.AspNetCore.Authentication.JwtBearer` 10.0.16, `Microsoft.AspNetCore.OpenApi` 10.0.16,
   `Swashbuckle.AspNetCore.SwaggerUI` 10.3.1, `Microsoft.Bcl.Cryptography` 10.0.16 (ghim bản vá cho gói transitive của JwtBearer, bản 10.0.2 bị NU1903; không tắt NuGetAudit). Thêm
   `<ItemGroup><InternalsVisibleTo Include="CvReview.Api.Tests" /></ItemGroup>`.
6. `tests/CvReview.Domain.Tests/CvReview.Domain.Tests.csproj`: `Microsoft.NET.Sdk`, `<IsPackable>false</IsPackable>`,
   `<IsTestProject>true</IsTestProject>`, packages `Microsoft.NET.Test.Sdk` 18.13.0, `xunit` 2.9.3,
   `xunit.runner.visualstudio` 3.1.5 (PrivateAssets all), `<Using Include="Xunit" />`, ProjectReference tới Domain.
7. `tests/CvReview.Api.Tests/CvReview.Api.Tests.csproj`: như trên, thêm `Microsoft.AspNetCore.Mvc.Testing` 10.0.16 và
   `Microsoft.Extensions.TimeProvider.Testing` 10.11.1, ProjectReference tới Api (không tới Domain trực tiếp).
8. `src/CvReview.Domain/DomainException.cs`, `DomainErrors.cs` và `UserRole.cs` (`public enum UserRole { Student, Lecturer, Dean }`): đúng shape trong SYSTEM-CONTEXT § Shared names,
   namespace `CvReview.Domain`, file-scoped namespace.
9. `src/CvReview.Api/Program.cs` tạm:
   ```csharp
   var builder = WebApplication.CreateBuilder(args);
   var app = builder.Build();
   app.Run();

   public partial class Program;
   ```
10. `src/CvReview.Api/appsettings.json` (không có bí mật):
    ```json
    {
      "Logging": { "LogLevel": { "Default": "Information", "Microsoft.AspNetCore": "Warning" } },
      "AllowedHosts": "*",
      "ConnectionStrings": { "Default": "" },
      "Jwt": { "Issuer": "cvreview", "Audience": "cvreview-api", "SigningKey": "", "AccessTokenMinutes": 60 },
      "RateLimiting": { "LoginPermitPerMinute": 10 },
      "Storage": { "RootPath": "storage/uploads", "MaxFileBytes": 10485760 },
      "Seed": { "DefaultPassword": "" }
    }
    ```
11. `src/CvReview.Api/appsettings.Development.json`:
    ```json
    {
      "_comment": "DEV ONLY. Production must override every value below through environment variables.",
      "ConnectionStrings": { "Default": "Host=localhost;Port=5432;Database=cvreview;Username=postgres;Password=postgres" },
      "Jwt": { "SigningKey": "dev-only-signing-key-change-me-0123456789abcdef" },
      "Seed": { "DefaultPassword": "Passw0rd!" }
    }
    ```
12. `Properties/launchSettings.json`: một profile `http`, `commandName: Project`, `applicationUrl`
    `http://localhost:5080`, `launchUrl` `swagger`, `ASPNETCORE_ENVIRONMENT` = `Development`.
13. `.config/dotnet-tools.json`: `dotnet new tool-manifest` rồi `dotnet tool install dotnet-ef --version 10.0.16`.
14. `.gitignore`: `dotnet new gitignore`, rồi thêm dòng `storage/` ở cuối.
15. `.editorconfig`: `root = true`; `[*]` `charset = utf-8`, `insert_final_newline = true` (không đặt `end_of_line`),
    `indent_style = space`; `[*.cs]` `indent_size = 4`, `csharp_style_namespace_declarations = file_scoped:suggestion`,
    `dotnet_sort_system_directives_first = true`; `[*.{json,csproj,props,slnx,xml}]` `indent_size = 2`.
    File `.gitattributes` đã có sẵn — không động vào.

## Constraints / Do NOT touch
- Không thêm package, project hay file nào ngoài danh sách `files`.
- Không sửa `README.md`, `.gitattributes`.

## Self-check
- Ở gốc repo: `dotnet build CvReview.slnx --nologo`
- Ở gốc repo: `dotnet format CvReview.slnx --verify-no-changes`
- Ở gốc repo: `dotnet tool restore` và `dotnet ef --version`
