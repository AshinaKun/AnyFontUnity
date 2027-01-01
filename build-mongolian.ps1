<#
.SYNOPSIS
  One-command Windows build for AnyFontUnity Mongolian.

.DESCRIPTION
  Checks the prerequisites (Visual Studio 2022/2026 with Desktop development
  with C++, .NET 10 SDK), runs the upstream build.ps1 pipeline (native x64+x86
  DLLs, .NET build + tests, self-contained publish, release ZIP), verifies the
  Mongolian locale and core DLLs landed in dist\, and smoke-tests the
  translate-mn CLI command.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File .\build-mongolian.ps1

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File .\build-mongolian.ps1 -FrameworkDependent
#>
param(
    [switch]$FrameworkDependent
)

$ErrorActionPreference = "Stop"
$Root = $PSScriptRoot
Set-Location $Root

$logPath = Join-Path $Root "build-mongolian.log"
try { Start-Transcript -Path $logPath -Force | Out-Null } catch { }

function Fail([string]$message) {
    Write-Host ""
    Write-Host "BUILD STOPPED: $message" -ForegroundColor Red
    Write-Host "Full log: $logPath"
    Write-Host "Send that log (or a screenshot of the red error) to Muse and it will be fixed."
    try { Stop-Transcript | Out-Null } catch { }
    exit 1
}

Write-Host "=== AnyFontUnity Mongolian - Windows build ===" -ForegroundColor Cyan
Write-Host "Folder: $Root"
Write-Host ""

# --- Preflight 1: .NET 10 SDK (SDK, not just the runtime) ---
$dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
if (-not $dotnet) {
    Fail ".NET SDK not found. Install it with:  winget install Microsoft.DotNet.SDK.10   then close and reopen PowerShell."
}
$sdks = & dotnet --list-sdks
Write-Host "Installed .NET SDKs:"
$sdks | ForEach-Object { Write-Host "  $_" }
if (-not ($sdks | Where-Object { $_ -match '^10\.' })) {
    Fail "No .NET 10 SDK found above (a runtime alone is not enough). Install it with:  winget install Microsoft.DotNet.SDK.10"
}
Write-Host "[OK] .NET 10 SDK" -ForegroundColor Green

# --- Preflight 2: Visual Studio 2022 or 2026 ---
$vs2026 = Test-Path "C:\Program Files\Microsoft Visual Studio\18"
$vs2022 = Test-Path "C:\Program Files\Microsoft Visual Studio\2022"
if (-not ($vs2026 -or $vs2022)) {
    Fail "Visual Studio 2022/2026 not found. Install Visual Studio Community and tick the 'Desktop development with C++' workload."
}
Write-Host "[OK] Visual Studio $(if ($vs2026) { '2026' } else { '2022' })" -ForegroundColor Green

# --- Preflight 3: CMake (PATH or the copy bundled with Visual Studio) ---
$cmake = Get-Command cmake.exe -ErrorAction SilentlyContinue
if (-not $cmake) {
    $bundled = Get-ChildItem "C:\Program Files\Microsoft Visual Studio" -Recurse -Filter cmake.exe -ErrorAction SilentlyContinue |
        Where-Object { $_.FullName -like "*CMake\bin\cmake.exe" } | Select-Object -First 1
    if (-not $bundled) {
        Fail "cmake.exe not found. Open Visual Studio Installer > Modify > tick 'Desktop development with C++' (includes C++ CMake tools), then retry."
    }
    Write-Host "[OK] CMake (bundled with Visual Studio): $($bundled.FullName)" -ForegroundColor Green
} else {
    Write-Host "[OK] CMake: $($cmake.Source)" -ForegroundColor Green
}

# --- Build (upstream pipeline: native x64/x86, .NET build + tests, publish, ZIP) ---
Write-Host ""
Write-Host "=== Running build.ps1 -PackageZip (this can take several minutes) ===" -ForegroundColor Cyan
try {
    if ($FrameworkDependent) {
        & (Join-Path $Root "build.ps1") -PackageZip -FrameworkDependent
    } else {
        & (Join-Path $Root "build.ps1") -PackageZip
    }
} catch {
    Fail $_.Exception.Message
}

# --- Verify Mongolian output ---
Write-Host ""
Write-Host "=== Verifying Mongolian build output ===" -ForegroundColor Cyan
$dist = Join-Path $Root "dist\AnyFontUnity"
$checks = @(
    @{ Path = (Join-Path $dist "AnyFontUnity.exe");      Label = "AnyFontUnity.exe" },
    @{ Path = (Join-Path $dist "locales\mn.json");       Label = "Mongolian UI locale (locales\mn.json)" },
    @{ Path = (Join-Path $dist "core\il2cpp\x64\afu_core_il2cpp.dll"); Label = "IL2CPP core x64" },
    @{ Path = (Join-Path $dist "core\mono\x64\afu_core_mono.dll");     Label = "Mono core x64" },
    @{ Path = (Join-Path $dist "core\proxy\x64\winhttp.dll");          Label = "Proxy DLL x64" }
)
foreach ($check in $checks) {
    if (-not (Test-Path $check.Path)) {
        Fail "Missing build output: $($check.Label) at $($check.Path)"
    }
    Write-Host "[OK] $($check.Label)" -ForegroundColor Green
}

$zip = Get-ChildItem (Join-Path $Root "dist") -Filter "AnyFontUnity-v*-win-x64-*.zip" -ErrorAction SilentlyContinue |
    Sort-Object LastWriteTime -Descending | Select-Object -First 1
if ($zip) {
    Write-Host "[OK] Release ZIP: $($zip.FullName)" -ForegroundColor Green
}

# --- Smoke-test the Mongolian translator CLI ---
Write-Host ""
Write-Host "=== Smoke test: translate-mn ===" -ForegroundColor Cyan
& dotnet run --project (Join-Path $Root "src\dotnet\AnyFontUnity.Cli") -c Release --no-build -- translate-mn "New Game" "Settings" "Continue"
if ($LASTEXITCODE -ne 0) {
    Fail "translate-mn smoke test failed with exit code $LASTEXITCODE."
}

# --- Build the Windows installer (Inno Setup), when available ---
Write-Host ""
Write-Host "=== Building installer (AnyFontUnity-Mongolian-Setup.exe) ===" -ForegroundColor Cyan
$iscc = Get-Command iscc.exe -ErrorAction SilentlyContinue
if (-not $iscc) {
    foreach ($candidate in @(
        "C:\Program Files (x86)\Inno Setup 6\ISCC.exe",
        "C:\Program Files\Inno Setup 6\ISCC.exe")) {
        if (Test-Path $candidate) { $iscc = Get-Item $candidate; break }
    }
}
if ($iscc) {
    $isccPath = if ($iscc.Source) { $iscc.Source } else { $iscc.FullName }
    & $isccPath (Join-Path $Root "installer\AnyFontUnity-Mongolian.iss")
    if ($LASTEXITCODE -ne 0) {
        Fail "Inno Setup failed with exit code $LASTEXITCODE."
    }
    $setup = Join-Path $Root "dist\AnyFontUnity-Mongolian-Setup.exe"
    if (-not (Test-Path $setup)) {
        Fail "Installer was not produced at $setup"
    }
    Write-Host "[OK] Installer: $setup" -ForegroundColor Green
} else {
    Write-Host "[SKIP] Inno Setup not found; installer not built (ZIP still available)." -ForegroundColor Yellow
}

Write-Host ""
Write-Host "=== BUILD SUCCEEDED ===" -ForegroundColor Green
Write-Host "Run the app:   $dist\AnyFontUnity.exe"
Write-Host "Then: Settings > Display Language > Монгол, and in Replace Fonts use the MN chips."
Write-Host "Log saved to:  $logPath"
try { Stop-Transcript | Out-Null } catch { }
