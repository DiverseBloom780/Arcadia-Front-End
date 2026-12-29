using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Arcadia.Core.Input;
using Arcadia.Core.Models;

namespace Arcadia.Core.Services
{
    public class SettingsManager
    {
        private readonly string _settingsFilePath;
        public AppSettings Settings { get; private set; } = new AppSettings();
        public string SettingsFilePath => _settingsFilePath;
        public string? LastLoadError { get; private set; }
        public string? RecoveryCopyPath { get; private set; }

        public SettingsManager(string settingsFilePath)
        {
            _settingsFilePath = settingsFilePath;
            Settings = LoadSettings();
        }

        private AppSettings LoadSettings()
        {
            if (!File.Exists(_settingsFilePath)) return Normalize(new AppSettings());

            try
            {
                string json = File.ReadAllText(_settingsFilePath);
                var loaded = JsonConvert.DeserializeObject<AppSettings>(json);
                if (loaded == null) throw new JsonSerializationException("The settings file contains an empty JSON value.");
                return Normalize(loaded);
            }
            catch (Exception ex)
            {
                LastLoadError = ex.Message;
                try
                {
                    RecoveryCopyPath = _settingsFilePath + ".invalid." + DateTime.UtcNow.ToString("yyyyMMddHHmmssfff") + ".bak";
                    File.Copy(_settingsFilePath, RecoveryCopyPath, overwrite: false);
                }
                catch (Exception backupError)
                {
                    LastLoadError += $" Recovery copy failed: {backupError.Message}";
                    RecoveryCopyPath = null;
                }
                try
                {
                    var backup = Directory.GetFiles(Path.GetDirectoryName(Path.GetFullPath(_settingsFilePath))!,
                            Path.GetFileName(_settingsFilePath) + ".bak.*")
                        .OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
                    if (backup != null)
                    {
                        var recovered = JsonConvert.DeserializeObject<AppSettings>(File.ReadAllText(backup));
                        if (recovered != null)
                        {
                            LastLoadError += $" Settings were loaded from backup: {backup}";
                            return Normalize(recovered);
                        }
                    }
                }
                catch (Exception recoveryError)
                {
                    LastLoadError += $" Backup recovery failed: {recoveryError.Message}";
                }
                return Normalize(new AppSettings());
            }
        }

        public void SaveSettings()
        {
            Settings = Normalize(Settings ?? new AppSettings());
            string directory = Path.GetDirectoryName(Path.GetFullPath(_settingsFilePath))!;
            Directory.CreateDirectory(directory);
            string temporaryPath = _settingsFilePath + ".tmp." + Guid.NewGuid().ToString("N");
            try
            {
                string json = JsonConvert.SerializeObject(Settings, Formatting.Indented);
                using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
                {
                    writer.Write(json);
                    writer.Flush();
                    stream.Flush(flushToDisk: true);
                }

                if (File.Exists(_settingsFilePath))
                {
                    string backupPath = _settingsFilePath + ".bak." + DateTime.UtcNow.ToString("yyyyMMddHHmmssfff");
                    File.Copy(_settingsFilePath, backupPath, overwrite: false);
                }
                else
                {
                    string initialBackup = _settingsFilePath + ".bak." + DateTime.UtcNow.ToString("yyyyMMddHHmmssfff");
                    File.Copy(temporaryPath, initialBackup, overwrite: false);
                }
                File.Move(temporaryPath, _settingsFilePath, overwrite: true);
            }
            finally
            {
                if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
            }
        }

        private static AppSettings Normalize(AppSettings settings)
        {
            settings.General ??= new GeneralSettings();
            settings.UI ??= new UISettings();
            settings.GameLibrary ??= new GameLibrarySettings();
            settings.Emulators ??= new EmulatorsSettings();
            settings.TeknoParrot ??= new TeknoParrotSettings();
            settings.Media ??= new MediaSettings();
            settings.UpdateSettings ??= new UpdateSettings();
            settings.SmartWizard ??= new SmartWizardSettings();
            settings.Input ??= new InputSettings();
            settings.Advanced ??= new AdvancedSettings();

            if (string.IsNullOrWhiteSpace(settings.General.ApplicationName)) settings.General.ApplicationName = "Arcadia";
            settings.General.Version = AppVersion.Current;
            string[] wheelModes = { "Vertical", "Horizontal", "Curved", "Angled" };
            if (!wheelModes.Contains(settings.UI.WheelOrientation, StringComparer.OrdinalIgnoreCase)) settings.UI.WheelOrientation = "Vertical";
            else settings.UI.WheelOrientation = wheelModes.First(mode => string.Equals(mode, settings.UI.WheelOrientation, StringComparison.OrdinalIgnoreCase));
            if (!double.IsFinite(settings.UI.AnimationSpeed)) settings.UI.AnimationSpeed = 1.0;
            settings.UI.AnimationSpeed = Math.Clamp(settings.UI.AnimationSpeed, 0.1, 3.0);
            string[] renderingQualities = { "Low", "Balanced", "High" };
            if (!renderingQualities.Contains(settings.UI.RenderingQuality, StringComparer.OrdinalIgnoreCase)) settings.UI.RenderingQuality = "Balanced";
            else settings.UI.RenderingQuality = renderingQualities.First(quality => string.Equals(quality, settings.UI.RenderingQuality, StringComparison.OrdinalIgnoreCase));
            settings.UI.TextureCacheBudgetMb = Math.Clamp(settings.UI.TextureCacheBudgetMb, 64, 2048);
            settings.UI.TargetFrameRate = Math.Clamp(settings.UI.TargetFrameRate, 30, 144);
            if (string.IsNullOrWhiteSpace(settings.UI.Theme)) settings.UI.Theme = "Dark";
            settings.UI.ThemePath = (settings.UI.ThemePath ?? string.Empty).Trim();
            settings.UI.VideoPreviewDelayMs = Math.Clamp(settings.UI.VideoPreviewDelayMs, 0, 10000);
            settings.UI.VideoPreviewVolume = VideoPreviewPolicy.ClampVolume(settings.UI.VideoPreviewVolume);
            settings.UI.AttractIdleSeconds = Math.Clamp(settings.UI.AttractIdleSeconds, 10, 3600);
            settings.UI.AttractIntervalSeconds = Math.Clamp(settings.UI.AttractIntervalSeconds, 2, 120);
            if (string.IsNullOrWhiteSpace(settings.GameLibrary.DatabasePath)) settings.GameLibrary.DatabasePath = "%AppData%\\Arcadia\\games.db";
            if (string.IsNullOrWhiteSpace(settings.GameLibrary.MediaCachePath)) settings.GameLibrary.MediaCachePath = "%AppData%\\Arcadia\\Media";
            bool placeholderOwner = string.IsNullOrWhiteSpace(settings.UpdateSettings.GitHubOwner) ||
                                    string.Equals(settings.UpdateSettings.GitHubOwner, "yourusername", StringComparison.OrdinalIgnoreCase);
            if (placeholderOwner)
            {
                settings.UpdateSettings.GitHubOwner = "DiverseBloom780";
                if (string.IsNullOrWhiteSpace(settings.UpdateSettings.GitHubRepository) ||
                    string.Equals(settings.UpdateSettings.GitHubRepository, "Arcadia", StringComparison.OrdinalIgnoreCase))
                    settings.UpdateSettings.GitHubRepository = "Arcadia-Front-End";
            }
            if (string.IsNullOrWhiteSpace(settings.UpdateSettings.GitHubRepository)) settings.UpdateSettings.GitHubRepository = "Arcadia-Front-End";
            settings.UpdateSettings.GitHubToken = (settings.UpdateSettings.GitHubToken ?? string.Empty).Trim();
            if (settings.Media.MaxImageWidth < 64 || settings.Media.MaxImageWidth > 16384) settings.Media.MaxImageWidth = 1920;
            if (settings.Media.MaxImageHeight < 64 || settings.Media.MaxImageHeight > 16384) settings.Media.MaxImageHeight = 1080;
            settings.Input.GamepadIndex = Math.Clamp(settings.Input.GamepadIndex, 0, 3);
            settings.Input.DeadZone = double.IsFinite(settings.Input.DeadZone) ? Math.Clamp(settings.Input.DeadZone, 0.0, 0.9) : 0.25;
            settings.Input.RepeatDelayMs = Math.Clamp(settings.Input.RepeatDelayMs, 0, 5000);
            settings.Input.RepeatRateMs = Math.Clamp(settings.Input.RepeatRateMs, 16, 5000);
            settings.Input.Bindings ??= new List<InputBinding>();
            foreach (var binding in settings.Input.Bindings)
                binding.DeadZone = double.IsFinite(binding.DeadZone) ? Math.Clamp(binding.DeadZone, 0.0, 0.9) : 0.25;
            if (settings.Advanced.CacheSizeLimit < 128) settings.Advanced.CacheSizeLimit = 10240;
            if (string.IsNullOrWhiteSpace(settings.Advanced.LogLevel)) settings.Advanced.LogLevel = "Info";
            return settings;
        }
    }

    public class AppSettings
    {
        public GeneralSettings General { get; set; } = new GeneralSettings();
        public UISettings UI { get; set; } = new UISettings();
        public GameLibrarySettings GameLibrary { get; set; } = new GameLibrarySettings();
        public EmulatorsSettings Emulators { get; set; } = new EmulatorsSettings();
        public TeknoParrotSettings TeknoParrot { get; set; } = new TeknoParrotSettings();
        public MediaSettings Media { get; set; } = new MediaSettings();
        public UpdateSettings UpdateSettings { get; set; } = new UpdateSettings();
        public SmartWizardSettings SmartWizard { get; set; } = new SmartWizardSettings();
        public InputSettings Input { get; set; } = new InputSettings();
        public AdvancedSettings Advanced { get; set; } = new AdvancedSettings();
    }

    public class GeneralSettings
    {
        public string ApplicationName { get; set; } = "Arcadia";
        public string Version { get; set; } = "1.0.0";
        public bool StartFullscreen { get; set; } = true;
        public bool CheckForUpdatesOnStartup { get; set; } = true;
    }

    public class UISettings
    {
        public string WheelOrientation { get; set; } = "Vertical";
        public string Theme { get; set; } = "Dark";
        public string ThemePath { get; set; } = string.Empty;
        public bool ShowVideoBackgrounds { get; set; } = true;
        public bool VideoPreviewsEnabled { get; set; } = true;
        public int VideoPreviewDelayMs { get; set; } = 750;
        public double VideoPreviewVolume { get; set; } = 0.5;
        public bool VideoPreviewMuted { get; set; }
        public bool AttractModeEnabled { get; set; }
        public int AttractIdleSeconds { get; set; } = 60;
        public int AttractIntervalSeconds { get; set; } = 8;
        public double AnimationSpeed { get; set; } = 1.0;
        public bool ShowGameStats { get; set; } = true;
        public bool UseExperimentalDirect3D11 { get; set; } = false;
        public bool AdaptiveRenderingQuality { get; set; } = true;
        public string RenderingQuality { get; set; } = "Balanced";
        public int TextureCacheBudgetMb { get; set; } = 256;
        public int TargetFrameRate { get; set; } = 60;
    }

    public class GameLibrarySettings
    {
        public string DatabasePath { get; set; } = "%AppData%\\Arcadia\\games.db";
        public string MediaCachePath { get; set; } = "%AppData%\\Arcadia\\Media";
        public bool AutoScanOnStartup { get; set; } = true;
        public bool ScanSteam { get; set; } = true;
        public bool ScanGOG { get; set; } = true;
        public bool ScanEpicGames { get; set; } = true;
        public bool ScanTeknoParrot { get; set; } = false;
    }

    public class EmulatorsSettings
    {
        public string EmulatorConfigPath { get; set; } = "%AppData%\\Arcadia\\Emulators";
        public bool AutoDownloadEmulators { get; set; } = false;
        public string BiosPath { get; set; } = "%AppData%\\Arcadia\\BIOS";
    }

    public class TeknoParrotSettings
    {
        public string TeknoParrotPath { get; set; } = "C:\\TeknoParrot";
        public string RomsFolderPath { get; set; } = "C:\\TeknoParrot\\ROMs";
        public string GameProfilesPath { get; set; } = "C:\\TeknoParrot\\GameProfiles";
        public bool AutoGenerateProfiles { get; set; } = true;
        public bool AutoDetectDevices { get; set; } = true;
        public bool EnableForceFeeback { get; set; } = true;
    }

    public class MediaSettings
    {
        public bool AutoDownloadMedia { get; set; } = true;
        public bool DownloadBoxArt { get; set; } = true;
        public bool DownloadLogos { get; set; } = true;
        public bool DownloadCartArt { get; set; } = true;
        public bool DownloadFanArt { get; set; } = true;
        public bool DownloadVideoPreview { get; set; } = true;
        public string PreferredImageFormat { get; set; } = "PNG";
        public int MaxImageWidth { get; set; } = 1920;
        public int MaxImageHeight { get; set; } = 1080;
        public string ScreenScraperDeveloperId { get; set; } = string.Empty;
        public string ScreenScraperDeveloperPassword { get; set; } = string.Empty;
        public string ScreenScraperUsername { get; set; } = string.Empty;
        public string ScreenScraperPassword { get; set; } = string.Empty;
    }

    public class UpdateSettings
    {
        public string GitHubOwner { get; set; } = "DiverseBloom780";
        public string GitHubRepository { get; set; } = "Arcadia-Front-End";
        public string GitHubToken { get; set; } = string.Empty;
        public bool CheckForUpdatesOnStartup { get; set; } = true;
        public bool AutoDownloadUpdates { get; set; } = false;
        public bool ShowChangelog { get; set; } = true;
    }

    public class SmartWizardSettings
    {
        public bool Enabled { get; set; } = true;
        public bool LocalMode { get; set; } = true;
        public string KnowledgeBasePath { get; set; } = "%AppData%\\Arcadia\\SmartWizard";
    }

    public class InputSettings
    {
        public bool KeyboardEnabled { get; set; } = true;
        public bool GamepadEnabled { get; set; } = true;
        public int GamepadIndex { get; set; } = 0;
        public string NavigateUpKey { get; set; } = "Up";
        public string NavigateDownKey { get; set; } = "Down";
        public string NavigateLeftKey { get; set; } = "Left";
        public string NavigateRightKey { get; set; } = "Right";
        public string LaunchKey { get; set; } = "Enter";
        public string BackKey { get; set; } = "Escape";
        public string SettingsKey { get; set; } = "F1";
        public string SearchKey { get; set; } = "F2";
        public string SmartWizardKey { get; set; } = "F3";
        public double DeadZone { get; set; } = 0.25;
        public int RepeatDelayMs { get; set; } = 400;
        public int RepeatRateMs { get; set; } = 90;
        public List<InputBinding> Bindings { get; set; } = new();
    }

    public class AdvancedSettings
    {
        public bool EnableLogging { get; set; } = true;
        public string LogLevel { get; set; } = "Info";
        public string LogPath { get; set; } = "%AppData%\\Arcadia\\Logs";
        public bool EnableTelemetry { get; set; } = false;
        public int CacheSizeLimit { get; set; } = 10240;
    }
}
