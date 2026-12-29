using System;
using System.Collections.Generic;

namespace Arcadia.Core.Services;

/// <summary>Describes a built-in Arcadia connector or tool.</summary>
public sealed class PluginDescriptor
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Category { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public bool IsToggleable { get; init; }
    public bool IsEnabled { get; init; }
}

/// <summary>
/// Lists Arcadia's built-in connectors and maps their on/off state to existing library-scan
/// settings. Arcadia has no remote plugin marketplace and downloads no third-party plugins.
/// </summary>
public sealed class PluginManagerService
{
    private readonly SettingsManager _settings;

    public PluginManagerService(SettingsManager settings) =>
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));

    public IReadOnlyList<PluginDescriptor> GetPlugins()
    {
        var library = _settings.Settings.GameLibrary;
        return new[]
        {
            new PluginDescriptor
            {
                Id = "steam", Name = "Steam library", Category = "Library connector", IsToggleable = true,
                IsEnabled = library.ScanSteam,
                Description = "Reads installed Steam games from local Steam library folders during a library scan. Arcadia does not sign in to Steam."
            },
            new PluginDescriptor
            {
                Id = "epicgames", Name = "Epic Games library", Category = "Library connector", IsToggleable = true,
                IsEnabled = library.ScanEpicGames,
                Description = "Reads installed Epic Games titles from local launcher manifests during a library scan."
            },
            new PluginDescriptor
            {
                Id = "gog", Name = "GOG Galaxy library", Category = "Library connector", IsToggleable = true,
                IsEnabled = library.ScanGOG,
                Description = "Reads installed GOG games from local GOG Galaxy data during a library scan."
            },
            new PluginDescriptor
            {
                Id = "teknoparrot", Name = "TeknoParrot profiles", Category = "Library connector", IsToggleable = true,
                IsEnabled = library.ScanTeknoParrot,
                Description = "Reads TeknoParrot game profiles from the folder set in Settings and adds them to the library on the next scan."
            },
            new PluginDescriptor
            {
                Id = "discover", Name = "Discover feeds", Category = "Built-in tool",
                Description = "Shows free game offers, store sales and emulation news from public feeds in the Discover tab."
            },
            new PluginDescriptor
            {
                Id = "smartwizard", Name = "Smart Wizard", Category = "Built-in tool",
                Description = "Runs local diagnostics and guided repair for library paths, emulators, input and network readiness."
            },
            new PluginDescriptor
            {
                Id = "lanplay", Name = "LAN Play readiness", Category = "Built-in tool",
                Description = "Checks emulator and network readiness for LAN play in the LAN Play tab. It does not open ports or start tunnels."
            }
        };
    }

    /// <summary>Changes one connector flag in memory. Call <see cref="Save"/> to persist it.</summary>
    public void SetEnabled(string id, bool enabled)
    {
        var library = _settings.Settings.GameLibrary;
        switch ((id ?? string.Empty).Trim().ToLowerInvariant())
        {
            case "steam": library.ScanSteam = enabled; break;
            case "epicgames": library.ScanEpicGames = enabled; break;
            case "gog": library.ScanGOG = enabled; break;
            case "teknoparrot": library.ScanTeknoParrot = enabled; break;
            default: throw new ArgumentException($"Unknown or non-toggleable plugin id '{id}'.", nameof(id));
        }
    }

    public void Save() => _settings.SaveSettings();
}
