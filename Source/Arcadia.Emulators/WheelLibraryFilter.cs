using System;
using System.Collections.Generic;
using Arcadia.Core.Models;
using Arcadia.Core.Services;

namespace Arcadia.Emulators;

/// <summary>Applies Wheel Manager enabled flags to the library shown in the Game Wheel.</summary>
public static class WheelLibraryFilter
{
    public static List<Game> Filter(IEnumerable<Game>? games, WheelManagerService? wheel)
    {
        var result = new List<Game>();
        foreach (var game in games ?? Array.Empty<Game>())
        {
            if (game == null) continue;
            if (wheel == null)
            {
                result.Add(game);
                continue;
            }
            string system = EmulatorRecommendationService.NormalizeSystem(game.Platform);
            if (system.Length == 0 || system.Equals("Unknown", StringComparison.OrdinalIgnoreCase) ||
                system.Equals("Other", StringComparison.OrdinalIgnoreCase))
                system = EmulatorRecommendationService.InferSystemFromTitle(game.Title) ?? string.Empty;
            if (system.Length == 0 || wheel.IsEnabled(system)) result.Add(game);
        }
        return result;
    }
}
