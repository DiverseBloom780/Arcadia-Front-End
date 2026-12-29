using Arcadia.Core.Models;

namespace Arcadia.Core.Services
{
    /// <summary>Builds emulator arguments while keeping the legacy ROM-first behavior for existing games.</summary>
    public static class EmulatorLaunchArguments
    {
        public static string Build(Game game) => Build(game.RomPath, game.CommandLineArgs);

        public static string Build(string romPath, string? template)
        {
            template ??= string.Empty;
            bool hasRomPlaceholder = template.Contains("{rom}", System.StringComparison.OrdinalIgnoreCase) ||
                template.Contains("%ROM%", System.StringComparison.OrdinalIgnoreCase) ||
                template.Contains("{game}", System.StringComparison.OrdinalIgnoreCase);
            if (!hasRomPlaceholder) return $"\"{romPath}\" {template}".Trim();

            string quotedRom = $"\"{romPath}\"";
            return template.Replace("{rom}", quotedRom, System.StringComparison.OrdinalIgnoreCase)
                .Replace("%ROM%", quotedRom, System.StringComparison.OrdinalIgnoreCase)
                .Replace("{game}", quotedRom, System.StringComparison.OrdinalIgnoreCase);
        }
    }
}
