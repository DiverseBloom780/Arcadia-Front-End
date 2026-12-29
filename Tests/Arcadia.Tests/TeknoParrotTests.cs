using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Arcadia.Core.Models;
using Arcadia.Core.Services;
using Arcadia.Launchers;
using Xunit;

namespace Arcadia.Tests;

public sealed class TeknoParrotTests
{
    [Fact]
    public void IntegrationReadsConfiguredProfilesAndGamePath()
    {
        using var temp = new TemporaryDirectory();
        var profiles = Path.Combine(temp.Path, "UserProfiles");
        Directory.CreateDirectory(profiles);
        var gamePath = Path.Combine(temp.Path, "game.exe");
        File.WriteAllText(gamePath, "game");
        File.WriteAllText(Path.Combine(profiles, "profile.xml"),
            $"<GameProfile><GameName>Test Game</GameName><GamePath>{gamePath}</GamePath></GameProfile>");

        var games = new TeknoParrotIntegration(temp.Path).DetectInstalledGames();

        var game = Assert.Single(games);
        Assert.Equal("Test Game", game.Title);
        Assert.Equal(gamePath, game.RomPath);
    }

    [Fact]
    public void LauncherRejectsMissingTeknoParrotGamePath()
    {
        using var temp = new TemporaryDirectory();
        var profile = Path.Combine(temp.Path, "profile.xml");
        File.WriteAllText(profile,
            $"<GameProfile><GameName>Missing Game</GameName><GamePath>{Path.Combine(temp.Path, "missing.exe")}</GamePath></GameProfile>");
        var teknoParrot = Path.Combine(temp.Path, "TeknoParrotUi.exe");
        File.WriteAllText(teknoParrot, "tekno");
        var database = new GameDatabase(Path.Combine(temp.Path, "library.db"));
        var game = new Game
        {
            Id = "tekno-missing", Title = "Missing Game", LaunchType = LaunchType.TeknoParrot,
            TeknoParrotProfilePath = profile
        };
        database.AddGame(game);
        var starter = new RecordingStarter { ReturnProcess = true };

        var launcher = new GameLauncher(database, starter, teknoParrotExecutablePath: teknoParrot);

        Assert.False(launcher.LaunchGame(game));
        Assert.Contains("game path", launcher.LastLaunchError, StringComparison.OrdinalIgnoreCase);
        Assert.Null(starter.LastStart);
    }

    [Fact]
    public void LauncherUsesConfiguredTeknoParrotExecutable()
    {
        using var temp = new TemporaryDirectory();
        var gamePath = Path.Combine(temp.Path, "game.exe");
        File.WriteAllText(gamePath, "game");
        var profile = Path.Combine(temp.Path, "profile.xml");
        File.WriteAllText(profile,
            $"<GameProfile><GameName>Working Game</GameName><GamePath>{gamePath}</GamePath></GameProfile>");
        var teknoParrot = Path.Combine(temp.Path, "TeknoParrotUi.exe");
        File.WriteAllText(teknoParrot, "tekno");
        var database = new GameDatabase(Path.Combine(temp.Path, "library.db"));
        var game = new Game
        {
            Id = "tekno-working", Title = "Working Game", LaunchType = LaunchType.TeknoParrot,
            TeknoParrotProfilePath = profile
        };
        database.AddGame(game);
        var starter = new RecordingStarter { ReturnProcess = true };

        var launcher = new GameLauncher(database, starter, teknoParrotExecutablePath: teknoParrot);

        Assert.True(launcher.LaunchGame(game));
        Assert.Equal(teknoParrot, starter.LastStart!.FileName);
        Assert.Contains("--profile", starter.LastStart.Arguments, StringComparison.OrdinalIgnoreCase);
    }

    private sealed class RecordingStarter : IGameProcessStarter
    {
        public ProcessStartInfo? LastStart { get; private set; }
        public bool ReturnProcess { get; set; }

        public Process? Start(ProcessStartInfo startInfo)
        {
            LastStart = startInfo;
            return ReturnProcess ? new Process() : null;
        }
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        public TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "arcadia-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            try { Directory.Delete(Path, true); } catch { }
        }
    }
}
