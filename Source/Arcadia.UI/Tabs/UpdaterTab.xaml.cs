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
        private bool _checkingForUpdates;
        private CancellationTokenSource? _checkCancellation;

        public UpdaterTab(GitHubUpdater? gitHubUpdater, SettingsManager? settingsManager)
        {
            InitializeComponent();
            _gitHubUpdater = gitHubUpdater;
            _settingsManager = settingsManager;

            var version = _settingsManager?.Settings.General.Version;
            CurrentVersionText.Text = string.IsNullOrWhiteSpace(version) ? "Unknown" : version;
            StatusText.Text = "Ready.";
            Unloaded += (_, _) => _checkCancellation?.Cancel();
        }

        public UpdaterTab() : this(null, null)
        {
        }

        private async void CheckForUpdates_Click(object sender, RoutedEventArgs e)
        {
            if (_checkingForUpdates) return;
            if (_gitHubUpdater == null)
            {
                StatusText.Text = "Updater not initialized.";
                ReleaseInfoText.Text = "The updater is disabled in this mode.";
                return;
            }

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
                    StatusText.Text = $"Update available: {updateInfo.Version}";
                    ReleaseInfoText.Text = updateInfo.ReleaseNotes;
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

        private void CancelCheck_Click(object sender, RoutedEventArgs e) => _checkCancellation?.Cancel();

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
