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

echo This restores Xbox Game Bar and game recording.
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

Write-Host "`n--- Turn Game Bar and game recording back on ---" -ForegroundColor Yellow
$policy = 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\GameDVR'
try {
    if ($null -ne (Get-ItemProperty $policy -ErrorAction SilentlyContinue).AllowGameDVR) {
        Remove-ItemProperty $policy -Name AllowGameDVR -ErrorAction Stop
    }
    Write-Host 'Removed the blocking policy' -ForegroundColor Green
} catch {
    Write-Warning "Failed to remove the policy - $($_.Exception.Message)"
    $failed++
}
Set-Value 'HKCU:\Software\Microsoft\Windows\CurrentVersion\GameDVR' 'AppCaptureEnabled'       1
Set-Value 'HKCU:\System\GameConfigStore'                          'GameDVR_Enabled'           1
Set-Value 'HKCU:\Software\Microsoft\GameBar'                      'UseNexusForGameBarEnabled' 1
Remove-ItemProperty 'HKCU:\Software\Microsoft\GameBar' -Name ShowStartupPanel -ErrorAction SilentlyContinue

Write-Host "`n--- Remove the popup block ---" -ForegroundColor Yellow
foreach ($link in 'ms-gamebar', 'ms-gamebarservices', 'ms-gamingoverlay') {
    $key = "HKCU:\Software\Classes\$link"
    $command = (Get-ItemProperty "$key\shell\open\command" -ErrorAction SilentlyContinue).'(default)'
    # Only delete the keys that the disable script created
    if ($command -like '*systray.exe*') {
        try {
            Remove-Item $key -Recurse -Force -ErrorAction Stop
            Write-Host "Unblocked: $link" -ForegroundColor Green
        } catch {
            Write-Warning "Failed: $link - $($_.Exception.Message)"
            $failed++
        }
    } else {
        Write-Host "Not blocked: $link"
    }
}

Write-Host "`n--- Reinstall the Game Bar app ---" -ForegroundColor Yellow
$storeId = '9NZKPSTSNW4P'   # Xbox Game Bar in Microsoft Store
if (Get-AppxPackage -Name 'Microsoft.XboxGamingOverlay') {
    Write-Host 'Game Bar is already installed.' -ForegroundColor Green
} else {
    $installedOk = $false
    if (Get-Command winget.exe -ErrorAction SilentlyContinue) {
        winget install --id $storeId --source msstore --accept-package-agreements --accept-source-agreements
        $installedOk = ($LASTEXITCODE -eq 0)
    }
    if ($installedOk) {
        Write-Host 'Game Bar installed.' -ForegroundColor Green
    } else {
        Write-Warning 'Automatic install failed. Opening the Store page - click Get or Install there.'
        Start-Process "ms-windows-store://pdp/?productid=$storeId"
        $failed++
    }
}

Write-Host "`nDone. Reboot to finish. Failures: $failed" -ForegroundColor Cyan
