using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Arcadia.Core.Models;
using Arcadia.Core.Services;

namespace Arcadia.SmartWizard;

/// <summary>Checks emulator records for configuration gaps that do not require launching them.</summary>
public sealed class EmulatorConfigDiagnosticProvider : IDiagnosticProvider
{
    public string Id => "emulator-config";

    public IEnumerable<DiagnosticResult> Diagnose(DiagnosticContext context)
    {
        var emulators = context.Database.GetAllEmulators();
        foreach (var group in emulators
                     .Where(emulator => !string.IsNullOrWhiteSpace(emulator.Name))
                     .GroupBy(emulator => emulator.Name.Trim(), StringComparer.OrdinalIgnoreCase)
                     .Where(group => group.Count() > 1))
        {
            foreach (var emulator in group)
                yield return Result("emulator.duplicate-name", emulator,
                    "More than one emulator uses this name.",
                    "Rename one configuration so the correct emulator is easy to select.");
        }

        foreach (var group in emulators
                     .Where(emulator => !string.IsNullOrWhiteSpace(emulator.ExecutablePath))
                     .GroupBy(emulator => SafeFullPath(emulator.ExecutablePath), StringComparer.OrdinalIgnoreCase)
                     .Where(group => group.Key.Length > 0 && group.Count() > 1))
        {
            foreach (var emulator in group)
                yield return Result("emulator.duplicate-path", emulator,
                    "More than one emulator uses this executable path.",
                    "Keep one configuration or give each emulator a distinct executable.");
        }

        foreach (var emulator in emulators)
        {
            var catalog = EmulatorCatalog.Match(emulator);
            string displayName = string.IsNullOrWhiteSpace(emulator.Name) ? "Emulator configuration" : emulator.Name;
            string executable = string.IsNullOrWhiteSpace(emulator.ExecutablePath)
                ? string.Empty
                : SafeFullPath(emulator.ExecutablePath);
            string? discoveredExecutable = catalog == null ? null : EmulatorCatalog.FindExecutable(catalog);
            bool executableExists = executable.Length > 0 && File.Exists(executable);
            bool canRepairExecutable = !executableExists && !string.IsNullOrWhiteSpace(discoveredExecutable);

            if (string.IsNullOrWhiteSpace(emulator.Name))
                yield return Result("emulator.missing-name", emulator,
                    "This emulator has no name.", "Enter a name in Emulator Manager.",
                    supportsAutomaticRepair: catalog != null);

            if (emulator.SupportedPlatforms == null || !emulator.SupportedPlatforms.Any(value => !string.IsNullOrWhiteSpace(value)))
                yield return Result("emulator.missing-platforms", emulator,
                    "This emulator has no supported platform.", "Add at least one platform in Emulator Manager.",
                    supportsAutomaticRepair: catalog != null);

            if (emulator.SupportedExtensions == null || !emulator.SupportedExtensions.Any(value => !string.IsNullOrWhiteSpace(value)))
                yield return Result("emulator.missing-extensions", emulator,
                    "This emulator has no supported ROM extension.", "Add at least one extension in Emulator Manager.",
                    supportsAutomaticRepair: catalog != null);

            if (HasUnbalancedQuotes(emulator.CommandLineTemplate))
                yield return Result("emulator.invalid-template", emulator,
                    "The command-line template contains an unmatched quote.",
                    "Correct the template before launching a game with this emulator.",
                    supportsAutomaticRepair: true);

            if (!executableExists)
                yield return Result("emulator.missing-executable", emulator,
                    "The emulator executable cannot be found.",
                    canRepairExecutable
                        ? "Preview a repair that uses the detected installed executable."
                        : "Choose the emulator executable in Emulator Manager.",
                    supportsAutomaticRepair: canRepairExecutable);

            if (!string.IsNullOrWhiteSpace(emulator.WorkingDirectory) && !Directory.Exists(SafeFullPath(emulator.WorkingDirectory)))
                yield return Result("emulator.invalid-working-directory", emulator,
                    "The emulator working directory does not exist.",
                    executableExists
                        ? "Preview a repair that uses the executable folder."
                        : "Choose an existing working directory in Emulator Manager.",
                    supportsAutomaticRepair: executableExists);

            if (catalog != null && !executableExists && !canRepairExecutable)
                yield return Result("emulator.installation-not-found", emulator,
                    $"No installed {catalog.Name} executable was found in the common install folders.",
                    "Install the emulator from a lawful source, or choose its executable manually. Arcadia will not download it.");

            if (catalog != null && string.Equals(catalog.Name, "xemu", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(emulator.CommandLineTemplate) &&
                catalog.SafeLegacyTemplates.Any(template =>
                    string.Equals(template, emulator.CommandLineTemplate.Trim(), StringComparison.OrdinalIgnoreCase)))
                yield return Result("emulator.invalid-template", emulator,
                    "The xemu launch arguments use a legacy ROM-only template.",
                    "Preview a repair that uses the documented -dvd_path option.",
                    supportsAutomaticRepair: true);

            foreach (var profile in emulator.Profiles ?? new List<EmulatorProfile>())
            {
                if (string.IsNullOrWhiteSpace(profile.ConfigFilePath)) continue;
                if (!File.Exists(SafeFullPath(profile.ConfigFilePath)))
                    yield return Result("emulator.missing-profile-config", emulator,
                        $"The configuration file for profile '{profile.Name}' was not found.",
                        "Point the profile at an existing configuration file, or remove the stale profile path. Arcadia will not create or edit the emulator's file.");
            }

            foreach (var requirement in (emulator.BiosRequirements ?? new List<BiosRequirement>()).Where(value => !value.IsOptional))
            {
                string path = !string.IsNullOrWhiteSpace(requirement.ExpectedPath)
                    ? SafeFullPath(requirement.ExpectedPath)
                    : Path.Combine(SafeFullPath(emulator.WorkingDirectory), requirement.FileName ?? string.Empty);
                if (!File.Exists(path))
                    yield return Result("emulator.missing-requirement", emulator,
                        $"Required user-supplied emulator file '{requirement.FileName}' is missing.",
                        "Provide the required file from a lawful source, then set its path in the emulator configuration. Arcadia will not download firmware.");
            }
        }
    }

    private static string SafeFullPath(string path)
    {
        try { return Path.GetFullPath(Environment.ExpandEnvironmentVariables(path.Trim())); }
        catch { return string.Empty; }
    }

    private static bool HasUnbalancedQuotes(string? value)
    {
        if (string.IsNullOrEmpty(value)) return false;
        int quotes = 0;
        for (int index = 0; index < value.Length; index++)
            if (value[index] == '"' && (index == 0 || value[index - 1] != '\\')) quotes++;
        return quotes % 2 != 0;
    }

    private DiagnosticResult Result(string id, Emulator emulator, string explanation, string repair,
        bool supportsAutomaticRepair = false) =>
        new()
        {
            Id = id,
            ProviderId = Id,
            Severity = supportsAutomaticRepair ? DiagnosticSeverity.Warning : DiagnosticSeverity.Information,
            AffectedItem = string.IsNullOrWhiteSpace(emulator.Name) ? "Emulator configuration" : emulator.Name,
            Explanation = explanation,
            ProposedRepair = repair,
            SupportsAutomaticRepair = supportsAutomaticRepair,
            EmulatorId = emulator.Id,
            RepairTarget = supportsAutomaticRepair ? emulator.Id : null
        };
}
