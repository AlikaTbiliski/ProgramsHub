<# :
@echo off
setlocal
set "SELF=%~f0"

echo This changes mouse, keyboard and cursor settings.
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

Write-Section 'Mouse and Keyboard'
# Mouse and keyboard (these values are stored as text)
$inputOptions = @(
    @{ Label = 'Mouse: enhance pointer precision off'
       Path  = 'HKCU:\Control Panel\Mouse'
       Values = @{ MouseSpeed = '0'; MouseThreshold1 = '0'; MouseThreshold2 = '0' } }
    @{ Label = 'Keyboard: repeat delay short, repeat rate fast'
       Path  = 'HKCU:\Control Panel\Keyboard'
       Values = @{ KeyboardDelay = '0'; KeyboardSpeed = '31' } }
    @{ Label = 'Cursor blink rate: none'
       Path  = 'HKCU:\Control Panel\Desktop'
       Values = @{ CursorBlinkRate = '-1' } }
    @{ Label = 'Sticky Keys: off, Shift x5 shortcut disabled'
       Path  = 'HKCU:\Control Panel\Accessibility\StickyKeys'
       Values = @{ Flags = '506' } }
)
foreach ($o in $inputOptions) {
    if ($PSCmdlet.ShouldProcess($o.Path, $o.Label)) {
        try {
            foreach ($n in $o.Values.Keys) {
                New-ItemProperty $o.Path -Name $n -Value $o.Values[$n] -PropertyType String -Force -ErrorAction Stop | Out-Null
            }
            Write-Host $o.Label -ForegroundColor Green
        } catch {
            Write-Warning "Failed: $($o.Label) - $($_.Exception.Message)"
            $failed++
        }
    }
}

Write-Section 'Summary'
Write-Host "Done. Reboot to finish. failures: $failed" -ForegroundColor Cyan
