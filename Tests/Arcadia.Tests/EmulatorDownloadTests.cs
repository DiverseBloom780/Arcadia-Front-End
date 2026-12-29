using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Arcadia.Emulators;

namespace Arcadia.Tests;

public sealed class EmulatorDownloadTests
{
    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;
        public List<string> Requests { get; } = new();

        public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) => _responder = responder;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            lock (Requests) Requests.Add(request.RequestUri!.ToString());
            return Task.FromResult(_responder(request));
        }

        public static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
            new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

        public static HttpResponseMessage Zip(byte[] bytes)
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
            response.Content.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
            return response;
        }
    }

    private sealed class InlineProgress<T> : IProgress<T>
    {
        public List<T> Values { get; } = new();
        public void Report(T value) => Values.Add(value);
    }

    private static byte[] BuildZip(params (string Name, string Content)[] entries)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in entries)
            {
                var entry = archive.CreateEntry(name);
                using var writer = new StreamWriter(entry.Open());
                writer.Write(content);
            }
        }
        return stream.ToArray();
    }

    private static string TempDirectory()
    {
        string path = Path.Combine(Path.GetTempPath(), "ArcadiaDownloadTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    [Fact]
    public async Task GitHubLookupSelectsWindowsX64ZipAndSkipsDebugAndArmAssets()
    {
        const string json = """
        [
          {
            "tag_name": "v0.0.10-obsidian",
            "html_url": "https://github.com/sharpemu/sharpemu/releases/tag/v0.0.10-obsidian",
            "prerelease": false,
            "draft": false,
            "published_at": "2026-12-01T10:00:00Z",
            "assets": [
              { "name": "sharpemu-0.0.10-obsidian-linux-x64.tar.gz", "size": 10, "browser_download_url": "https://github.com/sharpemu/sharpemu/releases/download/v0.0.10-obsidian/linux.tar.gz" },
              { "name": "sharpemu-0.0.10-obsidian-win-arm64.zip", "size": 20, "browser_download_url": "https://github.com/sharpemu/sharpemu/releases/download/v0.0.10-obsidian/arm.zip" },
              { "name": "sharpemu-0.0.10-obsidian-win-x64-dbg.zip", "size": 30, "browser_download_url": "https://github.com/sharpemu/sharpemu/releases/download/v0.0.10-obsidian/dbg.zip" },
              { "name": "sharpemu-0.0.10-obsidian-win-x64.zip", "size": 87572018, "browser_download_url": "https://github.com/sharpemu/sharpemu/releases/download/v0.0.10-obsidian/sharpemu-0.0.10-obsidian-win-x64.zip" }
            ]
          }
        ]
        """;
        var handler = new StubHandler(_ => StubHandler.Json(json));
        using var client = new HttpClient(handler);
        var service = new EmulatorReleaseService(client);
        var entry = EmulatorDownloadCatalog.Find("sharpemu")!;

        var asset = await service.FindLatestWindowsReleaseAsync(entry);

        Assert.Equal(EmulatorReleaseHost.GitHub, asset.Host);
        Assert.Equal("v0.0.10-obsidian", asset.Version);
        Assert.Equal("sharpemu-0.0.10-obsidian-win-x64.zip", asset.AssetName);
        Assert.Equal(87572018, asset.SizeBytes);
        Assert.StartsWith("https://github.com/sharpemu/sharpemu/releases/download/", asset.DownloadUrl);
        Assert.Single(handler.Requests);
        Assert.StartsWith("https://api.github.com/repos/sharpemu/sharpemu/releases", handler.Requests[0]);
    }

    [Fact]
    public async Task GitLabLookupUsesReleaseLinksForTheSelectedProject()
    {
        const string json = """
        [
          {
            "tag_name": "v1.2.3",
            "name": "Release 1.2.3",
            "released_at": "2026-11-20T08:00:00Z",
            "assets": {
              "links": [
                { "name": "emu-1.2.3-linux-x64.tar.gz", "url": "https://gitlab.com/games/emu/-/releases/v1.2.3/downloads/linux.tar.gz", "direct_asset_url": "https://gitlab.com/games/emu/-/releases/v1.2.3/downloads/linux.tar.gz" },
                { "name": "emu-1.2.3-windows-x64.zip", "url": "https://gitlab.com/games/emu/-/releases/v1.2.3/downloads/emu.zip", "direct_asset_url": "https://gitlab.com/games/emu/-/releases/v1.2.3/downloads/emu.zip" }
              ]
            }
          }
        ]
        """;
        var handler = new StubHandler(_ => StubHandler.Json(json));
        using var client = new HttpClient(handler);
        var service = new EmulatorReleaseService(client);
        var entry = new EmulatorDownloadEntry
        {
            Id = "gitlabtest",
            Name = "GitLab Test Emulator",
            Platforms = new[] { "Test System" },
            RequiredAssetTokens = new[] { "windows-x64" },
            ExecutableNames = new[] { "emu.exe" },
            Sources = new[]
            {
                new EmulatorReleaseSource { Host = EmulatorReleaseHost.GitLab, Project = "games/emu" }
            }
        };

        var asset = await service.FindLatestWindowsReleaseAsync(entry);

        Assert.Equal(EmulatorReleaseHost.GitLab, asset.Host);
        Assert.Equal("v1.2.3", asset.Version);
        Assert.Equal("emu-1.2.3-windows-x64.zip", asset.AssetName);
        Assert.Equal("https://gitlab.com/games/emu/-/releases/v1.2.3/downloads/emu.zip", asset.DownloadUrl);
        Assert.Contains("https://gitlab.com/api/v4/projects/games%2Femu/releases", handler.Requests[0]);
    }

    [Fact]
    public async Task LookupFallsBackToGitLabMirrorWhenGitHubFails()
    {
        const string gitlabJson = """
        [
          {
            "tag_name": "v0.0.10-obsidian",
            "released_at": "2026-12-01T10:00:00Z",
            "assets": {
              "links": [
                { "name": "sharpemu-0.0.10-obsidian-win-x64.zip", "url": "https://gitlab.com/sharpemu-dev/sharpemu/-/releases/v0.0.10-obsidian/downloads/sharpemu-win-x64.zip", "direct_asset_url": "https://gitlab.com/sharpemu-dev/sharpemu/-/releases/v0.0.10-obsidian/downloads/sharpemu-win-x64.zip" }
              ]
            }
          }
        ]
        """;
        var handler = new StubHandler(request => request.RequestUri!.Host.Contains("github")
            ? StubHandler.Json("{\"message\":\"API rate limit exceeded\"}", HttpStatusCode.Forbidden)
            : StubHandler.Json(gitlabJson));
        using var client = new HttpClient(handler);
        var service = new EmulatorReleaseService(client);
        var entry = EmulatorDownloadCatalog.Find("sharpemu")!;

        var asset = await service.FindLatestWindowsReleaseAsync(entry);

        Assert.Equal(EmulatorReleaseHost.GitLab, asset.Host);
        Assert.True(asset.IsMirror);
        Assert.Equal("sharpemu-dev/sharpemu", asset.Project);
        Assert.Equal(2, handler.Requests.Count);
        Assert.Contains("api.github.com", handler.Requests[0]);
        Assert.Contains("gitlab.com/api/v4/projects/sharpemu-dev%2Fsharpemu/releases", handler.Requests[1]);
    }

    [Fact]
    public async Task LookupThrowsClearErrorWhenNoWindowsZipAssetExists()
    {
        const string json = """
        [
          {
            "tag_name": "v1",
            "prerelease": false,
            "draft": false,
            "assets": [
              { "name": "emu-v1-linux-x64.tar.gz", "size": 5, "browser_download_url": "https://github.com/example/emu/releases/download/v1/emu.tar.gz" },
              { "name": "emu-v1-windows-installer.exe", "size": 5, "browser_download_url": "https://github.com/example/emu/releases/download/v1/emu.exe" }
            ]
          }
        ]
        """;
        var handler = new StubHandler(_ => StubHandler.Json(json));
        using var client = new HttpClient(handler);
        var service = new EmulatorReleaseService(client);
        var entry = new EmulatorDownloadEntry
        {
            Id = "noasset",
            Name = "No Asset Emulator",
            Platforms = new[] { "Test System" },
            RequiredAssetTokens = new[] { "win" },
            Sources = new[] { new EmulatorReleaseSource { Host = EmulatorReleaseHost.GitHub, Project = "example/emu" } }
        };

        var error = await Assert.ThrowsAsync<EmulatorReleaseException>(() => service.FindLatestWindowsReleaseAsync(entry));

        Assert.Contains("No Asset Emulator", error.Message);
        Assert.Contains("no Windows x64 zip asset", error.Message);
    }

    [Fact]
    public async Task DownloadExtractsZipReportsProgressAndFindsExecutable()
    {
        byte[] zip = BuildZip(
            ("SharpEmu/readme.txt", "read me"),
            ("SharpEmu/SharpEmu.exe", "fake executable"),
            ("SharpEmu/plugins/extra.dll", "fake library"));
        var handler = new StubHandler(_ => StubHandler.Zip(zip));
        using var client = new HttpClient(handler);
        var service = new EmulatorReleaseService(client);
        var entry = EmulatorDownloadCatalog.Find("sharpemu")!;
        var asset = new EmulatorReleaseAsset
        {
            EmulatorId = entry.Id,
            EmulatorName = entry.Name,
            Host = EmulatorReleaseHost.GitHub,
            Project = "sharpemu/sharpemu",
            Version = "v0.0.10-obsidian",
            AssetName = "sharpemu-0.0.10-obsidian-win-x64.zip",
            DownloadUrl = "https://github.com/sharpemu/sharpemu/releases/download/v0.0.10-obsidian/sharpemu-0.0.10-obsidian-win-x64.zip",
            SizeBytes = zip.Length
        };
        string destination = TempDirectory();
        try
        {
            var progress = new InlineProgress<EmulatorDownloadProgress>();
            var result = await service.DownloadAndInstallAsync(entry, asset, destination, progress);

            string expectedDirectory = Path.Combine(destination, "SharpEmu");
            string expectedExecutable = Path.Combine(expectedDirectory, "SharpEmu.exe");
            Assert.Equal(expectedDirectory, result.InstallDirectory);
            Assert.Equal(expectedExecutable, result.ExecutablePath);
            Assert.True(File.Exists(expectedExecutable));
            Assert.True(File.Exists(Path.Combine(expectedDirectory, "plugins", "extra.dll")));
            Assert.DoesNotContain(Directory.GetDirectories(destination), path => Path.GetFileName(path).StartsWith(".sharpemu.staging", StringComparison.Ordinal));
            Assert.NotEmpty(progress.Values);
            Assert.Equal(zip.Length, progress.Values[^1].BytesReceived);
            Assert.Equal(100, progress.Values[^1].Percent);
            Assert.Single(handler.Requests);
        }
        finally
        {
            Directory.Delete(destination, recursive: true);
        }
    }

    [Fact]
    public async Task DownloadRejectsUntrustedDownloadHostBeforeAnyRequest()
    {
        var handler = new StubHandler(_ => throw new InvalidOperationException("No request should be sent."));
        using var client = new HttpClient(handler);
        var service = new EmulatorReleaseService(client);
        var entry = EmulatorDownloadCatalog.Find("sharpemu")!;
        var asset = new EmulatorReleaseAsset
        {
            EmulatorId = entry.Id,
            EmulatorName = entry.Name,
            Host = EmulatorReleaseHost.GitHub,
            Version = "v1",
            AssetName = "sharpemu-win-x64.zip",
            DownloadUrl = "https://evil.example/sharpemu-win-x64.zip",
            SizeBytes = 10
        };
        string destination = TempDirectory();
        try
        {
            var error = await Assert.ThrowsAsync<EmulatorReleaseException>(() =>
                service.DownloadAndInstallAsync(entry, asset, destination));
            Assert.Contains("GitHub or GitLab", error.Message);
            Assert.Empty(handler.Requests);
            Assert.Empty(Directory.GetFileSystemEntries(destination));
        }
        finally
        {
            Directory.Delete(destination, recursive: true);
        }
    }

    [Fact]
    public async Task DownloadRejectsZipSlipEntryAndCleansStagingFolder()
    {
        byte[] zip = BuildZip(
            ("../escaped.txt", "should never be written"),
            ("SharpEmu.exe", "fake executable"));
        var handler = new StubHandler(_ => StubHandler.Zip(zip));
        using var client = new HttpClient(handler);
        var service = new EmulatorReleaseService(client);
        var entry = EmulatorDownloadCatalog.Find("sharpemu")!;
        var asset = new EmulatorReleaseAsset
        {
            EmulatorId = entry.Id,
            EmulatorName = entry.Name,
            Host = EmulatorReleaseHost.GitHub,
            Version = "v1",
            AssetName = "sharpemu-win-x64.zip",
            DownloadUrl = "https://github.com/sharpemu/sharpemu/releases/download/v1/sharpemu-win-x64.zip",
            SizeBytes = zip.Length
        };
        string parent = TempDirectory();
        string destination = Path.Combine(parent, "Emulators");
        try
        {
            var error = await Assert.ThrowsAsync<EmulatorReleaseException>(() =>
                service.DownloadAndInstallAsync(entry, asset, destination));
            Assert.Contains("unsafe path", error.Message);
            Assert.False(File.Exists(Path.Combine(parent, "escaped.txt")));
            Assert.False(File.Exists(Path.Combine(destination, "escaped.txt")));
            Assert.Empty(Directory.GetFileSystemEntries(destination));
        }
        finally
        {
            Directory.Delete(parent, recursive: true);
        }
    }
}
