using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms.Integration;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Arcadia.Core;
using Arcadia.Core.Models;
using Arcadia.UI.Rendering;
using ArcadiaRenderer = Arcadia.UI.Rendering.WheelRenderer;

namespace Arcadia.UI.Controls;

public partial class GameWheelControl : UserControl, IDisposable
{
    private const int VisibleRadius = 5;
    private List<Game> _games = new();
    private readonly Dictionary<int, Border> _visibleCards = new();
    private readonly Dictionary<Border, CancellationTokenSource> _artworkRequests = new();
    private readonly SemaphoreSlim _artworkDecodeSlots = new(2, 2);
    private int _selectedIndex;
    private WheelMode _currentMode = WheelMode.Angled;
    private double _animationDurationMs = 250;
    private double _animationSpeed = 1.0;
    private WindowsFormsHost? _formsHost;
    private D3D11Host? _d3dHost;
    private TextureCache? _textureCache;
    private ArcadiaRenderer? _d3dRenderer;
    private bool _requestedD3D11;
    private bool _changingRenderer;
    private int _targetFrameRate = 60;
    private int _textureBudgetMb = 256;
    private bool _adaptiveQuality = true;
    private RenderingQuality _quality = RenderingQuality.Balanced;
    private Arcadia.Core.WheelRenderer.LayoutOptions _themeOptions = new();
    private Color _accentColor = Color.FromRgb(0, 217, 255);
    private FontFamily _themeFontFamily = new("Segoe UI");
    private Action<RenderFrameInfo, double>? _d3dFrameSample;
    private Action<string, string?, string?, long, string?>? _d3dStatusSample;
    private bool _disposed;

    public event EventHandler<Game>? GameSelected;

    public void SetRuntimeMetrics(Action<RenderFrameInfo, double>? frameSample,
        Action<string, string?, string?, long, string?>? statusSample)
    {
        _d3dFrameSample = frameSample;
        _d3dStatusSample = statusSample;
    }

    public GameWheelControl()
    {
        InitializeComponent();
        SizeChanged += (_, _) => UpdateLayoutPositions(false);
        Unloaded += (_, _) => UseWpfRenderer(null);
    }

    public void Dispose()
    {
        if (_disposed) return;
        UseWpfRenderer(null);
        _disposed = true;
        foreach (var card in _visibleCards.Values) CancelArtworkLoad(card);
        _visibleCards.Clear();
        WheelCanvas.Children.Clear();
    }

    public void LoadGames(List<Game> games)
    {
        if (_disposed) return;
        _games = games ?? new List<Game>();
        _selectedIndex = Math.Clamp(_selectedIndex, 0, Math.Max(0, _games.Count - 1));
        RefreshVisibleCards();
        UpdateLayoutPositions(false);
        _d3dRenderer?.SetGames(_games, _selectedIndex, resetAnimation: true);
        if (_games.Count > 0) GameSelected?.Invoke(this, _games[_selectedIndex]);
    }

    public void SetWheelMode(WheelMode mode)
    {
        _currentMode = mode;
        if (_d3dRenderer != null) _d3dRenderer.Mode = mode;
        UpdateLayoutPositions(false);
    }

    public void ApplyTheme(ThemeDefinition? theme)
    {
        if (_disposed || theme == null) return;
        _themeOptions = ThemeRuntimeService.ToWheelOptions(theme);
        _accentColor = ThemeRuntimeService.ParseColor(theme.AccentColor, Color.FromRgb(0, 217, 255));
        _themeFontFamily = new FontFamily(string.IsNullOrWhiteSpace(theme.FontFamily) ? "Segoe UI" : theme.FontFamily);
        double speed = double.IsFinite(theme.AnimationSpeed) ? Math.Clamp(theme.AnimationSpeed, 0.1, 3.0) : 1.0;
        double duration = double.IsFinite(theme.TransitionDurationMs) ? Math.Clamp(theme.TransitionDurationMs, 0, 2000) : 250;
        _animationSpeed = speed;
        _animationDurationMs = duration / speed;
        if (Enum.TryParse<WheelMode>(theme.Wheel?.Orientation ?? theme.WheelLayout, true, out var mode))
        {
            _currentMode = mode;
            if (_d3dRenderer != null) _d3dRenderer.Mode = mode;
        }
        if (_d3dRenderer != null)
        {
            _d3dRenderer.LayoutOptions = _themeOptions;
            _d3dRenderer.AnimationSpeed = _animationSpeed;
        }
        RefreshVisibleCards();
        UpdateLayoutPositions(false);
    }

    public void SetAnimationSpeed(double speed)
    {
        _animationSpeed = double.IsFinite(speed) ? Math.Clamp(speed, 0.1, 3.0) : 1.0;
        _animationDurationMs = 250.0 / _animationSpeed;
        if (_d3dRenderer != null) _d3dRenderer.AnimationSpeed = _animationSpeed;
    }

    public void SetExperimentalRenderer(bool enabled, int targetFrameRate = 60, int textureBudgetMb = 256,
        bool adaptiveQuality = true, string renderingQuality = "Balanced")
    {
        if (_disposed) return;
        _requestedD3D11 = enabled;
        _targetFrameRate = Math.Clamp(targetFrameRate, 30, 144);
        _textureBudgetMb = Math.Clamp(textureBudgetMb, 64, 2048);
        _adaptiveQuality = adaptiveQuality;
        _quality = Enum.TryParse<RenderingQuality>(renderingQuality, true, out var quality) ? quality : RenderingQuality.Balanced;

        if (!enabled)
        {
            UseWpfRenderer(null);
            return;
        }
        if (_d3dHost != null) return;

        try
        {
            _d3dHost = new D3D11Host { Dock = System.Windows.Forms.DockStyle.Fill, TargetFrameRate = _targetFrameRate };
            _d3dHost.DeviceInitialized += OnDeviceInitialized;
            _d3dHost.DeviceDisposing += OnDeviceDisposing;
            _d3dHost.InitializationFailed += OnD3D11Failed;
            _d3dHost.RenderFailed += OnD3D11Failed;
            _d3dHost.MouseClick += OnD3D11MouseClick;
            _formsHost = new WindowsFormsHost { Child = _d3dHost, Focusable = false };
            WheelCanvas.Visibility = Visibility.Collapsed;
            RenderSurface.Children.Insert(0, _formsHost);
            RendererStatusText.Text = "Starting experimental Direct3D11 renderer…";
            RendererStatusText.Visibility = Visibility.Visible;
            RendererStatusPopup.IsOpen = true;
        }
        catch (Exception ex)
        {
            _d3dStatusSample?.Invoke("failed", null, null, 0, ex.Message);
            UseWpfRenderer($"Direct3D11 unavailable; using WPF. {ex.Message}");
        }
    }

    private void OnDeviceInitialized(SharpDX.Direct3D11.Device device)
    {
        _textureCache?.Dispose();
        _d3dRenderer?.Dispose();
        long adapterMemory = _d3dHost?.DedicatedVideoMemoryBytes ?? 0;
        long configuredBytes = (long)_textureBudgetMb * 1024 * 1024;
        long budget = GraphicsPolicy.SelectTextureBudgetBytes(adapterMemory, _textureBudgetMb, _adaptiveQuality);
        int decodeDimension = GraphicsPolicy.SelectDecodeMaximumDimension(_quality);
        _textureCache = new TextureCache(device, Math.Min(budget, Math.Max(configuredBytes, 64L * 1024 * 1024)), decodeDimension);
        _d3dRenderer = new ArcadiaRenderer(device, _textureCache)
        {
            Mode = _currentMode,
            AnimationSpeed = _animationSpeed,
            LayoutOptions = _themeOptions
        };
        _d3dRenderer.SetGames(_games, _selectedIndex);
        var adapter = string.IsNullOrWhiteSpace(_d3dHost?.AdapterName) ? "hardware adapter" : _d3dHost.AdapterName;
        RendererStatusText.Text = $"Experimental Direct3D11 · {adapter} · {_d3dHost?.FeatureLevel}";
        _d3dStatusSample?.Invoke("initialized", adapter, _d3dHost?.FeatureLevel?.ToString(), adapterMemory, null);
        _d3dHost!.RenderFrame += RenderD3DFrame;
    }

    private void OnDeviceDisposing()
    {
        if (_d3dHost != null) _d3dHost.RenderFrame -= RenderD3DFrame;
        _d3dRenderer?.Dispose();
        _d3dRenderer = null;
        _textureCache?.Dispose();
        _textureCache = null;
    }

    private void RenderD3DFrame(SharpDX.Direct3D11.DeviceContext context, RenderFrameInfo frame)
    {
        _d3dRenderer?.Render(context, frame, _games);
        _d3dFrameSample?.Invoke(frame, _d3dHost?.FramesPerSecond ?? 0);
    }

    private void OnD3D11Failed(Exception exception)
    {
        _d3dStatusSample?.Invoke("failed", _d3dHost?.AdapterName, _d3dHost?.FeatureLevel?.ToString(),
            _d3dHost?.DedicatedVideoMemoryBytes ?? 0, exception.Message);
        Dispatcher.BeginInvoke(new Action(() => UseWpfRenderer($"Direct3D11 failed; using WPF. {exception.Message}")));
    }

    private void OnD3D11MouseClick(object? sender, System.Windows.Forms.MouseEventArgs e)
    {
        if (_games.Count == 0 || _d3dHost == null) return;
        int hit = FindNearestItem(_games, _selectedIndex, _currentMode, e.X, e.Y, _d3dHost.ClientSize.Width, _d3dHost.ClientSize.Height);
        if (hit >= 0) SelectIndex(hit);
    }

    private int FindNearestItem(IReadOnlyList<Game> games, int selectedIndex, WheelMode mode, int x, int y, int width, int height)
    {
        if (games.Count == 0 || width <= 0 || height <= 0) return -1;
        int bestIndex = -1;
        double bestDistance = double.MaxValue;
        for (int index = 0; index < games.Count; index++)
        {
            var layout = Arcadia.Core.WheelRenderer.CalculateItemLayout(index, selectedIndex, games.Count, mode, width, height, _themeOptions);
            if (layout.Opacity <= 0) continue;
            double centerX = width / 2.0 + layout.X;
            double centerY = height / 2.0 + layout.Y;
            double halfWidth = Math.Min(210, width * 0.26) * layout.Scale;
            double halfHeight = Math.Min(95, height * 0.11) * layout.Scale;
            if (Math.Abs(x - centerX) > halfWidth || Math.Abs(y - centerY) > halfHeight) continue;
            double distance = Math.Pow((x - centerX) / Math.Max(1, halfWidth), 2) + Math.Pow((y - centerY) / Math.Max(1, halfHeight), 2);
            if (distance < bestDistance) { bestDistance = distance; bestIndex = index; }
        }
        return bestIndex;
    }

    private void UseWpfRenderer(string? reason)
    {
        if (_changingRenderer) return;
        _changingRenderer = true;
        try
        {
            if (_d3dHost != null)
            {
                _d3dHost.DeviceInitialized -= OnDeviceInitialized;
                _d3dHost.DeviceDisposing -= OnDeviceDisposing;
                _d3dHost.InitializationFailed -= OnD3D11Failed;
                _d3dHost.RenderFailed -= OnD3D11Failed;
                _d3dHost.RenderFrame -= RenderD3DFrame;
                _d3dHost.MouseClick -= OnD3D11MouseClick;
            }
            _d3dRenderer?.Dispose();
            _d3dRenderer = null;
            _textureCache?.Dispose();
            _textureCache = null;
            if (_formsHost != null) RenderSurface.Children.Remove(_formsHost);
            _formsHost?.Dispose();
            _formsHost = null;
            _d3dHost = null;
            WheelCanvas.Visibility = Visibility.Visible;
            RendererStatusText.Visibility = _requestedD3D11 || reason != null ? Visibility.Visible : Visibility.Collapsed;
            RendererStatusText.Text = reason ?? "Direct3D11 unavailable; using WPF.";
            RendererStatusPopup.IsOpen = RendererStatusText.Visibility == Visibility.Visible;
            UpdateLayoutPositions(false);
        }
        finally { _changingRenderer = false; }
    }

    public void MoveNext() => SelectRelative(1);
    public void MovePrevious() => SelectRelative(-1);

    private void SelectRelative(int delta)
    {
        if (_games.Count == 0) return;
        _selectedIndex = (_selectedIndex + delta + _games.Count) % _games.Count;
        SelectionChanged();
    }

    public int GetSelectedIndex() => _selectedIndex;

    public void SelectIndex(int index)
    {
        if (index < 0 || index >= _games.Count) return;
        _selectedIndex = index;
        SelectionChanged();
    }

    private void SelectionChanged()
    {
        if (_disposed) return;
        RefreshVisibleCards();
        UpdateLayoutPositions(true);
        _d3dRenderer?.SetGames(_games, _selectedIndex);
        GameSelected?.Invoke(this, _games[_selectedIndex]);
    }

    public void RefreshMedia()
    {
        if (_disposed) return;
        foreach (var card in _visibleCards.Values)
        {
            CancelArtworkLoad(card);
            WheelCanvas.Children.Remove(card);
        }
        _visibleCards.Clear();
        RefreshVisibleCards();
        UpdateLayoutPositions(false);
    }

    private void RefreshVisibleCards()
    {
        if (_disposed) return;
        var needed = new HashSet<int>();
        if (_games.Count > 0)
            for (int offset = -VisibleRadius; offset <= VisibleRadius; offset++)
                needed.Add((_selectedIndex + offset + _games.Count) % _games.Count);

        foreach (var index in _visibleCards.Keys.Where(index => !needed.Contains(index)).ToArray())
        {
            CancelArtworkLoad(_visibleCards[index]);
            WheelCanvas.Children.Remove(_visibleCards[index]);
            _visibleCards.Remove(index);
        }
        foreach (int index in needed)
        {
            if (_visibleCards.ContainsKey(index)) continue;
            var card = CreateCard(_games[index], index);
            _visibleCards.Add(index, card);
            WheelCanvas.Children.Add(card);
        }
    }

    private Border CreateCard(Game game, int index)
    {
        var card = new Border
        {
            Width = 300,
            Height = 100,
            Background = new SolidColorBrush(Color.FromArgb(200, 20, 20, 25)),
            CornerRadius = new CornerRadius(8),
            BorderBrush = new SolidColorBrush(Color.FromArgb(100, 0, 217, 255)),
            BorderThickness = new Thickness(1),
            RenderTransformOrigin = new Point(0.5, 0.5),
            Cursor = Cursors.Hand,
            Tag = index,
            Effect = new System.Windows.Media.Effects.DropShadowEffect
            {
                Color = Colors.Black, Direction = 270, ShadowDepth = 5, BlurRadius = 15, Opacity = 0.5
            }
        };

        var content = new Grid();
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(82) });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var placeholder = new Border { Background = new SolidColorBrush(Color.FromArgb(255, 18, 38, 50)), Margin = new Thickness(7), CornerRadius = new CornerRadius(4) };
        placeholder.Child = new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(game.Platform) ? "AR" : new string(game.Platform.Where(char.IsLetterOrDigit).Take(3).ToArray()).ToUpperInvariant(),
            Foreground = new SolidColorBrush(_accentColor), FontSize = 18, FontWeight = FontWeights.Bold, FontFamily = _themeFontFamily,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center
        };
        Grid.SetColumn(placeholder, 0);
        content.Children.Add(placeholder);

        string artworkPath = !string.IsNullOrWhiteSpace(game.LogoPath) ? game.LogoPath : game.BoxArtPath;
        if (!string.IsNullOrWhiteSpace(artworkPath))
        {
            var image = new Image { Stretch = Stretch.Uniform, Margin = new Thickness(8), IsHitTestVisible = false };
            Grid.SetColumn(image, 0);
            content.Children.Add(image);
            LoadArtworkAsync(artworkPath, index, card, image);
        }

        var title = new TextBlock
        {
            Text = game.Title, Foreground = Brushes.White, FontSize = 20, FontWeight = FontWeights.Bold, FontFamily = _themeFontFamily,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Margin = new Thickness(10)
        };
        Grid.SetColumn(title, 1);
        content.Children.Add(title);
        card.Child = content;
        card.MouseLeftButtonUp += GameCard_MouseLeftButtonUp;
        var transforms = new TransformGroup();
        transforms.Children.Add(new ScaleTransform());
        transforms.Children.Add(new TranslateTransform());
        card.RenderTransform = transforms;
        return card;
    }

    private void LoadArtworkAsync(string path, int index, Border card, Image image)
    {
        var cancellation = new CancellationTokenSource();
        _artworkRequests[card] = cancellation;
        _ = LoadArtworkCoreAsync(path, index, card, image, cancellation);
    }

    private async Task LoadArtworkCoreAsync(string path, int index, Border card, Image image, CancellationTokenSource cancellation)
    {
        BitmapSource? decoded = null;
        bool acquired = false;
        try
        {
            await _artworkDecodeSlots.WaitAsync(cancellation.Token);
            acquired = true;
            decoded = await Task.Run(() =>
            {
                cancellation.Token.ThrowIfCancellationRequested();
                if (!File.Exists(path)) return null;
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                bitmap.UriSource = new Uri(Path.GetFullPath(path), UriKind.Absolute);
                bitmap.DecodePixelWidth = 512;
                bitmap.EndInit();
                bitmap.Freeze();
                return (BitmapSource)bitmap;
            }, cancellation.Token);
        }
        catch (OperationCanceledException) { }
        catch { }
        finally
        {
            if (acquired) _artworkDecodeSlots.Release();
            if (_artworkRequests.TryGetValue(card, out var active) && ReferenceEquals(active, cancellation))
                _artworkRequests.Remove(card);
            cancellation.Dispose();
        }

        if (!_disposed && !cancellation.IsCancellationRequested && decoded != null && _visibleCards.TryGetValue(index, out var current) && ReferenceEquals(current, card))
            image.Source = decoded;
    }

    private void CancelArtworkLoad(Border card)
    {
        if (_artworkRequests.TryGetValue(card, out var cancellation)) cancellation.Cancel();
    }

    private void GameCard_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Border card || card.Tag is not int index || index < 0 || index >= _games.Count) return;
        _selectedIndex = index;
        SelectionChanged();
        e.Handled = true;
    }

    private void UpdateLayoutPositions(bool animate)
    {
        if (_games.Count == 0 || ActualWidth <= 0 || ActualHeight <= 0) return;
        foreach (var pair in _visibleCards)
        {
            int index = pair.Key;
            var element = pair.Value;
            var layout = Arcadia.Core.WheelRenderer.CalculateItemLayout(index, _selectedIndex, _games.Count,
                _currentMode, ActualWidth, ActualHeight, _themeOptions);
            Canvas.SetLeft(element, ActualWidth / 2 - element.Width / 2);
            Canvas.SetTop(element, ActualHeight / 2 - element.Height / 2);
            var group = (TransformGroup)element.RenderTransform;
            var scale = (ScaleTransform)group.Children[0];
            var translate = (TranslateTransform)group.Children[1];
            Canvas.SetZIndex(element, layout.ZIndex);

            if (animate)
            {
                var easing = new ExponentialEase { EasingMode = EasingMode.EaseOut, Exponent = 4 };
                var duration = TimeSpan.FromMilliseconds(_animationDurationMs);
                translate.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(layout.X, duration) { EasingFunction = easing });
                translate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(layout.Y, duration) { EasingFunction = easing });
                scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(layout.Scale, duration) { EasingFunction = easing });
                scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(layout.Scale, duration) { EasingFunction = easing });
                element.BeginAnimation(OpacityProperty, new DoubleAnimation(layout.Opacity, duration) { EasingFunction = easing });
                if (element.Effect is System.Windows.Media.Effects.DropShadowEffect glow)
                {
                    bool selected = index == _selectedIndex;
                    glow.BeginAnimation(System.Windows.Media.Effects.DropShadowEffect.BlurRadiusProperty,
                        new DoubleAnimation(selected ? 25 : 15, duration) { EasingFunction = easing });
                    glow.BeginAnimation(System.Windows.Media.Effects.DropShadowEffect.OpacityProperty,
                        new DoubleAnimation(selected ? 0.8 : 0.5, duration) { EasingFunction = easing });
                    glow.BeginAnimation(System.Windows.Media.Effects.DropShadowEffect.ColorProperty,
                        new ColorAnimation(selected ? _accentColor : Colors.Black, duration));
                }
            }
            else
            {
                translate.X = layout.X;
                translate.Y = layout.Y;
                scale.ScaleX = scale.ScaleY = layout.Scale;
                element.Opacity = layout.Opacity;
                element.BorderBrush = new SolidColorBrush(index == _selectedIndex ? Colors.White : Color.FromArgb(100, _accentColor.R, _accentColor.G, _accentColor.B));
            }
        }
    }
}
