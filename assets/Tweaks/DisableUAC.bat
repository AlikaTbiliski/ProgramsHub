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

echo This completely disables UAC (no prompts, no admin approval mode).
echo It LOWERS security, and Store apps like Settings, Photos and Calculator may stop opening.
echo.
choice /c YN /m "Run"
if errorlevel 2 exit /b

powershell -NoProfile -ExecutionPolicy Bypass -Command "& ([ScriptBlock]::Create([IO.File]::ReadAllText($env:SELF)))"
echo.
pause
exit /b
#>
$failed = 0

function Set-Value($path, $valueName, $value, $type = 'DWord') {
    try {
        if (-not (Test-Path $path)) { New-Item $path -Force -ErrorAction Stop | Out-Null }
        Set-ItemProperty $path -Name $valueName -Value $value -Type $type -Force -ErrorAction Stop
        Write-Host "Set: $valueName" -ForegroundColor Green
    } catch {
        Write-Warning "Failed: $path\$valueName - $($_.Exception.Message)"
        $script:failed++
    }
}

$k = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System'

Write-Host "`n--- Disable UAC ---" -ForegroundColor Yellow
Set-Value $k 'EnableLUA'                  0
Set-Value $k 'ConsentPromptBehaviorAdmin' 0
Set-Value $k 'ConsentPromptBehaviorUser'  0
Set-Value $k 'PromptOnSecureDesktop'      0
Write-Host "`nIf Store apps stop opening after the reboot, run RestoreUAC.bat." -ForegroundColor DarkGray

Write-Host "`nDone. REBOOT to finish. Failures: $failed" -ForegroundColor Cyan
