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

echo This restores the default UAC settings.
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

Write-Host "`n--- Restore UAC defaults ---" -ForegroundColor Yellow
Set-Value $k 'EnableLUA'                  1
Set-Value $k 'ConsentPromptBehaviorAdmin' 5
Set-Value $k 'ConsentPromptBehaviorUser'  3
Set-Value $k 'PromptOnSecureDesktop'      1

Write-Host "`nDone. REBOOT to finish. Failures: $failed" -ForegroundColor Cyan
