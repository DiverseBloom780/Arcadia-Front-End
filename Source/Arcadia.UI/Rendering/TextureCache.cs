using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SharpDX;
using SharpDX.Direct3D11;
using SharpDX.DXGI;
using Device = SharpDX.Direct3D11.Device;

namespace Arcadia.UI.Rendering;

/// <summary>Asynchronously decodes artwork on CPU workers and uploads/owns GPU resources on the render thread.</summary>
public sealed class TextureCache : IDisposable
{
    private sealed class CachedTexture : IDisposable
    {
        public ShaderResourceView View { get; }
        public int Width { get; }
        public int Height { get; }
        public CachedTexture(ShaderResourceView view, int width, int height) { View = view; Width = width; Height = height; }
        public void Dispose() => View.Dispose();
    }

    private sealed record DecodedTexture(string Path, int Width, int Height, byte[]? Pixels, Exception? Error);

    private readonly Device _device;
    private readonly long _maximumBytes;
    private readonly int _maximumDimension;
    private readonly ResourceCacheBudget<string, CachedTexture> _loaded;
    private readonly ConcurrentDictionary<string, byte> _pending = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<Task, byte> _decodeTasks = new();
    private readonly ConcurrentQueue<DecodedTexture> _decoded = new();
    private readonly SemaphoreSlim _decodeSlots = new(2, 2);
    private readonly CancellationTokenSource _shutdown = new();
    private readonly ShaderResourceView _placeholder;
    private volatile bool _disposed;

    public long MaximumBytes => _maximumBytes;
    public long LoadedBytes => _loaded.UsedBytes;
    public int LoadedCount => _loaded.Count;
    public int PendingCount => _pending.Count;
    public event Action<Exception>? ArtworkLoadFailed;

    public TextureCache(Device device, long maximumBytes, int maximumDimension = 1024)
    {
        _device = device ?? throw new ArgumentNullException(nameof(device));
        _maximumBytes = Math.Max(64L * 1024 * 1024, maximumBytes);
        _maximumDimension = Math.Clamp(maximumDimension, 128, 4096);
        _loaded = new ResourceCacheBudget<string, CachedTexture>(_maximumBytes, StringComparer.OrdinalIgnoreCase);
        _placeholder = CreateSolidTexture(unchecked((int)0xFF332A20));
    }

    /// <summary>Returns a cached view or the generated placeholder, scheduling disk decode without blocking the render thread.</summary>
    public ShaderResourceView? GetTexture(string? path)
    {
        if (_disposed || string.IsNullOrWhiteSpace(path)) return _placeholder;
        string fullPath;
        try { fullPath = Path.GetFullPath(path); }
        catch { return _placeholder; }

        if (_loaded.TryGet(fullPath, out var texture)) return texture?.View;

        if (File.Exists(fullPath) && _pending.TryAdd(fullPath, 0))
        {
            var task = DecodeAsync(fullPath);
            _decodeTasks.TryAdd(task, 0);
            _ = task.ContinueWith(completed => _decodeTasks.TryRemove(completed, out _), TaskScheduler.Default);
        }
        return _placeholder;
    }

    /// <summary>Uploads completed decodes on the render thread. Call once per frame before drawing.</summary>
    public void DrainCompletedDecodes()
    {
        if (_disposed) return;
        while (_decoded.TryDequeue(out var result))
        {
            _pending.TryRemove(result.Path, out _);
            if (result.Error != null)
            {
                ArtworkLoadFailed?.Invoke(result.Error);
                continue;
            }
            if (result.Pixels == null || result.Width <= 0 || result.Height <= 0) continue;

            long bytes = (long)result.Width * result.Height * 4;
            if (bytes > _maximumBytes) continue;
            try
            {
                var resource = CreateTexture(result.Width, result.Height, result.Pixels);
                var view = new ShaderResourceView(_device, resource);
                resource.Dispose();
                if (!_loaded.TryAdd(result.Path, new CachedTexture(view, result.Width, result.Height), bytes)) view.Dispose();
            }
            catch (Exception ex)
            {
                ArtworkLoadFailed?.Invoke(ex);
            }
        }
    }

    public void Clear()
    {
        if (_disposed) return;
        _loaded.Clear();
    }

    public bool TryGetDimensions(string? path, out int width, out int height)
    {
        width = height = 0;
        if (_disposed || string.IsNullOrWhiteSpace(path)) return false;
        string fullPath;
        try { fullPath = Path.GetFullPath(path); }
        catch { return false; }
        if (!_loaded.TryGet(fullPath, out var texture) || texture == null) return false;
        width = texture.Width;
        height = texture.Height;
        return true;
    }

    private async Task DecodeAsync(string path)
    {
        bool acquired = false;
        try
        {
            await _decodeSlots.WaitAsync(_shutdown.Token).ConfigureAwait(false);
            acquired = true;
            var result = await Task.Run(() => Decode(path), _shutdown.Token).ConfigureAwait(false);
            if (!_disposed && !_shutdown.IsCancellationRequested) _decoded.Enqueue(result);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (!_disposed && !_shutdown.IsCancellationRequested)
                _decoded.Enqueue(new DecodedTexture(path, 0, 0, null, ex));
        }
        finally
        {
            _pending.TryRemove(path, out _);
            if (acquired) _decodeSlots.Release();
        }
    }

    private DecodedTexture Decode(string path)
    {
        try
        {
            if (!File.Exists(path)) return new DecodedTexture(path, 0, 0, null, null);

            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            image.UriSource = new Uri(path, UriKind.Absolute);
            var metadata = BitmapDecoder.Create(new Uri(path, UriKind.Absolute), BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnDemand).Frames[0];
            if (metadata.PixelWidth >= metadata.PixelHeight) image.DecodePixelWidth = _maximumDimension;
            else image.DecodePixelHeight = _maximumDimension;
            image.EndInit();
            image.Freeze();

            var converted = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
            converted.Freeze();
            int width = converted.PixelWidth;
            int height = converted.PixelHeight;
            var pixels = new byte[checked(width * height * 4)];
            converted.CopyPixels(pixels, width * 4, 0);
            return new DecodedTexture(path, width, height, pixels, null);
        }
        catch (Exception ex)
        {
            return new DecodedTexture(path, 0, 0, null, ex);
        }
    }

    private ShaderResourceView CreateSolidTexture(int bgra)
    {
        byte[] pixel = { (byte)bgra, (byte)(bgra >> 8), (byte)(bgra >> 16), (byte)(bgra >> 24) };
        using var texture = CreateTexture(1, 1, pixel);
        return new ShaderResourceView(_device, texture);
    }

    private Texture2D CreateTexture(int width, int height, byte[] pixels)
    {
        var description = new Texture2DDescription
        {
            Width = width,
            Height = height,
            MipLevels = 1,
            ArraySize = 1,
            Format = Format.B8G8R8A8_UNorm,
            SampleDescription = new SampleDescription(1, 0),
            Usage = ResourceUsage.Immutable,
            BindFlags = BindFlags.ShaderResource,
            CpuAccessFlags = CpuAccessFlags.None,
            OptionFlags = ResourceOptionFlags.None
        };
        var pin = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        try
        {
            return new Texture2D(_device, description, new DataRectangle(pin.AddrOfPinnedObject(), checked(width * 4)));
        }
        finally { pin.Free(); }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _shutdown.Cancel();
        try { Task.WaitAll(_decodeTasks.Keys.ToArray(), TimeSpan.FromSeconds(1)); } catch { }
        _decodeTasks.Clear();
        _loaded.Dispose();
        _placeholder.Dispose();
        while (_decoded.TryDequeue(out _)) { }
        _pending.Clear();
        _shutdown.Dispose();
    }

}
