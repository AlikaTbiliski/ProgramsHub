using System.Collections.Generic;

namespace ProgramsHub
{
    public static class AppCatalog
    {
        // Add a direct download URL in the final argument for each entry below.
        // Leave URLs empty until you have verified and chosen the links yourself.
        // The file name is the name that will be used to save the downloaded installer.
        // Optional iconFileName is a PNG or ICO path relative to assets\icons.
        // Only explicitly named icons are embedded; entries without one use the initial badge.
        // Example: new ProgramItem("Google Chrome", "Browsers", "GoogleChrome.exe",
        //     "https://example.com/ChromeSetup.exe", "browsers/chrome.png")
        public static IList<ProgramItem> CreateItems()
        {
            return new List<ProgramItem>
            {
                // Browsers
                new ProgramItem("Google Chrome", "Browsers", "GoogleChrome.exe", "https://dl.google.com/tag/s/appguid%3D%7B8A69D345-D564-463C-AFF1-A69D9E530F96%7D%26iid%3D%7B65E5F9AF-14AC-107C-125B-C42D13F0AB97%7D%26lang%3Den%26browser%3D4%26usagestats%3D0%26appname%3DGoogle%2520Chrome%26needsadmin%3Dprefers%26ap%3D-arch_x64-statsdef_1%26installdataindex%3Dempty/update2/installers/ChromeSetup.exe", "browsers/chrome.png", latestDownloadUrl: "https://dl.google.com/tag/s/appguid%3D%7B8A69D345-D564-463C-AFF1-A69D9E530F96%7D%26iid%3D%7B65E5F9AF-14AC-107C-125B-C42D13F0AB97%7D%26lang%3Den%26browser%3D4%26usagestats%3D0%26appname%3DGoogle%2520Chrome%26needsadmin%3Dprefers%26ap%3D-arch_x64-statsdef_1%26installdataindex%3Dempty/update2/installers/ChromeSetup.exe"),
                new ProgramItem("Brave", "Browsers", "Brave.exe", "https://referrals.brave.com/latest/BraveBrowserSetup-BRV090.exe", "browsers/brave.png", latestDownloadUrl: "https://referrals.brave.com/latest/BraveBrowserSetup-BRV090.exe"),
                new ProgramItem("Brave Nightly", "Browsers", "BraveNightly.exe", "https://referrals.brave.com/latest/BraveBrowserNightlySetup.exe", "browsers/bravenightly.png", latestDownloadUrl: "https://referrals.brave.com/latest/BraveBrowserNightlySetup.exe"),
                new ProgramItem("Opera", "Browsers", "Opera.exe", "https://net.geo.opera.com/opera/stable/windows", "browsers/opera.png", latestDownloadUrl: "https://net.geo.opera.com/opera/stable/windows"),
                new ProgramItem("Opera GX", "Browsers", "OperaGX.exe", "https://net.geo.opera.com/opera_gx/stable/windows", "browsers/operagx.png", latestDownloadUrl: "https://net.geo.opera.com/opera_gx/stable/windows"),
                new ProgramItem("Firefox", "Browsers", "Firefox.exe", "https://download-installer.cdn.mozilla.net/pub/firefox/releases/157.0.1/win32/en-US/Firefox%20Installer.exe", "browsers/firefox.png", latestDownloadUrl: "https://download.mozilla.org/?product=firefox-latest-ssl&os=win64&lang=en-US"),
                new ProgramItem("Yandex Browser", "Browsers", "YandexBrowser.exe", "https://cloudcdn-fra-03.cdn.yandex.net/cdnrdhiklxf3y52ejt4c/browser/int/26_10_0_1796_118428/en/lite/Yandex.exe", "browsers/yandex.png"),
                new ProgramItem("Microsoft Edge", "Browsers", "MicrosoftEdge.exe", "https://c2rsetup.officeapps.live.com/c2r/downloadEdge.aspx?platform=Default&source=EdgeStablePage&Channel=Stable&language=en&Consent=1&brand=M100", "browsers/edge.png"),
                new ProgramItem("Zen Browser", "Browsers", "ZenBrowser.exe", "https://github.com/zen-browser/desktop/releases/download/1.23.2b/zen.installer.exe", "browsers/zen.png", latestReleaseRepository: "zen-browser/desktop", latestReleaseAssetPattern: "^zen\\.installer\\.exe$"),
                new ProgramItem("Vivaldi", "Browsers", "Vivaldi.exe", "https://downloads.vivaldi.com/stable/Vivaldi.8.2.4133.84.x64.exe", "browsers/vivaldi.png"),
                new ProgramItem("LibreWolf", "Browsers", "LibreWolf.exe", "https://dl.librewolf.net/librewolf/157.0.1-1/librewolf-157.0.1-1-windows-x86_64-setup.exe", "browsers/librewolf.png"),
                new ProgramItem("Tor Browser", "Browsers", "TorBrowser.exe", "https://dist.torproject.org/torbrowser/15.0.20/tor-browser-windows-x86_64-portable-15.0.20.exe", "browsers/tor.png"),
                new ProgramItem("Mullvad Browser", "Browsers", "MullvadBrowser.exe", "https://cdn.mullvad.net/browser/15.0.24/mullvad-browser-windows-x86_64-15.0.24.exe", "browsers/mullvad.png"),

                // Software
                new ProgramItem("Steam", "Software", "SteamSetup.exe", "https://cdn.fastly.steamstatic.com/client/installer/SteamSetup.exe", "software/steam.png"),
                new ProgramItem("Discord", "Software", "DiscordSetup.exe", "https://discord.com/api/downloads/distributions/app/installers/latest?channel=stable&platform=win&arch=x64", "software/discord.png"),
                new ProgramItem("Epic Games", "Software", "EpicInstaller.exe", "https://launcher-public-service-prod06.ol.epicgames.com/launcher/api/installer/download/EpicGamesLauncherInstaller.exe", "software/epicgames.png"),
                new ProgramItem("qBittorrent", "Software", "qBittorrentSetup.exe","https://github.com/qbittorrent/qBittorrent/releases/download/release-5.2.1/qbittorrent_5.2.1_x64_setup.exe", "software/qbittorrent.png", latestReleaseRepository: "qbittorrent/qBittorrent", latestReleaseAssetPattern: @"^qbittorrent_[0-9.]+_x64_setup\.exe$"),
                new ProgramItem("Notepad++", "Software", "NotepadPlusPlusSetup.exe", "https://github.com/notepad-plus-plus/notepad-plus-plus/releases/download/v8.9.8.1/npp.8.9.8.1.Installer.x64.exe", "software/notepad.png", latestReleaseRepository: "notepad-plus-plus/notepad-plus-plus", latestReleaseAssetPattern: "^npp\\..*\\.Installer\\.x64\\.exe$"),
                new ProgramItem("K-Lite Codec Pack", "Software", "K-Lite.exe", "https://files2.codecguide.com/K-Lite_Codec_Pack_2020_Standard.exe", "software/mpc.png"),
                new ProgramItem("Media Player Classic", "Software", "MPC.exe", "https://github.com/mpc-hc/mpc-hc/releases/download/1.7.13/MPC-HC.1.7.13.x64.exe", "software/mpc.png", latestReleaseRepository: "clsid2/mpc-hc", latestReleaseAssetPattern: "^MPC-HC\\..*\\.x64\\.exe$"),
                new ProgramItem("VLC Media Player", "Software", "VLCSetup.exe", "https://get.videolan.org/vlc/3.0.24/win64/vlc-3.0.24-win64.exe", null, latestReleaseAssetPattern: @"href=[""'](?<asset>vlc-(?<version>[0-9.]+)-win64\.exe)[""']", latestReleaseIndexUrl: "https://get.videolan.org/vlc/last/win64/"),
                new ProgramItem("7-Zip", "Software", "7-zip.exe", "https://github.com/ip7z/7zip/releases/download/26.06/7z2606-x64.exe", "software/7zip.png", latestReleaseRepository: "ip7z/7zip", latestReleaseAssetPattern: "^7z\\d+-x64\\.exe$"),
                new ProgramItem("Everything", "Software", "EverythingSetup.exe", "https://www.voidtools.com/Everything-1.4.1.1032.x64-Setup.exe", "software/everything.png"),
                new ProgramItem("WizTree", "Software", "WizTreeSetup.exe", "https://diskanalyzer.com/files/wiztree_4_33_setup.exe", "software/wiztree.png"),
                new ProgramItem("Crystal Disk Mark", "Software", "CrystalDiskMark.exe", "https://yer.dl.sourceforge.net/project/crystaldiskmark/9.0.3/CrystalDiskMark9_0_3Ads.exe?viasf=1&fid=e4f1dfffccd51f07&e=1791748985&st=p-uOZuu-vYvsygNjsq1UQA"),
                new ProgramItem("Crystal Disk Info", "Software", "CrystalDiskInfo.exe", "https://yer.dl.sourceforge.net/project/crystaldiskinfo/9.9.2/CrystalDiskInfo9_9_2Ads.exe?viasf=1&fid=f2dd8b5b3492db46&e=1791748929&st=MPdEPRmHhPomCt0Ki_LfOg", "software/crystaldiskinfo.png"),
                new ProgramItem("iTunes", "Software", "iTunesSetup.exe", "https://secure-appldnld.apple.com/itunes12/142-28289-20261026-6acff6c8-72eb-4045-84eb-fd35239ac645/iTunes64Setup.exe", "software/itunes.png"),
                new ProgramItem("Sideloadly", "Software", "Sideloadly.exe", "https://sideloadly.io/SideloadlySetup64.exe", "software/sideloadly.png"),

                // Utilities
                new ProgramItem("RustDesk", "Utilities", "RustDesk.exe", "https://github.com/rustdesk/rustdesk/releases/download/1.5.3/rustdesk-1.5.3-x86_64.exe", "utilities/rustdesk.png", latestReleaseRepository: "rustdesk/rustdesk", latestReleaseAssetPattern: "^rustdesk-[0-9.]+-x86_64\\.exe$"),
                new ProgramItem("Winaero Tweaker", "Utilities", "WinaeroTweaker.zip", "https://winaerotweaker.com/download/winaerotweaker.zip", "utilities/winaero.png"),
                new ProgramItem("MSI Afterburner", "Utilities", "MSIAfterburner.zip", "https://ftp.nluug.nl/pub/games/PC/guru3d/afterburner/[Guru3D.com]-MSIAfterburnerSetup465.zip", "utilities/msi.png"),
                new ProgramItem("Equicord", "Utilities", "Equilotl.exe", "https://github.com/Equicord/Equilotl/releases/latest/download/Equilotl.exe", "utilities/equicord.png"),
                new ProgramItem("Testcord", "Utilities", "Testcord.exe", "https://git.testcord.dev/testcord-devs/testcord-builds/-/raw/a09fa0af1eff86c1c8465a6c5093469df578b19c/testaller-windows-x64-gui.exe", "utilities/testcord.png"),
                new ProgramItem("Steam Millennium", "Utilities", "SteamMillennium.exe", "https://github.com/SteamClientHomebrew/Installer/releases/latest/download/MillenniumInstaller-Windows.exe", "utilities/millennium.png"),
                new ProgramItem("CPU-Z", "Utilities", "CPU-Z.zip", "https://download.cpuid.com/cpu-z/cpu-z_3.01-en.zip", "utilities/cpuz.png"),
                new ProgramItem("GPU-Z", "Utilities", "GPU-Z.exe", "https://ozone3d.net/dl/dlz/GPU-Z.2.71.0.exe", "utilities/gpuz.png"),
                new ProgramItem("HWiNFO", "Utilities", "HWiNFO.zip", "https://www.sac.sk/download/utildiag/hwi_854.zip", "utilities/hwinfo.png"),
                new ProgramItem("OCCT", "Utilities", "OCCT.exe", "https://www.ocbase.com/download-bin/edition:Personal/os:Windows", "utilities/occt.png"),
                new ProgramItem("FurMark", "Utilities", "FurMarkSetup.exe", "https://geeks3d.com/downloads/2025/fm2/2_10_dbc69dd0a08da5ff09169a4fc759ddaa/FurMark_2.10.2_Win64_Setup.exe", "utilities/furmark.png"),
                new ProgramItem("Nvidia Cleanup Tool", "Utilities", "NvidiaCleanupTool.exe", ""),
                new ProgramItem("NVIDIA Profile Inspector", "Utilities", "NvidiaProfileInspector.exe", ""),
                new ProgramItem("DDU", "Utilities", "DDU.exe", ""),
                new ProgramItem("AMD Cleanup Utility", "Utilities", "AMDCleanupUtility.exe", ""),

                // Drivers
                new ProgramItem("NVIDIA Graphics Driver", "Drivers", "", "", "utilities/nvidia.png", isNvidiaDriver: true),
                new ProgramItem("Nvidia App", "Drivers", "NVIDIA_app_v11.0.9.585_x64.exe", "https://us.download.nvidia.com/nvapp/client/11.0.9.585/x64/NVIDIA_app_v11.0.9.585_x64.exe", "utilities/nvidia.png"),
                new ProgramItem("NvidiaCleanInstall", "Drivers", "NVCleanInstall.exe", ""),
                new ProgramItem("AMD Graphics Driver", "Drivers", "", "", "utilities/amd.png", isAmdDriver: true),
            };
        }
    }
}
