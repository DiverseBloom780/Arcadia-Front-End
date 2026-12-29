using System;

namespace Arcadia.Core.Services;

/// <summary>Pure decisions used by the WPF media host. No media is decoded here.</summary>
public static class VideoPreviewPolicy
{
    public static bool ShouldLoadVideo(bool enabled, string? path, bool fileExists, bool delayElapsed) =>
        enabled && !string.IsNullOrWhiteSpace(path) && fileExists && delayElapsed;

    public static bool ShouldShowImageFallback(bool imageExists, bool videoPlaying) =>
        imageExists || !videoPlaying;

    public static double ClampVolume(double value) =>
        double.IsFinite(value) ? Math.Clamp(value, 0.0, 1.0) : 0.5;

    public static TimeSpan PreviewDelay(int milliseconds) =>
        TimeSpan.FromMilliseconds(Math.Clamp(milliseconds, 0, 10000));

    public static bool IsAttractIdle(DateTimeOffset lastActivity, DateTimeOffset now, int idleSeconds) =>
        now >= lastActivity && (now - lastActivity).TotalSeconds >= Math.Clamp(idleSeconds, 10, 3600);

    public static bool IsAttractAdvanceDue(DateTimeOffset lastAdvance, DateTimeOffset now, int intervalSeconds) =>
        now >= lastAdvance && (now - lastAdvance).TotalSeconds >= Math.Clamp(intervalSeconds, 2, 120);

    public static int NextGameIndex(int current, int count) =>
        count <= 0 ? -1 : (Math.Clamp(current, 0, count - 1) + 1) % count;
}

/// <summary>Tracks activity without a timer. The caller supplies timestamps.</summary>
public sealed class IdleActivityTracker
{
    private DateTimeOffset _lastActivity;

    public IdleActivityTracker(DateTimeOffset lastActivity) => _lastActivity = lastActivity;

    public DateTimeOffset LastActivity => _lastActivity;

    public void Touch(DateTimeOffset now) => _lastActivity = now;

    public TimeSpan IdleFor(DateTimeOffset now) => now >= _lastActivity ? now - _lastActivity : TimeSpan.Zero;

    public bool IsIdle(DateTimeOffset now, int idleSeconds) =>
        VideoPreviewPolicy.IsAttractIdle(_lastActivity, now, idleSeconds);
}
