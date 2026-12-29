using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Arcadia.Core.Models;
using Newtonsoft.Json;

namespace Arcadia.Core.Services;

public sealed class DuplicateGameGroup
{
    public string Key { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string Platform { get; init; } = string.Empty;
    public List<Game> Games { get; init; } = new();
    public Game? SuggestedKeeper => Games
        .OrderByDescending(MetadataScore)
        .ThenByDescending(game => !string.IsNullOrWhiteSpace(game.RomPath))
        .ThenBy(game => game.Id, StringComparer.Ordinal)
        .FirstOrDefault();

    private static int MetadataScore(Game game) =>
        (string.IsNullOrWhiteSpace(game.BoxArtPath) ? 0 : 1) +
        (string.IsNullOrWhiteSpace(game.Genre) ? 0 : 1) +
        (game.ReleaseYear.HasValue ? 1 : 0) +
        (game.Tags.Count > 0 ? 1 : 0) +
        (string.IsNullOrWhiteSpace(game.Description) ? 0 : 1);
}

public sealed class DuplicateDeletionResult
{
    public int DeletedCount { get; init; }
    public string BackupPath { get; init; } = string.Empty;
}

/// <summary>
/// Read-only duplicate grouping with an explicit, backed-up deletion path.
/// Nothing is deleted unless the caller supplies confirmed=true and the IDs.
/// </summary>
public sealed class DuplicateReviewService
{
    private readonly GameDatabase _database;

    public DuplicateReviewService(GameDatabase database) => _database = database;

    public IReadOnlyList<DuplicateGameGroup> FindGroups(IEnumerable<Game>? games = null)
    {
        var source = games ?? _database.GetAllGames();
        return source
            .Where(game => !string.IsNullOrWhiteSpace(game.Title))
            .GroupBy(game => $"{Normalize(game.Title)}|{game.Platform?.Trim().ToUpperInvariant()}")
            .Where(group => group.Count() > 1)
            .Select(group => new DuplicateGameGroup
            {
                Key = group.Key,
                Title = group.First().Title,
                Platform = group.First().Platform,
                Games = group.ToList()
            })
            .OrderBy(group => group.Title, StringComparer.OrdinalIgnoreCase)
            .ThenBy(group => group.Platform, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public DuplicateDeletionResult DeleteDuplicates(IReadOnlyList<Game> games, bool confirmed, string backupDirectory)
    {
        if (!confirmed) throw new InvalidOperationException("Duplicate deletion requires explicit confirmation.");
        var distinct = (games ?? Array.Empty<Game>())
            .Where(game => game != null && !string.IsNullOrWhiteSpace(game.Id))
            .GroupBy(game => game.Id, StringComparer.Ordinal)
            .Select(group => group.First())
            .ToList();
        if (distinct.Count == 0) return new DuplicateDeletionResult { BackupPath = string.Empty };

        Directory.CreateDirectory(backupDirectory);
        string backupPath = Path.Combine(backupDirectory, $"duplicate-review-{DateTime.Now:yyyyMMdd-HHmmss}.json");
        File.WriteAllText(backupPath, JsonConvert.SerializeObject(distinct, Formatting.Indented));
        _database.DeleteGames(distinct.Select(game => game.Id).ToList());
        return new DuplicateDeletionResult { DeletedCount = distinct.Count, BackupPath = backupPath };
    }

    private static string Normalize(string value) =>
        Regex.Replace(value.Trim().ToLowerInvariant(), @"[^a-z0-9]+", string.Empty);
}
