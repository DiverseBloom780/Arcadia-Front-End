using System.Net;
using System.Net.Http;
using System.Text;
using Arcadia.Core.Models;
using Arcadia.Core.Services;
using Arcadia.Media;

namespace Arcadia.Tests;

public sealed class MediaDownloadTests
{
    private static readonly byte[] SampleBytes = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4 };

    [Fact]
    public void LibretroCatalogMapsPlatformsAndBuildsEncodedRawUrls()
    {
        Assert.Equal("Nintendo - Super Nintendo Entertainment System", LibretroArtworkCatalog.GetRepository("SNES"));
        Assert.Equal("Sony - PlayStation 2", LibretroArtworkCatalog.GetRepository("Sony PlayStation 2"));
        Assert.Equal("Sony - PlayStation 4", LibretroArtworkCatalog.GetRepository("PlayStation 4"));
        Assert.Equal("Sega - Mega Drive - Genesis", LibretroArtworkCatalog.GetRepository("Genesis"));
        Assert.Equal("Nintendo - Game Boy Advance", LibretroArtworkCatalog.GetRepository("Game Boy Advance"));
        Assert.Null(LibretroArtworkCatalog.GetRepository("Windows"));
        Assert.Null(LibretroArtworkCatalog.GetRepository(""));

        var candidates = LibretroArtworkCatalog.BuildNameCandidates("Super Mario World", @"C:\roms\Super Mario World (USA, Europe).sfc");
        Assert.Equal("Super Mario World (USA, Europe)", candidates[0]);
        Assert.Equal("Super Mario World (USA)", candidates[1]);
        Assert.Contains("Super Mario World", candidates);
        Assert.Contains("Super Mario World (Europe)", candidates);
        var ps4Candidates = LibretroArtworkCatalog.BuildNameCandidates("Bloodborne", @"C:\Games\PS4\Bloodborne\eboot.bin");
        Assert.Contains("Bloodborne", ps4Candidates);
        Assert.Contains("Bloodborne (USA)", ps4Candidates);
        Assert.DoesNotContain("eboot", ps4Candidates);
        Assert.Equal("Batman _ Robin", LibretroArtworkCatalog.Sanitize("Batman & Robin"));

        string url = LibretroArtworkCatalog.BuildUrl("Nintendo - Super Nintendo Entertainment System", "Named_Boxarts", "Super Mario World (USA)");
        Assert.StartsWith("https://raw.githubusercontent.com/libretro-thumbnails/Nintendo_-_Super_Nintendo_Entertainment_System/master/Named_Boxarts/", url);
        Assert.EndsWith(Uri.EscapeDataString("Super Mario World (USA)") + ".png", url);
    }

    [Fact]
    public async Task DownloadArtworkFillsMissingLibretroImagesAndSkipsExisting()
    {
        using var root = new TemporaryDataRoot();
        var handler = new StubHandler(request =>
        {
            string path = Uri.UnescapeDataString(request.RequestUri!.AbsolutePath);
            if (path.EndsWith("/Named_Boxarts/Super Mario World (USA).png", StringComparison.Ordinal) ||
                path.EndsWith("/Named_Snaps/Super Mario World (USA).png", StringComparison.Ordinal))
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(SampleBytes) };
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });
        using var client = new HttpClient(handler);
        var service = new MediaDownloaderService(root.Paths, new MediaSettings { DownloadLogos = false, DownloadVideoPreview = false }, client);
        var game = new Game
        {
            Id = "g1", Title = "Super Mario World", Platform = "SNES", LaunchType = LaunchType.Emulator,
            RomPath = Path.Combine(root.Paths.RootDirectory, "Super Mario World (USA).sfc")
        };

        var outcome = await service.DownloadArtworkAsync(game);

        Assert.True(outcome.Updated);
        Assert.Contains("BoxArtPath", outcome.ChangedColumns);
        Assert.Contains("FanArtPath", outcome.ChangedColumns);
        Assert.DoesNotContain("LogoPath", outcome.ChangedColumns);
        Assert.DoesNotContain("VideoPreviewPath", outcome.ChangedColumns);
        Assert.True(File.Exists(game.BoxArtPath));
        Assert.True(File.Exists(game.FanArtPath));
        Assert.True(string.IsNullOrEmpty(game.LogoPath));
        Assert.Contains("libretro thumbnails", outcome.Providers);
        Assert.Contains("box art", outcome.Downloaded);
        Assert.Contains("fan art", outcome.Downloaded);
        Assert.Contains("Downloaded", outcome.Message);
        int requestCount = handler.Requests.Count;
        Assert.True(requestCount > 0);

        var second = await service.DownloadArtworkAsync(game);

        Assert.False(second.Updated);
        Assert.Contains("already has", second.Message);
        Assert.Equal(requestCount, handler.Requests.Count);
    }

    [Fact]
    public async Task DownloadArtworkHonorsSelectedMediaTypes()
    {
        using var root = new TemporaryDataRoot();
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(SampleBytes) });
        using var client = new HttpClient(handler);
        var game = new Game
        {
            Id = "g1", Title = "Super Mario World", Platform = "SNES", LaunchType = LaunchType.Emulator,
            RomPath = Path.Combine(root.Paths.RootDirectory, "Super Mario World (USA).sfc")
        };

        var none = new MediaSettings
        {
            DownloadBoxArt = false, DownloadFanArt = false, DownloadLogos = false, DownloadVideoPreview = false
        };
        var noneOutcome = await new MediaDownloaderService(root.Paths, none, client).DownloadArtworkAsync(game);
        Assert.False(noneOutcome.Updated);
        Assert.Empty(handler.Requests);
        Assert.Contains("already has all selected", noneOutcome.Message);

        var fanOnly = new MediaSettings
        {
            DownloadBoxArt = false, DownloadFanArt = true, DownloadLogos = false, DownloadVideoPreview = false
        };
        var fanOutcome = await new MediaDownloaderService(root.Paths, fanOnly, client).DownloadArtworkAsync(game);
        Assert.True(fanOutcome.Updated);
        Assert.Equal(new[] { "FanArtPath" }, fanOutcome.ChangedColumns.ToArray());
        Assert.Equal(new[] { "fan art" }, fanOutcome.Downloaded.ToArray());
        Assert.True(File.Exists(game.FanArtPath));
        Assert.True(string.IsNullOrEmpty(game.BoxArtPath));
        Assert.Contains(handler.Requests, url => url.Contains("/Named_Snaps/", StringComparison.Ordinal));
        Assert.DoesNotContain(handler.Requests, url => url.Contains("/Named_Boxarts/", StringComparison.Ordinal));
    }

    [Fact]
    public async Task DownloadArtworkUsesScreenScraperForVideoAndArtwork()
    {
        using var root = new TemporaryDataRoot();
        var handler = new StubHandler(request =>
        {
            string url = request.RequestUri!.ToString();
            if (url.StartsWith("https://api.screenscraper.fr/api2/jeuInfos.php?", StringComparison.Ordinal))
            {
                const string json = "{\"response\":{\"jeu\":{\"medias\":[" +
                    "{\"type\":\"box-2D\",\"url\":\"https://media.example/box.png\"}," +
                    "{\"type\":\"wheel\",\"url\":\"https://media.example/logo.png\"}," +
                    "{\"type\":\"video\",\"url\":\"https://media.example/theme.mp4\"}]}}}";
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
            }
            if (url.StartsWith("https://media.example/", StringComparison.Ordinal))
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(SampleBytes) };
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });
        using var client = new HttpClient(handler);
        var settings = new MediaSettings
        {
            DownloadFanArt = false, ScreenScraperDeveloperId = "devid", ScreenScraperDeveloperPassword = "devsecret"
        };
        var service = new MediaDownloaderService(root.Paths, settings, client);
        var game = new Game
        {
            Id = "g2", Title = "Test Racer", Platform = "PlayStation 2", LaunchType = LaunchType.Emulator,
            RomPath = Path.Combine(root.Paths.RootDirectory, "Test Racer.iso")
        };

        var outcome = await service.DownloadArtworkAsync(game);

        Assert.True(outcome.Updated);
        Assert.Contains("BoxArtPath", outcome.ChangedColumns);
        Assert.Contains("LogoPath", outcome.ChangedColumns);
        Assert.Contains("VideoPreviewPath", outcome.ChangedColumns);
        Assert.True(File.Exists(game.BoxArtPath));
        Assert.True(File.Exists(game.LogoPath));
        Assert.True(File.Exists(game.VideoPreviewPath));
        Assert.EndsWith(".mp4", game.VideoPreviewPath, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ScreenScraper", outcome.Providers);
        Assert.Contains("video theme", outcome.Downloaded);
        Assert.Contains(handler.Requests, url => url.Contains("devid=devid", StringComparison.Ordinal) && url.Contains("romnom=Test%20Racer", StringComparison.Ordinal));
    }

    [Fact]
    public async Task DownloadArtworkUsesPlayStationTitleIdAndNameForScreenScraper()
    {
        using var root = new TemporaryDataRoot();
        string titleFolder = Directory.CreateDirectory(Path.Combine(root.Paths.RootDirectory, "CUSA00900")).FullName;
        string appFolder = Directory.CreateDirectory(Path.Combine(titleFolder, "app0")).FullName;
        string sfoFolder = Directory.CreateDirectory(Path.Combine(titleFolder, "sce_sys")).FullName;
        File.WriteAllBytes(Path.Combine(sfoFolder, "param.sfo"), BuildParamSfo(("TITLE", "Bloodborne"), ("TITLE_ID", "CUSA00900")));
        string eboot = Path.Combine(appFolder, "eboot.bin");
        File.WriteAllBytes(eboot, new byte[] { 1 });
        var handler = new StubHandler(request =>
        {
            string url = request.RequestUri!.ToString();
            if (url.StartsWith("https://api.screenscraper.fr/api2/jeuInfos.php?", StringComparison.Ordinal))
            {
                const string json = "{\"response\":{\"jeu\":{\"medias\":[{\"type\":\"box-2D\",\"url\":\"https://media.example/ps4-box.png\"}]}}}";
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
            }
            if (url.StartsWith("https://media.example/", StringComparison.Ordinal))
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(SampleBytes) };
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });
        using var client = new HttpClient(handler);
        var settings = new MediaSettings
        {
            DownloadBoxArt = true, DownloadFanArt = false, DownloadLogos = false, DownloadVideoPreview = false,
            ScreenScraperDeveloperId = "devid", ScreenScraperDeveloperPassword = "devsecret"
        };
        var game = new Game
        {
            Id = "ps4", Title = "Bloodborne", Platform = "PlayStation 4", LaunchType = LaunchType.Emulator, RomPath = eboot
        };

        var outcome = await new MediaDownloaderService(root.Paths, settings, client).DownloadArtworkAsync(game);

        Assert.True(outcome.Updated);
        Assert.Contains("ScreenScraper", outcome.Providers);
        Assert.True(File.Exists(game.BoxArtPath));
        var scraperRequests = handler.Requests.Where(url => url.Contains("api.screenscraper.fr", StringComparison.Ordinal)).ToList();
        string scraperRequest = Assert.Single(scraperRequests);
        Assert.Contains("systemeid=60", scraperRequest);
        Assert.Contains("serialnum=CUSA-00900", scraperRequest);
        Assert.Contains("romnom=Bloodborne", scraperRequest);
        Assert.DoesNotContain("romnom=eboot", scraperRequest, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task DownloadArtworkRetriesScreenScraperByNameWhenSerialLookupFails()
    {
        using var root = new TemporaryDataRoot();
        string titleFolder = Directory.CreateDirectory(Path.Combine(root.Paths.RootDirectory, "CUSA00900")).FullName;
        string eboot = Path.Combine(titleFolder, "eboot.bin");
        File.WriteAllBytes(eboot, new byte[] { 1 });
        var handler = new StubHandler(request =>
        {
            string url = request.RequestUri!.ToString();
            if (url.StartsWith("https://api.screenscraper.fr/api2/jeuInfos.php?", StringComparison.Ordinal))
            {
                if (url.Contains("serialnum=", StringComparison.Ordinal))
                    return new HttpResponseMessage(HttpStatusCode.NotFound);
                const string json = "{\"response\":{\"jeu\":{\"medias\":[{\"type\":\"box-2D\",\"url\":\"https://media.example/by-name.png\"}]}}}";
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
            }
            if (url.StartsWith("https://media.example/", StringComparison.Ordinal))
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(SampleBytes) };
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });
        using var client = new HttpClient(handler);
        var settings = new MediaSettings
        {
            DownloadBoxArt = true, DownloadFanArt = false, DownloadLogos = false, DownloadVideoPreview = false,
            ScreenScraperDeveloperId = "devid", ScreenScraperDeveloperPassword = "devsecret"
        };
        var game = new Game
        {
            Id = "ps4-fallback", Title = "Bloodborne", Platform = "PlayStation 4", LaunchType = LaunchType.Emulator, RomPath = eboot
        };

        var outcome = await new MediaDownloaderService(root.Paths, settings, client).DownloadArtworkAsync(game);

        Assert.True(outcome.Updated);
        Assert.True(File.Exists(game.BoxArtPath));
        var scraperRequests = handler.Requests.Where(url => url.Contains("api.screenscraper.fr", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, scraperRequests.Count);
        Assert.Contains("serialnum=CUSA-00900", scraperRequests[0]);
        Assert.DoesNotContain("serialnum=", scraperRequests[1]);
        Assert.Contains("systemeid=60", scraperRequests[1]);
        Assert.Contains("romnom=Bloodborne", scraperRequests[1]);
    }

    [Fact]
    public async Task DownloadArtworkDownloadsFreeSteamMicrotrailerForMissingVideoTheme()
    {
        using var root = new TemporaryDataRoot();
        var handler = new StubHandler(request =>
        {
            string url = request.RequestUri!.ToString();
            if (url.StartsWith("https://store.steampowered.com/api/storesearch/?", StringComparison.Ordinal))
            {
                const string json = "{\"total\":1,\"items\":[{\"type\":\"app\",\"id\":620,\"name\":\"Portal 2\"}]}";
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
            }
            if (url.StartsWith("https://api.steampowered.com/IStoreBrowseService/GetItems/v1/?", StringComparison.Ordinal))
            {
                const string json = "{\"response\":{\"store_items\":[{\"success\":1,\"trailers\":{\"highlights\":[{\"microtrailer\":[" +
                    "{\"filename\":\"620/3746/hash/1750108721/microtrailer.webm\",\"type\":\"video/webm\"}," +
                    "{\"filename\":\"620/3746/hash/1750108721/microtrailer.mp4\",\"type\":\"video/mp4\"}]}]}}]}}";
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
            }
            if (url.StartsWith("https://video.akamai.steamstatic.com/store_trailers/", StringComparison.Ordinal))
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(SampleBytes) };
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });
        using var client = new HttpClient(handler);
        var settings = new MediaSettings
        {
            DownloadBoxArt = false, DownloadFanArt = false, DownloadLogos = false, DownloadVideoPreview = true
        };
        var game = new Game { Id = "portal2", Title = "Portal 2", Platform = "PC", LaunchType = LaunchType.Standalone };

        var outcome = await new MediaDownloaderService(root.Paths, settings, client).DownloadArtworkAsync(game);

        Assert.True(outcome.Updated);
        Assert.Contains("Steam trailer", outcome.Providers);
        Assert.Contains("video theme", outcome.Downloaded);
        Assert.EndsWith(".mp4", game.VideoPreviewPath, StringComparison.OrdinalIgnoreCase);
        Assert.True(File.Exists(game.VideoPreviewPath));
        Assert.Contains(handler.Requests, url => url.Contains("storesearch", StringComparison.Ordinal) && url.Contains("term=Portal%202", StringComparison.Ordinal));
        Assert.Contains(handler.Requests, url => url.StartsWith("https://api.steampowered.com/IStoreBrowseService/GetItems/v1/?", StringComparison.Ordinal));
        Assert.Contains(handler.Requests, url => url.EndsWith("/microtrailer.mp4", StringComparison.Ordinal));
        Assert.DoesNotContain(handler.Requests, url => url.Contains("screenscraper", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task DownloadArtworkSteamGameUsesLauncherIdForMicrotrailerWithoutNameSearch()
    {
        using var root = new TemporaryDataRoot();
        var handler = new StubHandler(request =>
        {
            string url = request.RequestUri!.ToString();
            if (url.StartsWith("https://api.steampowered.com/IStoreBrowseService/GetItems/v1/?", StringComparison.Ordinal))
            {
                string decoded = Uri.UnescapeDataString(url);
                if (!decoded.Contains("\"appid\":440", StringComparison.Ordinal)) return new HttpResponseMessage(HttpStatusCode.NotFound);
                const string json = "{\"response\":{\"store_items\":[{\"success\":1,\"trailers\":{\"other_trailers\":[{\"microtrailer\":[" +
                    "{\"filename\":\"440/393/hash/1749861208/microtrailer.mp4\",\"type\":\"video/mp4\"}]}]}}]}}";
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
            }
            if (url.StartsWith("https://video.akamai.steamstatic.com/store_trailers/", StringComparison.Ordinal))
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(SampleBytes) };
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });
        using var client = new HttpClient(handler);
        var settings = new MediaSettings
        {
            DownloadBoxArt = false, DownloadFanArt = false, DownloadLogos = false, DownloadVideoPreview = true
        };
        var game = new Game { Id = "tf2", Title = "Team Fortress 2", Platform = "PC", LaunchType = LaunchType.Steam, LauncherId = "440" };

        var outcome = await new MediaDownloaderService(root.Paths, settings, client).DownloadArtworkAsync(game);

        Assert.True(outcome.Updated);
        Assert.True(File.Exists(game.VideoPreviewPath));
        Assert.DoesNotContain(handler.Requests, url => url.Contains("storesearch", StringComparison.Ordinal));
        Assert.Contains(handler.Requests, url => url.Contains("api.steampowered.com/IStoreBrowseService/GetItems/v1/", StringComparison.Ordinal));
    }

    [Fact]
    public void ImportLocalVideoThemeCopiesBacksUpAndRejectsBadFiles()
    {
        using var root = new TemporaryDataRoot();
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
        using var client = new HttpClient(handler);
        var service = new MediaDownloaderService(root.Paths, new MediaSettings(), client);
        string source = Path.Combine(root.Paths.RootDirectory, "theme.mp4");
        File.WriteAllBytes(source, new byte[] { 1, 2, 3, 4 });
        var game = new Game { Id = "g 1/../x", Title = "Test" };

        string stored = service.ImportLocalVideoTheme(game, source);

        Assert.StartsWith(Path.Combine(root.Paths.MediaDirectory, "VideoThemes"), stored);
        Assert.DoesNotContain("..", Path.GetFileName(stored));
        Assert.True(File.Exists(stored));
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, File.ReadAllBytes(stored));

        File.WriteAllBytes(source, new byte[] { 9, 8, 7 });
        string second = service.ImportLocalVideoTheme(game, source);

        Assert.Equal(stored, second);
        Assert.Equal(new byte[] { 9, 8, 7 }, File.ReadAllBytes(stored));
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(stored)!, "*.bak.*"));

        string text = Path.Combine(root.Paths.RootDirectory, "note.txt");
        File.WriteAllText(text, "x");
        Assert.Throws<InvalidOperationException>(() => service.ImportLocalVideoTheme(game, text));
        Assert.Throws<FileNotFoundException>(() => service.ImportLocalVideoTheme(game, Path.Combine(root.Paths.RootDirectory, "missing.mp4")));
        Assert.True(MediaDownloaderService.IsSupportedVideoFile("C:\\theme.MP4"));
        Assert.False(MediaDownloaderService.IsSupportedVideoFile("C:\\theme.txt"));
    }

    private static byte[] BuildParamSfo(params (string Key, string Value)[] entries)
    {
        var keyTable = new List<byte>();
        var dataTable = new List<byte>();
        var table = new List<(ushort KeyOffset, uint DataLength, uint DataOffset)>();
        foreach (var (key, value) in entries)
        {
            ushort keyOffset = (ushort)keyTable.Count;
            keyTable.AddRange(Encoding.ASCII.GetBytes(key));
            keyTable.Add(0);
            byte[] valueBytes = Encoding.UTF8.GetBytes(value ?? string.Empty);
            table.Add((keyOffset, (uint)valueBytes.Length, (uint)dataTable.Count));
            dataTable.AddRange(valueBytes);
        }
        int keyTableStart = 20 + 16 * entries.Length;
        int dataTableStart = keyTableStart + keyTable.Count;
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(new byte[] { 0, (byte)'P', (byte)'S', (byte)'F' });
        writer.Write(0x00000101u);
        writer.Write((uint)keyTableStart);
        writer.Write((uint)dataTableStart);
        writer.Write((uint)entries.Length);
        foreach (var (keyOffset, dataLength, dataOffset) in table)
        {
            writer.Write(keyOffset);
            writer.Write((ushort)0x0404);
            writer.Write(dataLength);
            writer.Write(dataLength);
            writer.Write(dataOffset);
        }
        writer.Write(keyTable.ToArray());
        writer.Write(dataTable.ToArray());
        return stream.ToArray();
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;
        public List<string> Requests { get; } = new();

        public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) => _responder = responder;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri?.AbsoluteUri ?? string.Empty);
            return Task.FromResult(_responder(request));
        }
    }

    private sealed class TemporaryDataRoot : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ArcadiaMediaTests_" + Guid.NewGuid().ToString("N"));
        public ApplicationDataPaths Paths { get; }

        public TemporaryDataRoot()
        {
            Directory.CreateDirectory(Path);
            Paths = ApplicationDataPaths.Resolve(new[] { "--test-mode", "--data-root", Path });
        }

        public void Dispose()
        {
            try { Directory.Delete(Path, recursive: true); } catch { }
        }
    }
}
