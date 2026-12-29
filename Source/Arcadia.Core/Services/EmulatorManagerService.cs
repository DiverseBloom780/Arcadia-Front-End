using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Arcadia.Core.Models;

namespace Arcadia.Core.Services
{
    public sealed class EmulatorValidationResult
    {
        public bool IsValid => Errors.Count == 0;
        public List<string> Errors { get; } = new();
    }

    /// <summary>Validates and persists emulator configurations using the shared game database.</summary>
    public sealed class EmulatorManagerService
    {
        private readonly GameDatabase _database;

        public EmulatorManagerService(GameDatabase database) => _database = database;

        public IReadOnlyList<Emulator> GetAll() => _database.GetAllEmulators();

        public void Save(Emulator emulator)
        {
            var validation = Validate(emulator);
            if (!validation.IsValid) throw new ArgumentException(string.Join(Environment.NewLine, validation.Errors));
            if (string.IsNullOrWhiteSpace(emulator.Id)) emulator.Id = Guid.NewGuid().ToString("N");
            emulator.Name = emulator.Name.Trim();
            emulator.ExecutablePath = Path.GetFullPath(Environment.ExpandEnvironmentVariables(emulator.ExecutablePath.Trim()));
            if (string.IsNullOrWhiteSpace(emulator.WorkingDirectory))
                emulator.WorkingDirectory = Path.GetDirectoryName(emulator.ExecutablePath) ?? string.Empty;
            emulator.SupportedPlatforms = NormalizeList(emulator.SupportedPlatforms);
            emulator.SupportedExtensions = NormalizeExtensions(emulator.SupportedExtensions);
            _database.SaveEmulator(emulator);
        }

        public void Remove(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("An emulator ID is required.", nameof(id));
            _database.DeleteEmulator(id);
        }

        public EmulatorValidationResult Validate(Emulator emulator)
        {
            var result = new EmulatorValidationResult();
            if (string.IsNullOrWhiteSpace(emulator.Name)) result.Errors.Add("Enter an emulator name.");
            if (string.IsNullOrWhiteSpace(emulator.ExecutablePath)) result.Errors.Add("Choose the emulator executable.");
            else if (!File.Exists(Environment.ExpandEnvironmentVariables(emulator.ExecutablePath.Trim())))
                result.Errors.Add("The emulator executable does not exist.");
            if (emulator.SupportedPlatforms == null || !emulator.SupportedPlatforms.Any(value => !string.IsNullOrWhiteSpace(value)))
                result.Errors.Add("Add at least one supported platform.");
            if (emulator.SupportedExtensions == null || !emulator.SupportedExtensions.Any(value => !string.IsNullOrWhiteSpace(value)))
                result.Errors.Add("Add at least one ROM extension.");
            if (HasUnbalancedQuotes(emulator.CommandLineTemplate))
                result.Errors.Add("Correct the unmatched quote in the launch-arguments template.");
            return result;
        }

        /// <summary>Finds installed common emulators and read-only configuration files. It does not download or change files.</summary>
        public IReadOnlyList<Emulator> DetectSupported() => EmulatorCatalog.DetectInstalled();

        public IReadOnlyList<string> DiscoverConfigurationFiles(Emulator emulator)
        {
            var entry = EmulatorCatalog.Match(emulator);
            if (entry == null) return Array.Empty<string>();
            var files = new List<string>();
            if (!string.IsNullOrWhiteSpace(emulator.ExecutablePath) && File.Exists(emulator.ExecutablePath))
            {
                var config = EmulatorCatalog.FindConfigFile(entry, emulator.ExecutablePath);
                if (!string.IsNullOrWhiteSpace(config)) files.Add(config);
            }
            files.AddRange((emulator.Profiles ?? new List<EmulatorProfile>())
                .Select(profile => profile.ConfigFilePath)
                .Where(path => !string.IsNullOrWhiteSpace(path) && File.Exists(path)));
            return files.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }

        private static bool HasUnbalancedQuotes(string? value)
        {
            if (string.IsNullOrEmpty(value)) return false;
            int quotes = 0;
            for (int index = 0; index < value.Length; index++)
                if (value[index] == '"' && (index == 0 || value[index - 1] != '\\')) quotes++;
            return quotes % 2 != 0;
        }

        private static List<string> NormalizeList(IEnumerable<string>? values) => (values ?? Array.Empty<string>())
            .Select(value => value.Trim()).Where(value => value.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        private static List<string> NormalizeExtensions(IEnumerable<string>? values) => NormalizeList(values)
            .Select(value => value.StartsWith('.') ? value : "." + value).ToList();
    }
}
