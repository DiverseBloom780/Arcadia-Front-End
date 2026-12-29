using System;
using System.Collections.Generic;
using System.Linq;
using Arcadia.Core.Services;

namespace Arcadia.SmartWizard;

public enum AssistantIntent
{
    Help,
    Clear,
    All,
    History,
    Priority,
    Duplicates,
    Media,
    MissingFiles,
    TeknoParrot,
    EmulatorScan,
    EmulatorRepair,
    Emulator,
    Bios,
    Lan,
    Hardware,
    Launch,
    Unknown
}

/// <summary>Deterministic local help. It never calls a network service or changes data.</summary>
public sealed class SmartWizardAssistant
{
    public AssistantReply Interpret(string? query, IReadOnlyList<WizardSuggestion> suggestions)
    {
        string text = (query ?? string.Empty).Trim();
        string lower = text.ToLowerInvariant();
        var intent = DetectIntent(text);
        if (intent == AssistantIntent.Clear)
            return new AssistantReply("The assistant view is cleared. Run diagnostics to show all findings again.",
                Array.Empty<WizardSuggestion>(), intent);

        if (intent == AssistantIntent.All)
            return new AssistantReply($"Showing all {suggestions.Count} findings.", suggestions, intent);

        if (intent == AssistantIntent.Help)
            return new AssistantReply(
                "Ask about cover art, missing game files, emulators, fix xemu, scan emulators, BIOS or firmware, TeknoParrot, duplicates, controllers, LAN Play, repair history, or a game that will not launch.",
                suggestions, intent);

        if (intent == AssistantIntent.History)
            return new AssistantReply("Open Repair History for game repairs, or Emulator Repairs for reversible emulator field changes.",
                suggestions, intent);

        if (intent == AssistantIntent.Priority)
        {
            var priority = suggestions.OrderByDescending(suggestion => suggestion.Severity).Take(5).ToList();
            return new AssistantReply(priority.Count == 0 ? "No findings are available." : "These are the highest-severity findings.",
                priority, intent);
        }

        if (intent == AssistantIntent.Duplicates)
            return Filter("Duplicate findings:", suggestions, suggestion =>
                suggestion.DiagnosticId.StartsWith("duplicate-game", StringComparison.Ordinal), intent);

        if (intent == AssistantIntent.Media)
            return Filter("Media findings:", suggestions, suggestion =>
                suggestion.DiagnosticId.StartsWith("missing-cover-art", StringComparison.Ordinal) ||
                suggestion.DiagnosticId.StartsWith("missing-media", StringComparison.Ordinal), intent);

        if (intent == AssistantIntent.MissingFiles)
            return Filter("Missing game-file findings:", suggestions,
                suggestion => suggestion.DiagnosticId.StartsWith("missing-game-file", StringComparison.Ordinal), intent);

        if (intent == AssistantIntent.TeknoParrot)
            return Filter("TeknoParrot findings:", suggestions,
                suggestion => suggestion.DiagnosticId.StartsWith("teknoparrot.", StringComparison.Ordinal), intent);

        if (intent == AssistantIntent.EmulatorScan)
        {
            var matches = suggestions.Where(IsEmulatorFinding).ToList();
            return new AssistantReply(matches.Count == 0
                ? "No emulator configuration findings are available. Run diagnostics again after checking the install path."
                : $"Emulator configuration findings: {matches.Count} finding(s). Review a supported repair option or scan again.",
                matches, intent);
        }

        if (intent == AssistantIntent.EmulatorRepair)
        {
            string target = RepairTarget(text);
            var emulatorFindings = suggestions.Where(IsEmulatorFinding)
                .Where(suggestion => string.IsNullOrWhiteSpace(target) || MatchesTarget(suggestion, target))
                .ToList();
            return new AssistantReply(emulatorFindings.Count == 0
                ? string.IsNullOrWhiteSpace(target)
                    ? "No supported emulator repair options are available."
                    : $"No supported emulator repair options were found for {target}. Run diagnostics or check the executable in Emulator Manager."
                : $"Supported repair options for {target switch { "" => "emulator configuration", _ => target }}: {emulatorFindings.Count} finding(s). Preview each field change before applying it.",
                emulatorFindings, intent);
        }

        if (intent == AssistantIntent.Bios)
            return Filter("BIOS and firmware findings:", suggestions, suggestion =>
                suggestion.DiagnosticId.Contains("requirement", StringComparison.OrdinalIgnoreCase) ||
                suggestion.Title.Contains("BIOS", StringComparison.OrdinalIgnoreCase) ||
                suggestion.Title.Contains("firmware", StringComparison.OrdinalIgnoreCase), intent);

        if (intent == AssistantIntent.Emulator)
            return Filter("Emulator findings:", suggestions, suggestion =>
                IsEmulatorFinding(suggestion) ||
                suggestion.DiagnosticId.StartsWith("missing-emulator", StringComparison.Ordinal) ||
                suggestion.DiagnosticId.StartsWith("invalid-working-directory", StringComparison.Ordinal), intent);

        if (intent == AssistantIntent.Lan)
            return Filter("LAN Play findings:", suggestions,
                suggestion => suggestion.DiagnosticId.StartsWith("multiplayer:", StringComparison.Ordinal), intent);

        if (intent == AssistantIntent.Hardware)
            return Filter("Hardware findings:", suggestions,
                suggestion => suggestion.DiagnosticId.StartsWith("hardware.", StringComparison.Ordinal), intent);

        if (intent == AssistantIntent.Launch)
        {
            var gameTitle = suggestions.Select(suggestion => suggestion.GameTitle)
                .Where(title => !string.IsNullOrWhiteSpace(title))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault(title => text.Contains(title, StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrWhiteSpace(gameTitle))
            {
                var gameFindings = suggestions.Where(suggestion =>
                    string.Equals(suggestion.GameTitle, gameTitle, StringComparison.OrdinalIgnoreCase)).ToList();
                return new AssistantReply(gameFindings.Count == 0
                    ? $"No launch findings are recorded for {gameTitle}."
                    : $"Launch findings for {gameTitle}:", gameFindings, intent);
            }
            return Filter("Launch findings:", suggestions, suggestion =>
                suggestion.DiagnosticId.StartsWith("invalid-launch", StringComparison.Ordinal) ||
                suggestion.DiagnosticId.StartsWith("missing-game-file", StringComparison.Ordinal) ||
                suggestion.DiagnosticId.StartsWith("missing-emulator", StringComparison.Ordinal) ||
                suggestion.DiagnosticId.StartsWith("invalid-working-directory", StringComparison.Ordinal), intent);
        }

        return new AssistantReply(
            "I did not recognize that request. Try: cover art, missing game files, emulators, fix xemu, scan emulators, BIOS, TeknoParrot, duplicates, controllers, LAN Play, repair history, or why won't <game> launch.",
            suggestions, AssistantIntent.Unknown);
    }

    public AssistantIntent DetectIntent(string? query)
    {
        string text = (query ?? string.Empty).Trim();
        string lower = text.ToLowerInvariant();
        if (text.Length == 0 || lower is "help" or "?" or "commands") return AssistantIntent.Help;
        if (lower is "clear" or "reset") return AssistantIntent.Clear;
        if (lower is "all" or "show all" or "everything") return AssistantIntent.All;
        if (lower.Contains("history", StringComparison.Ordinal)) return AssistantIntent.History;
        if (lower.Contains("priority", StringComparison.Ordinal) || lower.Contains("fix first", StringComparison.Ordinal) ||
            lower.Contains("most important", StringComparison.Ordinal)) return AssistantIntent.Priority;
        if (lower.Contains("duplicate", StringComparison.Ordinal)) return AssistantIntent.Duplicates;
        if (lower.Contains("cover", StringComparison.Ordinal) || lower.Contains("artwork", StringComparison.Ordinal) ||
            lower.Contains("media", StringComparison.Ordinal)) return AssistantIntent.Media;
        if (lower.Contains("game file", StringComparison.Ordinal) || lower.Contains("missing file", StringComparison.Ordinal) ||
            lower.Contains("missing game", StringComparison.Ordinal)) return AssistantIntent.MissingFiles;
        if (lower.Contains("tekno", StringComparison.Ordinal)) return AssistantIntent.TeknoParrot;
        if (lower.Contains("bios", StringComparison.Ordinal) || lower.Contains("firmware", StringComparison.Ordinal)) return AssistantIntent.Bios;

        bool mentionsEmulator = lower.Contains("emulator", StringComparison.Ordinal) ||
            lower.Contains("template", StringComparison.Ordinal) ||
            lower.Contains("config", StringComparison.Ordinal) ||
            EmulatorCatalog.Entries.Any(entry => lower.Contains(entry.Name.ToLowerInvariant(), StringComparison.Ordinal));
        bool asksToScan = lower.Contains("scan", StringComparison.Ordinal) ||
            lower.Contains("diagnose", StringComparison.Ordinal) ||
            lower.Contains("check", StringComparison.Ordinal) ||
            lower.Contains("detect", StringComparison.Ordinal);
        bool asksToRepair = lower.Contains("fix", StringComparison.Ordinal) ||
            lower.Contains("repair", StringComparison.Ordinal) ||
            lower.Contains("correct", StringComparison.Ordinal);

        if (mentionsEmulator && asksToRepair) return AssistantIntent.EmulatorRepair;
        if (mentionsEmulator && asksToScan) return AssistantIntent.EmulatorScan;
        if (lower.Contains("network", StringComparison.Ordinal) || lower.Contains("lan play", StringComparison.Ordinal) ||
            lower.Contains("multiplayer", StringComparison.Ordinal)) return AssistantIntent.Lan;
        if (mentionsEmulator) return AssistantIntent.Emulator;
        if (lower.Contains("hardware", StringComparison.Ordinal) || lower.Contains("controller", StringComparison.Ordinal) ||
            lower.Contains("gamepad", StringComparison.Ordinal) || lower.Contains("storage", StringComparison.Ordinal) ||
            lower.Contains("memory", StringComparison.Ordinal)) return AssistantIntent.Hardware;
        if (lower.Contains("launch", StringComparison.Ordinal) || lower.Contains("start", StringComparison.Ordinal) ||
            lower.Contains("why", StringComparison.Ordinal)) return AssistantIntent.Launch;
        return AssistantIntent.Unknown;
    }

    private static bool IsEmulatorFinding(WizardSuggestion suggestion) =>
        suggestion.EmulatorId != null ||
        suggestion.DiagnosticId.StartsWith("emulator.", StringComparison.Ordinal);

    private static bool MatchesTarget(WizardSuggestion suggestion, string target) =>
        suggestion.AffectedItem.Contains(target, StringComparison.OrdinalIgnoreCase) ||
        (suggestion.Title ?? string.Empty).Contains(target, StringComparison.OrdinalIgnoreCase) ||
        (suggestion.EmulatorId ?? string.Empty).Contains(target, StringComparison.OrdinalIgnoreCase);

    private static string RepairTarget(string text)
    {
        string target = text.Trim();
        foreach (string prefix in new[] { "fix", "repair", "correct" })
        {
            if (target.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                target = target[prefix.Length..].Trim();
                break;
            }
        }
        foreach (string word in new[] { "the", "my", "emulator", "configuration", "config", "please" })
            target = target.Replace(word, string.Empty, StringComparison.OrdinalIgnoreCase);
        return target.Trim(' ', '.', '!', '?', ',', ';', ':');
    }

    private static AssistantReply Filter(string heading, IReadOnlyList<WizardSuggestion> suggestions,
        Func<WizardSuggestion, bool> predicate, AssistantIntent intent)
    {
        var matches = suggestions.Where(predicate).ToList();
        return new AssistantReply(matches.Count == 0 ? heading + " no matching findings." : $"{heading} {matches.Count} finding(s).",
            matches, intent);
    }
}

public sealed class AssistantReply
{
    public AssistantReply(string message, IReadOnlyList<WizardSuggestion> suggestions, AssistantIntent intent = AssistantIntent.Unknown)
    {
        Message = message;
        Suggestions = suggestions;
        Intent = intent;
    }

    public string Message { get; }
    public IReadOnlyList<WizardSuggestion> Suggestions { get; }
    public AssistantIntent Intent { get; }
}
