using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Arcadia.Core.Services;

namespace Arcadia.Media
{
    /// <summary>
    /// Maps library platform names to public libretro-thumbnails GitHub repositories and builds
    /// image URLs from a title or ROM file name. No credentials or API keys are used.
    /// </summary>
    public static class LibretroArtworkCatalog
    {
        public const string ThumbnailRoot = "https://raw.githubusercontent.com/libretro-thumbnails/";

        private const string Nes = "Nintendo - Nintendo Entertainment System";
        private const string Snes = "Nintendo - Super Nintendo Entertainment System";
        private const string N64 = "Nintendo - Nintendo 64";
        private const string GameCube = "Nintendo - GameCube";
        private const string Wii = "Nintendo - Wii";
        private const string WiiU = "Nintendo - Wii U";
        private const string GameBoy = "Nintendo - Game Boy";
        private const string GameBoyColor = "Nintendo - Game Boy Color";
        private const string GameBoyAdvance = "Nintendo - Game Boy Advance";
        private const string NintendoDs = "Nintendo - Nintendo DS";
        private const string Nintendo3Ds = "Nintendo - Nintendo 3DS";
        private const string PlayStation = "Sony - PlayStation";
        private const string PlayStation2 = "Sony - PlayStation 2";
        private const string PlayStation3 = "Sony - PlayStation 3";
        private const string PlayStation4 = "Sony - PlayStation 4";
        private const string Psp = "Sony - PlayStation Portable";
        private const string Vita = "Sony - PlayStation Vita";
        private const string Genesis = "Sega - Mega Drive - Genesis";
        private const string Saturn = "Sega - Saturn";
        private const string Dreamcast = "Sega - Dreamcast";
        private const string GameGear = "Sega - Game Gear";
        private const string MasterSystem = "Sega - Master System - Mark III";
        private const string Atari2600 = "Atari - 2600";
        private const string Atari7800 = "Atari - 7800";
        private const string NeoGeo = "SNK - Neo Geo";
        private const string PcEngine = "NEC - PC Engine - TurboGrafx 16";
        private const string Xbox = "Microsoft - Xbox";
        private const string Xbox360 = "Microsoft - Xbox 360";

        private static readonly Dictionary<string, string> Repositories = new(StringComparer.OrdinalIgnoreCase)
        {
            ["nes"] = Nes,
            ["famicom"] = Nes,
            ["nintendo entertainment system"] = Nes,
            ["nintendo nes"] = Nes,
            ["snes"] = Snes,
            ["super nintendo"] = Snes,
            ["super nintendo entertainment system"] = Snes,
            ["super nes"] = Snes,
            ["super famicom"] = Snes,
            ["n64"] = N64,
            ["nintendo 64"] = N64,
            ["gamecube"] = GameCube,
            ["ngc"] = GameCube,
            ["gcn"] = GameCube,
            ["wii"] = Wii,
            ["wii u"] = WiiU,
            ["gb"] = GameBoy,
            ["game boy"] = GameBoy,
            ["gbc"] = GameBoyColor,
            ["game boy color"] = GameBoyColor,
            ["gba"] = GameBoyAdvance,
            ["game boy advance"] = GameBoyAdvance,
            ["nds"] = NintendoDs,
            ["ds"] = NintendoDs,
            ["nintendo ds"] = NintendoDs,
            ["3ds"] = Nintendo3Ds,
            ["nintendo 3ds"] = Nintendo3Ds,
            ["ps1"] = PlayStation,
            ["psx"] = PlayStation,
            ["ps"] = PlayStation,
            ["playstation"] = PlayStation,
            ["playstation 1"] = PlayStation,
            ["ps2"] = PlayStation2,
            ["playstation 2"] = PlayStation2,
            ["ps3"] = PlayStation3,
            ["playstation 3"] = PlayStation3,
            ["ps4"] = PlayStation4,
            ["playstation 4"] = PlayStation4,
            ["psp"] = Psp,
            ["playstation portable"] = Psp,
            ["ps vita"] = Vita,
            ["psvita"] = Vita,
            ["playstation vita"] = Vita,
            ["genesis"] = Genesis,
            ["mega drive"] = Genesis,
            ["megadrive"] = Genesis,
            ["sega genesis"] = Genesis,
            ["sega mega drive"] = Genesis,
            ["saturn"] = Saturn,
            ["sega saturn"] = Saturn,
            ["dreamcast"] = Dreamcast,
            ["sega dreamcast"] = Dreamcast,
            ["game gear"] = GameGear,
            ["sega game gear"] = GameGear,
            ["master system"] = MasterSystem,
            ["sega master system"] = MasterSystem,
            ["atari 2600"] = Atari2600,
            ["2600"] = Atari2600,
            ["atari 7800"] = Atari7800,
            ["neo geo"] = NeoGeo,
            ["neogeo"] = NeoGeo,
            ["pc engine"] = PcEngine,
            ["turbografx 16"] = PcEngine,
            ["turbografx-16"] = PcEngine,
            ["xbox"] = Xbox,
            ["original xbox"] = Xbox,
            ["xbox 360"] = Xbox360,
            ["virtual boy"] = "Nintendo - Virtual Boy",
            ["wonderswan"] = "Bandai - WonderSwan",
            ["wonderswan color"] = "Bandai - WonderSwan Color",
            ["pokemon mini"] = "Nintendo - Pokemon Mini"
        };

        private static readonly string[] BrandPrefixes = { "sony ", "nintendo ", "sega ", "microsoft ", "snk ", "nec ", "atari ", "bandai " };

        public static string? GetRepository(string? platform)
        {
            if (string.IsNullOrWhiteSpace(platform)) return null;
            string key = Normalize(platform);
            if (key.Length == 0) return null;
            if (Repositories.TryGetValue(key, out string? repository)) return repository;
            foreach (string prefix in BrandPrefixes)
            {
                if (key.Length > prefix.Length && key.StartsWith(prefix, StringComparison.Ordinal) &&
                    Repositories.TryGetValue(key[prefix.Length..].Trim(), out repository))
                    return repository;
            }
            return null;
        }

        public static string BuildUrl(string repository, string folder, string name) =>
            ThumbnailRoot + Uri.EscapeDataString(repository.Trim().Replace(' ', '_')) + "/master/" + folder + "/" + Uri.EscapeDataString(Sanitize(name) + ".png");

        /// <summary>Returns sanitized thumbnail names to try, most specific first.</summary>
        public static IReadOnlyList<string> BuildNameCandidates(string? title, string? romPath)
        {
            var raw = new List<string>();
            string stem = string.IsNullOrWhiteSpace(romPath) ? string.Empty : Path.GetFileNameWithoutExtension(romPath).Trim();
            if (stem.Length > 0 && !GameTitleResolver.IsPlayStationEboot(romPath))
            {
                raw.Add(stem);
                string? firstRegion = FirstRegionVariant(stem);
                if (firstRegion != null) raw.Add(firstRegion);
            }
            string trimmedTitle = (title ?? string.Empty).Trim();
            if (trimmedTitle.Length > 0)
            {
                raw.Add(trimmedTitle);
                if (!trimmedTitle.Contains('('))
                {
                    raw.Add(trimmedTitle + " (USA)");
                    raw.Add(trimmedTitle + " (Europe)");
                    raw.Add(trimmedTitle + " (Japan)");
                    raw.Add(trimmedTitle + " (World)");
                }
            }
            return raw.Select(Sanitize)
                .Where(name => name.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(8)
                .ToList();
        }

        public static string Sanitize(string name)
        {
            if (string.IsNullOrEmpty(name)) return string.Empty;
            var characters = name.Trim().ToCharArray();
            for (int index = 0; index < characters.Length; index++)
            {
                char value = characters[index];
                if (value is '&' or '*' or '/' or ':' or '\\' or '"' or '<' or '>' or '?' or '|' || char.IsControl(value))
                    characters[index] = '_';
            }
            return new string(characters).Trim();
        }

        private static string? FirstRegionVariant(string stem)
        {
            int open = stem.LastIndexOf('(');
            if (open <= 0 || !stem.EndsWith(")", StringComparison.Ordinal)) return null;
            string inner = stem[(open + 1)..^1];
            if (!inner.Contains(',')) return null;
            string first = inner.Split(',')[0].Trim();
            if (first.Length == 0) return null;
            string result = stem[..open].TrimEnd() + " (" + first + ")";
            return string.Equals(result, stem, StringComparison.OrdinalIgnoreCase) ? null : result;
        }

        private static string Normalize(string platform)
        {
            var builder = new System.Text.StringBuilder(platform.Length);
            bool lastWasSpace = true;
            foreach (char value in platform.Trim().ToLowerInvariant())
            {
                char character = value is '_' or '-' ? ' ' : value;
                if (char.IsWhiteSpace(character))
                {
                    if (!lastWasSpace) builder.Append(' ');
                    lastWasSpace = true;
                }
                else
                {
                    builder.Append(character);
                    lastWasSpace = false;
                }
            }
            return builder.ToString().Trim();
        }
    }
}
