using Arcadia.Core.Models;
using Arcadia.Core.Services;
using Arcadia.Media;
using Arcadia.SmartWizard;
using System.Diagnostics;

namespace Arcadia.Tests;

public sealed class ApplicationDataIsolationTests
{
    [Fact]
    public void TestModeRoutesWritableServicesIntoExplicitRootAndLeavesProductionProfileUntouched()
    {
        using var temp = new TemporaryDirectory();
        string roaming = Directory.CreateDirectory(Path.Combine(temp.Path, "Roaming")).FullName;
        string production = Directory.CreateDirectory(Path.Combine(roaming, "Arcadia")).FullName;
        string sentinel = Path.Combine(production, "owner-data.txt");
        File.WriteAllText(sentinel, "owner profile sentinel");
        string before = File.ReadAllText(sentinel);
        string testRoot = Path.Combine(temp.Path, "isolated-profile");

        var paths = ApplicationDataPaths.Resolve(new[] { "--test-mode", "--data-root", testRoot }, roaming);
        paths.ValidateIsolation();
        var settings = new SettingsManager(paths.SettingsFilePath);
        paths.ApplyToSettings(settings.Settings);
        settings.SaveSettings();
        var database = new GameDatabase(paths.DatabaseFilePath);
        var logger = new ArcadiaLogger(paths.LogDirectory);
        logger.Write(ArcadiaLogLevel.Info, "test.isolated", "isolated write");
        var wizard = new SmartWizardService(database, settings);
        var cache = new ImageCacheManager(paths);

        Assert.StartsWith(testRoot, settings.SettingsFilePath, StringComparison.OrdinalIgnoreCase);
        Assert.StartsWith(testRoot, database.DatabasePath, StringComparison.OrdinalIgnoreCase);
        Assert.StartsWith(testRoot, wizard.RepairHistoryFilePath, StringComparison.OrdinalIgnoreCase);
        Assert.StartsWith(testRoot, cache.CacheDirectory, StringComparison.OrdinalIgnoreCase);
        Assert.StartsWith(testRoot, paths.LogDirectory, StringComparison.OrdinalIgnoreCase);
        Assert.False(settings.Settings.GameLibrary.AutoScanOnStartup);
        Assert.False(settings.Settings.Media.AutoDownloadMedia);
        Assert.False(settings.Settings.General.CheckForUpdatesOnStartup);
        Assert.Equal(before, File.ReadAllText(sentinel));
        Assert.Equal(new[] { sentinel }, Directory.GetFiles(production, "*", SearchOption.AllDirectories));
        Assert.True(File.Exists(paths.DatabaseFilePath));
        Assert.True(File.Exists(Path.Combine(paths.LogDirectory, $"arcadia-{DateTime.UtcNow:yyyyMMdd}.log")));

        var game = new Game { Id = "blocked-launch", Title = "Synthetic", LaunchType = LaunchType.Steam, LauncherId = "1" };
        database.AddGame(game);
        var processStarter = new RecordingProcessStarter();
        var launcher = new GameLauncher(database, processStarter, logger, allowExternalLaunch: !paths.IsTestMode);
        Assert.False(launcher.LaunchGame(game));
        Assert.Null(processStarter.LastStart);
        Assert.Equal(before, File.ReadAllText(sentinel));
    }

    [Fact]
    public void TestModeRequiresAnExplicitRootAndRejectsProductionOrTraversalPaths()
    {
        using var temp = new TemporaryDirectory();
        string roaming = Path.Combine(temp.Path, "Roaming");
        string production = Path.Combine(roaming, "Arcadia");

        Assert.Throws<InvalidOperationException>(() => ApplicationDataPaths.Resolve(new[] { "--test-mode" }, roaming));
        Assert.Throws<ArgumentException>(() => ApplicationDataPaths.Resolve(new[] { "--data-root", "--test-mode" }, roaming));
        Assert.Throws<InvalidOperationException>(() => ApplicationDataPaths.Resolve(new[] { "--test-mode", "--data-root", production }, roaming));
        Assert.Throws<InvalidOperationException>(() => ApplicationDataPaths.Resolve(new[]
        {
            "--test-mode", "--data-root", Path.Combine(temp.Path, "sandbox", "..", "escape")
        }, roaming));
        Assert.Throws<ArgumentException>(() => ApplicationDataPaths.Resolve(new[]
        {
            "--data-root", Path.Combine(temp.Path, "one"), "--data-root", Path.Combine(temp.Path, "two")
        }, roaming));
    }

    [Fact]
    public void TestModeRejectsDataRootsThatPassThroughReparsePoints()
    {
        using var temp = new TemporaryDirectory();
        string roaming = Path.Combine(temp.Path, "Roaming");
        string root = Path.Combine(temp.Path, "isolated-profile");
        string outside = Directory.CreateDirectory(Path.Combine(temp.Path, "outside")).FullName;
        Directory.CreateDirectory(root);
        try
        {
            Directory.CreateSymbolicLink(Path.Combine(root, "Media"), outside);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or PlatformNotSupportedException)
        {
            return; // Some Windows configurations do not permit creating a test symlink.
        }

        Assert.Throws<InvalidOperationException>(() => ApplicationDataPaths.Resolve(
            new[] { "--test-mode", "--data-root", root }, roaming));
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ArcadiaIsolationTests_" + Guid.NewGuid().ToString("N"));
        public TemporaryDirectory() => Directory.CreateDirectory(Path);
        public void Dispose()
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            Directory.Delete(Path, recursive: true);
        }
    }

    private sealed class RecordingProcessStarter : IGameProcessStarter
    {
        public ProcessStartInfo? LastStart { get; private set; }
        public Process? Start(ProcessStartInfo startInfo) { LastStart = startInfo; return null; }
    }
}
