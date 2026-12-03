# Starts the local Smart CRM: PostgreSQL (port 5433), API (5103) and web app (3000).
# Usage:  powershell -ExecutionPolicy Bypass -File .\start-crm.ps1
$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
$pgBin = "C:\Program Files\PostgreSQL\17\bin"
$pgData = Join-Path $root ".pgdata"

# 1. Database: separate instance on port 5433 (does not touch the installed PostgreSQL service).
#    Data lives in .pgdata (git-ignored).
& "$pgBin\pg_isready.exe" -h localhost -p 5433 | Out-Null
if ($LASTEXITCODE -ne 0) {
    Start-Process -WindowStyle Hidden "$pgBin\pg_ctl.exe" -ArgumentList "-D `"$pgData`" -o `"-p 5433`" -l `"$root\pg.log`" start"
    Start-Sleep 4
}
Write-Host "Database: localhost:5433"

# 2. API
$conn = "Host=localhost;Port=5433;Database=SmartCRM;Username=postgres;Password=postgres"
Start-Process powershell -ArgumentList "-NoExit", "-Command",
    "`$env:ConnectionStrings__DefaultConnection='$conn'; `$env:ASPNETCORE_ENVIRONMENT='Development'; dotnet run --project '$root\backend\SmartCRM.API\SmartCRM.API.csproj' --urls http://localhost:5103"
Write-Host "API: http://localhost:5103"

# 3. Web app
Start-Process powershell -ArgumentList "-NoExit", "-Command",
    "Set-Location '$root\frontend'; npm run dev"
Write-Host "Web: http://localhost:3000"
