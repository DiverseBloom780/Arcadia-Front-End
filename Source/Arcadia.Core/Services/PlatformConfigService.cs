using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;

namespace Arcadia.Core.Services;

/// <summary>Per-platform choices that do not belong on the shared emulator record.</summary>
public sealed class PlatformConfig
{
    public string SystemName { get; set; } = string.Empty;
    public string PreferredEmulatorId { get; set; } = string.Empty;
    public string Notes { get; set; } = string.Empty;
}

/// <summary>
/// Stores per-platform preferred emulator and notes in an Arcadia-owned JSON file.
/// Emulator executables and launch templates stay in the SQLite emulator records.
/// </summary>
public sealed class PlatformConfigService
{
    private sealed class PlatformFile
    {
        public List<PlatformConfig> Platforms { get; set; } = new();
    }

    private readonly string _storePath;
    private readonly Dictionary<string, PlatformConfig> _configs = new(StringComparer.OrdinalIgnoreCase);

    public PlatformConfigService(string storePath)
    {
        if (string.IsNullOrWhiteSpace(storePath))
            throw new ArgumentException("A platform settings path is required.", nameof(storePath));
        _storePath = Path.GetFullPath(storePath);
        Load();
    }

    public string StorePath => _storePath;

    private void Load()
    {
        if (!File.Exists(_storePath)) return;
        try
        {
            var loaded = JsonConvert.DeserializeObject<PlatformFile>(File.ReadAllText(_storePath))?.Platforms;
            if (loaded == null) return;
            foreach (var config in loaded)
            {
                if (config == null || string.IsNullOrWhiteSpace(config.SystemName)) continue;
                string name = config.SystemName.Trim();
                _configs[name] = new PlatformConfig
                {
                    SystemName = name,
                    PreferredEmulatorId = (config.PreferredEmulatorId ?? string.Empty).Trim(),
                    Notes = config.Notes ?? string.Empty
                };
            }
        }
        catch (Exception)
        {
            _configs.Clear();
        }
    }

    public PlatformConfig Get(string systemName)
    {
        if (string.IsNullOrWhiteSpace(systemName)) return new PlatformConfig();
        return _configs.TryGetValue(systemName.Trim(), out var config)
            ? new PlatformConfig
            {
                SystemName = config.SystemName,
                PreferredEmulatorId = config.PreferredEmulatorId,
                Notes = config.Notes
            }
            : new PlatformConfig { SystemName = systemName.Trim() };
    }

    public void Set(string systemName, string? preferredEmulatorId, string? notes)
    {
        if (string.IsNullOrWhiteSpace(systemName)) throw new ArgumentException("A system name is required.", nameof(systemName));
        string name = systemName.Trim();
        _configs[name] = new PlatformConfig
        {
            SystemName = name,
            PreferredEmulatorId = (preferredEmulatorId ?? string.Empty).Trim(),
            Notes = notes ?? string.Empty
        };
    }

    /// <summary>Writes all platform entries with an atomic replace.</summary>
    public void Save()
    {
        string? directory = Path.GetDirectoryName(_storePath);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        string temporaryPath = _storePath + ".tmp." + Guid.NewGuid().ToString("N");
        try
        {
            var file = new PlatformFile
            {
                Platforms = _configs.Values
                    .OrderBy(config => config.SystemName, StringComparer.OrdinalIgnoreCase)
                    .ToList()
            };
            string json = JsonConvert.SerializeObject(file, Formatting.Indented);
            using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
            {
                writer.Write(json);
                writer.Flush();
                stream.Flush(flushToDisk: true);
            }
            File.Move(temporaryPath, _storePath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
        }
    }
}
