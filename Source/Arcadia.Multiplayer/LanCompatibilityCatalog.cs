using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Arcadia.Core.Models;
using Arcadia.Core.Services;

namespace Arcadia.Multiplayer;

[Flags]
public enum LanIntegrationMode
{
    None = 0,
    EmulatorNativeNetplay = 1,
    PhysicalConsoleSystemLink = 2,
    NativeLanGaming = 4,
    LocalWireless = 8,
    LanTunneling = 16,
    ExternalRelay = 32
}

[Flags]
public enum LanOperationSupport
{
    None = 0,
    Launch = 1,
    ConfigurationInspection = 2,
    ProgrammaticHost = 4,
    ProgrammaticJoin = 8,
    LobbyDiscovery = 16
}

public sealed record LanProviderDefinition(
    string Id,
    string DisplayName,
    IReadOnlyList<string> Platforms,
    MultiplayerCapability Capabilities,
    IReadOnlyList<string> ExecutableNames,
    string Notes,
    LanIntegrationMode Modes = LanIntegrationMode.None,
    LanOperationSupport Operations = LanOperationSupport.None,
    string? DocumentationUri = null)
{
    public string ModeText => Modes switch
    {
        LanIntegrationMode.None => "Unspecified",
        _ => string.Join(", ", Enum.GetValues<LanIntegrationMode>()
            .Where(mode => mode != LanIntegrationMode.None && Modes.HasFlag(mode))
            .Select(mode => mode switch
            {
                LanIntegrationMode.EmulatorNativeNetplay => "Emulator-native netplay",
                LanIntegrationMode.PhysicalConsoleSystemLink => "Physical-console System Link",
                LanIntegrationMode.NativeLanGaming => "Native LAN gaming",
                LanIntegrationMode.LocalWireless => "Local wireless",
                LanIntegrationMode.LanTunneling => "LAN tunneling",
                LanIntegrationMode.ExternalRelay => "External relay",
                _ => mode.ToString()
            }))
    };

    public string OperationText => Operations == LanOperationSupport.None
        ? "No documented Arcadia operation"
        : string.Join(", ", Enum.GetValues<LanOperationSupport>()
            .Where(operation => operation != LanOperationSupport.None && Operations.HasFlag(operation))
            .Select(operation => operation switch
            {
                LanOperationSupport.Launch => "Documented emulator launch",
                LanOperationSupport.ConfigurationInspection => "Read-only configuration inspection",
                LanOperationSupport.ProgrammaticHost => "Programmatic host",
                LanOperationSupport.ProgrammaticJoin => "Programmatic join",
                LanOperationSupport.LobbyDiscovery => "Lobby discovery",
                _ => operation.ToString()
            }));
}

public sealed record LanProviderDetection(
    LanProviderDefinition Definition,
    string? EmulatorId,
    string? EmulatorName,
    string? ExecutablePath,
    bool IsInstalled,
    string Summary)
{
    public bool CanHost => Definition.Operations.HasFlag(LanOperationSupport.ProgrammaticHost);
    public bool CanJoin => Definition.Operations.HasFlag(LanOperationSupport.ProgrammaticJoin);
    public bool CanLaunch => Definition.Operations.HasFlag(LanOperationSupport.Launch);
    public bool CanInspectConfiguration => Definition.Operations.HasFlag(LanOperationSupport.ConfigurationInspection);
}

/// <summary>Describes candidate LAN technologies. A catalog entry is not an installed adapter.</summary>
public static class LanCompatibilityCatalog
{
    public static IReadOnlyList<LanProviderDefinition> Providers { get; } = new[]
    {
        new LanProviderDefinition("xemu-system-link", "xemu Original Xbox networking", new[] { "Original Xbox" },
            MultiplayerCapability.CompatibilityCheck, new[] { "xemu.exe" },
            "Readiness only. Arcadia does not configure adapters or create tunnels.",
            LanIntegrationMode.EmulatorNativeNetplay | LanIntegrationMode.PhysicalConsoleSystemLink,
            LanOperationSupport.Launch | LanOperationSupport.ConfigurationInspection,
            "https://xemu.app/docs/cli"),
        new LanProviderDefinition("pcsx2-lan", "PCSX2 LAN", new[] { "PlayStation 2" },
            MultiplayerCapability.CompatibilityCheck, new[] { "pcsx2-qt.exe", "pcsx2.exe" },
            "Catalog entry only. No Arcadia session adapter is installed.",
            LanIntegrationMode.NativeLanGaming,
            LanOperationSupport.Launch,
            "https://pcsx2.net/docs/advanced/cli"),
        new LanProviderDefinition("ppsspp-adhoc", "PPSSPP ad hoc", new[] { "PlayStation Portable" },
            MultiplayerCapability.CompatibilityCheck, new[] { "PPSSPPWindows64.exe", "PPSSPPWindows.exe" },
            "Catalog entry only. No Arcadia session adapter is installed.",
            LanIntegrationMode.LocalWireless,
            LanOperationSupport.Launch,
            "https://www.ppsspp.org/docs/reference/command-line"),
        new LanProviderDefinition("ryujinx-ldn", "Ryujinx LDN", new[] { "Nintendo Switch" },
            MultiplayerCapability.CompatibilityCheck, new[] { "Ryujinx.exe" },
            "Catalog entry only. Ryujinx LDN requires its own server and has no Arcadia adapter.",
            LanIntegrationMode.LocalWireless,
            LanOperationSupport.None),
        new LanProviderDefinition("dolphin-netplay", "Dolphin NetPlay", new[] { "GameCube", "Wii" },
            MultiplayerCapability.CompatibilityCheck, new[] { "Dolphin.exe" },
            "Catalog entry only. Dolphin NetPlay is configured in its desktop UI; no documented host/join automation is integrated.",
            LanIntegrationMode.EmulatorNativeNetplay,
            LanOperationSupport.None,
            "https://dolphin-emu.org/docs/guides/netplay-guide")
    };
}

/// <summary>Matches catalog entries to emulators the owner already configured. It installs nothing.</summary>
public sealed class LanProviderDetector
{
    private readonly EmulatorManagerService _emulators;

    public LanProviderDetector(EmulatorManagerService emulators) => _emulators = emulators;

    public IReadOnlyList<LanProviderDetection> Detect()
    {
        var emulators = _emulators.GetAll();
        return LanCompatibilityCatalog.Providers.Select(definition =>
        {
            var emulator = emulators.FirstOrDefault(candidate =>
                definition.ExecutableNames.Any(name =>
                    string.Equals(Path.GetFileName(candidate.ExecutablePath), name, StringComparison.OrdinalIgnoreCase)));
            bool installed = emulator != null && File.Exists(emulator.ExecutablePath);
            string summary = installed
                ? "Configured emulator found. Arcadia has no session adapter for this provider."
                : emulator == null
                    ? "No configured emulator matched this provider."
                    : "The configured emulator executable is unavailable.";
            return new LanProviderDetection(definition, emulator?.Id, emulator?.Name, emulator?.ExecutablePath, installed, summary);
        }).ToArray();
    }
}
