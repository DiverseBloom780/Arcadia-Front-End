using System.Windows.Controls;
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Arcadia.Core.Input;
using Arcadia.Core.Services;
using Arcadia.Launchers;
using Arcadia.UI.Rendering;
using Microsoft.Win32;

namespace Arcadia.UI.Tabs
{
    public partial class SettingsTab : UserControl
    {
        private readonly SettingsManager? _settingsManager;
        private readonly Func<IProgress<LibraryScanProgress>?, CancellationToken, Task<LibraryScanResult>>? _scanLibrary;
        private readonly Action? _settingsChanged;
        private readonly Action<string?>? _themePreview;
        private CancellationTokenSource? _scanCancellation;

        public SettingsTab(SettingsManager? settingsManager,
            Func<IProgress<LibraryScanProgress>?, CancellationToken, Task<LibraryScanResult>>? scanLibrary = null,
            Action? settingsChanged = null, Action<string?>? themePreview = null)
        {
            InitializeComponent();
            _settingsManager = settingsManager;
            _scanLibrary = scanLibrary;
            _settingsChanged = settingsChanged;
            _themePreview = themePreview;
            LoadCurrentSettings();
        }

        private void LoadCurrentSettings()
        {
            if (_settingsManager?.Settings == null) return;
            var s = _settingsManager.Settings;

            // General
            FullscreenToggle.IsChecked = s.General.StartFullscreen;
            UpdateToggle.IsChecked = s.General.CheckForUpdatesOnStartup;
            GitHubTokenBox.Password = s.UpdateSettings.GitHubToken;

            // UI
            OrientationCombo.SelectedItem = OrientationCombo.Items.OfType<ComboBoxItem>()
                .FirstOrDefault(item => string.Equals(item.Content?.ToString(), s.UI.WheelOrientation, StringComparison.OrdinalIgnoreCase));
            OrientationCombo.SelectedIndex = Math.Max(0, OrientationCombo.SelectedIndex);
            D3D11Toggle.IsChecked = s.UI.UseExperimentalDirect3D11;
            AdaptiveQualityToggle.IsChecked = s.UI.AdaptiveRenderingQuality;
            RenderingQualityCombo.SelectedItem = RenderingQualityCombo.Items.OfType<ComboBoxItem>()
                .FirstOrDefault(item => string.Equals(item.Content?.ToString(), s.UI.RenderingQuality, StringComparison.OrdinalIgnoreCase));
            TextureBudgetCombo.SelectedItem = TextureBudgetCombo.Items.OfType<ComboBoxItem>()
                .FirstOrDefault(item => string.Equals(item.Content?.ToString(), $"{s.UI.TextureCacheBudgetMb} MB", StringComparison.OrdinalIgnoreCase));
            FrameRateCombo.SelectedItem = FrameRateCombo.Items.OfType<ComboBoxItem>()
                .FirstOrDefault(item => string.Equals(item.Content?.ToString(), $"{s.UI.TargetFrameRate} FPS", StringComparison.OrdinalIgnoreCase));
            AnimationSpeedSlider.Value = s.UI.AnimationSpeed;
            ThemePathBox.Text = s.UI.ThemePath;
            VideoPreviewsToggle.IsChecked = s.UI.VideoPreviewsEnabled;
            VideoDelaySlider.Value = s.UI.VideoPreviewDelayMs;
            VideoVolumeSlider.Value = s.UI.VideoPreviewVolume;
            VideoMutedToggle.IsChecked = s.UI.VideoPreviewMuted;
            AttractModeToggle.IsChecked = s.UI.AttractModeEnabled;
            AttractIdleSlider.Value = s.UI.AttractIdleSeconds;
            AttractIntervalSlider.Value = s.UI.AttractIntervalSeconds;

            // Input
            KeyboardInputToggle.IsChecked = s.Input.KeyboardEnabled;
            GamepadInputToggle.IsChecked = s.Input.GamepadEnabled;
            ControllerIndexCombo.SelectedIndex = Math.Clamp(s.Input.GamepadIndex, 0, 3);
            DeadZoneSlider.Value = s.Input.DeadZone;
            RepeatDelaySlider.Value = s.Input.RepeatDelayMs;
            RepeatRateSlider.Value = s.Input.RepeatRateMs;
            NavigateUpKeyBox.Text = s.Input.NavigateUpKey;
            NavigateDownKeyBox.Text = s.Input.NavigateDownKey;
            NavigateLeftKeyBox.Text = s.Input.NavigateLeftKey;
            NavigateRightKeyBox.Text = s.Input.NavigateRightKey;
            LaunchKeyBox.Text = s.Input.LaunchKey;
            BackKeyBox.Text = s.Input.BackKey;
            SettingsKeyBox.Text = s.Input.SettingsKey;
            SearchKeyBox.Text = s.Input.SearchKey;
            SmartWizardKeyBox.Text = s.Input.SmartWizardKey;
            InputStatusText.Text = s.Input.Bindings.Count == 0
                ? "Default keyboard and XInput bindings are active. Save key names to customise them."
                : "A custom binding list is active. The key fields below do not replace those bindings until the list is cleared.";

            // Library
            AutoScanToggle.IsChecked = s.GameLibrary.AutoScanOnStartup;
            ScanSteamToggle.IsChecked = s.GameLibrary.ScanSteam;
            ScanGogToggle.IsChecked = s.GameLibrary.ScanGOG;
            ScanEpicToggle.IsChecked = s.GameLibrary.ScanEpicGames;
            ScanTeknoParrotToggle.IsChecked = s.GameLibrary.ScanTeknoParrot;

            // Media
            AutoDownloadMediaToggle.IsChecked = s.Media.AutoDownloadMedia;
            DownloadBoxArtToggle.IsChecked = s.Media.DownloadBoxArt;
            DownloadFanArtToggle.IsChecked = s.Media.DownloadFanArt;
            DownloadLogoArtToggle.IsChecked = s.Media.DownloadLogos;
            DownloadCartArtToggle.IsChecked = s.Media.DownloadCartArt;
            DownloadVideoThemeToggle.IsChecked = s.Media.DownloadVideoPreview;
            ScreenScraperDevIdBox.Text = s.Media.ScreenScraperDeveloperId;
            ScreenScraperDevPasswordBox.Password = s.Media.ScreenScraperDeveloperPassword;
            ScreenScraperUserBox.Text = s.Media.ScreenScraperUsername;
            ScreenScraperPasswordBox.Password = s.Media.ScreenScraperPassword;
        }

        private void SettingsCategories_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (SettingsCategories.SelectedItem is ListBoxItem item)
            {
                string category = item.Tag?.ToString() ?? "General";
                // The selected item can fire this event while InitializeComponent is still loading
                // the view, before the named fields declared later in the XAML exist.
                if (CategoryTitle != null) CategoryTitle.Text = item.Content.ToString() + " Settings";
                
                // Toggle Panel Visibility
                if (GeneralSettingsPanel != null) GeneralSettingsPanel.Visibility = System.Windows.Visibility.Collapsed;
                if (UISettingsPanel != null) UISettingsPanel.Visibility = System.Windows.Visibility.Collapsed;
                if (LibrarySettingsPanel != null) LibrarySettingsPanel.Visibility = System.Windows.Visibility.Collapsed;
                if (MediaSettingsPanel != null) MediaSettingsPanel.Visibility = System.Windows.Visibility.Collapsed;
                if (InputSettingsPanel != null) InputSettingsPanel.Visibility = System.Windows.Visibility.Collapsed;
                if (PlaceholderSettingsPanel != null) PlaceholderSettingsPanel.Visibility = System.Windows.Visibility.Collapsed;

                switch (category)
                {
                    case "General" when GeneralSettingsPanel != null:
                        GeneralSettingsPanel.Visibility = System.Windows.Visibility.Visible;
                        break;
                    case "UI" when UISettingsPanel != null:
                        UISettingsPanel.Visibility = System.Windows.Visibility.Visible;
                        break;
                    case "Library" when LibrarySettingsPanel != null:
                        LibrarySettingsPanel.Visibility = System.Windows.Visibility.Visible;
                        break;
                    case "Media" when MediaSettingsPanel != null:
                        MediaSettingsPanel.Visibility = System.Windows.Visibility.Visible;
                        break;
                    case "Input" when InputSettingsPanel != null:
                        InputSettingsPanel.Visibility = System.Windows.Visibility.Visible;
                        break;
                    case "Launchers":
                        ShowPlaceholder("Launcher-specific settings are not available in this build. Use the Game Library settings and Emulator Manager.");
                        break;
                    case "SmartWizard":
                        ShowPlaceholder("Smart Wizard settings are not available in this build. Run diagnostics from the Smart Wizard screen.");
                        break;
                    case "Advanced":
                        ShowPlaceholder("Advanced settings are not available in this build. Logging uses the app-data log folder.");
                        break;
                    default:
                        ShowPlaceholder("No settings are available for this category in this build.");
                        break;
                }
            }
        }

        private void ShowPlaceholder(string message)
        {
            if (PlaceholderSettingsPanel == null) return;
            if (PlaceholderSettingsText != null) PlaceholderSettingsText.Text = message;
            PlaceholderSettingsPanel.Visibility = System.Windows.Visibility.Visible;
        }

        private void BrowseTheme_Click(object sender, System.Windows.RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog { Filter = "Arcadia theme (*.json)|*.json", Title = "Choose a theme" };
            if (dialog.ShowDialog() != true) return;
            var result = new ThemeDefinitionStore().Load(dialog.FileName);
            if (!result.Succeeded)
            {
                ThemeStatusText.Text = "Theme rejected: " + result.Error;
                return;
            }
            ThemePathBox.Text = dialog.FileName;
            ThemeStatusText.Text = "Theme loaded for preview. Select PREVIEW to inspect it, then SAVE CHANGES to keep it.";
            _themePreview?.Invoke(dialog.FileName);
        }

        private void PreviewTheme_Click(object sender, System.Windows.RoutedEventArgs e)
        {
            string path = ThemePathBox.Text.Trim();
            if (path.Length == 0)
            {
                _themePreview?.Invoke(null);
                ThemeStatusText.Text = "No theme file selected. The saved theme is active.";
                return;
            }
            var result = new ThemeDefinitionStore().Load(path);
            if (!result.Succeeded)
            {
                ThemeStatusText.Text = "Theme rejected: " + result.Error;
                return;
            }
            _themePreview?.Invoke(path);
            ThemeStatusText.Text = "Preview applied. Select SAVE CHANGES to keep it, or REVERT to return to the saved theme.";
        }

        private void RevertTheme_Click(object sender, System.Windows.RoutedEventArgs e)
        {
            ThemePathBox.Text = _settingsManager?.Settings.UI.ThemePath ?? string.Empty;
            _themePreview?.Invoke(null);
            ThemeStatusText.Text = "Preview reverted to the saved theme.";
        }

        private async void ScanLibrary_Click(object sender, System.Windows.RoutedEventArgs e)
        {
            if (_scanCancellation != null)
            {
                _scanCancellation.Cancel();
                ScanStatusText.Text = "Canceling scan…";
                return;
            }
            if (_scanLibrary == null)
            {
                ScanStatusText.Text = "Library scanning is unavailable.";
                return;
            }

            _scanCancellation = new CancellationTokenSource();
            ScanButton.Content = "CANCEL SCAN";
            ScanButton.IsEnabled = true;
            try
            {
                var progress = new Progress<LibraryScanProgress>(value =>
                    ScanStatusText.Text = $"Scanning {value.Source} ({value.CompletedSources}/{value.TotalSources}) · {value.GamesAdded} added");
                var result = await _scanLibrary(progress, _scanCancellation.Token);
                string status = result.IsCanceled ? "Scan canceled." :
                    $"Scan complete · {result.GamesAdded} added · {result.DuplicatesSkipped} duplicates skipped · {result.Errors.Count} errors.";
                ScanStatusText.Text = result.Errors.Count == 0 ? status : status + Environment.NewLine +
                    string.Join(Environment.NewLine, result.Errors.Select(error => $"{error.Source}: {error.Message}"));
            }
            catch (InvalidOperationException ex)
            {
                ScanStatusText.Text = ex.Message;
            }
            catch (Exception ex)
            {
                ScanStatusText.Text = $"Scan failed: {ex.Message}";
            }
            finally
            {
                _scanCancellation.Dispose();
                _scanCancellation = null;
                ScanButton.Content = "SCAN FOR NEW GAMES NOW";
            }
        }

        private void SaveButton_Click(object sender, System.Windows.RoutedEventArgs e)
        {
            if (_settingsManager == null) return;

            // General
            _settingsManager.Settings.General.StartFullscreen = FullscreenToggle.IsChecked ?? true;
            _settingsManager.Settings.General.CheckForUpdatesOnStartup = UpdateToggle.IsChecked ?? true;
            _settingsManager.Settings.UpdateSettings.CheckForUpdatesOnStartup = UpdateToggle.IsChecked ?? true;
            _settingsManager.Settings.UpdateSettings.GitHubToken = GitHubTokenBox.Password.Trim();

            // UI
            _settingsManager.Settings.UI.WheelOrientation = (OrientationCombo.SelectedItem as ComboBoxItem)?.Content.ToString() ?? "Vertical";
            _settingsManager.Settings.UI.UseExperimentalDirect3D11 = D3D11Toggle.IsChecked ?? false;
            _settingsManager.Settings.UI.AdaptiveRenderingQuality = AdaptiveQualityToggle.IsChecked ?? true;
            _settingsManager.Settings.UI.RenderingQuality = (RenderingQualityCombo.SelectedItem as ComboBoxItem)?.Content.ToString() ?? "Balanced";
            _settingsManager.Settings.UI.TextureCacheBudgetMb = ParseComboNumber(TextureBudgetCombo.SelectedItem as ComboBoxItem, 256);
            _settingsManager.Settings.UI.TargetFrameRate = ParseComboNumber(FrameRateCombo.SelectedItem as ComboBoxItem, 60);
            _settingsManager.Settings.UI.AnimationSpeed = AnimationSpeedSlider.Value;
            _settingsManager.Settings.UI.VideoPreviewsEnabled = VideoPreviewsToggle.IsChecked ?? true;
            _settingsManager.Settings.UI.VideoPreviewDelayMs = (int)Math.Round(VideoDelaySlider.Value);
            _settingsManager.Settings.UI.VideoPreviewVolume = VideoVolumeSlider.Value;
            _settingsManager.Settings.UI.VideoPreviewMuted = VideoMutedToggle.IsChecked ?? false;
            _settingsManager.Settings.UI.AttractModeEnabled = AttractModeToggle.IsChecked ?? false;
            _settingsManager.Settings.UI.AttractIdleSeconds = (int)Math.Round(AttractIdleSlider.Value);
            _settingsManager.Settings.UI.AttractIntervalSeconds = (int)Math.Round(AttractIntervalSlider.Value);
            string themePath = ThemePathBox.Text.Trim();
            if (themePath.Length > 0)
            {
                var themeResult = new ThemeDefinitionStore().Load(themePath);
                if (!themeResult.Succeeded)
                {
                    ThemeStatusText.Text = "Theme was not saved: " + themeResult.Error;
                    return;
                }
                themePath = Path.GetFullPath(themePath);
            }
            _settingsManager.Settings.UI.ThemePath = themePath;

            // Input
            _settingsManager.Settings.Input.KeyboardEnabled = KeyboardInputToggle.IsChecked ?? true;
            _settingsManager.Settings.Input.GamepadEnabled = GamepadInputToggle.IsChecked ?? true;
            _settingsManager.Settings.Input.GamepadIndex = Math.Clamp(ControllerIndexCombo.SelectedIndex, 0, 3);
            _settingsManager.Settings.Input.DeadZone = DeadZoneSlider.Value;
            _settingsManager.Settings.Input.RepeatDelayMs = (int)Math.Round(RepeatDelaySlider.Value);
            _settingsManager.Settings.Input.RepeatRateMs = (int)Math.Round(RepeatRateSlider.Value);
            _settingsManager.Settings.Input.NavigateUpKey = NavigateUpKeyBox.Text.Trim();
            _settingsManager.Settings.Input.NavigateDownKey = NavigateDownKeyBox.Text.Trim();
            _settingsManager.Settings.Input.NavigateLeftKey = NavigateLeftKeyBox.Text.Trim();
            _settingsManager.Settings.Input.NavigateRightKey = NavigateRightKeyBox.Text.Trim();
            _settingsManager.Settings.Input.LaunchKey = LaunchKeyBox.Text.Trim();
            _settingsManager.Settings.Input.BackKey = BackKeyBox.Text.Trim();
            _settingsManager.Settings.Input.SettingsKey = SettingsKeyBox.Text.Trim();
            _settingsManager.Settings.Input.SearchKey = SearchKeyBox.Text.Trim();
            _settingsManager.Settings.Input.SmartWizardKey = SmartWizardKeyBox.Text.Trim();
            var mappingErrors = InputMappingProfile.CreateFromSettings(_settingsManager.Settings.Input).Validate();
            if (mappingErrors.Count > 0)
            {
                InputStatusText.Text = string.Join(Environment.NewLine, mappingErrors);
                return;
            }
            InputStatusText.Text = "Input settings validated.";

            // Library
            _settingsManager.Settings.GameLibrary.AutoScanOnStartup = AutoScanToggle.IsChecked ?? true;
            _settingsManager.Settings.GameLibrary.ScanSteam = ScanSteamToggle.IsChecked ?? true;
            _settingsManager.Settings.GameLibrary.ScanGOG = ScanGogToggle.IsChecked ?? true;
            _settingsManager.Settings.GameLibrary.ScanEpicGames = ScanEpicToggle.IsChecked ?? true;
            _settingsManager.Settings.GameLibrary.ScanTeknoParrot = ScanTeknoParrotToggle.IsChecked ?? false;

            // Media
            _settingsManager.Settings.Media.AutoDownloadMedia = AutoDownloadMediaToggle.IsChecked ?? true;
            _settingsManager.Settings.Media.DownloadBoxArt = DownloadBoxArtToggle.IsChecked ?? true;
            _settingsManager.Settings.Media.DownloadFanArt = DownloadFanArtToggle.IsChecked ?? true;
            _settingsManager.Settings.Media.DownloadLogos = DownloadLogoArtToggle.IsChecked ?? true;
            _settingsManager.Settings.Media.DownloadCartArt = DownloadCartArtToggle.IsChecked ?? true;
            _settingsManager.Settings.Media.DownloadVideoPreview = DownloadVideoThemeToggle.IsChecked ?? true;
            _settingsManager.Settings.Media.ScreenScraperDeveloperId = ScreenScraperDevIdBox.Text.Trim();
            _settingsManager.Settings.Media.ScreenScraperDeveloperPassword = ScreenScraperDevPasswordBox.Password;
            _settingsManager.Settings.Media.ScreenScraperUsername = ScreenScraperUserBox.Text.Trim();
            _settingsManager.Settings.Media.ScreenScraperPassword = ScreenScraperPasswordBox.Password;

            try { _settingsManager.SaveSettings(); }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show($"Settings could not be saved: {ex.Message}", "Settings Error", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
                return;
            }
            try
            {
                _settingsChanged?.Invoke();
                System.Windows.MessageBox.Show("Settings saved and applied.", "Arcadia", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show($"Settings were saved, but Arcadia could not apply them until restart: {ex.Message}",
                    "Settings Saved with Apply Error", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
            }
        }

        private static int ParseComboNumber(ComboBoxItem? item, int defaultValue)
        {
            var value = item?.Content?.ToString()?.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
            return int.TryParse(value, out int parsed) ? parsed : defaultValue;
        }
        
        public SettingsTab() : this(null) 
        { 
        }
    }
}
