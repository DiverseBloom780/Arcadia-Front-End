using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Arcadia.Core.Services;

/// <summary>
/// Resolves the single writable root owned by Arcadia. Test mode requires an explicit
/// isolated root and refuses paths that overlap the normal per-user Arcadia profile.
/// </summary>
public sealed class ApplicationDataPaths
{
    private static readonly string[] OwnedDirectories =
        { "Media", "Logs", "Cache", "Emulators", "BIOS", "SmartWizard", "Themes" };
    private readonly StringComparison _pathComparison;

    private ApplicationDataPaths(string rootDirectory, bool isTestMode, string productionRoot)
    {
        RootDirectory = rootDirectory;
        IsTestMode = isTestMode;
        ProductionRootDirectory = productionRoot;
        _pathComparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
    }

    public string RootDirectory { get; }
    public string ProductionRootDirectory { get; }
    public bool IsTestMode { get; }
    public string SettingsFilePath => GetOwnedPath("settings.json");
    public string DatabaseFilePath => GetOwnedPath("games.db");
    public string MediaDirectory => GetOwnedPath("Media");
    public string LogDirectory => GetOwnedPath("Logs");
    public string CacheDirectory => GetOwnedPath("Cache");
    public string EmulatorDirectory => GetOwnedPath("Emulators");
    public string BiosDirectory => GetOwnedPath("BIOS");
    public string SmartWizardDirectory => GetOwnedPath("SmartWizard");
    public string RepairHistoryFilePath => GetOwnedPath("repair-history.json");
    public string SystemTrackingFilePath => GetOwnedPath("system-tracking.json");
    public string WheelSettingsFilePath => GetOwnedPath("wheel-config.json");
    public string PlatformSettingsFilePath => GetOwnedPath("platform-config.json");
    public string ThemeDirectory => GetOwnedPath("Themes");

    public void ApplyToSettings(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        settings.GameLibrary.DatabasePath = DatabaseFilePath;
        settings.GameLibrary.MediaCachePath = MediaDirectory;
        settings.Emulators.EmulatorConfigPath = EmulatorDirectory;
        settings.Emulators.BiosPath = BiosDirectory;
        settings.SmartWizard.KnowledgeBasePath = SmartWizardDirectory;
        settings.Advanced.LogPath = LogDirectory;
        if (!IsTestMode) return;

        settings.General.CheckForUpdatesOnStartup = false;
        settings.UpdateSettings.CheckForUpdatesOnStartup = false;
        settings.GameLibrary.AutoScanOnStartup = false;
        settings.GameLibrary.ScanSteam = false;
        settings.GameLibrary.ScanGOG = false;
        settings.GameLibrary.ScanEpicGames = false;
        settings.GameLibrary.ScanTeknoParrot = false;
        settings.Media.AutoDownloadMedia = false;
    }

    /// <summary>Parses --data-root and --test-mode and validates the root before creating it.</summary>
    public static ApplicationDataPaths Resolve(IEnumerable<string> arguments, string? roamingApplicationData = null)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        bool testMode = false;
        string? explicitRoot = null;
        var args = arguments.ToArray();
        for (int index = 0; index < args.Length; index++)
        {
            string argument = args[index];
            if (string.Equals(argument, "--test-mode", StringComparison.OrdinalIgnoreCase))
            {
                if (testMode) throw new ArgumentException("--test-mode may only be specified once.", nameof(arguments));
                testMode = true;
            }
            else if (string.Equals(argument, "--data-root", StringComparison.OrdinalIgnoreCase))
            {
                if (explicitRoot != null) throw new ArgumentException("--data-root may only be specified once.", nameof(arguments));
                if (++index >= args.Length || string.IsNullOrWhiteSpace(args[index]) || args[index].StartsWith("--", StringComparison.Ordinal))
                    throw new ArgumentException("--data-root requires a non-empty directory path.", nameof(arguments));
                explicitRoot = args[index];
            }
            else if (argument.StartsWith("--data-root=", StringComparison.OrdinalIgnoreCase))
            {
                if (explicitRoot != null) throw new ArgumentException("--data-root may only be specified once.", nameof(arguments));
                explicitRoot = argument["--data-root=".Length..];
                if (string.IsNullOrWhiteSpace(explicitRoot))
                    throw new ArgumentException("--data-root requires a non-empty directory path.", nameof(arguments));
            }
        }

        string appData = roamingApplicationData ?? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (string.IsNullOrWhiteSpace(appData))
            throw new InvalidOperationException("Windows did not provide a roaming application-data directory; Arcadia cannot establish a safe data root.");

        string productionRoot = Path.GetFullPath(Path.Combine(appData, "Arcadia"));
        if (testMode && explicitRoot == null)
            throw new InvalidOperationException("Test mode requires an explicit isolated path: pass --test-mode --data-root <directory>.");

        string requestedRoot = explicitRoot ?? productionRoot;
        if (testMode && HasTraversalSegment(requestedRoot))
            throw new InvalidOperationException("Test-mode data roots cannot contain '.' or '..' path segments.");

        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(requestedRoot));
        if (string.Equals(root, Path.GetPathRoot(root), OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            throw new InvalidOperationException("Arcadia data root must be a directory below the filesystem root.");
        if (testMode && PathsOverlap(root, productionRoot))
            throw new InvalidOperationException("Test mode cannot use a path that is the production Arcadia profile or contains/contains the production profile.");

        var result = new ApplicationDataPaths(root, testMode, productionRoot);
        result.InitializeAndValidate();
        return result;
    }

    /// <summary>Throws if an existing component of the root is a junction, symlink, or other reparse point.</summary>
    public void ValidateIsolation()
    {
        if (IsTestMode && PathsOverlap(RootDirectory, ProductionRootDirectory))
            throw new InvalidOperationException("Test-mode data root overlaps the production Arcadia profile.");
        ValidateNoReparsePoints(RootDirectory);
        foreach (string directory in OwnedDirectories)
            ValidateNoReparsePoints(Path.Combine(RootDirectory, directory));
    }

    private void InitializeAndValidate()
    {
        ValidateNoReparsePoints(RootDirectory);
        Directory.CreateDirectory(RootDirectory);
        ValidateNoReparsePoints(RootDirectory);
        foreach (string directory in OwnedDirectories)
        {
            string path = Path.Combine(RootDirectory, directory);
            Directory.CreateDirectory(path);
            ValidateNoReparsePoints(path);
        }
        ValidateIsolation();
    }

    private string GetOwnedPath(string leaf)
    {
        string path = Path.GetFullPath(Path.Combine(RootDirectory, leaf));
        string prefix = RootDirectory + Path.DirectorySeparatorChar;
        if (!path.StartsWith(prefix, _pathComparison))
            throw new InvalidOperationException("Arcadia-owned data path escaped its configured root.");
        return path;
    }

    private static bool HasTraversalSegment(string path) => path
        .Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries)
        .Any(segment => segment is "." or "..");

    private static bool PathsOverlap(string left, string right) =>
        IsSameOrChild(left, right) || IsSameOrChild(right, left);

    private static bool IsSameOrChild(string candidate, string parent)
    {
        StringComparison comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        string normalizedCandidate = Path.TrimEndingDirectorySeparator(Path.GetFullPath(candidate));
        string normalizedParent = Path.TrimEndingDirectorySeparator(Path.GetFullPath(parent));
        return normalizedCandidate.Equals(normalizedParent, comparison) ||
               normalizedCandidate.StartsWith(normalizedParent + Path.DirectorySeparatorChar, comparison);
    }

    private static void ValidateNoReparsePoints(string path)
    {
        string fullPath = Path.GetFullPath(path);
        string? current = fullPath;
        while (!string.IsNullOrEmpty(current) && !Directory.Exists(current))
            current = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(current));
        if (current == null || !Directory.Exists(current))
            throw new InvalidOperationException($"Cannot validate data-root ancestry for '{fullPath}'.");

        string? walk = current;
        while (!string.IsNullOrEmpty(walk) && Directory.Exists(walk))
        {
            CheckDirectory(walk);
            string? parent = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(walk));
            if (string.IsNullOrEmpty(parent) || parent.Equals(walk, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)) break;
            walk = parent;
        }

        // If the requested directory already exists, explicitly check it too. The later
        // post-creation validation performs the same check for a newly-created tail.
        if (Directory.Exists(fullPath))
        {
            string? tail = fullPath;
            while (!string.IsNullOrEmpty(tail) && Directory.Exists(tail))
            {
                CheckDirectory(tail);
                string? parent = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(tail));
                if (string.IsNullOrEmpty(parent) || parent.Equals(tail, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)) break;
                tail = parent;
            }
        }
    }

    private static void CheckDirectory(string directory)
    {
        var attributes = File.GetAttributes(directory);
        if ((attributes & FileAttributes.ReparsePoint) != 0)
            throw new InvalidOperationException($"Arcadia data paths cannot pass through a symbolic link, junction, or other reparse point: '{directory}'.");
    }
}
