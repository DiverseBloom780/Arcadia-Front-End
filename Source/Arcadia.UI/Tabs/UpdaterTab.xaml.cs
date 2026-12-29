using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Navigation;
using Arcadia.Core.Services;
using Arcadia.Updater;

namespace Arcadia.UI.Tabs
{
    public partial class UpdaterTab : UserControl
    {
        private readonly GitHubUpdater? _gitHubUpdater;
        private readonly SettingsManager? _settingsManager;
        private readonly UpdateInstallerService? _installerService;
        private UpdateInfo? _availableUpdate;
        private bool _checkingForUpdates;
        private bool _installingUpdate;
        private CancellationTokenSource? _checkCancellation;
        private CancellationTokenSource? _installCancellation;

        public UpdaterTab(GitHubUpdater? gitHubUpdater, SettingsManager? settingsManager, UpdateInstallerService? installerService = null)
        {
            InitializeComponent();
            _gitHubUpdater = gitHubUpdater;
            _settingsManager = settingsManager;
            _installerService = installerService;

            CurrentVersionText.Text = AppVersion.Current;
            StatusText.Text = "Ready.";
            Unloaded += (_, _) =>
            {
                _checkCancellation?.Cancel();
                _installCancellation?.Cancel();
            };
        }

        public UpdaterTab() : this(null, null)
        {
        }

        private async void CheckForUpdates_Click(object sender, RoutedEventArgs e)
        {
            if (_checkingForUpdates || _installingUpdate) return;
            if (_gitHubUpdater == null)
            {
                StatusText.Text = "Updater not initialized.";
                ReleaseInfoText.Text = "The updater is disabled in this mode.";
                return;
            }

            _availableUpdate = null;
            InstallButton.Visibility = Visibility.Collapsed;
            UpdateProgress.Visibility = Visibility.Collapsed;
            var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            _checkCancellation = cancellation;
            _checkingForUpdates = true;
            CheckButton.IsEnabled = false;
            CancelButton.Visibility = Visibility.Visible;
            CancelButton.IsEnabled = true;
            StatusText.Text = "Checking for updates...";
            ReleaseInfoText.Text = string.Empty;
            try
            {
                var checkTask = _gitHubUpdater.CheckForUpdatesAsync(cancellation.Token);
                var timeoutTask = Task.Delay(Timeout.InfiniteTimeSpan, cancellation.Token);
                if (await Task.WhenAny(checkTask, timeoutTask) != checkTask)
                {
                    cancellation.Cancel();
                    _ = checkTask.ContinueWith(task => _ = task.Exception, TaskScheduler.Default);
                    throw new OperationCanceledException(cancellation.Token);
                }
                var result = await checkTask;

                if (result.Status == UpdateCheckStatus.UpdateAvailable && result.Update is { } updateInfo)
                {
                    _availableUpdate = updateInfo;
                    StatusText.Text = $"Update available: {updateInfo.Version}";
                    ReleaseInfoText.Text = updateInfo.HasInstaller
                        ? updateInfo.ReleaseNotes
                        : updateInfo.ReleaseNotes + Environment.NewLine + Environment.NewLine +
                          "This release has no installer asset. Open the release page to download it manually.";
                    InstallButton.Visibility = updateInfo.HasInstaller && _installerService != null
                        ? Visibility.Visible
                        : Visibility.Collapsed;
                    InstallButton.IsEnabled = true;
                }
                else if (result.Status == UpdateCheckStatus.UpToDate)
                {
                    StatusText.Text = "You are running the latest version.";
                    ReleaseInfoText.Text = $"Current version: {CurrentVersionText.Text}";
                }
                else
                {
                    StatusText.Text = "Update check failed.";
                    ReleaseInfoText.Text = result.ErrorMessage ?? "Check your network connection and try again.";
                }
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
                StatusText.Text = "Update check canceled.";
                ReleaseInfoText.Text = string.Empty;
            }
            catch (Exception ex)
            {
                StatusText.Text = "Update check failed.";
                ReleaseInfoText.Text = ex.Message;
            }
            finally
            {
                if (ReferenceEquals(_checkCancellation, cancellation)) _checkCancellation = null;
                cancellation.Dispose();
                _checkingForUpdates = false;
                CheckButton.IsEnabled = true;
                CancelButton.IsEnabled = false;
                CancelButton.Visibility = Visibility.Collapsed;
            }
        }

        private async void InstallUpdate_Click(object sender, RoutedEventArgs e) =>
            await StartUpdateInstallAsync(_availableUpdate, confirm: true);

        /// <summary>
        /// Downloads the release installer, verifies its checksum and starts the silent updater.
        /// Arcadia closes so the installer can replace its program files and start it again.
        /// </summary>
        public async Task StartUpdateInstallAsync(UpdateInfo? updateInfo = null, bool confirm = true)
        {
            if (_installingUpdate || _checkingForUpdates) return;
            updateInfo ??= _availableUpdate;
            if (updateInfo == null)
            {
                StatusText.Text = "Check for updates first.";
                return;
            }
            if (_installerService == null || !updateInfo.HasInstaller)
            {
                StatusText.Text = "No downloadable installer is available for this update.";
                ReleaseInfoText.Text = "Open the GitHub release page to download this update manually.";
                return;
            }
            if (confirm && MessageBox.Show(
                    $"Download Arcadia {updateInfo.Version} and install it now?\n\nArcadia will close and restart during the install. Your library, settings and media are kept.",
                    "Install Update", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;

            _installingUpdate = true;
            CheckButton.IsEnabled = false;
            InstallButton.IsEnabled = false;
            CancelButton.Visibility = Visibility.Visible;
            CancelButton.IsEnabled = true;
            UpdateProgress.Visibility = Visibility.Visible;
            UpdateProgress.Value = 0;
            var cancellation = new CancellationTokenSource();
            _installCancellation = cancellation;
            try
            {
                StatusText.Text = "Downloading update... 0%";
                ReleaseInfoText.Text = $"Arcadia {updateInfo.Version}";
                var progress = new Progress<double>(value =>
                {
                    UpdateProgress.Value = value;
                    StatusText.Text = $"Downloading update... {(int)Math.Round(value * 100)}%";
                });
                var download = await _installerService.DownloadAsync(updateInfo,
                    UpdateInstallerService.GetDefaultDownloadDirectory(), progress, cancellation.Token);
                if (!download.Success)
                {
                    StatusText.Text = "Update failed.";
                    ReleaseInfoText.Text = download.ErrorMessage ?? "The update could not be downloaded.";
                    return;
                }
                StatusText.Text = "Starting installer...";
                ReleaseInfoText.Text = "Arcadia is closing to install the update. It starts again when the install finishes.";
                _installerService.StartInstaller(download.InstallerPath, Environment.ProcessId, relaunch: true);
                Application.Current.Shutdown();
            }
            catch (OperationCanceledException)
            {
                StatusText.Text = "Update canceled.";
                ReleaseInfoText.Text = string.Empty;
            }
            catch (Exception ex)
            {
                StatusText.Text = "Update failed.";
                ReleaseInfoText.Text = ex.Message;
            }
            finally
            {
                if (ReferenceEquals(_installCancellation, cancellation)) _installCancellation = null;
                cancellation.Dispose();
                _installingUpdate = false;
                CheckButton.IsEnabled = true;
                InstallButton.IsEnabled = true;
                CancelButton.IsEnabled = false;
                CancelButton.Visibility = Visibility.Collapsed;
                UpdateProgress.Visibility = Visibility.Collapsed;
            }
        }

        private void CancelCheck_Click(object sender, RoutedEventArgs e)
        {
            _checkCancellation?.Cancel();
            _installCancellation?.Cancel();
        }

        private void Hyperlink_RequestNavigate(object sender, RequestNavigateEventArgs e)
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = e.Uri.AbsoluteUri,
                    UseShellExecute = true
                });
                e.Handled = true;
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error opening link: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}
