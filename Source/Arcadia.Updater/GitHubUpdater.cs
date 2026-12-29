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

public sealed class ReleaseData
{
    public string TagName { get; init; } = string.Empty;
    public string Body { get; init; } = string.Empty;
    public string DownloadUrl { get; init; } = string.Empty;
    public DateTimeOffset? PublishedAt { get; init; }
}

public interface IReleaseProvider
{
    Task<IReadOnlyList<ReleaseData>> GetReleasesAsync(string owner, string repository, CancellationToken cancellationToken = default);
}

internal sealed class OctokitReleaseProvider : IReleaseProvider
{
    private readonly GitHubClient _client = new(new ProductHeaderValue("Arcadia-Launcher"));
    public async Task<IReadOnlyList<ReleaseData>> GetReleasesAsync(string owner, string repository, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var releases = await _client.Repository.Release.GetAll(owner, repository);
        cancellationToken.ThrowIfCancellationRequested();
        return releases.Select(release => new ReleaseData
        {
            TagName = release.TagName,
            Body = release.Body ?? string.Empty,
            DownloadUrl = release.Assets.Count > 0 ? release.Assets[0].BrowserDownloadUrl : release.HtmlUrl,
            PublishedAt = release.PublishedAt
        }).ToArray();
    }
}

public sealed class GitHubUpdater
{
    private readonly IReleaseProvider _provider;
    private readonly string _owner;
    private readonly string _repository;
    private readonly string _currentVersion;

    public GitHubUpdater(string owner, string repository, string currentVersion, IReleaseProvider? provider = null)
    { _owner = owner; _repository = repository; _currentVersion = currentVersion; _provider = provider ?? new OctokitReleaseProvider(); }

    public async Task<UpdateCheckResult> CheckForUpdatesAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            var releases = await _provider.GetReleasesAsync(_owner, _repository, cancellationToken);
            var latest = releases.FirstOrDefault();
            if (latest == null || !IsNewerThanCurrent(latest.TagName))
                return new UpdateCheckResult { Status = UpdateCheckStatus.UpToDate };
            return new UpdateCheckResult
            {
                Status = UpdateCheckStatus.UpdateAvailable,
                Update = new UpdateInfo { Version = latest.TagName, ReleaseNotes = latest.Body, DownloadUrl = latest.DownloadUrl,
                    PublishedAt = latest.PublishedAt ?? DateTimeOffset.Now }
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            return new UpdateCheckResult { Status = UpdateCheckStatus.Failed, ErrorMessage = ex.Message };
        }
    }

    private bool IsNewerThanCurrent(string latestVersion)
    {
        if (string.IsNullOrWhiteSpace(_currentVersion)) return true;
        try { return new Version(latestVersion.TrimStart('v')) > new Version(_currentVersion.TrimStart('v')); }
        catch { return string.Compare(latestVersion, _currentVersion, StringComparison.OrdinalIgnoreCase) > 0; }
    }
}

public class UpdateInfo
{
    public string Version { get; set; } = string.Empty;
    public string ReleaseNotes { get; set; } = string.Empty;
    public string DownloadUrl { get; set; } = string.Empty;
    public DateTimeOffset PublishedAt { get; set; }
}
