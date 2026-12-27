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

echo This disables Narrator: shortcut, automatic start and the screen reader flag.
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

Write-Host "`n--- Stop Narrator ---" -ForegroundColor Yellow
Stop-Process -Name Narrator -Force -ErrorAction SilentlyContinue

Write-Host "`n--- Disable the Win+Ctrl+Enter shortcut ---" -ForegroundColor Yellow
# Current user, then the sign-in screen
Set-Value 'HKCU:\Software\Microsoft\Narrator\NoRoam' 'WinEnterLaunchEnabled' 0
Set-Value 'Registry::HKEY_USERS\.DEFAULT\Software\Microsoft\Narrator\NoRoam' 'WinEnterLaunchEnabled' 0

Write-Host "`n--- Clear the screen reader flag (games check this) ---" -ForegroundColor Yellow
Set-Value 'HKCU:\Control Panel\Accessibility\Blind Access' 'On' '0' 'String'
Set-Value 'Registry::HKEY_USERS\.DEFAULT\Control Panel\Accessibility\Blind Access' 'On' '0' 'String'
Set-Value 'HKCU:\Control Panel\Accessibility\ScreenReader' 'On' '0' 'String'
# Tell running programs the flag changed (SPI_SETSCREENREADER = 0x47)
Add-Type -Namespace Win32 -Name Spi -MemberDefinition '[DllImport("user32.dll", SetLastError = true)] public static extern bool SystemParametersInfo(uint a, uint b, IntPtr c, uint d);'
[Win32.Spi]::SystemParametersInfo(0x47, 0, [IntPtr]::Zero, 3) | Out-Null

Write-Host "`n--- Disable automatic start ---" -ForegroundColor Yellow
foreach ($path in 'HKCU:\Software\Microsoft\Windows NT\CurrentVersion\Accessibility',
                  'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Accessibility') {
    $current = (Get-ItemProperty $path -ErrorAction SilentlyContinue).Configuration
    if ($current -match 'narrator') {
        # Keep other accessibility tools in the list
        $new = ($current -split ',' | Where-Object { $_ -and $_.Trim() -ne 'narrator' }) -join ','
        Set-Value $path 'Configuration' "$new" 'String'
    } else {
        Write-Host "Not set to start automatically: $path"
    }
}

Write-Host "`nDone. Reboot to finish. Failures: $failed" -ForegroundColor Cyan
