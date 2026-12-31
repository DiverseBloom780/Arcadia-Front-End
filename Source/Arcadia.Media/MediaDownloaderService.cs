using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Arcadia.Core.Models;
using Arcadia.Core.Services;
using Newtonsoft.Json.Linq;

namespace Arcadia.Media
{
    /// <summary>Result of one manual or background artwork download for a single game.</summary>
    public sealed class MediaDownloadOutcome
    {
        public List<string> Downloaded { get; } = new();
        public List<string> ChangedColumns { get; } = new();
        public List<string> Providers { get; } = new();
        public List<string> Errors { get; } = new();
        public bool Updated => ChangedColumns.Count > 0;
        public string Message { get; set; } = string.Empty;
    }

    public class MediaDownloaderService
    {
        private static readonly string[] AllowedVideoExtensions = { ".mp4", ".m4v", ".wmv", ".avi", ".mkv", ".webm", ".mov" };
        private readonly HttpClient _client;
        private readonly ImageCacheManager _cacheManager;
        private readonly MediaSettings _settings;
        private readonly ApplicationDataPaths _dataPaths;

        public MediaDownloaderService(ApplicationDataPaths dataPaths, MediaSettings? settings = null, HttpClient? httpClient = null)
        {
            _dataPaths = dataPaths ?? throw new ArgumentNullException(nameof(dataPaths));
            _settings = settings ?? new MediaSettings();
            _client = httpClient ?? CreateClient();
            _cacheManager = new ImageCacheManager(dataPaths, _client);
        }

        /// <summary>Downloads missing media; returns true when at least one reference changed.</summary>
        public async Task<bool> DownloadMetadataAsync(Game game, CancellationToken cancellationToken = default)
        {
            var outcome = await DownloadArtworkAsync(game, cancellationToken);
            return outcome.Updated;
        }

        /// <summary>
        /// Downloads missing box art, fan art, logos and video themes for one title. Existing files are never
        /// overwritten. Steam, GOG, Steam microtrailers and libretro thumbnails need no credentials; ScreenScraper is optional.
        /// </summary>
        public async Task<MediaDownloadOutcome> DownloadArtworkAsync(Game game, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(game);
            _dataPaths.ValidateIsolation();
            var outcome = new MediaDownloadOutcome();
            bool needBox = Needs(game, "BoxArtPath", _settings.DownloadBoxArt);
            bool needFan = Needs(game, "FanArtPath", _settings.DownloadFanArt);
            bool needLogo = Needs(game, "LogoPath", _settings.DownloadLogos);
            bool needVideo = Needs(game, "VideoPreviewPath", _settings.DownloadVideoPreview);
            if (!needBox && !needFan && !needLogo && !needVideo)
            {
                outcome.Message = "This title already has all selected artwork.";
                return outcome;
            }

            if (game.LaunchType == LaunchType.Steam && !string.IsNullOrWhiteSpace(game.LauncherId))
                await DownloadSteamMediaAsync(game, outcome, cancellationToken);
            else if (game.LaunchType == LaunchType.GOG && long.TryParse(game.LauncherId, out long gogProductId))
                await DownloadGogMediaAsync(game, gogProductId, outcome, cancellationToken);

            bool remainingImages = Needs(game, "BoxArtPath", _settings.DownloadBoxArt) ||
                                   Needs(game, "FanArtPath", _settings.DownloadFanArt) ||
                                   Needs(game, "LogoPath", _settings.DownloadLogos);
            bool remainingVideo = Needs(game, "VideoPreviewPath", _settings.DownloadVideoPreview);

            if (HasScreenScraperCredentials && (remainingImages || remainingVideo))
                await DownloadScreenScraperMediaAsync(game, outcome, cancellationToken);

            remainingImages = Needs(game, "BoxArtPath", _settings.DownloadBoxArt) ||
                              Needs(game, "FanArtPath", _settings.DownloadFanArt) ||
                              Needs(game, "LogoPath", _settings.DownloadLogos);
            if (remainingImages && LibretroArtworkCatalog.GetRepository(game.Platform) is string repository)
                await DownloadLibretroMediaAsync(game, repository, outcome, cancellationToken);

            if (Needs(game, "VideoPreviewPath", _settings.DownloadVideoPreview))
                await DownloadSteamTrailerAsync(game, outcome, cancellationToken);

            outcome.Message = BuildMessage(game, outcome, needBox, needFan, needLogo, needVideo);
            return outcome;
        }

        /// <summary>
        /// Copies a user-selected video into Arcadia's media folder and returns the stored path.
        /// An existing theme file for the same game is backed up before replacement.
        /// </summary>
        public string ImportLocalVideoTheme(Game game, string sourcePath)
        {
            ArgumentNullException.ThrowIfNull(game);
            _dataPaths.ValidateIsolation();
            if (string.IsNullOrWhiteSpace(sourcePath)) throw new ArgumentException("Choose a video file.", nameof(sourcePath));
            string fullSource = Path.GetFullPath(sourcePath);
            if (!File.Exists(fullSource)) throw new FileNotFoundException("The video file does not exist.", fullSource);
            string extension = Path.GetExtension(fullSource).ToLowerInvariant();
            if (!AllowedVideoExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
                throw new InvalidOperationException("Choose an MP4, M4V, WMV, AVI, MKV, WEBM or MOV video file.");
            if (new FileInfo(fullSource).Length == 0)
                throw new InvalidOperationException("The video file is empty.");

            string directory = Path.Combine(_dataPaths.MediaDirectory, "VideoThemes");
            Directory.CreateDirectory(directory);
            string safeId = new string((game.Id ?? string.Empty).Where(value => char.IsLetterOrDigit(value) || value is '_' or '-').ToArray());
            if (safeId.Length == 0) safeId = "game";
            if (safeId.Length > 80) safeId = safeId[..80];
            string destination = Path.Combine(directory, safeId + extension);
            if (string.Equals(fullSource, destination, StringComparison.OrdinalIgnoreCase)) return destination;

            if (File.Exists(destination))
            {
                string backup = destination + ".bak." + DateTime.UtcNow.ToString("yyyyMMddHHmmssfff");
                File.Copy(destination, backup, overwrite: false);
            }
            string temporaryPath = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.Copy(fullSource, temporaryPath, overwrite: false);
                File.Move(temporaryPath, destination, overwrite: true);
                return destination;
            }
            finally
            {
                if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
            }
        }

        public static bool IsSupportedVideoFile(string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            return AllowedVideoExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);
        }

        private async Task DownloadSteamMediaAsync(Game game, MediaDownloadOutcome outcome, CancellationToken cancellationToken)
        {
            string id = game.LauncherId;
            if (Needs(game, "BoxArtPath", _settings.DownloadBoxArt))
            {
                string? box = await TryDownloadFirstAsync(game, outcome, "BoxArt", cancellationToken,
                    $"https://cdn.cloudflare.steamstatic.com/steam/apps/{id}/library_600x900_2x.jpg",
                    $"https://cdn.cloudflare.steamstatic.com/steam/apps/{id}/header.jpg");
                if (Assign(game, outcome, "BoxArtPath", box, "box art")) RecordProvider(outcome, "Steam");
                if (Needs(game, "LogoPath", _settings.DownloadLogos) && Assign(game, outcome, "LogoPath", box, "logo"))
                    RecordProvider(outcome, "Steam");
            }
            if (Needs(game, "FanArtPath", _settings.DownloadFanArt))
            {
                string? fan = await TryDownloadFirstAsync(game, outcome, "FanArt", cancellationToken,
                    $"https://cdn.cloudflare.steamstatic.com/steam/apps/{id}/library_hero.jpg",
                    $"https://cdn.cloudflare.steamstatic.com/steam/apps/{id}/header.jpg");
                if (Assign(game, outcome, "FanArtPath", fan, "fan art")) RecordProvider(outcome, "Steam");
            }
        }

        private async Task DownloadGogMediaAsync(Game game, long productId, MediaDownloadOutcome outcome, CancellationToken cancellationToken)
        {
            try
            {
                using var response = await _client.GetAsync($"https://api.gog.com/products/{productId}", cancellationToken);
                if (!response.IsSuccessStatusCode) return;
                var json = JObject.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
                var images = json["images"];
                if (Needs(game, "BoxArtPath", _settings.DownloadBoxArt))
                {
                    string? box = await TryDownloadFirstAsync(game, outcome, "BoxArt", cancellationToken, FindUrl(images, "boxart", "cover", "vertical", "icon"));
                    if (Assign(game, outcome, "BoxArtPath", box, "box art")) RecordProvider(outcome, "GOG");
                }
                if (Needs(game, "FanArtPath", _settings.DownloadFanArt))
                {
                    string? fan = await TryDownloadFirstAsync(game, outcome, "FanArt", cancellationToken, FindUrl(images, "background", "backdrop", "logo"));
                    if (Assign(game, outcome, "FanArtPath", fan, "fan art")) RecordProvider(outcome, "GOG");
                }
                if (Needs(game, "LogoPath", _settings.DownloadLogos))
                {
                    string? logo = await TryDownloadFirstAsync(game, outcome, "Logo", cancellationToken, FindUrl(images, "logo", "icon"));
                    if (Assign(game, outcome, "LogoPath", logo, "logo")) RecordProvider(outcome, "GOG");
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception ex) { AddError(outcome, "GOG metadata could not be read: " + ex.Message); }
        }

        private async Task DownloadScreenScraperMediaAsync(Game game, MediaDownloadOutcome outcome, CancellationToken cancellationToken)
        {
            string devId = SettingOrEnvironment(_settings.ScreenScraperDeveloperId, "ARCADIA_SCREENSCRAPER_DEVID");
            string devPassword = SettingOrEnvironment(_settings.ScreenScraperDeveloperPassword, "ARCADIA_SCREENSCRAPER_DEVPASSWORD");
            if (string.IsNullOrWhiteSpace(devId) || string.IsNullOrWhiteSpace(devPassword)) return;
            string userName = SettingOrEnvironment(_settings.ScreenScraperUsername, "ARCADIA_SCREENSCRAPER_USER");
            string userPassword = SettingOrEnvironment(_settings.ScreenScraperPassword, "ARCADIA_SCREENSCRAPER_PASSWORD");

            string searchName = LibretroArtworkCatalog.Sanitize(ResolveSearchName(game));
            if (searchName.Length == 0) return;
            string baseQuery = $"devid={Uri.EscapeDataString(devId)}&devpassword={Uri.EscapeDataString(devPassword)}&softname=Arcadia&output=json&romnom={Uri.EscapeDataString(searchName)}";
            if (!string.IsNullOrWhiteSpace(userName))
                baseQuery += $"&ssid={Uri.EscapeDataString(userName)}&sspassword={Uri.EscapeDataString(userPassword)}";
            string? systemId = ScreenscraperSystemId(game.Platform);
            if (systemId != null) baseQuery += $"&systemeid={systemId}";
            string? titleId = GameTitleResolver.FindTitleId(game.RomPath, game.ExecutablePath, game.Title);
            var queries = new List<string>();
            if (titleId != null) queries.Add(baseQuery + $"&serialnum={Uri.EscapeDataString(titleId)}");
            queries.Add(baseQuery);

            try
            {
                foreach (string query in queries)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    using var response = await _client.GetAsync($"https://api.screenscraper.fr/api2/jeuInfos.php?{query}", cancellationToken);
                    if (!response.IsSuccessStatusCode) continue;
                    var json = JObject.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
                    if (json["response"]?["jeu"]?["medias"] is not JArray media || media.Count == 0) continue;
                    await ApplyScreenScraperMediaAsync(game, outcome, media, cancellationToken);
                    return;
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception ex) { AddError(outcome, "ScreenScraper could not be reached: " + ex.Message); }
        }

        private async Task ApplyScreenScraperMediaAsync(Game game, MediaDownloadOutcome outcome, JArray media, CancellationToken cancellationToken)
        {
            foreach (var item in media.OfType<JObject>())
            {
                cancellationToken.ThrowIfCancellationRequested();
                string type = item["type"]?.ToString() ?? string.Empty;
                string? url = item["url"]?.ToString();
                if (string.IsNullOrWhiteSpace(url)) continue;
                if (url.StartsWith("//", StringComparison.Ordinal)) url = "https:" + url;

                if (type.Contains("video", StringComparison.OrdinalIgnoreCase))
                {
                    if (!Needs(game, "VideoPreviewPath", _settings.DownloadVideoPreview)) continue;
                    string? video = await TryDownloadFirstAsync(game, outcome, "Video", cancellationToken, url);
                    if (Assign(game, outcome, "VideoPreviewPath", video, "video theme")) RecordProvider(outcome, "ScreenScraper");
                }
                else if (type.Contains("logo", StringComparison.OrdinalIgnoreCase) || type.Contains("wheel", StringComparison.OrdinalIgnoreCase))
                {
                    if (!Needs(game, "LogoPath", _settings.DownloadLogos)) continue;
                    string? logo = await TryDownloadFirstAsync(game, outcome, "Logo", cancellationToken, url);
                    if (Assign(game, outcome, "LogoPath", logo, "logo")) RecordProvider(outcome, "ScreenScraper");
                }
                else if (type.Contains("fanart", StringComparison.OrdinalIgnoreCase) ||
                         type.Contains("screenshot", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(type, "ss", StringComparison.OrdinalIgnoreCase))
                {
                    if (!Needs(game, "FanArtPath", _settings.DownloadFanArt)) continue;
                    string? fan = await TryDownloadFirstAsync(game, outcome, "FanArt", cancellationToken, url);
                    if (Assign(game, outcome, "FanArtPath", fan, "fan art")) RecordProvider(outcome, "ScreenScraper");
                }
                else if (type.StartsWith("box-2d", StringComparison.OrdinalIgnoreCase) ||
                         type.Contains("boxart", StringComparison.OrdinalIgnoreCase) ||
                         type.Contains("cover", StringComparison.OrdinalIgnoreCase))
                {
                    if (!Needs(game, "BoxArtPath", _settings.DownloadBoxArt)) continue;
                    string? box = await TryDownloadFirstAsync(game, outcome, "BoxArt", cancellationToken, url);
                    if (Assign(game, outcome, "BoxArtPath", box, "box art")) RecordProvider(outcome, "ScreenScraper");
                }
            }
        }

        private async Task DownloadLibretroMediaAsync(Game game, string repository, MediaDownloadOutcome outcome, CancellationToken cancellationToken)
        {
            var names = LibretroArtworkCatalog.BuildNameCandidates(ResolveSearchName(game), game.RomPath);
            if (names.Count == 0) return;
            string[] BuildUrls(string folder) => names.Select(name => LibretroArtworkCatalog.BuildUrl(repository, folder, name)).ToArray();

            if (Needs(game, "BoxArtPath", _settings.DownloadBoxArt))
            {
                string? box = await TryDownloadFirstAsync(game, outcome, "BoxArt", cancellationToken, BuildUrls("Named_Boxarts"));
                if (Assign(game, outcome, "BoxArtPath", box, "box art")) RecordProvider(outcome, "libretro thumbnails");
            }
            if (Needs(game, "FanArtPath", _settings.DownloadFanArt))
            {
                string? fan = await TryDownloadFirstAsync(game, outcome, "FanArt", cancellationToken, BuildUrls("Named_Snaps"));
                if (Assign(game, outcome, "FanArtPath", fan, "fan art")) RecordProvider(outcome, "libretro thumbnails");
            }
            if (Needs(game, "LogoPath", _settings.DownloadLogos))
            {
                string? logo = await TryDownloadFirstAsync(game, outcome, "Logo", cancellationToken, BuildUrls("Named_Logos"));
                if (Assign(game, outcome, "LogoPath", logo, "logo")) RecordProvider(outcome, "libretro thumbnails");
            }
        }

        private async Task<string?> TryDownloadFirstAsync(Game game, MediaDownloadOutcome outcome, string mediaType, CancellationToken cancellationToken, params string?[] urls)
        {
            foreach (string? rawUrl in urls)
            {
                if (string.IsNullOrWhiteSpace(rawUrl)) continue;
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    string path = await _cacheManager.DownloadAndCacheMediaAsync(game.Id, rawUrl, mediaType, cancellationToken);
                    if (!string.IsNullOrWhiteSpace(path) && File.Exists(path)) return path;
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
                catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.NotFound) { /* candidate not available */ }
                catch (Exception ex)
                {
                    // Stop after a real transport/provider failure instead of repeating every candidate.
                    AddError(outcome, $"Could not download {mediaType}: {ex.Message}");
                    break;
                }
            }
            return null;
        }

        private static void AddError(MediaDownloadOutcome outcome, string message)
        {
            if (outcome.Errors.Count >= 5 || outcome.Errors.Contains(message)) return;
            outcome.Errors.Add(message);
        }

        private string BuildMessage(Game game, MediaDownloadOutcome outcome, bool needBox, bool needFan, bool needLogo, bool needVideo)
        {
            if (outcome.Updated)
                return "Downloaded " + string.Join(", ", outcome.Downloaded) + ".";
            if (outcome.Errors.Count > 0)
                return "No new artwork downloaded. " + outcome.Errors[0];
            bool needsVideoOnly = !needBox && !needFan && !needLogo && needVideo && Needs(game, "VideoPreviewPath", _settings.DownloadVideoPreview);
            if (needsVideoOnly)
                return "Only the video theme is missing. Free Steam microtrailers are tried when a matching Steam game exists, and ScreenScraper is used when credentials are set. You can also use SET VIDEO THEME to pick a local video.";
            bool hasAnySource = (game.LaunchType == LaunchType.Steam && !string.IsNullOrWhiteSpace(game.LauncherId)) ||
                                game.LaunchType == LaunchType.GOG ||
                                HasScreenScraperCredentials ||
                                LibretroArtworkCatalog.GetRepository(game.Platform) != null;
            return hasAnySource
                ? "No new artwork found for this title. Try another title name or add ScreenScraper credentials in Settings > Media & Artwork."
                : "No artwork source is available for this title. Use SET VIDEO THEME for a local video, or add ScreenScraper credentials in Settings > Media & Artwork.";
        }

        private static string ResolveSearchName(Game game)
        {
            string title = (game.Title ?? string.Empty).Trim();
            if (title.Length > 0 && !IsGenericEbootTitle(title)) return title;
            string? path = GameTitleResolver.IsPlayStationEboot(game.RomPath) ? game.RomPath
                : GameTitleResolver.IsPlayStationEboot(game.ExecutablePath) ? game.ExecutablePath : null;
            if (path != null)
            {
                string resolved = GameTitleResolver.ResolveTitle(path).Trim();
                if (resolved.Length > 0 && !IsGenericEbootTitle(resolved)) return resolved;
            }
            string sourcePath = !string.IsNullOrWhiteSpace(game.RomPath) ? game.RomPath : game.ExecutablePath;
            if (!string.IsNullOrWhiteSpace(sourcePath))
            {
                try
                {
                    string stem = Path.GetFileNameWithoutExtension(sourcePath).Trim();
                    if (stem.Length > 0 && !IsGenericEbootTitle(stem)) return stem;
                }
                catch (ArgumentException) { }
            }
            return title;
        }

        private static bool IsGenericEbootTitle(string value) =>
            value.Equals("eboot", StringComparison.OrdinalIgnoreCase) ||
            value.Equals("eboot.bin", StringComparison.OrdinalIgnoreCase) ||
            value.Equals("eboot.elf", StringComparison.OrdinalIgnoreCase);

        private static string? ScreenscraperSystemId(string? platform)
        {
            if (string.IsNullOrWhiteSpace(platform)) return null;
            string key = new string(platform.Trim().ToLowerInvariant().Where(ch => char.IsLetterOrDigit(ch) || char.IsWhiteSpace(ch)).ToArray());
            key = string.Join(" ", key.Split(' ', StringSplitOptions.RemoveEmptyEntries));
            if (key.StartsWith("sony ", StringComparison.Ordinal)) key = key[5..].Trim();
            return key switch
            {
                "playstation" or "playstation 1" or "ps1" or "psx" or "ps" => "57",
                "playstation 2" or "ps2" => "58",
                "playstation 3" or "ps3" => "59",
                "playstation 4" or "ps4" => "60",
                "playstation 5" or "ps5" => "284",
                "playstation portable" or "psp" or "ps portable" => "61",
                "playstation vita" or "ps vita" or "psvita" or "psv" => "62",
                _ => null
            };
        }

        private async Task DownloadSteamTrailerAsync(Game game, MediaDownloadOutcome outcome, CancellationToken cancellationToken)
        {
            try
            {
                string? appId = null;
                if (game.LaunchType == LaunchType.Steam && !string.IsNullOrWhiteSpace(game.LauncherId))
                {
                    string trimmedId = game.LauncherId.Trim();
                    if (long.TryParse(trimmedId, out _)) appId = trimmedId;
                }
                if (appId == null)
                {
                    string searchName = ResolveSearchName(game);
                    if (searchName.Length == 0 || IsGenericEbootTitle(searchName)) return;
                    appId = await FindSteamAppIdAsync(searchName, cancellationToken);
                }
                if (appId == null) return;
                string? videoUrl = await FindSteamMicrotrailerUrlAsync(appId, cancellationToken);
                if (videoUrl == null) return;
                string? video = await TryDownloadFirstAsync(game, outcome, "Video", cancellationToken, videoUrl);
                if (Assign(game, outcome, "VideoPreviewPath", video, "video theme"))
                    RecordProvider(outcome, "Steam trailer");
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception ex) { AddError(outcome, "Steam trailer could not be reached: " + ex.Message); }
        }

        private async Task<string?> FindSteamAppIdAsync(string gameName, CancellationToken cancellationToken)
        {
            using var response = await _client.GetAsync(
                $"https://store.steampowered.com/api/storesearch/?term={Uri.EscapeDataString(gameName)}&l=english&cc=US", cancellationToken);
            if (!response.IsSuccessStatusCode) return null;
            var json = JObject.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            if (json["items"] is not JArray items) return null;
            string wanted = NormalizeSteamName(gameName);
            if (wanted.Length == 0) return null;
            string? bestId = null;
            int bestScore = 0;
            foreach (var item in items.OfType<JObject>())
            {
                if (!string.Equals(item["type"]?.ToString(), "app", StringComparison.OrdinalIgnoreCase)) continue;
                string candidate = item["name"]?.ToString() ?? string.Empty;
                int score = SteamNameMatchScore(wanted, NormalizeSteamName(candidate));
                if (score <= bestScore) continue;
                string? id = item["id"]?.ToString();
                if (string.IsNullOrWhiteSpace(id) || !long.TryParse(id, out _)) continue;
                bestId = id;
                bestScore = score;
                if (score == 100) break;
            }
            return bestId;
        }

        private async Task<string?> FindSteamMicrotrailerUrlAsync(string appId, CancellationToken cancellationToken)
        {
            var input = new JObject
            {
                ["ids"] = new JArray(new JObject { ["appid"] = long.Parse(appId) }),
                ["context"] = new JObject { ["language"] = "english", ["country_code"] = "US" },
                ["data_request"] = new JObject { ["include_trailers"] = true }
            };
            string url = "https://api.steampowered.com/IStoreBrowseService/GetItems/v1/?input_json=" +
                Uri.EscapeDataString(input.ToString(Newtonsoft.Json.Formatting.None));
            using var response = await _client.GetAsync(url, cancellationToken);
            if (!response.IsSuccessStatusCode) return null;
            var json = JObject.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            if (json["response"]?["store_items"] is not JArray storeItems) return null;
            var trailers = storeItems.OfType<JObject>().FirstOrDefault()?["trailers"] as JObject;
            if (trailers == null) return null;
            foreach (string section in new[] { "highlights", "other_trailers" })
            {
                if (trailers[section] is not JArray list) continue;
                foreach (var trailer in list.OfType<JObject>())
                {
                    if (trailer["microtrailer"] is not JArray files) continue;
                    foreach (var file in files.OfType<JObject>())
                    {
                        if (!string.Equals(file["type"]?.ToString(), "video/mp4", StringComparison.OrdinalIgnoreCase)) continue;
                        string? filename = file["filename"]?.ToString();
                        if (IsSafeSteamMediaPath(filename))
                            return "https://video.akamai.steamstatic.com/store_trailers/" + filename;
                    }
                }
            }
            return null;
        }

        private static bool IsSafeSteamMediaPath(string? filename)
        {
            if (string.IsNullOrWhiteSpace(filename) || filename.Length > 300) return false;
            if (filename.StartsWith("/", StringComparison.Ordinal) || filename.Contains("://", StringComparison.Ordinal)) return false;
            foreach (string segment in filename.Split('/'))
            {
                if (segment.Length == 0 || segment == "." || segment == "..") return false;
                foreach (char character in segment)
                    if (!(char.IsLetterOrDigit(character) || character is '_' or '-' or '.')) return false;
            }
            return true;
        }

        private static string NormalizeSteamName(string? name)
        {
            if (string.IsNullOrWhiteSpace(name)) return string.Empty;
            var builder = new System.Text.StringBuilder(name.Length);
            bool lastWasSpace = true;
            foreach (char raw in name.Trim().ToLowerInvariant())
            {
                if (raw == '&')
                {
                    if (!lastWasSpace) builder.Append(' ');
                    builder.Append("and ");
                    lastWasSpace = true;
                }
                else if (char.IsLetterOrDigit(raw))
                {
                    builder.Append(raw);
                    lastWasSpace = false;
                }
                else if (raw is '\'' or '\u2019')
                {
                    // Possessive and contraction marks do not change game identity.
                }
                else if (char.IsWhiteSpace(raw) || raw is ':' or '-' or '.' or ',' or '!' or '?' or '+' or '/' or '(' or ')' or '[' or ']' or '_')
                {
                    if (!lastWasSpace) { builder.Append(' '); lastWasSpace = true; }
                }
            }
            return builder.ToString().Trim();
        }

        private static int SteamNameMatchScore(string wanted, string candidate)
        {
            if (wanted.Length == 0 || candidate.Length == 0) return 0;
            if (wanted == candidate) return 100;
            string[] editionSuffixes =
            {
                " remastered", " remake", " definitive edition", " complete edition", " deluxe edition",
                " game of the year edition", " directors cut", " enhanced edition", " special edition"
            };
            foreach (string suffix in editionSuffixes)
                if (candidate == wanted + suffix || wanted == candidate + suffix) return 80;
            return 0;
        }

        private bool HasScreenScraperCredentials =>
            !string.IsNullOrWhiteSpace(SettingOrEnvironment(_settings.ScreenScraperDeveloperId, "ARCADIA_SCREENSCRAPER_DEVID")) &&
            !string.IsNullOrWhiteSpace(SettingOrEnvironment(_settings.ScreenScraperDeveloperPassword, "ARCADIA_SCREENSCRAPER_DEVPASSWORD"));

        private static string SettingOrEnvironment(string? setting, string variable) =>
            !string.IsNullOrWhiteSpace(setting) ? setting.Trim() : (Environment.GetEnvironmentVariable(variable) ?? string.Empty).Trim();

        private bool Needs(Game game, string column, bool enabled)
        {
            if (!enabled) return false;
            string value = GetValue(game, column);
            return string.IsNullOrWhiteSpace(value) || !File.Exists(value);
        }

        private static string GetValue(Game game, string column) => column switch
        {
            "BoxArtPath" => game.BoxArtPath,
            "CartArtPath" => game.CartArtPath,
            "LogoPath" => game.LogoPath,
            "FanArtPath" => game.FanArtPath,
            "VideoPreviewPath" => game.VideoPreviewPath,
            "ThemePath" => game.ThemePath,
            _ => string.Empty
        };

        private bool Assign(Game game, MediaDownloadOutcome outcome, string column, string? path, string label)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return false;
            if (!Needs(game, column, true)) return false;
            switch (column)
            {
                case "BoxArtPath": game.BoxArtPath = path; break;
                case "CartArtPath": game.CartArtPath = path; break;
                case "LogoPath": game.LogoPath = path; break;
                case "FanArtPath": game.FanArtPath = path; break;
                case "VideoPreviewPath": game.VideoPreviewPath = path; break;
                case "ThemePath": game.ThemePath = path; break;
                default: return false;
            }
            if (!outcome.ChangedColumns.Contains(column)) outcome.ChangedColumns.Add(column);
            if (!outcome.Downloaded.Contains(label)) outcome.Downloaded.Add(label);
            return true;
        }

        private static void RecordProvider(MediaDownloadOutcome outcome, string provider)
        {
            if (!outcome.Providers.Contains(provider)) outcome.Providers.Add(provider);
        }

        private static string? FindUrl(JToken? token, params string[] preferredNames)
        {
            if (token == null) return null;
            if (token is JObject obj)
            {
                foreach (var name in preferredNames)
                    if (obj[name]?.Type == JTokenType.String)
                    {
                        string value = obj[name]!.ToString();
                        if (value.StartsWith("//", StringComparison.Ordinal)) return "https:" + value;
                        if (value.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return value;
                    }
                foreach (var child in obj.Properties()) { var result = FindUrl(child.Value, preferredNames); if (result != null) return result; }
            }
            else if (token is JArray array)
                foreach (var child in array) { var result = FindUrl(child, preferredNames); if (result != null) return result; }
            return null;
        }

        private static HttpClient CreateClient()
        {
            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Arcadia/1.0");
            return client;
        }
    }
}
