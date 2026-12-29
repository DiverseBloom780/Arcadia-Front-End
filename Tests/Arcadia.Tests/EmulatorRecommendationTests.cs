using Arcadia.Core.Models;
using Arcadia.Emulators;

namespace Arcadia.Tests;

public sealed class EmulatorRecommendationTests
{
    private readonly EmulatorRecommendationService _service = new();

    private static Game Game(string title, string platform) => new() { Title = title, Platform = platform };

    [Fact]
    public void Ps5LibraryRecommendsSharpEmuAndListsKytyPs5AsAlternative()
    {
        var games = new[]
        {
            Game("Astro Bot", "PlayStation 5"),
            Game("Returnal", "PlayStation 5"),
            Game("Bloodborne", "PlayStation 4")
        };

        var recommendations = _service.Recommend(games);

        var ps5 = recommendations.Single(item => item.SystemName == "PlayStation 5");
        Assert.Equal(2, ps5.GameCount);
        Assert.Equal("sharpemu", ps5.RecommendedEmulatorId);
        Assert.Equal(new[] { "Astro Bot", "Returnal" }, ps5.SampleTitles);
        Assert.Equal(new[] { "sharpemu", "kytyps5" }, ps5.Options.Select(option => option.EmulatorId));
        Assert.True(ps5.Options[0].IsRecommended);
        Assert.Contains("2 PlayStation 5 titles", ps5.Reason);
        Assert.Contains("SharpEmu", ps5.Reason);
        Assert.Contains("experimental PlayStation 4 backward-compatibility", ps5.Reason);
        Assert.Contains("1 related title", ps5.Reason);
        Assert.Contains("Other option: KytyPS5", ps5.Reason);

        var ps4 = recommendations.Single(item => item.SystemName == "PlayStation 4");
        Assert.Equal("shadps4", ps4.RecommendedEmulatorId);
        Assert.Contains("1 PlayStation 4 title", ps4.Reason);
    }

    [Fact]
    public void Ps4OnlyLibraryRecommendsShadPs4AndMarksPs5AsOptional()
    {
        var games = new[] { Game("Ghost of Tsushima", "PS4") };

        var recommendations = _service.Recommend(games);

        var ps4 = recommendations.Single(item => item.SystemName == "PlayStation 4");
        Assert.Equal("shadps4", ps4.RecommendedEmulatorId);
        Assert.DoesNotContain("experimental", ps4.Reason);

        var ps5 = recommendations.Single(item => item.SystemName == "PlayStation 5");
        Assert.Equal(0, ps5.GameCount);
        Assert.Equal("sharpemu", ps5.RecommendedEmulatorId);
        Assert.Contains("No PlayStation 5 titles", ps5.Reason);
    }

    [Fact]
    public void PlatformAliasesAndMissingPlatformTitlesAreGroupedIntoSystems()
    {
        var games = new[]
        {
            Game("Demon's Souls", "PS5"),
            Game("Bloodborne", ""),
            Game("Spider-Man 2", "Unknown"),
            Game("Random Indie Game", "")
        };

        var recommendations = _service.Recommend(games);

        var ps5 = recommendations.Single(item => item.SystemName == "PlayStation 5");
        Assert.Equal(2, ps5.GameCount);
        Assert.Contains("matched by name", ps5.Reason);

        var ps4 = recommendations.Single(item => item.SystemName == "PlayStation 4");
        Assert.Equal(1, ps4.GameCount);
        Assert.Equal("shadps4", ps4.RecommendedEmulatorId);
        Assert.Contains("1 title was matched by name", ps4.Reason);
        Assert.DoesNotContain(recommendations, item => item.SystemName.Length == 0);
    }

    [Fact]
    public void NewerConsoleAliasesMapToCanonicalSystemNames()
    {
        Assert.Equal("Xbox One", EmulatorRecommendationService.NormalizeSystem("XONE"));
        Assert.Equal("Xbox Series X", EmulatorRecommendationService.NormalizeSystem("Series X"));
        Assert.Equal("Xbox Series S", EmulatorRecommendationService.NormalizeSystem("series s"));
        Assert.Equal("PlayStation Vita", EmulatorRecommendationService.NormalizeSystem("PS Vita"));
        Assert.Equal("Wii U", EmulatorRecommendationService.NormalizeSystem("Wii U"));
        Assert.Equal("Nintendo 3DS", EmulatorRecommendationService.NormalizeSystem("3DS"));
        Assert.Equal("Sega Genesis", EmulatorRecommendationService.NormalizeSystem("Mega Drive"));
        Assert.Equal("Dreamcast", EmulatorRecommendationService.NormalizeSystem("Dreamcast"));
    }

    [Fact]
    public void InstalledEmulatorIsMarkedAsInstalledOnItsOption()
    {
        var games = new[] { Game("Astro Bot", "PlayStation 5") };
        var installed = new[]
        {
            new Emulator { Id = "e1", Name = "SharpEmu", Version = "v0.0.10-obsidian", ExecutablePath = @"C:\Emulators\SharpEmu\SharpEmu.exe" }
        };

        var recommendations = _service.Recommend(games, installed: installed);

        var ps5 = recommendations.Single(item => item.SystemName == "PlayStation 5");
        var sharp = ps5.Options.Single(option => option.EmulatorId == "sharpemu");
        var kyty = ps5.Options.Single(option => option.EmulatorId == "kytyps5");
        Assert.True(sharp.IsInstalled);
        Assert.Equal("v0.0.10-obsidian", sharp.InstalledVersion);
        Assert.False(kyty.IsInstalled);
        Assert.Contains("already installed", ps5.Reason);
    }

    [Fact]
    public void PspLibraryRecommendsPpssppAndUnsupportedSystemNeedsManualSetup()
    {
        var games = new[]
        {
            Game("Crisis Core", "PSP"),
            Game("Super Mario World", "SNES")
        };

        var recommendations = _service.Recommend(games);

        var psp = recommendations.Single(item => item.SystemName == "PlayStation Portable");
        Assert.Equal("ppsspp", psp.RecommendedEmulatorId);

        var snes = recommendations.Single(item => item.SystemName == "SNES");
        Assert.Equal(1, snes.GameCount);
        Assert.Empty(snes.Options);
        Assert.Equal(string.Empty, snes.RecommendedEmulatorName);
        Assert.Contains("No emulator with an automatic download", snes.Reason);
    }

    [Fact]
    public void EmptyLibraryStillListsCatalogSystemsWithOptionalDownload()
    {
        var recommendations = _service.Recommend(Array.Empty<Game>());

        Assert.Contains(recommendations, item => item.SystemName == "PlayStation 5" && item.GameCount == 0 && item.RecommendedEmulatorId == "sharpemu");
        Assert.Contains(recommendations, item => item.SystemName == "PlayStation 4" && item.RecommendedEmulatorId == "shadps4");
        Assert.Contains(recommendations, item => item.SystemName == "Nintendo DS" && item.RecommendedEmulatorId == "melonds");
        Assert.All(recommendations.Where(item => item.GameCount == 0), item => Assert.Contains("No ", item.Reason));
    }

    [Fact]
    public void DownloadCatalogMatchesWindowsAssetNamesForEveryEntry()
    {
        Assert.True(EmulatorDownloadCatalog.Find("sharpemu")!.MatchesWindowsAsset("sharpemu-0.0.10-obsidian-win-x64.zip"));
        Assert.True(EmulatorDownloadCatalog.Find("kytyps5")!.MatchesWindowsAsset("KytyPS5-2026-12-04-d3e3251-Windows-x64.zip"));
        Assert.True(EmulatorDownloadCatalog.Find("shadps4")!.MatchesWindowsAsset("shadps4-win64-sdl-0.21.0.zip"));
        Assert.True(EmulatorDownloadCatalog.Find("ppsspp")!.MatchesWindowsAsset("PPSSPP-v2.0.1-Windows-x64.zip"));
        Assert.True(EmulatorDownloadCatalog.Find("xemu")!.MatchesWindowsAsset("xemu-0.8.141-windows-x86_64.zip"));
        Assert.True(EmulatorDownloadCatalog.Find("melonds")!.MatchesWindowsAsset("melonDS-1.1-windows-x86_64.zip"));

        Assert.False(EmulatorDownloadCatalog.Find("ppsspp")!.MatchesWindowsAsset("PPSSPP-v2.0.1-Windows-ARM64.zip"));
        Assert.False(EmulatorDownloadCatalog.Find("xemu")!.MatchesWindowsAsset("xemu-0.8.141-dbg-windows-x86_64.zip"));
        Assert.False(EmulatorDownloadCatalog.Find("kytyps5")!.MatchesWindowsAsset("KytyPS5-2026-12-04-d3e3251-Windows-x64.7z"));
        Assert.All(EmulatorDownloadCatalog.Entries, entry => Assert.NotEmpty(entry.Sources));
        Assert.Contains(EmulatorDownloadCatalog.Find("sharpemu")!.Sources, source => source.Host == EmulatorReleaseHost.GitLab);
    }
}
