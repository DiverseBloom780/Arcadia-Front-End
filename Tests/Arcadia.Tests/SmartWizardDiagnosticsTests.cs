using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Arcadia.Core.Models;
using Arcadia.Core.Services;
using Arcadia.SmartWizard;
using Xunit;

namespace Arcadia.Tests;

public sealed class SmartWizardDiagnosticsTests
{
    [Fact]
    public void EmulatorConfigReportsMissingMetadataAndDuplicates()
    {
        using var temp = new TemporaryDirectory();
        var executable = Path.Combine(temp.Path, "emulator.exe");
        File.WriteAllText(executable, "emulator");
        var database = new GameDatabase(Path.Combine(temp.Path, "library.db"));
        database.SaveEmulator(new Emulator
        {
            Id = "emu-1", Name = "Duplicate", ExecutablePath = executable,
            SupportedPlatforms = new List<string>(), SupportedExtensions = new List<string>(),
            CommandLineTemplate = "--bad \" {rom}"
        });
        database.SaveEmulator(new Emulator
        {
            Id = "emu-2", Name = "Duplicate", ExecutablePath = executable,
            SupportedPlatforms = new List<string> { "PS2" }, SupportedExtensions = new List<string> { ".iso" }
        });

        var results = new EmulatorConfigDiagnosticProvider()
            .Diagnose(new DiagnosticContext(database, Array.Empty<Game>(), null)).ToList();

        Assert.Contains(results, result => result.Id == "emulator.duplicate-name");
        Assert.Contains(results, result => result.Id == "emulator.duplicate-path");
        Assert.Contains(results, result => result.Id == "emulator.missing-platforms");
        Assert.Contains(results, result => result.Id == "emulator.missing-extensions");
        Assert.Contains(results, result => result.Id == "emulator.invalid-template");
    }

    [Fact]
    public void TeknoParrotReportsMalformedProfile()
    {
        using var temp = new TemporaryDirectory();
        var profile = Path.Combine(temp.Path, "profile.xml");
        File.WriteAllText(profile, "<GameProfile><GameName>Broken");
        var database = new GameDatabase(Path.Combine(temp.Path, "library.db"));
        database.AddGame(new Game
        {
            Id = "tekno", Title = "Tekno game", LaunchType = LaunchType.TeknoParrot,
            TeknoParrotProfilePath = profile
        });

        var results = new TeknoParrotDiagnosticProvider()
            .Diagnose(new DiagnosticContext(database, database.GetAllGames(), null)).ToList();

        Assert.Contains(results, result => result.Id.StartsWith("teknoparrot.profile-invalid", StringComparison.Ordinal) &&
                                           result.GameId == "tekno");
    }

    [Fact]
    public void LibraryReportsMissingCoverFileAndDuplicate()
    {
        using var temp = new TemporaryDirectory();
        var database = new GameDatabase(Path.Combine(temp.Path, "library.db"));
        database.AddGame(new Game
        {
            Id = "duplicate-1", Title = "Same Game", Platform = "PS2",
            BoxArtPath = Path.Combine(temp.Path, "missing-cover.png")
        });
        database.AddGame(new Game
        {
            Id = "duplicate-2", Title = "same game", Platform = "ps2"
        });

        var results = new LibraryDiagnosticProvider()
            .Diagnose(new DiagnosticContext(database, database.GetAllGames(), null)).ToList();

        Assert.Contains(results, result => result.Id == "missing-cover-art-file:duplicate-1");
        Assert.Contains(results, result => result.Id == "duplicate-game:duplicate-1");
        Assert.Contains(results, result => result.Id == "duplicate-game:duplicate-2");
    }

    [Fact]
    public void MediaRepairCanBeRolledBack()
    {
        using var temp = new TemporaryDirectory();
        var database = new GameDatabase(Path.Combine(temp.Path, "library.db"));
        var missingFanArt = Path.Combine(temp.Path, "missing-fan-art.jpg");
        database.AddGame(new Game { Id = "media", Title = "Media game", FanArtPath = missingFanArt });
        var wizard = new SmartWizardService(database);

        var preview = wizard.PreviewMediaRepair("media", "FanArtPath");
        wizard.ApplyMediaRepair(preview);
        Assert.Equal(string.Empty, database.GetGame("media")!.FanArtPath);

        var history = wizard.GetRepairHistory();
        Assert.Single(history);
        Assert.Equal("media", history[0].RepairKind);

        wizard.RollbackRepair(0);
        Assert.Equal(missingFanArt, database.GetGame("media")!.FanArtPath);
    }

    [Fact]
    public void AssistantFiltersFindingsAndFindsGame()
    {
        var suggestions = new List<WizardSuggestion>
        {
            new() { GameId = "halo", GameTitle = "Halo", DiagnosticId = "missing-cover-art:halo", Title = "Halo: missing cover art", Severity = SuggestionSeverity.Low },
            new() { GameId = "gt", GameTitle = "Gran Turismo", DiagnosticId = "missing-game-file:gt", Title = "Gran Turismo: missing game file", Severity = SuggestionSeverity.High }
        };
        var assistant = new SmartWizardAssistant();

        var art = assistant.Interpret("cover art", suggestions);
        Assert.Single(art.Suggestions);
        Assert.Equal("missing-cover-art:halo", art.Suggestions[0].DiagnosticId);

        var game = assistant.Interpret("why won't Halo launch", suggestions);
        Assert.Contains(game.Suggestions, suggestion => suggestion.GameId == "halo");

        var help = assistant.Interpret("help", suggestions);
        Assert.Contains("cover", help.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void HardwareReportsMissingControllerForMultiplayerLibrary()
    {
        using var temp = new TemporaryDirectory();
        var database = new GameDatabase(Path.Combine(temp.Path, "library.db"));
        var game = new Game { Id = "multiplayer", Title = "Multiplayer game", PlayerCount = 2 };

        var results = new HardwareDiagnosticProvider(() => false)
            .Diagnose(new DiagnosticContext(database, new[] { game }, null)).ToList();

        Assert.Contains(results, result => result.Id == "hardware.no-gamepad");
    }

    [Fact]
    public void EmulatorRepairPreviewsSelectedFieldsBacksUpAndRollsBack()
    {
        using var temp = new TemporaryDirectory();
        var executable = Path.Combine(temp.Path, "xemu.exe");
        File.WriteAllText(executable, "emulator");
        var database = new GameDatabase(Path.Combine(temp.Path, "library.db"));
        database.SaveEmulator(new Emulator
        {
            Id = "xemu", Name = "xemu", ExecutablePath = executable, CommandLineTemplate = "{rom}"
        });
        var repairs = new EmulatorRepairService(database);

        var preview = repairs.Preview("xemu");

        Assert.True(preview.HasChanges);
        Assert.Contains(preview.Changes, change => change.Field == "SupportedPlatforms");
        Assert.Contains(preview.Changes, change => change.Field == "SupportedExtensions");
        Assert.Contains(preview.Changes, change => change.Field == "CommandLineTemplate" && change.After == "-dvd_path \"{rom}\"");
        Assert.Contains(preview.Changes, change => change.Field == "WorkingDirectory");

        repairs.Apply(preview, new[] { "SupportedPlatforms", "SupportedExtensions", "CommandLineTemplate" });
        var saved = database.GetEmulator("xemu")!;
        Assert.Equal("xemu", saved.Name);
        Assert.Contains("Original Xbox", saved.SupportedPlatforms);
        Assert.Equal("-dvd_path \"{rom}\"", saved.CommandLineTemplate);
        Assert.Equal(string.Empty, saved.WorkingDirectory);
        var history = Assert.Single(repairs.GetHistory());
        Assert.True(File.Exists(history.BackupPath));

        repairs.Rollback(0);
        var restored = database.GetEmulator("xemu")!;
        Assert.Empty(restored.SupportedPlatforms);
        Assert.Equal("{rom}", restored.CommandLineTemplate);
        Assert.Equal(string.Empty, restored.WorkingDirectory);
        Assert.Empty(repairs.GetHistory());
    }

    [Fact]
    public void EmulatorRepairRejectsAStalePreviewAndReportsMissingBios()
    {
        using var temp = new TemporaryDirectory();
        var executable = Path.Combine(temp.Path, "xemu.exe");
        File.WriteAllText(executable, "emulator");
        var missingBios = Path.Combine(temp.Path, "bios.bin");
        var database = new GameDatabase(Path.Combine(temp.Path, "library.db"));
        database.SaveEmulator(new Emulator
        {
            Id = "xemu", Name = "xemu", ExecutablePath = executable,
            SupportedPlatforms = { "Original Xbox" }, SupportedExtensions = { ".iso" },
            CommandLineTemplate = "-dvd_path \"{rom}\"",
            BiosRequirements = new List<BiosRequirement>
            {
                new() { Name = "Xbox BIOS", FileName = "bios.bin", ExpectedPath = missingBios }
            }
        });
        var repairs = new EmulatorRepairService(database);
        var preview = repairs.Preview("xemu");

        Assert.Contains(preview.Warnings, warning => warning.Contains("bios.bin", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(preview.Changes, change => change.Field.Contains("Bios", StringComparison.OrdinalIgnoreCase));

        var edited = database.GetEmulator("xemu")!;
        edited.Version = "changed during preview";
        database.SaveEmulator(edited);
        Assert.Throws<InvalidOperationException>(() =>
            repairs.Apply(preview, preview.Changes.Select(change => change.Field).ToList()));
        Assert.Empty(repairs.GetHistory());
    }

    [Fact]
    public void LibraryLaunchCheckUsesCurrentEmulatorConfigNotStaleGameExecutable()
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
            Id = "game", Title = "Game", LaunchType = LaunchType.Emulator, EmulatorId = "emu", RomPath = rom
        };
        database.AddGame(game);

        var results = new LibraryDiagnosticProvider()
            .Diagnose(new DiagnosticContext(database, new[] { game }, null)).ToList();

        Assert.DoesNotContain(results, result => result.Id.StartsWith("invalid-launch-configuration", StringComparison.Ordinal));
    }

    [Fact]
    public void AssistantFindsANamedEmulatorRepair()
    {
        var suggestions = new List<WizardSuggestion>
        {
            new()
            {
                AffectedItem = "xemu", EmulatorId = "xemu", DiagnosticId = "emulator.missing-platforms",
                Title = "xemu: no supported platform", Description = "Add a platform.",
                ActionLabel = "Preview Repair", ActionAvailable = true
            },
            new() { GameTitle = "Halo", DiagnosticId = "missing-game-file:halo", Title = "Halo: missing file" }
        };

        var reply = new SmartWizardAssistant().Interpret("fix xemu", suggestions);

        Assert.Equal(AssistantIntent.EmulatorRepair, reply.Intent);
        Assert.Single(reply.Suggestions);
        Assert.Equal("xemu", reply.Suggestions[0].EmulatorId);
    }

    [Fact]
    public async Task AssistantScanRequestRunsTheConfiguredDiagnosticProviders()
    {
        using var temp = new TemporaryDirectory();
        var database = new GameDatabase(Path.Combine(temp.Path, "library.db"));
        int calls = 0;
        var wizard = new SmartWizardService(database, providers: new[] { new CountingDiagnosticProvider(() => calls++) });

        var reply = await wizard.AskAsync("scan emulators");

        Assert.Equal(AssistantIntent.EmulatorScan, reply.Intent);
        Assert.True(calls > 0);
    }

    private sealed class CountingDiagnosticProvider : IDiagnosticProvider
    {
        private readonly Action _onDiagnose;
        public CountingDiagnosticProvider(Action onDiagnose) => _onDiagnose = onDiagnose;
        public string Id => "counting";
        public IEnumerable<DiagnosticResult> Diagnose(DiagnosticContext context)
        {
            _onDiagnose();
            return Array.Empty<DiagnosticResult>();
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
