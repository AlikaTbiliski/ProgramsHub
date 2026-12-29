using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Runtime.Serialization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Xml;

namespace ProgramsHub
{
    public partial class NvidiaDriverPickerWindow : Window
    {
        private readonly string gpuName;
        private readonly int operatingSystemId;
        private readonly CancellationTokenSource loadCancellation =
            new CancellationTokenSource();
        private bool isLoading;
        private bool isStudioDriver;

        public NvidiaDriverPickerWindow(
            string gpuName, int operatingSystemId, bool useDarkTheme)
        {
            InitializeComponent();
            this.gpuName = gpuName;
            this.operatingSystemId = operatingSystemId;
            ApplyTheme(useDarkTheme);
            UpdateSubtitle();
            SourceInitialized += Window_SourceInitialized;
        }

        public NvidiaDriverRelease SelectedDriver { get; private set; }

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

        private async void DriverType_Checked(object sender, RoutedEventArgs e)
        {
            RadioButton selectedButton = sender as RadioButton;
            if (selectedButton == null || !IsLoaded)
                return;

            isStudioDriver = string.Equals(
                Convert.ToString(selectedButton.Tag), "Studio",
                StringComparison.Ordinal);
            UpdateSubtitle();
            await LoadDriverVersionsAsync();
        }

        private void UpdateSubtitle()
        {
            GpuNameText.Text = "Detected GPU: " + gpuName +
                "  -  " + (isStudioDriver ? "Studio" : "Game Ready") +
                " drivers for this Windows installation";
        }

        private async Task LoadDriverVersionsAsync()
        {
            if (isLoading || loadCancellation.IsCancellationRequested)
                return;

            isLoading = true;
            RetryButton.IsEnabled = false;
            DriverTypePanel.IsEnabled = false;
            ConfirmButton.IsEnabled = false;
            DriverList.ItemsSource = null;
            SetLoadingIndicator(true);
            StatusText.Text = "Loading compatible " +
                (isStudioDriver ? "Studio" : "WHQL Game Ready") +
                " versions from NVIDIA...";
            try
            {
                IList<NvidiaDriverRelease> releases =
                    await NvidiaDriverService.GetCompatibleReleasesAsync(
                        gpuName, operatingSystemId, isStudioDriver,
                        loadCancellation.Token);
                if (loadCancellation.IsCancellationRequested)
                    return;

                DriverList.ItemsSource = releases;
                DriverList.SelectedIndex = 0;
                StatusText.Text = releases.Count.ToString() + " compatible " +
                    (isStudioDriver ? "Studio" : "Game Ready") +
                    " drivers loaded. Select a version to download.";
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
                ex is SerializationException ||
                ex is XmlException ||
                ex is TimeoutException ||
                (ex is OperationCanceledException &&
                 !loadCancellation.IsCancellationRequested))
            {
                StatusText.Text = "Could not load NVIDIA driver versions: " + ex.Message;
            }
            finally
            {
                isLoading = false;
                SetLoadingIndicator(false);
                if (!loadCancellation.IsCancellationRequested)
                {
                    RetryButton.IsEnabled = true;
                    DriverTypePanel.IsEnabled = true;
                    ConfirmButton.IsEnabled =
                        DriverList.SelectedItem is NvidiaDriverRelease;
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
                !isLoading && DriverList.SelectedItem is NvidiaDriverRelease;
        }

        private void ConfirmButton_Click(object sender, RoutedEventArgs e)
        {
            SelectedDriver = DriverList.SelectedItem as NvidiaDriverRelease;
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
