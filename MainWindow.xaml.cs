using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Management;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;

namespace ProgramsHub
{
    public partial class MainWindow : Window
    {
        private const string OfficeDeploymentToolUrl =
            "https://download.microsoft.com/download/6c1eeb25-cf8b-41d9-8d0d-cc1dbc032140/officedeploymenttool_20326-20112.exe";
        private const uint NvApiInitializeId = 0x0150E828;
        private const uint NvApiUnloadId = 0xD22BDD7E;
        private const uint NvApiEnumPhysicalGpusId = 0xE5AC921F;
        private const uint NvApiGetFullNameId = 0xCEEE8E9F;
        private const uint NvApiGetAllClockFrequenciesId = 0xDCB616C3;
        private const uint NvApiClockFrequenciesVersion = 2;
        private const uint NvApiBaseClockType = 1;
        private const int NvApiMaxPhysicalGpus = 64;
        private const int NvApiMaxPublicClocks = 32;
        private const int AdlOd8SettingCount = 77;
        private const int AdlOd8GraphicsClockMax = 0;
        private const int AdlOd8MemoryClockMax = 8;
        private const int NvApiGraphicsClockDomain = 0;
        private const int NvApiMemoryClockDomain = 4;
        private static readonly HttpClient Http = CreateHttpClient();
        private static readonly SemaphoreSlim FileSizeLookupConcurrency = new SemaphoreSlim(4);

        private static HttpClient CreateHttpClient()
        {
            // Windows 8's .NET 4.5.2 defaults to older TLS; use TLS 1.2 for HTTPS downloads.
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            return new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
        }
        private readonly ObservableCollection<ProgramItemViewModel> visibleItems =
            new ObservableCollection<ProgramItemViewModel>();
        private readonly ObservableCollection<ProgramItemViewModel> allItems =
            new ObservableCollection<ProgramItemViewModel>();
        private readonly ObservableCollection<SystemInfoItem> systemInfoItems =
            new ObservableCollection<SystemInfoItem>();
        private readonly ObservableCollection<SystemInfoItem> flashDriveItems =
            new ObservableCollection<SystemInfoItem>();
        private readonly DispatcherTimer flashDriveTimer = new DispatcherTimer();
        private readonly DispatcherTimer deviceChangeDebounceTimer = new DispatcherTimer();
        private readonly DispatcherTimer tweakLogTimer = new DispatcherTimer();
        private readonly string programsFolder;
        private ManagementEventWatcher volumeChangeWatcher;
        private HwndSource windowSource;
        private DispatcherOperation pendingDeviceRefresh;
        private string selectedCategory = "Browsers";
        private int activeDownloadCount;
        private bool isClearingDownloads;
        private bool isRefreshingFlashDrives;
        private bool forceFlashDriveRefresh;
        private bool isDarkTheme;
        private bool isThemeTransitioning;
        private int hardwareRefreshVersion;
        private bool isTweakRunning;
        private string tweakLogPath;
        private bool isPreparingOffice;
        private bool officeDeploymentToolReady;
        private string selectedOfficeConfigurationFile;
        private MenuItem officeMenuStatusItem;
        private MenuItem officeInstallCommandMenuItem;
        private readonly ActivationZipOption[] activationZipOptions =
        {
            // Add legitimate ZIP tools here; choose any display name and provide its HTTPS ZIP URL.
            // new ActivationZipOption("YOUR CHOSEN OPTION NAME", "https://example.com/tool.zip")
            new ActivationZipOption("KMS Tools", "https://download1649.mediafire.com/xv2eipe8vasgtn-BMFtAuQBo3SLPW_56FIigttOLThmabv80DnDkoDwGPX3ipB_uURncglLd1jUtj_3Yfst_Qt2MruvbMM-iz9j26M5fG1o0X0EW6yOaPkrbiTJM0yOp8lswiqRk7ewPPsynQIFrS8nZvKk0TodcIzqJHXkqAJsOzQ/698ui2pqb17ixqx/KMSTools2025.zip")
        };
        private readonly OfficeVersionConfiguration[] officeVersions =
        {
            new OfficeVersionConfiguration(
                "Office 2019 Pro",
                "ProgramsHub.OfficeVersions.Office2019Pro.xml"),
            new OfficeVersionConfiguration(
                "Office 2021 Pro",
                "ProgramsHub.OfficeVersions.Office2021Pro.xml"),
            new OfficeVersionConfiguration(
                "Office 2024 Pro",
                "ProgramsHub.OfficeVersions.Office2024Pro.xml"),
            new OfficeVersionConfiguration(
                "Microsoft 365 Enterprise",
                "ProgramsHub.OfficeVersions.Microsoft365Enterprise.xml")
        };

        public MainWindow()
        {
            InitializeComponent();
            ConfigureOfficeInstallationMenu();
            ConfigureActivationToolMenu();
            ApplyTheme(ReadSystemDarkTheme());
            programsFolder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Programs");

            foreach (ProgramItem item in AppCatalog.CreateItems())
            {
                var viewModel = new ProgramItemViewModel(item);
                RestoreDownloadedState(viewModel);
                allItems.Add(viewModel);
            }

            ProgramsList.ItemsSource = visibleItems;
            PcInfoItems.ItemsSource = systemInfoItems;
            FlashDriveItems.ItemsSource = flashDriveItems;
            TweaksList.ItemsSource = TweakCatalog.CreateItems();
            flashDriveTimer.Interval = TimeSpan.FromSeconds(2);
            flashDriveTimer.Tick += FlashDriveTimer_Tick;
            deviceChangeDebounceTimer.Interval = TimeSpan.FromMilliseconds(700);
            deviceChangeDebounceTimer.Tick += DeviceChangeDebounceTimer_Tick;
            tweakLogTimer.Interval = TimeSpan.FromMilliseconds(500);
            tweakLogTimer.Tick += TweakLogTimer_Tick;
            SourceInitialized += MainWindow_SourceInitialized;
            Closing += MainWindow_Closing;
            UpdateCategory();
            RefreshWindowsActivationStatusAsync();
        }

        private void RestoreDownloadedState(ProgramItemViewModel item)
        {
            string destinationFolder = Path.Combine(programsFolder, item.Category);
            if (item.Program.IsNvidiaDriver && Directory.Exists(destinationFolder))
            {
                string nvidiaDriverFile = Directory.GetFiles(destinationFolder, "*.exe")
                    .Where(path => Regex.IsMatch(
                        Path.GetFileName(path),
                        @"^\d+\.\d+-(desktop|notebook)-win10-win11-64bit-.*\.exe$",
                        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                    .OrderByDescending(File.GetLastWriteTimeUtc)
                    .FirstOrDefault();
                if (nvidiaDriverFile != null)
                {
                    item.SetFileName(Path.GetFileName(nvidiaDriverFile));
                    item.DownloadedPath = nvidiaDriverFile;
                    return;
                }
            }

            if (item.Program.IsAmdDriver && Directory.Exists(destinationFolder))
            {
                string amdDriverFile = Directory.GetFiles(destinationFolder, "*.exe")
                    .Where(path => Regex.IsMatch(
                        Path.GetFileName(path),
                        @"^(whql-)?amd-software-(adrenalin|pro)-edition-.+\.exe$",
                        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                    .OrderByDescending(File.GetLastWriteTimeUtc)
                    .FirstOrDefault();
                if (amdDriverFile != null)
                {
                    item.SetFileName(Path.GetFileName(amdDriverFile));
                    item.DownloadedPath = amdDriverFile;
                    return;
                }
            }

            string fileName = Path.GetFileName(item.Program.FileName);
            if (string.IsNullOrWhiteSpace(fileName) ||
                !string.Equals(fileName, item.Program.FileName, StringComparison.Ordinal))
                return;

            string downloadedPath = Path.Combine(destinationFolder, fileName);
            if (!File.Exists(downloadedPath))
                return;

            bool isPortableArchive = HasZipExtension(fileName);
            string extractedFolder = isPortableArchive
                ? Path.Combine(destinationFolder, Path.GetFileNameWithoutExtension(fileName))
                : null;

            item.IsPortableArchive = isPortableArchive;
            item.PortableExtractedPath = extractedFolder;
            item.DownloadedPath = downloadedPath;
        }

        private bool ReadSystemDarkTheme()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    object value = key == null ? null : key.GetValue("AppsUseLightTheme");
                    if (value != null)
                        return Convert.ToInt32(value, CultureInfo.InvariantCulture) == 0;
                }
            }
            catch (UnauthorizedAccessException ex)
            {
                Debug.WriteLine("Could not read the Windows app theme setting: " + ex.Message);
            }
            catch (System.Security.SecurityException ex)
            {
                Debug.WriteLine("Could not read the Windows app theme setting: " + ex.Message);
            }

            return false;
        }

        private async void ThemeToggleButton_Click(object sender, RoutedEventArgs e)
        {
            if (isThemeTransitioning)
                return;

            isThemeTransitioning = true;
            ThemeToggleButton.IsEnabled = false;
            try
            {
                await AnimateMainContentOpacityAsync(0, TimeSpan.FromSeconds(1));
                ApplyTheme(!isDarkTheme);
                await AnimateMainContentOpacityAsync(1, TimeSpan.FromSeconds(1));
            }
            finally
            {
                MainContentContainer.Opacity = 1;
                isThemeTransitioning = false;
                ThemeToggleButton.IsEnabled = true;
            }
        }

        private Task AnimateMainContentOpacityAsync(double targetOpacity, TimeSpan duration)
        {
            var completion = new TaskCompletionSource<bool>();
            var animation = new DoubleAnimation
            {
                From = MainContentContainer.Opacity,
                To = targetOpacity,
                Duration = duration,
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut }
            };
            animation.Completed += (sender, args) => completion.TrySetResult(true);
            MainContentContainer.BeginAnimation(UIElement.OpacityProperty, animation);
            return completion.Task;
        }

        private void ApplyTheme(bool useDarkTheme)
        {
            isDarkTheme = useDarkTheme;
            string[] brushNames =
            {
                "WindowBrush", "SurfaceBrush", "InputBrush",
                "PrimaryTextBrush", "BodyTextBrush", "SearchTextBrush", "MutedBrush",
                "SubtleTextBrush", "PlaceholderTextBrush", "BadgeTextBrush",
                "SoftAccentBrush",
                "SoftAccentTextBrush", "IconAccentTextBrush", "BorderBrush",
                "CardBorderBrush", "SearchIconBrush",
                "FolderButtonTextBrush"
            };
            string[] fixedSidebarBrushNames =
            {
                "SidebarBrush", "SidebarMutedBrush", "NavigationTextBrush",
                "NavigationHoverBrush", "NavigationSelectedBrush",
                "NavigationSelectedTextBrush", "SidebarDividerBrush"
            };

            foreach (string brushName in brushNames)
            {
                string resourceName = useDarkTheme ? "Dark" + brushName : brushName;
                Resources[brushName] = Application.Current.Resources[resourceName];
            }

            foreach (string brushName in fixedSidebarBrushNames)
                Resources[brushName] =
                    Application.Current.Resources["Dark" + brushName];

            ThemeToggleButton.Content = useDarkTheme ? "☀" : "☾";
            ThemeToggleButton.ToolTip = useDarkTheme
                ? "Switch to light theme"
                : "Switch to dark theme";

        }

        private void CategoryButton_Click(object sender, RoutedEventArgs e)
        {
            Button clicked = (Button)sender;
            string previousCategory = selectedCategory;
            selectedCategory = Convert.ToString(clicked.Content);
            if (previousCategory == "Tweaks" &&
                selectedCategory != "Tweaks" &&
                !isTweakRunning)
                StatusText.Text = "Ready";

            foreach (Button button in new[]
            {
                BrowsersButton, SoftwareButton, UtilitiesButton, DriversButton,
                TweaksButton, PcInfoButton
            })
            {
                button.Tag = button == clicked ? "Selected" : null;
            }

            UpdateCategory();
        }

        private void ConfigureOfficeInstallationMenu()
        {
            ContextMenu menu = OfficeInstallationButton.ContextMenu;
            officeMenuStatusItem = menu.Items.OfType<MenuItem>()
                .First(item => Equals(item.Tag, "OfficeMenuStatus"));
            officeInstallCommandMenuItem = menu.Items.OfType<MenuItem>()
                .First(item => Equals(item.Tag, "OfficeInstallCommand"));

            foreach (OfficeVersionConfiguration version in officeVersions)
            {
                var menuItem = new MenuItem
                {
                    Header = version.Name,
                    Tag = version,
                    IsEnabled = false
                };
                menuItem.Click += OfficeVersionMenuItem_Click;
                menu.Items.Insert(menu.Items.IndexOf(officeInstallCommandMenuItem), menuItem);
            }
        }

        private void ConfigureActivationToolMenu()
        {
            ContextMenu menu = WindowsActivationButton.ContextMenu;
            foreach (ActivationZipOption option in activationZipOptions)
            {
                if (string.IsNullOrWhiteSpace(option.Name) ||
                    string.IsNullOrWhiteSpace(option.DownloadUrl))
                    continue;

                var menuItem = new MenuItem
                {
                    Header = option.Name,
                    Tag = option
                };
                menuItem.Click += ActivationZipOption_Click;
                menu.Items.Insert(menu.Items.Count - 1, menuItem);
            }
        }

        private void ActivationToolMenu_Click(object sender, RoutedEventArgs e)
        {
            ContextMenu menu = WindowsActivationButton.ContextMenu;
            menu.PlacementTarget = WindowsActivationButton;
            menu.IsOpen = true;
        }

        private async void OfficeInstallation_Click(object sender, RoutedEventArgs e)
        {
            if (isPreparingOffice)
                return;

            isPreparingOffice = true;
            OfficeInstallationButton.IsEnabled = false;
            try
            {
                string officeFolder = Path.Combine(programsFolder, "Office");
                Directory.CreateDirectory(officeFolder);
                string setupPath = Path.Combine(officeFolder, "setup.exe");
                if (!officeDeploymentToolReady && File.Exists(setupPath))
                    SetOfficeDeploymentToolReady();

                if (!officeDeploymentToolReady)
                {
                    StatusText.Text = "Downloading Office Deployment Tool...";
                    string toolPath = Path.Combine(
                        officeFolder, "officedeploymenttool_20326-20112.exe");
                    await DownloadOfficeDeploymentToolAsync(toolPath);

                    StatusText.Text = "Extracting Office Deployment Tool...";
                    await Task.Run(() =>
                    {
                        var startInfo = new ProcessStartInfo
                        {
                            FileName = toolPath,
                            Arguments = "/quiet /extract:\"" + officeFolder + "\"",
                            WorkingDirectory = officeFolder,
                            UseShellExecute = true,
                            Verb = "runas"
                        };

                        using (Process process = Process.Start(startInfo))
                            process.WaitForExit();
                    });

                    if (!File.Exists(setupPath))
                        throw new InvalidOperationException(
                            "The Office Deployment Tool did not extract setup.exe. Approve the UAC prompt and try again.");

                    SetOfficeDeploymentToolReady();
                }

                StatusText.Text = "Office Deployment Tool is ready. Choose a version.";
                ContextMenu menu = OfficeInstallationButton.ContextMenu;
                menu.PlacementTarget = OfficeInstallationButton;
                menu.IsOpen = true;
            }
            catch (Exception ex) when (ex is HttpRequestException ||
                                       ex is IOException ||
                                       ex is UnauthorizedAccessException ||
                                       ex is System.Security.SecurityException ||
                                       ex is InvalidOperationException ||
                                       ex is System.ComponentModel.Win32Exception ||
                                       ex is TaskCanceledException)
            {
                StatusText.Text = "Could not prepare Office installation.";
                officeMenuStatusItem.Header = "Office Deployment Tool not prepared";
                MessageBox.Show(this, "Could not download or extract the Office Deployment Tool:" +
                    Environment.NewLine + ex.Message,
                    "Office setup unavailable",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                isPreparingOffice = false;
                OfficeInstallationButton.IsEnabled = true;
            }
        }

        private void SetOfficeDeploymentToolReady()
        {
            officeDeploymentToolReady = true;
            officeMenuStatusItem.Header = "Select an Office version";
            foreach (MenuItem item in OfficeInstallationButton.ContextMenu.Items
                .OfType<MenuItem>().Where(item => item.Tag is OfficeVersionConfiguration))
                item.IsEnabled = true;
        }

        private async Task DownloadOfficeDeploymentToolAsync(string destinationPath)
        {
            string temporaryPath = destinationPath + ".part";
            try
            {
                using (HttpResponseMessage response = await Http.GetAsync(
                    new Uri(OfficeDeploymentToolUrl), HttpCompletionOption.ResponseHeadersRead))
                {
                    response.EnsureSuccessStatusCode();
                    using (Stream source = await response.Content.ReadAsStreamAsync())
                    using (FileStream target = new FileStream(
                        temporaryPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
                    {
                        await source.CopyToAsync(target);
                    }
                }

                if (File.Exists(destinationPath))
                    File.Replace(temporaryPath, destinationPath, null);
                else
                    File.Move(temporaryPath, destinationPath);
            }
            finally
            {
                if (File.Exists(temporaryPath))
                    File.Delete(temporaryPath);
            }
        }

        private void OfficeVersionMenuItem_Click(object sender, RoutedEventArgs e)
        {
            MenuItem menuItem = sender as MenuItem;
            OfficeVersionConfiguration version = menuItem == null
                ? null
                : menuItem.Tag as OfficeVersionConfiguration;
            if (version == null || !officeDeploymentToolReady)
                return;

            try
            {
                string officeFolder = Path.Combine(programsFolder, "Office");
                string configurationPath = Path.Combine(officeFolder, version.Name + ".xml");
                using (Stream resource = Assembly.GetExecutingAssembly()
                    .GetManifestResourceStream(version.ResourceName))
                {
                    if (resource == null)
                        throw new InvalidOperationException(
                            "The embedded configuration is missing: " + version.Name);

                    using (FileStream destination = new FileStream(
                        configurationPath, FileMode.Create, FileAccess.Write, FileShare.None))
                        resource.CopyTo(destination);
                }

                selectedOfficeConfigurationFile = Path.GetFileName(configurationPath);
                officeInstallCommandMenuItem.Header =
                    "Install " + version.Name;
                officeInstallCommandMenuItem.IsEnabled = true;
                StatusText.Text = version.Name +
                    " configuration copied. Starting Office installation...";
                StartOfficeConfiguration();
            }
            catch (Exception ex) when (ex is IOException ||
                                       ex is UnauthorizedAccessException ||
                                       ex is System.Security.SecurityException ||
                                       ex is InvalidOperationException ||
                                       ex is System.ComponentModel.Win32Exception)
            {
                MessageBox.Show(this, "Could not copy the configuration or start Office setup:" +
                    Environment.NewLine + ex.Message,
                    "Office setup unavailable",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void OfficeInstallCommand_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(selectedOfficeConfigurationFile) ||
                isPreparingOffice)
                return;

            try
            {
                StartOfficeConfiguration();
            }
            catch (Exception ex) when (ex is IOException ||
                                       ex is UnauthorizedAccessException ||
                                       ex is System.Security.SecurityException ||
                                       ex is InvalidOperationException ||
                                       ex is System.ComponentModel.Win32Exception)
            {
                MessageBox.Show(this, "Could not start the Office configuration:" +
                    Environment.NewLine + ex.Message,
                    "Office installation could not start",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void StartOfficeConfiguration()
        {
            if (string.IsNullOrWhiteSpace(selectedOfficeConfigurationFile))
                throw new InvalidOperationException("Select an Office version first.");

            string officeFolder = Path.Combine(programsFolder, "Office");
            string setupPath = Path.Combine(officeFolder, "setup.exe");
            string configurationPath = Path.Combine(
                officeFolder, selectedOfficeConfigurationFile);
            if (!File.Exists(setupPath) || !File.Exists(configurationPath))
                throw new FileNotFoundException(
                    "The Office Deployment Tool or selected configuration is missing.");

            var startInfo = new ProcessStartInfo
            {
                FileName = Path.Combine(Environment.SystemDirectory, "cmd.exe"),
                Arguments = "/k cd /d \"" + officeFolder +
                    "\" && setup.exe /configure \"" +
                    selectedOfficeConfigurationFile + "\"",
                WorkingDirectory = officeFolder,
                UseShellExecute = true,
                Verb = "runas"
            };
            Process.Start(startInfo);
            StatusText.Text = "Office setup is running for " +
                Path.GetFileNameWithoutExtension(selectedOfficeConfigurationFile) +
                ". The elevated command window will remain open.";
        }

        private void ClearOfficeFolder_Click(object sender, RoutedEventArgs e)
        {
            if (isPreparingOffice)
                return;

            string officeFolder = Path.Combine(programsFolder, "Office");
            if (!Directory.Exists(officeFolder))
            {
                StatusText.Text = "The Office folder does not exist.";
                return;
            }

            if (MessageBox.Show(this,
                "Delete the Office folder and all files inside it?",
                "Clear Office folder", MessageBoxButton.YesNo, MessageBoxImage.Warning) !=
                MessageBoxResult.Yes)
                return;

            try
            {
                Directory.Delete(officeFolder, true);
                officeDeploymentToolReady = false;
                selectedOfficeConfigurationFile = null;
                officeMenuStatusItem.Header = "Office Deployment Tool not prepared";
                officeInstallCommandMenuItem.Header = "Install selected configuration";
                officeInstallCommandMenuItem.IsEnabled = false;
                foreach (MenuItem item in OfficeInstallationButton.ContextMenu.Items
                    .OfType<MenuItem>().Where(item => item.Tag is OfficeVersionConfiguration))
                    item.IsEnabled = false;

                StatusText.Text = "Deleted Desktop\\Programs\\Office.";
            }
            catch (Exception ex) when (ex is IOException ||
                                       ex is UnauthorizedAccessException ||
                                       ex is System.Security.SecurityException)
            {
                MessageBox.Show(this, "Could not delete the Office folder:" +
                    Environment.NewLine + ex.Message,
                    "Office folder could not be cleared",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ActivationTool_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var startInfo = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = "-NoExit -Command \"irm get.activated.win | iex\"",
                    UseShellExecute = true,
                    Verb = "runas"
                };

                // Add your PowerShell script to startInfo.Arguments here.
                Process.Start(startInfo);
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                MessageBox.Show(this, "Could not open elevated PowerShell:" +
                    Environment.NewLine + ex.Message,
                    "PowerShell could not be opened",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
            catch (InvalidOperationException ex)
            {
                MessageBox.Show(this, "Could not open elevated PowerShell:" +
                    Environment.NewLine + ex.Message,
                    "PowerShell could not be opened",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void ActivationZipOption_Click(object sender, RoutedEventArgs e)
        {
            MenuItem menuItem = sender as MenuItem;
            ActivationZipOption option = menuItem == null
                ? null
                : menuItem.Tag as ActivationZipOption;
            if (option == null)
                return;

            Uri downloadUri;
            if (!Uri.TryCreate(option.DownloadUrl, UriKind.Absolute, out downloadUri) ||
                downloadUri.Scheme != Uri.UriSchemeHttps)
            {
                MessageBox.Show(this, "The configured ZIP option must use a valid HTTPS URL.",
                    "Invalid ZIP link", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            string safeName = Path.GetFileName(option.Name);
            if (string.IsNullOrWhiteSpace(safeName) ||
                !string.Equals(safeName, option.Name, StringComparison.Ordinal))
            {
                MessageBox.Show(this, "The ZIP option name must not contain a folder path.",
                    "Invalid ZIP option", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            string activationFolder = Path.Combine(programsFolder, "ActivationTools");
            string zipPath = Path.Combine(activationFolder, safeName + ".zip");
            string extractedFolder = Path.Combine(activationFolder, safeName);
            string temporaryPath = zipPath + ".part";
            try
            {
                Directory.CreateDirectory(activationFolder);
                StatusText.Text = "Downloading " + option.Name + "...";
                using (HttpResponseMessage response = await Http.GetAsync(
                    downloadUri, HttpCompletionOption.ResponseHeadersRead))
                {
                    response.EnsureSuccessStatusCode();
                    using (Stream source = await response.Content.ReadAsStreamAsync())
                    using (FileStream target = new FileStream(
                        temporaryPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
                        await source.CopyToAsync(target);
                }

                if (File.Exists(zipPath))
                    File.Replace(temporaryPath, zipPath, null);
                else
                    File.Move(temporaryPath, zipPath);

                await Task.Run(() => ExtractZipArchive(zipPath, extractedFolder));
                Process.Start(new ProcessStartInfo(extractedFolder) { UseShellExecute = true });
                StatusText.Text = option.Name +
                    " extracted. Review its files before running anything.";
            }
            catch (Exception ex) when (ex is HttpRequestException ||
                                       ex is IOException ||
                                       ex is InvalidDataException ||
                                       ex is UnauthorizedAccessException ||
                                       ex is System.Security.SecurityException ||
                                       ex is InvalidOperationException ||
                                       ex is System.ComponentModel.Win32Exception ||
                                       ex is TaskCanceledException)
            {
                StatusText.Text = "Could not download or extract " + option.Name + ".";
                MessageBox.Show(this, "Could not download or extract " + option.Name + ":" +
                    Environment.NewLine + ex.Message,
                    "ZIP option failed", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                try
                {
                    if (File.Exists(temporaryPath))
                        File.Delete(temporaryPath);
                }
                catch (Exception ex) when (ex is IOException ||
                                           ex is UnauthorizedAccessException)
                {
                    MessageBox.Show(this, "Could not remove the temporary ZIP file:" +
                        Environment.NewLine + ex.Message,
                        "Temporary file cleanup failed",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
        }

        private async void RefreshWindowsActivationStatusAsync()
        {
            try
            {
                bool isActivated = await Task.Run(() => IsWindowsActivated());
                WindowsActivationStatusText.Text = isActivated
                    ? "Windows is activated"
                    : "Windows is not activated";
                WindowsActivationStatusText.Foreground = new System.Windows.Media.SolidColorBrush(
                    isActivated
                        ? System.Windows.Media.Color.FromRgb(46, 157, 80)
                        : System.Windows.Media.Color.FromRgb(224, 82, 82));
            }
            catch (Exception ex) when (ex is ManagementException ||
                                       ex is UnauthorizedAccessException ||
                                       ex is System.Security.SecurityException)
            {
                Debug.WriteLine("Could not read Windows activation status: " + ex.Message);
                WindowsActivationStatusText.Text = "Windows activation status unavailable";
            }
        }

        private static bool IsWindowsActivated()
        {
            const string windowsApplicationId = "55c92734-d682-4d71-983e-d6ec3f16059f";
            string query = "SELECT LicenseStatus FROM SoftwareLicensingProduct " +
                "WHERE ApplicationID='" + windowsApplicationId + "'";

            using (var searcher = new ManagementObjectSearcher(query))
            using (ManagementObjectCollection products = searcher.Get())
            {
                foreach (ManagementObject product in products)
                using (product)
                {
                    if (Convert.ToInt32(product["LicenseStatus"], CultureInfo.InvariantCulture) == 1)
                        return true;
                }
            }

            return false;
        }

        private void UpdateCategory()
        {
            SearchBox.Text = string.Empty;
            bool isDrivers = selectedCategory == "Drivers";
            bool isPcInfo = selectedCategory == "PC information";
            bool isTweaks = selectedCategory == "Tweaks";
            FooterActions.Visibility = isPcInfo ? Visibility.Collapsed : Visibility.Visible;
            ClearDownloadsButton.Visibility = isTweaks ? Visibility.Collapsed : Visibility.Visible;
            OpenProgramsFolderButton.Visibility = isTweaks ? Visibility.Collapsed : Visibility.Visible;
            ClearDownloadsButton.IsEnabled = !isClearingDownloads &&
                allItems.Any(item => item.Category.Equals(
                    selectedCategory, StringComparison.OrdinalIgnoreCase));
            SearchPanel.Visibility = isPcInfo || isTweaks
                ? Visibility.Collapsed
                : Visibility.Visible;
            SearchBoxBorder.Visibility = isDrivers ? Visibility.Collapsed : Visibility.Visible;
            DriverSearchPanel.Visibility = isDrivers ? Visibility.Visible : Visibility.Collapsed;
            ExportButton.Visibility = isPcInfo ? Visibility.Visible : Visibility.Collapsed;
            WindowsVersionBuildText.Visibility = isPcInfo
                ? Visibility.Visible
                : Visibility.Collapsed;
            ItemCountBadge.Visibility = isPcInfo || isTweaks
                ? Visibility.Collapsed
                : Visibility.Visible;
            PcInfoPanel.Visibility = isPcInfo ? Visibility.Visible : Visibility.Collapsed;
            TweaksPanel.Visibility = isTweaks ? Visibility.Visible : Visibility.Collapsed;
            ProgramsPanel.Visibility = isPcInfo || isTweaks
                ? Visibility.Collapsed
                : Visibility.Visible;
            if (isPcInfo)
            {
                flashDriveTimer.Start();
                StartVolumeChangeWatcher();
                FlashDriveTimer_Tick(this, EventArgs.Empty);
            }
            else
            {
                flashDriveTimer.Stop();
                StopVolumeChangeWatcher();
                hardwareRefreshVersion++;
            }

            if (isPcInfo)
            {
                PageTitle.Text = "PC information";
                PageSubtitle.Text = "Hardware information for this computer.";
                WindowsVersionBuildText.Text = ReadWindowsVersionAndBuild();
                SectionLabel.Text = "HARDWARE";
                visibleItems.Clear();
                RefreshComputerInformationAsync();
                StatusText.Text = "Select Export to save the displayed hardware information to the Desktop.";
                return;
            }

            if (isTweaks)
            {
                PageTitle.Text = "Tweaks";
                PageSubtitle.Text = "Review and run selected Windows maintenance actions.";
                SectionLabel.Text = "SYSTEM TWEAKS";
                visibleItems.Clear();
                StatusText.Text = isTweakRunning
                    ? "A system tweak is running."
                    : "Choose a tweak to run. Review its description first.";
                return;
            }

            PageTitle.Text = selectedCategory;
            PageSubtitle.Text = selectedCategory == "Drivers"
                ? "Download driver installers or search for your motherboard drivers."
                : "Choose an item to download it into its section folder.";
            SectionLabel.Text = "AVAILABLE DOWNLOADS";
            FilterItems();
        }

        private string ReadWindowsVersionAndBuild()
        {
            const string currentVersionKey =
                @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(
                    currentVersionKey, false))
                {
                    if (key == null)
                        return "Windows version/build unavailable.";

                    string productName = ReadWindowsProductName();
                    string displayVersion = Convert.ToString(
                        key.GetValue("DisplayVersion"), CultureInfo.InvariantCulture);
                    string buildNumber = Convert.ToString(
                        key.GetValue("CurrentBuildNumber"), CultureInfo.InvariantCulture);
                    string updateBuild = Convert.ToString(
                        key.GetValue("UBR"), CultureInfo.InvariantCulture);

                    int parsedBuild;
                    if (int.TryParse(buildNumber, NumberStyles.Integer,
                        CultureInfo.InvariantCulture, out parsedBuild) &&
                        parsedBuild >= 22000 &&
                        !string.IsNullOrWhiteSpace(productName) &&
                        productName.StartsWith("Windows 10", StringComparison.OrdinalIgnoreCase))
                    {
                        productName = "Windows 11" + productName.Substring("Windows 10".Length);
                    }

                    var details = new List<string>();
                    if (!string.IsNullOrWhiteSpace(productName))
                        details.Add(productName.Trim());
                    if (!string.IsNullOrWhiteSpace(displayVersion))
                        details.Add("Version " + displayVersion.Trim());
                    if (!string.IsNullOrWhiteSpace(buildNumber))
                    {
                        string fullBuild = string.IsNullOrWhiteSpace(updateBuild)
                            ? buildNumber.Trim()
                            : buildNumber.Trim() + "." + updateBuild.Trim();
                        details.Add("Build " + fullBuild);
                    }

                    return details.Count == 0
                        ? "Windows version/build unavailable."
                        : string.Join("  |  ", details.ToArray());
                }
            }
            catch (UnauthorizedAccessException ex)
            {
                Debug.WriteLine("Could not read Windows version information: " + ex.Message);
            }
            catch (System.Security.SecurityException ex)
            {
                Debug.WriteLine("Could not read Windows version information: " + ex.Message);
            }

            return "Windows version/build unavailable.";
        }

        private static string ReadWindowsProductName()
        {
            try
            {
                using (var searcher = new ManagementObjectSearcher(
                    "SELECT Caption FROM Win32_OperatingSystem"))
                using (ManagementObjectCollection operatingSystems = searcher.Get())
                {
                    foreach (ManagementObject operatingSystem in operatingSystems)
                    using (operatingSystem)
                    {
                        string caption = Convert.ToString(
                            operatingSystem["Caption"], CultureInfo.InvariantCulture);
                        const string microsoftPrefix = "Microsoft ";
                        if (!string.IsNullOrWhiteSpace(caption))
                        {
                            caption = caption.Trim();
                            if (caption.StartsWith(
                                microsoftPrefix, StringComparison.OrdinalIgnoreCase))
                                caption = caption.Substring(microsoftPrefix.Length);
                            return caption;
                        }
                    }
                }
            }
            catch (ManagementException ex)
            {
                Debug.WriteLine("Could not read the Windows product name from WMI: " + ex.Message);
            }
            catch (UnauthorizedAccessException ex)
            {
                Debug.WriteLine("Could not read the Windows product name from WMI: " + ex.Message);
            }
            catch (System.Security.SecurityException ex)
            {
                Debug.WriteLine("Could not read the Windows product name from WMI: " + ex.Message);
            }

            return "Windows edition unavailable";
        }

        private async void TweakRun_Click(object sender, RoutedEventArgs e)
        {
            await RunTweakAsync(sender, false);
        }

        private async void TweakRestore_Click(object sender, RoutedEventArgs e)
        {
            await RunTweakAsync(sender, true);
        }

        private async Task RunTweakAsync(object sender, bool restore)
        {
            if (isTweakRunning)
                return;

            Button button = sender as Button;
            TweakDefinition tweak = button == null
                ? null
                : button.Tag as TweakDefinition;
            if (tweak == null)
                return;

            string resourceName = restore
                ? tweak.RestoreResourceName
                : tweak.ResourceName;
            if (string.IsNullOrWhiteSpace(resourceName))
                return;

            string permissionWarning = tweak.RequiresAdministrator
                ? "Windows will request administrator permission. If you use credentials for a different account, current-user settings may apply to that account."
                : "This changes settings for the current user.";
            if (MessageBox.Show(this,
                (restore ? "Restore " : "Run ") + tweak.Name + "?" +
                Environment.NewLine + Environment.NewLine +
                tweak.Description + Environment.NewLine + Environment.NewLine +
                permissionWarning +
                " Review the script before running; some changes may be difficult to reverse. Continue?",
                restore ? "Confirm tweak restoration" : "Confirm tweak",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                return;

            isTweakRunning = true;
            TweaksList.IsEnabled = false;
            string actionName = restore
                ? "Restore " + tweak.Name
                : tweak.Name;
            TweakConsoleHeader.Text = "ACTIVITY CONSOLE - " + actionName.ToUpperInvariant();
            StatusText.Text = "Preparing " + actionName + "...";
            TweakConsoleText.Text = "Preparing " + actionName + "..." +
                Environment.NewLine;

            string scriptPath = null;
            try
            {
                string logFolder = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "ProgramsHub", "TweakLogs");
                Directory.CreateDirectory(logFolder);
                string runId = DateTime.Now.ToString(
                    "yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-" +
                    Guid.NewGuid().ToString("N");
                tweakLogPath = Path.Combine(logFolder, runId + ".log");
                scriptPath = Path.Combine(logFolder, runId + ".ps1");

                string source;
                using (Stream resource = Assembly.GetExecutingAssembly()
                    .GetManifestResourceStream(resourceName))
                {
                    if (resource == null)
                        throw new InvalidOperationException(
                            "The embedded script is missing: " + resourceName);

                    using (var reader = new StreamReader(resource))
                        source = reader.ReadToEnd();
                }

                int hybridMarker = source.IndexOf("#>", StringComparison.Ordinal);
                int scriptStart = hybridMarker < 0
                    ? -1
                    : source.IndexOf('\n', hybridMarker + 2);
                if (scriptStart < 0)
                    throw new InvalidOperationException(
                        "The embedded tweak script has an invalid hybrid-script header.");

                string powerShellPayload = source.Substring(scriptStart + 1)
                    .TrimStart('\r', '\n');
                File.WriteAllText(scriptPath, powerShellPayload, new UTF8Encoding(false));
                File.WriteAllText(tweakLogPath, string.Empty, new UTF8Encoding(false));

                string wrapper =
                    "$ErrorActionPreference='Stop';" +
                    "$scriptPath=" + PowerShellLiteral(scriptPath) + ";" +
                    "$logPath=" + PowerShellLiteral(tweakLogPath) + ";" +
                    "try { & $scriptPath *>&1 | ForEach-Object { " +
                    "[IO.File]::AppendAllText($logPath, " +
                    "([DateTime]::Now.ToString('HH:mm:ss') + ' ' + [string]$_ + " +
                    "[Environment]::NewLine)) }; exit 0 } catch { " +
                    "[IO.File]::AppendAllText($logPath, " +
                    "([DateTime]::Now.ToString('HH:mm:ss') + ' ERROR: ' + " +
                    "$_.ToString() + [Environment]::NewLine)); exit 1 }";
                string encodedWrapper = Convert.ToBase64String(
                    Encoding.Unicode.GetBytes(wrapper));
                var startInfo = new ProcessStartInfo
                {
                    FileName = Path.Combine(
                        Environment.SystemDirectory,
                        "WindowsPowerShell\\v1.0\\powershell.exe"),
                    Arguments = "-NoLogo -NoProfile -NonInteractive -WindowStyle Hidden " +
                        "-ExecutionPolicy Bypass -EncodedCommand " + encodedWrapper,
                    WorkingDirectory = logFolder,
                    UseShellExecute = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                if (tweak.RequiresAdministrator)
                    startInfo.Verb = "runas";

                using (Process process = Process.Start(startInfo))
                {
                    if (process == null)
                        throw new InvalidOperationException(
                            "Windows PowerShell did not start.");

                    StatusText.Text = actionName + " is running" +
                        (tweak.RequiresAdministrator ? " with administrator permission." : ".");
                    tweakLogTimer.Start();
                    await Task.Run(() => process.WaitForExit());
                    tweakLogTimer.Stop();
                    RefreshTweakConsole();

                    if (process.ExitCode == 0)
                    {
                        Match failureMatch = Regex.Match(
                            TweakConsoleText.Text, @"failures:\s*(\d+)",
                            RegexOptions.IgnoreCase);
                        int failureCount;
                        if (failureMatch.Success &&
                            int.TryParse(failureMatch.Groups[1].Value,
                                NumberStyles.Integer, CultureInfo.InvariantCulture,
                                out failureCount) && failureCount > 0)
                        {
                            StatusText.Text = actionName + " completed with " +
                                failureCount.ToString(CultureInfo.InvariantCulture) +
                                " reported failure(s).";
                            AppendTweakConsoleLine(
                                actionName + " completed with " +
                                failureCount.ToString(CultureInfo.InvariantCulture) +
                                " reported failure(s).");
                        }
                        else
                        {
                            StatusText.Text = actionName +
                                " completed. Review the console; Windows may need a restart.";
                            AppendTweakConsoleLine(
                                actionName + " completed. Restart Windows if required.");
                        }
                    }
                    else
                    {
                        StatusText.Text = actionName + " failed. Review the console output.";
                        AppendTweakConsoleLine(
                            actionName + " failed with exit code " +
                            process.ExitCode.ToString(CultureInfo.InvariantCulture) + ".");
                        MessageBox.Show(this,
                            actionName + " failed. Review the in-app console for details.",
                            "Tweak failed", MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                }
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                tweakLogTimer.Stop();
                RefreshTweakConsole();
                if (ex.NativeErrorCode == 1223)
                {
                    StatusText.Text = "Administrator permission was cancelled.";
                    AppendTweakConsoleLine(
                        "Administrator permission was cancelled; no operation was started.");
                }
                else
                {
                    StatusText.Text = "Could not start " + actionName + ".";
                    AppendTweakConsoleLine(
                        "Could not start the process: " + ex.Message);
                    MessageBox.Show(this, "Could not start " + actionName + ":" +
                        Environment.NewLine + ex.Message,
                        "Tweak could not start", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            catch (Exception ex) when (ex is IOException ||
                                       ex is UnauthorizedAccessException ||
                                       ex is System.Security.SecurityException ||
                                       ex is InvalidOperationException)
            {
                tweakLogTimer.Stop();
                RefreshTweakConsole();
                StatusText.Text = "Could not prepare or run " + actionName + ".";
                AppendTweakConsoleLine(
                    "Could not prepare or run the operation: " + ex.Message);
                MessageBox.Show(this, "Could not prepare or run " + actionName + ":" +
                    Environment.NewLine + ex.Message,
                    "Tweak could not run", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                tweakLogTimer.Stop();
                if (!string.IsNullOrEmpty(scriptPath) && File.Exists(scriptPath))
                {
                    try
                    {
                        File.Delete(scriptPath);
                    }
                    catch (IOException ex)
                    {
                        Debug.WriteLine("Could not remove the temporary tweak script: " + ex.Message);
                    }
                    catch (UnauthorizedAccessException ex)
                    {
                        Debug.WriteLine("Could not remove the temporary tweak script: " + ex.Message);
                    }
                }

                isTweakRunning = false;
                TweaksList.IsEnabled = true;
            }
        }

        private void TweakLogTimer_Tick(object sender, EventArgs e)
        {
            RefreshTweakConsole();
        }

        private void RefreshTweakConsole()
        {
            if (string.IsNullOrEmpty(tweakLogPath) || !File.Exists(tweakLogPath))
                return;

            using (var stream = new FileStream(
                tweakLogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var reader = new StreamReader(stream))
            {
                string output = reader.ReadToEnd();
                const int maximumConsoleCharacters = 50000;
                if (output.Length > maximumConsoleCharacters)
                    output = "[Earlier output trimmed]" + Environment.NewLine +
                        output.Substring(output.Length - maximumConsoleCharacters);

                TweakConsoleText.Text = output;
                TweakConsoleText.ScrollToEnd();
            }
        }

        private void AppendTweakConsoleLine(string line)
        {
            TweakConsoleText.AppendText(line + Environment.NewLine);
            TweakConsoleText.ScrollToEnd();
        }

        private static string PowerShellLiteral(string value)
        {
            return "'" + (value ?? string.Empty).Replace("'", "''") + "'";
        }

        private async void RefreshComputerInformationAsync()
        {
            int refreshVersion = ++hardwareRefreshVersion;
            systemInfoItems.Clear();
            systemInfoItems.Add(new SystemInfoItem("CPU", "Loading hardware information..."));
            systemInfoItems.Add(new SystemInfoItem("Motherboard", "Loading hardware information..."));
            systemInfoItems.Add(new SystemInfoItem("RAM", "Loading hardware information..."));
            systemInfoItems.Add(new SystemInfoItem("GPU", "Loading hardware information..."));
            systemInfoItems.Add(new SystemInfoItem("Storage", "Loading hardware information..."));

            try
            {
                List<SystemInfoItem> information =
                    await Task.Run(() => ReadComputerInformation());
                if (refreshVersion != hardwareRefreshVersion ||
                    selectedCategory != "PC information")
                    return;

                systemInfoItems.Clear();
                foreach (SystemInfoItem item in information)
                    systemInfoItems.Add(item);
            }
            catch (Exception ex)
            {
                Debug.WriteLine("Could not refresh PC information: " + ex);
                if (refreshVersion != hardwareRefreshVersion ||
                    selectedCategory != "PC information")
                    return;

                systemInfoItems.Clear();
                systemInfoItems.Add(new SystemInfoItem(
                    "PC information", "Unable to read hardware information: " + ex.Message));
            }
        }

        private List<SystemInfoItem> ReadComputerInformation()
        {
            var information = new List<SystemInfoItem>
            {
                ReadCpuInfo(),
                ReadMotherboardInfo(),
                ReadMemoryInfo()
            };
            information.AddRange(ReadGpuInfo());
            information.Add(ReadStorageInfo());
            return information;
        }

        private SystemInfoItem ReadCpuInfo()
        {
            try
            {
                using (var searcher = new ManagementObjectSearcher(
                    "SELECT Name, NumberOfCores, NumberOfLogicalProcessors, " +
                    "L2CacheSize, L3CacheSize " +
                    "FROM Win32_Processor"))
                using (ManagementObjectCollection results = searcher.Get())
                {
                    var names = new List<string>();
                    uint cores = 0;
                    uint threads = 0;
                    ulong l2Cache = 0;
                    ulong l3Cache = 0;
                    foreach (ManagementObject result in results)
                    {
                        AddString(names, result["Name"]);
                        cores += ToUInt32(result["NumberOfCores"]);
                        threads += ToUInt32(result["NumberOfLogicalProcessors"]);
                        l2Cache += ToUInt32(result["L2CacheSize"]);
                        l3Cache += ToUInt32(result["L3CacheSize"]);
                    }

                    string cpuTitle = "CPU · " + cores + " Cores/" + threads + " Threads";
                    string caches = "L1 Cache: " + ReadL1Cache() + Environment.NewLine +
                        "L2 Cache: " + FormatCacheSize(l2Cache) + Environment.NewLine +
                        "L3 Cache: " + FormatCacheSize(l3Cache);
                    string processor = names.Count == 0 ? "Not available" : string.Join(
                        Environment.NewLine, names);
                    return new SystemInfoItem(cpuTitle, processor + Environment.NewLine + caches);
                }
            }
            catch (ManagementException ex)
            {
                return new SystemInfoItem("CPU", "Unable to read hardware information: " + ex.Message);
            }
            catch (UnauthorizedAccessException ex)
            {
                return new SystemInfoItem("CPU", "Unable to read hardware information: " + ex.Message);
            }
        }

        private SystemInfoItem ReadMotherboardInfo()
        {
            try
            {
                using (var boardSearcher = new ManagementObjectSearcher(
                    "SELECT Manufacturer, Product FROM Win32_BaseBoard"))
                using (var biosSearcher = new ManagementObjectSearcher(
                    "SELECT SMBIOSBIOSVersion, Version FROM Win32_BIOS"))
                using (ManagementObjectCollection boardResults = boardSearcher.Get())
                using (ManagementObjectCollection biosResults = biosSearcher.Get())
                {
                    ManagementObject board = boardResults.Cast<ManagementObject>().FirstOrDefault();
                    ManagementObject bios = biosResults.Cast<ManagementObject>().FirstOrDefault();
                    string manufacturer = board == null ? null : Convert.ToString(board["Manufacturer"]);
                    string product = board == null ? null : Convert.ToString(board["Product"]);
                    string biosVersion = bios == null ? null : Convert.ToString(bios["SMBIOSBIOSVersion"]);
                    if (string.IsNullOrWhiteSpace(biosVersion) && bios != null)
                        biosVersion = Convert.ToString(bios["Version"]);

                    return new SystemInfoItem("Motherboard",
                        "Model: " + JoinAvailable(manufacturer, product) + Environment.NewLine +
                        "BIOS Version: " + (string.IsNullOrWhiteSpace(biosVersion)
                            ? "Not available"
                            : biosVersion.Trim()));
                }
            }
            catch (ManagementException ex)
            {
                return new SystemInfoItem("Motherboard",
                    "Unable to read hardware information: " + ex.Message);
            }
            catch (UnauthorizedAccessException ex)
            {
                return new SystemInfoItem("Motherboard",
                    "Unable to read hardware information: " + ex.Message);
            }
        }

        private SystemInfoItem ReadMemoryInfo()
        {
            try
            {
                using (var moduleSearcher = new ManagementObjectSearcher(
                    "SELECT Capacity, Speed, ConfiguredClockSpeed, Manufacturer, PartNumber " +
                    "FROM Win32_PhysicalMemory"))
                using (var arraySearcher = new ManagementObjectSearcher(
                    "SELECT MemoryDevices FROM Win32_PhysicalMemoryArray"))
                using (ManagementObjectCollection moduleResults = moduleSearcher.Get())
                using (ManagementObjectCollection arrayResults = arraySearcher.Get())
                {
                    var modules = new List<ManagementObject>();
                    foreach (ManagementObject module in moduleResults)
                    {
                        if (ToUInt64(module["Capacity"]) > 0)
                            modules.Add(module);
                        else
                            module.Dispose();
                    }

                    uint totalSlots = 0;
                    foreach (ManagementObject array in arrayResults)
                    {
                        totalSlots += ToUInt32(array["MemoryDevices"]);
                        array.Dispose();
                    }

                    var speeds = new SortedSet<uint>();
                    foreach (ManagementObject module in modules)
                    {
                        uint configuredSpeed = ToUInt32(module["ConfiguredClockSpeed"]);
                        uint speed = configuredSpeed == 0
                            ? ToUInt32(module["Speed"])
                            : configuredSpeed;
                        if (speed > 0)
                            speeds.Add(speed);
                    }

                    string frequency = speeds.Count == 0
                        ? string.Empty
                        : string.Join(" / ", speeds.Select(speed => speed + " MHz"));
                    string title = "RAM · " + modules.Count + "/" +
                        (totalSlots == 0 ? "?" : totalSlots.ToString(CultureInfo.InvariantCulture)) +
                        " Slots Used" +
                        (frequency.Length == 0 ? "" : " · " + frequency);
                    var details = new List<string>();
                    try
                    {
                        foreach (ManagementObject module in modules)
                        {
                            string size = FormatBytes(ToUInt64(module["Capacity"]));
                            string product = FirstAvailable(
                                Convert.ToString(module["PartNumber"]),
                                Convert.ToString(module["Manufacturer"]),
                                "Product unavailable");
                            details.Add(size + ", " + product);
                        }
                    }
                    finally
                    {
                        foreach (ManagementObject module in modules)
                            module.Dispose();
                    }

                    return new SystemInfoItem(title,
                        details.Count == 0 ? "No memory modules found." : string.Join(Environment.NewLine, details));
                }
            }
            catch (ManagementException ex)
            {
                return new SystemInfoItem("RAM", "Unable to read hardware information: " + ex.Message);
            }
            catch (UnauthorizedAccessException ex)
            {
                return new SystemInfoItem("RAM", "Unable to read hardware information: " + ex.Message);
            }
        }

        private List<SystemInfoItem> ReadGpuInfo()
        {
            var adapters = new List<GpuAdapterInfo>();
            string queryError = null;
            try
            {
                using (var searcher = new ManagementObjectSearcher(
                    "SELECT Name, DriverVersion, PNPDeviceID, AdapterRAM FROM Win32_VideoController"))
                using (ManagementObjectCollection results = searcher.Get())
                {
                    foreach (ManagementObject gpu in results)
                    using (gpu)
                    {
                        var adapter = new GpuAdapterInfo(
                            Convert.ToString(gpu["Name"]),
                            Convert.ToString(gpu["PNPDeviceID"]),
                            Convert.ToString(gpu["DriverVersion"]),
                            ToUInt64(gpu["AdapterRAM"]));
                        if (!IsRemoteDisplayAdapter(adapter))
                            adapters.Add(adapter);
                    }
                }
            }
            catch (ManagementException ex)
            {
                queryError = ex.Message;
            }
            catch (UnauthorizedAccessException ex)
            {
                queryError = ex.Message;
            }

            foreach (GpuAdapterInfo adapter in ReadDisplayAdaptersFromPnp())
            {
                if (!IsRemoteDisplayAdapter(adapter) &&
                    !adapters.Any(existing => SameGpuAdapter(existing, adapter)))
                    adapters.Add(adapter);
            }
            foreach (GpuAdapterInfo adapter in ReadDisplayAdaptersFromRegistry())
            {
                if (!IsRemoteDisplayAdapter(adapter) &&
                    !adapters.Any(existing => SameGpuAdapter(existing, adapter)))
                    adapters.Add(adapter);
            }

            var values = adapters
                .Where(adapter => !string.IsNullOrWhiteSpace(adapter.Name) &&
                    !IsRemoteDisplayAdapter(adapter))
                .GroupBy(adapter => !string.IsNullOrWhiteSpace(adapter.DeviceId)
                    ? adapter.DeviceId
                    : adapter.Name, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First())
                .Select(ResolveAdapterMarketingName)
                .Select(adapter => FormatGpuInfo(adapter,
                    ReadGpuClockInfo(adapter.Name, adapter.DeviceId)))
                .ToList();

            if (values.Count > 0)
            {
                var gpuItems = new List<SystemInfoItem>();
                for (int i = 0; i < values.Count; i++)
                    gpuItems.Add(new SystemInfoItem("GPU " + i, values[i]));
                return gpuItems;
            }

            return new List<SystemInfoItem>
            {
                new SystemInfoItem("GPU",
                    string.IsNullOrWhiteSpace(queryError)
                        ? "No display adapters were reported by Windows."
                        : "Unable to enumerate display adapters: " + queryError)
            };
        }

        private static GpuAdapterInfo ResolveAdapterMarketingName(GpuAdapterInfo adapter)
        {
            bool isNvidia = IsNvidiaAdapter(adapter.Name, adapter.DeviceId);
            bool isAmd = IsAmdAdapter(adapter.Name, adapter.DeviceId);
            if ((!isNvidia && !isAmd) ||
                (isNvidia && ContainsIgnoreCase(adapter.Name, "GeForce")) ||
                (isAmd && ContainsIgnoreCase(adapter.Name, "Radeon")))
                return adapter;

            try
            {
                string resolvedName = PciHardwareIdService.ResolveGpuNameAsync(
                    adapter.DeviceId, CancellationToken.None).GetAwaiter().GetResult();
                if (!string.IsNullOrWhiteSpace(resolvedName))
                    return new GpuAdapterInfo(
                        resolvedName, adapter.DeviceId, adapter.DriverVersion,
                        adapter.MemoryBytes);
            }
            catch (Exception ex) when (
                ex is HttpRequestException ||
                ex is IOException ||
                ex is UnauthorizedAccessException ||
                ex is InvalidOperationException ||
                ex is TimeoutException ||
                ex is OperationCanceledException)
            {
                Debug.WriteLine("Could not resolve GPU name from its PCI hardware ID: " +
                    ex.Message);
            }

            return adapter;
        }

        private List<GpuAdapterInfo> ReadDisplayAdaptersFromPnp()
        {
            var adapters = new List<GpuAdapterInfo>();
            try
            {
                using (var searcher = new ManagementObjectSearcher(
                    "SELECT Name, DeviceID, PNPDeviceID, Status FROM Win32_PnPEntity " +
                    "WHERE PNPClass = 'Display'"))
                using (ManagementObjectCollection results = searcher.Get())
                {
                    foreach (ManagementObject device in results)
                    using (device)
                    {
                        string deviceId = Convert.ToString(device["PNPDeviceID"]);
                        if (string.IsNullOrWhiteSpace(deviceId))
                            deviceId = Convert.ToString(device["DeviceID"]);
                        adapters.Add(new GpuAdapterInfo(
                                Convert.ToString(device["Name"]),
                                deviceId,
                                ReadPnpDriverVersion(deviceId),
                                0));
                    }
                }
            }
            catch (ManagementException ex)
            {
                System.Diagnostics.Debug.WriteLine("PnP display enumeration failed: " + ex.Message);
            }
            catch (UnauthorizedAccessException ex)
            {
                System.Diagnostics.Debug.WriteLine("PnP display enumeration failed: " + ex.Message);
            }

            return adapters;
        }

        private List<GpuAdapterInfo> ReadDisplayAdaptersFromRegistry()
        {
            var adapters = new List<GpuAdapterInfo>();
            try
            {
                using (RegistryKey displayClass = Registry.LocalMachine.OpenSubKey(
                    @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"))
                {
                    if (displayClass == null)
                        return adapters;

                    foreach (string instanceName in displayClass.GetSubKeyNames())
                    using (RegistryKey instance = displayClass.OpenSubKey(instanceName))
                    {
                        if (instance == null)
                            continue;

                        string name = FirstAvailable(
                            Convert.ToString(instance.GetValue("HardwareInformation.AdapterString")),
                            Convert.ToString(instance.GetValue("DriverDesc")),
                            Convert.ToString(instance.GetValue("DriverDescription")));
                        if (name == "Not available" ||
                            name.IndexOf("Microsoft Basic", StringComparison.OrdinalIgnoreCase) >= 0)
                            continue;

                        adapters.Add(new GpuAdapterInfo(
                            name,
                            Convert.ToString(instance.GetValue("MatchingDeviceId")),
                            Convert.ToString(instance.GetValue("DriverVersion")),
                            ReadRegistryMemory(instance)));
                    }
                }
            }
            catch (UnauthorizedAccessException ex)
            {
                System.Diagnostics.Debug.WriteLine("Registry display enumeration failed: " + ex.Message);
            }
            catch (System.Security.SecurityException ex)
            {
                System.Diagnostics.Debug.WriteLine("Registry display enumeration failed: " + ex.Message);
            }

            return adapters;
        }

        private static string ReadPnpDriverVersion(string deviceId)
        {
            if (string.IsNullOrWhiteSpace(deviceId))
                return null;

            try
            {
                using (var searcher = new ManagementObjectSearcher(
                    "SELECT DeviceID, DriverVersion FROM Win32_PnPSignedDriver"))
                using (ManagementObjectCollection drivers = searcher.Get())
                {
                    foreach (ManagementObject driver in drivers)
                    using (driver)
                    {
                        if (string.Equals(
                            Convert.ToString(driver["DeviceID"]), deviceId,
                            StringComparison.OrdinalIgnoreCase))
                            return Convert.ToString(driver["DriverVersion"]);
                    }
                }
            }
            catch (ManagementException ex)
            {
                System.Diagnostics.Debug.WriteLine("PnP driver lookup failed: " + ex.Message);
            }
            catch (UnauthorizedAccessException ex)
            {
                System.Diagnostics.Debug.WriteLine("PnP driver lookup failed: " + ex.Message);
            }

            return null;
        }

        private string FormatGpuInfo(GpuAdapterInfo adapter, GpuClockInfo clockInfo)
        {
            string name = adapter.Name.Trim();
            bool isNvidiaAdapter = IsNvidiaAdapter(name, adapter.DeviceId);
            bool isAmdAdapter = IsAmdAdapter(name, adapter.DeviceId);
            ulong? memoryBytes = ReadGpuMemory(name, adapter.DeviceId, adapter.MemoryBytes);
            var details = new List<string>
            {
                name + (memoryBytes.HasValue && memoryBytes.Value > 0
                    ? " · " + FormatBytes(memoryBytes.Value)
                    : string.Empty)
            };
            bool showBaseClockLabels = isNvidiaAdapter ||
                (isAmdAdapter && clockInfo != null && clockInfo.IsBaseClock);
            details.Add((showBaseClockLabels
                ? "GPU Base Clock: "
                : "GPU Clock: ") +
                (clockInfo == null
                    ? "Not reported by driver"
                    : clockInfo.GraphicsClock + " MHz"));
            details.Add((showBaseClockLabels
                ? "VRAM Base Speed: "
                : "VRAM Speed: ") +
                (clockInfo == null
                    ? "Not reported by driver"
                    : clockInfo.MemoryClock + " MHz"));

            if (isNvidiaAdapter)
                details.Add("NVIDIA Driver: " + GetNvidiaReleaseVersion(adapter.DriverVersion));
            else if (isAmdAdapter)
                details.Add("AMD Driver: " + GetAmdReleaseVersion(adapter.DriverVersion));
            else if (!string.IsNullOrWhiteSpace(adapter.DriverVersion))
                details.Add("Driver: " + adapter.DriverVersion);

            return string.Join(Environment.NewLine, details);
        }

        private static bool IsRemoteDisplayAdapter(GpuAdapterInfo adapter)
        {
            return adapter != null &&
                (ContainsIgnoreCase(adapter.Name, "Remote Display Adapter") ||
                 ContainsIgnoreCase(adapter.DeviceId, "RdpIdd") ||
                 ContainsIgnoreCase(adapter.DeviceId, "ROOT\\RDP"));
        }

        private static GpuClockInfo ReadGpuClockInfo(string adapterName, string deviceId)
        {
            if (IsNvidiaAdapter(adapterName, deviceId))
                return ReadNvidiaGpuClockInfo(adapterName);
            if (IsAmdAdapter(adapterName, deviceId))
                return ReadAmdGpuClockInfo(adapterName, deviceId);
            return null;
        }

        private static GpuClockInfo ReadNvidiaGpuClockInfo(string adapterName)
        {
            string systemDirectory = Environment.GetFolderPath(Environment.SpecialFolder.System);
            string libraryName = Environment.Is64BitProcess ? "nvapi64.dll" : "nvapi.dll";
            IntPtr library = LoadLibrary(Path.Combine(systemDirectory, libraryName));
            if (library == IntPtr.Zero)
                return null;

            IntPtr gpuHandles = IntPtr.Zero;
            bool initialized = false;
            NvApiUnload unload = null;
            try
            {
                var queryInterface = GetNativeProc<NvApiQueryInterface>(
                    library, "nvapi_QueryInterface");
                if (queryInterface == null)
                    return null;

                var initialize = GetNvApiProc<NvApiInitialize>(
                    queryInterface, NvApiInitializeId);
                unload = GetNvApiProc<NvApiUnload>(queryInterface, NvApiUnloadId);
                var enumerateGpus = GetNvApiProc<NvApiEnumPhysicalGpus>(
                    queryInterface, NvApiEnumPhysicalGpusId);
                var getFullName = GetNvApiProc<NvApiGetFullName>(
                    queryInterface, NvApiGetFullNameId);
                var getClockFrequencies = GetNvApiProc<NvApiGetAllClockFrequencies>(
                    queryInterface, NvApiGetAllClockFrequenciesId);
                if (initialize == null || enumerateGpus == null ||
                    getFullName == null || getClockFrequencies == null ||
                    initialize() != 0)
                    return null;
                initialized = true;

                gpuHandles = Marshal.AllocHGlobal(
                    IntPtr.Size * NvApiMaxPhysicalGpus);
                for (int i = 0; i < NvApiMaxPhysicalGpus; i++)
                    Marshal.WriteIntPtr(gpuHandles, i * IntPtr.Size, IntPtr.Zero);

                uint gpuCount;
                if (enumerateGpus(gpuHandles, out gpuCount) != 0 ||
                    gpuCount == 0 || gpuCount > NvApiMaxPhysicalGpus)
                    return null;

                for (int i = 0; i < (int)gpuCount; i++)
                {
                    IntPtr gpu = Marshal.ReadIntPtr(gpuHandles, i * IntPtr.Size);
                    if (gpu == IntPtr.Zero)
                        continue;

                    var gpuName = new StringBuilder(64);
                    if (getFullName(gpu, gpuName) != 0 ||
                        !AdapterNamesMatch(adapterName, gpuName.ToString()))
                        continue;

                    var frequencies = new NvApiClockFrequencies
                    {
                        Version = (NvApiClockFrequenciesVersion << 16) |
                            (uint)Marshal.SizeOf(typeof(NvApiClockFrequencies)),
                        ClockType = NvApiBaseClockType,
                        Domains = new NvApiClockDomain[NvApiMaxPublicClocks]
                    };
                    if (getClockFrequencies(gpu, ref frequencies) != 0)
                        continue;

                    NvApiClockDomain graphics =
                        frequencies.Domains[NvApiGraphicsClockDomain];
                    NvApiClockDomain memory =
                        frequencies.Domains[NvApiMemoryClockDomain];
                    if ((graphics.Flags & 1) != 0 && graphics.FrequencyKHz > 0 &&
                        (memory.Flags & 1) != 0 && memory.FrequencyKHz > 0)
                        return new GpuClockInfo(
                            (int)(graphics.FrequencyKHz / 1000),
                            (int)(memory.FrequencyKHz / 1000),
                            true);
                }
            }
            catch (SEHException ex)
            {
                Debug.WriteLine("NVIDIA base clock query failed: " + ex.Message);
            }
            catch (OutOfMemoryException ex)
            {
                Debug.WriteLine("Could not allocate NVIDIA GPU handles: " + ex.Message);
            }
            finally
            {
                if (gpuHandles != IntPtr.Zero)
                    Marshal.FreeHGlobal(gpuHandles);

                if (initialized && unload != null)
                {
                    try
                    {
                        unload();
                    }
                    catch (SEHException ex)
                    {
                        Debug.WriteLine("Could not unload NVIDIA API: " + ex.Message);
                    }
                }

                FreeLibrary(library);
            }

            return null;
        }

        private static GpuClockInfo ReadAmdGpuClockInfo(string adapterName, string deviceId)
        {
            string systemDirectory = Environment.GetFolderPath(Environment.SpecialFolder.System);
            string libraryName = Environment.Is64BitProcess ? "atiadlxx.dll" : "atiadlxy.dll";
            IntPtr library = LoadLibrary(Path.Combine(systemDirectory, libraryName));
            if (library == IntPtr.Zero)
                return null;

            IntPtr context = IntPtr.Zero;
            IntPtr adapterInfoPointer = IntPtr.Zero;
            bool contextCreated = false;
            try
            {
                var createContext = GetNativeProc<AdlMainControlCreate>(
                    library, "ADL2_Main_Control_Create");
                var destroyContext = GetNativeProc<AdlMainControlDestroy>(
                    library, "ADL2_Main_Control_Destroy");
                var getAdapterCount = GetNativeProc<AdlAdapterCountGet>(
                    library, "ADL2_Adapter_NumberOfAdapters_Get");
                var getAdapterInfo = GetNativeProc<AdlAdapterInfoGet>(
                    library, "ADL2_Adapter_AdapterInfo_Get");
                var getAdapterActive = GetNativeProc<AdlAdapterActiveGet>(
                    library, "ADL2_Adapter_Active_Get");
                var getOd8InitSettings = GetNativeProc<AdlOverdrive8InitSettingGet>(
                    library, "ADL2_Overdrive8_Init_Setting_Get");
                var getCapabilities = GetNativeProc<AdlCapabilitiesX2Get>(
                    library, "ADL2_OverdriveN_CapabilitiesX2_Get");
                var getSystemClocks = GetNativeProc<AdlPerformanceLevelsX2Get>(
                    library, "ADL2_OverdriveN_SystemClocksX2_Get");
                var getMemoryClocks = GetNativeProc<AdlPerformanceLevelsX2Get>(
                    library, "ADL2_OverdriveN_MemoryClocksX2_Get");
                if (createContext == null || destroyContext == null ||
                    getAdapterCount == null || getAdapterInfo == null ||
                    getAdapterActive == null)
                {
                    Debug.WriteLine("AMD ADL clock exports are unavailable.");
                    return null;
                }

                if (createContext(AdlMemoryAllocator, 1, out context) != 0 ||
                    context == IntPtr.Zero)
                    return null;
                contextCreated = true;

                int adapterCount;
                if (getAdapterCount(context, out adapterCount) != 0 ||
                    adapterCount <= 0 || adapterCount > 64)
                    return null;

                int adapterInfoSize = Marshal.SizeOf(typeof(AdlAdapterInfo));
                adapterInfoPointer = Marshal.AllocHGlobal(adapterInfoSize * adapterCount);
                for (int i = 0; i < adapterCount; i++)
                    Marshal.WriteInt32(adapterInfoPointer, i * adapterInfoSize, adapterInfoSize);

                if (getAdapterInfo(context, adapterInfoPointer,
                    adapterInfoSize * adapterCount) != 0)
                    return null;

                for (int i = 0; i < adapterCount; i++)
                {
                    IntPtr currentAdapter = IntPtr.Add(adapterInfoPointer, i * adapterInfoSize);
                    var adapter = (AdlAdapterInfo)Marshal.PtrToStructure(
                        currentAdapter, typeof(AdlAdapterInfo));
                    if (!AdlAdapterMatches(adapter, adapterName, deviceId))
                        continue;

                    int isActive;
                    if (getAdapterActive(context, adapter.AdapterIndex, out isActive) != 0 ||
                        isActive == 0)
                        continue;

                    if (getOd8InitSettings != null)
                    {
                        var od8Settings = new AdlOverdrive8InitSetting
                        {
                            Count = AdlOd8SettingCount,
                            Settings = new AdlOd8SingleInitSetting[AdlOd8SettingCount]
                        };
                        if (getOd8InitSettings(
                            context, adapter.AdapterIndex, ref od8Settings) == 0)
                        {
                            int graphicsClock = ReadAdlOd8DefaultClock(
                                od8Settings, AdlOd8GraphicsClockMax);
                            int memoryClock = ReadAdlOd8DefaultClock(
                                od8Settings, AdlOd8MemoryClockMax);
                            if (graphicsClock > 0 && memoryClock > 0)
                            {
                                return new GpuClockInfo(
                                    graphicsClock, memoryClock, true);
                            }
                        }
                    }

                    if (getCapabilities == null || getSystemClocks == null ||
                        getMemoryClocks == null)
                        continue;

                    var capabilities = new AdlOverdriveCapabilitiesX2();
                    if (getCapabilities(context, adapter.AdapterIndex, ref capabilities) == 0 &&
                        capabilities.MaximumPerformanceLevels > 0 &&
                        capabilities.MaximumPerformanceLevels <= 32)
                    {
                        int graphicsClock = ReadAdlDefaultClock(
                            getSystemClocks, context, adapter.AdapterIndex,
                            capabilities.MaximumPerformanceLevels);
                        int memoryClock = ReadAdlDefaultClock(
                            getMemoryClocks, context, adapter.AdapterIndex,
                            capabilities.MaximumPerformanceLevels);
                        if (graphicsClock > 0 && memoryClock > 0)
                        {
                            return new GpuClockInfo(
                                graphicsClock, memoryClock, true);
                        }
                    }
                }
            }
            catch (SEHException ex)
            {
                Debug.WriteLine("AMD ADL clock query failed: " + ex.Message);
            }
            catch (OutOfMemoryException ex)
            {
                Debug.WriteLine("Could not allocate AMD ADL adapter information: " + ex.Message);
            }
            finally
            {
                if (adapterInfoPointer != IntPtr.Zero)
                    Marshal.FreeHGlobal(adapterInfoPointer);

                if (contextCreated)
                {
                    try
                    {
                        var destroyContext = GetNativeProc<AdlMainControlDestroy>(
                            library, "ADL2_Main_Control_Destroy");
                        if (destroyContext != null)
                            destroyContext(context);
                    }
                    catch (SEHException ex)
                    {
                        Debug.WriteLine("Could not close AMD ADL context: " + ex.Message);
                    }
                }

                FreeLibrary(library);
            }

            return null;
        }

        private static int ReadAdlOd8DefaultClock(
            AdlOverdrive8InitSetting settings, int featureId)
        {
            if (settings.Settings == null)
                return 0;

            int count = Math.Min(settings.Count, settings.Settings.Length);
            for (int i = 0; i < count; i++)
            {
                if (settings.Settings[i].FeatureId == featureId &&
                    settings.Settings[i].DefaultValue > 0)
                    return settings.Settings[i].DefaultValue;
            }

            return 0;
        }

        private static int ReadAdlDefaultClock(
            AdlPerformanceLevelsX2Get getClocks, IntPtr context,
            int adapterIndex, int numberOfLevels)
        {
            const int headerSize = 3 * sizeof(int);
            const int levelSize = 4 * sizeof(int);
            const int adlControlTypeDefault = 1;
            if (numberOfLevels <= 0 || numberOfLevels > 32)
                return 0;

            int bufferSize = headerSize + numberOfLevels * levelSize;
            IntPtr levels = Marshal.AllocHGlobal(bufferSize);
            try
            {
                for (int offset = 0; offset < bufferSize; offset += sizeof(int))
                    Marshal.WriteInt32(levels, offset, 0);

                Marshal.WriteInt32(levels, 0, bufferSize);
                Marshal.WriteInt32(levels, sizeof(int), adlControlTypeDefault);
                Marshal.WriteInt32(levels, 2 * sizeof(int), numberOfLevels);
                if (getClocks(context, adapterIndex, levels) != 0)
                    return 0;

                int returnedLevels = Marshal.ReadInt32(levels, 2 * sizeof(int));
                if (returnedLevels <= 0 || returnedLevels > numberOfLevels)
                    return 0;

                for (int i = returnedLevels - 1; i >= 0; i--)
                {
                    IntPtr level = IntPtr.Add(levels, headerSize + i * levelSize);
                    int clock = Marshal.ReadInt32(level);
                    int enabled = Marshal.ReadInt32(level, 2 * sizeof(int));
                    if (enabled != 0 && clock > 0)
                        return clock / 100;
                }
            }
            finally
            {
                Marshal.FreeHGlobal(levels);
            }

            return 0;
        }

        private static bool AdlAdapterMatches(
            AdlAdapterInfo adlAdapter, string adapterName, string deviceId)
        {
            string windowsToken = GetVendorDeviceToken(deviceId);
            string adlToken = GetVendorDeviceToken(adlAdapter.Udid);
            if (ContainsIgnoreCase(windowsToken, "VEN_") &&
                ContainsIgnoreCase(adlToken, "VEN_"))
                return string.Equals(windowsToken, adlToken,
                    StringComparison.OrdinalIgnoreCase);

            bool adapterNameMatches =
                AdapterNamesMatch(adapterName, adlAdapter.AdapterName) ||
                AdapterNamesMatch(adapterName, adlAdapter.DisplayName);
            bool pnpMatches = AdapterNamesMatch(deviceId, adlAdapter.PnpString);
            if (adlAdapter.VendorId != 0 && adlAdapter.VendorId != 0x1002 &&
                !adapterNameMatches)
                return false;
            return adapterNameMatches || pnpMatches;
        }

        private static T GetNativeProc<T>(IntPtr library, string name) where T : class
        {
            IntPtr address = GetProcAddress(library, name);
            return GetNativeDelegate<T>(address);
        }

        private static T GetNvApiProc<T>(NvApiQueryInterface queryInterface, uint id)
            where T : class
        {
            return GetNativeDelegate<T>(queryInterface(id));
        }

        private static T GetNativeDelegate<T>(IntPtr address) where T : class
        {
            return address == IntPtr.Zero
                ? null
                : Marshal.GetDelegateForFunctionPointer(address, typeof(T)) as T;
        }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr NvApiQueryInterface(uint id);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int NvApiInitialize();

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int NvApiUnload();

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int NvApiEnumPhysicalGpus(IntPtr gpuHandles, out uint gpuCount);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int NvApiGetFullName(
            IntPtr gpu, [Out, MarshalAs(UnmanagedType.LPStr)] StringBuilder name);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int NvApiGetAllClockFrequencies(
            IntPtr gpu, ref NvApiClockFrequencies frequencies);

        [StructLayout(LayoutKind.Sequential)]
        private struct NvApiClockFrequencies
        {
            public uint Version;
            public uint ClockType;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = NvApiMaxPublicClocks)]
            public NvApiClockDomain[] Domains;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NvApiClockDomain
        {
            public uint Flags;
            public uint FrequencyKHz;
        }

        private static IntPtr AllocateAdlMemory(int size)
        {
            return Marshal.AllocHGlobal(size);
        }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr AdlMemoryAllocCallback(int size);

        private static readonly AdlMemoryAllocCallback AdlMemoryAllocator =
            AllocateAdlMemory;

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int AdlMainControlCreate(
            AdlMemoryAllocCallback allocator, int enumerateConnectedAdapters, out IntPtr context);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int AdlMainControlDestroy(IntPtr context);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int AdlAdapterCountGet(IntPtr context, out int adapterCount);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int AdlAdapterInfoGet(IntPtr context, IntPtr adapterInfo, int inputSize);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int AdlAdapterActiveGet(
            IntPtr context, int adapterIndex, out int isActive);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int AdlCapabilitiesX2Get(
            IntPtr context, int adapterIndex, ref AdlOverdriveCapabilitiesX2 capabilities);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int AdlOverdrive8InitSettingGet(
            IntPtr context, int adapterIndex, ref AdlOverdrive8InitSetting settings);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int AdlPerformanceLevelsX2Get(
            IntPtr context, int adapterIndex, IntPtr performanceLevels);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
        private struct AdlAdapterInfo
        {
            public int Size;
            public int AdapterIndex;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
            public string Udid;
            public int BusNumber;
            public int DeviceNumber;
            public int FunctionNumber;
            public int VendorId;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
            public string AdapterName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
            public string DisplayName;
            public int Present;
            public int Exist;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
            public string DriverPath;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
            public string DriverPathExt;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
            public string PnpString;
            public int OsDisplayIndex;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct AdlOverdriveParameterRange
        {
            public int Mode;
            public int Minimum;
            public int Maximum;
            public int Step;
            public int DefaultClock;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct AdlOverdriveCapabilitiesX2
        {
            public int MaximumPerformanceLevels;
            public int Flags;
            public AdlOverdriveParameterRange EngineClockRange;
            public AdlOverdriveParameterRange MemoryClockRange;
            public AdlOverdriveParameterRange VddcRange;
            public AdlOverdriveParameterRange PowerRange;
            public AdlOverdriveParameterRange PowerTuneTemperatureRange;
            public AdlOverdriveParameterRange FanTemperatureRange;
            public AdlOverdriveParameterRange FanSpeedRange;
            public AdlOverdriveParameterRange MinimumPerformanceClockRange;
            public AdlOverdriveParameterRange ThrottleNotificationRange;
            public AdlOverdriveParameterRange AutoSystemClockRange;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct AdlOd8SingleInitSetting
        {
            public int FeatureId;
            public int Minimum;
            public int Maximum;
            public int DefaultValue;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct AdlOverdrive8InitSetting
        {
            public int Count;
            public int Capabilities;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = AdlOd8SettingCount)]
            public AdlOd8SingleInitSetting[] Settings;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibrary(string fileName);

        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, ExactSpelling = true,
            SetLastError = true)]
        private static extern IntPtr GetProcAddress(IntPtr module, string procedureName);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool FreeLibrary(IntPtr module);

        private static bool IsNvidiaAdapter(string name, string deviceId)
        {
            return ContainsIgnoreCase(deviceId, "VEN_10DE") ||
                ContainsIgnoreCase(name, "NVIDIA");
        }

        private static bool IsAmdAdapter(string name, string deviceId)
        {
            return ContainsIgnoreCase(deviceId, "VEN_1002") ||
                ContainsIgnoreCase(name, "AMD") ||
                ContainsIgnoreCase(name, "Radeon");
        }

        private static bool ContainsIgnoreCase(string value, string token)
        {
            return !string.IsNullOrEmpty(value) &&
                value.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool SameGpuAdapter(GpuAdapterInfo first, GpuAdapterInfo second)
        {
            string firstPciId = GetVendorDeviceToken(first.DeviceId);
            string secondPciId = GetVendorDeviceToken(second.DeviceId);
            if (firstPciId.IndexOf("VEN_", StringComparison.OrdinalIgnoreCase) >= 0 &&
                secondPciId.IndexOf("VEN_", StringComparison.OrdinalIgnoreCase) >= 0)
                return string.Equals(firstPciId, secondPciId, StringComparison.OrdinalIgnoreCase);

            return AdapterNamesMatch(first.Name, second.Name);
        }

        private SystemInfoItem ReadStorageInfo()
        {
            try
            {
                using (var searcher = new ManagementObjectSearcher(
                    "SELECT Model, Size, InterfaceType, PNPDeviceID, MediaType " +
                    "FROM Win32_DiskDrive"))
                using (ManagementObjectCollection results = searcher.Get())
                {
                    var values = new List<string>();
                    ulong totalBytes = 0;
                    foreach (ManagementObject drive in results)
                    using (drive)
                    {
                        if (IsUsbStorageDevice(
                            Convert.ToString(drive["InterfaceType"]),
                            Convert.ToString(drive["PNPDeviceID"]),
                            Convert.ToString(drive["MediaType"]),
                            false))
                            continue;

                        string model = Convert.ToString(drive["Model"]);
                        ulong size;
                        bool hasSize = ulong.TryParse(Convert.ToString(drive["Size"]), out size);
                        string capacity = hasSize
                            ? FormatBytes(size)
                            : "Capacity unavailable";
                        if (hasSize)
                            totalBytes += size;
                        values.Add((string.IsNullOrWhiteSpace(model) ? "Disk drive" : model.Trim()) +
                            " - " + capacity);
                    }

                    string total = values.Count == 0
                        ? "Not available"
                        : "Total " + FormatBytes(totalBytes, 2);
                    return new SystemInfoItem("Storage · " + total,
                        values.Count == 0 ? "Not available" : string.Join(Environment.NewLine, values));
                }
            }
            catch (ManagementException ex)
            {
                return new SystemInfoItem("Storage",
                    "Unable to read hardware information: " + ex.Message);
            }
            catch (UnauthorizedAccessException ex)
            {
                return new SystemInfoItem("Storage",
                    "Unable to read hardware information: " + ex.Message);
            }
        }

        private async void FlashDriveTimer_Tick(object sender, EventArgs e)
        {
            if (isRefreshingFlashDrives || selectedCategory != "PC information")
                return;

            isRefreshingFlashDrives = true;
            forceFlashDriveRefresh = false;
            try
            {
                List<FlashDriveInfo> drives = await Task.Run(() => ReadFlashDriveInfo());
                if (selectedCategory == "PC information")
                {
                    UpdateFlashDriveSection(drives);
                }
            }
            catch (Exception ex) when (IsTransientDeviceException(ex))
            {
                if (selectedCategory == "PC information")
                    StatusText.Text = "Unable to refresh flash drives: " + ex.Message;
            }
            catch (Exception ex)
            {
                if (selectedCategory == "PC information")
                    StatusText.Text = "Unexpected flash-drive refresh error: " + ex.Message;
            }
            finally
            {
                isRefreshingFlashDrives = false;
                if (forceFlashDriveRefresh && selectedCategory == "PC information")
                    ScheduleFlashDriveRefresh();
            }
        }

        private List<FlashDriveInfo> ReadFlashDriveInfo()
        {
            var devices = new List<FlashDriveInfo>();
            using (var searcher = new ManagementObjectSearcher(
                "SELECT Model, Size, InterfaceType, PNPDeviceID, MediaType " +
                "FROM Win32_DiskDrive"))
            using (ManagementObjectCollection disks = searcher.Get())
            {
                foreach (ManagementObject disk in disks)
                using (disk)
                {
                    string interfaceType = Convert.ToString(disk["InterfaceType"]);
                    string deviceId = Convert.ToString(disk["PNPDeviceID"]);
                    string mediaType = Convert.ToString(disk["MediaType"]);
                    if (!IsUsbStorageDevice(interfaceType, deviceId, mediaType, false))
                        continue;

                    ulong size = ToUInt64(disk["Size"]);
                    string model = FirstAvailable(
                        Convert.ToString(disk["Model"]),
                        "USB storage device");
                    devices.Add(new FlashDriveInfo(model, size));
                }
            }

            return devices;
        }

        private void UpdateFlashDriveSection(IList<FlashDriveInfo> drives)
        {
            flashDriveItems.Clear();
            FlashDriveEmptyText.Visibility = drives.Count == 0
                ? Visibility.Visible
                : Visibility.Collapsed;
            FlashDriveSummaryText.Text = string.Empty;
            if (drives.Count == 0)
                return;

            ulong totalBytes = 0;
            foreach (FlashDriveInfo drive in drives)
            {
                totalBytes += drive.Size;
                string capacity = "Capacity: " + (drive.Size == 0
                        ? "Not reported"
                        : FormatBytes(drive.Size));
                flashDriveItems.Add(new SystemInfoItem(
                    drive.Name, capacity));
            }

            FlashDriveSummaryText.Text = drives.Count +
                (drives.Count == 1 ? " physical device · " : " physical devices · ") +
                FormatBytes(totalBytes) + " total";
        }

        private static bool IsTransientDeviceException(Exception ex)
        {
            return ex is IOException ||
                ex is UnauthorizedAccessException ||
                ex is ManagementException ||
                ex is System.Runtime.InteropServices.COMException ||
                ex is System.ComponentModel.Win32Exception ||
                ex is InvalidOperationException ||
                ex is System.Security.SecurityException;
        }

        private static bool IsUsbStorageDevice(
            string interfaceType, string deviceId, string mediaType, bool removableMedia)
        {
            return removableMedia ||
                string.Equals(interfaceType, "USB", StringComparison.OrdinalIgnoreCase) ||
                (!string.IsNullOrEmpty(deviceId) &&
                 (deviceId.StartsWith("USBSTOR\\", StringComparison.OrdinalIgnoreCase) ||
                  deviceId.StartsWith("USB\\", StringComparison.OrdinalIgnoreCase))) ||
                (!string.IsNullOrEmpty(mediaType) &&
                 mediaType.IndexOf("Removable Media", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private void StartVolumeChangeWatcher()
        {
            if (volumeChangeWatcher != null)
                return;

            try
            {
                volumeChangeWatcher = new ManagementEventWatcher(
                    new WqlEventQuery(
                        "SELECT * FROM Win32_VolumeChangeEvent WHERE EventType = 2 OR EventType = 3"));
                volumeChangeWatcher.EventArrived += VolumeChangeWatcher_EventArrived;
                volumeChangeWatcher.Start();
            }
            catch (ManagementException ex)
            {
                StatusText.Text = "Device notifications unavailable; periodic refresh remains active.";
                StopVolumeChangeWatcher();
                System.Diagnostics.Debug.WriteLine("Could not start volume change watcher: " + ex.Message);
            }
            catch (UnauthorizedAccessException ex)
            {
                StatusText.Text = "Device notifications unavailable; periodic refresh remains active.";
                StopVolumeChangeWatcher();
                System.Diagnostics.Debug.WriteLine("Could not start volume change watcher: " + ex.Message);
            }
        }

        private void VolumeChangeWatcher_EventArrived(object sender, EventArrivedEventArgs e)
        {
            if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished)
                return;

            ScheduleDeviceChangeDebounce();
        }

        private void MainWindow_SourceInitialized(object sender, EventArgs e)
        {
            windowSource = HwndSource.FromHwnd(new System.Windows.Interop.WindowInteropHelper(this).Handle);
            if (windowSource != null)
            {
                windowSource.AddHook(WindowMessageHook);
                ApplyTitleBarTheme(windowSource.Handle, true);
            }
        }

        internal static void ApplyTitleBarTheme(IntPtr windowHandle, bool useDarkTheme)
        {
            const int dwmwaUseImmersiveDarkMode = 20;
            const int dwmwaUseImmersiveDarkModeBeforeWindows11 = 19;
            int enabled = useDarkTheme ? 1 : 0;
            int result = DwmSetWindowAttribute(
                windowHandle, dwmwaUseImmersiveDarkMode, ref enabled, sizeof(int));
            if (result < 0)
                DwmSetWindowAttribute(
                    windowHandle, dwmwaUseImmersiveDarkModeBeforeWindows11,
                    ref enabled, sizeof(int));
        }

        [DllImport("dwmapi.dll", PreserveSig = true)]
        private static extern int DwmSetWindowAttribute(
            IntPtr hwnd, int attribute, ref int value, int valueSize);

        private IntPtr WindowMessageHook(
            IntPtr hwnd,
            int message,
            IntPtr wParam,
            IntPtr lParam,
            ref bool handled)
        {
            const int wmDeviceChange = 0x0219;
            const int deviceNodesChanged = 0x0007;
            const int deviceArrival = 0x8000;
            const int deviceRemoveComplete = 0x8004;

            if (message == wmDeviceChange &&
                (wParam.ToInt32() == deviceNodesChanged ||
                 wParam.ToInt32() == deviceArrival ||
                 wParam.ToInt32() == deviceRemoveComplete))
                ScheduleDeviceChangeDebounce();

            return IntPtr.Zero;
        }

        private void ScheduleDeviceChangeDebounce()
        {
            try
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (selectedCategory != "PC information")
                        return;

                    forceFlashDriveRefresh = true;
                    deviceChangeDebounceTimer.Stop();
                    deviceChangeDebounceTimer.Start();
                }));
            }
            catch (InvalidOperationException ex)
            {
                System.Diagnostics.Debug.WriteLine("Could not schedule device refresh: " + ex.Message);
            }
        }

        private void ScheduleFlashDriveRefresh()
        {
            if (pendingDeviceRefresh != null &&
                pendingDeviceRefresh.Status == DispatcherOperationStatus.Pending)
                return;

            pendingDeviceRefresh = Dispatcher.BeginInvoke(new Action(() =>
            {
                pendingDeviceRefresh = null;
                FlashDriveTimer_Tick(this, EventArgs.Empty);
            }));
        }

        private void DeviceChangeDebounceTimer_Tick(object sender, EventArgs e)
        {
            deviceChangeDebounceTimer.Stop();
            FlashDriveTimer_Tick(this, EventArgs.Empty);
        }

        private void StopVolumeChangeWatcher()
        {
            if (volumeChangeWatcher == null)
                return;

            volumeChangeWatcher.EventArrived -= VolumeChangeWatcher_EventArrived;
            try
            {
                volumeChangeWatcher.Stop();
            }
            catch (ManagementException ex)
            {
                System.Diagnostics.Debug.WriteLine("Could not stop volume change watcher: " + ex.Message);
            }
            finally
            {
                volumeChangeWatcher.Dispose();
                volumeChangeWatcher = null;
            }
        }

        private void MainWindow_Closing(object sender, CancelEventArgs e)
        {
            if (isTweakRunning)
            {
                e.Cancel = true;
                MessageBox.Show(this,
                    "A tweak is still running. Wait for it to finish before closing Programs Hub.",
                    "Tweak operation in progress",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            flashDriveTimer.Stop();
            deviceChangeDebounceTimer.Stop();
            tweakLogTimer.Stop();
            if (windowSource != null)
            {
                windowSource.RemoveHook(WindowMessageHook);
                windowSource = null;
            }
            if (pendingDeviceRefresh != null &&
                pendingDeviceRefresh.Status == DispatcherOperationStatus.Pending)
                pendingDeviceRefresh.Abort();
            StopVolumeChangeWatcher();
        }

        private ulong? ReadGpuMemory(string adapterName, string deviceId, ulong wmiMemoryBytes)
        {
            try
            {
                using (RegistryKey displayClass = Registry.LocalMachine.OpenSubKey(
                    @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"))
                {
                    if (displayClass != null)
                    {
                        ulong? memory = ReadGpuMemoryFromRegistryTree(
                            displayClass, adapterName, deviceId);
                        if (memory.HasValue)
                            return memory;
                    }
                }

                using (RegistryKey videoKey = Registry.LocalMachine.OpenSubKey(
                    @"SYSTEM\CurrentControlSet\Control\Video"))
                {
                    if (videoKey != null)
                    {
                        ulong? memory = ReadGpuMemoryFromRegistryTree(
                            videoKey, adapterName, deviceId);
                        if (memory.HasValue)
                            return memory;
                    }
                }
            }
            catch (UnauthorizedAccessException)
            {
                System.Diagnostics.Debug.WriteLine("GPU registry information is not accessible.");
            }
            catch (System.Security.SecurityException)
            {
                System.Diagnostics.Debug.WriteLine("GPU registry information is not accessible.");
            }
            catch (IOException ex)
            {
                System.Diagnostics.Debug.WriteLine("Could not read GPU registry information: " + ex.Message);
            }

            ulong? dxgiMemory = ReadDxgiGpuMemory(adapterName, deviceId);
            if (dxgiMemory.HasValue && dxgiMemory.Value > 0)
                return dxgiMemory;

            return wmiMemoryBytes == 0 ? (ulong?)null : wmiMemoryBytes;
        }

        private ulong? ReadGpuMemoryFromRegistryTree(
            RegistryKey root, string adapterName, string deviceId)
        {
            foreach (string adapterKeyName in root.GetSubKeyNames())
            using (RegistryKey adapterKey = root.OpenSubKey(adapterKeyName))
            {
                if (adapterKey == null)
                    continue;

                object memory = adapterKey.GetValue("HardwareInformation.qwMemorySize");
                if (memory == null)
                    memory = adapterKey.GetValue("HardwareInformation.MemorySize");
                ulong bytes = ReadRegistryMemoryValue(memory);
                if (bytes > 0 && RegistryAdapterMatches(adapterKey, adapterName, deviceId))
                    return bytes;

                foreach (string instanceName in adapterKey.GetSubKeyNames())
                using (RegistryKey instance = adapterKey.OpenSubKey(instanceName))
                {
                    if (instance == null)
                        continue;

                    memory = instance.GetValue("HardwareInformation.qwMemorySize");
                    if (memory == null)
                        memory = instance.GetValue("HardwareInformation.MemorySize");
                    bytes = ReadRegistryMemoryValue(memory);
                    if (bytes > 0 && RegistryAdapterMatches(instance, adapterName, deviceId))
                        return bytes;
                }
            }

            return null;
        }

        private static ulong ReadRegistryMemory(RegistryKey key)
        {
            object memory = key.GetValue("HardwareInformation.qwMemorySize") ??
                key.GetValue("HardwareInformation.MemorySize");
            return ReadRegistryMemoryValue(memory);
        }

        private static ulong ReadRegistryMemoryValue(object memory)
        {
            byte[] binary = memory as byte[];
            if (binary != null)
            {
                if (binary.Length >= sizeof(ulong))
                    return BitConverter.ToUInt64(binary, 0);
                if (binary.Length >= sizeof(uint))
                    return BitConverter.ToUInt32(binary, 0);
            }

            return ToUInt64(memory);
        }

        private static bool RegistryAdapterMatches(RegistryKey key, string adapterName, string deviceId)
        {
            string registryName = FirstAvailable(
                Convert.ToString(key.GetValue("HardwareInformation.AdapterString")),
                Convert.ToString(key.GetValue("DriverDesc")),
                Convert.ToString(key.GetValue("DriverDescription")));
            if (!string.Equals(registryName, "Not available", StringComparison.Ordinal) &&
                AdapterNamesMatch(adapterName, registryName))
                return true;

            string matchingDeviceId = Convert.ToString(key.GetValue("MatchingDeviceId"));
            if (!string.IsNullOrWhiteSpace(matchingDeviceId) &&
                !string.IsNullOrWhiteSpace(deviceId))
                return deviceId.IndexOf(matchingDeviceId, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    matchingDeviceId.IndexOf(GetVendorDeviceToken(deviceId),
                        StringComparison.OrdinalIgnoreCase) >= 0;

            return false;
        }

        private static bool AdapterNamesMatch(string first, string second)
        {
            if (string.IsNullOrWhiteSpace(first) || string.IsNullOrWhiteSpace(second))
                return false;
            return string.Equals(first.Trim(), second.Trim(), StringComparison.OrdinalIgnoreCase) ||
                first.IndexOf(second, StringComparison.OrdinalIgnoreCase) >= 0 ||
                second.IndexOf(first, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static string GetVendorDeviceToken(string deviceId)
        {
            if (string.IsNullOrWhiteSpace(deviceId))
                return string.Empty;
            Match match = Regex.Match(deviceId, @"VEN_[0-9A-F]{4}&DEV_[0-9A-F]{4}",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            return match.Success ? match.Value : deviceId;
        }

        private static ulong? ReadDxgiGpuMemory(string adapterName, string deviceId)
        {
            IDXGIFactory factory = null;
            try
            {
                Guid factoryId = typeof(IDXGIFactory).GUID;
                if (CreateDXGIFactory(ref factoryId, out factory) < 0 || factory == null)
                    return null;

                uint vendorId;
                uint deviceNumber;
                bool hasDeviceId = TryGetPciId(deviceId, out vendorId, out deviceNumber);
                for (uint index = 0; ; index++)
                {
                    IDXGIAdapter adapter;
                    int result = factory.EnumAdapters(index, out adapter);
                    if (result < 0)
                        break;
                    if (adapter == null)
                        continue;

                    try
                    {
                        DxgiAdapterDescription description;
                        if (adapter.GetDesc(out description) < 0)
                            continue;

                        bool matches = hasDeviceId
                            ? description.VendorId == vendorId && description.DeviceId == deviceNumber
                            : AdapterNamesMatch(adapterName, description.Description);
                        if (matches)
                            return description.DedicatedVideoMemory.ToUInt64();
                    }
                    finally
                    {
                        if (Marshal.IsComObject(adapter))
                            Marshal.ReleaseComObject(adapter);
                    }
                }
            }
            catch (COMException ex)
            {
                System.Diagnostics.Debug.WriteLine("DXGI could not read GPU memory: " + ex.Message);
            }
            finally
            {
                if (factory != null && Marshal.IsComObject(factory))
                    Marshal.ReleaseComObject(factory);
            }

            return null;
        }

        private static bool TryGetPciId(string deviceId, out uint vendorId, out uint deviceNumber)
        {
            vendorId = 0;
            deviceNumber = 0;
            if (string.IsNullOrWhiteSpace(deviceId))
                return false;

            Match vendor = Regex.Match(deviceId, @"VEN_([0-9A-F]{4})",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            Match device = Regex.Match(deviceId, @"DEV_([0-9A-F]{4})",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            return vendor.Success && device.Success &&
                uint.TryParse(vendor.Groups[1].Value, NumberStyles.HexNumber,
                    CultureInfo.InvariantCulture, out vendorId) &&
                uint.TryParse(device.Groups[1].Value, NumberStyles.HexNumber,
                    CultureInfo.InvariantCulture, out deviceNumber);
        }

        [DllImport("dxgi.dll", PreserveSig = true)]
        private static extern int CreateDXGIFactory(
            ref Guid interfaceId,
            [MarshalAs(UnmanagedType.Interface)] out IDXGIFactory factory);

        [ComImport]
        [Guid("7B7166EC-21C7-44AE-B21A-C9AE321AE369")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IDXGIFactory
        {
            [PreserveSig]
            int SetPrivateData(ref Guid name, uint dataSize, IntPtr data);
            [PreserveSig]
            int SetPrivateDataInterface(ref Guid name, IntPtr unknown);
            [PreserveSig]
            int GetPrivateData(ref Guid name, ref uint dataSize, IntPtr data);
            [PreserveSig]
            int GetParent(ref Guid interfaceId, out IntPtr parent);
            [PreserveSig]
            int EnumAdapters(uint index, [MarshalAs(UnmanagedType.Interface)] out IDXGIAdapter adapter);
            [PreserveSig]
            int MakeWindowAssociation(IntPtr windowHandle, uint flags);
            [PreserveSig]
            int GetWindowAssociation(out IntPtr windowHandle);
            [PreserveSig]
            int CreateSwapChain(IntPtr device, IntPtr description, out IntPtr swapChain);
            [PreserveSig]
            int CreateSoftwareAdapter(IntPtr module, out IntPtr adapter);
        }

        [ComImport]
        [Guid("2411E7E1-12AC-4CCF-BD14-9798E8534DC0")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IDXGIAdapter
        {
            [PreserveSig]
            int SetPrivateData(ref Guid name, uint dataSize, IntPtr data);
            [PreserveSig]
            int SetPrivateDataInterface(ref Guid name, IntPtr unknown);
            [PreserveSig]
            int GetPrivateData(ref Guid name, ref uint dataSize, IntPtr data);
            [PreserveSig]
            int GetParent(ref Guid interfaceId, out IntPtr parent);
            [PreserveSig]
            int EnumOutputs(uint index, out IntPtr output);
            [PreserveSig]
            int GetDesc(out DxgiAdapterDescription description);
            [PreserveSig]
            int CheckInterfaceSupport(ref Guid interfaceId, out long userModeDriverVersion);
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DxgiAdapterDescription
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string Description;
            public uint VendorId;
            public uint DeviceId;
            public uint SubsystemId;
            public uint Revision;
            public UIntPtr DedicatedVideoMemory;
            public UIntPtr DedicatedSystemMemory;
            public UIntPtr SharedSystemMemory;
            public long AdapterLuid;
            public uint Flags;
        }

        private string GetAmdReleaseVersion(string windowsDriverVersion)
        {
            string installedRelease = ReadAmdInstalledRelease();
            if (!string.IsNullOrWhiteSpace(installedRelease))
                return installedRelease;
            return string.IsNullOrWhiteSpace(windowsDriverVersion)
                ? "Not available"
                : windowsDriverVersion + " (Windows driver)";
        }

        private string ReadAmdInstalledRelease()
        {
            RegistryView[] registryViews = Environment.Is64BitOperatingSystem
                ? new[] { RegistryView.Registry64, RegistryView.Registry32 }
                : new[] { RegistryView.Registry32 };
            foreach (RegistryView view in registryViews)
            {
                try
                {
                    using (RegistryKey baseKey = RegistryKey.OpenBaseKey(
                        RegistryHive.LocalMachine, view))
                    using (RegistryKey controlCenter = baseKey.OpenSubKey(@"SOFTWARE\AMD\CN"))
                    {
                        if (controlCenter != null)
                        {
                            foreach (string valueName in new[]
                            {
                                "RadeonSoftwareVersion", "SoftwareVersion",
                                "Catalyst_Version", "DriverVersion"
                            })
                            {
                                string release = ExtractAmdRelease(
                                    Convert.ToString(controlCenter.GetValue(valueName)));
                                if (!string.IsNullOrWhiteSpace(release))
                                    return release;
                            }
                        }
                    }

                    using (RegistryKey baseKey = RegistryKey.OpenBaseKey(
                        RegistryHive.LocalMachine, view))
                    using (RegistryKey uninstall = baseKey.OpenSubKey(
                        @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"))
                    {
                        if (uninstall == null)
                            continue;

                        foreach (string subKeyName in uninstall.GetSubKeyNames())
                        using (RegistryKey entry = uninstall.OpenSubKey(subKeyName))
                        {
                            if (entry == null)
                                continue;
                            string displayName = Convert.ToString(entry.GetValue("DisplayName"));
                            if (string.IsNullOrWhiteSpace(displayName) ||
                                displayName.IndexOf("AMD", StringComparison.OrdinalIgnoreCase) < 0 ||
                                (displayName.IndexOf("Radeon", StringComparison.OrdinalIgnoreCase) < 0 &&
                                 displayName.IndexOf("Adrenalin", StringComparison.OrdinalIgnoreCase) < 0 &&
                                 displayName.IndexOf("Software", StringComparison.OrdinalIgnoreCase) < 0))
                                continue;

                            string release = ExtractAmdRelease(
                                Convert.ToString(entry.GetValue("DisplayVersion")));
                            if (!string.IsNullOrWhiteSpace(release))
                                return release;
                        }
                    }
                }
                catch (UnauthorizedAccessException ex)
                {
                    System.Diagnostics.Debug.WriteLine("Could not read AMD software version: " + ex.Message);
                }
                catch (System.Security.SecurityException ex)
                {
                    System.Diagnostics.Debug.WriteLine("Could not read AMD software version: " + ex.Message);
                }
            }

            return null;
        }

        private static string ExtractAmdRelease(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return null;
            Match match = Regex.Match(value,
                @"(?<![\d.])(2\d\.\d{1,2}\.\d{1,2})(?:\.\d+)*(?![\d.])",
                RegexOptions.CultureInvariant);
            return match.Success ? match.Groups[1].Value : null;
        }

        private static uint ToUInt32(object value)
        {
            uint result;
            return value != null && uint.TryParse(Convert.ToString(value), out result) ? result : 0;
        }

        private static ulong ToUInt64(object value)
        {
            ulong result;
            return value != null && ulong.TryParse(Convert.ToString(value), out result) ? result : 0;
        }

        private static void AddString(ICollection<string> values, object value)
        {
            string text = Convert.ToString(value);
            if (!string.IsNullOrWhiteSpace(text))
                values.Add(text.Trim());
        }

        private static string FormatCacheSize(ulong kilobytes)
        {
            return kilobytes == 0
                ? "Not available"
                : FormatExactBytes(kilobytes * 1024);
        }

        private static string ReadL1Cache()
        {
            int bufferSize = 0;
            GetLogicalProcessorInformation(IntPtr.Zero, ref bufferSize);
            int error = Marshal.GetLastWin32Error();
            if (bufferSize == 0 || error != 122)
                return "Not available";

            IntPtr buffer = Marshal.AllocHGlobal(bufferSize);
            try
            {
                if (!GetLogicalProcessorInformation(buffer, ref bufferSize))
                    return "Not available";

                int entrySize = Marshal.SizeOf(typeof(LogicalProcessorInformation));
                int entryCount = bufferSize / entrySize;
                ulong totalBytes = 0;
                for (int i = 0; i < entryCount; i++)
                {
                    IntPtr entryPointer = new IntPtr(buffer.ToInt64() + i * entrySize);
                    LogicalProcessorInformation entry =
                        (LogicalProcessorInformation)Marshal.PtrToStructure(
                            entryPointer, typeof(LogicalProcessorInformation));
                    if (entry.Relationship == LogicalProcessorRelationship.RelationCache &&
                        entry.Information.Cache.Level == 1)
                        totalBytes += entry.Information.Cache.Size;
                }

                return totalBytes == 0 ? "Not available" : FormatExactBytes(totalBytes);
            }
            catch (System.ComponentModel.Win32Exception)
            {
                return "Not available";
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        private static string JoinAvailable(string first, string second)
        {
            var values = new[] { first, second }
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Select(value => value.Trim())
                .ToArray();
            return values.Length == 0 ? "Not available" : string.Join(" ", values);
        }

        private static string FirstAvailable(params string[] values)
        {
            string value = values.FirstOrDefault(candidate => !string.IsNullOrWhiteSpace(candidate));
            return value == null ? "Not available" : value.Trim();
        }

        private static string FormatBytes(ulong bytes, int decimalPlaces = 0)
        {
            string[] units = { "B", "KB", "MB", "GB", "TB", "PB" };
            double size = bytes;
            int unitIndex = 0;
            while (size >= 1024 && unitIndex < units.Length - 1)
            {
                size /= 1024;
                unitIndex++;
            }

            string format = decimalPlaces == 0 ? "0" : "0." + new string('0', decimalPlaces);
            return size.ToString(format, CultureInfo.InvariantCulture) + " " + units[unitIndex];
        }

        private static string FormatExactBytes(ulong bytes)
        {
            string[] units = { "B", "KB", "MB", "GB", "TB", "PB" };
            decimal size = bytes;
            int unitIndex = 0;
            while (size >= 1024 && unitIndex < units.Length - 1)
            {
                size /= 1024;
                unitIndex++;
            }

            return size.ToString("0.####################", CultureInfo.InvariantCulture) +
                " " + units[unitIndex];
        }

        private static string GetNvidiaReleaseVersion(string windowsDriverVersion)
        {
            if (string.IsNullOrWhiteSpace(windowsDriverVersion))
                return "Not available";

            string[] parts = windowsDriverVersion.Split('.');
            if (parts.Length < 4 || parts[2].Length < 2 || parts[3].Length != 4)
                return windowsDriverVersion;

            int branch;
            int release;
            if (!int.TryParse(parts[2], out branch) ||
                !int.TryParse(parts[3], out release) ||
                branch < 10 || branch > 19)
                return windowsDriverVersion;

            int major = (branch - 10) * 100 + release / 100;
            int minor = release % 100;
            return major.ToString(CultureInfo.InvariantCulture) + "." +
                minor.ToString("00", CultureInfo.InvariantCulture);
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetLogicalProcessorInformation(
            IntPtr buffer, ref int returnedLength);

        [StructLayout(LayoutKind.Sequential)]
        private struct LogicalProcessorInformation
        {
            public UIntPtr ProcessorMask;
            public LogicalProcessorRelationship Relationship;
            public ProcessorInformationUnion Information;
        }

        [StructLayout(LayoutKind.Explicit, Size = 16)]
        private struct ProcessorInformationUnion
        {
            [FieldOffset(0)]
            public CacheDescriptor Cache;
            [FieldOffset(0)]
            private ulong Reserved0;
            [FieldOffset(8)]
            private ulong Reserved1;
        }

        private enum LogicalProcessorRelationship
        {
            RelationProcessorCore = 0,
            RelationNumaNode = 1,
            RelationCache = 2,
            RelationProcessorPackage = 3
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct CacheDescriptor
        {
            public byte Level;
            public byte Associativity;
            public ushort LineSize;
            public uint Size;
            public int Type;
        }

        private async void ExportSysInfo_Click(object sender, RoutedEventArgs e)
        {
            string exportPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                "SysInfo.txt");

            if (File.Exists(exportPath) &&
                MessageBox.Show(this, "SysInfo.txt already exists on the Desktop. Replace it?",
                    "Replace existing file", MessageBoxButton.YesNo, MessageBoxImage.Question) !=
                MessageBoxResult.Yes)
                return;

            ExportButton.IsEnabled = false;
            StatusText.Text = "Collecting hardware information for export...";
            try
            {
                List<SystemInfoItem> information =
                    await Task.Run(() => ReadComputerInformation());
                var report = new StringBuilder();
                report.AppendLine("PC Information");
                report.AppendLine("Generated: " + DateTime.Now.ToString(
                    "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
                report.AppendLine();

                foreach (SystemInfoItem item in information)
                {
                    report.AppendLine(item.Name);
                    report.AppendLine(new string('-', item.Name.Length));
                    report.AppendLine(item.Value);
                    report.AppendLine();
                }

                File.WriteAllText(exportPath, report.ToString(), Encoding.UTF8);
                StatusText.Text = "Saved PC information to " + exportPath + ".";

                if (MessageBox.Show(this, "SysInfo.txt was saved to your Desktop. Open it now?",
                    "Export complete", MessageBoxButton.YesNo, MessageBoxImage.Information) ==
                    MessageBoxResult.Yes)
                {
                    Process.Start(new ProcessStartInfo(exportPath) { UseShellExecute = true });
                }
            }
            catch (Exception ex) when (ex is IOException ||
                                       ex is UnauthorizedAccessException ||
                                       ex is System.Security.SecurityException ||
                                       ex is InvalidOperationException ||
                                       ex is System.ComponentModel.Win32Exception)
            {
                StatusText.Text = "Could not export PC information.";
                MessageBox.Show(this, "Could not save SysInfo.txt to the Desktop:" +
                    Environment.NewLine + ex.Message,
                    "Export failed", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                ExportButton.IsEnabled = true;
            }
        }

        private void FilterItems()
        {
            visibleItems.Clear();
            string query = SearchBox.Text.Trim();
            foreach (ProgramItemViewModel item in allItems.Where(x =>
                x.Category.Equals(selectedCategory, StringComparison.OrdinalIgnoreCase) &&
                (query.Length == 0 || x.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)))
            {
                visibleItems.Add(item);
                RequestFileSize(item);
            }

            ItemCount.Text = visibleItems.Count + (visibleItems.Count == 1 ? " item" : " items");
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (ProgramsList != null && selectedCategory != "PC information")
                FilterItems();
        }

        private void SearchDrivers_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string motherboard = ReadMotherboardSearchName();
                if (string.IsNullOrWhiteSpace(motherboard))
                {
                    MessageBox.Show(this,
                        "Windows did not report a motherboard product name.",
                        "Motherboard model unavailable",
                        MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                string query = Uri.EscapeDataString(motherboard + " Drivers");
                OpenWithDefaultBrowser("https://www.google.com/search?q=" + query);
            }
            catch (ManagementException ex)
            {
                MessageBox.Show(this, "Could not read the motherboard product from Windows:" +
                    Environment.NewLine + ex.Message,
                    "Motherboard information unavailable",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
            catch (UnauthorizedAccessException ex)
            {
                MessageBox.Show(this, "Could not read the motherboard product from Windows:" +
                    Environment.NewLine + ex.Message,
                    "Motherboard information unavailable",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private static string ReadMotherboardSearchName()
        {
            using (var searcher = new ManagementObjectSearcher(
                "SELECT Manufacturer, Product FROM Win32_BaseBoard"))
            using (ManagementObjectCollection boards = searcher.Get())
            {
                foreach (ManagementObject board in boards)
                using (board)
                {
                    string product = Convert.ToString(board["Product"]);
                    string manufacturer = Convert.ToString(board["Manufacturer"]);
                    if (!string.IsNullOrWhiteSpace(product) &&
                        !string.Equals(product.Trim(), "To be filled by O.E.M.",
                            StringComparison.OrdinalIgnoreCase))
                        return JoinAvailable(manufacturer, product);
                }
            }

            return null;
        }

        private async void DownloadButton_Click(object sender, RoutedEventArgs e)
        {
            if (isClearingDownloads)
                return;

            ProgramItemViewModel item =
                ((Button)sender).Tag as ProgramItemViewModel;
            if (item == null || item.Program == null)
                return;

            if (item.IsDownloading)
                return;

            if (item.IsDownloaded)
            {
                RunDownloadedFile(item);
                return;
            }

            if (item.Program.IsNvidiaDriver)
            {
                string gpuName;
                try
                {
                    StatusText.Text = "Identifying NVIDIA GPU hardware...";
                    gpuName = await FindNvidiaAdapterNameAsync();
                }
                catch (Exception ex) when (
                    ex is HttpRequestException ||
                    ex is IOException ||
                    ex is UnauthorizedAccessException ||
                    ex is InvalidOperationException ||
                    ex is TimeoutException ||
                    ex is OperationCanceledException)
                {
                    MessageBox.Show(this,
                        "Could not identify the NVIDIA GPU from its PCI hardware ID:" +
                        Environment.NewLine + ex.Message,
                        "NVIDIA GPU identification failed",
                        MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                if (string.IsNullOrWhiteSpace(gpuName))
                {
                    MessageBox.Show(this,
                        "Windows did not report an NVIDIA display adapter.",
                        "NVIDIA GPU not detected", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                int operatingSystemId;
                try
                {
                    operatingSystemId = GetNvidiaDriverOperatingSystemId();
                }
                catch (Exception ex) when (ex is InvalidOperationException ||
                                           ex is UnauthorizedAccessException ||
                                           ex is System.Security.SecurityException)
                {
                    MessageBox.Show(this,
                        "Could not determine the Windows version for NVIDIA's driver catalog:" +
                        Environment.NewLine + ex.Message,
                        "Windows version unavailable", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                var picker = new NvidiaDriverPickerWindow(
                    gpuName, operatingSystemId, isDarkTheme)
                {
                    Owner = this
                };
                if (picker.ShowDialog() != true || picker.SelectedDriver == null)
                    return;

                var resolution = new DownloadResolution(
                    picker.SelectedDriver.DownloadUri, null,
                    picker.SelectedDriver.Version, null);
                await DownloadProgramAsync(
                    item, resolution, picker.SelectedDriver.FileName);
                return;
            }

            if (item.Program.IsAmdDriver)
            {
                string gpuName;
                try
                {
                    StatusText.Text = "Identifying AMD GPU hardware...";
                    gpuName = await FindAmdAdapterNameAsync();
                }
                catch (Exception ex) when (
                    ex is HttpRequestException ||
                    ex is IOException ||
                    ex is UnauthorizedAccessException ||
                    ex is InvalidOperationException ||
                    ex is TimeoutException ||
                    ex is OperationCanceledException)
                {
                    MessageBox.Show(this,
                        "Could not identify the AMD GPU from its PCI hardware ID:" +
                        Environment.NewLine + ex.Message,
                        "AMD GPU identification failed",
                        MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                if (string.IsNullOrWhiteSpace(gpuName))
                {
                    MessageBox.Show(this,
                        "Windows did not report an AMD display adapter.",
                        "AMD GPU not detected", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                string operatingSystem;
                try
                {
                    operatingSystem = GetAmdDriverOperatingSystem();
                }
                catch (Exception ex) when (ex is InvalidOperationException ||
                                           ex is UnauthorizedAccessException ||
                                           ex is System.Security.SecurityException)
                {
                    MessageBox.Show(this,
                        "Could not determine the Windows version for AMD's driver catalog:" +
                        Environment.NewLine + ex.Message,
                        "Windows version unavailable", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                var picker = new AmdDriverPickerWindow(
                    gpuName, FindAmdProcessorName(), operatingSystem, isDarkTheme)
                {
                    Owner = this
                };
                if (picker.ShowDialog() != true || picker.SelectedDriver == null)
                    return;

                var resolution = new DownloadResolution(
                    picker.SelectedDriver.DownloadUri, null,
                    picker.SelectedDriver.Version, null);
                await DownloadProgramAsync(
                    item, resolution, picker.SelectedDriver.FileName);
                return;
            }

            if (!item.Program.SupportsLatestDownload &&
                string.IsNullOrWhiteSpace(item.Program.DownloadUrl))
            {
                MessageBox.Show(this,
                    "No download link has been added for " + item.Name + "." +
                    Environment.NewLine + Environment.NewLine +
                    "Add its direct download URL in AppCatalog.cs, then rebuild the app.",
                    "Download link not configured", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            await DownloadProgramAsync(item);
        }

        private Task<string> FindNvidiaAdapterNameAsync()
        {
            return FindDriverAdapterNameAsync(true);
        }

        private Task<string> FindAmdAdapterNameAsync()
        {
            return FindDriverAdapterNameAsync(false);
        }

        private async Task<string> FindDriverAdapterNameAsync(bool isNvidia)
        {
            var adapters = new List<GpuAdapterInfo>();
            try
            {
                using (var searcher = new ManagementObjectSearcher(
                    "SELECT Name, PNPDeviceID FROM Win32_VideoController"))
                using (ManagementObjectCollection results = searcher.Get())
                {
                    foreach (ManagementObject gpu in results)
                    using (gpu)
                    {
                        adapters.Add(new GpuAdapterInfo(
                            Convert.ToString(gpu["Name"]),
                            Convert.ToString(gpu["PNPDeviceID"]),
                            null, 0));
                    }
                }
            }
            catch (ManagementException ex)
            {
                Debug.WriteLine("Could not query display adapters: " + ex.Message);
            }
            catch (UnauthorizedAccessException ex)
            {
                Debug.WriteLine("Could not query display adapters: " + ex.Message);
            }

            adapters.AddRange(ReadDisplayAdaptersFromPnp());
            Func<GpuAdapterInfo, bool> isVendorAdapter = isNvidia
                ? new Func<GpuAdapterInfo, bool>(candidate =>
                    IsNvidiaAdapter(candidate.Name, candidate.DeviceId))
                : candidate => IsAmdAdapter(candidate.Name, candidate.DeviceId);
            GpuAdapterInfo adapter = adapters
                .Where(isVendorAdapter)
                .OrderByDescending(candidate => isNvidia
                    ? ContainsIgnoreCase(candidate.Name, "GeForce")
                    : ContainsIgnoreCase(candidate.Name, "Radeon"))
                .FirstOrDefault();
            if (adapter == null)
                return null;

            if (isNvidia
                ? ContainsIgnoreCase(adapter.Name, "GeForce")
                : ContainsIgnoreCase(adapter.Name, "Radeon"))
                return adapter.Name;

            string resolvedName = await PciHardwareIdService.ResolveGpuNameAsync(
                adapter.DeviceId, CancellationToken.None);
            if (string.IsNullOrWhiteSpace(resolvedName))
                throw new InvalidOperationException(
                    "Windows reports a generic display adapter. Its PCI hardware ID " +
                    adapter.DeviceId + " could not be matched to a GPU model.");

            return resolvedName;
        }

        private string FindAmdProcessorName()
        {
            try
            {
                using (var searcher = new ManagementObjectSearcher(
                    "SELECT Name FROM Win32_Processor"))
                using (ManagementObjectCollection results = searcher.Get())
                {
                    foreach (ManagementObject processor in results)
                    using (processor)
                    {
                        string name = Convert.ToString(processor["Name"]);
                        if (ContainsIgnoreCase(name, "AMD"))
                            return name;
                    }
                }
            }
            catch (ManagementException ex)
            {
                Debug.WriteLine("Could not query AMD processor name: " + ex.Message);
            }
            catch (UnauthorizedAccessException ex)
            {
                Debug.WriteLine("Could not query AMD processor name: " + ex.Message);
            }

            return null;
        }

        private static string GetAmdDriverOperatingSystem()
        {
            if (!Environment.Is64BitOperatingSystem)
                throw new InvalidOperationException(
                    "AMD's current Radeon driver catalog requires 64-bit Windows 10 or 11.");

            using (RegistryKey key = Registry.LocalMachine.OpenSubKey(
                @"SOFTWARE\Microsoft\Windows NT\CurrentVersion", false))
            {
                if (key == null)
                    throw new InvalidOperationException(
                        "The Windows version registry key is unavailable.");

                int build;
                string buildValue = Convert.ToString(
                    key.GetValue("CurrentBuildNumber"), CultureInfo.InvariantCulture);
                if (!int.TryParse(buildValue, out build) || build < 10240)
                    throw new InvalidOperationException(
                        "AMD's current Radeon driver catalog supports Windows 10 and 11 only.");

                return build >= 22000 ? "Windows 11" : "Windows 10";
            }
        }

        private static int GetNvidiaDriverOperatingSystemId()
        {
            if (!Environment.Is64BitOperatingSystem)
                return 56;

            using (RegistryKey key = Registry.LocalMachine.OpenSubKey(
                @"SOFTWARE\Microsoft\Windows NT\CurrentVersion", false))
            {
                if (key == null)
                    throw new InvalidOperationException(
                        "The Windows version registry key is unavailable.");

                int build;
                string buildValue = Convert.ToString(
                    key.GetValue("CurrentBuildNumber"), CultureInfo.InvariantCulture);
                if (!int.TryParse(buildValue, out build) || build < 10240)
                    throw new InvalidOperationException(
                        "The installed Windows version is not a supported Windows 10 or 11 release.");

                return build >= 22000 ? 135 : 57;
            }
        }

        private async void UpdateDownload_Click(object sender, RoutedEventArgs e)
        {
            if (isClearingDownloads)
                return;

            ProgramItemViewModel item =
                ((Button)sender).Tag as ProgramItemViewModel;
            if (item == null || item.Program == null ||
                !item.Program.SupportsLatestDownload ||
                !item.IsDownloaded || item.IsDownloading)
                return;

            await DownloadProgramAsync(item);
        }

        private void CancelDownload_Click(object sender, RoutedEventArgs e)
        {
            ProgramItemViewModel item =
                ((Button)sender).Tag as ProgramItemViewModel;
            if (item == null || !item.CanCancelDownload)
                return;

            item.CancelDownload();
        }

        private void PauseDownload_Click(object sender, RoutedEventArgs e)
        {
            ProgramItemViewModel item =
                ((Button)sender).Tag as ProgramItemViewModel;
            if (item == null || !item.CanCancelDownload)
                return;

            item.ToggleDownloadPause();
            StatusText.Text = item.IsPaused
                ? "Paused download of " + item.Name + "."
                : "Resumed download of " + item.Name + ".";
        }

        private async Task DownloadProgramAsync(
            ProgramItemViewModel item, DownloadResolution selectedResolution = null,
            string selectedFileName = null)
        {
            string destinationFolder = Path.Combine(programsFolder, item.Category);
            string configuredFileName = selectedFileName ?? item.Program.FileName;
            string fileName = Path.GetFileName(configuredFileName);
            if (string.IsNullOrWhiteSpace(fileName) ||
                !string.Equals(fileName, configuredFileName, StringComparison.Ordinal))
            {
                MessageBox.Show(this, "The configured installer file name must not contain a folder path.",
                    "Invalid file name", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            string destination = Path.Combine(destinationFolder, fileName);
            if (File.Exists(destination) &&
                MessageBox.Show(this, fileName + " already exists. Replace it?",
                    "File already exists", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;

            string temporaryFile = destination + ".part";
            activeDownloadCount++;
            ClearDownloadsButton.IsEnabled = false;
            item.BeginDownload();
            item.IsDownloading = true;
            item.Progress = 0;
            string completionStatus = "Downloaded " + item.Name + " to " + item.Category + ".";
            DownloadResolution resolution = null;
            CancellationToken cancellationToken = item.DownloadCancellationToken;
            try
            {
                StatusText.Text = !string.IsNullOrWhiteSpace(
                    item.Program.LatestReleaseRepository) ||
                    !string.IsNullOrWhiteSpace(item.Program.LatestReleaseIndexUrl)
                    ? "Checking the latest version of " + item.Name + "..."
                    : item.Program.SupportsLatestDownload
                        ? "Preparing the latest download for " + item.Name + "..."
                        : "Preparing download for " + item.Name + "...";
                resolution = selectedResolution;
                if (resolution == null)
                    resolution = await ResolveDownloadAsync(
                        item.Program, cancellationToken);
                await item.WaitIfPausedAsync(cancellationToken);

                Directory.CreateDirectory(destinationFolder);
                StatusText.Text = "Downloading " + item.Name +
                    (string.IsNullOrWhiteSpace(resolution.Version)
                        ? "..."
                        : " " + resolution.Version + "...");
                using (HttpResponseMessage response = await GetDownloadResponseAsync(
                    resolution, item.Name, cancellationToken))
                {
                    response.EnsureSuccessStatusCode();
                    if (!string.IsNullOrWhiteSpace(resolution.FallbackNotice))
                        completionStatus += " " + resolution.FallbackNotice;

                    await item.WaitIfPausedAsync(cancellationToken);
                    Uri responseUri = response.RequestMessage == null
                        ? resolution.DownloadUri
                        : response.RequestMessage.RequestUri;
                    string contentType = response.Content.Headers.ContentType == null
                        ? null
                        : response.Content.Headers.ContentType.MediaType;
                    if (item.Program.IsAmdDriver &&
                        string.Equals(contentType, "text/html",
                            StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException(
                            "AMD returned a web page instead of the driver installer. " +
                            "The download was rejected to avoid saving a corrupted file.");

                    bool isPortableArchive = IsZipDownload(fileName, responseUri, response);
                    long? contentLength = response.Content.Headers.ContentLength;
                    item.SetFileSizeBytes(contentLength);
                    using (Stream source = await response.Content.ReadAsStreamAsync())
                    using (FileStream target = new FileStream(
                        temporaryFile, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
                    {
                        byte[] buffer = new byte[81920];
                        long totalRead = 0;
                        int bytesRead;
                        while (true)
                        {
                            await item.WaitIfPausedAsync(cancellationToken);
                            item.StartTransferTiming();
                            bytesRead = await source.ReadAsync(
                                buffer, 0, buffer.Length, cancellationToken);
                            if (bytesRead == 0)
                                break;

                            await item.WaitIfPausedAsync(cancellationToken);
                            await target.WriteAsync(
                                buffer, 0, bytesRead, cancellationToken);
                            totalRead += bytesRead;
                            item.UpdateDownloadProgress(totalRead, contentLength);
                        }
                    }

                    cancellationToken.ThrowIfCancellationRequested();
                    if (item.Program.IsAmdDriver)
                    {
                        long downloadedFileLength = new FileInfo(temporaryFile).Length;
                        if (contentLength.HasValue &&
                            downloadedFileLength != contentLength.Value)
                            throw new InvalidDataException(
                                "The AMD driver download ended before the complete file was received.");
                        if (!HasWindowsExecutableSignature(temporaryFile))
                            throw new InvalidDataException(
                                "AMD's response was not a valid Windows executable installer. " +
                                "The download was rejected to avoid saving a corrupted file.");
                    }

                    item.SetFileSizeBytes(new FileInfo(temporaryFile).Length);
                    item.FinishTransfer();
                    if (File.Exists(destination))
                        File.Replace(temporaryFile, destination, null);
                    else
                        File.Move(temporaryFile, destination);

                    item.IsPortableArchive = isPortableArchive;
                    item.PortableExtractedPath = null;
                    if (isPortableArchive)
                    {
                        string extractedFolder = Path.Combine(
                            destinationFolder, Path.GetFileNameWithoutExtension(fileName));
                        StatusText.Text = "Extracting " + item.Name + " (" +
                            activeDownloadCount + (activeDownloadCount == 1
                                ? " download active)..."
                                : " downloads active)...");
                        await Task.Run(() => ExtractZipArchive(destination, extractedFolder));
                        item.PortableExtractedPath = extractedFolder;
                    }

                    item.LatestVersion = resolution.Version;
                }
                item.Progress = 100;
                item.SetFileName(fileName);
                item.DownloadedPath = destination;
            }
            catch (Exception ex) when (ex is HttpRequestException ||
                                       ex is IOException ||
                                       ex is InvalidDataException ||
                                       ex is UnauthorizedAccessException ||
                                       ex is System.Security.SecurityException ||
                                       ex is InvalidOperationException ||
                                       ex is OperationCanceledException ||
                                       ex is ArgumentException ||
                                       ex is TimeoutException)
            {
                string cleanupNote = string.Empty;
                try
                {
                    if (File.Exists(temporaryFile))
                        File.Delete(temporaryFile);
                }
                catch (Exception cleanupException) when (cleanupException is IOException ||
                                                         cleanupException is UnauthorizedAccessException ||
                                                         cleanupException is System.Security.SecurityException)
                {
                    cleanupNote = Environment.NewLine + "The temporary file could not be removed: " +
                        cleanupException.Message;
                }

                if (ex is OperationCanceledException &&
                    item.IsDownloadCancellationRequested)
                {
                    completionStatus = "Cancelled download of " + item.Name +
                        "; the incomplete file was removed.";
                    if (!string.IsNullOrEmpty(cleanupNote))
                    {
                        completionStatus = "Cancelled download of " + item.Name +
                            ", but the incomplete file could not be removed.";
                        MessageBox.Show(this, cleanupNote.Trim(),
                            "Incomplete download remains", MessageBoxButton.OK,
                            MessageBoxImage.Warning);
                    }
                }
                else
                {
                    completionStatus = "Download or extraction failed for " + item.Name + ".";
                    MessageBox.Show(this, "Could not download or extract " + item.Name + ":" +
                        Environment.NewLine + ex.Message + cleanupNote,
                        "Download or extraction failed", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            finally
            {
                item.EndDownload();
                item.IsDownloading = false;
                activeDownloadCount--;
                ClearDownloadsButton.IsEnabled = activeDownloadCount == 0 &&
                    !isClearingDownloads;
                StatusText.Text = activeDownloadCount == 0
                    ? completionStatus
                    : completionStatus + " " + activeDownloadCount +
                        (activeDownloadCount == 1
                            ? " other download still in progress."
                            : " other downloads still in progress.");
            }
        }

        private static async Task<DownloadResolution> ResolveDownloadAsync(
            ProgramItem program, CancellationToken cancellationToken)
        {
            Uri fallbackUri = CreateHttpsUri(program.DownloadUrl);
            if (!string.IsNullOrWhiteSpace(program.LatestReleaseRepository))
            {
                try
                {
                    return await ResolveGitHubReleaseAsync(
                        program, fallbackUri, cancellationToken);
                }
                catch (Exception ex) when (
                    (ex is HttpRequestException ||
                     ex is IOException ||
                     ex is InvalidOperationException ||
                     ex is ArgumentException ||
                     ex is SerializationException ||
                     ex is System.Xml.XmlException ||
                     ex is OperationCanceledException ||
                     ex is TimeoutException) &&
                    !(ex is OperationCanceledException &&
                      cancellationToken.IsCancellationRequested))
                {
                    if (cancellationToken.IsCancellationRequested)
                        throw;

                    if (fallbackUri == null)
                        throw new InvalidOperationException(
                            "Could not check the latest release for " + program.Name +
                            " and no valid fallback URL is configured.", ex);

                    return new DownloadResolution(
                        fallbackUri, fallbackUri, null,
                        "Latest-version lookup failed: " + ex.Message +
                        ". The configured fallback was used.");
                }
            }

            if (!string.IsNullOrWhiteSpace(program.LatestReleaseIndexUrl))
            {
                try
                {
                    return await ResolveIndexedReleaseAsync(
                        program, fallbackUri, cancellationToken);
                }
                catch (Exception ex) when (
                    (ex is HttpRequestException ||
                     ex is IOException ||
                     ex is InvalidOperationException ||
                     ex is ArgumentException ||
                     ex is OperationCanceledException ||
                     ex is TimeoutException) &&
                    !(ex is OperationCanceledException &&
                      cancellationToken.IsCancellationRequested))
                {
                    if (cancellationToken.IsCancellationRequested)
                        throw;

                    if (fallbackUri == null)
                        throw new InvalidOperationException(
                            "Could not check the latest release for " + program.Name +
                            " and no valid fallback URL is configured.", ex);

                    return new DownloadResolution(
                        fallbackUri, fallbackUri, null,
                        "Latest-version lookup failed: " + ex.Message +
                        ". The configured fallback was used.");
                }
            }

            Uri latestUri = CreateHttpsUri(program.LatestDownloadUrl);
            if (latestUri != null)
            {
                if (fallbackUri == null)
                    fallbackUri = latestUri;

                return new DownloadResolution(latestUri, fallbackUri, null, null);
            }

            if (fallbackUri == null)
                throw new InvalidOperationException(
                    "No valid HTTPS download URL is configured for " + program.Name + ".");

            return new DownloadResolution(fallbackUri, null, null, null);
        }

        private async void RequestFileSize(ProgramItemViewModel item)
        {
            if (item == null || item.Program == null ||
                !item.TryBeginFileSizeLookup())
                return;

            ProgramItem program = item.Program;
            if (program.IsNvidiaDriver || program.IsAmdDriver)
                return;

            if (string.IsNullOrWhiteSpace(program.DownloadUrl) &&
                string.IsNullOrWhiteSpace(program.LatestDownloadUrl) &&
                string.IsNullOrWhiteSpace(program.LatestReleaseRepository) &&
                string.IsNullOrWhiteSpace(program.LatestReleaseIndexUrl))
            {
                item.SetFileSizeUnavailable();
                return;
            }

            bool acquiredLookupSlot = false;
            try
            {
                await FileSizeLookupConcurrency.WaitAsync();
                acquiredLookupSlot = true;

                using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12)))
                {
                    DownloadResolution resolution = await ResolveDownloadAsync(
                        program, timeout.Token);
                    long? size = resolution.FileSizeBytes;
                    if (!size.HasValue || size.Value <= 0)
                        size = await GetRemoteFileSizeAsync(
                            resolution.DownloadUri, timeout.Token);

                    item.SetFileSizeBytes(size);
                }
            }
            catch (Exception ex) when (
                ex is HttpRequestException ||
                ex is IOException ||
                ex is InvalidOperationException ||
                ex is ArgumentException ||
                ex is SerializationException ||
                ex is OperationCanceledException ||
                ex is TimeoutException)
            {
                item.SetFileSizeUnavailable();
            }
            finally
            {
                if (acquiredLookupSlot)
                    FileSizeLookupConcurrency.Release();
            }
        }

        private static async Task<long?> GetRemoteFileSizeAsync(
            Uri fileUri, CancellationToken cancellationToken)
        {
            using (var headRequest = new HttpRequestMessage(HttpMethod.Head, fileUri))
            using (HttpResponseMessage headResponse = await Http.SendAsync(
                headRequest, HttpCompletionOption.ResponseHeadersRead, cancellationToken))
            {
                long? contentLength = headResponse.Content.Headers.ContentLength;
                if (headResponse.IsSuccessStatusCode &&
                    contentLength.HasValue && contentLength.Value > 0)
                    return contentLength;

                if (!headResponse.IsSuccessStatusCode &&
                    headResponse.StatusCode != System.Net.HttpStatusCode.MethodNotAllowed &&
                    headResponse.StatusCode != System.Net.HttpStatusCode.NotImplemented)
                    return null;
            }

            using (var rangeRequest = new HttpRequestMessage(HttpMethod.Get, fileUri))
            {
                rangeRequest.Headers.Range =
                    new System.Net.Http.Headers.RangeHeaderValue(0, 0);
                using (HttpResponseMessage rangeResponse = await Http.SendAsync(
                    rangeRequest, HttpCompletionOption.ResponseHeadersRead, cancellationToken))
                {
                    if (!rangeResponse.IsSuccessStatusCode)
                        return null;

                    if (rangeResponse.StatusCode ==
                        System.Net.HttpStatusCode.PartialContent)
                    {
                        return rangeResponse.Content.Headers.ContentRange == null
                            ? null
                            : rangeResponse.Content.Headers.ContentRange.Length;
                    }

                    long? contentLength = rangeResponse.Content.Headers.ContentLength;
                    return contentLength.HasValue && contentLength.Value > 0
                        ? contentLength
                        : null;
                }
            }
        }

        private static async Task<DownloadResolution> ResolveIndexedReleaseAsync(
            ProgramItem program, Uri fallbackUri, CancellationToken cancellationToken)
        {
            Uri indexUri = CreateHttpsUri(program.LatestReleaseIndexUrl);
            if (indexUri == null)
                throw new InvalidOperationException(
                    "The latest-release index URL for " + program.Name +
                    " must be a valid HTTPS URL.");

            using (HttpResponseMessage response = await Http.GetAsync(
                indexUri, HttpCompletionOption.ResponseContentRead, cancellationToken))
            {
                response.EnsureSuccessStatusCode();
                string index = await response.Content.ReadAsStringAsync();
                cancellationToken.ThrowIfCancellationRequested();

                MatchCollection matches = Regex.Matches(
                    index,
                    program.LatestReleaseAssetPattern,
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
                    TimeSpan.FromSeconds(1));
                foreach (Match match in matches)
                {
                    string assetName = match.Groups["asset"].Value;
                    string version = match.Groups["version"].Value;
                    if (string.IsNullOrWhiteSpace(assetName) ||
                        string.IsNullOrWhiteSpace(version))
                        continue;

                    Uri assetUri = new Uri(indexUri, assetName);
                    bool isTorProjectDistribution =
                        string.Equals(indexUri.Host, "aus1.torproject.org",
                            StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(assetUri.Host, "dist.torproject.org",
                            StringComparison.OrdinalIgnoreCase);
                    if (assetUri.Scheme != Uri.UriSchemeHttps ||
                        (!string.Equals(assetUri.Host, indexUri.Host,
                            StringComparison.OrdinalIgnoreCase) &&
                         !isTorProjectDistribution))
                        throw new InvalidOperationException(
                            "The selected release asset must use the index's HTTPS host.");

                    return new DownloadResolution(
                        assetUri, fallbackUri, version, null);
                }

                throw new InvalidOperationException(
                    "No latest release asset matched the configured installer pattern.");
            }
        }

        private static async Task<DownloadResolution> ResolveGitHubReleaseAsync(
            ProgramItem program, Uri fallbackUri, CancellationToken cancellationToken)
        {
            if (!Regex.IsMatch(program.LatestReleaseRepository,
                @"^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$"))
                throw new InvalidOperationException(
                    "The GitHub repository configuration for " + program.Name + " is invalid.");

            Uri apiUri = new Uri(
                "https://api.github.com/repos/" +
                program.LatestReleaseRepository + "/releases/latest");
            using (var request = new HttpRequestMessage(HttpMethod.Get, apiUri))
            {
                request.Headers.UserAgent.ParseAdd("ProgramsHub/1.0");
                request.Headers.Accept.ParseAdd("application/vnd.github+json");
                using (HttpResponseMessage response = await Http.SendAsync(
                    request, HttpCompletionOption.ResponseContentRead, cancellationToken))
                {
                    response.EnsureSuccessStatusCode();
                    var serializer = new DataContractJsonSerializer(
                        typeof(GitHubReleaseResponse));
                    GitHubReleaseResponse release;
                    using (Stream content = await response.Content.ReadAsStreamAsync())
                        release = serializer.ReadObject(content) as GitHubReleaseResponse;
                    if (release == null || release.Assets == null)
                        throw new InvalidOperationException(
                            "GitHub returned an incomplete latest-release response.");

                    string version = release.TagName;
                    if (string.IsNullOrWhiteSpace(version))
                        throw new InvalidOperationException(
                            "GitHub returned a release without a version tag.");

                    foreach (GitHubReleaseAsset asset in release.Assets)
                    {
                        if (asset == null)
                            continue;

                        string assetName = asset.Name;
                        if (string.IsNullOrWhiteSpace(assetName))
                            continue;

                        if (!Regex.IsMatch(assetName, program.LatestReleaseAssetPattern,
                            RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)))
                            continue;

                        Uri assetUri = CreateHttpsUri(asset.BrowserDownloadUrl);
                        if (assetUri == null ||
                            !string.Equals(assetUri.Host, "github.com",
                                StringComparison.OrdinalIgnoreCase))
                            throw new InvalidOperationException(
                                "The selected GitHub release asset did not use a valid HTTPS URL.");

                        return new DownloadResolution(
                            assetUri, fallbackUri, version, null, asset.Size);
                    }

                    throw new InvalidOperationException(
                        "No latest release asset matched the configured Windows installer pattern.");
                }
            }
        }

        private static Uri CreateHttpsUri(string url)
        {
            Uri uri;
            return Uri.TryCreate(url, UriKind.Absolute, out uri) &&
                uri.Scheme == Uri.UriSchemeHttps
                ? uri
                : null;
        }

        private async Task<HttpResponseMessage> GetDownloadResponseAsync(
            DownloadResolution resolution, string programName,
            CancellationToken cancellationToken)
        {
            HttpResponseMessage response = null;
            bool isFallbackResponse = false;
            try
            {
                response = await SendDownloadRequestAsync(
                    resolution.DownloadUri, cancellationToken);
            }
            catch (HttpRequestException ex) when (!cancellationToken.IsCancellationRequested)
            {
                if (!HasDifferentFallback(resolution))
                    throw;

                resolution.FallbackNotice =
                    "The latest-download endpoint failed (" + ex.Message +
                    "); the configured fallback was used.";
                StatusText.Text = "Latest download unavailable for " + programName +
                    "; trying the configured fallback...";
                response = await SendDownloadRequestAsync(
                    resolution.FallbackUri, cancellationToken);
            }
            catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                if (!HasDifferentFallback(resolution))
                    throw;

                resolution.FallbackNotice =
                    "The latest-download endpoint timed out; the configured fallback was used.";
                StatusText.Text = "Latest download timed out for " + programName +
                    "; trying the configured fallback...";
                response = await SendDownloadRequestAsync(
                    resolution.FallbackUri, cancellationToken);
                isFallbackResponse = true;
            }

            if (!response.IsSuccessStatusCode && !isFallbackResponse)
            {
                if (!HasDifferentFallback(resolution))
                    return response;

                string endpointFailure = response.StatusCode.ToString();
                response.Dispose();
                resolution.FallbackNotice =
                    "The latest-download endpoint returned " + endpointFailure +
                    "; the configured fallback was used.";
                StatusText.Text = "Latest download unavailable for " + programName +
                    "; trying the configured fallback...";
                response = await SendDownloadRequestAsync(
                    resolution.FallbackUri, cancellationToken);
                isFallbackResponse = true;
            }

            return response;
        }

        private static async Task<HttpResponseMessage> SendDownloadRequestAsync(
            Uri downloadUri, CancellationToken cancellationToken)
        {
            using (var request = new HttpRequestMessage(HttpMethod.Get, downloadUri))
            {
                if (string.Equals(downloadUri.Host, "drivers.amd.com",
                    StringComparison.OrdinalIgnoreCase))
                    request.Headers.Referrer = new Uri("https://www.amd.com/");

                return await Http.SendAsync(
                    request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            }
        }

        private static bool HasWindowsExecutableSignature(string filePath)
        {
            using (var stream = new FileStream(
                filePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                return stream.Length >= 2 &&
                    stream.ReadByte() == 'M' &&
                    stream.ReadByte() == 'Z';
            }
        }

        private static bool HasDifferentFallback(DownloadResolution resolution)
        {
            return resolution.FallbackUri != null &&
                !string.Equals(resolution.DownloadUri.AbsoluteUri,
                    resolution.FallbackUri.AbsoluteUri, StringComparison.OrdinalIgnoreCase);
        }

        private sealed class DownloadResolution
        {
            public DownloadResolution(
                Uri downloadUri, Uri fallbackUri, string version, string fallbackNotice,
                long? fileSizeBytes = null)
            {
                DownloadUri = downloadUri;
                FallbackUri = fallbackUri;
                Version = version;
                FallbackNotice = fallbackNotice;
                FileSizeBytes = fileSizeBytes;
            }

            public Uri DownloadUri { get; private set; }
            public Uri FallbackUri { get; private set; }
            public string Version { get; private set; }
            public string FallbackNotice { get; set; }
            public long? FileSizeBytes { get; private set; }
        }

        [DataContract]
        private sealed class GitHubReleaseResponse
        {
            [DataMember(Name = "tag_name")]
            public string TagName { get; set; }

            [DataMember(Name = "assets")]
            public List<GitHubReleaseAsset> Assets { get; set; }
        }

        [DataContract]
        private sealed class GitHubReleaseAsset
        {
            [DataMember(Name = "name")]
            public string Name { get; set; }

            [DataMember(Name = "browser_download_url")]
            public string BrowserDownloadUrl { get; set; }

            [DataMember(Name = "size")]
            public long Size { get; set; }
        }

        private async void ClearDownloads_Click(object sender, RoutedEventArgs e)
        {
            if (activeDownloadCount > 0 || isClearingDownloads ||
                allItems.Any(item => item.IsDownloading))
            {
                MessageBox.Show(this,
                    "Wait for active downloads to finish before clearing files.",
                    "Downloads in progress", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            string categoryToClear = selectedCategory;
            List<DownloadCleanupTarget> targets = allItems
                .Where(item => item.Program != null &&
                    item.Category.Equals(categoryToClear, StringComparison.OrdinalIgnoreCase))
                .Select(CreateDownloadCleanupTarget)
                .Where(target => target != null)
                .ToList();
            if (targets.Count == 0)
            {
                StatusText.Text = "There are no catalog downloads in this section.";
                return;
            }

            if (MessageBox.Show(this,
                "Remove catalog downloads and extracted folders from Desktop\\Programs\\" +
                    categoryToClear + "? Other files will be kept.",
                "Clear " + categoryToClear + " downloads",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) !=
                MessageBoxResult.Yes)
                return;

            isClearingDownloads = true;
            ClearDownloadsButton.IsEnabled = false;
            ProgramsList.IsEnabled = false;
            StatusText.Text = "Clearing " + categoryToClear + " downloads...";
            try
            {
                Tuple<int, List<string>> result =
                    await Task.Run(() => ClearConfiguredDownloads(targets, programsFolder));

                foreach (DownloadCleanupTarget target in targets)
                {
                    if (!File.Exists(target.DownloadPath))
                    {
                        target.Item.DownloadedPath = null;
                        target.Item.IsPortableArchive = false;
                        target.Item.PortableExtractedPath = null;
                    }
                }

                if (selectedCategory == categoryToClear)
                    FilterItems();

                if (result.Item2.Count == 0)
                {
                    StatusText.Text = "Cleared " + result.Item1 +
                        (result.Item1 == 1 ? " catalog download." : " catalog downloads.");
                }
                else
                {
                    StatusText.Text = "Cleared " + result.Item1 +
                        " catalog downloads; " + result.Item2.Count + " could not be removed.";
                    MessageBox.Show(this,
                        "Some catalog files could not be removed:" + Environment.NewLine +
                        string.Join(Environment.NewLine, result.Item2.Take(8)),
                        "Some files were not cleared",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
            catch (Exception ex) when (ex is IOException ||
                                       ex is UnauthorizedAccessException ||
                                       ex is System.Security.SecurityException)
            {
                StatusText.Text = "Could not clear catalog downloads.";
                MessageBox.Show(this, "Could not clear catalog downloads:" +
                    Environment.NewLine + ex.Message,
                    "Clear failed", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                isClearingDownloads = false;
                ProgramsList.IsEnabled = true;
                ClearDownloadsButton.IsEnabled = activeDownloadCount == 0 &&
                    !allItems.Any(item => item.IsDownloading) &&
                    allItems.Any(item => item.Category.Equals(
                        selectedCategory, StringComparison.OrdinalIgnoreCase));
            }
        }

        private DownloadCleanupTarget CreateDownloadCleanupTarget(ProgramItemViewModel item)
        {
            string fileName = Path.GetFileName(item.FileName);
            if (string.IsNullOrWhiteSpace(fileName) ||
                !string.Equals(fileName, item.FileName, StringComparison.Ordinal))
                return null;

            string downloadPath = Path.GetFullPath(
                Path.Combine(programsFolder, item.Category, fileName));
            string programsRoot = Path.GetFullPath(programsFolder)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) +
                Path.DirectorySeparatorChar;
            if (!downloadPath.StartsWith(programsRoot, StringComparison.OrdinalIgnoreCase))
                return null;

            string extractedFolder = null;
            if (item.IsPortableArchive && !string.IsNullOrWhiteSpace(item.PortableExtractedPath))
                extractedFolder = Path.GetFullPath(item.PortableExtractedPath);
            else if (HasZipExtension(fileName))
                extractedFolder = Path.Combine(
                    Path.GetDirectoryName(downloadPath), Path.GetFileNameWithoutExtension(fileName));

            if (extractedFolder != null &&
                !extractedFolder.StartsWith(programsRoot, StringComparison.OrdinalIgnoreCase))
                return null;

            return new DownloadCleanupTarget(item, downloadPath, extractedFolder);
        }

        private static Tuple<int, List<string>> ClearConfiguredDownloads(
            IEnumerable<DownloadCleanupTarget> targets, string programsFolder)
        {
            int clearedCount = 0;
            var errors = new List<string>();
            string programsRoot = Path.GetFullPath(programsFolder)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) +
                Path.DirectorySeparatorChar;

            foreach (DownloadCleanupTarget target in targets)
            {
                try
                {
                    if (!target.DownloadPath.StartsWith(
                        programsRoot, StringComparison.OrdinalIgnoreCase) ||
                        (target.ExtractedFolder != null &&
                         !target.ExtractedFolder.StartsWith(
                             programsRoot, StringComparison.OrdinalIgnoreCase)))
                        throw new IOException("The catalog path is outside Desktop\\Programs.");

                    bool removed = false;
                    if (File.Exists(target.DownloadPath))
                    {
                        File.Delete(target.DownloadPath);
                        removed = true;
                    }

                    if (target.ExtractedFolder != null &&
                        Directory.Exists(target.ExtractedFolder))
                    {
                        Directory.Delete(target.ExtractedFolder, true);
                        removed = true;
                    }

                    if (removed)
                        clearedCount++;
                }
                catch (Exception ex) when (ex is IOException ||
                                           ex is UnauthorizedAccessException ||
                                           ex is System.Security.SecurityException)
                {
                    errors.Add(target.Item.Name + ": " + ex.Message);
                }
            }

            return Tuple.Create(clearedCount, errors);
        }

        private static bool IsZipDownload(
            string fileName, Uri downloadUri, HttpResponseMessage response)
        {
            if (HasZipExtension(fileName) || HasZipExtension(downloadUri.AbsolutePath))
                return true;

            if (response.RequestMessage != null &&
                response.RequestMessage.RequestUri != null &&
                HasZipExtension(response.RequestMessage.RequestUri.AbsolutePath))
                return true;

            System.Net.Http.Headers.ContentDispositionHeaderValue disposition =
                response.Content.Headers.ContentDisposition;
            return disposition != null &&
                HasZipExtension((disposition.FileName ?? string.Empty).Trim('"'));
        }

        private static bool HasZipExtension(string fileName)
        {
            return !string.IsNullOrWhiteSpace(fileName) &&
                string.Equals(Path.GetExtension(fileName), ".zip",
                    StringComparison.OrdinalIgnoreCase);
        }

        private static void ExtractZipArchive(string archivePath, string destinationDirectory)
        {
            string root = Path.GetFullPath(destinationDirectory)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) +
                Path.DirectorySeparatorChar;
            Directory.CreateDirectory(root);

            using (FileStream archiveStream = File.OpenRead(archivePath))
            using (var archive = new ZipArchive(archiveStream, ZipArchiveMode.Read))
            {
                foreach (ZipArchiveEntry entry in archive.Entries)
                {
                    if (string.IsNullOrWhiteSpace(entry.FullName))
                        continue;

                    string relativePath = entry.FullName.Replace(
                        '/', Path.DirectorySeparatorChar);
                    if (relativePath.IndexOf('\0') >= 0 ||
                        relativePath.IndexOf(':') >= 0)
                        throw new InvalidDataException(
                            "The ZIP archive contains an invalid file path.");
                    if (Path.IsPathRooted(relativePath))
                        throw new InvalidDataException(
                            "The ZIP archive contains an absolute file path.");

                    string fullPath = Path.GetFullPath(Path.Combine(root, relativePath));
                    if (!fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException(
                            "The ZIP archive contains a path outside its extraction folder.");

                    if (entry.FullName.EndsWith("/", StringComparison.Ordinal) ||
                        entry.FullName.EndsWith("\\", StringComparison.Ordinal))
                    {
                        Directory.CreateDirectory(fullPath);
                        continue;
                    }

                    string parentDirectory = Path.GetDirectoryName(fullPath);
                    if (string.IsNullOrEmpty(parentDirectory))
                        throw new InvalidDataException(
                            "The ZIP archive contains an invalid file path.");
                    Directory.CreateDirectory(parentDirectory);
                    using (Stream source = entry.Open())
                    using (var target = new FileStream(
                        fullPath, FileMode.Create, FileAccess.Write, FileShare.None))
                        source.CopyTo(target);
                }
            }
        }

        private async void RunDownloadedFile(ProgramItemViewModel item)
        {
            try
            {
                if (!File.Exists(item.DownloadedPath))
                {
                    item.IsDownloaded = false;
                    MessageBox.Show(this, "The downloaded file could not be found:" +
                        Environment.NewLine + item.DownloadedPath,
                        "File not found", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                if (item.IsPortableArchive &&
                    !HasPortableExecutables(item.PortableExtractedPath))
                {
                    item.IsDownloading = true;
                    ClearDownloadsButton.IsEnabled = false;
                    StatusText.Text = "Extracting " + item.Name + "...";
                    await Task.Run(() => ExtractZipArchive(
                        item.DownloadedPath, item.PortableExtractedPath));
                    item.IsDownloading = false;
                    StatusText.Text = "Extracted " + item.Name + ".";
                }

                string executablePath;
                if (item.IsPortableArchive)
                {
                    executablePath = ChoosePortableExecutable(item.PortableExtractedPath);
                }
                else
                {
                    string expectedPath = Path.GetFullPath(Path.Combine(
                        programsFolder, item.Category, item.FileName));
                    executablePath = Path.GetFullPath(item.DownloadedPath);
                    if (!string.Equals(executablePath, expectedPath,
                        StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException(
                            "The downloaded file path does not match the selected catalog item.");
                }

                if (string.IsNullOrWhiteSpace(executablePath))
                    return;

                executablePath = Path.GetFullPath(executablePath);
                Process.Start(new ProcessStartInfo
                {
                    FileName = executablePath,
                    WorkingDirectory = Path.GetDirectoryName(executablePath),
                    UseShellExecute = true
                });
                StatusText.Text = "Started " + item.Name + ".";
            }
            catch (Exception ex) when (ex is IOException ||
                                       ex is UnauthorizedAccessException ||
                                       ex is System.Security.SecurityException ||
                                       ex is InvalidOperationException ||
                                       ex is ArgumentException ||
                                       ex is NotSupportedException ||
                                       ex is System.ComponentModel.Win32Exception)
            {
                MessageBox.Show(this, "Could not run " + item.Name + ":" +
                    Environment.NewLine + ex.Message,
                    "Unable to run file", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                item.IsDownloading = false;
                ClearDownloadsButton.IsEnabled = activeDownloadCount == 0 &&
                    !isClearingDownloads;
            }
        }

        private static bool HasPortableExecutables(string extractedFolder)
        {
            return !string.IsNullOrWhiteSpace(extractedFolder) &&
                Directory.Exists(extractedFolder) &&
                Directory.GetFiles(extractedFolder, "*.exe", SearchOption.AllDirectories).Length > 0;
        }

        private string ChoosePortableExecutable(string extractedFolder)
        {
            if (string.IsNullOrWhiteSpace(extractedFolder) ||
                !Directory.Exists(extractedFolder))
            {
                MessageBox.Show(this,
                    "The extracted application folder could not be found.",
                    "Files not found", MessageBoxButton.OK, MessageBoxImage.Warning);
                return null;
            }

            string[] executableFiles = Directory.GetFiles(
                extractedFolder, "*.exe", SearchOption.AllDirectories);
            if (executableFiles.Length == 0)
            {
                MessageBox.Show(this,
                    "No executable files were found in the extracted archive.",
                    "No applications found", MessageBoxButton.OK, MessageBoxImage.Information);
                return null;
            }

            var dialog = new OpenFileDialog
            {
                Title = "Choose an application to run",
                Filter = "Applications (*.exe)|*.exe",
                InitialDirectory = extractedFolder,
                CheckFileExists = true,
                Multiselect = false,
                RestoreDirectory = true
            };
            if (dialog.ShowDialog(this) != true)
                return null;

            string selectedPath = Path.GetFullPath(dialog.FileName);
            string extractionRoot = Path.GetFullPath(extractedFolder)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) +
                Path.DirectorySeparatorChar;
            if (!selectedPath.StartsWith(extractionRoot, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(Path.GetExtension(selectedPath), ".exe",
                    StringComparison.OrdinalIgnoreCase))
            {
                MessageBox.Show(this,
                    "Choose an executable from the extracted application folder.",
                    "Invalid application", MessageBoxButton.OK, MessageBoxImage.Warning);
                return null;
            }

            return selectedPath;
        }

        private void OpenFolder_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Directory.CreateDirectory(programsFolder);
                Process.Start(new ProcessStartInfo(programsFolder) { UseShellExecute = true });
            }
            catch (Exception ex) when (ex is IOException ||
                                       ex is UnauthorizedAccessException ||
                                       ex is System.Security.SecurityException ||
                                       ex is InvalidOperationException ||
                                       ex is System.ComponentModel.Win32Exception)
            {
                MessageBox.Show(this, "Could not open the Programs folder:" +
                    Environment.NewLine + ex.Message,
                    "Unable to open folder", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void OpenWithDefaultBrowser(string address)
        {
            try
            {
                Process.Start(new ProcessStartInfo(address) { UseShellExecute = true });
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception ||
                                       ex is InvalidOperationException ||
                                       ex is System.Security.SecurityException ||
                                       ex is UriFormatException)
            {
                MessageBox.Show(this, "Could not open the default browser:" +
                    Environment.NewLine + ex.Message,
                    "Unable to open browser", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private sealed class OfficeVersionConfiguration
        {
            public OfficeVersionConfiguration(string name, string resourceName)
            {
                Name = name;
                ResourceName = resourceName;
            }

            public string Name { get; private set; }
            public string ResourceName { get; private set; }
        }

        private sealed class ActivationZipOption
        {
            public ActivationZipOption(string name, string downloadUrl)
            {
                Name = name;
                DownloadUrl = downloadUrl;
            }

            public string Name { get; private set; }
            public string DownloadUrl { get; private set; }
        }
    }

    public sealed class SystemInfoItem
    {
        public SystemInfoItem(string name, string value)
        {
            Name = name;
            Value = value;
        }

        public string Name { get; private set; }
        public string Value { get; private set; }
    }

    public sealed class FlashDriveInfo
    {
        public FlashDriveInfo(string name, ulong size)
        {
            Name = name;
            Size = size;
        }

        public string Name { get; private set; }
        public ulong Size { get; private set; }
    }

    public sealed class DownloadCleanupTarget
    {
        public DownloadCleanupTarget(
            ProgramItemViewModel item, string downloadPath, string extractedFolder)
        {
            Item = item;
            DownloadPath = downloadPath;
            ExtractedFolder = extractedFolder;
        }

        public ProgramItemViewModel Item { get; private set; }
        public string DownloadPath { get; private set; }
        public string ExtractedFolder { get; private set; }
    }

    public sealed class GpuAdapterInfo
    {
        public GpuAdapterInfo(string name, string deviceId, string driverVersion, ulong memoryBytes)
        {
            Name = name;
            DeviceId = deviceId;
            DriverVersion = driverVersion;
            MemoryBytes = memoryBytes;
        }

        public string Name { get; private set; }
        public string DeviceId { get; private set; }
        public string DriverVersion { get; private set; }
        public ulong MemoryBytes { get; private set; }
    }

    public sealed class GpuClockInfo
    {
        public GpuClockInfo(int graphicsClock, int memoryClock, bool isBaseClock = false)
        {
            GraphicsClock = graphicsClock;
            MemoryClock = memoryClock;
            IsBaseClock = isBaseClock;
        }

        public int GraphicsClock { get; private set; }
        public int MemoryClock { get; private set; }
        public bool IsBaseClock { get; private set; }
    }

    public sealed class ProgramItemViewModel : INotifyPropertyChanged
    {
        private double progress;
        private bool isDownloading;
        private bool isDownloaded;
        private bool canCancelDownload;
        private bool isPaused;
        private bool isTransferStarted;
        private string downloadedPath;
        private string latestVersion;
        private bool isPortableArchive;
        private string portableExtractedPath;
        private long downloadedBytes;
        private long? downloadContentLength;
        private string fileSizeText = "Checking size...";
        private bool fileSizeLookupStarted;
        private CancellationTokenSource downloadCancellation;
        private readonly SemaphoreSlim downloadPauseGate = new SemaphoreSlim(1, 1);
        private Stopwatch transferStopwatch = new Stopwatch();

        public ProgramItemViewModel(ProgramItem program)
        {
            Program = program;
            Name = program.Name;
            Category = program.Category;
            FileName = program.FileName;
            string iconFileName = program.IconFileName;
            if (!string.IsNullOrWhiteSpace(iconFileName))
                IconUri = FindIconUri(iconFileName);
        }

        public ProgramItemViewModel(string name, string details)
        {
            Name = name;
            Category = details;
            FileName = string.Empty;
            IsInformation = true;
        }

        public ProgramItem Program { get; private set; }
        public string Name { get; private set; }
        public string Category { get; private set; }
        public string FileName { get; private set; }
        public string CardInfoText
        {
            get { return IsDownloading ? EstimatedTimeText : fileSizeText; }
        }
        public Visibility CardInfoVisibility
        {
            get
            {
                return Program == null || Program.IsNvidiaDriver || Program.IsAmdDriver
                    ? Visibility.Collapsed
                    : Visibility.Visible;
            }
        }
        public bool TryBeginFileSizeLookup()
        {
            if (fileSizeLookupStarted)
                return false;

            fileSizeLookupStarted = true;
            return true;
        }
        public void SetFileSizeBytes(long? bytes)
        {
            fileSizeText = bytes.HasValue && bytes.Value > 0
                ? FormatFileSize(bytes.Value)
                : "Size unavailable";
            OnPropertyChanged("CardInfoText");
        }
        public void SetFileSizeUnavailable(string status = "Size unavailable")
        {
            fileSizeText = status;
            OnPropertyChanged("CardInfoText");
        }
        public void SetFileName(string value)
        {
            if (string.Equals(FileName, value, StringComparison.Ordinal))
                return;

            FileName = value;
            OnPropertyChanged("FileName");
            OnPropertyChanged("DownloadDetails");
        }

        public string DownloadDetails
        {
            get
            {
                return string.IsNullOrWhiteSpace(latestVersion)
                    ? FileName
                    : FileName + " (" + latestVersion + ")";
            }
        }
        public string LatestVersion
        {
            get { return latestVersion; }
            set
            {
                latestVersion = value;
                OnPropertyChanged("LatestVersion");
                OnPropertyChanged("DownloadDetails");
            }
        }
        public Uri IconUri { get; private set; }
        public bool HasIcon { get { return IconUri != null; } }
        public bool IsInformation { get; private set; }
        public bool IsPortableArchive
        {
            get { return isPortableArchive; }
            set { isPortableArchive = value; }
        }
        public string PortableExtractedPath
        {
            get { return portableExtractedPath; }
            set { portableExtractedPath = value; }
        }
        public string Initial { get { return Name.Length == 0 ? "?" : Name.Substring(0, 1).ToUpperInvariant(); } }
        public string ButtonText
        {
            get
            {
                return IsDownloading
                    ? CanCancelDownload ? "Downloading..." : "Finishing..."
                    : IsDownloaded ? "Run" : "Download";
            }
        }
        public Visibility ProgressVisibility { get { return IsDownloading ? Visibility.Visible : Visibility.Collapsed; } }
        public Visibility ActionVisibility
        {
            get
            {
                return !IsDownloading || !CanCancelDownload
                    ? Visibility.Visible
                    : Visibility.Collapsed;
            }
        }
        public bool ActionEnabled { get { return !IsDownloading; } }
        public Visibility DownloadControlsVisibility
        {
            get
            {
                return IsDownloading && CanCancelDownload
                    ? Visibility.Visible
                    : Visibility.Collapsed;
            }
        }
        public string EstimatedTimeText
        {
            get
            {
                if (!IsDownloading)
                    return string.Empty;
                if (isPaused)
                    return "Paused";
                if (!canCancelDownload)
                    return "Finishing...";
                if (!isTransferStarted)
                    return "Preparing...";
                if (!downloadContentLength.HasValue)
                    return "ETA unavailable";

                double elapsedSeconds = transferStopwatch.Elapsed.TotalSeconds;
                if (elapsedSeconds < 0.5 || downloadedBytes <= 0)
                    return "ETA calculating...";

                double bytesPerSecond = downloadedBytes / elapsedSeconds;
                if (bytesPerSecond <= 0)
                    return "ETA calculating...";

                double remainingSeconds =
                    (downloadContentLength.Value - downloadedBytes) / bytesPerSecond;
                if (remainingSeconds > 3153600000)
                    return "ETA > 100 years";

                TimeSpan remaining = TimeSpan.FromSeconds(Math.Max(0, remainingSeconds));
                if (remaining.TotalDays >= 1)
                    return string.Format(CultureInfo.InvariantCulture,
                        "ETA {0}d {1}h", (int)remaining.TotalDays, remaining.Hours);
                if (remaining.TotalHours >= 1)
                    return string.Format(CultureInfo.InvariantCulture,
                        "ETA {0}h {1}m", (int)remaining.TotalHours, remaining.Minutes);
                if (remaining.TotalMinutes >= 1)
                    return string.Format(CultureInfo.InvariantCulture,
                        "ETA {0}m {1}s", remaining.Minutes, remaining.Seconds);
                return string.Format(CultureInfo.InvariantCulture,
                    "ETA {0}s", remaining.Seconds);
            }
        }
        public string PauseButtonText { get { return isPaused ? "Resume" : "Pause"; } }
        public bool CanCancelDownload { get { return canCancelDownload; } }
        public bool IsPaused { get { return isPaused; } }
        public CancellationToken DownloadCancellationToken
        {
            get
            {
                return downloadCancellation == null
                    ? CancellationToken.None
                    : downloadCancellation.Token;
            }
        }
        public bool IsDownloadCancellationRequested
        {
            get
            {
                return downloadCancellation != null &&
                    downloadCancellation.IsCancellationRequested;
            }
        }
        public Visibility UpdateVisibility
        {
            get
            {
                return Program != null && Program.SupportsLatestDownload &&
                    IsDownloaded && !IsDownloading
                    ? Visibility.Visible
                    : Visibility.Collapsed;
            }
        }
        public string DownloadedPath
        {
            get { return downloadedPath; }
            set
            {
                downloadedPath = value;
                IsDownloaded = !string.IsNullOrWhiteSpace(value);
            }
        }

        public bool IsDownloaded
        {
            get { return isDownloaded; }
            set
            {
                isDownloaded = value;
                OnPropertyChanged("IsDownloaded");
                OnPropertyChanged("ButtonText");
                OnPropertyChanged("UpdateVisibility");
            }
        }

        public double Progress
        {
            get { return progress; }
            set
            {
                progress = value;
                OnPropertyChanged("Progress");
            }
        }

        public bool IsDownloading
        {
            get { return isDownloading; }
            set
            {
                isDownloading = value;
                OnPropertyChanged("IsDownloading");
                OnPropertyChanged("ButtonText");
                OnPropertyChanged("ProgressVisibility");
                OnPropertyChanged("UpdateVisibility");
                OnPropertyChanged("ActionVisibility");
                OnPropertyChanged("ActionEnabled");
                OnPropertyChanged("DownloadControlsVisibility");
                OnPropertyChanged("CardInfoVisibility");
                OnPropertyChanged("CardInfoText");
                OnPropertyChanged("EstimatedTimeText");
            }
        }

        public void BeginDownload()
        {
            downloadCancellation = new CancellationTokenSource();
            transferStopwatch = new Stopwatch();
            downloadedBytes = 0;
            downloadContentLength = null;
            isTransferStarted = false;
            isPaused = false;
            canCancelDownload = true;
            NotifyDownloadControlsChanged();
        }

        public void CancelDownload()
        {
            if (canCancelDownload && downloadCancellation != null)
                downloadCancellation.Cancel();
        }

        public void ToggleDownloadPause()
        {
            if (!canCancelDownload || !IsDownloading)
                return;

            if (isPaused)
            {
                isPaused = false;
                downloadPauseGate.Release();
                if (isTransferStarted)
                    transferStopwatch.Start();
            }
            else
            {
                isPaused = true;
                transferStopwatch.Stop();
                downloadPauseGate.Wait(0);
            }

            NotifyDownloadControlsChanged();
        }

        public async Task WaitIfPausedAsync(CancellationToken cancellationToken)
        {
            await downloadPauseGate.WaitAsync(cancellationToken);
            downloadPauseGate.Release();
        }

        public void StartTransferTiming()
        {
            isTransferStarted = true;
            if (!isPaused && !transferStopwatch.IsRunning)
                transferStopwatch.Start();
            OnPropertyChanged("EstimatedTimeText");
            OnPropertyChanged("CardInfoText");
        }

        public void UpdateDownloadProgress(long bytesRead, long? contentLength)
        {
            downloadedBytes = bytesRead;
            downloadContentLength = contentLength.HasValue &&
                contentLength.Value > 0
                ? contentLength
                : null;
            if (downloadContentLength.HasValue)
                Progress = Math.Min(100,
                    downloadedBytes * 100.0 / downloadContentLength.Value);
            OnPropertyChanged("EstimatedTimeText");
            OnPropertyChanged("CardInfoText");
        }

        public void FinishTransfer()
        {
            canCancelDownload = false;
            transferStopwatch.Stop();
            NotifyDownloadControlsChanged();
        }

        public void EndDownload()
        {
            if (isPaused)
            {
                isPaused = false;
                downloadPauseGate.Release();
            }

            canCancelDownload = false;
            transferStopwatch.Stop();
            if (downloadCancellation != null)
            {
                downloadCancellation.Dispose();
                downloadCancellation = null;
            }
            NotifyDownloadControlsChanged();
        }

        private void NotifyDownloadControlsChanged()
        {
            OnPropertyChanged("CanCancelDownload");
            OnPropertyChanged("IsPaused");
            OnPropertyChanged("PauseButtonText");
            OnPropertyChanged("ActionVisibility");
            OnPropertyChanged("ActionEnabled");
            OnPropertyChanged("DownloadControlsVisibility");
            OnPropertyChanged("EstimatedTimeText");
            OnPropertyChanged("CardInfoText");
        }

        private static string FormatFileSize(long bytes)
        {
            string[] units = { "B", "KB", "MB", "GB", "TB" };
            double size = bytes;
            int unitIndex = 0;
            while (size >= 1024 && unitIndex < units.Length - 1)
            {
                size /= 1024;
                unitIndex++;
            }

            return size.ToString(unitIndex == 0 ? "0" : "0.#",
                CultureInfo.InvariantCulture) + " " + units[unitIndex];
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private static Uri FindIconUri(string iconFileName)
        {
            if (string.IsNullOrWhiteSpace(iconFileName))
                return null;

            string normalizedPath = iconFileName.Replace('\\', '/');
            string[] pathSegments = normalizedPath.Split('/');
            if (Path.IsPathRooted(normalizedPath) ||
                normalizedPath.IndexOf(':') >= 0 ||
                pathSegments.Any(segment =>
                    string.IsNullOrWhiteSpace(segment) ||
                    segment == "." || segment == ".."))
                return null;

            string extension = Path.GetExtension(normalizedPath);
            if (!string.Equals(extension, ".png", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(extension, ".ico", StringComparison.OrdinalIgnoreCase))
                return null;

            string escapedPath = string.Join("/",
                pathSegments.Select(Uri.EscapeDataString));
            Uri iconUri = new Uri(
                "pack://application:,,,/assets/icons/" +
                escapedPath,
                UriKind.Absolute);
            System.Windows.Resources.StreamResourceInfo resource;
            try
            {
                resource = Application.GetResourceStream(iconUri);
            }
            catch (IOException)
            {
                return null;
            }
            if (resource == null)
                return null;

            resource.Stream.Dispose();
            return iconUri;
        }

        private void OnPropertyChanged(string propertyName)
        {
            PropertyChangedEventHandler handler = PropertyChanged;
            if (handler != null)
                handler(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
