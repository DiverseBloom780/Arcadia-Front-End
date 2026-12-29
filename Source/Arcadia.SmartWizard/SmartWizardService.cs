using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Arcadia.Core.Models;
using Arcadia.Core.Services;
using Arcadia.Media;

namespace Arcadia.SmartWizard;

public sealed class SmartWizardService
{
    private readonly GameDatabase _database;
    private readonly SettingsManager? _settings;
    private readonly IReadOnlyList<IDiagnosticProvider> _providers;
    private readonly string _historyPath;
    private readonly MediaDownloaderService? _mediaDownloader;
    public GameLaunchDoctor LaunchDoctor { get; }
    public EmulatorRepairService EmulatorRepairs { get; }
    public string RepairHistoryFilePath => _historyPath;

    public SmartWizardService(GameDatabase database, SettingsManager? settings = null,
        IEnumerable<IDiagnosticProvider>? providers = null, MediaDownloaderService? mediaDownloader = null)
    {
        _database = database;
        LaunchDoctor = new GameLaunchDoctor(database);
        _settings = settings;
        _providers = (providers ?? new IDiagnosticProvider[]
        {
            new LibraryDiagnosticProvider(),
            new EmulatorConfigDiagnosticProvider()
        }).ToArray();
        _mediaDownloader = mediaDownloader;
        _historyPath = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(database.DatabasePath))!, "repair-history.json");
        EmulatorRepairs = new EmulatorRepairService(database);
    }

    public IReadOnlyList<DiagnosticResult> Diagnose()
    {
        var context = new DiagnosticContext(_database, _database.GetAllGames(), _settings);
        var results = new List<DiagnosticResult>();
        foreach (var provider in _providers)
        {
            try { results.AddRange(provider.Diagnose(context)); }
            catch (Exception ex)
            {
                results.Add(new DiagnosticResult { ProviderId = provider.Id, Severity = DiagnosticSeverity.Error,
                    AffectedItem = provider.Id, Explanation = $"Diagnostic provider failed: {ex.Message}",
                    ProposedRepair = "Review the error and try the diagnostic again.", SupportsAutomaticRepair = false });
            }
        }
        return results;
    }

    public async Task<IReadOnlyList<DiagnosticResult>> DiagnoseAsync(CancellationToken cancellationToken = default,
        IProgress<DiagnosticProgress>? progress = null)
    {
        progress?.Report(new DiagnosticProgress("library", "Loading library", 0, 0, 0, _providers.Count));
        var context = new DiagnosticContext(_database, await Task.Run(_database.GetAllGames, cancellationToken).ConfigureAwait(false), _settings);
        var results = new List<DiagnosticResult>();
        for (int providerIndex = 0; providerIndex < _providers.Count; providerIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var provider = _providers[providerIndex];
            try
            {
                if (provider is IProgressDiagnosticProvider progressProvider)
                    results.AddRange(await progressProvider.DiagnoseAsync(context, progress, cancellationToken).ConfigureAwait(false));
                else if (provider is IAsyncDiagnosticProvider asyncProvider)
                    results.AddRange(await asyncProvider.DiagnoseAsync(context, cancellationToken).ConfigureAwait(false));
                else
                    results.AddRange(await Task.Run(() => provider.Diagnose(context), cancellationToken).ConfigureAwait(false));
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                results.Add(new DiagnosticResult { ProviderId = provider.Id, Severity = DiagnosticSeverity.Error,
                    AffectedItem = provider.Id, Explanation = $"Diagnostic provider failed: {ex.Message}",
                    ProposedRepair = "Review the error and try the diagnostic again.", SupportsAutomaticRepair = false });
            }
            progress?.Report(new DiagnosticProgress(provider.Id, $"Finished {provider.Id}", 0, 0, providerIndex + 1, _providers.Count));
        }
        return results;
    }

    public IReadOnlyList<DiagnosticResult> DiagnoseGame(string gameId)
    {
        var game = _database.GetGame(gameId);
        return game == null ? Array.Empty<DiagnosticResult>() : LaunchDoctor.Diagnose(game);
    }

    public List<WizardSuggestion> GetSuggestions() => MapSuggestions(Diagnose());

    public async Task<List<WizardSuggestion>> GetSuggestionsAsync(CancellationToken cancellationToken = default,
        IProgress<DiagnosticProgress>? progress = null) =>
        MapSuggestions(await DiagnoseAsync(cancellationToken, progress).ConfigureAwait(false));

    /// <summary>Answers a local question and refreshes diagnostics when the request asks to scan or repair.</summary>
    public async Task<AssistantReply> AskAsync(string? query, IReadOnlyList<WizardSuggestion>? currentSuggestions = null,
        CancellationToken cancellationToken = default)
    {
        var assistant = new SmartWizardAssistant();
        var intent = assistant.DetectIntent(query);
        var suggestions = currentSuggestions?.ToList() ?? new List<WizardSuggestion>();
        if (intent == AssistantIntent.EmulatorScan ||
            (suggestions.Count == 0 && intent is AssistantIntent.EmulatorRepair or AssistantIntent.Emulator))
            suggestions = await GetSuggestionsAsync(cancellationToken).ConfigureAwait(false);
        return assistant.Interpret(query, suggestions);
    }

    private static List<WizardSuggestion> MapSuggestions(IEnumerable<DiagnosticResult> diagnostics) => diagnostics.Select(result => new WizardSuggestion
    {
        GameId = result.GameId ?? string.Empty,
        GameTitle = result.GameId == null ? string.Empty : result.AffectedItem,
        AffectedItem = result.AffectedItem,
        EmulatorId = result.EmulatorId,
        DiagnosticId = result.Id,
        Title = $"{result.AffectedItem}: {result.Explanation}",
        Description = result.ProposedRepair,
        Severity = result.Severity >= DiagnosticSeverity.Error ? SuggestionSeverity.High :
            result.Severity == DiagnosticSeverity.Warning ? SuggestionSeverity.Medium : SuggestionSeverity.Low,
        RepairTarget = result.RepairTarget,
        ActionLabel = result.EmulatorId != null && result.SupportsAutomaticRepair ? "Preview Repair" :
            result.Id.StartsWith("missing-cover-art", StringComparison.Ordinal) ? "Download Cover Art" :
            result.Id.StartsWith("missing-media", StringComparison.Ordinal) ? "Clear Reference" :
            result.Id.StartsWith("missing-game-file", StringComparison.Ordinal) ? "Choose Replacement" : "Review",
        ActionAvailable = (result.EmulatorId != null && result.SupportsAutomaticRepair) ||
            result.Id.StartsWith("missing-cover-art", StringComparison.Ordinal) ||
            result.Id.StartsWith("missing-game-file", StringComparison.Ordinal) ||
            (result.Id.StartsWith("missing-media", StringComparison.Ordinal) && !string.IsNullOrWhiteSpace(result.RepairTarget))
    }).ToList();

    public IReadOnlyList<RepairHistoryEntry> GetRepairHistory()
    {
        if (!File.Exists(_historyPath)) return Array.Empty<RepairHistoryEntry>();
        try { return JsonConvert.DeserializeObject<List<RepairHistoryEntry>>(File.ReadAllText(_historyPath)) ?? new(); }
        catch (JsonException) { return Array.Empty<RepairHistoryEntry>(); }
    }

    public PathRepairPreview PreviewPathRepair(string gameId, string candidatePath)
    {
        var game = _database.GetGame(gameId) ?? throw new InvalidOperationException("The game no longer exists in the library.");
        var proposed = Path.GetFullPath(candidatePath);
        if (!File.Exists(proposed)) throw new FileNotFoundException("The proposed game file does not exist.", proposed);
        var current = !string.IsNullOrWhiteSpace(game.RomPath) ? game.RomPath : game.ExecutablePath;
        if (string.Equals(Path.GetFullPath(current), proposed, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The selected file is already configured for this game.");
        return new PathRepairPreview { GameId = game.Id, GameTitle = game.Title, CurrentPath = current, ProposedPath = proposed,
            UpdatesRomPath = !string.IsNullOrWhiteSpace(game.RomPath) };
    }

    /// <summary>Finds same-extension files with names matching the old filename or game title beneath a user-selected root.</summary>
    public IReadOnlyList<string> FindPathCandidates(string gameId, string searchRoot, CancellationToken cancellationToken = default)
    {
        var game = _database.GetGame(gameId) ?? throw new InvalidOperationException("The game no longer exists in the library.");
        if (!Directory.Exists(searchRoot)) throw new DirectoryNotFoundException("Choose a folder that currently exists.");
        var oldPath = !string.IsNullOrWhiteSpace(game.RomPath) ? game.RomPath : game.ExecutablePath;
        var oldName = Path.GetFileNameWithoutExtension(oldPath);
        var oldExtension = Path.GetExtension(oldPath);
        var titleTerms = game.Title.Split(new[] { ' ', '-', '_', '.' }, StringSplitOptions.RemoveEmptyEntries)
            .Where(term => term.Length > 2).ToArray();
        var candidates = new List<(string Path, int Score)>();
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, ReturnSpecialDirectories = false, AttributesToSkip = FileAttributes.ReparsePoint };
        foreach (var path in Directory.EnumerateFiles(searchRoot, "*", options))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!string.Equals(Path.GetExtension(path), oldExtension, StringComparison.OrdinalIgnoreCase)) continue;
            var name = Path.GetFileNameWithoutExtension(path);
            int score = string.Equals(name, oldName, StringComparison.OrdinalIgnoreCase) ? 100 : 0;
            score += titleTerms.Count(term => name.Contains(term, StringComparison.OrdinalIgnoreCase)) * 10;
            if (score > 0) candidates.Add((path, score));
        }
        return candidates.OrderByDescending(candidate => candidate.Score).ThenBy(candidate => candidate.Path, StringComparer.OrdinalIgnoreCase)
            .Take(50).Select(candidate => candidate.Path).ToArray();
    }

    public void ApplyPathRepair(PathRepairPreview preview)
    {
        // Revalidate at commit time and persist the undo data before changing the database.
        var current = PreviewPathRepair(preview.GameId, preview.ProposedPath);
        if (!string.Equals(current.CurrentPath, preview.CurrentPath, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The game's launch path changed after the preview. Create a new preview before applying.");
        var game = _database.GetGame(preview.GameId)!;
        var entry = new RepairHistoryEntry { AppliedAt = DateTime.UtcNow, GameId = game.Id, GameTitle = game.Title,
            PreviousPath = current.CurrentPath, NewPath = current.ProposedPath, UpdatesRomPath = current.UpdatesRomPath,
            RepairKind = "path" };
        var history = GetRepairHistory().ToList();
        history.Add(entry);
        SaveHistory(history);
        try { _database.UpdateGamePath(game.Id, current.UpdatesRomPath, current.ProposedPath); }
        catch { history.RemoveAt(history.Count - 1); SaveHistory(history); throw; }
    }

    public MediaRepairPreview PreviewMediaRepair(string gameId, string column)
    {
        var game = _database.GetGame(gameId) ?? throw new InvalidOperationException("The game no longer exists in the library.");
        string current = GetMediaValue(game, column);
        if (string.IsNullOrWhiteSpace(current))
            throw new InvalidOperationException("The media reference is already empty.");
        return new MediaRepairPreview { GameId = game.Id, GameTitle = game.Title, Column = column, CurrentValue = current };
    }

    public void ApplyMediaRepair(MediaRepairPreview preview)
    {
        var current = PreviewMediaRepair(preview.GameId, preview.Column);
        if (!string.Equals(current.CurrentValue, preview.CurrentValue, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The media reference changed after the preview. Create a new preview before applying.");
        var game = _database.GetGame(preview.GameId)!;
        var entry = new RepairHistoryEntry
        {
            AppliedAt = DateTime.UtcNow, GameId = game.Id, GameTitle = game.Title, RepairKind = "media",
            MediaColumn = preview.Column, PreviousPath = preview.CurrentValue, NewPath = string.Empty
        };
        var history = GetRepairHistory().ToList();
        history.Add(entry);
        SaveHistory(history);
        try { _database.UpdateGameMediaReference(game.Id, preview.Column, string.Empty); }
        catch { history.RemoveAt(history.Count - 1); SaveHistory(history); throw; }
    }

    public void RollbackRepair(int historyIndex)
    {
        var history = GetRepairHistory().ToList();
        if (historyIndex < 0 || historyIndex >= history.Count) throw new ArgumentOutOfRangeException(nameof(historyIndex));
        var entry = history[historyIndex];
        var game = _database.GetGame(entry.GameId) ?? throw new InvalidOperationException("The affected game no longer exists.");
        if (string.Equals(entry.RepairKind, "media", StringComparison.OrdinalIgnoreCase))
        {
            string currentValue = GetMediaValue(game, entry.MediaColumn);
            if (!string.Equals(currentValue, entry.NewPath, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("The media reference has changed since this repair; rollback was not applied.");
            _database.UpdateGameMediaReference(game.Id, entry.MediaColumn, entry.PreviousPath);
        }
        else
        {
            string currentPath = entry.UpdatesRomPath ? game.RomPath : game.ExecutablePath;
            if (currentPath != entry.NewPath) throw new InvalidOperationException("The game's path has changed since this repair; rollback was not applied.");
            _database.UpdateGamePath(game.Id, entry.UpdatesRomPath, entry.PreviousPath);
        }
        history.RemoveAt(historyIndex);
        SaveHistory(history);
    }

    private static string GetMediaValue(Game game, string column) => column switch
    {
        "BoxArtPath" => game.BoxArtPath,
        "CartArtPath" => game.CartArtPath,
        "LogoPath" => game.LogoPath,
        "FanArtPath" => game.FanArtPath,
        "VideoPreviewPath" => game.VideoPreviewPath,
        "ThemePath" => game.ThemePath,
        _ => throw new ArgumentException("Unsupported media column.", nameof(column))
    };

        public async Task<bool> ApplyFix(WizardSuggestion suggestion)
        {
            if (_mediaDownloader == null || !suggestion.DiagnosticId.StartsWith("missing-cover-art", StringComparison.Ordinal))
                return false;

            var game = _database.GetGame(suggestion.GameId);
            if (game == null) return false;
            bool updated = await _mediaDownloader.DownloadMetadataAsync(game);
            if (updated) _database.UpdateGameMedia(game);
            return updated;
        }

    private void SaveHistory(List<RepairHistoryEntry> history)
    {
        var temp = _historyPath + ".tmp." + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllText(temp, JsonConvert.SerializeObject(history, Formatting.Indented));
            File.Move(temp, _historyPath, overwrite: true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}

public class WizardSuggestion
{
    public string GameId { get; set; } = string.Empty;
    public string GameTitle { get; set; } = string.Empty;
    public string AffectedItem { get; set; } = string.Empty;
    public string? EmulatorId { get; set; }
    public string DiagnosticId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public SuggestionSeverity Severity { get; set; }
    public string ActionLabel { get; set; } = "Fix";
    public bool ActionAvailable { get; set; }
    public string? RepairTarget { get; set; }
}

public enum SuggestionSeverity { Low, Medium, High }
