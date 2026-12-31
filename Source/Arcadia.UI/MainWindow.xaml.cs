using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks; 
using System.Threading;
using System.Windows;
using System.Windows.Controls; 
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Interop;
using Rectangle = System.Windows.Shapes.Rectangle;
using System.Windows.Threading;
using Arcadia.Core.Input;
using Arcadia.Core.Models;
using Arcadia.Core.Services;
using Arcadia.Emulators;
using Arcadia.Updater;
using Arcadia.Launchers;
using Arcadia.SmartWizard;
using Arcadia.Multiplayer;
using Arcadia.Media;
using Arcadia.UI.Services;
using Arcadia.UI.Rendering;
using SharpDX.XInput;

// Mandatory import for tab components
using Arcadia.UI.Tabs; 

namespace Arcadia.UI
{
    public partial class MainWindow : Window
    {
        private SettingsManager _settingsManager = null!;
        private readonly ApplicationDataPaths _dataPaths;
        private readonly WpfRuntimeMetricsRecorder? _runtimeMetrics;
        private ArcadiaLogger? _logger;
        private GameDatabase _gameDatabase = null!;
        private GameLauncher _gameLauncher = null!;
        private GitHubUpdater? _gitHubUpdater;
        private UpdateInstallerService? _updateInstallerService;
        private GamepadService _gamepadService = null!;
        private DirectInputDeviceService _directInputService = null!;
        private InputMappingProfile _inputProfile = InputMappingProfile.CreateDefault();
        private SmartWizardService _smartWizardService = null!;
        private MultiplayerService _multiplayerService = null!;
        private EmulatorManagerService _emulatorManagerService = null!;
        private WheelManagerService _wheelManagerService = null!;
        private PlatformConfigService _platformConfigService = null!;
        private PluginManagerService _pluginManagerService = null!;
        private LibraryScanService _libraryScanService = null!;
        private BackgroundMediaQueue _mediaQueue = null!;
        private MediaDownloaderService _mediaDownloader = null!;
        private ThemeRuntimeService _themeRuntime = null!;
        private ThemeDefinition? _activeTheme;
        private string _themeDirectory = string.Empty;
        private CancellationTokenSource? _activeScanCancellation;
        private List<Game> _games = new List<Game>();
        private List<Game> _searchResults = new List<Game>();
        private DispatcherTimer _clockTimer = null!;
        private bool _isClosing;

        public MainWindow(ApplicationDataPaths dataPaths, WpfRuntimeMetricsRecorder? runtimeMetrics = null)
        {
            _dataPaths = dataPaths ?? throw new ArgumentNullException(nameof(dataPaths));
            _runtimeMetrics = runtimeMetrics;
            _dataPaths.ValidateIsolation();
            InitializeComponent();
            ThemeLayerHost.SizeChanged += (_, _) =>
            {
                if (_activeTheme != null) LayoutThemeLayers(_activeTheme);
            };
            PreviewMouseMove += (_, _) => NotifyActiveTabActivity();
            PreviewMouseDown += (_, _) => NotifyActiveTabActivity();
            
            InitializeServices();
            ApplyRuntimeSettings();
            InitializeClock();
            
            LoadGames(); 
            
            // Set initial view to GamesTab, passing dependencies
            SwitchTab(CreateGamesTab());
            if (!_dataPaths.IsTestMode)
                _ = CheckForUpdatesOnStartupAsync();
        }

        private void InitializeServices()
        {
            _dataPaths.ValidateIsolation();
            _settingsManager = new SettingsManager(_dataPaths.SettingsFilePath);
            _dataPaths.ApplyToSettings(_settingsManager.Settings);
            _themeRuntime = new ThemeRuntimeService();
            _themeDirectory = _dataPaths.ThemeDirectory;
            if (_settingsManager.Settings.Advanced.EnableLogging)
                _logger = new ArcadiaLogger(_dataPaths.LogDirectory);
            _gameDatabase = new GameDatabase(_dataPaths.DatabaseFilePath);
            _gameLauncher = new GameLauncher(_gameDatabase, logger: _logger, allowExternalLaunch: !_dataPaths.IsTestMode,
                teknoParrotExecutablePath: Path.Combine(_settingsManager.Settings.TeknoParrot.TeknoParrotPath, "TeknoParrotUi.exe"));
            _emulatorManagerService = new EmulatorManagerService(_gameDatabase);
            _wheelManagerService = new WheelManagerService(_dataPaths.WheelSettingsFilePath);
            _platformConfigService = new PlatformConfigService(_dataPaths.PlatformSettingsFilePath);
            _pluginManagerService = new PluginManagerService(_settingsManager);
            _libraryScanService = CreateLibraryScanService();
            _mediaDownloader = new MediaDownloaderService(_dataPaths, _settingsManager.Settings.Media);
            var mediaDownloader = _mediaDownloader;
            _mediaQueue = new BackgroundMediaQueue(mediaDownloader, _gameDatabase,
                !_dataPaths.IsTestMode && _settingsManager.Settings.Media.AutoDownloadMedia);
            _mediaQueue.ItemFailed += error => _logger?.Write(ArcadiaLogLevel.Warning, "media.download_failed",
                $"GameId={error.GameId}; Title={error.GameTitle}", error.Exception);
            _mediaQueue.MediaUpdated += game => Dispatcher.InvokeAsync(() =>
            {
                if (_isClosing || ContentArea.Children.Count == 0) return;
                if (ContentArea.Children[0] is GamesTab gamesTab) gamesTab.RefreshMedia();
                else if (ContentArea.Children[0] is LibraryTab libraryTab) libraryTab.RefreshLibrary();
            });
            var inputSettings = _settingsManager.Settings.Input;
            _inputProfile = InputMappingProfile.CreateFromSettings(inputSettings);
            _gamepadService = new GamepadService(inputSettings.GamepadIndex, inputSettings.DeadZone,
                inputSettings.RepeatDelayMs, inputSettings.RepeatRateMs);
            _gamepadService.Start();
            _gamepadService.DPadPressed += OnGamepadDPadPressed;
            _gamepadService.StickDirectionPressed += OnGamepadStickDirection;
            _gamepadService.ButtonPressed += OnGamepadButtonPressed;
            _directInputService = new DirectInputDeviceService();
            _directInputService.ButtonPressed += OnDirectInputButtonPressed;
            _directInputService.DirectionPressed += OnDirectInputDirectionPressed;
            SourceInitialized += (_, _) => _directInputService.Start(new WindowInteropHelper(this).Handle);

            _multiplayerService = new MultiplayerService();
            if (!_dataPaths.IsTestMode)
                _multiplayerService.RegisterProvider(new XemuNetworkProvider(_emulatorManagerService));
            _smartWizardService = new SmartWizardService(_gameDatabase, _settingsManager,
                new IDiagnosticProvider[]
                {
                    new LibraryDiagnosticProvider(),
                    new EmulatorConfigDiagnosticProvider(),
                    new TeknoParrotDiagnosticProvider(),
                    new HardwareDiagnosticProvider(() => _gamepadService.IsConnected),
                    new InputDiagnosticProvider(GetInputDevices, () => _settingsManager.Settings.Input),
                    new NetworkDiagnosticProvider(_multiplayerService)
                }, mediaDownloader);

            RefreshUpdateServices();
        }

        private void RefreshUpdateServices()
        {
            _gitHubUpdater = null;
            _updateInstallerService = null;
            if (_dataPaths.IsTestMode || _settingsManager.Settings?.UpdateSettings == null) return;
            var update = _settingsManager.Settings.UpdateSettings;
            string token = ResolveGitHubToken(update);
            _gitHubUpdater = new GitHubUpdater(update.GitHubOwner, update.GitHubRepository, AppVersion.Current, token: token);
            _updateInstallerService = new UpdateInstallerService(token: token);
        }

        private static string ResolveGitHubToken(UpdateSettings update)
        {
            if (!string.IsNullOrWhiteSpace(update.GitHubToken)) return update.GitHubToken.Trim();
            return Environment.GetEnvironmentVariable("ARCADIA_GITHUB_TOKEN")?.Trim() ?? string.Empty;
        }

        private void InitializeClock()
        {
            _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _clockTimer.Tick += (s, e) => ClockText.Text = DateTime.Now.ToString("HH:mm:ss");
            _clockTimer.Start();
            ClockText.Text = DateTime.Now.ToString("HH:mm:ss");
        }

        private async Task CheckForUpdatesOnStartupAsync()
        {
            var settings = _settingsManager.Settings;
            if (!settings.General.CheckForUpdatesOnStartup || !settings.UpdateSettings.CheckForUpdatesOnStartup || _gitHubUpdater == null)
                return;
            if (string.Equals(settings.UpdateSettings.GitHubOwner, "yourusername", StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(settings.UpdateSettings.GitHubRepository))
            {
                _logger?.Write(ArcadiaLogLevel.Info, "updater.startup_check_skipped", "A GitHub owner/repository has not been configured.");
                return;
            }
            try
            {
                var result = await _gitHubUpdater.CheckForUpdatesAsync();
                if (result.Status == UpdateCheckStatus.Failed)
                    _logger?.Write(ArcadiaLogLevel.Warning, "updater.startup_check_failed", result.ErrorMessage ?? "Update check failed.");
                else if (result.Status == UpdateCheckStatus.UpdateAvailable && result.Update is { } update)
                {
                    if (!update.HasInstaller)
                    {
                        await Dispatcher.InvokeAsync(() => MessageBox.Show(
                            $"Arcadia {update.Version} is available.\n\n{update.ReleaseNotes}\n\nOpen the Updater tab to download it.",
                            "Update Available", MessageBoxButton.OK, MessageBoxImage.Information));
                        return;
                    }
                    var answer = await Dispatcher.InvokeAsync(() => MessageBox.Show(
                        $"Arcadia {update.Version} is available.\n\n{update.ReleaseNotes}\n\nDownload and install it now? Arcadia will close and restart during the install.",
                        "Update Available", MessageBoxButton.YesNo, MessageBoxImage.Information));
                    if (answer == MessageBoxResult.Yes)
                    {
                        var updaterTab = new UpdaterTab(_gitHubUpdater, _settingsManager, _updateInstallerService);
                        SwitchTab(updaterTab);
                        await updaterTab.StartUpdateInstallAsync(update, confirm: false);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger?.Write(ArcadiaLogLevel.Error, "updater.startup_check_exception", "Startup update check failed unexpectedly.", ex);
            }
        }

        private LibraryScanService CreateLibraryScanService()
        {
            var options = _settingsManager.Settings.GameLibrary;
            bool allowDiscovery = !_dataPaths.IsTestMode;
            return new LibraryScanService(_gameDatabase, new[]
            {
                new LibraryScanSource("Steam", allowDiscovery && options.ScanSteam, () => new SteamIntegration().DetectInstalledGames()),
                new LibraryScanSource("Epic Games", allowDiscovery && options.ScanEpicGames, () => new EpicGamesIntegration().DetectInstalledGames()),
                new LibraryScanSource("GOG", allowDiscovery && options.ScanGOG, () => new GOGIntegration().DetectInstalledGames()),
                new LibraryScanSource("TeknoParrot", allowDiscovery && options.ScanTeknoParrot,
                    () => new TeknoParrotIntegration(_settingsManager.Settings.TeknoParrot.TeknoParrotPath,
                        _settingsManager.Settings.TeknoParrot.GameProfilesPath).DetectInstalledGames())
            });
        }

        private async void LoadGames()
        {
            try
            {
                var games = await Task.Run(() =>
                {
                    var loaded = _gameDatabase.GetAllGames();
                    foreach (var game in loaded)
                    {
                        if (!GameTitleResolver.TryRepairEbootTitle(game.Title, game.RomPath, game.ExecutablePath, out string repairedTitle))
                            continue;
                        try
                        {
                            _gameDatabase.UpdateGameTitle(game.Id, repairedTitle);
                            game.Title = repairedTitle;
                        }
                        catch (Exception ex)
                        {
                            _logger?.Write(ArcadiaLogLevel.Warning, "library.eboot_title_repair_failed",
                                $"GameId={game.Id}; Title={game.Title}", ex);
                        }
                    }
                    return loaded;
                });
                if (_isClosing) return;
                _games.Clear();
                _games.AddRange(games);
                _mediaQueue.EnqueueMissing(_games);
                RefreshCurrentLibraryView();
                if (_settingsManager.Settings.GameLibrary.AutoScanOnStartup)
                    await ScanLibraryAsync(null, CancellationToken.None);
            }
            catch (Exception ex)
            {
                if (_isClosing) return;
                MessageBox.Show($"Error loading the library: {ex.Message}", "Library Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async Task<LibraryScanResult> ScanLibraryAsync(IProgress<LibraryScanProgress>? progress, CancellationToken cancellationToken)
        {
            if (_dataPaths.IsTestMode)
                throw new InvalidOperationException("Library discovery is disabled in Arcadia test mode.");
            var result = await _libraryScanService.ScanAsync(progress, cancellationToken);
            if (_isClosing) return result;
            var games = await Task.Run(_gameDatabase.GetAllGames, cancellationToken);
            if (_isClosing) return result;
            _games.Clear();
            _games.AddRange(games);
            _mediaQueue.EnqueueMissing(_games);
            RefreshCurrentLibraryView();
            return result;
        }

        private void RefreshCurrentLibraryView()
        {
            if (_isClosing || ContentArea.Children.Count == 0) return;
            if (ContentArea.Children[0] is GamesTab)
                SwitchTab(CreateGamesTab());
            else if (ContentArea.Children[0] is LibraryTab libraryTab)
                libraryTab.RefreshLibrary();
        }

        private async void RunHotkeyScan()
        {
            if (_dataPaths.IsTestMode)
            {
                MessageBox.Show("Library discovery is disabled in Arcadia test mode.", "Test Mode", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            if (_activeScanCancellation != null)
            {
                _activeScanCancellation.Cancel();
                return;
            }
            _activeScanCancellation = new CancellationTokenSource();
            LoadingText.Text = "SCANNING LIBRARY...";
            LoadingOverlay.Visibility = Visibility.Visible;
            var progress = new Progress<LibraryScanProgress>(value =>
                LoadingText.Text = $"SCANNING {value.Source.ToUpperInvariant()} · {value.CompletedSources}/{value.TotalSources}");
            try
            {
                var result = await ScanLibraryAsync(progress, _activeScanCancellation.Token);
                if (_isClosing) return;
                if (result.Errors.Count > 0)
                    MessageBox.Show(string.Join(Environment.NewLine, result.Errors.Select(error => $"{error.Source}: {error.Message}")),
                        "Library Scan Completed with Errors", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            catch (InvalidOperationException ex)
            {
                MessageBox.Show(ex.Message, "Library Scan", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Library scan failed: {ex.Message}", "Library Scan", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                _activeScanCancellation.Dispose();
                _activeScanCancellation = null;
                if (!_isClosing) LoadingOverlay.Visibility = Visibility.Collapsed;
            }
        }

        private void CancelScan_Click(object sender, RoutedEventArgs e) => _activeScanCancellation?.Cancel();

        // ====================================================================
        // NAVIGATION METHODS
        // ====================================================================

        private void SwitchTab(UserControl newTab)
        {
            if (ContentArea.Children.Count > 0)
            {
                foreach (var disposable in ContentArea.Children.OfType<IDisposable>()) disposable.Dispose();
                ContentArea.Children.Clear();
            }
            ContentArea.Children.Add(newTab);
            UpdateNavigation(newTab);
        }

        private void GamesButton_Click(object sender, RoutedEventArgs e)
        {
            SwitchTab(CreateGamesTab());
        }
        
        private void LibraryButton_Click(object sender, RoutedEventArgs e)
        {
            SwitchTab(new LibraryTab(_games, _gameDatabase, _gameLauncher, _emulatorManagerService, _mediaDownloader));
        }

        private void NewsButton_Click(object sender, RoutedEventArgs e)
        {
            SwitchTab(new NewsTab());
        }
        
        private void SettingsButton_Click(object sender, RoutedEventArgs e)
        {
            SwitchTab(CreateSettingsTab());
        }

        private SettingsTab CreateSettingsTab() => new(_settingsManager, ScanLibraryAsync, ApplyRuntimeSettings, PreviewTheme);

        private GamesTab CreateGamesTab()
        {
            var settings = _settingsManager.Settings.UI;
            var wheelGames = WheelLibraryFilter.Filter(_games, _wheelManagerService);
            return new GamesTab(wheelGames, _gameLauncher, settings.WheelOrientation, settings.AnimationSpeed,
                settings.UseExperimentalDirect3D11, settings.TargetFrameRate, settings.TextureCacheBudgetMb,
                settings.AdaptiveRenderingQuality, settings.RenderingQuality,
                _runtimeMetrics == null ? null : _runtimeMetrics.MarkFirstWheelReady,
                _runtimeMetrics == null ? null : _runtimeMetrics.RecordD3DFrame,
                _runtimeMetrics == null ? null : _runtimeMetrics.RecordD3DStatus,
                _activeTheme, _themeDirectory, settings, _settingsManager.Settings.Input);
        }

        private void ApplyRuntimeSettings()
        {
            if (_settingsManager?.Settings == null) return;
            RefreshUpdateServices();
            WindowState = _settingsManager.Settings.General.StartFullscreen ? WindowState.Maximized : WindowState.Normal;
            // The redesigned shell always uses its own title bar; fullscreen only toggles the window state.
            _libraryScanService = CreateLibraryScanService();
            _inputProfile = InputMappingProfile.CreateFromSettings(_settingsManager.Settings.Input);
            _gamepadService?.Configure(_settingsManager.Settings.Input.GamepadIndex,
                _settingsManager.Settings.Input.DeadZone,
                _settingsManager.Settings.Input.RepeatDelayMs,
                _settingsManager.Settings.Input.RepeatRateMs);
            ApplySavedTheme();
            if (ContentArea?.Children.Count > 0 && ContentArea.Children[0] is GamesTab)
                SwitchTab(CreateGamesTab());
        }

        private void PreviewTheme(string? path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                ApplySavedTheme();
            }
            else
            {
                _activeTheme = _themeRuntime.LoadOrDefault(path, out string? error);
                if (!string.IsNullOrWhiteSpace(error))
                    _logger?.Write(ArcadiaLogLevel.Warning, "theme.preview_failed", error);
                ApplyThemeToWindow(_activeTheme);
            }
            if (ContentArea?.Children.Count > 0 && ContentArea.Children[0] is GamesTab)
                SwitchTab(CreateGamesTab());
        }

        private void ApplySavedTheme()
        {
            _activeTheme = _themeRuntime.LoadOrDefault(ResolveThemePath(), out string? error);
            if (!string.IsNullOrWhiteSpace(error))
                _logger?.Write(ArcadiaLogLevel.Warning, "theme.load_failed", error);
            ApplyThemeToWindow(_activeTheme);
        }

        private string? ResolveThemePath()
        {
            string configured = _settingsManager.Settings.UI.ThemePath;
            if (string.IsNullOrWhiteSpace(configured) &&
                _settingsManager.Settings.UI.Theme.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                configured = _settingsManager.Settings.UI.Theme;
            if (string.IsNullOrWhiteSpace(configured)) return null;
            return Path.IsPathRooted(configured) ? configured : Path.Combine(_themeDirectory, configured);
        }

        private void ApplyThemeToWindow(ThemeDefinition theme)
        {
            var background = ThemeRuntimeService.ParseColor(theme.BackgroundColor, Color.FromRgb(16, 16, 20));
            var accent = ThemeRuntimeService.ParseColor(theme.AccentColor, Color.FromRgb(0, 217, 255));
            var text = ThemeRuntimeService.ParseColor(theme.TextColor, Colors.White);
            Background = new SolidColorBrush(background);
            ArcadiaTitle.Foreground = new SolidColorBrush(accent);
            ClockText.Foreground = new SolidColorBrush(text);
            BackgroundVideo.Opacity = Math.Clamp(theme.BackgroundOpacity, 0.0, 1.0);
            ThemeBackgroundImage.Opacity = Math.Clamp(theme.BackgroundOpacity, 0.0, 1.0);
            string? imagePath = ThemeRuntimeService.ResolveAssetPath(theme.BackgroundImage, _themeDirectory);
            ThemeBackgroundImage.Source = LoadBitmap(imagePath);
            ApplyThemeLayers(theme);
            ApplyBackgroundVideo(theme);
        }

        private void ApplyBackgroundVideo(ThemeDefinition theme)
        {
            string? mediaPath = ThemeRuntimeService.ResolveAssetPath(theme.BackgroundMedia, _themeDirectory);
            bool isVideo = mediaPath != null && IsVideoFile(mediaPath);
            if (!isVideo || !_settingsManager.Settings.UI.ShowVideoBackgrounds)
            {
                BackgroundVideo.Stop();
                BackgroundVideo.Close();
                BackgroundVideo.Source = null;
                BackgroundVideo.Visibility = Visibility.Collapsed;
                return;
            }
            try
            {
                BackgroundVideo.Source = new Uri(Path.GetFullPath(mediaPath!), UriKind.Absolute);
                BackgroundVideo.Volume = 0.2;
                BackgroundVideo.IsMuted = true;
                BackgroundVideo.Visibility = Visibility.Visible;
                BackgroundVideo.Play();
            }
            catch
            {
                BackgroundVideo.Stop();
                BackgroundVideo.Source = null;
                BackgroundVideo.Visibility = Visibility.Collapsed;
            }
        }

        private void BackgroundVideo_MediaEnded(object sender, RoutedEventArgs e)
        {
            if (_isClosing || BackgroundVideo.Source == null) return;
            try { BackgroundVideo.Position = TimeSpan.Zero; BackgroundVideo.Play(); } catch { }
        }

        private void BackgroundVideo_MediaFailed(object sender, ExceptionRoutedEventArgs e)
        {
            BackgroundVideo.Stop();
            BackgroundVideo.Source = null;
            BackgroundVideo.Visibility = Visibility.Collapsed;
        }

        private static bool IsVideoFile(string path)
        {
            string extension = Path.GetExtension(path);
            return extension.Equals(".mp4", StringComparison.OrdinalIgnoreCase) ||
                   extension.Equals(".wmv", StringComparison.OrdinalIgnoreCase) ||
                   extension.Equals(".avi", StringComparison.OrdinalIgnoreCase) ||
                   extension.Equals(".mkv", StringComparison.OrdinalIgnoreCase) ||
                   extension.Equals(".webm", StringComparison.OrdinalIgnoreCase);
        }

        private void NotifyActiveTabActivity()
        {
            if (ContentArea?.Children.Count > 0 && ContentArea.Children[0] is GamesTab gamesTab)
                gamesTab.NotifyUserActivity();
        }

        private void ApplyThemeLayers(ThemeDefinition theme)
        {
            ThemeLayerHost.Children.Clear();
            foreach (var layer in (theme.Layers ?? new List<ThemeLayer>()).Where(layer => layer.Visible).OrderBy(layer => layer.ZIndex))
            {
                FrameworkElement? element = null;
                if (string.Equals(layer.Type, "Image", StringComparison.OrdinalIgnoreCase))
                {
                    string? path = ThemeRuntimeService.ResolveAssetPath(layer.Source, _themeDirectory);
                    if (path != null) element = new Image { Source = LoadBitmap(path), Stretch = Stretch.UniformToFill };
                }
                else if (string.Equals(layer.Type, "Solid", StringComparison.OrdinalIgnoreCase))
                    element = new Rectangle { Fill = new SolidColorBrush(ThemeRuntimeService.ParseColor(layer.Color, Colors.Transparent)) };
                else if (string.Equals(layer.Type, "Gradient", StringComparison.OrdinalIgnoreCase))
                {
                    var start = ThemeRuntimeService.ParseColor(layer.Color, Colors.Transparent);
                    element = new Rectangle
                    {
                        Fill = new LinearGradientBrush(start, Color.FromArgb(0, start.R, start.G, start.B), 0)
                    };
                }
                if (element == null) continue;
                element.Opacity = Math.Clamp(layer.Opacity, 0.0, 1.0);
                element.Tag = layer;
                Panel.SetZIndex(element, layer.ZIndex);
                ThemeLayerHost.Children.Add(element);
            }
            LayoutThemeLayers(theme);
        }

        private void LayoutThemeLayers(ThemeDefinition theme)
        {
            double width = ThemeLayerHost.ActualWidth;
            double height = ThemeLayerHost.ActualHeight;
            foreach (FrameworkElement element in ThemeLayerHost.Children)
            {
                if (element.Tag is not ThemeLayer layer) continue;
                Canvas.SetLeft(element, layer.X * width);
                Canvas.SetTop(element, layer.Y * height);
                element.Width = layer.Width * width;
                element.Height = layer.Height * height;
            }
        }

        private static ImageSource? LoadBitmap(string? path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
            try
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                bitmap.UriSource = new Uri(Path.GetFullPath(path), UriKind.Absolute);
                bitmap.EndInit();
                bitmap.Freeze();
                return bitmap;
            }
            catch { return null; }
        }
        
        private void UpdaterButton_Click(object sender, RoutedEventArgs e)
        {
            SwitchTab(new UpdaterTab(_gitHubUpdater, _settingsManager, _updateInstallerService));
        }

        private void SmartWizardButton_Click(object sender, RoutedEventArgs e)
        {
            SwitchTab(CreateSmartWizardTab());
        }

        private void SystemsButton_Click(object sender, RoutedEventArgs e)
        {
            SwitchTab(new SystemsTab(_gameDatabase, _emulatorManagerService, _dataPaths, _wheelManagerService));
        }

        private void WheelManagerButton_Click(object sender, RoutedEventArgs e)
        {
            SwitchTab(new WheelManagerTab(_gameDatabase, _emulatorManagerService, _wheelManagerService));
        }

        private void PlatformsButton_Click(object sender, RoutedEventArgs e)
        {
            SwitchTab(new PlatformsTab(_gameDatabase, _emulatorManagerService, _platformConfigService, _dataPaths));
        }

        private void PluginsButton_Click(object sender, RoutedEventArgs e)
        {
            SwitchTab(new PluginsTab(_pluginManagerService, OnPluginsChanged));
        }

        private void PlayStatsButton_Click(object sender, RoutedEventArgs e)
        {
            SwitchTab(new PlayStatsTab(_gameDatabase));
        }

        private void OnPluginsChanged()
        {
            _libraryScanService = CreateLibraryScanService();
        }

        private void LanPlayButton_Click(object sender, RoutedEventArgs e)
        {
            SwitchTab(new LanPlayTab(_multiplayerService, _games));
        }

        private SmartWizardTab CreateSmartWizardTab() => new(_smartWizardService,
            _runtimeMetrics == null ? null : _runtimeMetrics.RecordDiagnosticVirtualization);
        
        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            NotifyActiveTabActivity();
            if (SearchOverlay.Visibility == Visibility.Visible)
            {
                if (e.Key == Key.Escape)
                {
                    HideSearch();
                    e.Handled = true;
                }
                return;
            }

            // Global navigation keys must not fire while the user types in a field.
            // Otherwise letters such as A/D switch tabs and discard unsaved text.
            if (IsTextEntryFocused()) return;

            if (e.Key == Key.Escape)
            {
                ConfirmAndExit();

                e.Handled = true;
                return;
            }

            if (!_settingsManager.Settings.Input.KeyboardEnabled) return;
            var binding = _inputProfile.Resolve(InputDeviceKind.Keyboard, e.Key.ToString(), "keyboard");
            if (binding != null && ExecuteInputAction(binding.Action)) e.Handled = true;
        }

        private static bool IsTextEntryFocused()
        {
            IInputElement? focused = Keyboard.FocusedElement;
            return focused is TextBoxBase or PasswordBox ||
                   (focused is ComboBox comboBox && comboBox.IsEditable);
        }

        private IReadOnlyList<InputDeviceDescriptor> GetInputDevices()
        {
            var devices = new List<InputDeviceDescriptor>();
            if (_gamepadService != null)
                devices.Add(new InputDeviceDescriptor("xinput", "XInput controller", InputDeviceKind.XInput,
                    _gamepadService.IsConnected, Notes: _gamepadService.IsConnected ? null : "Controller disconnected"));
            if (_directInputService?.Devices != null) devices.AddRange(_directInputService.Devices);
            return devices;
        }

        private void ShowSearch()
        {
            SearchOverlay.Visibility = Visibility.Visible;
            SearchBox.Clear();
            SearchResults.ItemsSource = _games;
            SearchBox.Focus();
        }

        private void HideSearch()
        {
            SearchOverlay.Visibility = Visibility.Collapsed;
            if (ContentArea.Children.Count > 0 && ContentArea.Children[0] is Control control && control.Focus())
                return;
            Focus();
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            var searchTimer = _runtimeMetrics == null ? null : System.Diagnostics.Stopwatch.StartNew();
            var query = SearchBox.Text.Trim();
            if (query.Length == 0)
            {
                _searchResults = _games.ToList();
            }
            else
            {
                _searchResults = _games.Where(game =>
                    Contains(game.Title, query) ||
                    Contains(game.Platform, query) ||
                    Contains(game.Publisher, query) ||
                    Contains(game.Developer, query) ||
                    Contains(game.Genre, query) ||
                    game.Tags.Any(tag => Contains(tag, query))
                ).ToList();
            }

            SearchResults.ItemsSource = _searchResults;
            if (_searchResults.Count > 0)
                SearchResults.SelectedIndex = 0;
            if (searchTimer != null)
                _runtimeMetrics!.RecordSearchCompleted(searchTimer.Elapsed.TotalMilliseconds, _searchResults.Count);
        }

        private static bool Contains(string? value, string query) =>
            !string.IsNullOrWhiteSpace(value) && value.Contains(query, StringComparison.OrdinalIgnoreCase);

        private void SearchBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Down && SearchResults.Items.Count > 0)
            {
                SearchResults.Focus();
                if (SearchResults.SelectedIndex < SearchResults.Items.Count - 1)
                    SearchResults.SelectedIndex++;
                e.Handled = true;
            }
            else if (e.Key == Key.Enter && SearchResults.SelectedItem is Game game)
            {
                LaunchSearchResult(game);
                e.Handled = true;
            }
        }

        private void SearchResults_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (SearchResults.SelectedItem is Game game)
                SearchResults.ScrollIntoView(game);
        }

        private void LaunchSearchResult(Game game)
        {
            HideSearch();
            var index = _games.FindIndex(candidate => candidate.Id == game.Id);
            if (index >= 0)
            {
                var gamesTab = CreateGamesTab();
                SwitchTab(gamesTab);
                gamesTab.SelectGame(index, playAfterLoad: true);
            }
        }

        // ====================================================================
        // GAMEPAD INPUT HANDLING
        // ====================================================================

        private void OnGamepadDPadPressed(GamepadService.Direction dir)
        {
            if (!_settingsManager.Settings.Input.GamepadEnabled) return;
            Dispatcher.Invoke(() =>
            {
                var action = dir switch
                {
                    GamepadService.Direction.Up => FrontendAction.NavigateUp,
                    GamepadService.Direction.Down => FrontendAction.NavigateDown,
                    GamepadService.Direction.Left => FrontendAction.NavigateLeft,
                    _ => FrontendAction.NavigateRight
                };
                ExecuteInputAction(action);
            });
        }

        private void OnGamepadStickDirection(InputDirection direction)
        {
            if (!_settingsManager.Settings.Input.GamepadEnabled) return;
            Dispatcher.Invoke(() =>
            {
                var action = direction switch
                {
                    InputDirection.Up => FrontendAction.NavigateUp,
                    InputDirection.Down => FrontendAction.NavigateDown,
                    InputDirection.Left => FrontendAction.NavigateLeft,
                    InputDirection.Right => FrontendAction.NavigateRight,
                    _ => FrontendAction.None
                };
                if (action != FrontendAction.None) ExecuteInputAction(action);
            });
        }

        private void OnGamepadButtonPressed(GamepadButtonFlags button)
        {
            if (!_settingsManager.Settings.Input.GamepadEnabled) return;
            Dispatcher.Invoke(() =>
            {
                (GamepadButtonFlags Flag, string Control)[] mappings =
                {
                    (GamepadButtonFlags.A, "A"),
                    (GamepadButtonFlags.B, "B"),
                    (GamepadButtonFlags.Start, "Start")
                };
                foreach (var mapping in mappings)
                {
                    if (!button.HasFlag(mapping.Flag)) continue;
                    var binding = _inputProfile.Resolve(InputDeviceKind.XInput, mapping.Control, "xinput");
                    if (binding != null && ExecuteInputAction(binding.Action)) return;
                }

                if (button.HasFlag(GamepadButtonFlags.B)) SwitchTab(CreateGamesTab());
                else if (button.HasFlag(GamepadButtonFlags.Start)) SwitchTab(CreateSettingsTab());
            });
        }

        private void OnDirectInputButtonPressed(string deviceId, int button)
        {
            if (!_settingsManager.Settings.Input.GamepadEnabled) return;
            Dispatcher.Invoke(() =>
            {
                var binding = _inputProfile.Resolve(InputDeviceKind.DirectInput, "Button" + button, deviceId);
                if (binding != null) ExecuteInputAction(binding.Action);
            });
        }

        private void OnDirectInputDirectionPressed(string deviceId, InputDirection direction)
        {
            if (!_settingsManager.Settings.Input.GamepadEnabled) return;
            Dispatcher.Invoke(() =>
            {
                var action = direction switch
                {
                    InputDirection.Up => FrontendAction.NavigateUp,
                    InputDirection.Down => FrontendAction.NavigateDown,
                    InputDirection.Left => FrontendAction.NavigateLeft,
                    InputDirection.Right => FrontendAction.NavigateRight,
                    _ => FrontendAction.None
                };
                if (action == FrontendAction.None) return;
                var control = direction is InputDirection.Up or InputDirection.Down ? "AxisY" : "AxisX";
                var binding = _inputProfile.Resolve(InputDeviceKind.DirectInput, control, deviceId);
                if (binding != null) ExecuteInputAction(binding.Action);
            });
        }

        private bool ExecuteInputAction(FrontendAction action)
        {
            if (_isClosing) return false;
            NotifyActiveTabActivity();
            var gamesTab = ContentArea?.Children.Count > 0 ? ContentArea.Children[0] as GamesTab : null;
            switch (action)
            {
                case FrontendAction.NavigateUp:
                case FrontendAction.NavigateDown:
                    return gamesTab?.HandleAction(action) == true;
                case FrontendAction.NavigateLeft:
                case FrontendAction.NavigateRight:
                    if (gamesTab?.HandleAction(action) == true) return true;
                    NavigateTabs(action == FrontendAction.NavigateRight);
                    return true;
                case FrontendAction.Launch:
                    return gamesTab?.HandleAction(action) == true;
                case FrontendAction.Back:
                    if (SearchOverlay.Visibility == Visibility.Visible) { HideSearch(); return true; }
                    return false;
                case FrontendAction.Settings:
                    SwitchTab(CreateSettingsTab());
                    return true;
                case FrontendAction.Search:
                    ShowSearch();
                    return true;
                case FrontendAction.SmartWizard:
                    SwitchTab(CreateSmartWizardTab());
                    return true;
                case FrontendAction.ScanLibrary:
                    RunHotkeyScan();
                    return true;
                default:
                    return false;
            }
        }

        private static readonly Type[] TabOrder =
        {
            typeof(GamesTab), typeof(LibraryTab), typeof(NewsTab), typeof(SystemsTab), typeof(WheelManagerTab),
            typeof(PlatformsTab), typeof(PluginsTab), typeof(PlayStatsTab), typeof(SmartWizardTab), typeof(LanPlayTab),
            typeof(SettingsTab), typeof(UpdaterTab)
        };

        private void NavigateTabs(bool next)
        {
            var currentTab = ContentArea.Children.Count > 0 ? ContentArea.Children[0] : null;
            int index = currentTab == null ? -1 : Array.FindIndex(TabOrder, type => type == currentTab.GetType());
            if (index < 0)
            {
                SwitchTab(CreateGamesTab());
                return;
            }
            int nextIndex = (index + (next ? 1 : -1) + TabOrder.Length) % TabOrder.Length;
            SwitchTab(CreateTab(TabOrder[nextIndex]));
        }

        private UserControl CreateTab(Type tabType)
        {
            if (tabType == typeof(LibraryTab)) return new LibraryTab(_games, _gameDatabase, _gameLauncher, _emulatorManagerService);
            if (tabType == typeof(NewsTab)) return new NewsTab();
            if (tabType == typeof(SystemsTab)) return new SystemsTab(_gameDatabase, _emulatorManagerService, _dataPaths, _wheelManagerService);
            if (tabType == typeof(WheelManagerTab)) return new WheelManagerTab(_gameDatabase, _emulatorManagerService, _wheelManagerService);
            if (tabType == typeof(PlatformsTab)) return new PlatformsTab(_gameDatabase, _emulatorManagerService, _platformConfigService, _dataPaths);
            if (tabType == typeof(PluginsTab)) return new PluginsTab(_pluginManagerService, OnPluginsChanged);
            if (tabType == typeof(PlayStatsTab)) return new PlayStatsTab(_gameDatabase);
            if (tabType == typeof(SmartWizardTab)) return CreateSmartWizardTab();
            if (tabType == typeof(LanPlayTab)) return new LanPlayTab(_multiplayerService, _games);
            if (tabType == typeof(SettingsTab)) return CreateSettingsTab();
            if (tabType == typeof(UpdaterTab)) return new UpdaterTab(_gitHubUpdater, _settingsManager, _updateInstallerService);
            return CreateGamesTab();
        }

        protected override void OnClosed(EventArgs e)
        {
            _isClosing = true;
            ThemeLayerHost.Children.Clear();
            BackgroundVideo.Stop();
            BackgroundVideo.Close();
            BackgroundVideo.Source = null;
            foreach (var disposable in ContentArea.Children.OfType<IDisposable>()) disposable.Dispose();
            _clockTimer?.Stop();
            _gamepadService?.Dispose();
            _directInputService?.Dispose();
            _activeScanCancellation?.Cancel();
            _activeScanCancellation?.Dispose();
            var mediaShutdown = DisposeMediaQueueAsync();
            base.OnClosed(e);
            if (!mediaShutdown.Wait(TimeSpan.FromSeconds(2)))
                _logger?.Write(ArcadiaLogLevel.Warning, "media.queue_shutdown_timeout", "Media queue did not stop within two seconds.");
        }

        // ====================================================================
        // WINDOW CHROME, NAVIGATION AND SHELL ACTIONS
        // ====================================================================

        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                ToggleMaximize();
                return;
            }
            if (e.LeftButton == MouseButtonState.Pressed)
            {
                try { DragMove(); } catch { }
            }
        }

        private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

        private void Maximize_Click(object sender, RoutedEventArgs e) => ToggleMaximize();

        private void ToggleMaximize() =>
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

        private void Window_StateChanged(object sender, EventArgs e)
        {
            if (MaximizeGlyph != null)
                MaximizeGlyph.Text = WindowState == WindowState.Maximized ? "❐" : "▢";
        }

        private void Close_Click(object sender, RoutedEventArgs e) => ConfirmAndExit();

        private void ConfirmAndExit()
        {
            if (MessageBox.Show("Exit Arcadia?", "Confirm Exit", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                System.Windows.Application.Current.Shutdown();
        }

        private void SearchPill_Click(object sender, RoutedEventArgs e) => ShowSearch();

        private void QuickScan_Click(object sender, RoutedEventArgs e) => RunHotkeyScan();

        private void UpdateNavigation(UserControl activeTab)
        {
            Button? active = activeTab switch
            {
                GamesTab => WheelNavButton,
                LibraryTab => LibraryNavButton,
                NewsTab => DiscoverNavButton,
                SystemsTab => SystemsNavButton,
                WheelManagerTab => WheelManagerNavButton,
                PlatformsTab => PlatformsNavButton,
                PluginsTab => PluginsNavButton,
                PlayStatsTab => PlayStatsNavButton,
                SmartWizardTab => WizardNavButton,
                LanPlayTab => LanNavButton,
                SettingsTab => SettingsNavButton,
                UpdaterTab => UpdaterNavButton,
                _ => null
            };
            Button?[] buttons = { WheelNavButton, LibraryNavButton, DiscoverNavButton, SystemsNavButton, WheelManagerNavButton, PlatformsNavButton, PluginsNavButton, PlayStatsNavButton, WizardNavButton, LanNavButton, SettingsNavButton, UpdaterNavButton };
            foreach (var button in buttons)
                if (button != null) button.Tag = ReferenceEquals(button, active) ? "active" : null;
        }

        private async Task DisposeMediaQueueAsync()
        {
            if (_mediaQueue == null) return;
            try { await _mediaQueue.DisposeAsync(); }
            catch (Exception ex)
            {
                _logger?.Write(ArcadiaLogLevel.Warning, "media.queue_dispose_failed", "Media queue did not shut down cleanly.", ex);
            }
        }
    }
}
