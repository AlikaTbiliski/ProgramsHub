# ProgramsHub

ProgramsHub is a Windows desktop app for finding, downloading, and organizing
software installers, graphics drivers, and selected Windows maintenance tools.
It brings frequently used downloads and system information together in one
interface.

## ✨ What the app includes

- **📦 Software catalog:** Browse curated Browsers, Software, Utilities, and
  Drivers sections. Search the catalog and see download progress and status
  from the app.
- **🔄 Latest releases:** Some catalog entries can look up a current release from
  the publisher's download endpoint, GitHub Releases, or an official release
  index. When a configured lookup is unavailable, an entry can use its
  configured fallback download.
- **🎮 Graphics driver pickers:** NVIDIA GeForce users can choose from compatible
  Game Ready or Studio releases. AMD users can choose from current and archived
  releases listed for their detected GPU and Windows version. The selected
  installer is saved with the filename supplied by the vendor.
- **⬇️ Managed downloads:** Downloads are stored under
  `Desktop\Programs\<section>`. The app shows progress and, when available,
  estimated time remaining. Downloads can be paused, resumed, or cancelled.
  ZIP downloads are extracted into a matching folder. Downloads are not
  launched automatically; choose **Run** when you are ready.
- **🛠️ Windows Tweaks:** Review the description of each maintenance action before
  confirming it. Some actions request administrator access. The actions can
  change Windows settings or remove components; read the warnings in the app
  before running them.
- **🖥️ PC information:** Review Windows, processor, motherboard, memory, graphics,
  storage, and removable-drive information. Export the displayed hardware
  summary to `SysInfo.txt` on the Desktop.
- **📄 Office setup:** Prepare the Microsoft Office Deployment Tool, select one of
  the included Office configurations, and launch the setup command with UAC
  elevation.
- **🎨 Appearance:** The app follows the Windows app theme at startup and offers
  an in-app light/dark theme switch.

## 💻 Compatibility

ProgramsHub is a WPF application targeting .NET Framework 4.5.2. It is designed
for Windows 8, Windows 10, and Windows 11; Windows 8 requires the .NET Framework
4.5.2 runtime. AMD's dynamic graphics-driver lookup supports 64-bit Windows 10
and Windows 11. Driver and software catalogs require an internet connection.

## 🔒 Download and safety notes

The app downloads files from the URLs configured for each catalog entry. Check
that a download is from a source you trust before running it. Selecting **Run**
is an explicit action; ProgramsHub does not silently launch downloaded
installers.

> [!WARNING]
> Disabling User Account Control reduces windows protection and can affect Store apps.
> Review any tweak's description carefully before confirming it.
> Tweaks may also change security, accessibility, privacy or Windows features and may require a restart.

Clearing downloads only targets files associated with catalog entries in the
currently selected section. It does not erase unrelated files from the
section's Programs folder.

## 📚 Technical documentation

For application flow, download and driver lookup behavior, project structure,
and instructions for maintaining the catalogs, see
[How it works](docs/how-it-works.md).

## 🛠️ Building app yourself
### Before continuing, ensure that you have [.NET SDK](https://dotnet.microsoft.com/en-us/download) installed on your PC
If your **Winget** works, you can download .NET SDK using it.

```
winget search Microsoft.DotNet.SDK
```
Choose version from 5 to Latest one and type version instead of XX
```
winget install --id Microsoft.DotNet.SDK.XX --exact
```

After getting .NET SDK

```
git clone https://github.com/AlikaTbiliski/ProgramsHub.git
cd ProgramsHub
dotnet build --configuration Release
```

After building app, you can find it in ```\Bin\Release```