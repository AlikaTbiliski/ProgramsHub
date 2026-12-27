<# :
@echo off
setlocal
set "SELF=%~f0"

echo This sets HH:mm, dd.MM.yyyy and Monday as the first day.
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

$failed = 0

Write-Section 'Date and Time'
# ========== Date and time format ==========
if ($PSCmdlet.ShouldProcess('Current user', 'Set HH:mm, dd.MM.yyyy and Monday as first day')) {
    try {
# Sets 24-hour time (HH:mm) and date dd.MM.yyyy for the current user
$key = 'HKCU:\Control Panel\International'

$settings = @{
    sShortTime  = 'HH:mm'         # short time (taskbar clock)
    sTimeFormat = 'HH:mm'         # long time
    iTime       = '1'             # 24-hour clock
    iTLZero     = '1'             # leading zero: 09:05
    sShortDate  = 'dd.MM.yyyy'
    sDate       = '.'             # date separator
    iDate       = '1'             # day-month-year order
    iFirstDayOfWeek = '0'         # week starts on Monday
}

foreach ($name in $settings.Keys) {
    Set-ItemProperty -Path $key -Name $name -Value $settings[$name] -ErrorAction Stop
}

# Tell running programs that regional settings changed
Add-Type -Namespace Win32 -Name Native -MemberDefinition @'
[DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
public static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint Msg, UIntPtr wParam,
    string lParam, uint fuFlags, uint uTimeout, out UIntPtr lpdwResult);
'@
$result = [UIntPtr]::Zero
[Win32.Native]::SendMessageTimeout([IntPtr]0xffff, 0x1A, [UIntPtr]::Zero, 'intl', 2, 5000, [ref]$result) | Out-Null

Write-Host 'Set: time HH:mm, date dd.MM.yyyy, week starts on Monday' -ForegroundColor Green
    } catch {
        Write-Warning "Date and time format failed - $($_.Exception.Message)"
        $failed++
    }
}

Write-Section 'Summary'
Write-Host "Done. Reboot to finish. failures: $failed" -ForegroundColor Cyan
