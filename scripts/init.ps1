param([switch]$SkipTests)

# Start-up and health check for CvReview. Compatible with Windows PowerShell 5.1.
# Usage: powershell -NoProfile -ExecutionPolicy Bypass -File scripts/init.ps1 [-SkipTests]

$ErrorActionPreference = 'Stop'

Set-Location (Split-Path -Parent $PSScriptRoot)
Write-Host "==> Repo root: $((Get-Location).Path)"

if (-not (Test-Path -LiteralPath 'CvReview.slnx')) {
    Write-Host "CvReview.slnx not found"
    exit 1
}

Write-Host "==> dotnet tool restore"
dotnet tool restore
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "==> dotnet restore CvReview.slnx"
dotnet restore CvReview.slnx
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "==> dotnet build CvReview.slnx"
dotnet build CvReview.slnx --nologo --no-restore
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

if (-not $SkipTests) {
    if ([string]::IsNullOrEmpty($env:CVR_TEST_PG)) {
        Write-Host "CVR_TEST_PG is not set. Integration tests need a real PostgreSQL."
        Write-Host "Set it to a connection string WITHOUT Database=, for example:"
        Write-Host '  $env:CVR_TEST_PG = "Host=localhost;Port=5432;Username=postgres;Password=..."'
        exit 2
    }

    Write-Host "==> dotnet test CvReview.slnx"
    dotnet test CvReview.slnx --nologo --no-build
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

Write-Host ""
Write-Host "==> Run the API:"
Write-Host "  dotnet run --project src/CvReview.Api"
Write-Host "  Swagger UI: http://localhost:5080/swagger"
