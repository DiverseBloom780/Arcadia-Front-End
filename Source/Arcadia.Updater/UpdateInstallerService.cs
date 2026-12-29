using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Arcadia.Updater;

public sealed class UpdateDownloadResult
{
    public bool Success { get; init; }
    public string InstallerPath { get; init; } = string.Empty;
    public string? ErrorMessage { get; init; }
}

/// <summary>
/// Downloads an Arcadia setup executable from a GitHub release and verifies its SHA-256 checksum.
/// The installer is never started without a valid trusted URL and a matching checksum.
/// </summary>
public sealed class UpdateInstallerService
{
    private static readonly string[] TrustedHosts =
    {
        "github.com", "www.github.com", "api.github.com", "objects.githubusercontent.com", "release-assets.githubusercontent.com"
    };

    private readonly HttpClient _http;
    private readonly string? _token;

    public UpdateInstallerService(HttpClient? httpClient = null, string? token = null)
    {
        _http = httpClient ?? new HttpClient(new HttpClientHandler { AllowAutoRedirect = true });
        _token = string.IsNullOrWhiteSpace(token) ? null : token.Trim();
    }

    public static bool IsTrustedDownloadUrl(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri)) return false;
        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return false;
        return TrustedHosts.Any(host => string.Equals(uri.Host, host, StringComparison.OrdinalIgnoreCase));
    }

    public static string GetDefaultDownloadDirectory() => Path.Combine(Path.GetTempPath(), "ArcadiaUpdate");

    public static string BuildInstallerArguments(int waitForProcessId, bool relaunch)
    {
        string arguments = $"--silent --wait-for {waitForProcessId}";
        return relaunch ? arguments + " --relaunch" : arguments;
    }

    public async Task<UpdateDownloadResult> DownloadAsync(UpdateInfo update, string destinationDirectory, IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        if (!IsTrustedDownloadUrl(update.InstallerUrl))
            return Failure("The update has no installer from a trusted GitHub address.");
        if (!IsTrustedDownloadUrl(update.ChecksumUrl))
            return Failure("The update has no checksum file. Arcadia will not install it automatically.");
        if (string.IsNullOrWhiteSpace(destinationDirectory))
            return Failure("The update download folder is not valid.");

        string targetPath = Path.Combine(destinationDirectory, "ArcadiaSetup-" + SanitizeVersion(update.Version) + ".exe");
        string temporaryPath = targetPath + ".part";
        try
        {
            Directory.CreateDirectory(destinationDirectory);
            string? expectedHash = await ReadExpectedSha256Async(update.ChecksumUrl, cancellationToken);
            if (expectedHash == null)
                return Failure("The update checksum file does not contain a valid SHA-256 hash.");

            using (HttpRequestMessage request = CreateRequest(update.InstallerUrl))
            using (HttpResponseMessage response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken))
            {
                if (!response.IsSuccessStatusCode)
                    return Failure($"The update download failed ({(int)response.StatusCode}).");
                long? totalBytes = response.Content.Headers.ContentLength ?? (update.InstallerSizeBytes > 0 ? update.InstallerSizeBytes : null);
                await using Stream source = await response.Content.ReadAsStreamAsync(cancellationToken);
                await using var destination = new FileStream(temporaryPath, FileMode.Create, FileAccess.Write, FileShare.None);
                byte[] buffer = new byte[81920];
                long received = 0;
                int read;
                while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                    received += read;
                    if (totalBytes is > 0) progress?.Report(Math.Clamp((double)received / totalBytes.Value, 0.0, 1.0));
                }
                await destination.FlushAsync(cancellationToken);
            }

            string actualHash = await ComputeSha256Async(temporaryPath, cancellationToken);
            if (!string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
            {
                TryDelete(temporaryPath);
                return Failure("The update file checksum does not match. Arcadia cancelled the install.");
            }
            File.Move(temporaryPath, targetPath, overwrite: true);
            progress?.Report(1.0);
            return new UpdateDownloadResult { Success = true, InstallerPath = targetPath };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            TryDelete(temporaryPath);
            throw;
        }
        catch (Exception ex)
        {
            TryDelete(temporaryPath);
            return Failure($"The update download failed: {ex.Message}");
        }
    }

    public Process? StartInstaller(string installerPath, int waitForProcessId, bool relaunch)
    {
        if (string.IsNullOrWhiteSpace(installerPath) || !File.Exists(installerPath))
            throw new FileNotFoundException("The update installer was not found.", installerPath);
        var startInfo = new ProcessStartInfo
        {
            FileName = installerPath,
            Arguments = BuildInstallerArguments(waitForProcessId, relaunch),
            WorkingDirectory = Path.GetDirectoryName(installerPath) ?? string.Empty,
            UseShellExecute = false
        };
        return Process.Start(startInfo);
    }

    public static async Task<string> ComputeSha256Async(string filePath, CancellationToken cancellationToken = default)
    {
        await using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        byte[] hash = await SHA256.HashDataAsync(stream, cancellationToken);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private async Task<string?> ReadExpectedSha256Async(string checksumUrl, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = CreateRequest(checksumUrl);
        using HttpResponseMessage response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException($"The update checksum download failed ({(int)response.StatusCode}).");
        string text = await response.Content.ReadAsStringAsync(cancellationToken);
        Match match = Regex.Match(text.Trim(), @"^(?:sha256:)?([0-9a-fA-F]{64})(\s|$)", RegexOptions.Multiline);
        return match.Success ? match.Groups[1].Value.ToLowerInvariant() : null;
    }

    private HttpRequestMessage CreateRequest(string url)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("Arcadia-Updater", "1.0"));
        if (Uri.TryCreate(url, UriKind.Absolute, out Uri? uri))
        {
            bool apiHost = string.Equals(uri.Host, "api.github.com", StringComparison.OrdinalIgnoreCase);
            if (apiHost)
            {
                // Release asset API URLs return the file only with this media type, then redirect to a signed download.
                request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/octet-stream"));
            }
            if (_token != null && (apiHost ||
                string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(uri.Host, "www.github.com", StringComparison.OrdinalIgnoreCase)))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
            }
        }
        return request;
    }

    private static string SanitizeVersion(string version)
    {
        string value = (version ?? string.Empty).Trim();
        if (value.StartsWith("v", StringComparison.OrdinalIgnoreCase)) value = value[1..];
        string sanitized = Regex.Replace(value, @"[^0-9A-Za-z._-]", "-").Trim('-', '.');
        return sanitized.Length == 0 ? "update" : sanitized;
    }

    private static UpdateDownloadResult Failure(string message) => new() { Success = false, ErrorMessage = message };

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }
}
