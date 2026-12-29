using System;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Arcadia.Core.Services;

namespace Arcadia.Media
{
    public class ImageCacheManager
    {
        private readonly HttpClient _client;
        private readonly ApplicationDataPaths _dataPaths;
        private readonly string _cacheDirectory;
        public string CacheDirectory => _cacheDirectory;

        public ImageCacheManager(ApplicationDataPaths dataPaths, HttpClient? httpClient = null)
        {
            _dataPaths = dataPaths ?? throw new ArgumentNullException(nameof(dataPaths));
            _dataPaths.ValidateIsolation();
            _cacheDirectory = Path.Combine(_dataPaths.MediaDirectory, "BoxArt");
            _client = httpClient ?? CreateClient();
        }

        public async Task<string> DownloadAndCacheImageAsync(string gameId, string imageUrl, CancellationToken cancellationToken = default)
            => await DownloadAndCacheMediaAsync(gameId, imageUrl, "BoxArt", cancellationToken);

        public async Task<string> DownloadAndCacheMediaAsync(string gameId, string mediaUrl, string mediaType, CancellationToken cancellationToken = default)
            => await DownloadAndCacheMediaCoreAsync(gameId, mediaUrl, mediaType, allowLinkFollow: true, cancellationToken);

        private async Task<string> DownloadAndCacheMediaCoreAsync(string gameId, string mediaUrl, string mediaType, bool allowLinkFollow, CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(mediaUrl))
                return string.Empty;

            _dataPaths.ValidateIsolation();

            var uri = new Uri(mediaUrl);
            string extension = Path.GetExtension(uri.LocalPath);
            if (string.IsNullOrWhiteSpace(extension) || extension.Length > 5)
                extension = mediaType.Equals("Video", StringComparison.OrdinalIgnoreCase) ? ".mp4" : ".jpg";
            else if (!mediaType.Equals("Video", StringComparison.OrdinalIgnoreCase) && !IsImageExtension(extension))
                extension = ".jpg";

            var directory = Path.Combine(Path.GetDirectoryName(_cacheDirectory)!, mediaType);
            Directory.CreateDirectory(_cacheDirectory);
            Directory.CreateDirectory(directory);
            string safeId = gameId;
            foreach (char invalid in Path.GetInvalidFileNameChars()) safeId = safeId.Replace(invalid, '_');
            var fileName = $"{safeId}_{mediaType.ToLowerInvariant()}{extension.ToLowerInvariant()}";
            var localPath = Path.Combine(directory, fileName);
            if (File.Exists(localPath)) return localPath;

            var temporaryPath = localPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using var response = await _client.GetAsync(mediaUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
                response.EnsureSuccessStatusCode();
                string? mediaTypeHeader = response.Content.Headers.ContentType?.MediaType;
                if (mediaTypeHeader != null && mediaTypeHeader.StartsWith("text/", StringComparison.OrdinalIgnoreCase))
                {
                    // raw.githubusercontent.com returns a git symlink as the short target file name.
                    string linkText = (await response.Content.ReadAsStringAsync(cancellationToken)).Trim();
                    if (allowLinkFollow && IsSafePngLink(linkText))
                    {
                        string targetUrl = new Uri(new Uri(mediaUrl), Uri.EscapeDataString(linkText)).ToString();
                        return await DownloadAndCacheMediaCoreAsync(gameId, targetUrl, mediaType, allowLinkFollow: false, cancellationToken);
                    }
                    throw new IOException($"Media source returned text instead of media: {mediaUrl}");
                }
                await using (var output = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true))
                    await response.Content.CopyToAsync(output, cancellationToken);
                if (new FileInfo(temporaryPath).Length == 0) throw new IOException($"Media source returned an empty file: {mediaUrl}");
                try { File.Move(temporaryPath, localPath); }
                catch (IOException) when (File.Exists(localPath)) { File.Delete(temporaryPath); }
                return localPath;
            }
            finally
            {
                if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
            }
        }

        private static bool IsSafePngLink(string text)
        {
            if (text.Length <= 4 || text.Length > 260 || !text.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) return false;
            return text.IndexOf('/') < 0 && text.IndexOf('\\') < 0 && text.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
        }

        private static bool IsImageExtension(string extension) =>
            extension.Equals(".png", StringComparison.OrdinalIgnoreCase) ||
            extension.Equals(".jpg", StringComparison.OrdinalIgnoreCase) ||
            extension.Equals(".jpeg", StringComparison.OrdinalIgnoreCase) ||
            extension.Equals(".bmp", StringComparison.OrdinalIgnoreCase) ||
            extension.Equals(".gif", StringComparison.OrdinalIgnoreCase) ||
            extension.Equals(".webp", StringComparison.OrdinalIgnoreCase);

        private static HttpClient CreateClient()
        {
            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Arcadia/1.0");
            return client;
        }
    }
}
