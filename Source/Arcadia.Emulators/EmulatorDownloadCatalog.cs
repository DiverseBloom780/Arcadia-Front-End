using System;
using System.Collections.Generic;
using System.Linq;

namespace Arcadia.Emulators;

/// <summary>Release hosts Arcadia can read public release metadata from.</summary>
public enum EmulatorReleaseHost
{
    GitHub,
    GitLab
}

/// <summary>A public repository that publishes emulator release assets.</summary>
public sealed class EmulatorReleaseSource
{
    public EmulatorReleaseHost Host { get; init; }
    /// <summary>GitHub "owner/repo" or GitLab "group/project".</summary>
    public string Project { get; init; } = string.Empty;
    public bool IsMirror { get; init; }
    public string WebUrl => Host == EmulatorReleaseHost.GitHub
        ? $"https://github.com/{Project}"
        : $"https://gitlab.com/{Project}";
}

/// <summary>
/// Metadata for an emulator that Arcadia can download as a portable Windows x64 zip.
/// Arcadia never installs silently: a download only starts when the user clicks a button.
/// Users supply their own firmware and game dumps.
/// </summary>
public sealed class EmulatorDownloadEntry
{
    private static readonly string[] SharedExcludedAssetTokens =
    {
        "pdb", "debug", "dbg", "symbols", "arm64", "aarch64", "armhf", "linux", "macos",
        "darwin", "osx", "appimage", "installer", ".exe", ".7z", ".tar", ".gz", ".dmg", ".msi"
    };

    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Summary { get; init; } = string.Empty;
    public string[] Platforms { get; init; } = Array.Empty<string>();
    /// <summary>Platforms with partial or experimental support that still count in library hints.</summary>
    public string[] SecondaryPlatforms { get; init; } = Array.Empty<string>();
    public string CrossPlatformNote { get; init; } = string.Empty;
    public string[] Extensions { get; init; } = Array.Empty<string>();
    public string License { get; init; } = string.Empty;
    public string FirmwareNote { get; init; } = string.Empty;
    public string InstallFolderName { get; init; } = string.Empty;
    public string[] ExecutableNames { get; init; } = Array.Empty<string>();
    public string ExecutableHint { get; init; } = string.Empty;
    public string[] RequiredAssetTokens { get; init; } = Array.Empty<string>();
    public string[] ExcludedAssetTokens { get; init; } = Array.Empty<string>();
    public EmulatorReleaseSource[] Sources { get; init; } = Array.Empty<EmulatorReleaseSource>();
    public int RecommendationPriority { get; init; } = 10;

    public string SourceLabel => string.Join(" + ", Sources.Select(source =>
        $"{source.Host} {source.Project}{(source.IsMirror ? " (mirror)" : string.Empty)}"));

    public bool SupportsPlatform(string platform) =>
        Platforms.Any(value => string.Equals(value, platform, StringComparison.OrdinalIgnoreCase));

    public bool SupportsSecondaryPlatform(string platform) =>
        SecondaryPlatforms.Any(value => string.Equals(value, platform, StringComparison.OrdinalIgnoreCase));

    /// <summary>Checks whether an asset file name is a Windows x64 zip for this emulator.</summary>
    public bool MatchesWindowsAsset(string? assetName)
    {
        if (string.IsNullOrWhiteSpace(assetName)) return false;
        string name = assetName.Trim().ToLowerInvariant();
        if (!name.EndsWith(".zip", StringComparison.Ordinal)) return false;
        foreach (string token in RequiredAssetTokens)
            if (!name.Contains(token.ToLowerInvariant(), StringComparison.Ordinal)) return false;
        foreach (string token in ExcludedAssetTokens.Concat(SharedExcludedAssetTokens))
            if (name.Contains(token.ToLowerInvariant(), StringComparison.Ordinal)) return false;
        return true;
    }
}

/// <summary>Catalog of emulators with verified public GitHub or GitLab release assets.</summary>
public static class EmulatorDownloadCatalog
{
    public static IReadOnlyList<EmulatorDownloadEntry> Entries { get; } = new[]
    {
        new EmulatorDownloadEntry
        {
            Id = "sharpemu",
            Name = "SharpEmu",
            Summary = "PlayStation 5 emulator with Windows x64 builds. The project also lists experimental PlayStation 4 backward-compatibility work.",
            Platforms = new[] { "PlayStation 5" },
            SecondaryPlatforms = new[] { "PlayStation 4" },
            CrossPlatformNote = "SharpEmu also lists experimental PlayStation 4 backward-compatibility support.",
            Extensions = new[] { ".pkg" },
            License = "GPL-2.0",
            FirmwareNote = "Bring your own PS5 firmware files and game dumps.",
            InstallFolderName = "SharpEmu",
            ExecutableNames = new[] { "SharpEmu.exe", "sharpemu.exe" },
            ExecutableHint = "sharpemu",
            RequiredAssetTokens = new[] { "win", "x64" },
            Sources = new[]
            {
                new EmulatorReleaseSource { Host = EmulatorReleaseHost.GitHub, Project = "sharpemu/sharpemu" },
                new EmulatorReleaseSource { Host = EmulatorReleaseHost.GitLab, Project = "sharpemu-dev/sharpemu", IsMirror = true }
            },
            RecommendationPriority = 1
        },
        new EmulatorDownloadEntry
        {
            Id = "kytyps5",
            Name = "KytyPS5",
            Summary = "PlayStation 5 emulator with Windows x64 builds. It needs a Vulkan-capable graphics driver.",
            Platforms = new[] { "PlayStation 5" },
            Extensions = new[] { ".pkg" },
            License = "GPL-2.0",
            FirmwareNote = "Bring your own PS5 firmware files and game dumps.",
            InstallFolderName = "KytyPS5",
            ExecutableNames = new[] { "KytyPS5.exe", "Kyty.exe", "kyty.exe", "kytyps5.exe" },
            ExecutableHint = "kyty",
            RequiredAssetTokens = new[] { "windows", "x64" },
            Sources = new[]
            {
                new EmulatorReleaseSource { Host = EmulatorReleaseHost.GitHub, Project = "KytyPS5/KytyPS5" }
            },
            RecommendationPriority = 2
        },
        new EmulatorDownloadEntry
        {
            Id = "shadps4",
            Name = "shadPS4",
            Summary = "PlayStation 4 emulator with Windows x64 release builds.",
            Platforms = new[] { "PlayStation 4" },
            Extensions = new[] { ".pkg" },
            License = "GPL-2.0",
            FirmwareNote = "Bring your own PS4 firmware and game dumps.",
            InstallFolderName = "shadPS4",
            ExecutableNames = new[] { "shadPS4.exe", "shadps4.exe", "shadps4-sdl.exe" },
            ExecutableHint = "shad",
            RequiredAssetTokens = new[] { "win" },
            Sources = new[]
            {
                new EmulatorReleaseSource { Host = EmulatorReleaseHost.GitHub, Project = "shadps4-emu/shadPS4" }
            },
            RecommendationPriority = 1
        },
        new EmulatorDownloadEntry
        {
            Id = "ppsspp",
            Name = "PPSSPP",
            Summary = "PlayStation Portable emulator with Windows x64 builds.",
            Platforms = new[] { "PlayStation Portable" },
            Extensions = new[] { ".iso", ".cso", ".chd" },
            License = "GPL-2.0",
            FirmwareNote = "Bring your own PSP game discs or dumps.",
            InstallFolderName = "PPSSPP",
            ExecutableNames = new[] { "PPSSPPWindows64.exe", "PPSSPPWindows.exe" },
            ExecutableHint = "ppsspp",
            RequiredAssetTokens = new[] { "windows-x64" },
            Sources = new[]
            {
                new EmulatorReleaseSource { Host = EmulatorReleaseHost.GitHub, Project = "hrydgard/ppsspp" }
            },
            RecommendationPriority = 1
        },
        new EmulatorDownloadEntry
        {
            Id = "xemu",
            Name = "xemu",
            Summary = "Original Xbox emulator with Windows x86_64 builds.",
            Platforms = new[] { "Original Xbox" },
            Extensions = new[] { ".iso", ".xbe", ".xiso" },
            License = "GPL-2.0",
            FirmwareNote = "Bring your own Xbox MCPX boot ROM, flash ROM and hard-disk image.",
            InstallFolderName = "xemu",
            ExecutableNames = new[] { "xemu.exe" },
            ExecutableHint = "xemu",
            RequiredAssetTokens = new[] { "windows-x86_64" },
            Sources = new[]
            {
                new EmulatorReleaseSource { Host = EmulatorReleaseHost.GitHub, Project = "xemu-project/xemu" }
            },
            RecommendationPriority = 1
        },
        new EmulatorDownloadEntry
        {
            Id = "melonds",
            Name = "melonDS",
            Summary = "Nintendo DS emulator with Windows x86_64 builds.",
            Platforms = new[] { "Nintendo DS" },
            Extensions = new[] { ".nds" },
            License = "GPL-3.0",
            FirmwareNote = "Bring your own Nintendo DS BIOS and firmware files if a game asks for them.",
            InstallFolderName = "melonDS",
            ExecutableNames = new[] { "melonDS.exe" },
            ExecutableHint = "melonds",
            RequiredAssetTokens = new[] { "windows-x86_64" },
            Sources = new[]
            {
                new EmulatorReleaseSource { Host = EmulatorReleaseHost.GitHub, Project = "melonDS-emu/melonDS" }
            },
            RecommendationPriority = 1
        }
    };

    public static EmulatorDownloadEntry? Find(string? id) => Entries.FirstOrDefault(entry =>
        !string.IsNullOrWhiteSpace(id) && string.Equals(entry.Id, id, StringComparison.OrdinalIgnoreCase));

    public static IReadOnlyList<EmulatorDownloadEntry> ForPlatform(string? platform) => Entries
        .Where(entry => !string.IsNullOrWhiteSpace(platform) && entry.SupportsPlatform(platform))
        .ToArray();
}
