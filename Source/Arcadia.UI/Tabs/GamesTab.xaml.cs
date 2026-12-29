using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Arcadia.Core.Input;
using Arcadia.Core.Models;
using Arcadia.Core.Services;
using Arcadia.UI.Controls;
using Arcadia.UI.Rendering;

namespace Arcadia.UI.Tabs
{
    public partial class GamesTab : UserControl, IDisposable
    {
        private List<Game> _games;
        private GameLauncher? _launcher;
        private readonly WheelMode _wheelMode;
        private readonly double _animationSpeed;
        private readonly bool _useExperimentalDirect3D11;
        private readonly int _targetFrameRate;
        private readonly int _textureCacheBudgetMb;
        private readonly bool _adaptiveRenderingQuality;
        private readonly string _renderingQuality;
        private readonly Action? _wheelReady;
        private readonly ThemeDefinition? _theme;
        private readonly string? _themeDirectory;
        private readonly ThemeRuntimeService _themeRuntime = new();
        private readonly UISettings _uiSettings;
        private readonly InputMappingProfile _inputProfile;
        private readonly bool _keyboardInputEnabled;
        private readonly IdleActivityTracker _idleTracker = new(DateTimeOffset.UtcNow);
        private readonly DispatcherTimer _attractTimer;
        private CancellationTokenSource? _previewCancellation;
        private long _previewRequestId;
        private long _backgroundRequestId;
        private long _themeBackgroundRequestId;
        private DateTimeOffset _lastAttractAdvance = DateTimeOffset.MinValue;
        private bool _attractActive;
        private double _artworkOpacity = 0.4;
        private int? _pendingSelectionIndex;
        private bool _pendingLaunch;
        private bool _wheelLoaded;
        private bool _disposed;

        public GamesTab(List<Game> games, GameLauncher? launcher = null, string wheelOrientation = "Angled",
            double animationSpeed = 1.0, bool useExperimentalDirect3D11 = false, int targetFrameRate = 60,
            int textureCacheBudgetMb = 256, bool adaptiveRenderingQuality = true, string renderingQuality = "Balanced",
            Action? wheelReady = null, Action<RenderFrameInfo, double>? d3dFrameSample = null,
            Action<string, string?, string?, long, string?>? d3dStatusSample = null,
            ThemeDefinition? theme = null, string? themeDirectory = null, UISettings? uiSettings = null,
            InputSettings? inputSettings = null)
        {
            InitializeComponent();
            _games = games;
            _launcher = launcher;
            _games ??= new List<Game>();
            _wheelMode = Enum.TryParse<WheelMode>(wheelOrientation, true, out var mode) ? mode : WheelMode.Vertical;
            _animationSpeed = animationSpeed;
            _useExperimentalDirect3D11 = useExperimentalDirect3D11;
            _targetFrameRate = targetFrameRate;
            _textureCacheBudgetMb = textureCacheBudgetMb;
            _adaptiveRenderingQuality = adaptiveRenderingQuality;
            _renderingQuality = renderingQuality;
            _wheelReady = wheelReady;
            _theme = theme;
            _themeDirectory = themeDirectory;
            _uiSettings = uiSettings ?? new UISettings();
            _inputProfile = InputMappingProfile.CreateFromSettings(inputSettings);
            _keyboardInputEnabled = (inputSettings ?? new InputSettings()).KeyboardEnabled;
            WheelControl.SetRuntimeMetrics(d3dFrameSample, d3dStatusSample);
            _attractTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _attractTimer.Tick += (_, _) => EvaluateAttractMode();
            PreviewMouseMove += (_, _) => NotifyUserActivity();
            PreviewMouseDown += (_, _) => NotifyUserActivity();

            WheelControl.GameSelected += WheelControl_GameSelected;
        }

        public GamesTab() : this(new List<Game>())
        {
        }

        private void UserControl_Loaded(object sender, RoutedEventArgs e)
        {
            if (_disposed) return;
            this.Focus();
            NotifyUserActivity();
            _attractTimer.Start();
            WheelControl.SetWheelMode(_wheelMode);
            WheelControl.SetAnimationSpeed(_animationSpeed);
            WheelControl.SetExperimentalRenderer(_useExperimentalDirect3D11, _targetFrameRate,
                _textureCacheBudgetMb, _adaptiveRenderingQuality, _renderingQuality);
            WheelControl.ApplyTheme(_theme);
            WheelControl.LoadGames(_games);
            _wheelLoaded = true;
            if (_games.Count > 0) _wheelReady?.Invoke();
            LibraryContent.Visibility = _games.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            EmptyLibraryState.Visibility = _games.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            ApplyPendingSelection();
        }

        private void WheelControl_GameSelected(object? sender, Game e)
        {
            if (_disposed) return;
            // Update Text
            GameTitleText.Text = e.Title;
            GameDeveloperText.Text = $"{ValueOrUnknown(e.Developer, "Unknown Dev")} // {ValueOrUnknown(e.Publisher, "Unknown Pub")}";
            GameDescriptionText.Text = string.IsNullOrWhiteSpace(e.Description) ? "No description available for this title." : e.Description;
            ApplyResolvedTheme(e);
            _ = LoadFanArtAsync(e.FanArtPath);
            _ = PlaySelectedGamePreview(e);
        }

        private async Task PlaySelectedGamePreview(Game game)
        {
            _previewCancellation?.Cancel();
            _previewCancellation?.Dispose();
            _previewCancellation = null;
            StopVideoPreview();
            if (_disposed || !_uiSettings.VideoPreviewsEnabled) return;

            string videoPath = game.VideoPreviewPath ?? string.Empty;
            if (string.IsNullOrWhiteSpace(videoPath) || !File.Exists(videoPath)) return;

            var cancellation = new CancellationTokenSource();
            _previewCancellation = cancellation;
            long requestId = Interlocked.Increment(ref _previewRequestId);
            try
            {
                if (_uiSettings.VideoPreviewDelayMs > 0)
                    await Task.Delay(VideoPreviewPolicy.PreviewDelay(_uiSettings.VideoPreviewDelayMs), cancellation.Token);
            }
            catch (OperationCanceledException) { return; }

            if (_disposed || cancellation.IsCancellationRequested ||
                requestId != Interlocked.Read(ref _previewRequestId) ||
                WheelControl.GetSelectedIndex() < 0 || WheelControl.GetSelectedIndex() >= _games.Count ||
                !string.Equals(_games[WheelControl.GetSelectedIndex()].Id, game.Id, StringComparison.Ordinal))
                return;

            try
            {
                VideoPreview.Volume = VideoPreviewPolicy.ClampVolume(_uiSettings.VideoPreviewVolume);
                VideoPreview.IsMuted = _uiSettings.VideoPreviewMuted;
                VideoPreview.Source = new Uri(Path.GetFullPath(videoPath), UriKind.Absolute);
                VideoPreview.Visibility = Visibility.Visible;
                VideoPreview.Play();
                BackgroundImage.Opacity = _artworkOpacity * 0.3;
            }
            catch { StopVideoPreview(); }
        }

        private void VideoPreview_MediaEnded(object sender, RoutedEventArgs e)
        {
            if (_disposed || VideoPreview.Source == null) return;
            try { VideoPreview.Position = TimeSpan.Zero; VideoPreview.Play(); } catch { StopVideoPreview(); }
        }

        private void VideoPreview_MediaFailed(object sender, ExceptionRoutedEventArgs e) => StopVideoPreview();

        private void StopVideoPreview()
        {
            try
            {
                VideoPreview.Stop();
                VideoPreview.Close();
            }
            catch { }
            VideoPreview.Source = null;
            VideoPreview.Visibility = Visibility.Collapsed;
            BackgroundImage.Opacity = _artworkOpacity;
        }

        public void NotifyUserActivity()
        {
            _idleTracker.Touch(DateTimeOffset.UtcNow);
            _attractActive = false;
        }

        private void EvaluateAttractMode()
        {
            if (_disposed || !_uiSettings.AttractModeEnabled || _games.Count < 2)
            {
                _attractActive = false;
                return;
            }
            var now = DateTimeOffset.UtcNow;
            if (!_attractActive)
            {
                if (!_idleTracker.IsIdle(now, _uiSettings.AttractIdleSeconds)) return;
                _attractActive = true;
                _lastAttractAdvance = now;
                WheelControl.MoveNext();
                return;
            }
            if (!_idleTracker.IsIdle(now, _uiSettings.AttractIdleSeconds))
            {
                _attractActive = false;
                return;
            }
            if (VideoPreviewPolicy.IsAttractAdvanceDue(_lastAttractAdvance, now, _uiSettings.AttractIntervalSeconds))
            {
                _lastAttractAdvance = now;
                WheelControl.MoveNext();
            }
        }

        private void ApplyResolvedTheme(Game game)
        {
            if (_disposed) return;
            var resolved = _theme == null ? ThemeRuntimeService.CreateDefault() : _themeRuntime.Resolve(_theme, game);
            var textColor = ThemeRuntimeService.ParseColor(resolved.TextColor, Colors.White);
            var mutedColor = ThemeRuntimeService.ParseColor(resolved.MutedTextColor, Color.FromRgb(204, 204, 204));
            var accentColor = ThemeRuntimeService.ParseColor(resolved.AccentColor, Color.FromRgb(0, 217, 255));
            var font = new FontFamily(string.IsNullOrWhiteSpace(resolved.FontFamily) ? "Segoe UI" : resolved.FontFamily);
            GameTitleText.FontFamily = font;
            GameDeveloperText.FontFamily = font;
            GameDescriptionText.FontFamily = font;
            GameTitleText.Foreground = new SolidColorBrush(textColor);
            GameDeveloperText.Foreground = new SolidColorBrush(accentColor);
            GameDescriptionText.Foreground = new SolidColorBrush(mutedColor);
            _artworkOpacity = Math.Clamp(resolved.Artwork.Opacity, 0.0, 1.0);
            BackgroundImage.Opacity = _artworkOpacity;
            ThemeBackgroundImage.Opacity = Math.Clamp(resolved.BackgroundOpacity, 0.0, 1.0);
            WheelControl.ApplyTheme(resolved);
            _ = LoadThemeBackgroundAsync(resolved.BackgroundImage);
        }

        private async Task LoadThemeBackgroundAsync(string? path)
        {
            long requestId = Interlocked.Increment(ref _themeBackgroundRequestId);
            string? resolvedPath = ThemeRuntimeService.ResolveAssetPath(path, _themeDirectory);
            if (resolvedPath == null)
            {
                if (!_disposed && requestId == Interlocked.Read(ref _themeBackgroundRequestId))
                    ThemeBackgroundImage.Source = null;
                return;
            }
            BitmapSource? decoded = null;
            try
            {
                decoded = await Task.Run(() =>
                {
                    var bitmap = new BitmapImage();
                    bitmap.BeginInit();
                    bitmap.CacheOption = BitmapCacheOption.OnLoad;
                    bitmap.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                    bitmap.UriSource = new Uri(resolvedPath, UriKind.Absolute);
                    bitmap.DecodePixelWidth = 1920;
                    bitmap.EndInit();
                    bitmap.Freeze();
                    return (BitmapSource)bitmap;
                });
            }
            catch { }
            if (!_disposed && decoded != null && requestId == Interlocked.Read(ref _themeBackgroundRequestId))
                ThemeBackgroundImage.Source = decoded;
        }

        private async Task LoadFanArtAsync(string? path)
        {
            long requestId = Interlocked.Increment(ref _backgroundRequestId);
            BitmapSource? decoded = null;
            if (!string.IsNullOrWhiteSpace(path))
            {
                try
                {
                    decoded = await Task.Run(() =>
                    {
                        if (!File.Exists(path)) return null;
                        var bitmap = new BitmapImage();
                        bitmap.BeginInit();
                        bitmap.CacheOption = BitmapCacheOption.OnLoad;
                        bitmap.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                        bitmap.UriSource = new Uri(Path.GetFullPath(path), UriKind.Absolute);
                        bitmap.DecodePixelWidth = 1920;
                        bitmap.EndInit();
                        bitmap.Freeze();
                        return (BitmapSource)bitmap;
                    });
                }
                catch { }
            }

            if (_disposed)
                return;
            if (decoded == null)
            {
                ClearBackground(requestId);
                return;
            }
            if (requestId != Interlocked.Read(ref _backgroundRequestId)) return;
            var fadeOut = new DoubleAnimation(0, TimeSpan.FromMilliseconds(200));
            fadeOut.Completed += (_, _) =>
            {
                if (requestId != Interlocked.Read(ref _backgroundRequestId)) return;
                BackgroundImage.Source = decoded;
                BackgroundImage.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(_artworkOpacity, TimeSpan.FromMilliseconds(400)));
            };
            BackgroundImage.BeginAnimation(UIElement.OpacityProperty, fadeOut);
        }

        private void ClearBackground(long requestId)
        {
            if (_disposed || requestId != Interlocked.Read(ref _backgroundRequestId)) return;
            BackgroundImage.BeginAnimation(UIElement.OpacityProperty, null);
            BackgroundImage.Source = null;
            BackgroundImage.Opacity = _artworkOpacity;
        }

        public void NavigateWheel(bool up)
        {
            if (up) WheelControl.MovePrevious();
            else WheelControl.MoveNext();
        }

        public bool IsHorizontalWheel => _wheelMode == WheelMode.Horizontal || _wheelMode == WheelMode.Curved;

        public void NavigateWheelHorizontal(bool left)
        {
            if (left) WheelControl.MovePrevious();
            else WheelControl.MoveNext();
        }

        public void TriggerPlay()
        {
            PlayButton_Click(this, new RoutedEventArgs());
        }

        public void SelectGame(int index, bool playAfterLoad = false)
        {
            if (_disposed || index < 0 || index >= _games.Count) return;
            _pendingSelectionIndex = index;
            _pendingLaunch = playAfterLoad;
            if (_wheelLoaded) ApplyPendingSelection();
        }

        private void ApplyPendingSelection()
        {
            if (_disposed || _pendingSelectionIndex is not int index) return;
            _pendingSelectionIndex = null;
            if (index < 0 || index >= _games.Count)
            {
                _pendingLaunch = false;
                return;
            }
            WheelControl.SelectIndex(index);
            if (WheelControl.GetSelectedIndex() != index)
            {
                _pendingLaunch = false;
                return;
            }
            if (_pendingLaunch)
            {
                _pendingLaunch = false;
                TriggerPlay();
            }
        }

        public void RefreshMedia()
        {
            if (_disposed) return;
            WheelControl.RefreshMedia();
            if (_games.Count == 0) return;
            int index = WheelControl.GetSelectedIndex();
            if (index >= 0 && index < _games.Count)
                _ = LoadFanArtAsync(_games[index].FanArtPath);
        }

        private static string ValueOrUnknown(string? value, string fallback) =>
            string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();

        private void PlayButton_Click(object sender, RoutedEventArgs e)
        {
            if (_disposed || _games.Count == 0)
                return;

            var selectedGame = _games[WheelControl.GetSelectedIndex()];
            if (_launcher != null && selectedGame != null)
            {
                if (!_launcher.LaunchGame(selectedGame))
                {
                    MessageBox.Show($"Arcadia could not start {selectedGame.Title}. {_launcher.LastLaunchError ?? "Check its launch settings and file paths."}",
                        "Launch Failed", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
        }

        public bool HandleAction(FrontendAction action)
        {
            if (_disposed) return false;
            switch (action)
            {
                case FrontendAction.NavigateUp:
                    WheelControl.MovePrevious();
                    return true;
                case FrontendAction.NavigateDown:
                    WheelControl.MoveNext();
                    return true;
                case FrontendAction.NavigateLeft when IsHorizontalWheel:
                    WheelControl.MovePrevious();
                    return true;
                case FrontendAction.NavigateRight when IsHorizontalWheel:
                    WheelControl.MoveNext();
                    return true;
                case FrontendAction.Launch:
                    TriggerPlay();
                    return true;
                default:
                    return false;
            }
        }

        private void UserControl_KeyDown(object sender, KeyEventArgs e)
        {
            if (_disposed || !_keyboardInputEnabled) return;
            NotifyUserActivity();
            var binding = _inputProfile.Resolve(InputDeviceKind.Keyboard, e.Key.ToString(), "keyboard");
            if (binding != null && HandleAction(binding.Action)) e.Handled = true;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _attractTimer.Stop();
            _previewCancellation?.Cancel();
            _previewCancellation?.Dispose();
            _previewCancellation = null;
            Interlocked.Increment(ref _previewRequestId);
            Interlocked.Increment(ref _themeBackgroundRequestId);
            StopVideoPreview();
            WheelControl.GameSelected -= WheelControl_GameSelected;
            WheelControl.Dispose();
        }

    }
}
