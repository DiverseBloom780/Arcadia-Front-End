using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Arcadia.Emulators;

/// <summary>A resolved downloadable release asset from GitHub or GitLab.</summary>
public sealed class EmulatorReleaseAsset
{
    public string EmulatorId { get; init; } = string.Empty;
    public string EmulatorName { get; init; } = string.Empty;
    public EmulatorReleaseHost Host { get; init; }
    public string Project { get; init; } = string.Empty;
    public bool IsMirror { get; init; }
    public string Version { get; init; } = string.Empty;
    public string AssetName { get; init; } = string.Empty;
    public string DownloadUrl { get; init; } = string.Empty;
    public long SizeBytes { get; init; }
    public DateTimeOffset? PublishedAt { get; init; }
    public string ReleasePageUrl { get; init; } = string.Empty;
}

/// <summary>Progress of a portable emulator download.</summary>
public sealed class EmulatorDownloadProgress
{
    public long BytesReceived { get; init; }
    public long? TotalBytes { get; init; }
    public double? Percent => TotalBytes is > 0
        ? Math.Clamp(BytesReceived * 100.0 / TotalBytes.Value, 0, 100)
        : null;
}

/// <summary>Result of a completed portable emulator extraction.</summary>
public sealed class EmulatorInstallResult
{
    public string EmulatorId { get; init; } = string.Empty;
    public string EmulatorName { get; init; } = string.Empty;
    public string Version { get; init; } = string.Empty;
    public string AssetName { get; init; } = string.Empty;
    public string DownloadUrl { get; init; } = string.Empty;
    public EmulatorReleaseHost SourceHost { get; init; }
    public string InstallDirectory { get; init; } = string.Empty;
    public string ExecutablePath { get; init; } = string.Empty;
}

public sealed class EmulatorReleaseException : Exception
{
    public EmulatorReleaseException(string message) : base(message) { }
    public EmulatorReleaseException(string message, Exception innerException) : base(message, innerException) { }
}

/// <summary>
/// Reads public release metadata from GitHub or GitLab and extracts a portable emulator zip.
/// It only talks to GitHub/GitLab hosts, rejects unsafe archive paths, never runs installers,
/// never elevates and never installs anything without an explicit caller request.
/// </summary>
public sealed class EmulatorReleaseService
{
    private static readonly string[] AllowedDownloadHosts = { "github.com", "gitlab.com" };
    private static readonly string[] AllowedDownloadHostSuffixes = { ".githubusercontent.com", ".gitlab.com" };
    private readonly HttpClient _http;

    public EmulatorReleaseService(HttpClient httpClient)
    {
        _http = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        if (!_http.DefaultRequestHeaders.UserAgent.Any())
            _http.DefaultRequestHeaders.UserAgent.ParseAdd("Arcadia-Frontend/1.0");
    }

    /// <summary>Checks that a URL points to an https GitHub or GitLab host.</summary>
    public static bool IsTrustedDownloadUrl(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri)) return false;
        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return false;
        string host = uri.Host.ToLowerInvariant();
        return AllowedDownloadHosts.Any(allowed => host.Equals(allowed, StringComparison.Ordinal)) ||
               AllowedDownloadHostSuffixes.Any(suffix => host.EndsWith(suffix, StringComparison.Ordinal));
    }

    /// <summary>
    /// Finds the newest Windows x64 zip asset for an entry. Sources are tried in order, so a
    /// GitHub failure can fall back to a GitLab mirror (or the other way around).
    /// </summary>
    public async Task<EmulatorReleaseAsset> FindLatestWindowsReleaseAsync(EmulatorDownloadEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.Sources.Length == 0)
            throw new EmulatorReleaseException($"No release source is configured for {entry.Name}.");

        var errors = new List<string>();
        foreach (var source in entry.Sources)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string label = $"{source.Host} {source.Project}";
            try
            {
                var asset = source.Host == EmulatorReleaseHost.GitHub
                    ? await FindOnGitHubAsync(entry, source, cancellationToken)
                    : await FindOnGitLabAsync(entry, source, cancellationToken);
                if (asset != null) return asset;
                errors.Add($"{label}: no Windows x64 zip asset found in recent releases.");
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or JsonException or EmulatorReleaseException)
            {
                errors.Add($"{label}: {ex.Message}");
            }
        }

        throw new EmulatorReleaseException(
            $"Could not find a Windows x64 download for {entry.Name}. {string.Join(" ", errors)}");
    }

    private async Task<EmulatorReleaseAsset?> FindOnGitHubAsync(EmulatorDownloadEntry entry, EmulatorReleaseSource source, CancellationToken cancellationToken)
    {
        string url = $"https://api.github.com/repos/{source.Project}/releases?per_page=10";
        using var response = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new EmulatorReleaseException($"release lookup failed with HTTP {(int)response.StatusCode}.");
        string json = await response.Content.ReadAsStringAsync(cancellationToken);
        var releases = JArray.Parse(json);

        // Prefer stable releases. Only look at prereleases when no stable release has a matching asset.
        var ordered = releases.OfType<JObject>()
            .Where(release => release.Value<bool?>("draft") != true)
            .OrderBy(release => release.Value<bool?>("prerelease") == true ? 1 : 0);

        foreach (var release in ordered)
        {
            string tag = release.Value<string>("tag_name") ?? string.Empty;
            string releasePage = release.Value<string>("html_url") ?? string.Empty;
            DateTimeOffset? published = ParseDate(release.Value<string>("published_at"));
            foreach (var asset in (release["assets"] as JArray ?? new JArray()).OfType<JObject>())
            {
                string name = asset.Value<string>("name") ?? string.Empty;
                string downloadUrl = asset.Value<string>("browser_download_url") ?? string.Empty;
                if (!entry.MatchesWindowsAsset(name)) continue;
                if (!IsTrustedDownloadUrl(downloadUrl)) continue;
                return new EmulatorReleaseAsset
                {
                    EmulatorId = entry.Id,
                    EmulatorName = entry.Name,
                    Host = EmulatorReleaseHost.GitHub,
                    Project = source.Project,
                    IsMirror = source.IsMirror,
                    Version = tag,
                    AssetName = name,
                    DownloadUrl = downloadUrl,
                    SizeBytes = asset.Value<long?>("size") ?? 0,
                    PublishedAt = published,
                    ReleasePageUrl = releasePage
                };
            }
        }
        return null;
    }

    private async Task<EmulatorReleaseAsset?> FindOnGitLabAsync(EmulatorDownloadEntry entry, EmulatorReleaseSource source, CancellationToken cancellationToken)
    {
        string project = Uri.EscapeDataString(source.Project);
        string url = $"https://gitlab.com/api/v4/projects/{project}/releases?per_page=10";
        using var response = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new EmulatorReleaseException($"release lookup failed with HTTP {(int)response.StatusCode}.");
        string json = await response.Content.ReadAsStringAsync(cancellationToken);
        var releases = JArray.Parse(json);

        foreach (var release in releases.OfType<JObject>())
        {
            string tag = release.Value<string>("tag_name") ?? string.Empty;
            DateTimeOffset? releasedAt = ParseDate(release.Value<string>("released_at") ?? release.Value<string>("created_at"));
            string releasePage = release["_links"]?.Value<string>("self") ?? string.Empty;
            var links = release["assets"]?["links"] as JArray ?? new JArray();
            foreach (var link in links.OfType<JObject>())
            {
                string name = link.Value<string>("name") ?? string.Empty;
                string downloadUrl = link.Value<string>("direct_asset_url")
                    ?? link.Value<string>("url") ?? string.Empty;
                if (!entry.MatchesWindowsAsset(name)) continue;
                if (!IsTrustedDownloadUrl(downloadUrl)) continue;
                return new EmulatorReleaseAsset
                {
                    EmulatorId = entry.Id,
                    EmulatorName = entry.Name,
                    Host = EmulatorReleaseHost.GitLab,
                    Project = source.Project,
                    IsMirror = source.IsMirror,
                    Version = tag,
                    AssetName = name,
                    DownloadUrl = downloadUrl,
                    SizeBytes = link.Value<long?>("size") ?? 0,
                    PublishedAt = releasedAt,
                    ReleasePageUrl = releasePage
                };
            }
        }
        return null;
    }

    /// <summary>
    /// Downloads the selected zip into a staging folder, checks every archive path, extracts it and
    /// copies the files into destinationRoot/InstallFolderName. It does not run the executable.
    /// </summary>
    public async Task<EmulatorInstallResult> DownloadAndInstallAsync(EmulatorDownloadEntry entry,
        EmulatorReleaseAsset asset, string destinationRoot, IProgress<EmulatorDownloadProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(asset);
        if (string.IsNullOrWhiteSpace(destinationRoot))
            throw new ArgumentException("A destination folder is required.", nameof(destinationRoot));
        if (!IsTrustedDownloadUrl(asset.DownloadUrl))
            throw new EmulatorReleaseException("The download URL is not an allowed GitHub or GitLab https address.");

        string root = Path.GetFullPath(destinationRoot);
        Directory.CreateDirectory(root);
        string staging = Path.Combine(root, $".{entry.Id}.staging-{Guid.NewGuid():N}");
        Directory.CreateDirectory(staging);
        try
        {
            string zipPath = Path.Combine(staging, "package.zip");
            long received = 0;
            long? totalBytes;
            using (var response = await _http.GetAsync(new Uri(asset.DownloadUrl), HttpCompletionOption.ResponseHeadersRead, cancellationToken))
            {
                response.EnsureSuccessStatusCode();
                totalBytes = response.Content.Headers.ContentLength ?? (asset.SizeBytes > 0 ? asset.SizeBytes : null);
                await using var input = await response.Content.ReadAsStreamAsync(cancellationToken);
                await using var output = new FileStream(zipPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true);
                byte[] buffer = new byte[81920];
                int read;
                progress?.Report(new EmulatorDownloadProgress { BytesReceived = 0, TotalBytes = totalBytes });
                while ((read = await input.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken)) > 0)
                {
                    await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                    received += read;
                    progress?.Report(new EmulatorDownloadProgress { BytesReceived = received, TotalBytes = totalBytes });
                }
            }

            if (asset.SizeBytes > 0 && received != asset.SizeBytes)
                throw new EmulatorReleaseException(
                    $"The download size ({received} bytes) did not match the release asset size ({asset.SizeBytes} bytes).");

            string extractDirectory = Path.Combine(staging, "extracted");
            Directory.CreateDirectory(extractDirectory);
            ExtractZipSafely(zipPath, extractDirectory, cancellationToken);

            // Many emulator zips wrap all files in one top-level folder. Flatten that folder so
            // the install directory does not repeat the emulator name twice.
            string sourceRoot = ResolveSingleRootFolder(extractDirectory);
            string? executable = FindExecutable(entry, sourceRoot);
            if (executable == null)
                throw new EmulatorReleaseException(
                    $"{entry.Name} was downloaded, but {asset.AssetName} did not contain a recognized executable.");

            string folderName = string.IsNullOrWhiteSpace(entry.InstallFolderName) ? entry.Id : entry.InstallFolderName;
            string installDirectory = Path.Combine(root, folderName);
            Directory.CreateDirectory(installDirectory);
            CopyTree(sourceRoot, installDirectory, cancellationToken);
            string relativeExecutable = Path.GetRelativePath(sourceRoot, executable);
            string finalExecutable = Path.Combine(installDirectory, relativeExecutable);

            return new EmulatorInstallResult
            {
                EmulatorId = entry.Id,
                EmulatorName = entry.Name,
                Version = asset.Version,
                AssetName = asset.AssetName,
                DownloadUrl = asset.DownloadUrl,
                SourceHost = asset.Host,
                InstallDirectory = installDirectory,
                ExecutablePath = finalExecutable
            };
        }
        finally
        {
            try { if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true); }
            catch { /* best-effort cleanup of the staging folder only */ }
        }
    }

    private static void ExtractZipSafely(string zipPath, string extractDirectory, CancellationToken cancellationToken)
    {
        string destinationRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(extractDirectory));
        string prefix = destinationRoot + Path.DirectorySeparatorChar;
        using var archive = ZipFile.OpenRead(zipPath);
        foreach (var zipEntry in archive.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string name = zipEntry.FullName.Replace('\\', '/');
            if (name.EndsWith("/", StringComparison.Ordinal)) continue;
            string target = Path.GetFullPath(Path.Combine(destinationRoot, name));
            if (!target.StartsWith(prefix, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                throw new EmulatorReleaseException($"The archive contains an unsafe path: {zipEntry.FullName}");
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            zipEntry.ExtractToFile(target, overwrite: true);
        }
    }

    private static string ResolveSingleRootFolder(string extractDirectory)
    {
        var directories = Directory.GetDirectories(extractDirectory);
        return Directory.GetFiles(extractDirectory).Length == 0 && directories.Length == 1
            ? directories[0]
            : extractDirectory;
    }

    private static void CopyTree(string sourceDirectory, string destinationDirectory, CancellationToken cancellationToken)
    {
        foreach (string sourceFile in Directory.EnumerateFiles(sourceDirectory, "*", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            string relative = Path.GetRelativePath(sourceDirectory, sourceFile);
            string destination = Path.Combine(destinationDirectory, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(sourceFile, destination, overwrite: true);
        }
    }

    private static string? FindExecutable(EmulatorDownloadEntry entry, string extractDirectory)
    {
        var executables = Directory.EnumerateFiles(extractDirectory, "*.exe", SearchOption.AllDirectories)
            .OrderBy(path => Path.GetRelativePath(extractDirectory, path).Count(c => c == Path.DirectorySeparatorChar))
            .ThenBy(path => path, StringComparer.OrdinalIgnoreCase)
            .ToList();
        foreach (string name in entry.ExecutableNames)
        {
            string? match = executables.FirstOrDefault(path =>
                string.Equals(Path.GetFileName(path), name, StringComparison.OrdinalIgnoreCase));
            if (match != null) return match;
        }
        if (!string.IsNullOrWhiteSpace(entry.ExecutableHint))
        {
            return executables.FirstOrDefault(path =>
                Path.GetFileNameWithoutExtension(path).Contains(entry.ExecutableHint, StringComparison.OrdinalIgnoreCase));
        }
        return null;
    }

    private static DateTimeOffset? ParseDate(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        return DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset parsed)
            ? parsed
            : null;
    }
}
