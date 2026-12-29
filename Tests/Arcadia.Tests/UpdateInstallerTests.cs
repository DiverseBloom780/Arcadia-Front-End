using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using Arcadia.Core.Services;
using Arcadia.Setup;
using Arcadia.Updater;

namespace Arcadia.Tests;

public sealed class UpdateInstallerTests
{
    private const string InstallerUrl = "https://github.com/owner/repo/releases/download/v2.0.0/ArcadiaSetup-2.0.0.exe";
    private const string ChecksumUrl = "https://github.com/owner/repo/releases/download/v2.0.0/ArcadiaSetup-2.0.0.exe.sha256";

    [Fact]
    public async Task UpdaterSelectsInstallerAndChecksumAssetsFromLatestRelease()
    {
        var release = new ReleaseData
        {
            TagName = "v2.0.0",
            Body = "Release notes",
            HtmlUrl = "https://github.com/owner/repo/releases/tag/v2.0.0",
            Assets = new[]
            {
                new ReleaseAssetData { Name = "notes.txt", DownloadUrl = "https://github.com/owner/repo/releases/download/v2.0.0/notes.txt", Size = 10 },
                new ReleaseAssetData { Name = "ArcadiaSetup-2.0.0.exe", DownloadUrl = InstallerUrl, Size = 12345 },
                new ReleaseAssetData { Name = "ArcadiaSetup-2.0.0.exe.sha256", DownloadUrl = ChecksumUrl, Size = 80 }
            }
        };
        var updater = new GitHubUpdater("owner", "repo", "1.1.0", new FakeReleaseProvider(new[] { release }));

        var result = await updater.CheckForUpdatesAsync();

        Assert.Equal(UpdateCheckStatus.UpdateAvailable, result.Status);
        Assert.NotNull(result.Update);
        Assert.Equal("v2.0.0", result.Update!.Version);
        Assert.True(result.Update.HasInstaller);
        Assert.Equal("ArcadiaSetup-2.0.0.exe", result.Update.InstallerName);
        Assert.Equal(12345, result.Update.InstallerSizeBytes);
        Assert.Equal(InstallerUrl, result.Update.InstallerUrl);
        Assert.Equal(ChecksumUrl, result.Update.ChecksumUrl);
    }

    [Fact]
    public async Task UpdaterPrefersApiAssetUrlsForPrivateRepositoryDownloads()
    {
        const string apiInstaller = "https://api.github.com/repos/owner/repo/releases/assets/11";
        const string apiChecksum = "https://api.github.com/repos/owner/repo/releases/assets/12";
        var release = new ReleaseData
        {
            TagName = "v2.0.0",
            Assets = new[]
            {
                new ReleaseAssetData { Name = "ArcadiaSetup-2.0.0.exe", DownloadUrl = InstallerUrl, ApiUrl = apiInstaller, Size = 12345 },
                new ReleaseAssetData { Name = "ArcadiaSetup-2.0.0.exe.sha256", DownloadUrl = ChecksumUrl, ApiUrl = apiChecksum, Size = 80 }
            }
        };
        var updater = new GitHubUpdater("owner", "repo", "1.1.0", new FakeReleaseProvider(new[] { release }));

        var result = await updater.CheckForUpdatesAsync();

        Assert.Equal(UpdateCheckStatus.UpdateAvailable, result.Status);
        Assert.True(result.Update!.HasInstaller);
        Assert.Equal(apiInstaller, result.Update.InstallerUrl);
        Assert.Equal(apiChecksum, result.Update.ChecksumUrl);
    }

    [Fact]
    public async Task UpdateDownloadRequestsApiAssetsWithOctetStreamAcceptHeader()
    {
        byte[] installerBytes = Encoding.UTF8.GetBytes("synthetic setup executable content");
        string hash = Convert.ToHexString(SHA256.HashData(installerBytes)).ToLowerInvariant();
        const string apiInstaller = "https://api.github.com/repos/owner/repo/releases/assets/11";
        const string apiChecksum = "https://api.github.com/repos/owner/repo/releases/assets/12";
        var handler = new StubHandler(request =>
        {
            string url = request.RequestUri!.ToString();
            if (url == apiChecksum) return TextResponse($"{hash}  ArcadiaSetup-2.0.0.exe");
            if (url == apiInstaller) return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(installerBytes) };
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });
        using var client = new HttpClient(handler);
        var service = new UpdateInstallerService(client, "test-token");
        var update = new UpdateInfo { Version = "v2.0.0", InstallerUrl = apiInstaller, InstallerName = "ArcadiaSetup-2.0.0.exe", ChecksumUrl = apiChecksum };
        string folder = Path.Combine(Path.GetTempPath(), "ArcadiaUpdateApiTests_" + Guid.NewGuid().ToString("N"));
        try
        {
            var result = await service.DownloadAsync(update, folder);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(installerBytes, await File.ReadAllBytesAsync(result.InstallerPath));
            Assert.Equal(2, handler.Accepts.Count);
            Assert.All(handler.Accepts, accept => Assert.Contains("application/octet-stream", accept));
            Assert.All(handler.Authorizations, header => Assert.Equal("Bearer test-token", header));
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task UpdaterSkipsCurrentVersionAndRejectsUntrustedInstallerLinks()
    {
        var current = new GitHubUpdater("owner", "repo", "2.0.0", new FakeReleaseProvider(new[] { new ReleaseData { TagName = "v2.0.0" } }));
        Assert.Equal(UpdateCheckStatus.UpToDate, (await current.CheckForUpdatesAsync()).Status);

        var untrustedRelease = new ReleaseData
        {
            TagName = "v2.0.0",
            Assets = new[] { new ReleaseAssetData { Name = "ArcadiaSetup.exe", DownloadUrl = "https://evil.example/ArcadiaSetup.exe", Size = 1 } }
        };
        var untrusted = new GitHubUpdater("owner", "repo", "1.1.0", new FakeReleaseProvider(new[] { untrustedRelease }));
        var untrustedResult = await untrusted.CheckForUpdatesAsync();
        Assert.Equal(UpdateCheckStatus.UpdateAvailable, untrustedResult.Status);
        Assert.False(untrustedResult.Update!.HasInstaller);
        Assert.Equal(string.Empty, untrustedResult.Update.InstallerUrl);

        var noChecksumRelease = new ReleaseData
        {
            TagName = "v2.0.0",
            Assets = new[] { new ReleaseAssetData { Name = "ArcadiaSetup.exe", DownloadUrl = InstallerUrl, Size = 1 } }
        };
        var noChecksum = new GitHubUpdater("owner", "repo", "1.1.0", new FakeReleaseProvider(new[] { noChecksumRelease }));
        var noChecksumResult = await noChecksum.CheckForUpdatesAsync();
        Assert.False(noChecksumResult.Update!.HasInstaller);
        Assert.Equal("ArcadiaSetup.exe", noChecksumResult.Update.InstallerName);
        Assert.Equal(string.Empty, noChecksumResult.Update.ChecksumUrl);
    }

    [Fact]
    public async Task UpdateDownloadVerifiesChecksumAndRejectsMismatch()
    {
        byte[] installerBytes = Encoding.UTF8.GetBytes("synthetic setup executable content");
        string hash = Convert.ToHexString(SHA256.HashData(installerBytes)).ToLowerInvariant();
        var handler = new StubHandler(request =>
        {
            string url = request.RequestUri!.ToString();
            if (url == ChecksumUrl) return TextResponse($"{hash}  ArcadiaSetup-2.0.0.exe");
            if (url == InstallerUrl) return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(installerBytes) };
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });
        using var client = new HttpClient(handler);
        var service = new UpdateInstallerService(client, "test-token");
        var update = new UpdateInfo { Version = "v2.0.0", InstallerUrl = InstallerUrl, InstallerName = "ArcadiaSetup-2.0.0.exe", ChecksumUrl = ChecksumUrl };
        string folder = Path.Combine(Path.GetTempPath(), "ArcadiaUpdateTests_" + Guid.NewGuid().ToString("N"));
        try
        {
            double lastProgress = 0;
            var progress = new Progress<double>(value => lastProgress = value);
            var result = await service.DownloadAsync(update, folder, progress);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.True(File.Exists(result.InstallerPath));
            Assert.EndsWith("ArcadiaSetup-2.0.0.exe", result.InstallerPath, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(installerBytes, await File.ReadAllBytesAsync(result.InstallerPath));
            Assert.Contains(handler.Authorizations, header => header == "Bearer test-token");
            Assert.Equal(hash, await UpdateInstallerService.ComputeSha256Async(result.InstallerPath));

            var mismatchHandler = new StubHandler(request =>
            {
                string url = request.RequestUri!.ToString();
                if (url == ChecksumUrl) return TextResponse(new string('0', 64) + "  ArcadiaSetup-2.0.0.exe");
                if (url == InstallerUrl) return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(installerBytes) };
                return new HttpResponseMessage(HttpStatusCode.NotFound);
            });
            using var mismatchClient = new HttpClient(mismatchHandler);
            var mismatchService = new UpdateInstallerService(mismatchClient);
            string mismatchFolder = folder + "-mismatch";
            try
            {
                var mismatch = await mismatchService.DownloadAsync(update, mismatchFolder);

                Assert.False(mismatch.Success);
                Assert.Contains("checksum", mismatch.ErrorMessage, StringComparison.OrdinalIgnoreCase);
                Assert.False(File.Exists(Path.Combine(mismatchFolder, "ArcadiaSetup-2.0.0.exe")));
            }
            finally
            {
                if (Directory.Exists(mismatchFolder)) Directory.Delete(mismatchFolder, recursive: true);
            }
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task UpdateDownloadRejectsUntrustedUrlsWithoutRequests()
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK));
        using var client = new HttpClient(handler);
        var service = new UpdateInstallerService(client);
        var update = new UpdateInfo
        {
            Version = "2.0.0",
            InstallerUrl = "https://evil.example/ArcadiaSetup-2.0.0.exe",
            ChecksumUrl = ChecksumUrl
        };

        var result = await service.DownloadAsync(update, Path.Combine(Path.GetTempPath(), "ArcadiaUpdateUnused"));

        Assert.False(result.Success);
        Assert.Empty(handler.Requests);
        Assert.True(UpdateInstallerService.IsTrustedDownloadUrl("https://github.com/owner/repo/releases/download/v2.0.0/file.exe"));
        Assert.True(UpdateInstallerService.IsTrustedDownloadUrl("https://objects.githubusercontent.com/example/file"));
        Assert.False(UpdateInstallerService.IsTrustedDownloadUrl("http://github.com/owner/repo"));
        Assert.False(UpdateInstallerService.IsTrustedDownloadUrl("https://github.com.evil.example/file.exe"));
        Assert.False(UpdateInstallerService.IsTrustedDownloadUrl(null));
        Assert.Equal("--silent --wait-for 123 --relaunch", UpdateInstallerService.BuildInstallerArguments(123, relaunch: true));
        Assert.Equal("--silent --wait-for 45", UpdateInstallerService.BuildInstallerArguments(45, relaunch: false));
    }

    [Fact]
    public void InstallerOptionsParseSilentUpdateArguments()
    {
        string directory = Path.Combine(Path.GetTempPath(), "ArcadiaSetupOptions");
        bool parsed = InstallerOptions.TryParse(new[]
        {
            "--silent", "--dir", directory, "--wait-for", "42", "--relaunch", "--no-desktop-shortcut", "--no-registry"
        }, out InstallerOptions options, out string? error);

        Assert.True(parsed, error);
        Assert.True(options.Silent);
        Assert.Equal(Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar), options.InstallDirectory);
        Assert.Equal(42, options.WaitForProcessId);
        Assert.True(options.Relaunch);
        Assert.False(options.CreateDesktopShortcut);
        Assert.True(options.CreateStartMenuShortcut);
        Assert.False(options.WriteUninstallRegistry);

        Assert.False(InstallerOptions.TryParse(new[] { "--dir", "relative-folder" }, out _, out string? relativeError));
        Assert.Contains("full", relativeError, StringComparison.OrdinalIgnoreCase);
        Assert.False(InstallerOptions.TryParse(new[] { "--wait-for", "abc" }, out _, out string? pidError));
        Assert.Contains("process ID", pidError, StringComparison.OrdinalIgnoreCase);
        Assert.False(InstallerOptions.TryParse(new[] { "--bogus" }, out _, out string? unknownError));
        Assert.Contains("Unknown", unknownError, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void InstallerInstallsBacksUpPreviousVersionAndRegistersIntegration()
    {
        string root = Path.Combine(Path.GetTempPath(), "ArcadiaSetupEngineTests_" + Guid.NewGuid().ToString("N"));
        try
        {
            string installDirectory = Path.Combine(root, "App");
            var shortcuts = new RecordingShortcutService();
            var registration = new RecordingRegistration();
            var engine = new InstallEngine(shortcuts, registration);
            var options = new InstallerOptions { InstallDirectory = installDirectory };

            using (MemoryStream payload = CreatePayload(("Arcadia.exe", new byte[] { 1, 2, 3 })))
            {
                InstallResult first = engine.Install(payload, "1.1.0", options);
                Assert.Equal(installDirectory, first.InstallDirectory);
                Assert.Empty(first.Warnings);
            }
            Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(Path.Combine(installDirectory, "Arcadia.exe")));
            Assert.Contains("1.1.0", File.ReadAllText(Path.Combine(installDirectory, "install.json")));
            Assert.Equal(2, shortcuts.Created.Count);
            Assert.Contains(ArcadiaInstallLayout.StartMenuShortcutPath, shortcuts.Created);
            Assert.Contains(ArcadiaInstallLayout.DesktopShortcutPath, shortcuts.Created);
            Assert.Equal("1.1.0", registration.RegisteredVersion);
            Assert.Equal(installDirectory, registration.RegisteredDirectory);
            Assert.True(registration.EstimatedSizeKb >= 1);

            using (MemoryStream payload = CreatePayload(("Arcadia.exe", new byte[] { 9, 8, 7, 6 })))
            {
                engine.Install(payload, "1.2.0", options);
            }
            Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(Path.Combine(installDirectory, "backup", "Arcadia.previous.exe")));
            Assert.Equal(new byte[] { 9, 8, 7, 6 }, File.ReadAllBytes(Path.Combine(installDirectory, "Arcadia.exe")));
            Assert.Contains("1.2.0", File.ReadAllText(Path.Combine(installDirectory, "install.json")));
            Assert.Equal("1.2.0", registration.RegisteredVersion);
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void InstallerRejectsUnsafePayloadPathsAndMissingExecutable()
    {
        string root = Path.Combine(Path.GetTempPath(), "ArcadiaSetupUnsafeTests_" + Guid.NewGuid().ToString("N"));
        try
        {
            var engine = new InstallEngine(new RecordingShortcutService(), new RecordingRegistration());
            var options = new InstallerOptions
            {
                InstallDirectory = Path.Combine(root, "App"),
                CreateDesktopShortcut = false,
                CreateStartMenuShortcut = false,
                WriteUninstallRegistry = false
            };
            using (MemoryStream payload = CreatePayload(("../escape.txt", new byte[] { 1 })))
            {
                var ex = Assert.Throws<InvalidOperationException>(() => engine.Install(payload, "1.1.0", options));
                Assert.Contains("unsafe", ex.Message, StringComparison.OrdinalIgnoreCase);
            }
            Assert.False(File.Exists(Path.Combine(root, "escape.txt")));

            using (MemoryStream payload = CreatePayload(("readme.txt", new byte[] { 1 })))
            {
                var ex = Assert.Throws<InvalidOperationException>(() => engine.Install(payload, "1.1.0", options));
                Assert.Contains("Arcadia.exe", ex.Message);
            }
            Assert.Throws<InvalidOperationException>(() => InstallEngine.ValidateInstallDirectory(Path.GetPathRoot(Path.GetTempPath())!));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task UninstallRemovesIntegrationAndScheduledFolderRemovalDeletesInstallFolder()
    {
        var shortcuts = new RecordingShortcutService();
        var registration = new RecordingRegistration();
        var warnings = UninstallService.RemoveWindowsIntegration(shortcuts, registration);

        Assert.Empty(warnings);
        Assert.True(registration.Removed);
        Assert.Equal(2, shortcuts.Deleted.Count);

        string folder = Path.Combine(Path.GetTempPath(), "ArcadiaSetupUninstallTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            File.WriteAllText(Path.Combine(folder, "Arcadia.exe"), "synthetic");
            UninstallService.ScheduleInstallDirectoryRemovalAfterExit(folder);
            bool removed = false;
            for (int attempt = 0; attempt < 40; attempt++)
            {
                await Task.Delay(250);
                if (!Directory.Exists(folder)) { removed = true; break; }
            }
            Assert.True(removed, "The scheduled folder removal did not delete the install folder.");
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                try { Directory.Delete(folder, recursive: true); } catch { }
            }
        }
    }

    [Fact]
    public void AppVersionAndDefaultUpdateSettingsMatchThisRelease()
    {
        Assert.Matches(@"^\d+\.\d+\.\d+", AppVersion.Current);
        Assert.Equal(SetupVersion.Current, AppVersion.Current);

        var defaults = new UpdateSettings();
        Assert.Equal("DiverseBloom780", defaults.GitHubOwner);
        Assert.Equal("Arcadia-Front-End", defaults.GitHubRepository);
        Assert.Equal(string.Empty, defaults.GitHubToken);

        string folder = Path.Combine(Path.GetTempPath(), "ArcadiaSetupSettingsTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string path = Path.Combine(folder, "settings.json");
            File.WriteAllText(path, "{\"General\":{\"Version\":\"0.1\"},\"UpdateSettings\":{\"GitHubOwner\":\"yourusername\",\"GitHubRepository\":\"Arcadia\",\"GitHubToken\":\"  test-token  \"}}");
            var manager = new SettingsManager(path);
            Assert.Equal(AppVersion.Current, manager.Settings.General.Version);
            Assert.Equal("test-token", manager.Settings.UpdateSettings.GitHubToken);
            Assert.Equal("DiverseBloom780", manager.Settings.UpdateSettings.GitHubOwner);
            Assert.Equal("Arcadia-Front-End", manager.Settings.UpdateSettings.GitHubRepository);
        }
        finally
        {
            try { Directory.Delete(folder, recursive: true); } catch { }
        }
    }

    private static MemoryStream CreatePayload(params (string Name, byte[] Bytes)[] files)
    {
        var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var file in files)
            {
                ZipArchiveEntry entry = archive.CreateEntry(file.Name);
                using Stream entryStream = entry.Open();
                entryStream.Write(file.Bytes);
            }
        }
        stream.Position = 0;
        return stream;
    }

    private static HttpResponseMessage TextResponse(string text) =>
        new(HttpStatusCode.OK) { Content = new StringContent(text, Encoding.UTF8, "text/plain") };

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;
        public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) => _responder = responder;
        public List<string> Requests { get; } = new();
        public List<string?> Authorizations { get; } = new();
        public List<string> Accepts { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Requests.Add(request.RequestUri!.ToString());
            Authorizations.Add(request.Headers.Authorization?.ToString());
            Accepts.Add(request.Headers.Accept.ToString());
            return Task.FromResult(_responder(request));
        }
    }

    private sealed class FakeReleaseProvider : IReleaseProvider
    {
        private readonly IReadOnlyList<ReleaseData> _releases;
        public FakeReleaseProvider(IReadOnlyList<ReleaseData> releases) => _releases = releases;
        public Task<IReadOnlyList<ReleaseData>> GetReleasesAsync(string owner, string repository, CancellationToken cancellationToken = default) =>
            Task.FromResult(_releases);
    }

    private sealed class RecordingShortcutService : IShortcutService
    {
        public List<string> Created { get; } = new();
        public List<string> Deleted { get; } = new();
        public void CreateShortcut(string shortcutPath, string targetPath, string workingDirectory, string description) => Created.Add(shortcutPath);
        public void DeleteShortcut(string shortcutPath) => Deleted.Add(shortcutPath);
    }

    private sealed class RecordingRegistration : IUninstallRegistration
    {
        public string RegisteredVersion { get; private set; } = string.Empty;
        public string RegisteredDirectory { get; private set; } = string.Empty;
        public int EstimatedSizeKb { get; private set; }
        public bool Removed { get; private set; }
        public void Register(string installDirectory, string version, int estimatedSizeKb)
        {
            RegisteredDirectory = installDirectory;
            RegisteredVersion = version;
            EstimatedSizeKb = estimatedSizeKb;
        }
        public void Remove() => Removed = true;
        public string? GetInstalledVersion() => RegisteredVersion.Length == 0 ? null : RegisteredVersion;
        public string? GetInstallLocation() => RegisteredDirectory.Length == 0 ? null : RegisteredDirectory;
    }
}
