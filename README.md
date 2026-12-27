<<<<<<< HEAD
# ProgramsHub
A simple app that will allow you to download app's with one click
=======
<<<<<<< HEAD
<<<<<<< HEAD
Programs Hub
============

This is a WPF desktop app targeting .NET Framework 4.5.2 to include Windows 8
compatibility. It is designed for Windows 8, Windows 10, and Windows 11.
Windows 8 needs .NET Framework 4.5.2 installed; Windows 10/11 include a later
compatible .NET Framework runtime.

The app follows the Windows app theme setting at startup. Use the theme button
in the sidebar to switch between light and dark themes.

To add download links:
1. Open AppCatalog.cs.
2. Set the `downloadUrl` argument of the matching ProgramItem entry to a direct
   HTTPS download address.
3. Optionally add `latestDownloadUrl` for an official rolling endpoint, or set
   `latestReleaseRepository` and `latestReleaseAssetPattern` for a GitHub
   release, or `latestReleaseIndexUrl` and `latestReleaseAssetPattern` for an
   official directory index that lists versioned installers. Keep `downloadUrl`
   as the fallback.
4. Set the file name to end in .zip for portable ZIP downloads; the app also
   checks the final download URL and response filename for a ZIP extension.
5. Build and run the app.

Selected catalog entries also check an official latest-download endpoint,
GitHub's latest-release API, or a configured official index when Download or
Update is selected. Release sources select a matching Windows installer and
show its version after a successful download. If a latest lookup or endpoint
fails, the existing DownloadUrl is used when available and the status reports
that fallback.
Entries without a latest source continue using their configured DownloadUrl.
Update replaces the downloaded installer after confirmation; it does not update
software already installed on the computer. Existing downloaded files remain
available if the new download fails.

To add a program icon, place its PNG or ICO file in assets\icons or a category
subfolder, then set its path relative to assets\icons as the optional fifth
iconFileName argument in AppCatalog.cs (for example, "software/steam.png").
Only icons explicitly named by catalog entries are embedded; other files are
ignored. Entries without an icon path use the initial badge.
Referenced files must exist; missing icons are excluded with a build warning
and the app uses the initial badge for that entry.

No third-party program download addresses are included. Unconfigured download
buttons explain where to add the link. No folders are created when the app
starts. Desktop\Programs and the selected section folder are created when a
download starts; clicking Open Programs folder creates Desktop\Programs if
needed. Downloads are saved under Desktop\Programs\<category> and are not
launched automatically. Different programs can download at the same time; an
individual program cannot be downloaded twice simultaneously. ZIP downloads are
extracted into a matching folder. During a download, the action is split into
Cancel (which removes the incomplete download) and Pause/Resume controls; if
replacing an existing download, the prior complete file is kept on cancellation.
The estimated time remaining appears beside the program name when the server
provides the download size.
Selecting Run opens a file picker for an executable inside the extracted
folder. At startup, the app checks the configured download file in each
category folder and restores the Run button for files already downloaded.
Use Clear downloads to remove catalog-matched download files and extracted
folders only from the currently selected section's
Desktop\Programs\<category> folder; other catalog folders and unlisted files
are kept. Clearing is disabled while downloads or portable extraction are
active.

Office installation downloads the provided Microsoft Office Deployment Tool
to Desktop\Programs\Office, runs it with quiet extraction arguments, and makes
the embedded version configurations available after setup.exe is extracted.
The deployment tool extraction and Office configuration command request UAC
elevation.
Choosing a version copies its XML into that folder and immediately starts an
elevated command window that explicitly changes to Desktop\Programs\Office
before running `setup.exe /configure "<selected XML>"`. The window stays open.
The Install selected configuration menu action can start the selected version
again. Existing extracted setup.exe files are reused. Clear Office folder
removes that folder and its contents after one confirmation.

The Search drivers button occupies one quarter of the search row and reads the
motherboard manufacturer and product from Windows to search for that board's
drivers automatically. The Drivers section hides the regular catalog search
box; other catalog sections retain it. NVIDIA Graphics Driver opens a picker
with the available compatible Game Ready and Studio releases for the detected
GeForce GPU and Windows installation, shows the server-provided installer name,
and follows the app's selected theme. The chosen installer keeps NVIDIA's
original file name and uses the normal download controls. AMD Graphics Driver
opens a matching picker with the compatible current and archived Windows releases
from AMD's GPU or integrated-graphics processor support page. AMD's release
labels and original installer names are retained, and the selected installer
uses the same theme and download controls. AMD driver lookup supports 64-bit
Windows 10 and 11. The Windows activation
status button opens an elevated PowerShell window and leaves it open; add your script in
WindowsActivationStatus_Click in MainWindow.xaml.cs. The activation indicator
appears below PC information and above the author credit, in the same font
size as the author credit. It checks Windows licensing when the app starts and
displays green when activated or red when not activated.
Activation Tool is a dropdown with the App default action. To add a ZIP option,
edit activationZipOptions in MainWindow.xaml.cs (look for the comment above
the example) and provide the display name you choose and its HTTPS ZIP URL.
The app downloads and safely extracts a configured ZIP under
Desktop\Programs\ActivationTools, then opens its folder for review.

The PC information section displays the Windows product, version, and build
beside its subtitle. The CPU card shows exact cache capacities and core/thread
counts. Other hardware cards show motherboard and BIOS; RAM frequency,
occupied slot count, and each module's capacity and product name (without
individual slot labels); available GPU and VRAM clock speeds; GPU VRAM and
AMD/NVIDIA driver versions; and storage capacity. GPU memory capacity is shown
alongside the adapter name. Hardware information loads in the background when
the section is opened. NVIDIA clock entries show factory/base frequencies; AMD clock entries use
default frequencies through ADL Overdrive 8 or Overdrive N. The AMD driver
entry prefers the
Adrenalin release version over the Windows driver version.
Connecting or removing a flash drive refreshes only the flash-drive list.
Physical USB storage devices appear individually in their own section, with
each device's capacity shown (not once per mounted volume).
USB/removable disks are excluded from internal storage totals. Capacity values
use readable units (KB, MB, GB, TB) as appropriate. Its Export button saves
SysInfo.txt to the Desktop with
the hardware information shown in the PC information cards.
Flash-drive listings are excluded. The app asks whether to open the file after
exporting it.

The Tweaks section contains embedded PowerShell payloads under assets\Tweaks:
Windows Debloat, Explorer, Mouse and Keyboard, Windows Settings, Reserved
Storage, Date and Time, Xbox Game Bar, Narrator, and User Account Control.
TweakCatalog.cs contains
each display name, description, embedded resource name, and administrator
requirement so you can rename or update the entries in one place. The Xbox Game
Bar entry provides Restore and Run actions, in that order. Select an action to
review the description and confirm before it starts. Administrator-required
actions request UAC; the others run for the current user. Output streams to the
in-app activity console without a separate console window. The app stays open
until the action finishes. These scripts can change or remove Windows features;
review them before running and expect that a restart may be needed.
The Narrator action also clears Windows screen-reader accessibility flags.
The UAC action can disable UAC prompts and admin approval mode system-wide;
this reduces Windows security and may prevent Store apps from working until
UAC is restored and Windows is restarted. Its Restore action sets the standard
Windows UAC policy values.

Open ProgramsHub.csproj in Visual Studio and build the project. The build
machine needs the .NET Framework 4.5.2 Developer Pack (targeting pack). For
Windows 8, install the .NET Framework 4.5.2 runtime.
=======
# ProgramsHub
A simple app that will allow you to download app's with one click
>>>>>>> origin/main
=======
# ProgramsHub
A simple app that will allow you to download app's with one click
>>>>>>> origin/main
>>>>>>> 2157cce (xui)
