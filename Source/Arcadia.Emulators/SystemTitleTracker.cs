using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Arcadia.Core.Services;
using Newtonsoft.Json;

namespace Arcadia.Emulators;

/// <summary>Result of checking one system for titles that appeared since the last check.</summary>
public sealed class SystemTitleCheckResult
{
    public string SystemName { get; internal set; } = string.Empty;
    public string FolderPath { get; internal set; } = string.Empty;
    public bool HasFolder { get; internal set; }
    public bool FolderExists { get; internal set; }
    public bool IsFirstCheck { get; internal set; }
    public int FolderTitleCount { get; internal set; }
    public int LibraryTitleCount { get; internal set; }
    public List<string> NewFolderTitles { get; } = new();
    public List<string> NewLibraryTitles { get; } = new();
    public List<string> Errors { get; } = new();
    public int NewTitleCount => NewFolderTitles.Count + NewLibraryTitles.Count;
}

/// <summary>Tracks per-system title folders and snapshots so Arcadia can report newly added titles.</summary>
public sealed class SystemTitleTracker
{
    private static readonly string[] FallbackExtensions =
    {
        ".iso", ".bin", ".cue", ".chd", ".img", ".rom", ".zip", ".7z", ".pkg", ".nsp", ".xci",
        ".gba", ".gb", ".gbc", ".nds", ".nes", ".sfc", ".smc", ".z64", ".n64", ".gcm", ".rvz",
        ".wbfs", ".xex", ".cso", ".xbe"
    };

    private readonly string _storeFilePath;
    private TrackingState _state = new();

    public SystemTitleTracker(string storeFilePath)
    {
        if (string.IsNullOrWhiteSpace(storeFilePath))
            throw new ArgumentException("A tracking file path is required.", nameof(storeFilePath));
        _storeFilePath = Path.GetFullPath(storeFilePath);
        LoadState();
    }

    public string StoreFilePath => _storeFilePath;

    /// <summary>Returns the saved folder for a system, or an empty string if none is set.</summary>
    public string GetFolder(string? system)
    {
        if (string.IsNullOrWhiteSpace(system)) return string.Empty;
        return _state.Folders.TryGetValue(system.Trim(), out string? folder) ? folder : string.Empty;
    }

    /// <summary>Saves, changes or clears the title folder for one system.</summary>
    public void SetFolder(string? system, string? folder)
    {
        if (string.IsNullOrWhiteSpace(system)) throw new ArgumentException("A system name is required.", nameof(system));
        string name = system.Trim();
        if (string.IsNullOrWhiteSpace(folder))
        {
            _state.Folders.Remove(name);
        }
        else
        {
            string fullPath;
            try { fullPath = Path.GetFullPath(folder.Trim()); }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                throw new ArgumentException("The folder path is not valid.", nameof(folder), ex);
            }
            _state.Folders[name] = fullPath;
        }
        SaveState();
    }

    /// <summary>
    /// Scans each system's saved folder and compares library titles with the previous snapshot.
    /// The first check for a system saves a baseline and reports no new titles. Later checks
    /// return titles and folder files that were not in the previous snapshot.
    /// </summary>
    public Task<IReadOnlyList<SystemTitleCheckResult>> CheckForNewTitlesAsync(IEnumerable<string> systems,
        IReadOnlyDictionary<string, IReadOnlyList<string>> libraryTitlesBySystem,
        IReadOnlyDictionary<string, string[]>? allowedExtensionsBySystem = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(systems);
        var systemList = systems.Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return Task.Run<IReadOnlyList<SystemTitleCheckResult>>(() =>
        {
            var results = new List<SystemTitleCheckResult>();
            var libraryLookup = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in libraryTitlesBySystem ?? new Dictionary<string, IReadOnlyList<string>>())
                libraryLookup[pair.Key] = pair.Value ?? Array.Empty<string>();
            var extensionLookup = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
            if (allowedExtensionsBySystem != null)
                foreach (var pair in allowedExtensionsBySystem) extensionLookup[pair.Key] = pair.Value ?? Array.Empty<string>();

            foreach (string system in systemList)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var result = CheckSystem(system, libraryLookup, extensionLookup, cancellationToken);
                results.Add(result);
                cancellationToken.ThrowIfCancellationRequested();
            }
            return results;
        }, cancellationToken);
    }

    private SystemTitleCheckResult CheckSystem(string system,
        Dictionary<string, IReadOnlyList<string>> libraryLookup,
        Dictionary<string, string[]> extensionLookup, CancellationToken cancellationToken)
    {
        string folder = GetFolder(system);
        libraryLookup.TryGetValue(system, out var libraryTitles);
        var currentLibrary = new HashSet<string>(
            (libraryTitles ?? Array.Empty<string>()).Where(title => !string.IsNullOrWhiteSpace(title)).Select(title => title.Trim()),
            StringComparer.OrdinalIgnoreCase);

        var result = new SystemTitleCheckResult
        {
            SystemName = system,
            FolderPath = folder,
            HasFolder = folder.Length > 0,
            LibraryTitleCount = currentLibrary.Count
        };

        var currentFolder = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (folder.Length > 0)
        {
            if (!Directory.Exists(folder))
            {
                result.Errors.Add($"Folder not found: {folder}");
            }
            else
            {
                result.FolderExists = true;
                extensionLookup.TryGetValue(system, out var allowedExtensions);
                if (allowedExtensions == null || allowedExtensions.Length == 0)
                    allowedExtensions = DefaultExtensionsForSystem(system);
                var allowed = new HashSet<string>(allowedExtensions, StringComparer.OrdinalIgnoreCase);
                try
                {
                    var options = new EnumerationOptions
                    {
                        RecurseSubdirectories = true,
                        IgnoreInaccessible = true,
                        AttributesToSkip = FileAttributes.ReparsePoint
                    };
                    foreach (string file in Directory.EnumerateFiles(folder, "*", options))
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        if (!allowed.Contains(Path.GetExtension(file))) continue;
                        string title = Path.GetFileNameWithoutExtension(file).Trim();
                        if (title.Length > 0) currentFolder.Add(title);
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DirectoryNotFoundException)
                {
                    result.Errors.Add($"Folder could not be fully read: {ex.Message}");
                }
            }
        }
        result.FolderTitleCount = currentFolder.Count;

        _state.Snapshots.TryGetValue(system, out var previous);
        if (previous == null)
        {
            result.IsFirstCheck = true;
        }
        else
        {
            var previousLibrary = new HashSet<string>(previous.LibraryTitles ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
            foreach (string title in currentLibrary.Except(previousLibrary).OrderBy(value => value, StringComparer.OrdinalIgnoreCase))
                result.NewLibraryTitles.Add(title);

            bool sameFolder = string.Equals(previous.FolderPath ?? string.Empty, folder, StringComparison.OrdinalIgnoreCase);
            if (sameFolder && folder.Length > 0)
            {
                var previousFolder = new HashSet<string>(previous.FolderTitles ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
                foreach (string title in currentFolder.Except(previousFolder).OrderBy(value => value, StringComparer.OrdinalIgnoreCase))
                    result.NewFolderTitles.Add(title);
            }
        }

        _state.Snapshots[system] = new Snapshot
        {
            FolderPath = folder,
            FolderTitles = currentFolder.OrderBy(value => value, StringComparer.OrdinalIgnoreCase).ToList(),
            LibraryTitles = currentLibrary.OrderBy(value => value, StringComparer.OrdinalIgnoreCase).ToList()
        };
        SaveState();
        return result;
    }

    /// <summary>Default file extensions to count as titles for a system, based on the known emulator catalog.</summary>
    public static string[] DefaultExtensionsForSystem(string? system)
    {
        if (string.IsNullOrWhiteSpace(system)) return FallbackExtensions.ToArray();
        var extensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in EmulatorCatalog.Entries)
        {
            if (!entry.Platforms.Any(platform => string.Equals(platform, system.Trim(), StringComparison.OrdinalIgnoreCase))) continue;
            foreach (string extension in entry.Extensions) extensions.Add(extension);
        }
        if (extensions.Count == 0) return FallbackExtensions.ToArray();
        // Folder scanning should also catch common container formats for these systems.
        foreach (string extension in FallbackExtensions) extensions.Add(extension);
        return extensions.OrderBy(value => value, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private void LoadState()
    {
        if (!File.Exists(_storeFilePath)) return;
        try
        {
            string json = File.ReadAllText(_storeFilePath);
            var loaded = JsonConvert.DeserializeObject<TrackingState>(json);
            if (loaded == null) return;
            _state = new TrackingState
            {
                Folders = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
                Snapshots = new Dictionary<string, Snapshot>(StringComparer.OrdinalIgnoreCase)
            };
            foreach (var pair in loaded.Folders ?? new Dictionary<string, string>())
                _state.Folders[pair.Key] = pair.Value;
            foreach (var pair in loaded.Snapshots ?? new Dictionary<string, Snapshot>())
                _state.Snapshots[pair.Key] = pair.Value ?? new Snapshot();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // A damaged tracking file must not stop the app. Start from an empty baseline.
            _state = new TrackingState();
        }
    }

    private void SaveState()
    {
        string? directory = Path.GetDirectoryName(_storeFilePath);
        if (!string.IsNullOrWhiteSpace(directory)) Directory.CreateDirectory(directory);
        string json = JsonConvert.SerializeObject(_state, Formatting.Indented);
        string tempPath = _storeFilePath + ".tmp";
        File.WriteAllText(tempPath, json);
        File.Move(tempPath, _storeFilePath, overwrite: true);
    }

    private sealed class TrackingState
    {
        public Dictionary<string, string> Folders { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, Snapshot> Snapshots { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }

    private sealed class Snapshot
    {
        public string FolderPath { get; set; } = string.Empty;
        public List<string> FolderTitles { get; set; } = new();
        public List<string> LibraryTitles { get; set; } = new();
    }
}
