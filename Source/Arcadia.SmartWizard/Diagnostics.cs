using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Arcadia.Core.Models;
using Arcadia.Core.Services;

namespace Arcadia.SmartWizard;

public enum DiagnosticSeverity { Information, Warning, Error, Critical }

public sealed class DiagnosticResult
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string ProviderId { get; init; } = string.Empty;
    public DiagnosticSeverity Severity { get; init; }
    public string AffectedItem { get; init; } = string.Empty;
    public string Explanation { get; init; } = string.Empty;
    public string ProposedRepair { get; init; } = string.Empty;
    public bool SupportsAutomaticRepair { get; init; }
    public string? GameId { get; init; }
    public string? EmulatorId { get; init; }
    public string? RepairTarget { get; init; }
}

public interface IDiagnosticProvider
{
    string Id { get; }
    IEnumerable<DiagnosticResult> Diagnose(DiagnosticContext context);
}

public interface IAsyncDiagnosticProvider
{
    string Id { get; }
    Task<IEnumerable<DiagnosticResult>> DiagnoseAsync(DiagnosticContext context, CancellationToken cancellationToken = default);
}

public sealed record DiagnosticProgress(string ProviderId, string Message, int CompletedItems, int TotalItems,
    int CompletedProviders, int TotalProviders);

public interface IProgressDiagnosticProvider
{
    Task<IEnumerable<DiagnosticResult>> DiagnoseAsync(DiagnosticContext context,
        IProgress<DiagnosticProgress>? progress, CancellationToken cancellationToken = default);
}

public sealed class DiagnosticContext
{
    public DiagnosticContext(GameDatabase database, IReadOnlyList<Game> games, SettingsManager? settingsManager)
    { Database = database; Games = games; SettingsManager = settingsManager; }
    public GameDatabase Database { get; }
    public IReadOnlyList<Game> Games { get; }
    public SettingsManager? SettingsManager { get; }
}

public sealed class LibraryDiagnosticProvider : IDiagnosticProvider, IProgressDiagnosticProvider
{
    public string Id => "library";

    public IEnumerable<DiagnosticResult> Diagnose(DiagnosticContext context) =>
        DiagnoseCore(context, null, CancellationToken.None);

    public Task<IEnumerable<DiagnosticResult>> DiagnoseAsync(DiagnosticContext context,
        IProgress<DiagnosticProgress>? progress, CancellationToken cancellationToken = default) =>
        Task.Run<IEnumerable<DiagnosticResult>>(() => DiagnoseCore(context, progress, cancellationToken).ToArray(), cancellationToken);

    private IEnumerable<DiagnosticResult> DiagnoseCore(DiagnosticContext context,
        IProgress<DiagnosticProgress>? progress, CancellationToken cancellationToken)
    {
        var emulators = context.Database.GetAllEmulators().ToDictionary(e => e.Id, StringComparer.OrdinalIgnoreCase);
        int completed = 0;
        foreach (var game in context.Games)
        {
            cancellationToken.ThrowIfCancellationRequested();
            completed++;
            if (completed == 1 || completed % 100 == 0 || completed == context.Games.Count)
                progress?.Report(new DiagnosticProgress(Id, $"Checking {game.Title}", completed, context.Games.Count, 0, 0));
            if (string.IsNullOrWhiteSpace(game.BoxArtPath))
                yield return Result("missing-cover-art", game, DiagnosticSeverity.Information,
                    "This game is missing cover art.", "Download available cover art, or select a cover image in the game metadata editor.", true, "BoxArtPath");
            else if (!File.Exists(game.BoxArtPath))
                yield return Result("missing-cover-art-file", game, DiagnosticSeverity.Information,
                    "The referenced cover art file is missing.", "Download available cover art, or clear the missing reference.", true, "BoxArtPath");
            if (string.IsNullOrWhiteSpace(game.Description))
                yield return Result("missing-description", game, DiagnosticSeverity.Information,
                    "This game has no description.", "Add a description in the game metadata editor.", false);
            var filePath = !string.IsNullOrWhiteSpace(game.RomPath) ? game.RomPath : game.ExecutablePath;
            if (!string.IsNullOrWhiteSpace(filePath) && !File.Exists(filePath) && !Directory.Exists(filePath))
            {
                bool disconnected = IsOnUnavailableDrive(filePath);
                yield return Result("missing-game-file", game, disconnected ? DiagnosticSeverity.Warning : DiagnosticSeverity.Error,
                    disconnected ? "The game file is on a storage device that is currently unavailable." : "The configured game file cannot be found.",
                    "Choose the correct file, preview the proposed path, then confirm the repair.", false);
            }

            if (game.LaunchType == LaunchType.Emulator)
            {
                if (string.IsNullOrWhiteSpace(game.EmulatorId) || !emulators.TryGetValue(game.EmulatorId, out var emulator))
                    yield return Result("missing-emulator", game, DiagnosticSeverity.Error, "The selected emulator configuration is missing.", "Add or select a valid emulator configuration.", false);
                else
                {
                    if (!File.Exists(emulator.ExecutablePath))
                        yield return Result("missing-emulator-executable", game, DiagnosticSeverity.Error, "The configured emulator executable cannot be found.", "Choose the emulator executable and update its configuration.", false);
                    if (!string.IsNullOrWhiteSpace(emulator.WorkingDirectory) && !Directory.Exists(emulator.WorkingDirectory))
                        yield return Result("invalid-working-directory", game, DiagnosticSeverity.Warning, "The emulator working directory does not exist.", "Choose an existing working directory.", false);
                    foreach (var bios in (emulator.BiosRequirements ?? new List<BiosRequirement>()).Where(requirement => !requirement.IsOptional))
                    {
                        var biosPath = !string.IsNullOrWhiteSpace(bios.ExpectedPath) ? bios.ExpectedPath :
                            Path.Combine(emulator.WorkingDirectory ?? string.Empty, bios.FileName ?? string.Empty);
                        if (!File.Exists(biosPath))
                            yield return Result("missing-emulator-requirement", game, DiagnosticSeverity.Warning,
                                $"Required user-supplied emulator file '{bios.FileName}' is missing.",
                                "Provide the required file from a lawful source and set its path in the emulator configuration.", false);
                    }
                }
                if (string.IsNullOrWhiteSpace(game.RomPath))
                    yield return Result("invalid-launch-configuration", game, DiagnosticSeverity.Error, "The emulator launch configuration needs a ROM path.", "Choose the game's ROM file, then preview the repair.", false);
                if (HasUnbalancedQuotes(game.CommandLineArgs))
                    yield return Result("invalid-launch-arguments", game, DiagnosticSeverity.Error, "The emulator launch arguments contain an unmatched quote.", "Correct the launch arguments before starting the game.", false);
            }
            else if (game.LaunchType == LaunchType.Standalone && string.IsNullOrWhiteSpace(game.ExecutablePath))
                yield return Result("invalid-launch-configuration", game, DiagnosticSeverity.Error, "The standalone game has no executable configured.", "Set the game's executable path.", false);
            else if (game.LaunchType == LaunchType.Steam && string.IsNullOrWhiteSpace(game.LauncherId))
                yield return Result("invalid-launch-configuration", game, DiagnosticSeverity.Error, "The Steam application ID is missing.", "Set the Steam application ID.", false);
            else if (game.LaunchType == LaunchType.EpicGames && string.IsNullOrWhiteSpace(game.LauncherId))
                yield return Result("invalid-launch-configuration", game, DiagnosticSeverity.Error, "The Epic Games application identifier is missing.", "Set the Epic Games application identifier.", false);
            else if (game.LaunchType == LaunchType.GOG && string.IsNullOrWhiteSpace(game.LauncherId) &&
                     (string.IsNullOrWhiteSpace(game.ExecutablePath) || !File.Exists(game.ExecutablePath)))
                yield return Result("invalid-launch-configuration", game, DiagnosticSeverity.Error, "The GOG game needs an application ID or an existing executable.", "Set a GOG application ID or executable path.", false);
            else if (game.LaunchType == LaunchType.TeknoParrot &&
                     (string.IsNullOrWhiteSpace(game.TeknoParrotProfilePath) || !File.Exists(game.TeknoParrotProfilePath)))
                yield return Result("invalid-launch-configuration", game, DiagnosticSeverity.Error, "The TeknoParrot profile is missing or unavailable.", "Select an existing TeknoParrot profile.", false);

            foreach (var media in new[] { (Name: "Fan art", Path: game.FanArtPath, Column: "FanArtPath"), (Name: "Logo", Path: game.LogoPath, Column: "LogoPath") })
                if (!string.IsNullOrWhiteSpace(media.Path) && !File.Exists(media.Path))
                    yield return Result("missing-media", game, DiagnosticSeverity.Information, $"The referenced {media.Name} file is missing.", "Clear or replace the media reference.", false, media.Column);
        }

        foreach (var group in context.Games
                     .GroupBy(game => (Title: game.Title.Trim().ToLowerInvariant(), Platform: game.Platform.Trim().ToLowerInvariant()))
                     .Where(group => group.Count() > 1))
        {
            foreach (var game in group)
                yield return Result("duplicate-game", game, DiagnosticSeverity.Information,
                    "Another library entry has the same title and platform.",
                    "Review the duplicate and keep the correct entry.", false);
        }

        foreach (var emulator in emulators.Values)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!File.Exists(emulator.ExecutablePath))
                yield return new DiagnosticResult { ProviderId = Id, Severity = DiagnosticSeverity.Error, AffectedItem = emulator.Name,
                    Explanation = "The emulator executable cannot be found.", ProposedRepair = "Update the emulator executable path.", SupportsAutomaticRepair = false };
            if (!string.IsNullOrWhiteSpace(emulator.WorkingDirectory) && !Directory.Exists(emulator.WorkingDirectory))
                yield return new DiagnosticResult { ProviderId = Id, Severity = DiagnosticSeverity.Warning, AffectedItem = emulator.Name,
                    Explanation = "The emulator working directory does not exist.", ProposedRepair = "Set an existing working directory.", SupportsAutomaticRepair = false };
        }

        if (!string.IsNullOrWhiteSpace(context.SettingsManager?.LastLoadError))
            yield return new DiagnosticResult { ProviderId = Id, Severity = DiagnosticSeverity.Error, AffectedItem = "Arcadia settings",
                Explanation = "The settings file could not be loaded: " + context.SettingsManager.LastLoadError,
                ProposedRepair = context.SettingsManager.RecoveryCopyPath == null ? "Review the settings file and restore a valid backup." : "A recovery copy was saved to " + context.SettingsManager.RecoveryCopyPath,
                SupportsAutomaticRepair = false };

        string databaseHealth = context.Database.CheckHealth();
        if (!string.Equals(databaseHealth, "ok", StringComparison.OrdinalIgnoreCase))
            yield return new DiagnosticResult { ProviderId = Id, Severity = DiagnosticSeverity.Critical, AffectedItem = "Arcadia library database",
                Explanation = "SQLite reported a database integrity problem: " + databaseHealth,
                ProposedRepair = "Back up the database and investigate before attempting a repair.", SupportsAutomaticRepair = false };
    }

    private DiagnosticResult Result(string code, Game game, DiagnosticSeverity severity, string explanation, string repair, bool automatic, string? repairTarget = null) =>
        new() { Id = code + ":" + game.Id, ProviderId = Id, Severity = severity, AffectedItem = game.Title, GameId = game.Id,
            Explanation = explanation, ProposedRepair = repair, SupportsAutomaticRepair = automatic, RepairTarget = repairTarget };

    private static bool IsOnUnavailableDrive(string path)
    {
        try
        {
            var root = Path.GetPathRoot(Path.GetFullPath(path));
            return !string.IsNullOrWhiteSpace(root) && root.Length >= 2 && root[1] == ':' && !Directory.Exists(root);
        }
        catch { return false; }
    }

    private static bool HasUnbalancedQuotes(string? value)
    {
        if (string.IsNullOrEmpty(value)) return false;
        int quoteCount = 0;
        for (int index = 0; index < value.Length; index++)
            if (value[index] == '"' && (index == 0 || value[index - 1] != '\\')) quoteCount++;
        return quoteCount % 2 != 0;
    }
}

/// <summary>Per-game launch readiness checks. A passing result means configuration checks passed; it cannot guarantee gameplay.</summary>
public sealed class GameLaunchDoctor
{
    private readonly GameDatabase _database;
    public GameLaunchDoctor(GameDatabase database) => _database = database;
    public IReadOnlyList<DiagnosticResult> Diagnose(Game game)
    {
        var context = new DiagnosticContext(_database, new[] { game }, null);
        return new LibraryDiagnosticProvider().Diagnose(context)
            .Where(result => result.Id.StartsWith("invalid-launch", StringComparison.Ordinal) ||
                             result.Id.StartsWith("missing-game-file", StringComparison.Ordinal) ||
                             result.Id.StartsWith("missing-emulator", StringComparison.Ordinal) ||
                             result.Id.StartsWith("invalid-working-directory", StringComparison.Ordinal))
            .ToArray();
    }
}

public sealed class PathRepairPreview
{
    public string GameId { get; init; } = string.Empty;
    public string GameTitle { get; init; } = string.Empty;
    public string CurrentPath { get; init; } = string.Empty;
    public string ProposedPath { get; init; } = string.Empty;
    public bool UpdatesRomPath { get; init; }
}

public sealed class RepairHistoryEntry
{
    public DateTime AppliedAt { get; set; }
    public string GameId { get; set; } = string.Empty;
    public string GameTitle { get; set; } = string.Empty;
    public string PreviousPath { get; set; } = string.Empty;
    public string NewPath { get; set; } = string.Empty;
    public bool UpdatesRomPath { get; set; }
    public string RepairKind { get; set; } = "path";
    public string MediaColumn { get; set; } = string.Empty;
}

public sealed class MediaRepairPreview
{
    public string GameId { get; init; } = string.Empty;
    public string GameTitle { get; init; } = string.Empty;
    public string Column { get; init; } = string.Empty;
    public string CurrentValue { get; init; } = string.Empty;
    public string ProposedValue { get; init; } = string.Empty;
}
