using System;
using System.Collections.Generic;
using System.Linq;
using Arcadia.Core.Models;

namespace Arcadia.Core.Services;

public sealed class PlayStatEntry
{
    public string Title { get; init; } = string.Empty;
    public string Platform { get; init; } = string.Empty;
    public double Hours { get; init; }
    public int Sessions { get; init; }
    public DateTime? LastPlayed { get; init; }
}

public sealed class PlatformPlayStat
{
    public string Platform { get; init; } = string.Empty;
    public int GameCount { get; init; }
    public double Hours { get; init; }
    public int Sessions { get; init; }
}

/// <summary>Read-only summary of the play data stored in the local library.</summary>
public sealed class PlayStatsSummary
{
    public int TotalGames { get; init; }
    public double TotalHours { get; init; }
    public int TotalSessions { get; init; }
    public int PlayedGames { get; init; }
    public int Favorites { get; init; }
    public int CompletedGames { get; init; }
    public int MasteredGames { get; init; }
    public DateTime? LastPlayed { get; init; }
    public IReadOnlyList<PlayStatEntry> MostPlayed { get; init; } = Array.Empty<PlayStatEntry>();
    public IReadOnlyList<PlayStatEntry> RecentlyPlayed { get; init; } = Array.Empty<PlayStatEntry>();
    public IReadOnlyList<PlatformPlayStat> Platforms { get; init; } = Array.Empty<PlatformPlayStat>();
}

/// <summary>Builds library play statistics without writing to the database.</summary>
public sealed class PlayStatsService
{
    private const int MostPlayedLimit = 10;
    private const int RecentlyPlayedLimit = 8;

    public PlayStatsSummary Build(IEnumerable<Game>? games)
    {
        var list = (games ?? Array.Empty<Game>()).Where(game => game != null).ToList();
        var entries = list.Select(game => new PlayStatEntry
        {
            Title = string.IsNullOrWhiteSpace(game.Title) ? "Untitled" : game.Title.Trim(),
            Platform = PlatformLabel(game.Platform),
            Hours = Math.Max(0, game.PlayTime),
            Sessions = Math.Max(0, game.TimesPlayed),
            LastPlayed = game.LastPlayed
        }).ToList();

        var mostPlayed = entries
            .Where(entry => entry.Hours > 0 || entry.Sessions > 0)
            .OrderByDescending(entry => entry.Hours)
            .ThenByDescending(entry => entry.Sessions)
            .ThenBy(entry => entry.Title, StringComparer.OrdinalIgnoreCase)
            .Take(MostPlayedLimit)
            .ToList();

        var recentlyPlayed = entries
            .Where(entry => entry.LastPlayed.HasValue)
            .OrderByDescending(entry => entry.LastPlayed)
            .ThenBy(entry => entry.Title, StringComparer.OrdinalIgnoreCase)
            .Take(RecentlyPlayedLimit)
            .ToList();

        var platforms = list
            .GroupBy(game => PlatformLabel(game.Platform), StringComparer.OrdinalIgnoreCase)
            .Select(group => new PlatformPlayStat
            {
                Platform = group.Key,
                GameCount = group.Count(),
                Hours = group.Sum(game => Math.Max(0, game.PlayTime)),
                Sessions = group.Sum(game => Math.Max(0, game.TimesPlayed))
            })
            .OrderByDescending(stat => stat.GameCount)
            .ThenByDescending(stat => stat.Hours)
            .ThenBy(stat => stat.Platform, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new PlayStatsSummary
        {
            TotalGames = list.Count,
            TotalHours = entries.Sum(entry => entry.Hours),
            TotalSessions = entries.Sum(entry => entry.Sessions),
            PlayedGames = entries.Count(entry => entry.Hours > 0 || entry.Sessions > 0),
            Favorites = list.Count(game => game.IsFavorite),
            CompletedGames = list.Count(game => game.CompletionStatus is GameCompletionStatus.Completed or GameCompletionStatus.Mastered),
            MasteredGames = list.Count(game => game.CompletionStatus == GameCompletionStatus.Mastered),
            LastPlayed = entries.Where(entry => entry.LastPlayed.HasValue).Select(entry => entry.LastPlayed).Max(),
            MostPlayed = mostPlayed,
            RecentlyPlayed = recentlyPlayed,
            Platforms = platforms
        };
    }

    private static string PlatformLabel(string? platform) =>
        string.IsNullOrWhiteSpace(platform) ? "Uncategorized" : platform.Trim();
}
