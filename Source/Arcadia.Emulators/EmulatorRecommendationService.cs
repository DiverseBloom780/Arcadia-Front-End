using System;
using System.Collections.Generic;
using System.Linq;
using Arcadia.Core.Models;
using Arcadia.Core.Services;

namespace Arcadia.Emulators;

/// <summary>One download option shown for a system.</summary>
public sealed class EmulatorOptionRecommendation
{
    public string EmulatorId { get; init; } = string.Empty;
    public string EmulatorName { get; init; } = string.Empty;
    public string Summary { get; init; } = string.Empty;
    public string FirmwareNote { get; init; } = string.Empty;
    public string License { get; init; } = string.Empty;
    public string SourceLabel { get; init; } = string.Empty;
    public bool IsRecommended { get; set; }
    public bool IsInstalled { get; set; }
    public string InstalledVersion { get; set; } = string.Empty;
    public string InstalledPath { get; set; } = string.Empty;
}

/// <summary>The emulator recommendation and reasons for one library system.</summary>
public sealed class EmulatorRecommendation
{
    public string SystemName { get; init; } = string.Empty;
    public int GameCount { get; init; }
    public IReadOnlyList<string> SampleTitles { get; init; } = Array.Empty<string>();
    public string RecommendedEmulatorId { get; init; } = string.Empty;
    public string RecommendedEmulatorName { get; init; } = string.Empty;
    public string Reason { get; init; } = string.Empty;
    public IReadOnlyList<EmulatorOptionRecommendation> Options { get; init; } = Array.Empty<EmulatorOptionRecommendation>();
}

/// <summary>
/// Ranks downloadable emulators with the games the user already owns. Recommendations are
/// rule-based and explain themselves from platform counts and titles. They do not claim
/// per-game compatibility and do not test whether a game runs.
/// </summary>
public sealed class EmulatorRecommendationService
{
    private const int SampleTitleLimit = 3;
    private static readonly Dictionary<string, string> PlatformAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ps5"] = "PlayStation 5", ["ps 5"] = "PlayStation 5", ["playstation 5"] = "PlayStation 5",
        ["playstation5"] = "PlayStation 5", ["sony playstation 5"] = "PlayStation 5",
        ["ps4"] = "PlayStation 4", ["ps 4"] = "PlayStation 4", ["playstation 4"] = "PlayStation 4",
        ["playstation4"] = "PlayStation 4", ["sony playstation 4"] = "PlayStation 4",
        ["ps3"] = "PlayStation 3", ["playstation 3"] = "PlayStation 3", ["playstation3"] = "PlayStation 3",
        ["ps2"] = "PlayStation 2", ["playstation 2"] = "PlayStation 2", ["playstation2"] = "PlayStation 2",
        ["ps1"] = "PlayStation", ["psx"] = "PlayStation", ["playstation"] = "PlayStation",
        ["playstation 1"] = "PlayStation", ["sony playstation"] = "PlayStation",
        ["psp"] = "PlayStation Portable", ["playstation portable"] = "PlayStation Portable",
        ["xbox"] = "Original Xbox", ["original xbox"] = "Original Xbox", ["xbox classic"] = "Original Xbox",
        ["xbox 360"] = "Xbox 360", ["x360"] = "Xbox 360",
        ["xbox one"] = "Xbox One", ["xone"] = "Xbox One", ["xb1"] = "Xbox One",
        ["xbox series x"] = "Xbox Series X", ["series x"] = "Xbox Series X", ["xsx"] = "Xbox Series X",
        ["xbox series s"] = "Xbox Series S", ["series s"] = "Xbox Series S", ["xss"] = "Xbox Series S",
        ["playstation vita"] = "PlayStation Vita", ["ps vita"] = "PlayStation Vita", ["psvita"] = "PlayStation Vita", ["psv"] = "PlayStation Vita",
        ["wii u"] = "Wii U",
        ["nintendo 3ds"] = "Nintendo 3DS", ["3ds"] = "Nintendo 3DS",
        ["sega genesis"] = "Sega Genesis", ["genesis"] = "Sega Genesis", ["sega mega drive"] = "Sega Genesis", ["mega drive"] = "Sega Genesis",
        ["sega dreamcast"] = "Dreamcast", ["dreamcast"] = "Dreamcast",
        ["sega saturn"] = "Sega Saturn", ["saturn"] = "Sega Saturn",
        ["gamecube"] = "GameCube", ["gc"] = "GameCube", ["ngc"] = "GameCube",
        ["wii"] = "Wii",
        ["nintendo ds"] = "Nintendo DS", ["ds"] = "Nintendo DS", ["nds"] = "Nintendo DS",
        ["nintendo switch"] = "Nintendo Switch", ["switch"] = "Nintendo Switch",
        ["snes"] = "SNES", ["super nintendo"] = "SNES", ["super nintendo entertainment system"] = "SNES",
        ["nes"] = "NES", ["nintendo entertainment system"] = "NES",
        ["n64"] = "Nintendo 64", ["nintendo 64"] = "Nintendo 64",
        ["gba"] = "Game Boy Advance", ["game boy advance"] = "Game Boy Advance",
        ["gb"] = "Game Boy", ["game boy"] = "Game Boy", ["gbc"] = "Game Boy Color", ["game boy color"] = "Game Boy Color",
        ["arcade"] = "Arcade", ["mame"] = "Arcade", ["atari 2600"] = "Atari 2600"
    };

    // Keyword hints are only used when a title has no usable platform value. They never override
    // a real platform. The order matters: more specific hints are checked first.
    private static readonly (string System, string[] Keywords)[] TitleHints =
    {
        ("PlayStation 5", new[]
        {
            "god of war ragnar", "marvel's spider-man 2", "spider-man 2", "demon's souls", "returnal",
            "ratchet & clank: rift apart", "horizon forbidden west", "gran turismo 7", "astro bot",
            "final fantasy xvi", "final fantasy 16", "silent hill 2 remake", "death stranding 2"
        }),
        ("PlayStation 4", new[]
        {
            "bloodborne", "uncharted 4", "the last of us remastered", "ghost of tsushima", "horizon zero dawn",
            "god of war", "marvel's spider-man", "persona 5", "gravity rush", "infamous second son",
            "killzone shadow fall", "until dawn", "days gone"
        }),
        ("PlayStation 3", new[]
        {
            "metal gear solid 4", "uncharted: drake's fortune", "uncharted 2", "gran turismo 5",
            "killzone 2", "littlebigplanet"
        }),
        ("PlayStation 2", new[]
        {
            "shadow of the colossus", "ico", "metal gear solid 2", "metal gear solid 3",
            "grand theft auto: san andreas", "god of war ii", "gran turismo 4", "kingdom hearts", "final fantasy x"
        }),
        ("PlayStation Portable", new[]
        {
            "crisis core", "chains of olympus", "daxter", "patapon", "locoroco",
            "monster hunter freedom", "peace walker", "persona 3 portable"
        }),
        ("Original Xbox", new[]
        {
            "halo: combat evolved", "halo 2", "knights of the old republic", "fable", "morrowind",
            "jet set radio future", "panzer dragoon orta"
        }),
        ("GameCube", new[]
        {
            "super smash bros. melee", "super mario sunshine", "metroid prime", "the legend of zelda: the wind waker",
            "mario kart: double dash", "luigi's mansion", "paper mario: the thousand-year door"
        }),
        ("Nintendo DS", new[]
        {
            "pokemon diamond", "pokemon pearl", "pokemon platinum", "pokemon heartgold", "pokemon soulsilver",
            "mario kart ds", "new super mario bros.", "the legend of zelda: phantom hourglass"
        })
    };

    public IReadOnlyList<EmulatorRecommendation> Recommend(IEnumerable<Game>? games,
        IEnumerable<EmulatorDownloadEntry>? catalog = null, IEnumerable<Emulator>? installed = null)
    {
        var entries = (catalog ?? EmulatorDownloadCatalog.Entries).Where(entry => entry != null).ToList();
        var installedList = (installed ?? Array.Empty<Emulator>()).Where(emulator => emulator != null).ToList();
        var titlesBySystem = GroupLibraryTitlesInternal(games, out var inferredTitles);

        var systems = new HashSet<string>(titlesBySystem.Keys, StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries)
            foreach (string platform in entry.Platforms) systems.Add(platform);

        var recommendations = new List<EmulatorRecommendation>();
        foreach (string system in systems)
        {
            titlesBySystem.TryGetValue(system, out var titles);
            titles ??= new List<string>();
            var candidates = entries.Where(entry => entry.SupportsPlatform(system)).ToList();
            var known = titles.Where(title => !string.IsNullOrWhiteSpace(title)).ToList();
            var samples = known.Take(SampleTitleLimit).ToList();

            if (candidates.Count == 0)
            {
                string noDownloadReason = known.Count == 0
                    ? $"No titles for {system} in your library yet, and no automatic download is listed for this system."
                    : $"No emulator with an automatic download is listed for {system} yet. Add one manually in Emulator Manager.";
                recommendations.Add(new EmulatorRecommendation
                {
                    SystemName = system,
                    GameCount = titles.Count,
                    SampleTitles = samples,
                    Reason = noDownloadReason
                });
                continue;
            }

            int secondaryCount = CountRelatedPlatformTitles(entries, system, titlesBySystem);
            var ranked = candidates
                .Select(entry => new { Entry = entry, Score = Score(entry, system, known.Count, secondaryCount, titlesBySystem) })
                .OrderByDescending(item => item.Score)
                .ThenBy(item => item.Entry.RecommendationPriority)
                .ThenBy(item => item.Entry.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();

            var best = ranked[0].Entry;
            var options = new List<EmulatorOptionRecommendation>();
            foreach (var item in ranked)
            {
                var entry = item.Entry;
                var match = FindInstalled(entry, installedList);
                options.Add(new EmulatorOptionRecommendation
                {
                    EmulatorId = entry.Id,
                    EmulatorName = entry.Name,
                    Summary = entry.Summary,
                    FirmwareNote = entry.FirmwareNote,
                    License = entry.License,
                    SourceLabel = entry.SourceLabel,
                    IsRecommended = ReferenceEquals(entry, best),
                    IsInstalled = match != null,
                    InstalledVersion = match?.Version ?? string.Empty,
                    InstalledPath = match?.ExecutablePath ?? string.Empty
                });
            }

            bool bestInstalled = options[0].IsInstalled;
            var reasonParts = new List<string>();
            if (known.Count == 0)
            {
                reasonParts.Add($"No {system} titles are in your library yet. {best.Name} is the catalog pick for {system} if you want to prepare it now.");
            }
            else
            {
                string titleList = samples.Count > 0 ? $" (for example: {string.Join(", ", samples)})" : string.Empty;
                string plural = known.Count == 1 ? "title" : "titles";
                reasonParts.Add($"{known.Count} {system} {plural} in your library{titleList}. {best.Name} targets {system} and publishes Windows x64 builds on {best.Sources.FirstOrDefault()?.Host.ToString() ?? "GitHub"}.");
            }
            if (known.Count > 0 && best.SecondaryPlatforms.Length > 0 && secondaryCount > 0 && !string.IsNullOrWhiteSpace(best.CrossPlatformNote))
                reasonParts.Add($"{best.CrossPlatformNote} Your library also has {secondaryCount} related title{(secondaryCount == 1 ? string.Empty : "s")}.");
            if (inferredTitles.Count > 0 && inferredTitles.ContainsKey(system))
                reasonParts.Add($"{inferredTitles[system]} title{(inferredTitles[system] == 1 ? " was" : "s were")} matched by name because the platform was missing.");
            if (bestInstalled)
                reasonParts.Add($"{best.Name} is already installed.");
            if (options.Count > 1)
            {
                var other = options[1];
                reasonParts.Add($"Other option: {other.EmulatorName}" + (other.IsInstalled ? " (installed)." : "."));
            }

            recommendations.Add(new EmulatorRecommendation
            {
                SystemName = system,
                GameCount = titles.Count,
                SampleTitles = samples,
                RecommendedEmulatorId = best.Id,
                RecommendedEmulatorName = best.Name,
                Reason = string.Join(" ", reasonParts),
                Options = options
            });
        }

        return recommendations
            .OrderByDescending(item => item.GameCount)
            .ThenBy(item => item.SystemName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static int Score(EmulatorDownloadEntry entry, string system, int gameCount, int secondaryCount,
        Dictionary<string, List<string>> titlesBySystem)
    {
        int score = 1000 - entry.RecommendationPriority * 10;
        if (gameCount > 0) score += 20;
        if (entry.SupportsSecondaryPlatform(system) && secondaryCount > 0) score += 5;
        // SharpEmu gets a small edge over other PS5 options when the library mixes PS4 and PS5 titles,
        // because its project lists experimental PS4 backward-compatibility support.
        if (entry.SecondaryPlatforms.Length > 0 && secondaryCount > 0 && gameCount > 0) score += 5;
        return score;
    }

    private static int CountRelatedPlatformTitles(List<EmulatorDownloadEntry> entries, string system,
        Dictionary<string, List<string>> titlesBySystem)
    {
        var primary = entries.FirstOrDefault(entry => entry.SupportsPlatform(system));
        if (primary == null) return 0;
        int total = 0;
        foreach (string related in primary.SecondaryPlatforms)
        {
            if (string.Equals(related, system, StringComparison.OrdinalIgnoreCase)) continue;
            if (titlesBySystem.TryGetValue(related, out var relatedTitles)) total += relatedTitles.Count;
        }
        return total;
    }

    private static Emulator? FindInstalled(EmulatorDownloadEntry entry, List<Emulator> installed)
    {
        foreach (var emulator in installed)
        {
            if (NamesMatch(emulator.Name, entry.Name)) return emulator;
            var catalogMatch = EmulatorCatalog.Match(emulator);
            if (catalogMatch != null && NamesMatch(catalogMatch.Name, entry.Name)) return emulator;
        }
        return null;
    }

    private static bool NamesMatch(string? left, string? right)
    {
        static string Compact(string? value) => new((value ?? string.Empty)
            .Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
        string a = Compact(left);
        string b = Compact(right);
        return a.Length > 0 && b.Length > 0 && (a == b || a.Contains(b, StringComparison.Ordinal) || b.Contains(a, StringComparison.Ordinal));
    }

    /// <summary>Groups library titles by normalized system name. Unknown platforms may be inferred from title keywords.</summary>
    public static Dictionary<string, IReadOnlyList<string>> GroupLibraryTitles(IEnumerable<Game>? games)
    {
        var grouped = GroupLibraryTitlesInternal(games, out _);
        return grouped.ToDictionary(pair => pair.Key, pair => (IReadOnlyList<string>)pair.Value, StringComparer.OrdinalIgnoreCase);
    }

    private static Dictionary<string, List<string>> GroupLibraryTitlesInternal(IEnumerable<Game>? games, out Dictionary<string, int> inferredTitles)
    {
        var grouped = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        inferredTitles = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var game in games ?? Array.Empty<Game>())
        {
            if (game == null) continue;
            string title = (game.Title ?? string.Empty).Trim();
            string system = NormalizeSystem(game.Platform);
            bool missingPlatform = system.Length == 0 || system.Equals("Unknown", StringComparison.OrdinalIgnoreCase) ||
                                   system.Equals("Other", StringComparison.OrdinalIgnoreCase);
            if (missingPlatform)
            {
                string? inferred = InferSystemFromTitle(title);
                if (inferred == null) continue;
                system = inferred;
                inferredTitles[system] = inferredTitles.TryGetValue(system, out int count) ? count + 1 : 1;
            }
            if (!grouped.TryGetValue(system, out var list))
            {
                list = new List<string>();
                grouped[system] = list;
            }
            if (title.Length > 0) list.Add(title);
        }
        return grouped;
    }

    public static string NormalizeSystem(string? platform)
    {
        if (string.IsNullOrWhiteSpace(platform)) return string.Empty;
        string trimmed = string.Join(" ", platform.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return PlatformAliases.TryGetValue(trimmed, out string? canonical) ? canonical : trimmed;
    }

    public static string? InferSystemFromTitle(string? title)
    {
        if (string.IsNullOrWhiteSpace(title)) return null;
        string lower = title.Trim().ToLowerInvariant();
        foreach (var hint in TitleHints)
        {
            if (hint.Keywords.Any(keyword => lower.Contains(keyword, StringComparison.Ordinal)))
                return hint.System;
        }
        return null;
    }
}
