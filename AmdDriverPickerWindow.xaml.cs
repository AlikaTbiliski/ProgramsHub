using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace ProgramsHub
{
    public partial class AmdDriverPickerWindow : Window
    {
        private readonly string gpuName;
        private readonly string processorName;
        private readonly string operatingSystem;
        private readonly CancellationTokenSource loadCancellation =
            new CancellationTokenSource();
        private bool isLoading;

        public AmdDriverPickerWindow(
            string gpuName, string processorName, string operatingSystem,
            bool useDarkTheme)
        {
            InitializeComponent();
            this.gpuName = gpuName;
            this.processorName = processorName;
            this.operatingSystem = operatingSystem;
            ApplyTheme(useDarkTheme);
            GpuNameText.Text = "Detected GPU: " + gpuName +
                "  -  compatible drivers for " + operatingSystem;
            SourceInitialized += Window_SourceInitialized;
        }

        public AmdDriverRelease SelectedDriver { get; private set; }

        private void Window_SourceInitialized(object sender, EventArgs e)
        {
            IntPtr windowHandle = new WindowInteropHelper(this).Handle;
            MainWindow.ApplyTitleBarTheme(windowHandle, true);
        }

        private void ApplyTheme(bool useDarkTheme)
        {
            foreach (string brushName in new[]
            {
                "WindowBrush", "BodyTextBrush", "PrimaryTextBrush",
                "SubtleTextBrush", "SurfaceBrush", "BorderBrush",
                "IconAccentTextBrush", "SoftAccentBrush",
                "SoftAccentTextBrush"
            })
            {
                string resourceName = useDarkTheme
                    ? "Dark" + brushName
                    : brushName;
                Resources[brushName] =
                    Application.Current.Resources[resourceName];
            }
        }

        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            await LoadDriverVersionsAsync();
        }

        private async void RetryButton_Click(object sender, RoutedEventArgs e)
        {
            await LoadDriverVersionsAsync();
        }

        private async Task LoadDriverVersionsAsync()
        {
            if (isLoading || loadCancellation.IsCancellationRequested)
                return;

            isLoading = true;
            RetryButton.IsEnabled = false;
            ConfirmButton.IsEnabled = false;
            DriverList.ItemsSource = null;
            SetLoadingIndicator(true);
            StatusText.Text = "Loading compatible AMD driver versions...";
            try
            {
                IList<AmdDriverRelease> releases =
                    await AmdDriverService.GetCompatibleReleasesAsync(
                        gpuName, processorName, operatingSystem,
                        loadCancellation.Token);
                if (loadCancellation.IsCancellationRequested)
                    return;

                DriverList.ItemsSource = releases;
                DriverList.SelectedIndex = 0;
                StatusText.Text = releases.Count.ToString() +
                    " compatible AMD driver versions loaded. Select a version to download.";
            }
            catch (OperationCanceledException) when (
                loadCancellation.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex) when (
                ex is HttpRequestException ||
                ex is IOException ||
                ex is InvalidOperationException ||
                ex is ArgumentException ||
                ex is TimeoutException ||
                (ex is OperationCanceledException &&
                 !loadCancellation.IsCancellationRequested))
            {
                StatusText.Text = "Could not load AMD driver versions: " + ex.Message;
            }
            finally
            {
                isLoading = false;
                SetLoadingIndicator(false);
                if (!loadCancellation.IsCancellationRequested)
                {
                    RetryButton.IsEnabled = true;
                    ConfirmButton.IsEnabled =
                        DriverList.SelectedItem is AmdDriverRelease;
                }
            }
        }

        private void SetLoadingIndicator(bool isVisible)
        {
            LoadingIndicator.Visibility = isVisible
                ? Visibility.Visible
                : Visibility.Collapsed;
            if (isVisible)
            {
                var animation = new DoubleAnimation(
                    0, 360, new Duration(TimeSpan.FromSeconds(1.2)))
                {
                    RepeatBehavior = RepeatBehavior.Forever
                };
                SpinnerRotation.BeginAnimation(
                    RotateTransform.AngleProperty, animation);
            }
            else
            {
                SpinnerRotation.BeginAnimation(RotateTransform.AngleProperty, null);
                SpinnerRotation.Angle = 0;
            }
        }

        private void DriverList_SelectionChanged(
            object sender, SelectionChangedEventArgs e)
        {
            ConfirmButton.IsEnabled =
                !isLoading && DriverList.SelectedItem is AmdDriverRelease;
        }

        private void ConfirmButton_Click(object sender, RoutedEventArgs e)
        {
            SelectedDriver = DriverList.SelectedItem as AmdDriverRelease;
            if (SelectedDriver != null)
                DialogResult = true;
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }

        private void Window_Closed(object sender, EventArgs e)
        {
            loadCancellation.Cancel();
            loadCancellation.Dispose();
        }
    }
}
