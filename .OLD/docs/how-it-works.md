# How ProgramsHub works

This document describes the application's runtime flow and where maintainers
can change its catalogs and embedded actions. The user-facing feature overview
is in the [README](../README.md).

## Startup and navigation

`App.xaml` starts the WPF `MainWindow`. On startup, the main window reads the
Windows app-theme setting, creates view models from `AppCatalog`, restores the
downloaded state it can find under `Desktop\Programs`, and loads the tweak
definitions from `TweakCatalog`.

The sidebar switches among the Browsers, Software, Utilities, Drivers, Tweaks,
and PC information views. Catalog sections filter the same catalog collection;
the Drivers view also offers a motherboard search shortcut. The PC information
view gathers hardware details when opened.

## Software catalog and downloads

`AppCatalog.cs` is the source of the downloadable program list. Each
`ProgramItem` contains a display name, section, suggested filename, and
download URL. Entries can also define:

- A rolling latest-download URL.
- A GitHub repository and asset-name pattern for its latest release.
- An official index URL and asset-name pattern.
- An optional icon path relative to `assets\icons`.

When a download starts, ProgramsHub resolves the configured latest source when
available, validates the HTTPS address, and uses the configured fallback if a
latest lookup fails and a fallback exists. The app downloads to a temporary
`.part` file in `Desktop\Programs\<section>`, then replaces or moves it into
place after the transfer completes. This keeps an existing complete download
intact if the replacement download is cancelled or fails. Progress, pause,
resume, cancellation, and transfer timing are tracked per catalog item.

ZIP files are extracted after download into a same-named folder. The app does
not start installers automatically. **Run** launches a downloaded installer,
or opens a file picker for an executable inside a portable archive. At startup,
the app checks catalog-associated files to restore available Run actions.

Clear downloads only removes files and extracted folders associated with
catalog entries in the selected section. It does not recursively clear the
whole Programs folder.

## Graphics driver lookup

The NVIDIA picker detects the Windows-reported GeForce model and Windows
version, then queries NVIDIA's lookup and driver services. It offers Game Ready
or Studio releases, filters out unusable entries, and displays the official
version, release information, and installer filename. The selected official
download URL and filename are passed to the regular download flow.

The AMD picker detects the Radeon adapter and Windows version, resolves the
product against AMD's support catalog, and reads both the product's current
support page and its previous-driver archive. For integrated Radeon graphics,
the AMD processor model can be used to find the support page. The picker lists
the Windows-compatible releases and retains AMD's release labels and original
installer names.

Both pickers inherit the main window's selected theme and use the app's normal
download progress, cancellation, and file replacement behavior after a release
is selected. AMD downloads include the vendor-site referrer required by its
driver server; the app rejects HTML responses, incomplete transfers, and files
without a Windows executable signature before saving the installer.

## Windows Tweaks

`TweakCatalog.cs` defines each action's display name, description, embedded
resource name, administrator requirement, and optional restore action. The
corresponding payloads are embedded from `assets\Tweaks` by
`ProgramsHub.csproj`.

The user selects an action and confirms it before execution. The app requests
elevation for actions marked as requiring administrator access, streams output
to the in-app activity console, and writes diagnostic logs under
`%LOCALAPPDATA%\ProgramsHub\TweakLogs`. Actions with a restore payload expose
that separately. Review the payloads and their effects before changing them.

## PC information and device updates

Hardware details are collected from Windows management interfaces, the
registry, and vendor APIs where applicable. GPU clock and release information
uses NVIDIA or AMD-specific paths when available. Removable-drive changes
refresh the removable-drive list without rebuilding the other hardware cards.
When Windows only identifies an NVIDIA or AMD adapter generically, ProgramsHub
uses its PCI vendor, device, and subsystem IDs to resolve the model through the
cached PCI ID database.
The Export action writes the displayed system summary to `SysInfo.txt` on the
Desktop.

## Office setup

The Office installation menu downloads the Microsoft Office Deployment Tool
into `Desktop\Programs\Office` and extracts `setup.exe`. The Office version
choices are XML configuration files embedded from `assets\OfficeVersions`.
Choosing a configuration copies it into the Office folder and starts an
elevated command that runs the deployment tool with that configuration.

## Extending the project

### Add or change a catalog entry

Edit `AppCatalog.cs` and add or update a `ProgramItem`. Use a direct HTTPS
download URL where possible. Add a latest-release source only when its official
endpoint and asset pattern are known. Keep a fallback URL if the program should
remain downloadable when a latest-release lookup is unavailable.

For an icon, place a PNG or ICO file under `assets\icons` and set its relative
path as the entry's `iconFileName`. `extra\CollectCatalogIcons.ps1`, invoked by
the project build, embeds only icons referenced by the catalog.

### Add or change a tweak

Add the payload under `assets\Tweaks`, register its embedded resource in
`ProgramsHub.csproj`, then add its name, user-facing description, resource name,
and elevation requirements in `TweakCatalog.cs`. Read and test the script
before enabling it in the app.

## Build

Open `ProgramsHub.csproj` in Visual Studio or build it with the .NET SDK:

```powershell
dotnet build .\ProgramsHub.csproj --configuration Debug
dotnet build .\ProgramsHub.csproj --configuration Release
```

The project targets .NET Framework 4.5.2 and needs the corresponding reference
assemblies (the project declares the reference-assemblies package).
