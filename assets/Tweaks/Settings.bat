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

echo This changes Windows settings and the Start menu.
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

# ========== Settings ==========
Write-Section 'Settings'

$startKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Start'
$values = @(
    @{ Label = 'Developer Mode enabled'
       Path  = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\AppModelUnlock'
       Name  = 'AllowDevelopmentWithoutDevLicense'; Value = 1 }
    @{ Label = 'Long paths enabled (MAX_PATH limit)'
       Path  = 'HKLM:\SYSTEM\CurrentControlSet\Control\FileSystem'
       Name  = 'LongPathsEnabled'; Value = 1; Min = 14393 }
    @{ Label = 'Recent section removed from Start menu'
       Path  = $startKey
       Name  = 'ShowRecentSection'; Value = 0; Min = 26100 }
    @{ Label = 'Clipboard history turned on (Win+V)'
       Path  = 'HKCU:\Software\Microsoft\Clipboard'
       Name  = 'EnableClipboardHistory'; Value = 1; Min = 17763 }
)
foreach ($v in $values) {
    if (-not (Test-Build $v.Min $v.Label)) { continue }
    if ($PSCmdlet.ShouldProcess("$($v.Path)\$($v.Name)", "Set to $($v.Value)")) {
        try {
            if (-not (Test-Path $v.Path)) { New-Item $v.Path -Force -ErrorAction Stop | Out-Null }
            New-ItemProperty $v.Path -Name $v.Name -Value $v.Value -PropertyType DWord -Force -ErrorAction Stop | Out-Null
            Write-Host $v.Label -ForegroundColor Green
        } catch {
            Write-Warning "Failed: $($v.Label) - $($_.Exception.Message)"
            $failed++
        }
    }
}

# Settings button next to the power button (keeps folders already there)
if ((Test-Build 22000 'Settings button next to power') -and
    $PSCmdlet.ShouldProcess('Start menu', 'Add Settings next to the power button')) {
    try {
        [byte[]]$settingsId = 0x86,0x08,0x73,0x52,0xAA,0x51,0x43,0x42,0x9F,0x7B,0x27,0x76,0x58,0x46,0x59,0xD4
        if (-not (Test-Path $startKey)) { New-Item $startKey -Force -ErrorAction Stop | Out-Null }
        [byte[]]$places = (Get-ItemProperty $startKey).VisiblePlaces

        # The value is a list of 16-byte folder IDs
        $found = $false
        for ($i = 0; $i + 16 -le $places.Length; $i += 16) {
            if ([BitConverter]::ToString($places, $i, 16) -eq [BitConverter]::ToString($settingsId)) { $found = $true }
        }
        if (-not $found) {
            [byte[]]$newPlaces = @($places) + @($settingsId) | Where-Object { $null -ne $_ }
            New-ItemProperty $startKey -Name VisiblePlaces -Value $newPlaces -PropertyType Binary -Force -ErrorAction Stop | Out-Null
        }
        Write-Host 'Settings added next to the power button' -ForegroundColor Green
    } catch {
        Write-Warning "Failed: Settings button - $($_.Exception.Message)"
        $failed++
    }
}

Write-Section 'Summary'
Write-Host "Done. Reboot to finish. failures: $failed" -ForegroundColor Cyan
