using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Arcadia.Core.Models;

namespace Arcadia.Core.Services;

/// <summary>
/// Conservative, local metadata for emulators Arcadia already knows how to detect.
/// It never downloads software or changes an external emulator configuration.
/// </summary>
public sealed class EmulatorCatalogEntry
{
    public string Name { get; init; } = string.Empty;
    public string[] InstallFolders { get; init; } = Array.Empty<string>();
    public string[] ExecutableNames { get; init; } = Array.Empty<string>();
    public string[] ConfigCandidates { get; init; } = Array.Empty<string>();
    public string[] Platforms { get; init; } = Array.Empty<string>();
    public string[] Extensions { get; init; } = Array.Empty<string>();
    public string LaunchTemplate { get; init; } = "{rom}";
    public string[] SafeLegacyTemplates { get; init; } = Array.Empty<string>();
}

public static class EmulatorCatalog
{
    public static IReadOnlyList<EmulatorCatalogEntry> Entries { get; } = new[]
    {
        new EmulatorCatalogEntry
        {
            Name = "RetroArch",
            InstallFolders = new[] { "RetroArch", "RetroArch-Win64" },
            ExecutableNames = new[] { "retroarch.exe" },
            ConfigCandidates = new[] { "retroarch.cfg" },
            Platforms = new[] { "Arcade", "Atari 2600", "Game Boy", "Game Boy Advance", "Nintendo 64", "NES", "SNES", "PlayStation" },
            Extensions = new[] { ".rom", ".bin", ".cue", ".iso", ".gba", ".gbc", ".nes", ".smc", ".sfc", ".z64", ".n64" }
        },
        new EmulatorCatalogEntry
        {
            Name = "Dolphin",
            InstallFolders = new[] { "Dolphin", "Dolphin-x64" },
            ExecutableNames = new[] { "Dolphin.exe" },
            ConfigCandidates = new[] { "%APPDATA%\\Dolphin Emulator\\Config\\Dolphin.ini", "%USERPROFILE%\\Documents\\Dolphin Emulator\\Config\\Dolphin.ini" },
            Platforms = new[] { "GameCube", "Wii" },
            Extensions = new[] { ".iso", ".gcm", ".gcz", ".rvz", ".wbfs" }
        },
        new EmulatorCatalogEntry
        {
            Name = "PCSX2",
            InstallFolders = new[] { "PCSX2" },
            ExecutableNames = new[] { "pcsx2-qt.exe", "pcsx2.exe" },
            ConfigCandidates = new[] { "%USERPROFILE%\\Documents\\PCSX2\\inis\\PCSX2.ini", "%APPDATA%\\PCSX2\\inis\\PCSX2.ini" },
            Platforms = new[] { "PlayStation 2" },
            Extensions = new[] { ".iso", ".bin", ".chd" }
        },
        new EmulatorCatalogEntry
        {
            Name = "RPCS3",
            InstallFolders = new[] { "RPCS3", "rpcs3" },
            ExecutableNames = new[] { "rpcs3.exe" },
            ConfigCandidates = new[] { "%APPDATA%\\rpcs3\\config.yml" },
            Platforms = new[] { "PlayStation 3" },
            Extensions = new[] { ".iso", ".pkg" }
        },
        new EmulatorCatalogEntry
        {
            Name = "DuckStation",
            InstallFolders = new[] { "DuckStation", "duckstation" },
            ExecutableNames = new[] { "duckstation-qt-x64-ReleaseLTCG.exe", "duckstation-qt-x64-Release.exe" },
            ConfigCandidates = new[] { "%USERPROFILE%\\Documents\\DuckStation\\settings.ini", "%APPDATA%\\DuckStation\\settings.ini" },
            Platforms = new[] { "PlayStation" },
            Extensions = new[] { ".cue", ".chd", ".iso", ".bin" }
        },
        new EmulatorCatalogEntry
        {
            Name = "xemu",
            InstallFolders = new[] { "xemu", "xemu-win64" },
            ExecutableNames = new[] { "xemu.exe" },
            ConfigCandidates = new[] { "%APPDATA%\\xemu\\xemu.toml" },
            Platforms = new[] { "Original Xbox" },
            Extensions = new[] { ".iso", ".xbe", ".xiso" },
            LaunchTemplate = "-dvd_path \"{rom}\"",
            SafeLegacyTemplates = new[] { "{rom}" }
        },
        new EmulatorCatalogEntry
        {
            Name = "PPSSPP",
            InstallFolders = new[] { "PPSSPP", "PPSSPPGold" },
            ExecutableNames = new[] { "PPSSPPWindows64.exe", "PPSSPPWindows.exe" },
            ConfigCandidates = new[] { "%USERPROFILE%\\Documents\\PPSSPP\\PSP\\SYSTEM\\ppsspp.ini", "%APPDATA%\\PPSSPP\\PSP\\SYSTEM\\ppsspp.ini" },
            Platforms = new[] { "PlayStation Portable" },
            Extensions = new[] { ".iso", ".cso", ".chd" }
        },
        new EmulatorCatalogEntry
        {
            Name = "Ryujinx",
            InstallFolders = new[] { "Ryujinx", "Ryujinx-win-x64" },
            ExecutableNames = new[] { "Ryujinx.exe" },
            ConfigCandidates = new[] { "%APPDATA%\\Ryujinx\\Config.json" },
            Platforms = new[] { "Nintendo Switch" },
            Extensions = new[] { ".nsp", ".xci", ".nro" }
        },
        new EmulatorCatalogEntry
        {
            Name = "Xenia",
            InstallFolders = new[] { "Xenia", "Xenia Canary" },
            ExecutableNames = new[] { "xenia.exe", "xenia_canary.exe" },
            ConfigCandidates = new[] { "%USERPROFILE%\\Documents\\Xenia\\xenia.config.toml" },
            Platforms = new[] { "Xbox 360" },
            Extensions = new[] { ".iso", ".xex", ".zar" }
        },
        new EmulatorCatalogEntry
        {
            Name = "melonDS",
            InstallFolders = new[] { "melonDS", "melonDS-0.9.5" },
            ExecutableNames = new[] { "melonDS.exe" },
            ConfigCandidates = new[] { "%APPDATA%\\melonDS\\melonDS.ini" },
            Platforms = new[] { "Nintendo DS" },
            Extensions = new[] { ".nds" }
        },
        new EmulatorCatalogEntry
        {
            Name = "MAME",
            InstallFolders = new[] { "MAME", "mame" },
            ExecutableNames = new[] { "mame.exe" },
            ConfigCandidates = new[] { "mame.ini" },
            Platforms = new[] { "Arcade" },
            Extensions = new[] { ".zip", ".7z", ".chd" }
        },
        new EmulatorCatalogEntry
        {
            Name = "shadPS4",
            InstallFolders = new[] { "shadPS4", "shadps4" },
            ExecutableNames = new[] { "shadPS4.exe", "shadps4.exe", "shadps4-sdl.exe" },
            ConfigCandidates = new[] { "%APPDATA%\\shadPS4\\config.toml" },
            Platforms = new[] { "PlayStation 4" },
            Extensions = new[] { ".pkg" }
        },
        new EmulatorCatalogEntry
        {
            Name = "SharpEmu",
            InstallFolders = new[] { "SharpEmu", "sharpemu" },
            ExecutableNames = new[] { "SharpEmu.exe", "sharpemu.exe" },
            ConfigCandidates = Array.Empty<string>(),
            Platforms = new[] { "PlayStation 5", "PlayStation 4" },
            Extensions = new[] { ".pkg" }
        },
        new EmulatorCatalogEntry
        {
            Name = "KytyPS5",
            InstallFolders = new[] { "KytyPS5", "kytyps5" },
            ExecutableNames = new[] { "KytyPS5.exe", "Kyty.exe", "kyty.exe" },
            ConfigCandidates = Array.Empty<string>(),
            Platforms = new[] { "PlayStation 5" },
            Extensions = new[] { ".pkg" }
        }
    };

    public static EmulatorCatalogEntry? Match(Emulator emulator)
    {
        string executableName = SafeFileName(emulator.ExecutablePath);
        var byExecutable = Entries.FirstOrDefault(entry =>
            entry.ExecutableNames.Any(name => string.Equals(name, executableName, StringComparison.OrdinalIgnoreCase)));
        if (byExecutable != null) return byExecutable;

        string name = (emulator.Name ?? string.Empty).Trim();
        if (name.Length == 0) return null;
        return Entries
            .OrderByDescending(entry => entry.Name.Length)
            .FirstOrDefault(entry => name.Contains(entry.Name, StringComparison.OrdinalIgnoreCase) ||
                                     entry.Name.Contains(name, StringComparison.OrdinalIgnoreCase));
    }

    public static IReadOnlyList<Emulator> DetectInstalled()
    {
        var detected = new List<Emulator>();
        foreach (var entry in Entries)
        {
            string? executable = FindExecutable(entry);
            if (string.IsNullOrWhiteSpace(executable)) continue;
            string? config = FindConfigFile(entry, executable);
            var emulator = new Emulator
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = entry.Name,
                ExecutablePath = executable,
                WorkingDirectory = Path.GetDirectoryName(executable) ?? string.Empty,
                SupportedPlatforms = entry.Platforms.ToList(),
                SupportedExtensions = entry.Extensions.ToList(),
                CommandLineTemplate = entry.LaunchTemplate
            };
            if (!string.IsNullOrWhiteSpace(config))
            {
                emulator.Profiles.Add(new EmulatorProfile
                {
                    Id = "detected",
                    Name = "Detected configuration",
                    ConfigFilePath = config
                });
                emulator.ActiveProfileId = "detected";
            }
            detected.Add(emulator);
        }
        return detected;
    }

    public static string? FindExecutable(EmulatorCatalogEntry entry)
    {
        foreach (string root in InstallRoots())
        {
            foreach (string folder in entry.InstallFolders)
            {
                foreach (string executable in entry.ExecutableNames)
                {
                    string path = Path.Combine(root, folder, executable);
                    if (File.Exists(path)) return Path.GetFullPath(path);
                }
            }
        }
        return null;
    }

    public static string? FindConfigFile(EmulatorCatalogEntry entry, string? executablePath)
    {
        foreach (string candidate in entry.ConfigCandidates)
        {
            string expanded = Environment.ExpandEnvironmentVariables(candidate);
            if (Path.IsPathRooted(expanded))
            {
                if (File.Exists(expanded)) return Path.GetFullPath(expanded);
                continue;
            }

            string directory = string.IsNullOrWhiteSpace(executablePath)
                ? string.Empty
                : Path.GetDirectoryName(Path.GetFullPath(executablePath)) ?? string.Empty;
            if (directory.Length == 0) continue;
            string relative = Path.Combine(directory, expanded);
            if (File.Exists(relative)) return Path.GetFullPath(relative);
        }
        return null;
    }

    public static string? FindConfigFile(Emulator emulator)
    {
        var entry = Match(emulator);
        if (entry == null) return null;
        return FindConfigFile(entry, emulator.ExecutablePath);
    }

    private static IEnumerable<string> InstallRoots()
    {
        return new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
        }
        .Where(path => !string.IsNullOrWhiteSpace(path))
        .Distinct(StringComparer.OrdinalIgnoreCase);
    }

    private static string SafeFileName(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return string.Empty;
        try { return Path.GetFileName(Environment.ExpandEnvironmentVariables(path.Trim())); }
        catch { return string.Empty; }
    }
}
