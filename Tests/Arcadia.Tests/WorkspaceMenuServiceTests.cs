using Arcadia.Core.Models;
using Arcadia.Core.Services;
using Arcadia.Emulators;

namespace Arcadia.Tests;

public sealed class WorkspaceMenuServiceTests
{
    private static string TempPath(string name)
    {
        string folder = Path.Combine(Path.GetTempPath(), "ArcadiaWorkspaceTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        return Path.Combine(folder, name);
    }

    private static void Cleanup(string filePath)
    {
        try
        {
            string? folder = Path.GetDirectoryName(filePath);
            if (folder != null && Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
        catch { }
    }

    [Fact]
    public void WheelManagerSynchronizesOrderAndPersistsEnabledState()
    {
        string path = TempPath("wheel-config.json");
        try
        {
            var service = new WheelManagerService(path);
            var initial = service.Synchronize(new[] { "PlayStation 5", "PlayStation 4", "Windows" });
            Assert.Equal(new[] { "PlayStation 5", "PlayStation 4", "Windows" }, initial.Select(item => item.SystemName));
            Assert.All(initial, item => Assert.True(item.Enabled));

            service.SetEnabled("PlayStation 5", false);
            Assert.True(service.MoveUp("Windows"));
            service.Save();
            Assert.True(File.Exists(path));

            var reloaded = new WheelManagerService(path);
            var merged = reloaded.Synchronize(new[] { "PlayStation 5", "PlayStation 4", "Windows", "Game Boy" });
            Assert.Equal(new[] { "PlayStation 5", "Windows", "PlayStation 4", "Game Boy" }, merged.Select(item => item.SystemName));
            Assert.False(reloaded.IsEnabled("PlayStation 5"));
            Assert.True(reloaded.IsEnabled("Windows"));
            Assert.True(reloaded.IsEnabled("Game Boy"));
        }
        finally
        {
            Cleanup(path);
        }
    }

    [Fact]
    public void WheelManagerMoveBoundsAndEnableAllWork()
    {
        string path = TempPath("wheel-config.json");
        try
        {
            var service = new WheelManagerService(path);
            service.Synchronize(new[] { "A", "B", "C" });
            Assert.False(service.MoveUp("A"));
            Assert.False(service.MoveDown("C"));
            Assert.True(service.MoveDown("A"));
            Assert.Equal(new[] { "B", "A", "C" }, service.Systems.Select(item => item.SystemName));

            service.DisableAll();
            Assert.All(service.Systems, item => Assert.False(item.Enabled));
            service.EnableAll();
            Assert.All(service.Systems, item => Assert.True(item.Enabled));
            service.Synchronize(new[] { "B", "A" });
            Assert.Equal(2, service.Systems.Count);
        }
        finally
        {
            Cleanup(path);
        }
    }

    [Fact]
    public void WheelManagerMalformedFileFallsBackToDefaults()
    {
        string path = TempPath("wheel-config.json");
        try
        {
            File.WriteAllText(path, "{ this is not valid json");
            var service = new WheelManagerService(path);
            var systems = service.Synchronize(new[] { "PlayStation 5", "PlayStation 4" });
            Assert.Equal(2, systems.Count);
            Assert.All(systems, item => Assert.True(item.Enabled));
        }
        finally
        {
            Cleanup(path);
        }
    }

    [Fact]
    public void WheelLibraryFilterHidesGamesFromDisabledSystems()
    {
        string path = TempPath("wheel-config.json");
        try
        {
            var wheel = new WheelManagerService(path);
            wheel.Synchronize(new[] { "PlayStation 5", "PlayStation 4", "Windows" });
            wheel.SetEnabled("PlayStation 5", false);
            var games = new List<Game>
            {
                new() { Id = "1", Title = "Astro Bot", Platform = "PS5" },
                new() { Id = "2", Title = "Bloodborne", Platform = "PlayStation 4" },
                new() { Id = "3", Title = "Hades", Platform = "Windows" },
                new() { Id = "4", Title = "Mystery Game", Platform = "" },
                new() { Id = "5", Title = "Bloodborne", Platform = "" }
            };

            var visible = WheelLibraryFilter.Filter(games, wheel);

            Assert.DoesNotContain(visible, game => game.Id == "1");
            Assert.Contains(visible, game => game.Id == "2");
            Assert.Contains(visible, game => game.Id == "3");
            Assert.Contains(visible, game => game.Id == "4");
            Assert.Contains(visible, game => game.Id == "5");
            Assert.Equal(5, WheelLibraryFilter.Filter(games, null).Count);
        }
        finally
        {
            Cleanup(path);
        }
    }

    [Fact]
    public void PlatformConfigRoundTripsPreferredEmulatorAndNotes()
    {
        string path = TempPath("platform-config.json");
        try
        {
            var service = new PlatformConfigService(path);
            service.Set("PlayStation 5", "emu1", "Use Vulkan and keep firmware up to date.");
            service.Save();

            var reloaded = new PlatformConfigService(path);
            var config = reloaded.Get("playstation 5");
            Assert.Equal("PlayStation 5", config.SystemName);
            Assert.Equal("emu1", config.PreferredEmulatorId);
            Assert.Equal("Use Vulkan and keep firmware up to date.", config.Notes);
            Assert.Equal(string.Empty, reloaded.Get("Windows").PreferredEmulatorId);
            Assert.Equal(string.Empty, reloaded.Get("Windows").Notes);

            reloaded.Set("PlayStation 5", "emu2", "Updated note");
            reloaded.Save();
            var updated = new PlatformConfigService(path).Get("PlayStation 5");
            Assert.Equal("emu2", updated.PreferredEmulatorId);
            Assert.Equal("Updated note", updated.Notes);
        }
        finally
        {
            Cleanup(path);
        }
    }

    [Fact]
    public void PlatformConfigMalformedFileFallsBackToEmpty()
    {
        string path = TempPath("platform-config.json");
        try
        {
            File.WriteAllText(path, "not json");
            var service = new PlatformConfigService(path);
            Assert.Equal(string.Empty, service.Get("PlayStation 4").Notes);
            service.Set("PlayStation 4", "emu", "note");
            service.Save();
            Assert.Equal("note", new PlatformConfigService(path).Get("PlayStation 4").Notes);
        }
        finally
        {
            Cleanup(path);
        }
    }

    [Fact]
    public void PlayStatsComputesTotalsRankingsAndPlatforms()
    {
        var day = new DateTime(2026, 12, 20, 18, 0, 0);
        var games = new List<Game>
        {
            new() { Title = "Astro Bot", Platform = "PlayStation 5", PlayTime = 12.5, TimesPlayed = 9, IsFavorite = true, LastPlayed = day, CompletionStatus = GameCompletionStatus.Completed },
            new() { Title = "Bloodborne", Platform = "PlayStation 4", PlayTime = 60, TimesPlayed = 30, LastPlayed = day.AddDays(-1), CompletionStatus = GameCompletionStatus.Mastered },
            new() { Title = "Hades", Platform = "Windows", PlayTime = 15, TimesPlayed = 7, IsFavorite = true },
            new() { Title = "Tetris", Platform = "", PlayTime = 0, TimesPlayed = 0 }
        };

        var stats = new PlayStatsService().Build(games);

        Assert.Equal(4, stats.TotalGames);
        Assert.Equal(87.5, stats.TotalHours, 3);
        Assert.Equal(46, stats.TotalSessions);
        Assert.Equal(3, stats.PlayedGames);
        Assert.Equal(2, stats.Favorites);
        Assert.Equal(2, stats.CompletedGames);
        Assert.Equal(1, stats.MasteredGames);
        Assert.Equal(day, stats.LastPlayed);
        Assert.Equal(new[] { "Bloodborne", "Hades", "Astro Bot" }, stats.MostPlayed.Select(entry => entry.Title));
        Assert.Equal(new[] { "Astro Bot", "Bloodborne" }, stats.RecentlyPlayed.Select(entry => entry.Title));
        Assert.Equal(new[] { "PlayStation 4", "Windows", "PlayStation 5", "Uncategorized" }, stats.Platforms.Select(item => item.Platform));
        var playstation4 = stats.Platforms.First(item => item.Platform == "PlayStation 4");
        Assert.Equal(1, playstation4.GameCount);
        Assert.Equal(60, playstation4.Hours);
        Assert.Equal(30, playstation4.Sessions);
    }

    [Fact]
    public void PlayStatsEmptyLibraryAndLimitsReturnSafeValues()
    {
        var service = new PlayStatsService();
        var empty = service.Build(Array.Empty<Game>());
        Assert.Equal(0, empty.TotalGames);
        Assert.Equal(0, empty.TotalHours);
        Assert.Empty(empty.MostPlayed);
        Assert.Empty(empty.RecentlyPlayed);
        Assert.Empty(empty.Platforms);
        Assert.Null(empty.LastPlayed);
        Assert.Equal(0, service.Build(null).TotalGames);

        var many = Enumerable.Range(1, 14).Select(index => new Game
        {
            Title = "Game " + index,
            Platform = "Windows",
            PlayTime = index,
            TimesPlayed = index,
            LastPlayed = new DateTime(2026, 12, 1).AddDays(index)
        }).ToList();
        var stats = service.Build(many);
        Assert.Equal(10, stats.MostPlayed.Count);
        Assert.Equal("Game 14", stats.MostPlayed[0].Title);
        Assert.Equal(8, stats.RecentlyPlayed.Count);
        Assert.Equal("Game 14", stats.RecentlyPlayed[0].Title);
        Assert.Equal(105, stats.TotalHours, 3);
    }

    [Fact]
    public void PluginManagerMapsSettingsAndPersistsToggles()
    {
        string path = TempPath("settings.json");
        try
        {
            var settings = new SettingsManager(path);
            settings.Settings.GameLibrary.ScanSteam = true;
            settings.Settings.GameLibrary.ScanEpicGames = false;
            settings.Settings.GameLibrary.ScanGOG = true;
            settings.Settings.GameLibrary.ScanTeknoParrot = false;
            settings.SaveSettings();

            var manager = new PluginManagerService(settings);
            var plugins = manager.GetPlugins();
            Assert.Equal(7, plugins.Count);
            Assert.True(plugins.First(plugin => plugin.Id == "steam").IsEnabled);
            Assert.False(plugins.First(plugin => plugin.Id == "epicgames").IsEnabled);
            Assert.False(plugins.First(plugin => plugin.Id == "smartwizard").IsToggleable);

            manager.SetEnabled("steam", false);
            manager.SetEnabled("epicgames", true);
            manager.SetEnabled("teknoparrot", true);
            manager.Save();

            var reloadedSettings = new SettingsManager(path).Settings.GameLibrary;
            Assert.False(reloadedSettings.ScanSteam);
            Assert.True(reloadedSettings.ScanEpicGames);
            Assert.True(reloadedSettings.ScanTeknoParrot);
            Assert.True(reloadedSettings.ScanGOG);
            var reloadedPlugins = new PluginManagerService(new SettingsManager(path)).GetPlugins();
            Assert.False(reloadedPlugins.First(plugin => plugin.Id == "steam").IsEnabled);
            Assert.True(reloadedPlugins.First(plugin => plugin.Id == "epicgames").IsEnabled);
        }
        finally
        {
            Cleanup(path);
        }
    }

    [Fact]
    public void PluginManagerRejectsUnknownOrBuiltInPluginChanges()
    {
        string path = TempPath("settings.json");
        try
        {
            var manager = new PluginManagerService(new SettingsManager(path));
            manager.SetEnabled("steam", false);
            Assert.False(manager.GetPlugins().First(plugin => plugin.Id == "steam").IsEnabled);
            Assert.Throws<ArgumentException>(() => manager.SetEnabled("unknown-plugin", true));
            Assert.Throws<ArgumentException>(() => manager.SetEnabled("discover", true));
        }
        finally
        {
            Cleanup(path);
        }
    }

    [Fact]
    public void UpdateEmulatorForGamesChangesOnlySelectedTitles()
    {
        string path = TempPath("games.db");
        try
        {
            var database = new GameDatabase(path);
            database.AddGame(new Game { Id = "g1", Title = "Astro Bot", Platform = "PlayStation 5", LaunchType = LaunchType.Emulator, RomPath = @"C:\Roms\Astro.pkg" });
            database.AddGame(new Game { Id = "g2", Title = "Demon's Souls", Platform = "PlayStation 5", LaunchType = LaunchType.Emulator, RomPath = @"C:\Roms\Demons.pkg" });
            database.AddGame(new Game { Id = "g3", Title = "Bloodborne", Platform = "PlayStation 4", LaunchType = LaunchType.Standalone, ExecutablePath = @"C:\Games\Bloodborne.exe" });

            int updated = database.UpdateEmulatorForGames(new[] { "g1", "g3", "g1", "" }, "emu1");

            Assert.Equal(2, updated);
            Assert.Equal("emu1", database.GetGame("g1")!.EmulatorId);
            Assert.Equal(string.Empty, database.GetGame("g2")!.EmulatorId);
            Assert.Equal("emu1", database.GetGame("g3")!.EmulatorId);
            Assert.Equal(@"C:\Roms\Astro.pkg", database.GetGame("g1")!.RomPath);
            Assert.Equal(LaunchType.Standalone, database.GetGame("g3")!.LaunchType);
            Assert.Equal(0, database.UpdateEmulatorForGames(Array.Empty<string>(), "emu1"));
        }
        finally
        {
            Cleanup(path);
        }
    }
}
