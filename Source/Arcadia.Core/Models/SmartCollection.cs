using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Arcadia.Core.Models;

public enum SmartCollectionField
{
    Title,
    Platform,
    Genre,
    ReleaseYear,
    Publisher,
    Developer,
    Tag,
    IsFavorite,
    TimesPlayed,
    LastPlayed,
    EmulatorProfile
}

public enum SmartCollectionOperator
{
    Contains,
    Equals,
    NotEquals,
    GreaterThanOrEqual,
    LessThanOrEqual,
    IsTrue,
    IsFalse,
    WithinLastDays
}

public sealed class SmartCollectionRule
{
    public SmartCollectionField Field { get; set; }
    public SmartCollectionOperator Operator { get; set; }
    public string Value { get; set; } = string.Empty;
}

public sealed class SmartCollection
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = string.Empty;
    public bool IsSmart { get; set; } = true;
    public bool MatchAll { get; set; } = true;
    public List<SmartCollectionRule> Rules { get; set; } = new();
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public static class SmartCollectionEvaluator
{
    public static bool Matches(Game game, SmartCollection collection)
    {
        if (collection.Rules == null || collection.Rules.Count == 0) return true;
        return collection.MatchAll
            ? collection.Rules.All(rule => MatchesRule(game, rule))
            : collection.Rules.Any(rule => MatchesRule(game, rule));
    }

    public static bool MatchesRule(Game game, SmartCollectionRule rule)
    {
        string actual = rule.Field switch
        {
            SmartCollectionField.Title => game.Title,
            SmartCollectionField.Platform => game.Platform,
            SmartCollectionField.Genre => game.Genre,
            SmartCollectionField.ReleaseYear => game.ReleaseYear?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
            SmartCollectionField.Publisher => game.Publisher,
            SmartCollectionField.Developer => game.Developer,
            SmartCollectionField.EmulatorProfile => game.EmulatorProfileId,
            _ => string.Empty
        };
        string expected = rule.Value?.Trim() ?? string.Empty;

        return rule.Field switch
        {
            SmartCollectionField.IsFavorite => rule.Operator == SmartCollectionOperator.IsTrue ? game.IsFavorite : !game.IsFavorite,
            SmartCollectionField.TimesPlayed => CompareNumber(game.TimesPlayed, rule.Operator, expected),
            SmartCollectionField.ReleaseYear => CompareNumber(game.ReleaseYear ?? 0, rule.Operator, expected),
            SmartCollectionField.LastPlayed => CompareDate(game.LastPlayed, rule.Operator, expected),
            SmartCollectionField.Tag => rule.Operator == SmartCollectionOperator.NotEquals
                ? !game.Tags.Any(tag => EqualsText(tag, expected))
                : game.Tags.Any(tag => rule.Operator == SmartCollectionOperator.Contains
                    ? tag.Contains(expected, StringComparison.OrdinalIgnoreCase)
                    : EqualsText(tag, expected)),
            _ => CompareText(actual, rule.Operator, expected)
        };
    }

    private static bool CompareText(string actual, SmartCollectionOperator op, string expected)
    {
        actual ??= string.Empty;
        return op switch
        {
            SmartCollectionOperator.Contains => actual.Contains(expected, StringComparison.OrdinalIgnoreCase),
            SmartCollectionOperator.Equals => EqualsText(actual, expected),
            SmartCollectionOperator.NotEquals => !EqualsText(actual, expected),
            _ => false
        };
    }

    private static bool CompareNumber(int actual, SmartCollectionOperator op, string expected)
    {
        if (!int.TryParse(expected, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)) return false;
        return op switch
        {
            SmartCollectionOperator.Equals => actual == value,
            SmartCollectionOperator.NotEquals => actual != value,
            SmartCollectionOperator.GreaterThanOrEqual => actual >= value,
            SmartCollectionOperator.LessThanOrEqual => actual <= value,
            _ => false
        };
    }

    private static bool CompareDate(DateTime? actual, SmartCollectionOperator op, string expected)
    {
        if (actual == null) return false;
        if (op == SmartCollectionOperator.WithinLastDays)
        {
            if (!int.TryParse(expected, NumberStyles.Integer, CultureInfo.InvariantCulture, out int days)) return false;
            return actual.Value >= DateTime.Now.AddDays(-Math.Max(0, days));
        }
        return false;
    }

    private static bool EqualsText(string? actual, string expected) =>
        string.Equals(actual?.Trim(), expected, StringComparison.OrdinalIgnoreCase);
}

public sealed class LibraryFilter
{
    public string SearchText { get; set; } = string.Empty;
    public string Platform { get; set; } = string.Empty;
    public string Genre { get; set; } = string.Empty;
    public string Tag { get; set; } = string.Empty;
    public int? MinimumYear { get; set; }
    public int? MaximumYear { get; set; }
    public bool FavoritesOnly { get; set; }
    public bool RecentlyPlayedOnly { get; set; }
    public string EmulatorProfileId { get; set; } = string.Empty;

    public IEnumerable<Game> Apply(IEnumerable<Game> games)
    {
        DateTime recentCutoff = DateTime.Now.AddDays(-30);
        foreach (var game in games)
        {
            if (!string.IsNullOrWhiteSpace(SearchText))
            {
                bool matches = Contains(game.Title, SearchText) || Contains(game.Platform, SearchText) ||
                               Contains(game.Publisher, SearchText) || Contains(game.Developer, SearchText) ||
                               Contains(game.Genre, SearchText) || game.Tags.Any(tag => Contains(tag, SearchText));
                if (!matches) continue;
            }
            if (!string.IsNullOrWhiteSpace(Platform) && !string.Equals(game.Platform, Platform, StringComparison.OrdinalIgnoreCase)) continue;
            if (!string.IsNullOrWhiteSpace(Genre) && !string.Equals(game.Genre, Genre, StringComparison.OrdinalIgnoreCase)) continue;
            if (!string.IsNullOrWhiteSpace(Tag) && !game.Tags.Any(tag => Contains(tag, Tag))) continue;
            if (MinimumYear.HasValue && (game.ReleaseYear ?? int.MinValue) < MinimumYear.Value) continue;
            if (MaximumYear.HasValue && (game.ReleaseYear ?? int.MaxValue) > MaximumYear.Value) continue;
            if (FavoritesOnly && !game.IsFavorite) continue;
            if (RecentlyPlayedOnly && (game.LastPlayed == null || game.LastPlayed < recentCutoff)) continue;
            if (!string.IsNullOrWhiteSpace(EmulatorProfileId) &&
                !string.Equals(game.EmulatorProfileId, EmulatorProfileId, StringComparison.OrdinalIgnoreCase)) continue;
            yield return game;
        }
    }

    private static bool Contains(string? value, string query) =>
        !string.IsNullOrWhiteSpace(value) && value.Contains(query.Trim(), StringComparison.OrdinalIgnoreCase);
}
