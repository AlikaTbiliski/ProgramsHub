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

echo This removes unused apps, Edge and OneDrive, and turns off widgets.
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
# Comment out (#) any line you want to KEEP
$apps = @(
    'Microsoft.Copilot'                       # Copilot
    'Microsoft.Windows.Ai.Copilot.Provider'   # older Windows Copilot component
    'Microsoft.BingNews'
    'Microsoft.BingWeather'
    'Microsoft.BingSearch'
    'Microsoft.549981C3F5F10'                 # Cortana
    'Microsoft.GetHelp'
    'Microsoft.Getstarted'                    # Tips
    'Microsoft.MicrosoftOfficeHub'            # Microsoft 365 Copilot / Office hub
    'Microsoft.MicrosoftSolitaireCollection'
    'Microsoft.Office.OneNote'                # Store version of OneNote
    'Microsoft.OneConnect'                    # Mobile Plans
    'Microsoft.People'
    'Microsoft.SkypeApp'
    'Microsoft.Todos'
    'Microsoft.Wallet'
    'Microsoft.WindowsFeedbackHub'
    'Microsoft.WindowsMaps'
    'microsoft.windowscommunicationsapps'     # old Mail and Calendar
    'Microsoft.ZuneVideo'                     # Movies & TV
    'Microsoft.MixedReality.Portal'
    'Microsoft.Microsoft3DViewer'
    'Microsoft.3DBuilder'
    'Microsoft.MSPaint'                       # Paint 3D (NOT classic Paint)
    'Microsoft.PowerAutomateDesktop'
    'Microsoft.Windows.DevHome'
    'MicrosoftCorporationII.MicrosoftFamily'
    'MicrosoftTeams'                          # old personal Teams
    'Clipchamp.Clipchamp'
    'king.com.CandyCrush*'
    '*.LinkedInforWindows'
    'MSTeams'                                 # new Teams (personal AND work)
    'Microsoft.OutlookForWindows'             # new Outlook
    'MicrosoftWindows.Client.WebExperience'   # Widgets
    'Microsoft.WidgetsPlatformRuntime'        # Widgets
    'Microsoft.StartExperiencesApp'           # Widgets news feed
    'MicrosoftCorporationII.QuickAssist'      # remote help tool
    'Microsoft.MicrosoftStickyNotes'          # Sticky Notes (back up unsynced notes!)
    'Microsoft.WindowsAlarms'                 # Clock / Alarms
    'Microsoft.WindowsSoundRecorder'          # Sound Recorder
)

$installed   = Get-AppxPackage -AllUsers
$provisioned = Get-AppxProvisionedPackage -Online   # preinstalled for new users
$removed = 0
$failed  = 0

Write-Section 'Debloat'
Write-Group 'Deleted apps'

foreach ($app in $apps) {
    # Stop it from being installed for new accounts
    foreach ($prov in ($provisioned | Where-Object { $_.DisplayName -like $app })) {
        if ($PSCmdlet.ShouldProcess($prov.DisplayName, 'Remove provisioned package')) {
            try {
                Remove-AppxProvisionedPackage -Online -PackageName $prov.PackageName -ErrorAction Stop | Out-Null
            } catch {
                Write-Warning "Failed to deprovision: $($prov.DisplayName) - $($_.Exception.Message)"
                $failed++
            }
        }
    }

    # Installed for existing users
    foreach ($pkg in ($installed | Where-Object { $_.Name -like $app })) {
        if ($PSCmdlet.ShouldProcess($pkg.Name, 'Remove app')) {
            try {
                Remove-AppxPackage -Package $pkg.PackageFullName -AllUsers -ErrorAction Stop
                Write-Host "Removed: $($pkg.Name)" -ForegroundColor Green
                $removed++
            } catch {
                Write-Warning "Failed: $($pkg.Name) - $($_.Exception.Message)"
                $failed++
            }
        }
    }
}

# ---------- Microsoft Edge ----------
function Remove-Edge {
    $uninstall = @('HKLM:\SOFTWARE\WOW6432Node', 'HKLM:\SOFTWARE') | ForEach-Object {
        (Get-ItemProperty "$_\Microsoft\Windows\CurrentVersion\Uninstall\Microsoft Edge" -ErrorAction SilentlyContinue).UninstallString
    } | Select-Object -First 1

    if (-not $uninstall) {
        Write-Warning 'Edge uninstaller not found (already removed, or installed another way).'
        return
    }
    if (-not $PSCmdlet.ShouldProcess('Microsoft Edge', 'Force uninstall')) { return }

    $stubDir = "$env:SystemRoot\SystemApps\Microsoft.MicrosoftEdge_8wekyb3d8bbwe"
    $stubExe = "$stubDir\MicrosoftEdge.exe"
    $madeDir = $false
    $madeExe = $false

    try {
        # Allow the uninstaller to run
        foreach ($root in 'HKLM:\SOFTWARE\WOW6432Node\Microsoft', 'HKLM:\SOFTWARE\Microsoft') {
            $key = "$root\EdgeUpdateDev"
            if (-not (Test-Path $key)) { New-Item $key -Force | Out-Null }
            New-ItemProperty $key -Name AllowUninstall -Value '' -PropertyType String -Force | Out-Null
            Remove-ItemProperty "$root\EdgeUpdate\ClientState\{56EB18F8-B008-4CBD-B6D2-8C97FE7E9062}" `
                -Name experiment_control_labels -ErrorAction SilentlyContinue
        }

        # Temporary placeholder file that the uninstaller checks for
        if (-not (Test-Path $stubDir)) {
            New-Item $stubDir -ItemType Directory -ErrorAction Stop | Out-Null
            $madeDir = $true
        }
        if (-not (Test-Path $stubExe)) {
            New-Item $stubExe -ItemType File -ErrorAction Stop | Out-Null
            $madeExe = $true
        }

        Stop-Process -Name msedge -Force -ErrorAction SilentlyContinue

        if ($uninstall -notmatch '^"([^"]+)"\s*(.*)$') { throw "Unexpected uninstall command: $uninstall" }
        $proc = Start-Process -FilePath $Matches[1] -ArgumentList "$($Matches[2]) --force-uninstall" -Wait -PassThru
        Write-Host "Edge uninstaller exit code: $($proc.ExitCode)"
    } catch {
        Write-Warning "Edge removal error: $($_.Exception.Message)"
    } finally {
        if ($madeExe) { Remove-Item $stubExe -Force -ErrorAction SilentlyContinue }
        if ($madeDir) { Remove-Item $stubDir -Force -ErrorAction SilentlyContinue }
        foreach ($root in 'HKLM:\SOFTWARE\WOW6432Node\Microsoft', 'HKLM:\SOFTWARE\Microsoft') {
            Remove-ItemProperty "$root\EdgeUpdateDev" -Name AllowUninstall -ErrorAction SilentlyContinue
        }
    }

    $exe = @(${env:ProgramFiles(x86)}, $env:ProgramFiles) |
        ForEach-Object { "$_\Microsoft\Edge\Application\msedge.exe" } |
        Where-Object { Test-Path $_ }

    if ($exe) {
        Write-Warning 'Edge is STILL installed. This Windows build may block the method.'
    } else {
        # Remove the leftover Edge app package, if any
        Get-AppxPackage -AllUsers -Name 'Microsoft.MicrosoftEdge.Stable' | ForEach-Object {
            try {
                Remove-AppxPackage -Package $_.PackageFullName -AllUsers -ErrorAction Stop
            } catch {
                Write-Warning "Edge app package could not be removed: $($_.Exception.Message)"
            }
        }
        Remove-Item "$env:PUBLIC\Desktop\Microsoft Edge.lnk",
                    "$env:USERPROFILE\Desktop\Microsoft Edge.lnk",
                    "$env:ProgramData\Microsoft\Windows\Start Menu\Programs\Microsoft Edge.lnk" `
                    -Force -ErrorAction SilentlyContinue
        Write-Host 'Edge removed.' -ForegroundColor Green
    }
}

if ($removed -eq 0 -and -not $WhatIfPreference) { Write-Host 'No apps were removed.' }

# ---------- Legacy Windows Media Player and old Quick Assist ----------
Write-Group 'Windows components'
$capabilities = @()
if (Test-Build 17763 'Windows components') {
    $capabilities = 'Media.WindowsMediaPlayer*', 'App.Support.QuickAssist*'
}
foreach ($name in $capabilities) {
    Get-WindowsCapability -Online -Name $name | Where-Object { $_.State -eq 'Installed' } | ForEach-Object {
        if ($PSCmdlet.ShouldProcess($_.Name, 'Remove Windows capability')) {
            try {
                Remove-WindowsCapability -Online -Name $_.Name -ErrorAction Stop | Out-Null
                Write-Host "Removed: $($_.Name)" -ForegroundColor Green
            } catch {
                Write-Warning "Failed: $($_.Name) - $($_.Exception.Message)"
                $failed++
            }
        }
    }
}

# ---------- Turn off widgets and web results in Start search ----------
Write-Group 'Widgets and web search'
$tweaks = @(
    @{ Path = 'HKLM:\SOFTWARE\Policies\Microsoft\Dsh';              Name = 'AllowNewsAndInterests';       Value = 0; Min = 22000 }
    @{ Path = 'HKCU:\Software\Policies\Microsoft\Windows\Explorer'; Name = 'DisableSearchBoxSuggestions'; Value = 1 }
)
foreach ($t in $tweaks) {
    if (-not (Test-Build $t.Min $t.Name)) { continue }
    if ($PSCmdlet.ShouldProcess("$($t.Path)\$($t.Name)", "Set to $($t.Value)")) {
        try {
            if (-not (Test-Path $t.Path)) { New-Item $t.Path -Force -ErrorAction Stop | Out-Null }
            New-ItemProperty $t.Path -Name $t.Name -Value $t.Value -PropertyType DWord -Force -ErrorAction Stop | Out-Null
            Write-Host "Set: $($t.Name) = $($t.Value)" -ForegroundColor Green
        } catch {
            Write-Warning "Could not set $($t.Name) - $($_.Exception.Message)"
            $failed++
        }
    }
}

Write-Group 'Microsoft Edge'
Remove-Edge

# ---------- OneDrive (your files are NOT deleted) ----------
function Remove-OneDrive {
    # Safety: skip if Desktop, Documents, Pictures etc. live inside OneDrive
    $folders = Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders'
    $inOneDrive = $folders.PSObject.Properties |
        Where-Object { $_.Name -notlike 'PS*' -and $_.Name -ne 'OneDrive' -and "$($_.Value)" -like '*\OneDrive*' }
    if ($inOneDrive) {
        Write-Warning 'OneDrive NOT removed: some of your folders are stored in it:'
        $inOneDrive | ForEach-Object { Write-Warning "  $($_.Value)" }
        Write-Warning 'Turn off OneDrive folder backup, move your files out, then run again.'
        return
    }

    $command = @(
        'HKCU:\Software', 'HKLM:\SOFTWARE', 'HKLM:\SOFTWARE\WOW6432Node'
    ) | ForEach-Object {
        (Get-ItemProperty "$_\Microsoft\Windows\CurrentVersion\Uninstall\OneDriveSetup.exe" -ErrorAction SilentlyContinue).UninstallString
    } | Select-Object -First 1

    if ($command -match '^"?(.+?\.exe)"?\s*(.*)$') {
        $exe = $Matches[1]
        $arguments = $Matches[2]
    } else {
        Write-Host 'OneDrive is not installed (no uninstaller registered).'
        return
    }

    if (-not $PSCmdlet.ShouldProcess('Microsoft OneDrive', 'Uninstall')) { return }
    try {
        Stop-Process -Name OneDrive -Force -ErrorAction SilentlyContinue
        $proc = Start-Process -FilePath $exe -ArgumentList $arguments -Wait -PassThru -ErrorAction Stop
        Write-Host "OneDrive uninstaller exit code: $($proc.ExitCode)"
    } catch {
        Write-Warning "OneDrive removal error: $($_.Exception.Message)"
    }
}

Write-Group 'OneDrive'
Remove-OneDrive

Write-Section 'Summary'
Write-Host "Done. Reboot to finish. Apps removed: $removed, failures: $failed" -ForegroundColor Cyan
