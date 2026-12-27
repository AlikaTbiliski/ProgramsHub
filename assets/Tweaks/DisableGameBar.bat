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

echo This disables and removes Xbox Game Bar, including game recording.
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

Write-Host "`n--- Turn off Game Bar and game recording ---" -ForegroundColor Yellow
Set-Value 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\GameDVR'     'AllowGameDVR'                 0
Set-Value 'HKCU:\Software\Microsoft\Windows\CurrentVersion\GameDVR' 'AppCaptureEnabled'          0
Set-Value 'HKCU:\System\GameConfigStore'                          'GameDVR_Enabled'              0
Set-Value 'HKCU:\Software\Microsoft\GameBar'                      'UseNexusForGameBarEnabled'    0
Set-Value 'HKCU:\Software\Microsoft\GameBar'                      'ShowStartupPanel'             0

Write-Host "`n--- Remove the Game Bar app ---" -ForegroundColor Yellow
Stop-Process -Name GameBar, GameBarFTServer -Force -ErrorAction SilentlyContinue
foreach ($app in 'Microsoft.XboxGamingOverlay', 'Microsoft.XboxGameOverlay') {
    try {
        Get-AppxProvisionedPackage -Online | Where-Object { $_.DisplayName -eq $app } | ForEach-Object {
            Remove-AppxProvisionedPackage -Online -PackageName $_.PackageName -ErrorAction Stop | Out-Null
        }
    } catch {
        Write-Warning "Could not deprovision $app - $($_.Exception.Message)"
        $failed++
    }
    Get-AppxPackage -AllUsers -Name $app | ForEach-Object {
        try {
            Remove-AppxPackage -Package $_.PackageFullName -AllUsers -ErrorAction Stop
            Write-Host "Removed: $($_.Name)" -ForegroundColor Green
        } catch {
            Write-Warning "Failed: $($_.Name) - $($_.Exception.Message)"
            $failed++
        }
    }
}

# Without this, games show a "you need a new app to open ms-gamingoverlay" popup
Write-Host "`n--- Block the Game Bar popup ---" -ForegroundColor Yellow
foreach ($link in 'ms-gamebar', 'ms-gamebarservices', 'ms-gamingoverlay') {
    $key = "HKCU:\Software\Classes\$link"
    Set-Value $key '(default)'    "URL:$link" 'String'
    Set-Value $key 'URL Protocol' ''          'String'
    Set-Value $key 'NoOpenWith'   ''          'String'
    # systray.exe does nothing when opened this way
    Set-Value "$key\shell\open\command" '(default)' "`"$env:SystemRoot\System32\systray.exe`"" 'String'
}

Write-Host "`nDone. Reboot to finish. Failures: $failed" -ForegroundColor Cyan
