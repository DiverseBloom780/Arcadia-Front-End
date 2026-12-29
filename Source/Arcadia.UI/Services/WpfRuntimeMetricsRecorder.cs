using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Media;
using Arcadia.Core.Services;
using Arcadia.UI.Controls;

namespace Arcadia.UI.Services;

/// <summary>Test-mode-only WPF frame/startup sampler. It does not change rendering behavior.</summary>
public sealed class WpfRuntimeMetricsRecorder : IDisposable
{
    private readonly ApplicationDataPaths _paths;
    private readonly DateTime _processStartTime;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly List<double> _frameIntervalsMs = new();
    private readonly List<(double ElapsedMs, int ResultCount)> _searchSamples = new();
    private readonly List<double> _d3dFrameIntervalsMs = new();
    private long _previousFrameTicks;
    private double? _windowRenderedMs;
    private double? _firstWheelReadyMs;
    private (int Total, int Realized)? _diagnosticItems;
    private string _d3dStatus = "not_requested";
    private string? _d3dAdapter;
    private string? _d3dFeatureLevel;
    private string? _d3dError;
    private long _d3dDedicatedMemoryBytes;
    private double _d3dFps;
    private bool _disposed;

    public WpfRuntimeMetricsRecorder(ApplicationDataPaths paths)
    {
        if (!paths.IsTestMode) throw new InvalidOperationException("WPF runtime metrics can only write inside test mode.");
        _paths = paths;
        _paths.ValidateIsolation();
        _processStartTime = Process.GetCurrentProcess().StartTime;
        CompositionTarget.Rendering += OnRendering;
    }

    public void MarkWindowRendered() => _windowRenderedMs ??= GetElapsedSinceProcessStartMs();
    public void MarkFirstWheelReady() => _firstWheelReadyMs ??= GetElapsedSinceProcessStartMs();
    public void RecordSearchCompleted(double elapsedMs, int resultCount) => _searchSamples.Add((elapsedMs, resultCount));
    public void RecordDiagnosticVirtualization(int totalItems, int realizedItems) => _diagnosticItems = (totalItems, realizedItems);
    public void RecordD3DStatus(string status, string? adapter, string? featureLevel, long dedicatedMemoryBytes, string? error)
    {
        _d3dStatus = status;
        _d3dAdapter = adapter;
        _d3dFeatureLevel = featureLevel;
        _d3dDedicatedMemoryBytes = dedicatedMemoryBytes;
        _d3dError = error;
    }
    public void RecordD3DFrame(RenderFrameInfo frame, double framesPerSecond)
    {
        _d3dFrameIntervalsMs.Add(frame.DeltaSeconds * 1000d);
        if (framesPerSecond > 0) _d3dFps = framesPerSecond;
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        long now = _clock.ElapsedTicks;
        if (_previousFrameTicks != 0)
            _frameIntervalsMs.Add((now - _previousFrameTicks) * 1000d / Stopwatch.Frequency);
        _previousFrameTicks = now;
    }

    private double GetElapsedSinceProcessStartMs() =>
        Math.Max(0, (DateTime.UtcNow - _processStartTime.ToUniversalTime()).TotalMilliseconds);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        CompositionTarget.Rendering -= OnRendering;
        _paths.ValidateIsolation();
        Directory.CreateDirectory(_paths.LogDirectory);

        var ordered = _frameIntervalsMs.OrderBy(value => value).ToArray();
        var searchOrdered = _searchSamples.Select(sample => sample.ElapsedMs).OrderBy(value => value).ToArray();
        var d3dOrdered = _d3dFrameIntervalsMs.OrderBy(value => value).ToArray();
        string summaryPath = Path.Combine(_paths.LogDirectory, "wpf-runtime-metrics.txt");
        string framesPath = Path.Combine(_paths.LogDirectory, "wpf-frame-intervals.csv");
        File.WriteAllText(summaryPath, string.Join(Environment.NewLine, new[]
        {
            $"process_to_first_window_rendered_ms={Format(_windowRenderedMs)}",
            $"process_to_first_wheel_ready_ms={Format(_firstWheelReadyMs)}",
            $"observed_frame_intervals={ordered.Length}",
            $"frame_interval_p50_ms={Percentile(ordered, 0.50)}",
            $"frame_interval_p95_ms={Percentile(ordered, 0.95)}",
            $"frame_interval_p99_ms={Percentile(ordered, 0.99)}",
            $"intervals_over_33_3ms={ordered.Count(value => value > 33.3)}",
            $"intervals_over_50ms={ordered.Count(value => value > 50)}",
            $"search_updates_observed={searchOrdered.Length}",
            $"search_update_p50_ms={Percentile(searchOrdered, 0.50)}",
            $"search_update_p95_ms={Percentile(searchOrdered, 0.95)}",
            $"search_update_max_ms={(searchOrdered.Length == 0 ? "not_observed" : searchOrdered[^1].ToString("F3", CultureInfo.InvariantCulture))}",
            $"search_result_count_last={(_searchSamples.Count == 0 ? "not_observed" : _searchSamples[^1].ResultCount.ToString(CultureInfo.InvariantCulture))}",
            $"smart_wizard_diagnostic_items={(_diagnosticItems.HasValue ? _diagnosticItems.Value.Total.ToString(CultureInfo.InvariantCulture) : "not_observed")}",
            $"smart_wizard_realized_list_items={(_diagnosticItems.HasValue ? _diagnosticItems.Value.Realized.ToString(CultureInfo.InvariantCulture) : "not_observed")}",
            $"d3d_status={_d3dStatus}",
            $"d3d_adapter={_d3dAdapter ?? "not_observed"}",
            $"d3d_feature_level={_d3dFeatureLevel ?? "not_observed"}",
            $"d3d_dedicated_video_memory_bytes={_d3dDedicatedMemoryBytes}",
            $"d3d_observed_frames={d3dOrdered.Length}",
            $"d3d_fps_last={_d3dFps.ToString("F2", CultureInfo.InvariantCulture)}",
            $"d3d_frame_p95_ms={Percentile(d3dOrdered, 0.95)}",
            $"d3d_error={_d3dError ?? "none"}",
            "note=Frame intervals are CompositionTarget.Rendering callbacks, not presented-GPU frames."
        }) + Environment.NewLine);
        File.WriteAllText(framesPath, "frame_interval_ms" + Environment.NewLine +
            string.Join(Environment.NewLine, _frameIntervalsMs.Select(value => value.ToString("F3", CultureInfo.InvariantCulture))));
    }

    private static string Format(double? value) => value?.ToString("F1", CultureInfo.InvariantCulture) ?? "not_observed";

    private static string Percentile(double[] ordered, double percentile)
    {
        if (ordered.Length == 0) return "not_observed";
        int index = Math.Clamp((int)Math.Ceiling(percentile * ordered.Length) - 1, 0, ordered.Length - 1);
        return ordered[index].ToString("F3", CultureInfo.InvariantCulture);
    }
}
