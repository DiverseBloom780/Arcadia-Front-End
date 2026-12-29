using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows.Forms;
using SharpDX;
using SharpDX.Direct3D;
using SharpDX.Direct3D11;
using SharpDX.DXGI;
using Device = SharpDX.Direct3D11.Device;

namespace Arcadia.UI.Controls;

public readonly record struct RenderFrameInfo(int Width, int Height, double DeltaSeconds, string? AdapterName, long DedicatedVideoMemoryBytes);

/// <summary>A UI-thread-owned Direct3D11 swap-chain surface hosted by WPF WindowsFormsHost.</summary>
public sealed class D3D11Host : Control
{
    private readonly Timer _renderTimer;
    private Texture2D? _backBuffer;
    private long _frameWindowStart;
    private int _framesInWindow;
    private bool _failed;

    public Device? Device { get; private set; }
    public DeviceContext? Context { get; private set; }
    public SwapChain? SwapChain { get; private set; }
    public RenderTargetView? RenderTargetView { get; private set; }
    public string? AdapterName { get; private set; }
    public long DedicatedVideoMemoryBytes { get; private set; }
    public FeatureLevel? FeatureLevel { get; private set; }
    public string? LastError { get; private set; }
    public double LastFrameMilliseconds { get; private set; }
    public double FramesPerSecond { get; private set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int TargetFrameRate { get; set; } = 60;

    public event Action<Device>? DeviceInitialized;
    public event Action? DeviceDisposing;
    public event Action<DeviceContext, RenderFrameInfo>? RenderFrame;
    public event Action<Exception>? InitializationFailed;
    public event Action<Exception>? RenderFailed;

    public D3D11Host()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.Opaque | ControlStyles.UserPaint, true);
        _renderTimer = new Timer { Interval = 16 };
        _renderTimer.Tick += (_, _) => Render();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        InitializeD3D11();
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        _renderTimer.Stop();
        CleanupD3D11();
        base.OnHandleDestroyed(e);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (Device == null || SwapChain == null || ClientSize.Width <= 0 || ClientSize.Height <= 0 || _failed)
            return;

        try
        {
            Context?.OutputMerger.SetRenderTargets((RenderTargetView?)null);
            RenderTargetView?.Dispose();
            RenderTargetView = null;
            _backBuffer?.Dispose();
            _backBuffer = null;
            SwapChain.ResizeBuffers(1, ClientSize.Width, ClientSize.Height, Format.B8G8R8A8_UNorm, SwapChainFlags.None);
            CreateBackBuffer();
        }
        catch (Exception ex)
        {
            Fail(ex, initialization: false);
        }
    }

    private void InitializeD3D11()
    {
        if (!IsHandleCreated || _failed || Device != null)
            return;

        try
        {
            int width = Math.Max(ClientSize.Width, 1);
            int height = Math.Max(ClientSize.Height, 1);
            var description = new SwapChainDescription
            {
                BufferCount = 2,
                ModeDescription = new ModeDescription(width, height, new Rational(0, 1), Format.B8G8R8A8_UNorm),
                IsWindowed = true,
                OutputHandle = Handle,
                SampleDescription = new SampleDescription(1, 0),
                SwapEffect = SwapEffect.Discard,
                Usage = Usage.RenderTargetOutput
            };

            Device.CreateWithSwapChain(DriverType.Hardware, DeviceCreationFlags.BgraSupport, description, out var device, out var swapChain);
            Device = device;
            SwapChain = swapChain;
            Context = device.ImmediateContext;
            FeatureLevel = device.FeatureLevel;

            using (var factory = swapChain.GetParent<Factory>())
            {
                factory.MakeWindowAssociation(Handle, WindowAssociationFlags.IgnoreAll);
                using var adapter = factory.GetAdapter(0);
                var adapterDescription = adapter.Description;
                AdapterName = adapterDescription.Description?.TrimEnd('\0');
                DedicatedVideoMemoryBytes = Math.Max(0, (long)adapterDescription.DedicatedVideoMemory);
            }

            Context.Rasterizer.SetViewport(new Viewport(0, 0, width, height));
            CreateBackBuffer();
            LastError = null;
            DeviceInitialized?.Invoke(device);
            _renderTimer.Interval = Math.Clamp((int)Math.Round(1000.0 / Math.Clamp(TargetFrameRate, 30, 144)), 7, 34);
            _frameWindowStart = Stopwatch.GetTimestamp();
            _renderTimer.Start();
        }
        catch (Exception ex)
        {
            Fail(ex, initialization: true);
        }
    }

    private void CreateBackBuffer()
    {
        if (Device == null || SwapChain == null || Context == null)
            return;
        _backBuffer = Texture2D.FromSwapChain<Texture2D>(SwapChain, 0);
        RenderTargetView = new RenderTargetView(Device, _backBuffer);
        Context.Rasterizer.SetViewport(new Viewport(0, 0, Math.Max(ClientSize.Width, 1), Math.Max(ClientSize.Height, 1)));
    }

    private void CleanupD3D11()
    {
        if (Device != null)
        {
            try { DeviceDisposing?.Invoke(); }
            catch (Exception ex) { LastError ??= ex.Message; }
        }
        try { Context?.OutputMerger.SetRenderTargets((RenderTargetView?)null); } catch { }
        RenderTargetView?.Dispose();
        RenderTargetView = null;
        _backBuffer?.Dispose();
        _backBuffer = null;
        try { Context?.ClearState(); } catch { }
        try { Context?.Flush(); } catch { }
        Context?.Dispose();
        Context = null;
        SwapChain?.Dispose();
        SwapChain = null;
        Device?.Dispose();
        Device = null;
        AdapterName = null;
        DedicatedVideoMemoryBytes = 0;
        FeatureLevel = null;
    }

    public void Render()
    {
        if (Device == null || RenderTargetView == null || Context == null || SwapChain == null || _failed || IsDisposed)
            return;

        var start = Stopwatch.GetTimestamp();
        try
        {
            double deltaSeconds = _lastFrameTimestamp == 0 ? 1.0 / Math.Clamp(TargetFrameRate, 30, 144) : Stopwatch.GetElapsedTime(_lastFrameTimestamp, start).TotalSeconds;
            _lastFrameTimestamp = start;
            Context.OutputMerger.SetRenderTargets(RenderTargetView);
            Context.ClearRenderTargetView(RenderTargetView, new Color4(0.025f, 0.035f, 0.055f, 1.0f));
            RenderFrame?.Invoke(Context, new RenderFrameInfo(ClientSize.Width, ClientSize.Height, deltaSeconds, AdapterName, DedicatedVideoMemoryBytes));
            SwapChain.Present(1, PresentFlags.None);
            LastFrameMilliseconds = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            UpdateFrameRate();
        }
        catch (Exception ex)
        {
            Fail(ex, initialization: false);
        }
    }

    private void UpdateFrameRate()
    {
        _framesInWindow++;
        var now = Stopwatch.GetTimestamp();
        var elapsed = Stopwatch.GetElapsedTime(_frameWindowStart, now).TotalSeconds;
        if (elapsed < 1.0) return;
        FramesPerSecond = _framesInWindow / elapsed;
        _framesInWindow = 0;
        _frameWindowStart = now;
    }

    private long _lastFrameTimestamp;

    private void Fail(Exception exception, bool initialization)
    {
        _failed = true;
        _renderTimer.Stop();
        LastError = exception.Message;
        CleanupD3D11();
        if (initialization) InitializationFailed?.Invoke(exception);
        else RenderFailed?.Invoke(exception);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _renderTimer.Stop();
            _renderTimer.Dispose();
            CleanupD3D11();
        }
        base.Dispose(disposing);
    }
}
