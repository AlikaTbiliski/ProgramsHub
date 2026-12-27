<# :
@echo off
setlocal
set "SELF=%~f0"

:: Ask for admin rights if needed
net session >nul 2>&1
if errorlevel 1 (
    powershell -NoProfile -Command "Start-Process -FilePath $env:SELF -Verb RunAs"
    exit /b
)

echo This disables Windows reserved storage.
echo.
choice /c YN /m "Run"
if errorlevel 2 exit /b

powershell -NoProfile -ExecutionPolicy Bypass -Command "& ([ScriptBlock]::Create([IO.File]::ReadAllText($env:SELF)))"
echo.
pause
exit /b
#>
[CmdletBinding(SupportsShouldProcess)]
param()

function Write-Section($title) {
    Write-Host "`n==================== $title ====================" -ForegroundColor Cyan
}
function Write-Group($title) {
    Write-Host "`n--- $title ---" -ForegroundColor Yellow
}

# ========== Windows version: unsupported settings are skipped ==========
# Windows 11 starts at build 22000
$win = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion'
$build = [int]$win.CurrentBuildNumber
$osName = if ($build -ge 22000) { 'Windows 11' } else { 'Windows 10 or older' }
Write-Host "$osName detected: version $($win.DisplayVersion), build $build.$($win.UBR)" -ForegroundColor Green

function Test-Build($minimum, $what) {
    if ($build -ge $minimum) { return $true }
    Write-Host "Skipped (needs build $minimum or newer): $what" -ForegroundColor DarkGray
    return $false
}
$failed = 0

Write-Section 'Reserved Storage'
if (Test-Build 19041 'Reserved Storage') {
    Write-Host 'Working, please wait...'
    $dismOutput = DISM.exe /Online /Set-ReservedStorageState /State:Disabled
    if ($LASTEXITCODE -eq 0) {
        Write-Host 'Reserved storage disabled.' -ForegroundColor Green
    } else {
        $dismOutput | Write-Host
        Write-Warning "Reserved storage not disabled (DISM exit code $LASTEXITCODE). Finish Windows updates, reboot and run again."
        $failed++
    }
}

Write-Section 'Summary'
Write-Host "Done. Reboot to finish. failures: $failed" -ForegroundColor Cyan
