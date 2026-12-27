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

echo This changes File Explorer, This PC folders and desktop icons.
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

Write-Section 'Desktop Icons'
# ========== Desktop icons ==========
if ($PSCmdlet.ShouldProcess('Desktop', 'Add This PC and Control Panel icons')) {
    try {
# Adds "This PC" and "Control Panel" icons to the desktop (current user)
$key = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\HideDesktopIcons\NewStartPanel'

if (-not (Test-Path $key)) { New-Item $key -Force | Out-Null }

$icons = @{
    'This PC'       = '{20D04FE0-3AEA-1069-A2D8-08002B30309D}'
    'Control Panel' = '{5399E694-6CE5-4D6C-8FCE-1D8870FDCBA0}'
}

foreach ($name in $icons.Keys) {
    # 0 = show, 1 = hide
    New-ItemProperty $key -Name $icons[$name] -Value 0 -PropertyType DWord -Force -ErrorAction Stop | Out-Null
    Write-Host "Added: $name" -ForegroundColor Green
}

# Refresh the desktop
Add-Type -Namespace Win32 -Name Shell -MemberDefinition @'
[DllImport("shell32.dll")]
public static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);
'@
[Win32.Shell]::SHChangeNotify(0x08000000, 0, [IntPtr]::Zero, [IntPtr]::Zero)
    } catch {
        Write-Warning "Desktop icons failed - $($_.Exception.Message)"
        $failed++
    }
}

Write-Section 'This PC Folders'
# ========== Show user folders in This PC ==========
$folderIds = @{
    Desktop   = '{B4BFCC3A-DB2C-424C-B029-7FE99A87C641}'
    Documents = '{d3162b92-9365-467a-956b-92703aca08af}'
    Downloads = '{088e3905-0323-4b02-9826-5d99428e115f}'
    Music     = '{3dfdf296-dbec-4fb4-81d1-6a3438bcf4de}'
    Pictures  = '{24ad3ad4-a569-4530-98e1-ab02f9417aa8}'
    Videos    = '{f86fa3ab-70d2-4fc7-9c99-fcbf05467f3a}'
}
if (-not (Test-Build 22000 'This PC folders')) { $folderIds = @{} }
foreach ($folder in $folderIds.Keys) {
    $path = "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\MyComputer\NameSpace\$($folderIds[$folder])"
    if ($PSCmdlet.ShouldProcess($folder, 'Show in This PC')) {
        try {
            if (-not (Test-Path $path)) { New-Item $path -Force -ErrorAction Stop | Out-Null }
            if ($null -ne (Get-Item $path).GetValue('HiddenByDefault')) {
                Remove-ItemProperty $path -Name HiddenByDefault -ErrorAction Stop
            }
            Write-Host "Shown in This PC: $folder" -ForegroundColor Green
        } catch {
            Write-Warning "Folder $folder failed - $($_.Exception.Message)"
            $failed++
        }
    }
}

# ========== Explorer ==========
Write-Section 'Explorer'

$explorer = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer'
$options = @(
    @{ Label = 'Open File Explorer to This PC';  Path = "$explorer\Advanced"; Name = 'LaunchTo';        Value = 1 }
    @{ Label = 'Recently used files: off';       Path = $explorer;            Name = 'ShowRecent';      Value = 0 }
    @{ Label = 'Frequently used folders: off';   Path = $explorer;            Name = 'ShowFrequent';    Value = 0 }
    @{ Label = 'Recommended section: off';       Path = $explorer;            Name = 'ShowRecommendations'; Value = 0; Min = 22621 }
    @{ Label = 'Account-based insights: off';    Path = $explorer;            Name = 'ShowCloudFilesInQuickAccess'; Value = 0; Min = 22000 }
    @{ Label = 'Hidden files: shown';            Path = "$explorer\Advanced"; Name = 'Hidden';          Value = 1 }
    @{ Label = 'File name extensions: shown';    Path = "$explorer\Advanced"; Name = 'HideFileExt';     Value = 0 }
)
foreach ($o in $options) {
    if (-not (Test-Build $o.Min $o.Label)) { continue }
    if ($PSCmdlet.ShouldProcess("$($o.Path)\$($o.Name)", "Set to $($o.Value)")) {
        try {
            if (-not (Test-Path $o.Path)) { New-Item $o.Path -Force -ErrorAction Stop | Out-Null }
            New-ItemProperty $o.Path -Name $o.Name -Value $o.Value -PropertyType DWord -Force -ErrorAction Stop | Out-Null
            Write-Host $o.Label -ForegroundColor Green
        } catch {
            Write-Warning "Failed: $($o.Label) - $($_.Exception.Message)"
            $failed++
        }
    }
}

Write-Section 'Summary'
Write-Host "Done. Reboot to finish. failures: $failed" -ForegroundColor Cyan
