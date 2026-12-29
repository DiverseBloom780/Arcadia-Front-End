using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Arcadia.Core.Models;
using Arcadia.Core.Services;
using Microsoft.Data.Sqlite;

namespace Arcadia.Tests;

public sealed class AdvancedLibraryTests
{
    [Fact]
    public void LegacyDatabaseGainsAdditiveProfileAndPlaylistTablesWithoutLosingRows()
    {
        using var temp = new TemporaryDirectory();
        string path = Path.Combine(temp.Path, "legacy.db");
        using (var connection = new SqliteConnection($"Data Source={path};"))
        {
            connection.Open();
            using var command = new SqliteCommand("""
                CREATE TABLE Games (Id TEXT PRIMARY KEY, Title TEXT NOT NULL, Platform TEXT, EmulatorId TEXT);
                INSERT INTO Games (Id, Title, Platform, EmulatorId) VALUES ('legacy', 'Legacy game', 'PS2', 'pcsx2');
                """, connection);
            command.ExecuteNonQuery();
        }

        var database = new GameDatabase(path);
        var game = Assert.Single(database.GetAllGames());

        Assert.Equal("Legacy game", game.Title);
        Assert.Equal(string.Empty, game.EmulatorProfileId);
        Assert.Empty(database.GetPlaylists());

        database.SavePlaylist(new SmartCollection { Id = "favorites", Name = "Favourites", Rules = new List<SmartCollectionRule> { new() { Field = SmartCollectionField.IsFavorite, Operator = SmartCollectionOperator.IsTrue } } });
        database.AddGameToPlaylist("favorites", "legacy");
        Assert.Equal("Favourites", Assert.Single(database.GetPlaylists()).Name);
        Assert.Equal("legacy", Assert.Single(database.GetPlaylistGameIds("favorites")));
        Assert.Equal("Legacy game", database.GetGame("legacy")!.Title);
    }

    [Fact]
    public void SmartCollectionRulesMatchPlatformGenreAndFavorites()
    {
        var collection = new SmartCollection
        {
            MatchAll = true,
            Rules =
            {
                new SmartCollectionRule { Field = SmartCollectionField.Platform, Operator = SmartCollectionOperator.Equals, Value = "PS2" },
                new SmartCollectionRule { Field = SmartCollectionField.Genre, Operator = SmartCollectionOperator.Contains, Value = "Racing" },
                new SmartCollectionRule { Field = SmartCollectionField.IsFavorite, Operator = SmartCollectionOperator.IsTrue }
            }
        };
        var matching = new Game { Id = "match", Title = "Match", Platform = "PS2", Genre = "Racing", IsFavorite = true };
        var wrongPlatform = new Game { Id = "platform", Platform = "PS3", Genre = "Racing", IsFavorite = true };
        var wrongFavorite = new Game { Id = "favorite", Platform = "PS2", Genre = "Racing" };

        Assert.True(SmartCollectionEvaluator.Matches(matching, collection));
        Assert.False(SmartCollectionEvaluator.Matches(wrongPlatform, collection));
        Assert.False(SmartCollectionEvaluator.Matches(wrongFavorite, collection));

        collection.MatchAll = false;
        Assert.True(SmartCollectionEvaluator.Matches(wrongFavorite, collection));
    }

    [Fact]
    public void LibraryFilterSupportsSearchYearsFavoritesAndRecentPlay()
    {
        var now = DateTime.Now;
        var games = new[]
        {
            new Game { Id = "one", Title = "Gran Turismo", Platform = "PS2", Genre = "Racing", ReleaseYear = 2001, IsFavorite = true, LastPlayed = now.AddDays(-2), Tags = { "classic" } },
            new Game { Id = "two", Title = "Gran Turismo 2", Platform = "PS2", Genre = "Racing", ReleaseYear = 1999, LastPlayed = now.AddDays(-60) },
            new Game { Id = "three", Title = "Other", Platform = "PS3", Genre = "Action", ReleaseYear = 2010 }
        };

        var result = new LibraryFilter
        {
            SearchText = "turismo", Platform = "PS2", MinimumYear = 2000, FavoritesOnly = true, RecentlyPlayedOnly = true, Tag = "classic"
        }.Apply(games).ToList();

        Assert.Single(result);
        Assert.Equal("one", result[0].Id);
        Assert.Empty(new LibraryFilter { RecentlyPlayedOnly = true }.Apply(games).Where(game => game.Id == "two"));
    }

    [Fact]
    public void DuplicateReviewGroupsWithoutDeletingAndRequiresConfirmationForBackedUpRemoval()
    {
        using var temp = new TemporaryDirectory();
        var database = new GameDatabase(Path.Combine(temp.Path, "library.db"));
        database.AddGame(new Game { Id = "duplicate-a", Title = "Sonic", Platform = "PS2", Genre = "Platformer" });
        database.AddGame(new Game { Id = "duplicate-b", Title = "Sonic", Platform = "PS2" });
        database.AddGame(new Game { Id = "other", Title = "Sonic", Platform = "PS3" });
        var service = new DuplicateReviewService(database);

        var groups = service.FindGroups();

        Assert.Single(groups);
        Assert.Equal(2, groups[0].Games.Count);
        Assert.Equal("duplicate-a", groups[0].SuggestedKeeper!.Id);
        Assert.Equal(3, database.GetAllGames().Count);
        Assert.Throws<InvalidOperationException>(() => service.DeleteDuplicates(groups[0].Games.Take(1).ToList(), false, Path.Combine(temp.Path, "backup")));

        var result = service.DeleteDuplicates(groups[0].Games.Where(game => game.Id == "duplicate-b").ToList(), true, Path.Combine(temp.Path, "backup"));

        Assert.Equal(1, result.DeletedCount);
        Assert.True(File.Exists(result.BackupPath));
        Assert.Equal(2, database.GetAllGames().Count);
    }

    [Fact]
    public void PerGameProfilePersistsAndProfileTemplateOverridesEmulatorDefault()
    {
        using var temp = new TemporaryDirectory();
        string executable = Path.Combine(temp.Path, "emulator.exe");
        string rom = Path.Combine(temp.Path, "game.iso");
        File.WriteAllText(executable, "placeholder");
        File.WriteAllText(rom, "placeholder");
        var database = new GameDatabase(Path.Combine(temp.Path, "library.db"));
        database.SaveEmulator(new Emulator
        {
            Id = "emu",
            Name = "Emulator",
            ExecutablePath = executable,
            SupportedPlatforms = new List<string> { "PS2" },
            SupportedExtensions = new List<string> { ".iso" },
            CommandLineTemplate = "--default {rom}",
            Profiles = new List<EmulatorProfile>
            {
                new() { Id = "fast", Name = "Fast", CommandLineTemplate = "--fast {rom}" }
            }
        });
        var game = new Game { Id = "profile-game", Title = "Profile game", RomPath = rom, EmulatorId = "emu", LaunchType = LaunchType.Emulator, EmulatorProfileId = "fast" };
        database.AddGame(game);
        database.UpdateGameProfile(game.Id, "fast");

        var loaded = database.GetGame(game.Id)!;
        Assert.Equal("fast", loaded.EmulatorProfileId);
        var starter = new RecordingStarter();
        var launcher = new GameLauncher(database, starter);
        Assert.True(launcher.LaunchGame(loaded));
        Assert.Equal($"--fast \"{rom}\"", starter.LastStart!.Arguments);
    }

    private sealed class RecordingStarter : IGameProcessStarter
    {
        public ProcessStartInfo? LastStart { get; private set; }
        public Process? Start(ProcessStartInfo startInfo) { LastStart = startInfo; return new Process(); }
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "arcadia-advanced-tests-" + Guid.NewGuid().ToString("N"));
        public TemporaryDirectory() => Directory.CreateDirectory(Path);
        public void Dispose()
        {
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(Path, recursive: true); } catch (IOException) { }
        }
    }
}
