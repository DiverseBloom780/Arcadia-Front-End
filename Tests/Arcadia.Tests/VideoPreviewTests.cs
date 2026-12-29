using System;
using System.IO;
using System.Linq;
using Arcadia.Core.Services;

namespace Arcadia.Tests;

public sealed class VideoPreviewTests
{
    [Fact]
    public void PreviewPolicyRequiresEnablementFileAndElapsedDelay()
    {
        Assert.True(VideoPreviewPolicy.ShouldLoadVideo(true, "preview.mp4", true, true));
        Assert.False(VideoPreviewPolicy.ShouldLoadVideo(false, "preview.mp4", true, true));
        Assert.False(VideoPreviewPolicy.ShouldLoadVideo(true, "", true, true));
        Assert.False(VideoPreviewPolicy.ShouldLoadVideo(true, "preview.mp4", false, true));
        Assert.False(VideoPreviewPolicy.ShouldLoadVideo(true, "preview.mp4", true, false));
        Assert.Equal(TimeSpan.FromMilliseconds(10000), VideoPreviewPolicy.PreviewDelay(99999));
        Assert.Equal(0.0, VideoPreviewPolicy.ClampVolume(-1));
        Assert.Equal(1.0, VideoPreviewPolicy.ClampVolume(5));
        Assert.Equal(0.5, VideoPreviewPolicy.ClampVolume(double.NaN));
    }

    [Fact]
    public void IdleTrackerAndAttractScheduleUseConfiguredBounds()
    {
        var start = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var tracker = new IdleActivityTracker(start);

        Assert.False(tracker.IsIdle(start.AddSeconds(59), 60));
        Assert.True(tracker.IsIdle(start.AddSeconds(60), 60));
        tracker.Touch(start.AddSeconds(30));
        Assert.Equal(start.AddSeconds(30), tracker.LastActivity);
        Assert.True(tracker.IsIdle(start.AddSeconds(90), 60));

        Assert.False(VideoPreviewPolicy.IsAttractAdvanceDue(start, start.AddSeconds(7), 8));
        Assert.True(VideoPreviewPolicy.IsAttractAdvanceDue(start, start.AddSeconds(8), 8));
        Assert.Equal(1, VideoPreviewPolicy.NextGameIndex(0, 3));
        Assert.Equal(0, VideoPreviewPolicy.NextGameIndex(2, 3));
        Assert.Equal(-1, VideoPreviewPolicy.NextGameIndex(0, 0));
    }

    [Fact]
    public void AttractPolicyHasNoGameLaunchOperation()
    {
        Assert.DoesNotContain(typeof(VideoPreviewPolicy).GetMethods(),
            method => method.Name.Contains("Launch", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void SettingsClampVideoAndAttractValuesAndPreserveOtherSettings()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        File.WriteAllText(path, """
            {
              "General": { "ApplicationName": "Owner Arcadia" },
              "UI": {
                "VideoPreviewsEnabled": true,
                "VideoPreviewDelayMs": 99999,
                "VideoPreviewVolume": 5,
                "AttractModeEnabled": true,
                "AttractIdleSeconds": 1,
                "AttractIntervalSeconds": 999
              }
            }
            """);

        var manager = new SettingsManager(path);

        Assert.Equal("Owner Arcadia", manager.Settings.General.ApplicationName);
        Assert.True(manager.Settings.UI.VideoPreviewsEnabled);
        Assert.Equal(10000, manager.Settings.UI.VideoPreviewDelayMs);
        Assert.Equal(1.0, manager.Settings.UI.VideoPreviewVolume);
        Assert.True(manager.Settings.UI.AttractModeEnabled);
        Assert.Equal(10, manager.Settings.UI.AttractIdleSeconds);
        Assert.Equal(120, manager.Settings.UI.AttractIntervalSeconds);
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ArcadiaVideoTests", Guid.NewGuid().ToString("N"));
        public TemporaryDirectory() => Directory.CreateDirectory(Path);
        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
