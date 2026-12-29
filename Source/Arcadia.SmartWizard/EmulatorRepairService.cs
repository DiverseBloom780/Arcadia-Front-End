using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Arcadia.Core.Models;
using Arcadia.Core.Services;

namespace Arcadia.SmartWizard;

public sealed class EmulatorFieldChange
{
    public string Field { get; init; } = string.Empty;
    public string Label { get; init; } = string.Empty;
    public string Before { get; init; } = string.Empty;
    public string After { get; init; } = string.Empty;
    public bool Selected { get; set; } = true;
}

public sealed class EmulatorRepairPreview
{
    public string EmulatorId { get; init; } = string.Empty;
    public string EmulatorName { get; init; } = string.Empty;
    public string ExpectedData { get; init; } = string.Empty;
    public string? DetectedConfigPath { get; init; }
    public List<EmulatorFieldChange> Changes { get; } = new();
    public List<string> Warnings { get; } = new();
    public List<string> Errors { get; } = new();
    public bool HasChanges => Changes.Count > 0 && Errors.Count == 0;
}

public sealed class EmulatorRepairHistoryEntry
{
    public DateTime AppliedAt { get; set; }
    public string EmulatorId { get; set; } = string.Empty;
    public string EmulatorName { get; set; } = string.Empty;
    public List<string> Fields { get; set; } = new();
    public string NewData { get; set; } = string.Empty;
    public string BackupPath { get; set; } = string.Empty;
}

/// <summary>
/// Builds and applies field-scoped changes to an Arcadia emulator record. It never
/// edits the emulator's own configuration file and never overwrites a complete record
/// without an explicit preview and confirmation.
/// </summary>
public sealed class EmulatorRepairService
{
    private readonly GameDatabase _database;
    private readonly string _repairDirectory;
    private readonly string _historyPath;

    public EmulatorRepairService(GameDatabase database, string? repairDirectory = null)
    {
        _database = database ?? throw new ArgumentNullException(nameof(database));
        _repairDirectory = repairDirectory ?? Path.Combine(
            Path.GetDirectoryName(Path.GetFullPath(database.DatabasePath)) ?? string.Empty,
            "SmartWizard", "Repairs", "Emulators");
        _historyPath = Path.Combine(_repairDirectory, "emulator-repair-history.json");
    }

    public string RepairDirectory => _repairDirectory;
    public string HistoryFilePath => _historyPath;

    public EmulatorRepairPreview Preview(string emulatorId)
    {
        var current = _database.GetEmulator(emulatorId)
            ?? throw new InvalidOperationException("The emulator configuration no longer exists.");
        string expectedData = _database.GetEmulatorData(emulatorId)
            ?? JsonConvert.SerializeObject(current);
        var catalog = EmulatorCatalog.Match(current);
        string? detectedConfig = catalog == null ? null : EmulatorCatalog.FindConfigFile(catalog, current.ExecutablePath);

        var proposed = Clone(current);
        var preview = new EmulatorRepairPreview
        {
            EmulatorId = current.Id,
            EmulatorName = string.IsNullOrWhiteSpace(current.Name) ? "Emulator configuration" : current.Name,
            ExpectedData = expectedData,
            DetectedConfigPath = detectedConfig
        };

        void Propose(string field, string label, string before, string after, Action apply)
        {
            if (string.Equals(before, after, StringComparison.Ordinal)) return;
            if (preview.Changes.Any(change => string.Equals(change.Field, field, StringComparison.Ordinal))) return;
            apply();
            preview.Changes.Add(new EmulatorFieldChange
            {
                Field = field,
                Label = label,
                Before = before,
                After = after
            });
        }

        string expandedExecutable = SafeExpand(current.ExecutablePath);
        bool executableExists = !string.IsNullOrWhiteSpace(expandedExecutable) && File.Exists(expandedExecutable);

        if (string.IsNullOrWhiteSpace(current.Name) && catalog != null)
            Propose("Name", "Emulator name", current.Name, catalog.Name, () => proposed.Name = catalog.Name);

        if (!executableExists)
        {
            string? discovered = catalog == null ? null : EmulatorCatalog.FindExecutable(catalog);
            if (!string.IsNullOrWhiteSpace(discovered))
                Propose("ExecutablePath", "Emulator executable", current.ExecutablePath, discovered,
                    () => proposed.ExecutablePath = discovered);
            else
                preview.Errors.Add(catalog == null
                    ? "No installed executable was found. Choose the emulator executable in Emulator Manager."
                    : $"No installed {catalog.Name} executable was found. Install it or choose its executable manually.");
        }

        string proposedExecutable = string.IsNullOrWhiteSpace(proposed.ExecutablePath)
            ? expandedExecutable
            : SafeExpand(proposed.ExecutablePath);
        if (string.IsNullOrWhiteSpace(current.WorkingDirectory) ||
            !Directory.Exists(SafeExpand(current.WorkingDirectory)))
        {
            string? directory = string.IsNullOrWhiteSpace(proposedExecutable)
                ? null
                : Path.GetDirectoryName(proposedExecutable);
            if (!string.IsNullOrWhiteSpace(directory))
                Propose("WorkingDirectory", "Working directory", current.WorkingDirectory, directory,
                    () => proposed.WorkingDirectory = directory);
            else
                preview.Warnings.Add("The working directory is missing or unavailable, and no executable folder could be resolved.");
        }

        if (catalog != null && (current.SupportedPlatforms == null || !current.SupportedPlatforms.Any(value => !string.IsNullOrWhiteSpace(value))))
            Propose("SupportedPlatforms", "Supported platforms", JoinList(current.SupportedPlatforms), string.Join(", ", catalog.Platforms),
                () => proposed.SupportedPlatforms = catalog.Platforms.ToList());

        if (catalog != null && (current.SupportedExtensions == null || !current.SupportedExtensions.Any(value => !string.IsNullOrWhiteSpace(value))))
            Propose("SupportedExtensions", "ROM extensions", JoinList(current.SupportedExtensions), string.Join(", ", catalog.Extensions),
                () => proposed.SupportedExtensions = catalog.Extensions.ToList());

        string template = current.CommandLineTemplate ?? string.Empty;
        string? safeTemplate = catalog?.SafeLegacyTemplates
            .FirstOrDefault(value => string.Equals(value, template.Trim(), StringComparison.OrdinalIgnoreCase));
        if (string.IsNullOrWhiteSpace(template))
        {
            string replacement = catalog?.LaunchTemplate ?? "{rom}";
            Propose("CommandLineTemplate", "Launch arguments", template, replacement,
                () => proposed.CommandLineTemplate = replacement);
        }
        else if (safeTemplate != null && catalog != null &&
                 !string.Equals(template.Trim(), catalog.LaunchTemplate, StringComparison.OrdinalIgnoreCase))
        {
            Propose("CommandLineTemplate", "Launch arguments", template, catalog.LaunchTemplate,
                () => proposed.CommandLineTemplate = catalog.LaunchTemplate);
        }
        else if (catalog?.Name == "xemu" &&
                 !template.Contains("-dvd_path", StringComparison.OrdinalIgnoreCase) &&
                 !template.Contains("-config_path", StringComparison.OrdinalIgnoreCase))
        {
            preview.Warnings.Add("The xemu launch arguments do not use the documented -dvd_path or -config_path option. Review the template manually.");
        }

        if (HasUnbalancedQuotes(template))
            preview.Errors.Add("The current launch-arguments template contains an unmatched quote.");

        if (!string.IsNullOrWhiteSpace(current.ActiveProfileId) &&
            (current.Profiles == null || !current.Profiles.Any(profile => string.Equals(profile.Id, current.ActiveProfileId, StringComparison.OrdinalIgnoreCase))))
        {
            var first = current.Profiles?.FirstOrDefault();
            if (first != null)
                Propose("ActiveProfileId", "Active emulator profile", current.ActiveProfileId, first.Id,
                    () => proposed.ActiveProfileId = first.Id);
            else
                preview.Warnings.Add("The active emulator profile is missing, and no profile is available to select.");
        }

        foreach (var profile in current.Profiles ?? new List<EmulatorProfile>())
        {
            if (string.IsNullOrWhiteSpace(profile.ConfigFilePath)) continue;
            if (!File.Exists(SafeExpand(profile.ConfigFilePath)))
                preview.Warnings.Add($"The configuration file for profile '{profile.Name}' was not found: {profile.ConfigFilePath}");
        }

        foreach (var requirement in (current.BiosRequirements ?? new List<BiosRequirement>()).Where(value => !value.IsOptional))
        {
            string path = !string.IsNullOrWhiteSpace(requirement.ExpectedPath)
                ? SafeExpand(requirement.ExpectedPath)
                : Path.Combine(SafeExpand(proposed.WorkingDirectory), requirement.FileName ?? string.Empty);
            if (!File.Exists(path))
                preview.Warnings.Add($"Required user-supplied file '{requirement.FileName}' is missing. Provide it from a lawful source; Arcadia will not download it.");
        }

        if (catalog != null && string.IsNullOrWhiteSpace(detectedConfig))
            preview.Warnings.Add($"No {catalog.Name} configuration file was found in the known local locations. This is a warning, not a failed repair.");

        foreach (string error in ValidateProposed(proposed, catalog))
            if (!preview.Errors.Contains(error, StringComparer.Ordinal)) preview.Errors.Add(error);

        return preview;
    }

    public void Apply(EmulatorRepairPreview preview, IReadOnlyCollection<string>? selectedFields = null)
    {
        ArgumentNullException.ThrowIfNull(preview);
        if (preview.Errors.Count > 0)
            throw new InvalidOperationException("The repair preview has errors and cannot be applied: " + string.Join(" ", preview.Errors));

        var requested = (selectedFields ?? preview.Changes.Where(change => change.Selected).Select(change => change.Field))
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.Ordinal)
            .ToHashSet(StringComparer.Ordinal);
        if (requested.Count == 0)
            throw new InvalidOperationException("Select at least one field to repair.");
        foreach (string field in requested)
            if (!preview.Changes.Any(change => string.Equals(change.Field, field, StringComparison.Ordinal)))
                throw new InvalidOperationException($"The repair preview does not contain the field '{field}'.");

        string currentData = _database.GetEmulatorData(preview.EmulatorId)
            ?? throw new InvalidOperationException("The emulator configuration no longer exists.");
        if (!string.Equals(currentData, preview.ExpectedData, StringComparison.Ordinal))
            throw new InvalidOperationException("The emulator configuration changed after the preview. Create a new preview before applying.");
        var updated = JsonConvert.DeserializeObject<Emulator>(currentData)
            ?? throw new InvalidOperationException("The emulator configuration could not be read.");

        foreach (string field in requested)
        {
            var change = preview.Changes.First(value => string.Equals(value.Field, field, StringComparison.Ordinal));
            switch (field)
            {
                case "Name": updated.Name = change.After; break;
                case "ExecutablePath": updated.ExecutablePath = change.After; break;
                case "WorkingDirectory": updated.WorkingDirectory = change.After; break;
                case "SupportedPlatforms": updated.SupportedPlatforms = SplitList(change.After); break;
                case "SupportedExtensions": updated.SupportedExtensions = SplitList(change.After); break;
                case "CommandLineTemplate": updated.CommandLineTemplate = change.After; break;
                case "ActiveProfileId": updated.ActiveProfileId = change.After; break;
                default: throw new InvalidOperationException($"The field '{field}' is not supported by the emulator repair service.");
            }
        }

        var validation = ValidateProposed(updated, EmulatorCatalog.Match(updated));
        if (validation.Count > 0)
            throw new InvalidOperationException("The repaired configuration is not valid: " + string.Join(" ", validation));

        Directory.CreateDirectory(_repairDirectory);
        string backupPath = Path.Combine(_repairDirectory,
            $"{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.json");
        File.WriteAllText(backupPath, currentData);
        string newData = JsonConvert.SerializeObject(updated);
        var historyEntry = new EmulatorRepairHistoryEntry
        {
            AppliedAt = DateTime.UtcNow,
            EmulatorId = preview.EmulatorId,
            EmulatorName = preview.EmulatorName,
            Fields = requested.OrderBy(value => value, StringComparer.Ordinal).ToList(),
            NewData = newData,
            BackupPath = backupPath
        };
        var history = GetHistory().ToList();
        history.Add(historyEntry);
        SaveHistory(history);
        try
        {
            if (!_database.UpdateEmulatorIfUnchanged(preview.EmulatorId, preview.ExpectedData, updated))
                throw new InvalidOperationException("The emulator configuration changed while the repair was being applied. No change was made.");
        }
        catch
        {
            history.Remove(historyEntry);
            SaveHistory(history);
            TryDelete(backupPath);
            throw;
        }
    }

    public IReadOnlyList<EmulatorRepairHistoryEntry> GetHistory()
    {
        if (!File.Exists(_historyPath)) return Array.Empty<EmulatorRepairHistoryEntry>();
        try
        {
            return JsonConvert.DeserializeObject<List<EmulatorRepairHistoryEntry>>(File.ReadAllText(_historyPath))
                ?? new List<EmulatorRepairHistoryEntry>();
        }
        catch (JsonException) { return Array.Empty<EmulatorRepairHistoryEntry>(); }
        catch (IOException) { return Array.Empty<EmulatorRepairHistoryEntry>(); }
    }

    public void Rollback(int historyIndex)
    {
        var history = GetHistory().ToList();
        if (historyIndex < 0 || historyIndex >= history.Count)
            throw new ArgumentOutOfRangeException(nameof(historyIndex));
        var entry = history[historyIndex];
        if (string.IsNullOrWhiteSpace(entry.BackupPath) || !File.Exists(entry.BackupPath))
            throw new InvalidOperationException("The backup for this repair is missing, so rollback was not applied.");
        string currentData = _database.GetEmulatorData(entry.EmulatorId)
            ?? throw new InvalidOperationException("The emulator configuration no longer exists.");
        if (!string.Equals(currentData, entry.NewData, StringComparison.Ordinal))
            throw new InvalidOperationException("The emulator configuration changed since this repair; rollback was not applied.");
        var previous = JsonConvert.DeserializeObject<Emulator>(File.ReadAllText(entry.BackupPath))
            ?? throw new InvalidOperationException("The repair backup could not be read.");
        if (!_database.UpdateEmulatorIfUnchanged(entry.EmulatorId, entry.NewData, previous))
            throw new InvalidOperationException("The emulator configuration changed while rollback was being applied. No change was made.");
        history.RemoveAt(historyIndex);
        SaveHistory(history);
    }

    private static List<string> ValidateProposed(Emulator emulator, EmulatorCatalogEntry? catalog)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(emulator.Name)) errors.Add("The emulator needs a name.");
        if (string.IsNullOrWhiteSpace(emulator.ExecutablePath))
            errors.Add("The emulator executable is missing.");
        else if (!File.Exists(SafeExpand(emulator.ExecutablePath)))
            errors.Add("The emulator executable does not exist.");
        if (emulator.SupportedPlatforms == null || !emulator.SupportedPlatforms.Any(value => !string.IsNullOrWhiteSpace(value)))
            errors.Add("The emulator needs at least one supported platform.");
        if (emulator.SupportedExtensions == null || !emulator.SupportedExtensions.Any(value => !string.IsNullOrWhiteSpace(value)))
            errors.Add("The emulator needs at least one ROM extension.");
        if (HasUnbalancedQuotes(emulator.CommandLineTemplate))
            errors.Add("The launch-arguments template contains an unmatched quote.");
        if (catalog?.Name == "xemu" && !string.IsNullOrWhiteSpace(emulator.CommandLineTemplate) &&
            !emulator.CommandLineTemplate.Contains("{rom}", StringComparison.OrdinalIgnoreCase) &&
            !emulator.CommandLineTemplate.Contains("-config_path", StringComparison.OrdinalIgnoreCase))
            errors.Add("The xemu launch arguments must contain {rom} or -config_path.");
        return errors;
    }

    private void SaveHistory(List<EmulatorRepairHistoryEntry> history)
    {
        Directory.CreateDirectory(_repairDirectory);
        string temp = _historyPath + ".tmp." + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllText(temp, JsonConvert.SerializeObject(history, Formatting.Indented));
            File.Move(temp, _historyPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    private static Emulator Clone(Emulator value) =>
        JsonConvert.DeserializeObject<Emulator>(JsonConvert.SerializeObject(value)) ?? new Emulator();

    private static string SafeExpand(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        try { return Environment.ExpandEnvironmentVariables(value.Trim()); }
        catch { return value.Trim(); }
    }

    private static string JoinList(IEnumerable<string>? values) => string.Join(", ", values ?? Array.Empty<string>());

    private static List<string> SplitList(string value) => value
        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToList();

    private static bool HasUnbalancedQuotes(string? value)
    {
        if (string.IsNullOrEmpty(value)) return false;
        int quotes = 0;
        for (int index = 0; index < value.Length; index++)
            if (value[index] == '"' && (index == 0 || value[index - 1] != '\\')) quotes++;
        return quotes % 2 != 0;
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }
}
