using System.Collections.Generic;
using System.Diagnostics;
using Arcadia.Core.Models;
using Arcadia.Core.Services;

namespace Arcadia.Multiplayer;

/// <summary>
/// Readiness and compatibility checklist for a user-configured xemu executable.
/// This provider does not configure adapters, create tunnels, or start multiplayer sessions.
/// </summary>
public sealed class XemuNetworkProvider : IMultiplayerProvider
{
    private const string EvidenceUri = "https://xemu.app/docs/networking/";
    private readonly EmulatorManagerService _emulators;

    public XemuNetworkProvider(EmulatorManagerService emulators) => _emulators = emulators;

    public ProviderDescriptor Descriptor { get; } = new(
        "xemu-system-link",
        "xemu Original Xbox networking",
        "Detected from configured executable",
        new[] { "Original Xbox" },
        MultiplayerCapability.CompatibilityCheck,
        "Third-party emulator; user-installed");

    public async Task<ProviderStatus> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var emulator = await Task.Run(FindConfiguredXemu, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        if (emulator == null)
            return new ProviderStatus(Descriptor.Id, ProviderAvailability.NeedsConfiguration,
                ProviderConnectionState.Disconnected,
                "No xemu executable is configured in Arcadia.",
                "Add xemu in Emulator Manager to enable local readiness checks. Arcadia will not install it or change network settings.",
                DateTimeOffset.UtcNow);

        if (!File.Exists(emulator.ExecutablePath))
            return new ProviderStatus(Descriptor.Id, ProviderAvailability.NeedsConfiguration,
                ProviderConnectionState.Disconnected,
                "The configured xemu executable is unavailable.",
                "Reconnect its storage device or select the current xemu executable in Emulator Manager.",
                DateTimeOffset.UtcNow);

        if (!string.IsNullOrWhiteSpace(emulator.WorkingDirectory) && !Directory.Exists(emulator.WorkingDirectory))
            return new ProviderStatus(Descriptor.Id, ProviderAvailability.NeedsConfiguration,
                ProviderConnectionState.Disconnected,
                "The configured xemu working directory is unavailable.",
                "Select an existing xemu working directory in Emulator Manager.",
                DateTimeOffset.UtcNow);

        var missingRequirements = (emulator.BiosRequirements ?? new List<BiosRequirement>())
            .Where(requirement => !requirement.IsOptional)
            .Select(requirement => !string.IsNullOrWhiteSpace(requirement.ExpectedPath)
                ? requirement.ExpectedPath
                : Path.Combine(emulator.WorkingDirectory ?? string.Empty, requirement.FileName ?? string.Empty))
            .Where(path => !File.Exists(path))
            .ToArray();
        if (missingRequirements.Length > 0)
            return new ProviderStatus(Descriptor.Id, ProviderAvailability.NeedsConfiguration,
                ProviderConnectionState.Disconnected,
                "Required xemu files are missing.",
                "Provide the required user-supplied files from a lawful source: " + string.Join(", ", missingRequirements),
                DateTimeOffset.UtcNow);

        string? version = GetExecutableVersion(emulator);
        string versionText = string.IsNullOrWhiteSpace(version) ? "Version information is unavailable." : $"Detected version: {version}.";
        return new ProviderStatus(Descriptor.Id, ProviderAvailability.Available,
            ProviderConnectionState.Disconnected,
            "xemu is configured; Arcadia is not connected to a multiplayer session.",
            $"{versionText} Arcadia has not inspected xemu's network mode, adapter selection, game compatibility, or peer connectivity. See {EvidenceUri}",
            DateTimeOffset.UtcNow);
    }

    public Task<CompatibilityResult> CheckCompatibilityAsync(GameCompatibilityRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        if (!IsOriginalXbox(request.Platform))
            return Task.FromResult(new CompatibilityResult(Descriptor.Id, CompatibilityLevel.Incompatible,
                "xemu networking applies to Original Xbox titles.",
                new[] { "Select an Original Xbox game or another multiplayer provider." }, EvidenceUri, DateTimeOffset.UtcNow));

        string revision = string.IsNullOrWhiteSpace(request.GameRevision)
            ? "The game's region, revision, and title updates are not recorded for this check."
            : $"The supplied game revision '{request.GameRevision}' has not been checked against a compatibility record.";
        return Task.FromResult(new CompatibilityResult(Descriptor.Id, CompatibilityLevel.Unknown,
            "Upstream documents xemu networking, but Arcadia has no per-game System Link compatibility data.",
            new[]
            {
                "Verify this exact title supports System Link and works in the installed xemu version.",
                revision,
                "Match title region/revision/updates and use a unique xemu MAC address for each endpoint.",
                "Confirm required xemu BIOS/HDD files are present and readable.",
                "For physical Xbox bridging, select a wired adapter and follow xemu's current Windows capture-driver requirements manually."
            }, EvidenceUri, DateTimeOffset.UtcNow));
    }

    private Emulator? FindConfiguredXemu() => _emulators.GetAll().FirstOrDefault(emulator =>
        string.Equals(Path.GetFileName(emulator.ExecutablePath), "xemu.exe", StringComparison.OrdinalIgnoreCase) ||
        emulator.Name.Contains("xemu", StringComparison.OrdinalIgnoreCase));

    private static string? GetExecutableVersion(Emulator emulator)
    {
        if (!string.IsNullOrWhiteSpace(emulator.Version)) return emulator.Version;
        try
        {
            var version = FileVersionInfo.GetVersionInfo(emulator.ExecutablePath);
            return !string.IsNullOrWhiteSpace(version.ProductVersion) ? version.ProductVersion : version.FileVersion;
        }
        catch (Exception) when (File.Exists(emulator.ExecutablePath))
        {
            return null;
        }
    }

    private static bool IsOriginalXbox(string platform) =>
        platform.Contains("original xbox", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(platform.Trim(), "Xbox", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(platform.Trim(), "Microsoft Xbox", StringComparison.OrdinalIgnoreCase);
}
