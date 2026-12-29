using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;

namespace Arcadia.Core.Services;

/// <summary>One system row in the system wheel, including whether it is shown.</summary>
public sealed class WheelSystemSetting
{
    public string SystemName { get; set; } = string.Empty;
    public bool Enabled { get; set; } = true;
}

/// <summary>
/// Stores wheel order and enabled state for each system in an Arcadia-owned JSON file.
/// The Game Wheel shows only games whose normalised system is enabled.
/// </summary>
public sealed class WheelManagerService
{
    private sealed class WheelFile
    {
        public List<WheelSystemSetting> Systems { get; set; } = new();
    }

    private readonly string _storePath;
    private readonly List<WheelSystemSetting> _systems = new();

    public WheelManagerService(string storePath)
    {
        if (string.IsNullOrWhiteSpace(storePath))
            throw new ArgumentException("A wheel settings path is required.", nameof(storePath));
        _storePath = Path.GetFullPath(storePath);
        Load();
    }

    public string StorePath => _storePath;
    public IReadOnlyList<WheelSystemSetting> Systems => _systems;

    private void Load()
    {
        if (!File.Exists(_storePath)) return;
        try
        {
            string json = File.ReadAllText(_storePath);
            List<WheelSystemSetting>? loaded = null;
            string trimmed = json.TrimStart();
            if (trimmed.StartsWith("[", StringComparison.Ordinal))
                loaded = JsonConvert.DeserializeObject<List<WheelSystemSetting>>(json);
            else
                loaded = JsonConvert.DeserializeObject<WheelFile>(json)?.Systems;
            if (loaded == null) return;
            foreach (var entry in loaded)
            {
                if (entry == null || string.IsNullOrWhiteSpace(entry.SystemName)) continue;
                string name = entry.SystemName.Trim();
                if (_systems.Any(existing => string.Equals(existing.SystemName, name, StringComparison.OrdinalIgnoreCase))) continue;
                _systems.Add(new WheelSystemSetting { SystemName = name, Enabled = entry.Enabled });
            }
        }
        catch (Exception)
        {
            // A damaged wheel file falls back to defaults instead of blocking the shell.
            _systems.Clear();
        }
    }

    /// <summary>
    /// Merges saved order and enabled state with the systems currently available.
    /// New systems are appended enabled. Unavailable systems are dropped from the working list.
    /// Call <see cref="Save"/> after a user change; this method does not write to disk.
    /// </summary>
    public IReadOnlyList<WheelSystemSetting> Synchronize(IEnumerable<string>? availableSystems)
    {
        var available = new List<string>();
        foreach (string? raw in availableSystems ?? Array.Empty<string>())
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            string name = raw.Trim();
            if (!available.Any(existing => string.Equals(existing, name, StringComparison.OrdinalIgnoreCase)))
                available.Add(name);
        }

        var merged = new List<WheelSystemSetting>();
        foreach (var saved in _systems)
        {
            string? match = available.FirstOrDefault(name => string.Equals(name, saved.SystemName, StringComparison.OrdinalIgnoreCase));
            if (match == null) continue;
            merged.Add(new WheelSystemSetting { SystemName = match, Enabled = saved.Enabled });
        }
        foreach (string name in available)
        {
            if (merged.Any(existing => string.Equals(existing.SystemName, name, StringComparison.OrdinalIgnoreCase))) continue;
            merged.Add(new WheelSystemSetting { SystemName = name, Enabled = true });
        }
        _systems.Clear();
        _systems.AddRange(merged);
        return _systems;
    }

    public bool IsEnabled(string? systemName)
    {
        if (string.IsNullOrWhiteSpace(systemName)) return true;
        var entry = _systems.FirstOrDefault(item =>
            string.Equals(item.SystemName, systemName.Trim(), StringComparison.OrdinalIgnoreCase));
        return entry?.Enabled ?? true;
    }

    public void SetEnabled(string systemName, bool enabled)
    {
        if (string.IsNullOrWhiteSpace(systemName)) return;
        string name = systemName.Trim();
        var entry = _systems.FirstOrDefault(item =>
            string.Equals(item.SystemName, name, StringComparison.OrdinalIgnoreCase));
        if (entry == null)
        {
            _systems.Add(new WheelSystemSetting { SystemName = name, Enabled = enabled });
            return;
        }
        entry.Enabled = enabled;
    }

    public bool MoveUp(string systemName) => Move(systemName, -1);

    public bool MoveDown(string systemName) => Move(systemName, 1);

    private bool Move(string systemName, int offset)
    {
        if (string.IsNullOrWhiteSpace(systemName)) return false;
        int index = _systems.FindIndex(item =>
            string.Equals(item.SystemName, systemName.Trim(), StringComparison.OrdinalIgnoreCase));
        int target = index + offset;
        if (index < 0 || target < 0 || target >= _systems.Count) return false;
        (_systems[index], _systems[target]) = (_systems[target], _systems[index]);
        return true;
    }

    public void EnableAll()
    {
        foreach (var entry in _systems) entry.Enabled = true;
    }

    public void DisableAll()
    {
        foreach (var entry in _systems) entry.Enabled = false;
    }

    /// <summary>Writes the current order and enabled state with an atomic replace.</summary>
    public void Save()
    {
        string? directory = Path.GetDirectoryName(_storePath);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        string temporaryPath = _storePath + ".tmp." + Guid.NewGuid().ToString("N");
        try
        {
            string json = JsonConvert.SerializeObject(new WheelFile { Systems = _systems }, Formatting.Indented);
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
