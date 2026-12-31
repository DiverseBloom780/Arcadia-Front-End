using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using Arcadia.Core.Models;
using Arcadia.Core.Services;
using Arcadia.Launchers;
using Arcadia.SmartWizard;
using Arcadia.Updater;
using Xunit.Abstractions;

namespace Arcadia.Tests;

public sealed class LibraryInfrastructureTests
{
    private readonly ITestOutputHelper _output;
    public LibraryInfrastructureTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public void EmulatorConfigurationsPersistAndLegacyGameRowsSurviveMigration()
    {
        using var temp = new TemporaryDirectory();
        var databasePath = Path.Combine(temp.Path, "library.db");
        var executable = Path.Combine(temp.Path, "emulator.exe");
        File.WriteAllText(executable, "placeholder");

        var oldDatabase = new GameDatabase(databasePath);
        var savedGame = new Game { Id = "existing", Title = "Existing game", IsFavorite = true, TimesPlayed = 12 };
        oldDatabase.AddGame(savedGame);
        using (var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={databasePath};"))
        {
            connection.Open();
            using var command = new Microsoft.Data.Sqlite.SqliteCommand("DROP TABLE Emulators", connection);
            command.ExecuteNonQuery(); // Simulate the database schema before the emulator table was introduced.
        }

        var migrated = new GameDatabase(databasePath);
        var manager = new EmulatorManagerService(migrated);
        var emulator = new Emulator
        {
            Name = "Test Emulator", ExecutablePath = executable,
            SupportedPlatforms = { "Test System" }, SupportedExtensions = { ".rom" }, CommandLineTemplate = "{rom}"
        };

        manager.Save(emulator);

        Assert.Equal(emulator.Id, Assert.Single(manager.GetAll()).Id);
        Assert.True(migrated.GetGame(savedGame.Id)!.IsFavorite);
        Assert.Equal(12, migrated.GetGame(savedGame.Id)!.TimesPlayed);
    }

    [Fact]
    public void LegacyLibraryInitializesExistingIndexesAndStillSkipsExistingGames()
    {
        using var temp = new TemporaryDirectory();
        var databasePath = Path.Combine(temp.Path, "legacy.db");
        using (var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={databasePath};"))
        {
            connection.Open();
            using var command = new Microsoft.Data.Sqlite.SqliteCommand("""
                CREATE TABLE Games (
                    Id TEXT PRIMARY KEY, Title TEXT NOT NULL, Platform TEXT, Publisher TEXT, Developer TEXT,
                    ReleaseYear INTEGER, Genre TEXT, Description TEXT, ExecutablePath TEXT, RomPath TEXT,
                    BoxArtPath TEXT, CartArtPath TEXT, LogoPath TEXT, FanArtPath TEXT, VideoPreviewPath TEXT,
                    ThemePath TEXT, PlayerCount INTEGER DEFAULT 1, IsFavorite INTEGER DEFAULT 0, PlayTime REAL DEFAULT 0,
                    LastPlayed TEXT, TimesPlayed INTEGER DEFAULT 0, CompletionStatus INTEGER DEFAULT 0, LaunchType INTEGER,
                    EmulatorId TEXT, LauncherId TEXT, CommandLineArgs TEXT, Tags TEXT, Collections TEXT,
                    IsTeknoParrotGame INTEGER DEFAULT 0, TeknoParrotProfilePath TEXT, TeknoParrotType INTEGER DEFAULT 0
                );
                """, connection);
            command.ExecuteNonQuery();
        }

        var migrated = new GameDatabase(databasePath);
        var initial = new Game { Id = "imported", Title = "Existing", LaunchType = LaunchType.Emulator, RomPath = "C:/roms/existing.rom", EmulatorId = "emu" };
        var first = migrated.AddGamesIfNotExists(new[] { initial });
        var repeated = migrated.AddGamesIfNotExists(new[] { new Game { Id = "new-id", Title = "Duplicate", LaunchType = LaunchType.Emulator, RomPath = "c:/ROMS/EXISTING.rom", EmulatorId = "emu" } });

        Assert.Equal((1, 0), first);
        Assert.Equal((0, 1), repeated);
        using var verify = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={databasePath};");
        verify.Open();
        using var indexes = new Microsoft.Data.Sqlite.SqliteCommand("SELECT COUNT(*) FROM sqlite_master WHERE type = 'index' AND name IN ('idx_title', 'idx_platform', 'idx_genre', 'idx_launch_type')", verify);
        Assert.Equal(4L, (long)indexes.ExecuteScalar()!);
    }

    [Fact]
    public void LegacyRowsWithNullAndEmptyOptionalColumnsLoadWithoutCrash()
    {
        using var temp = new TemporaryDirectory();
        var databasePath = Path.Combine(temp.Path, "legacy-null.db");
        var database = new GameDatabase(databasePath);
        using (var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={databasePath};"))
        {
            connection.Open();
            using var command = new Microsoft.Data.Sqlite.SqliteCommand(
                "INSERT INTO Games (Id, Title, Platform, Tags, Collections, LastPlayed) VALUES ('legacy-null', 'Legacy NULL', NULL, '', NULL, 'not-a-date')", connection);
            command.ExecuteNonQuery();
        }

        var game = Assert.Single(database.GetAllGames());

        Assert.Equal("Legacy NULL", game.Title);
        Assert.Equal(string.Empty, game.Platform);
        Assert.Equal(1, game.PlayerCount);
        Assert.Empty(game.Tags);
        Assert.Empty(game.Collections);
        Assert.Null(game.LastPlayed);
    }

    [Fact]
    public void LegacySchemaMissingOptionalColumnsIsMigratedWithoutDataLoss()
    {
        using var temp = new TemporaryDirectory();
        var databasePath = Path.Combine(temp.Path, "legacy-columns.db");
        using (var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={databasePath};"))
        {
            connection.Open();
            using var command = new Microsoft.Data.Sqlite.SqliteCommand(
                "CREATE TABLE Games (Id TEXT PRIMARY KEY, Title TEXT NOT NULL, Platform TEXT); " +
                "INSERT INTO Games (Id, Title, Platform) VALUES ('legacy', 'Legacy game', 'PC');", connection);
            command.ExecuteNonQuery();
        }

        var database = new GameDatabase(databasePath);
        var legacy = Assert.Single(database.GetAllGames());
        Assert.Equal("Legacy game", legacy.Title);
        Assert.Equal("PC", legacy.Platform);
        Assert.Equal(1, legacy.PlayerCount);
        Assert.Equal(LaunchType.Emulator, legacy.LaunchType);

        database.AddGame(new Game { Id = "new", Title = "New game", Platform = "PC", Tags = { "tag" } });
        Assert.Equal(2, database.GetAllGames().Count);
    }

    [Fact]
    public void BatchDuplicateIdentitySetTracksAddedGamesAndKeepsEmulatorIdentityDistinct()
    {
        using var temp = new TemporaryDirectory();
        var database = new GameDatabase(Path.Combine(temp.Path, "library.db"));
        var first = new Game { Id = "first", Title = "First", LaunchType = LaunchType.Emulator, RomPath = "C:/roms/game.rom", EmulatorId = "emu-a" };
        var sameIdentity = new Game { Id = "other-id", Title = "Duplicate", LaunchType = LaunchType.Emulator, RomPath = "c:/ROMS/GAME.rom", EmulatorId = "emu-a" };
        var otherEmulator = new Game { Id = "other-emulator", Title = "Second setup", LaunchType = LaunchType.Emulator, RomPath = "C:/roms/game.rom", EmulatorId = "emu-b" };

        var result = database.AddGamesIfNotExists(new[] { first, sameIdentity, otherEmulator });

        Assert.Equal(2, result.GamesAdded);
        Assert.Equal(1, result.DuplicatesSkipped);
        Assert.Equal(2, database.GetAllGames().Count);
    }

    [Fact]
    public void EmulatorRemovalIsRejectedWhileGamesReferenceIt()
    {
        using var temp = new TemporaryDirectory();
        var database = new GameDatabase(Path.Combine(temp.Path, "library.db"));
        database.SaveEmulator(new Emulator { Id = "used", Name = "Used" });
        database.AddGame(new Game { Id = "g", Title = "Game", EmulatorId = "used" });

        Assert.Throws<InvalidOperationException>(() => new EmulatorManagerService(database).Remove("used"));
        Assert.NotNull(database.GetEmulator("used"));
    }

    [Fact]
    public void SettingsSaveIsAtomicAndInvalidSettingsAreBackedUp()
    {
        using var temp = new TemporaryDirectory();
        var settingsPath = Path.Combine(temp.Path, "settings.json");
        var settings = new SettingsManager(settingsPath);
        settings.Settings.UI.WheelOrientation = "Angled";
        settings.SaveSettings();
        Assert.Equal("Angled", new SettingsManager(settingsPath).Settings.UI.WheelOrientation);

        File.WriteAllText(settingsPath, "{ not json");
        var recovered = new SettingsManager(settingsPath);
        Assert.Equal("Angled", recovered.Settings.UI.WheelOrientation);
        Assert.NotNull(recovered.LastLoadError);
        Assert.NotNull(recovered.RecoveryCopyPath);
        Assert.True(File.Exists(recovered.RecoveryCopyPath));
    }

    [Fact]
    public void SmartWizardPathRepairPreviewsRecordsHistoryAndRollsBack()
    {
        using var temp = new TemporaryDirectory();
        var oldPath = Path.Combine(temp.Path, "missing.rom");
        var replacement = Path.Combine(temp.Path, "replacement.rom");
        File.WriteAllText(replacement, "user supplied game data");
        var matches = Directory.CreateDirectory(Path.Combine(temp.Path, "matches")).FullName;
        var candidate = Path.Combine(matches, "Repair me.rom");
        File.WriteAllText(candidate, "user supplied game data");
        var database = new GameDatabase(Path.Combine(temp.Path, "library.db"));
        database.AddGame(new Game { Id = "repair", Title = "Repair me", RomPath = oldPath });
        var wizard = new SmartWizardService(database);

        Assert.Contains(candidate, wizard.FindPathCandidates("repair", matches));

        var preview = wizard.PreviewPathRepair("repair", replacement);
        Assert.Equal(oldPath, preview.CurrentPath);
        var concurrentEdit = database.GetGame("repair")!;
        concurrentEdit.Title = "Renamed during repair preview";
        concurrentEdit.IsFavorite = true;
        database.UpdateGame(concurrentEdit);
        wizard.ApplyPathRepair(preview);
        Assert.Equal(replacement, database.GetGame("repair")!.RomPath);
        Assert.Equal("Renamed during repair preview", database.GetGame("repair")!.Title);
        Assert.True(database.GetGame("repair")!.IsFavorite);
        Assert.Single(wizard.GetRepairHistory());
        wizard.RollbackRepair(0);
        Assert.Equal(oldPath, database.GetGame("repair")!.RomPath);
        Assert.Empty(wizard.GetRepairHistory());
    }

    [Fact]
    public async Task UpdaterSeparatesNoUpdateFromNetworkFailure()
    {
        var failed = new GitHubUpdater("owner", "repo", "1.0", new FakeReleaseProvider(new IOException("offline")));
        var current = new GitHubUpdater("owner", "repo", "1.0", new FakeReleaseProvider(Array.Empty<ReleaseData>()));

        Assert.Equal(UpdateCheckStatus.Failed, (await failed.CheckForUpdatesAsync()).Status);
        Assert.Equal(UpdateCheckStatus.UpToDate, (await current.CheckForUpdatesAsync()).Status);
    }

    [Fact]
    public async Task UpdaterPropagatesCancellation()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var updater = new GitHubUpdater("owner", "repo", "1.0", new FakeReleaseProvider(Array.Empty<ReleaseData>()));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => updater.CheckForUpdatesAsync(cancellation.Token));
    }

    [Fact]
    public async Task ScanAddsNewGamesSkipsDuplicatesPreservesRecordsAndReportsSourceErrors()
    {
        using var temp = new TemporaryDirectory();
        var database = new GameDatabase(Path.Combine(temp.Path, "library.db"));
        var existing = new Game
        {
            Id = "steam_42", Title = "User's title", LaunchType = LaunchType.Steam, LauncherId = "42",
            IsFavorite = true, TimesPlayed = 8, Collections = { "Favorites", "Cabinet" }, CommandLineArgs = "custom args"
        };
        database.AddGame(existing);
        var foundDuplicate = new Game { Id = "different-id", Title = "Detected title", LaunchType = LaunchType.Steam, LauncherId = "42" };
        var newGame = new Game { Id = "steam_43", Title = "New game", LaunchType = LaunchType.Steam, LauncherId = "43" };
        var service = new LibraryScanService(database, new[]
        {
            new LibraryScanSource("Steam", true, () => new[] { foundDuplicate, newGame }),
            new LibraryScanSource("Epic", true, () => throw new IOException("manifest access denied"))
        });

        var progress = new ProgressRecorder();
        var result = await service.ScanAsync(progress);

        Assert.Equal(1, result.GamesAdded);
        Assert.Equal(1, result.DuplicatesSkipped);
        Assert.Single(result.Errors);
        Assert.Equal("Epic", result.Errors[0].Source);
        Assert.Equal(2, progress.Items.Count);
        Assert.Equal(2, progress.Items[^1].CompletedSources);
        var preserved = database.GetGame(existing.Id)!;
        Assert.Equal("User's title", preserved.Title);
        Assert.True(preserved.IsFavorite);
        Assert.Equal(8, preserved.TimesPlayed);
        Assert.Equal(new[] { "Favorites", "Cabinet" }, preserved.Collections);
        Assert.Equal("custom args", preserved.CommandLineArgs);
    }

    [Fact]
    public async Task SmartWizardReportsPerGameProgressAndHonorsCancellationDuringLibraryChecks()
    {
        using var temp = new TemporaryDirectory();
        var database = new GameDatabase(Path.Combine(temp.Path, "library.db"));
        database.AddGamesIfNotExists(Enumerable.Range(0, 1000).Select(index => new Game
        {
            Id = $"diagnostic_{index:D5}", Title = $"Diagnostic game {index:D5}"
        }).ToArray());
        var wizard = new SmartWizardService(database);
        using var cancellation = new CancellationTokenSource();
        var progress = new DiagnosticProgressRecorder(value =>
        {
            if (value.CompletedItems >= 100) cancellation.Cancel();
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await wizard.DiagnoseAsync(cancellation.Token, progress));

        Assert.Contains(progress.Items, value => value.CompletedItems >= 100 && value.TotalItems == 1000);
    }

    [Fact]
    public async Task SmartWizardOffersCoverArtDownloadOnlyForMissingArtwork()
    {
        using var temp = new TemporaryDirectory();
        var database = new GameDatabase(Path.Combine(temp.Path, "library.db"));
        database.AddGamesIfNotExists(new[]
        {
            new Game { Id = "no-art", Title = "No Art", Description = "Has a description" },
            new Game { Id = "no-description", Title = "No Description", BoxArtPath = "cover.png" }
        });
        var wizard = new SmartWizardService(database);

        var suggestions = await wizard.GetSuggestionsAsync();
        var art = suggestions.Single(suggestion => suggestion.GameId == "no-art" &&
            suggestion.DiagnosticId.StartsWith("missing-cover-art", StringComparison.Ordinal));
        var description = suggestions.Single(suggestion => suggestion.GameId == "no-description" &&
            suggestion.DiagnosticId.StartsWith("missing-description", StringComparison.Ordinal));

        Assert.True(art.ActionAvailable);
        Assert.Equal("Download Cover Art", art.ActionLabel);
        Assert.False(description.ActionAvailable);
        Assert.Equal("Review", description.ActionLabel);
    }

    [Fact]
    public void BackgroundMediaUpdatesDoNotReplaceUserMetadataOrExistingArtwork()
    {
        using var temp = new TemporaryDirectory();
        var database = new GameDatabase(Path.Combine(temp.Path, "library.db"));
        var userGame = new Game
        {
            Id = "manual", Title = "Renamed by user", IsFavorite = true, TimesPlayed = 5,
            CommandLineArgs = "--custom", BoxArtPath = "user-cover.png"
        };
        database.AddGame(userGame);
        var queuedSnapshot = new Game { Id = userGame.Id, Title = "Old title", BoxArtPath = "downloaded-cover.jpg", FanArtPath = "fan.jpg" };

        database.UpdateGameMedia(queuedSnapshot);

        var saved = database.GetGame(userGame.Id)!;
        Assert.Equal("Renamed by user", saved.Title);
        Assert.True(saved.IsFavorite);
        Assert.Equal(5, saved.TimesPlayed);
        Assert.Equal("--custom", saved.CommandLineArgs);
        Assert.Equal("user-cover.png", saved.BoxArtPath);
        Assert.Equal("fan.jpg", saved.FanArtPath);
    }

    [Fact]
    public void LaunchStatisticsUpdateDoesNotOverwriteConcurrentGameEdits()
    {
        using var temp = new TemporaryDirectory();
        var database = new GameDatabase(Path.Combine(temp.Path, "library.db"));
        database.AddGame(new Game { Id = "concurrent", Title = "Original" });
        var editorSnapshot = database.GetGame("concurrent")!;
        editorSnapshot.Title = "Renamed during launch";
        editorSnapshot.IsFavorite = true;
        database.UpdateGame(editorSnapshot);

        database.RecordLaunchRequestAccepted("concurrent", DateTime.UtcNow);

        var saved = database.GetGame("concurrent")!;
        Assert.Equal("Renamed during launch", saved.Title);
        Assert.True(saved.IsFavorite);
        Assert.Equal(1, saved.TimesPlayed);
    }

    [Fact]
    public void SyntheticFiveThousandGameLibraryRecordsLoadAndSearchBaseline()
    {
        var syntheticGames = Enumerable.Range(0, 5000)
            .Select(i => new Game { Id = "perf-" + i, Title = $"Synthetic game {i:D5}", Platform = "Platform " + (i % 20), Genre = "Test" }).ToArray();
        var seeds = new List<long>();
        var firstLoads = new List<long>();
        var warmLoads = new List<long>();
        var searches = new List<long>();

        for (int run = 0; run < 3; run++)
        {
            using var temp = new TemporaryDirectory();
            var database = new GameDatabase(Path.Combine(temp.Path, "synthetic.db"));
            var stopwatch = Stopwatch.StartNew();
            database.AddGamesIfNotExists(syntheticGames);
            stopwatch.Stop();
            seeds.Add(stopwatch.ElapsedMilliseconds);

            stopwatch.Restart();
            var firstLoad = database.GetAllGames();
            stopwatch.Stop();
            firstLoads.Add(stopwatch.ElapsedMilliseconds);

            stopwatch.Restart();
            var warmLoad = database.GetAllGames();
            stopwatch.Stop();
            warmLoads.Add(stopwatch.ElapsedMilliseconds);

            stopwatch.Restart();
            var searchResults = database.SearchGames("Synthetic game 049");
            stopwatch.Stop();
            searches.Add(stopwatch.ElapsedMilliseconds);

            Assert.Equal(5000, firstLoad.Count);
            Assert.Equal(5000, warmLoad.Count);
            Assert.NotEmpty(searchResults);
        }

        _output.WriteLine($"Synthetic library median of 3: rows=5000; batch-seed={Median(seeds)}ms [{string.Join(',', seeds)}]; first-load={Median(firstLoads)}ms [{string.Join(',', firstLoads)}]; warm-load={Median(warmLoads)}ms [{string.Join(',', warmLoads)}]; search={Median(searches)}ms [{string.Join(',', searches)}]");
    }

    private static long Median(IEnumerable<long> samples)
    {
        var ordered = samples.OrderBy(value => value).ToArray();
        return ordered[ordered.Length / 2];
    }

    [Fact]
    public async Task ScanPreventsConcurrentDuplicateRunsAndSupportsCancellation()
    {
        using var temp = new TemporaryDirectory();
        var database = new GameDatabase(Path.Combine(temp.Path, "library.db"));
        using var started = new ManualResetEventSlim();
        using var cancellation = new CancellationTokenSource();
        var service = new LibraryScanService(database, new[]
        {
            new LibraryScanSource("Slow source", true, () =>
            {
                started.Set();
                Thread.Sleep(150);
                return new[] { new Game { Id = "late", Title = "Late game" } };
            })
        });

        var firstScan = service.ScanAsync(cancellationToken: cancellation.Token);
        Assert.True(started.Wait(TimeSpan.FromSeconds(3)));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.ScanAsync());
        cancellation.Cancel();
        var result = await firstScan;

        Assert.True(result.IsCanceled);
        Assert.Null(database.GetGame("late"));
    }

    [Fact]
    public async Task RomImportRecursesFiltersExtensionsAndSkipsPreviouslyImportedFiles()
    {
        using var temp = new TemporaryDirectory();
        var romRoot = Directory.CreateDirectory(Path.Combine(temp.Path, "roms")).FullName;
        var nested = Directory.CreateDirectory(Path.Combine(romRoot, "nested")).FullName;
        File.WriteAllText(Path.Combine(romRoot, "one.rom"), "rom");
        File.WriteAllText(Path.Combine(nested, "two.ROM"), "rom");
        File.WriteAllText(Path.Combine(romRoot, "ignored.txt"), "not a rom");
        var executable = Path.Combine(temp.Path, "emulator.exe");
        File.WriteAllText(executable, "placeholder");
        var database = new GameDatabase(Path.Combine(temp.Path, "library.db"));
        var emulator = new Emulator { Id = "emu", Name = "Test", ExecutablePath = executable, CommandLineTemplate = "{rom}" };
        var importer = new RomImportService(database);

        var first = await importer.ImportAsync(romRoot, "Test System", emulator, new[] { "rom" }, recursive: true);
        var second = await importer.ImportAsync(romRoot, "Test System", emulator, new[] { ".rom" }, recursive: true);

        Assert.Equal(2, first.GamesAdded);
        Assert.Equal(2, second.DuplicatesSkipped);
        Assert.Equal(2, database.GetAllGames().Count);
        Assert.All(database.GetAllGames(), game => Assert.Equal("emu", game.EmulatorId));
    }

    [Fact]
    public void PlayStationEbootTitlesUseParamSfoAndGameFolderInsteadOfEboot()
    {
        using var temp = new TemporaryDirectory();
        string folderGame = Directory.CreateDirectory(Path.Combine(temp.Path, "Astro Bot")).FullName;
        string folderEboot = Path.Combine(folderGame, "eboot.bin");
        File.WriteAllBytes(folderEboot, new byte[] { 1, 2, 3 });
        Assert.Equal("Astro Bot", GameTitleResolver.ResolveTitle(folderEboot));

        string titleFolder = Directory.CreateDirectory(Path.Combine(temp.Path, "CUSA00900")).FullName;
        string appFolder = Directory.CreateDirectory(Path.Combine(titleFolder, "app0")).FullName;
        string sfoFolder = Directory.CreateDirectory(Path.Combine(titleFolder, "sce_sys")).FullName;
        File.WriteAllBytes(Path.Combine(sfoFolder, "param.sfo"), BuildParamSfo("Bloodborne"));
        string appEboot = Path.Combine(appFolder, "eboot.bin");
        File.WriteAllBytes(appEboot, new byte[] { 1, 2, 3 });
        Assert.Equal("Bloodborne", GameTitleResolver.ResolveTitle(appEboot));
        Assert.Equal("Ordinary Game", GameTitleResolver.ResolveTitle(Path.Combine(temp.Path, "Ordinary Game.pkg")));

        Assert.True(GameTitleResolver.TryRepairEbootTitle("eboot", appEboot, string.Empty, out string repaired));
        Assert.Equal("Bloodborne", repaired);
        Assert.False(GameTitleResolver.TryRepairEbootTitle("My Custom Name", appEboot, string.Empty, out _));
        Assert.False(GameTitleResolver.TryRepairEbootTitle("eboot", Path.Combine(temp.Path, "game.iso"), string.Empty, out _));
    }

    [Fact]
    public void PlayStationTitleIdUsesParamSfoAndPathOrTitleFallbacks()
    {
        using var temp = new TemporaryDirectory();
        string titleFolder = Directory.CreateDirectory(Path.Combine(temp.Path, "CUSA00900")).FullName;
        string appFolder = Directory.CreateDirectory(Path.Combine(titleFolder, "app0")).FullName;
        string sfoFolder = Directory.CreateDirectory(Path.Combine(titleFolder, "sce_sys")).FullName;
        File.WriteAllBytes(Path.Combine(sfoFolder, "param.sfo"),
            BuildParamSfo(("TITLE", "Bloodborne"), ("TITLE_ID", "CUSA00900")));
        string eboot = Path.Combine(appFolder, "eboot.bin");
        File.WriteAllBytes(eboot, new byte[] { 1 });
        Assert.Equal("CUSA-00900", GameTitleResolver.FindTitleId(eboot, string.Empty, "Bloodborne"));
        Assert.Equal("Bloodborne", GameTitleResolver.ReadParamSfoTitle(Path.Combine(sfoFolder, "param.sfo")));

        string ps5Folder = Directory.CreateDirectory(Path.Combine(temp.Path, "PPSA01234")).FullName;
        string ps5Eboot = Path.Combine(ps5Folder, "eboot.bin");
        File.WriteAllBytes(ps5Eboot, new byte[] { 1 });
        Assert.Equal("PPSA-01234", GameTitleResolver.FindTitleId(ps5Eboot));

        Assert.Equal("SLUS-20946", GameTitleResolver.FindTitleId(Path.Combine(temp.Path, "Game.iso"), string.Empty, "Gran Turismo 4 (SLUS-20946)"));
        Assert.Null(GameTitleResolver.FindTitleId(Path.Combine(temp.Path, "Ordinary Game.pkg"), string.Empty, "Ordinary Game"));
    }

    [Fact]
    public async Task RomImportNamesPlayStationEbootFilesFromParamSfoAndFolderAndRepairsOnlyGenericTitles()
    {
        using var temp = new TemporaryDirectory();
        string romRoot = Directory.CreateDirectory(Path.Combine(temp.Path, "roms")).FullName;
        string folderGame = Directory.CreateDirectory(Path.Combine(romRoot, "Returnal")).FullName;
        string eboot = Path.Combine(folderGame, "eboot.bin");
        File.WriteAllBytes(eboot, new byte[] { 1 });
        string executable = Path.Combine(temp.Path, "emulator.exe");
        File.WriteAllText(executable, "placeholder");
        var database = new GameDatabase(Path.Combine(temp.Path, "library.db"));
        var emulator = new Emulator { Id = "ps5", Name = "Test PS5", ExecutablePath = executable, CommandLineTemplate = "{rom}" };
        var importer = new RomImportService(database);

        var result = await importer.ImportAsync(romRoot, "PlayStation 5", emulator, new[] { ".bin" }, recursive: true);

        Assert.Equal(1, result.GamesAdded);
        var imported = Assert.Single(database.GetAllGames());
        Assert.Equal("Returnal", imported.Title);
        Assert.Equal(eboot, imported.RomPath);

        database.UpdateGameTitle(imported.Id, "eboot");
        database.UpdateGameFavorite(imported.Id, true);
        Assert.True(GameTitleResolver.TryRepairEbootTitle("eboot", imported.RomPath, string.Empty, out string repaired));
        database.UpdateGameTitle(imported.Id, repaired);
        var saved = database.GetGame(imported.Id)!;
        Assert.Equal("Returnal", saved.Title);
        Assert.True(saved.IsFavorite);
    }

    [Fact]
    public void DeleteGameRemovesGameAndPlaylistLinksOnly()
    {
        using var temp = new TemporaryDirectory();
        var database = new GameDatabase(Path.Combine(temp.Path, "library.db"));
        database.AddGame(new Game { Id = "keep", Title = "Keep", RomPath = "keep.rom" });
        database.AddGame(new Game { Id = "remove", Title = "Remove", RomPath = "remove.rom" });
        database.SavePlaylist(new SmartCollection { Id = "playlist", Name = "Playlist" });
        database.AddGameToPlaylist("playlist", "keep");
        database.AddGameToPlaylist("playlist", "remove");

        database.DeleteGame("remove");

        Assert.Null(database.GetGame("remove"));
        Assert.NotNull(database.GetGame("keep"));
        Assert.Equal(new[] { "keep" }, database.GetPlaylistGameIds("playlist"));
    }

    [Theory]
    [InlineData("", "\"C:\\roms\\game.iso\"")]
    [InlineData("--fullscreen", "\"C:\\roms\\game.iso\" --fullscreen")]
    [InlineData("--fullscreen {rom}", "--fullscreen \"C:\\roms\\game.iso\"")]
    [InlineData("%ROM%", "\"C:\\roms\\game.iso\"")]
    public void EmulatorLaunchArgumentsRetainLegacyRomFirstBehavior(string template, string expected)
    {
        var game = new Game { RomPath = @"C:\roms\game.iso", CommandLineArgs = template };
        Assert.Equal(expected, EmulatorLaunchArguments.Build(game));
    }

    [Fact]
    public void ExistingGameLauncherRoutesSteamAndRecordsSuccessfulLaunchWithoutStartingExternalGameInTest()
    {
        using var temp = new TemporaryDirectory();
        var database = new GameDatabase(Path.Combine(temp.Path, "library.db"));
        var game = new Game { Id = "steam_123", Title = "Test game", LaunchType = LaunchType.Steam, LauncherId = "123" };
        database.AddGame(game);
        var starter = new RecordingProcessStarter();
        var launcher = new GameLauncher(database, starter);

        Assert.True(launcher.LaunchGame(game));

        Assert.Equal("steam://rungameid/123", starter.LastStart!.FileName);
        Assert.True(starter.LastStart.UseShellExecute);
        Assert.Equal(1, database.GetGame(game.Id)!.TimesPlayed);
    }

    [Fact]
    public void EmulatorLaunchUsesConfiguredTemplateAndWorkingDirectory()
    {
        using var temp = new TemporaryDirectory();
        var executable = Path.Combine(temp.Path, "emulator.exe");
        var rom = Path.Combine(temp.Path, "game.iso");
        File.WriteAllText(executable, "placeholder");
        File.WriteAllText(rom, "placeholder");
        var database = new GameDatabase(Path.Combine(temp.Path, "library.db"));
        database.SaveEmulator(new Emulator { Id = "emu", Name = "Test", ExecutablePath = executable, WorkingDirectory = temp.Path });
        var game = new Game
        {
            Id = "rom_1", Title = "Test ROM", LaunchType = LaunchType.Emulator, EmulatorId = "emu",
            ExecutablePath = executable, RomPath = rom, CommandLineArgs = "--fullscreen {rom}"
        };
        database.AddGame(game);
        var starter = new RecordingProcessStarter { ReturnProcess = true };
        var launcher = new GameLauncher(database, starter);

        Assert.True(launcher.LaunchGame(game));

        Assert.Equal(executable, starter.LastStart!.FileName);
        Assert.Equal($"--fullscreen \"{rom}\"", starter.LastStart.Arguments);
        Assert.Equal(temp.Path, starter.LastStart.WorkingDirectory);
        Assert.Equal(1, database.GetGame(game.Id)!.TimesPlayed);
    }

    [Fact]
    public void EmulatorLaunchUsesCurrentEmulatorConfiguration()
    {
        using var temp = new TemporaryDirectory();
        var oldExecutable = Path.Combine(temp.Path, "old-emulator.exe");
        var currentExecutable = Path.Combine(temp.Path, "current-emulator.exe");
        var rom = Path.Combine(temp.Path, "game.iso");
        File.WriteAllText(oldExecutable, "old");
        File.WriteAllText(currentExecutable, "current");
        File.WriteAllText(rom, "rom");
        var database = new GameDatabase(Path.Combine(temp.Path, "library.db"));
        database.SaveEmulator(new Emulator
        {
            Id = "emu", Name = "Current emulator", ExecutablePath = currentExecutable,
            WorkingDirectory = temp.Path, CommandLineTemplate = "--current {rom}"
        });
        var game = new Game
        {
            Id = "rom-current", Title = "Current config", LaunchType = LaunchType.Emulator, EmulatorId = "emu",
            ExecutablePath = oldExecutable, RomPath = rom, CommandLineArgs = "--stale {rom}"
        };
        database.AddGame(game);
        var starter = new RecordingProcessStarter { ReturnProcess = true };

        Assert.True(new GameLauncher(database, starter).LaunchGame(game));
        Assert.Equal(currentExecutable, starter.LastStart!.FileName);
        Assert.Equal($"--current \"{rom}\"", starter.LastStart.Arguments);
    }

    [Fact]
    public void EmulatorLaunchDoesNotRecordPlayWhenProcessDoesNotStart()
    {
        using var temp = new TemporaryDirectory();
        var executable = Path.Combine(temp.Path, "emulator.exe");
        var rom = Path.Combine(temp.Path, "game.iso");
        File.WriteAllText(executable, "emulator");
        File.WriteAllText(rom, "rom");
        var database = new GameDatabase(Path.Combine(temp.Path, "library.db"));
        database.SaveEmulator(new Emulator { Id = "emu", Name = "Emulator", ExecutablePath = executable });
        var game = new Game
        {
            Id = "rom-failed", Title = "Failed launch", LaunchType = LaunchType.Emulator, EmulatorId = "emu",
            ExecutablePath = executable, RomPath = rom
        };
        database.AddGame(game);
        var starter = new RecordingProcessStarter();

        Assert.False(new GameLauncher(database, starter).LaunchGame(game));
        Assert.Equal(0, database.GetGame(game.Id)!.TimesPlayed);
    }

    private static byte[] BuildParamSfo(string title) => BuildParamSfo(new[] { ("TITLE", title) });

    private static byte[] BuildParamSfo(params (string Key, string Value)[] entries)
    {
        var keyTable = new List<byte>();
        var dataTable = new List<byte>();
        var table = new List<(ushort KeyOffset, uint DataLength, uint DataOffset)>();
        foreach (var (key, value) in entries)
        {
            ushort keyOffset = (ushort)keyTable.Count;
            keyTable.AddRange(System.Text.Encoding.ASCII.GetBytes(key));
            keyTable.Add(0);
            byte[] valueBytes = System.Text.Encoding.UTF8.GetBytes(value ?? string.Empty);
            table.Add((keyOffset, (uint)valueBytes.Length, (uint)dataTable.Count));
            dataTable.AddRange(valueBytes);
        }
        int keyTableStart = 20 + 16 * entries.Length;
        int dataTableStart = keyTableStart + keyTable.Count;
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(new byte[] { 0, (byte)'P', (byte)'S', (byte)'F' });
        writer.Write(0x00000101u);
        writer.Write((uint)keyTableStart);
        writer.Write((uint)dataTableStart);
        writer.Write((uint)entries.Length);
        foreach (var (keyOffset, dataLength, dataOffset) in table)
        {
            writer.Write(keyOffset);
            writer.Write((ushort)0x0404);
            writer.Write(dataLength);
            writer.Write(dataLength);
            writer.Write(dataOffset);
        }
        writer.Write(keyTable.ToArray());
        writer.Write(dataTable.ToArray());
        return stream.ToArray();
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ArcadiaTests_" + Guid.NewGuid().ToString("N"));
        public TemporaryDirectory() => Directory.CreateDirectory(Path);
        public void Dispose()
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            Directory.Delete(Path, recursive: true);
        }
    }

    private sealed class ProgressRecorder : IProgress<LibraryScanProgress>
    {
        public System.Collections.Generic.List<LibraryScanProgress> Items { get; } = new();
        public void Report(LibraryScanProgress value) => Items.Add(value);
    }

    private sealed class DiagnosticProgressRecorder(Action<DiagnosticProgress>? callback = null) : IProgress<DiagnosticProgress>
    {
        public System.Collections.Generic.List<DiagnosticProgress> Items { get; } = new();
        public void Report(DiagnosticProgress value)
        {
            lock (Items) Items.Add(value);
            callback?.Invoke(value);
        }
    }

    private sealed class RecordingProcessStarter : IGameProcessStarter
    {
        public ProcessStartInfo? LastStart { get; private set; }
        public bool ReturnProcess { get; set; }
        public Process? Start(ProcessStartInfo startInfo)
        {
            LastStart = startInfo;
            return ReturnProcess ? new Process() : null;
        }
    }

    private sealed class FakeReleaseProvider : IReleaseProvider
    {
        private readonly IReadOnlyList<ReleaseData>? _releases;
        private readonly Exception? _error;
        public FakeReleaseProvider(IReadOnlyList<ReleaseData> releases) => _releases = releases;
        public FakeReleaseProvider(Exception error) => _error = error;
        public Task<IReadOnlyList<ReleaseData>> GetReleasesAsync(string owner, string repository, CancellationToken cancellationToken = default) =>
            _error == null ? Task.FromResult(_releases!) : Task.FromException<IReadOnlyList<ReleaseData>>(_error);
    }
}
