using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Octokit;

namespace Arcadia.Updater;

public enum UpdateCheckStatus { UpdateAvailable, UpToDate, Failed }

public sealed class UpdateCheckResult
{
    public UpdateCheckStatus Status { get; init; }
    public UpdateInfo? Update { get; init; }
    public string? ErrorMessage { get; init; }
}

public sealed class ReleaseAssetData
{
    public string Name { get; init; } = string.Empty;
    public string DownloadUrl { get; init; } = string.Empty;
    /// <summary>GitHub API asset URL. Works for private repositories with a token and redirects to a signed download.</summary>
    public string ApiUrl { get; init; } = string.Empty;
    public long Size { get; init; }

    /// <summary>Uses the API asset URL when it is trusted; otherwise falls back to the browser download URL.</summary>
    public string EffectiveDownloadUrl =>
        UpdateInstallerService.IsTrustedDownloadUrl(ApiUrl) ? ApiUrl : DownloadUrl;
}

public sealed class ReleaseData
{
    public string TagName { get; init; } = string.Empty;
    public string Body { get; init; } = string.Empty;
    public string DownloadUrl { get; init; } = string.Empty;
    public string HtmlUrl { get; init; } = string.Empty;
    public DateTimeOffset? PublishedAt { get; init; }
    public IReadOnlyList<ReleaseAssetData> Assets { get; init; } = Array.Empty<ReleaseAssetData>();
}

public interface IReleaseProvider
{
    Task<IReadOnlyList<ReleaseData>> GetReleasesAsync(string owner, string repository, CancellationToken cancellationToken = default);
}

internal sealed class OctokitReleaseProvider : IReleaseProvider
{
    private readonly GitHubClient _client = new(new ProductHeaderValue("Arcadia-Launcher"));

    public OctokitReleaseProvider(string? token = null)
    {
        if (!string.IsNullOrWhiteSpace(token)) _client.Credentials = new Credentials(token.Trim());
    }

    public async Task<IReadOnlyList<ReleaseData>> GetReleasesAsync(string owner, string repository, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        IReadOnlyList<Release> releases;
        try
        {
            releases = await _client.Repository.Release.GetAll(owner, repository);
        }
        catch (NotFoundException ex)
        {
            throw new InvalidOperationException("The GitHub repository was not found or is private. Add a GitHub token in Settings or make the repository public.", ex);
        }
        cancellationToken.ThrowIfCancellationRequested();
        return releases.Select(release => new ReleaseData
        {
            TagName = release.TagName,
            Body = release.Body ?? string.Empty,
            DownloadUrl = release.Assets.Count > 0 ? release.Assets[0].BrowserDownloadUrl : release.HtmlUrl,
            HtmlUrl = release.HtmlUrl,
            PublishedAt = release.PublishedAt,
            Assets = release.Assets.Select(asset => new ReleaseAssetData
            {
                Name = asset.Name,
                DownloadUrl = asset.BrowserDownloadUrl,
                ApiUrl = asset.Url,
                Size = Convert.ToInt64(asset.Size)
            }).ToArray()
        }).ToArray();
    }
}

public sealed class GitHubUpdater
{
    private readonly IReleaseProvider _provider;
    private readonly string _owner;
    private readonly string _repository;
    private readonly string _currentVersion;

    public GitHubUpdater(string owner, string repository, string currentVersion, IReleaseProvider? provider = null, string? token = null)
    {
        _owner = owner;
        _repository = repository;
        _currentVersion = currentVersion;
        _provider = provider ?? new OctokitReleaseProvider(token);
    }

    public async Task<UpdateCheckResult> CheckForUpdatesAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            var releases = await _provider.GetReleasesAsync(_owner, _repository, cancellationToken);
            var latest = releases.FirstOrDefault(release => !string.IsNullOrWhiteSpace(release.TagName));
            if (latest == null || !IsNewerThanCurrent(latest.TagName))
                return new UpdateCheckResult { Status = UpdateCheckStatus.UpToDate };
            ReleaseAssetData? installer = SelectInstallerAsset(latest);
            ReleaseAssetData? checksum = installer == null ? null : SelectChecksumAsset(latest, installer);
            return new UpdateCheckResult
            {
                Status = UpdateCheckStatus.UpdateAvailable,
                Update = new UpdateInfo
                {
                    Version = latest.TagName,
                    ReleaseNotes = latest.Body,
                    DownloadUrl = installer?.EffectiveDownloadUrl ?? (string.IsNullOrWhiteSpace(latest.HtmlUrl) ? latest.DownloadUrl : latest.HtmlUrl),
                    PublishedAt = latest.PublishedAt ?? DateTimeOffset.Now,
                    InstallerUrl = installer?.EffectiveDownloadUrl ?? string.Empty,
                    InstallerName = installer?.Name ?? string.Empty,
                    InstallerSizeBytes = installer?.Size ?? 0,
                    ChecksumUrl = checksum?.EffectiveDownloadUrl ?? string.Empty
                }
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            return new UpdateCheckResult { Status = UpdateCheckStatus.Failed, ErrorMessage = ex.Message };
        }
    }

    public static ReleaseAssetData? SelectInstallerAsset(ReleaseData release)
    {
        var executables = (release.Assets ?? Array.Empty<ReleaseAssetData>())
            .Where(asset => !string.IsNullOrWhiteSpace(asset.Name) &&
                            asset.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
                            UpdateInstallerService.IsTrustedDownloadUrl(asset.EffectiveDownloadUrl))
            .ToArray();
        return executables.FirstOrDefault(asset => asset.Name.StartsWith("ArcadiaSetup", StringComparison.OrdinalIgnoreCase))
               ?? executables.FirstOrDefault();
    }

    public static ReleaseAssetData? SelectChecksumAsset(ReleaseData release, ReleaseAssetData installer) =>
        (release.Assets ?? Array.Empty<ReleaseAssetData>()).FirstOrDefault(asset =>
            string.Equals(asset.Name, installer.Name + ".sha256", StringComparison.OrdinalIgnoreCase) &&
            UpdateInstallerService.IsTrustedDownloadUrl(asset.EffectiveDownloadUrl));

    private bool IsNewerThanCurrent(string latestVersion)
    {
        if (string.IsNullOrWhiteSpace(_currentVersion)) return true;
        try { return new Version(latestVersion.TrimStart('v', 'V')) > new Version(_currentVersion.TrimStart('v', 'V')); }
        catch { return string.Compare(latestVersion, _currentVersion, StringComparison.OrdinalIgnoreCase) > 0; }
    }
}

public class UpdateInfo
{
    public string Version { get; set; } = string.Empty;
    public string ReleaseNotes { get; set; } = string.Empty;
    public string DownloadUrl { get; set; } = string.Empty;
    public DateTimeOffset PublishedAt { get; set; }
    public string InstallerUrl { get; set; } = string.Empty;
    public string InstallerName { get; set; } = string.Empty;
    public long InstallerSizeBytes { get; set; }
    public string ChecksumUrl { get; set; } = string.Empty;

    public bool HasInstaller => !string.IsNullOrWhiteSpace(InstallerUrl) && !string.IsNullOrWhiteSpace(ChecksumUrl);
}
