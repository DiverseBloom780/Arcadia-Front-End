using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Arcadia.Core.Models;
using Arcadia.Core.Services;
using Arcadia.Emulators;
using Microsoft.Win32;

namespace Arcadia.UI.Tabs
{
    /// <summary>
    /// Shows each system found in the library or download catalog, recommends an emulator from the
    /// user's titles, downloads portable Windows x64 builds on request and checks system folders
    /// for newly added titles.
    /// </summary>
    public partial class SystemsTab : UserControl, IDisposable
    {
        private readonly GameDatabase _database;
        private readonly EmulatorManagerService _emulatorManager;
        private readonly ApplicationDataPaths _dataPaths;
        private readonly EmulatorRecommendationService _recommendations = new();
        private readonly SystemTitleTracker _titleTracker;
        private readonly HttpClient _httpClient;
        private readonly EmulatorReleaseService _releaseService;
        private readonly WheelManagerService? _wheelManager;
        private readonly ObservableCollection<SystemCardViewModel> _cards = new();
        private readonly Dictionary<string, SystemCardViewModel> _cardsBySystem = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, SystemTitleCheckResult> _lastCheckResults = new(StringComparer.OrdinalIgnoreCase);
        private CancellationTokenSource? _operationCts;
        private string? _selectedSystemName;
        private bool _isBusy;
        private bool _disposed;

        public SystemsTab(GameDatabase database, EmulatorManagerService emulatorManager, ApplicationDataPaths dataPaths,
            WheelManagerService? wheelManager = null)
        {
            _database = database ?? throw new ArgumentNullException(nameof(database));
            _emulatorManager = emulatorManager ?? throw new ArgumentNullException(nameof(emulatorManager));
            _dataPaths = dataPaths ?? throw new ArgumentNullException(nameof(dataPaths));
            _wheelManager = wheelManager;
            InitializeComponent();
            SystemsList.ItemsSource = _cards;
            _titleTracker = new SystemTitleTracker(_dataPaths.SystemTrackingFilePath);
            _httpClient = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
            _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("Arcadia-Frontend/1.0");
            _releaseService = new EmulatorReleaseService(_httpClient);
            RefreshSystems("Choose a system folder or download an emulator. Downloads and checks start only when you click.");
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try { _operationCts?.Cancel(); } catch { }
            _httpClient.Dispose();
        }

        private void RefreshSystems(string? status)
        {
            if (_disposed) return;
            try
            {
                var games = _database.GetAllGames();
                var installed = new List<Emulator>(_emulatorManager.GetAll());
                foreach (var detected in EmulatorCatalog.DetectInstalled())
                {
                    if (!installed.Any(existing => string.Equals(existing.ExecutablePath, detected.ExecutablePath, StringComparison.OrdinalIgnoreCase)))
                        installed.Add(detected);
                }

                var recommendations = _recommendations.Recommend(games, EmulatorDownloadCatalog.Entries, installed);
                if (_wheelManager != null)
                {
                    var order = _wheelManager.Synchronize(recommendations.Select(item => item.SystemName))
                        .Select(item => item.SystemName).ToList();
                    recommendations = recommendations
                        .OrderBy(item => order.FindIndex(name => string.Equals(name, item.SystemName, StringComparison.OrdinalIgnoreCase)))
                        .ThenBy(item => item.SystemName, StringComparer.OrdinalIgnoreCase)
                        .ToList();
                }
                _cards.Clear();
                _cardsBySystem.Clear();
                foreach (var recommendation in recommendations)
                {
                    var card = CreateCard(recommendation);
                    if (_lastCheckResults.TryGetValue(recommendation.SystemName, out var lastResult))
                        ApplyCheckResult(card, lastResult);
                    _cards.Add(card);
                    _cardsBySystem[recommendation.SystemName] = card;
                }
                var selected = (_selectedSystemName != null && _cardsBySystem.TryGetValue(_selectedSystemName, out var previous))
                    ? previous
                    : _cards.FirstOrDefault();
                SystemsList.SelectedItem = selected;
                UpdateDetailPanel(selected);
                if (status != null) StatusText.Text = status;
            }
            catch (Exception ex)
            {
                StatusText.Text = "Systems could not be loaded: " + ex.Message;
            }
        }

        private SystemCardViewModel CreateCard(EmulatorRecommendation recommendation)
        {
            string folder = _titleTracker.GetFolder(recommendation.SystemName);
            string emulatorName = string.IsNullOrWhiteSpace(recommendation.RecommendedEmulatorName)
                ? "Manual setup"
                : recommendation.RecommendedEmulatorName;
            bool installed = recommendation.Options.Any(option => option.IsInstalled);
            var card = new SystemCardViewModel
            {
                SystemName = recommendation.SystemName,
                Glyph = GetSystemGlyph(recommendation.SystemName),
                TileBrush = CreateTileBrush(recommendation.SystemName),
                TileImage = SystemArtwork.CreateTileImage(recommendation.SystemName),
                TileSubtitle = recommendation.GameCount == 0
                    ? "No titles in library yet"
                    : $"{recommendation.GameCount} title{(recommendation.GameCount == 1 ? string.Empty : "s")} in library",
                TileEmulatorText = recommendation.Options.Count > 0 && installed
                    ? $"{emulatorName} · installed"
                    : emulatorName,
                GameSummary = recommendation.GameCount == 0
                    ? "No titles in your library yet"
                    : $"{recommendation.GameCount} title{(recommendation.GameCount == 1 ? string.Empty : "s")} in your library",
                SampleTitles = recommendation.SampleTitles.Count > 0
                    ? "Examples: " + string.Join(", ", recommendation.SampleTitles)
                    : string.Empty,
                SampleTitlesVisibility = recommendation.SampleTitles.Count > 0 ? Visibility.Visible : Visibility.Collapsed,
                RecommendationText = emulatorName,
                RecommendationReason = recommendation.Reason,
                FolderPath = folder,
                HasFolder = folder.Length > 0
            };

            foreach (var option in recommendation.Options)
            {
                var details = new List<string>();
                if (!string.IsNullOrWhiteSpace(option.FirmwareNote)) details.Add(option.FirmwareNote);
                string source = $"Source: {option.SourceLabel}";
                if (!string.IsNullOrWhiteSpace(option.License)) source += $" · {option.License}";
                details.Add(source);
                if (option.IsInstalled && !string.IsNullOrWhiteSpace(option.InstalledPath))
                    details.Add($"Installed at: {option.InstalledPath}");

                card.Options.Add(new EmulatorOptionViewModel
                {
                    EmulatorId = option.EmulatorId,
                    EmulatorName = option.EmulatorName,
                    Summary = option.Summary,
                    Details = string.Join(" ", details),
                    RecommendedBadgeVisibility = option.IsRecommended ? Visibility.Visible : Visibility.Collapsed,
                    InstalledBadgeVisibility = option.IsInstalled ? Visibility.Visible : Visibility.Collapsed,
                    StatusText = option.IsInstalled
                        ? (string.IsNullOrWhiteSpace(option.InstalledVersion) ? "Installed" : $"Installed {option.InstalledVersion}")
                        : "Not installed",
                    CanDownload = !option.IsInstalled && !_isBusy,
                    DownloadButtonText = option.IsInstalled ? "INSTALLED" : "DOWNLOAD"
                });
            }
            return card;
        }

        private void SystemsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            UpdateDetailPanel(SystemsList.SelectedItem as SystemCardViewModel);
        }

        private void UpdateDetailPanel(SystemCardViewModel? card)
        {
            if (SystemDetailPanel == null || NoSelectionHint == null) return;
            if (card == null)
            {
                SystemDetailPanel.DataContext = null;
                SystemDetailPanel.Visibility = Visibility.Collapsed;
                NoSelectionHint.Visibility = Visibility.Visible;
                return;
            }
            _selectedSystemName = card.SystemName;
            SystemDetailPanel.DataContext = card;
            SystemDetailPanel.Visibility = Visibility.Visible;
            NoSelectionHint.Visibility = Visibility.Collapsed;
        }

        internal static string GetSystemGlyph(string systemName)
        {
            string key = (systemName ?? string.Empty).Trim().ToLowerInvariant();
            return key switch
            {
                "playstation 5" => "PS5",
                "playstation 4" => "PS4",
                "playstation 3" => "PS3",
                "playstation 2" => "PS2",
                "playstation" => "PS1",
                "playstation portable" => "PSP",
                "windows" or "pc" => "WIN",
                "original xbox" or "xbox" => "XBOX",
                "xbox 360" => "X360",
                "xbox one" => "XONE",
                "xbox series x" => "XSX",
                "xbox series s" => "XSS",
                "playstation vita" => "PSV",
                "wii u" => "WIIU",
                "nintendo 3ds" => "3DS",
                "sega genesis" => "GEN",
                "dreamcast" => "DC",
                "sega saturn" => "SAT",
                "nintendo switch" => "NSW",
                "gamecube" => "GCN",
                "wii" => "WII",
                "nintendo ds" => "NDS",
                "game boy" => "GB",
                "game boy advance" => "GBA",
                "game boy color" => "GBC",
                "super nintendo" or "snes" => "SNES",
                "nes" => "NES",
                "nintendo 64" => "N64",
                "arcade" or "mame" => "ARC",
                "atari 2600" => "2600",
                _ => string.Concat(key.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                    .Take(3).Select(word => char.ToUpperInvariant(word[0])))
            };
        }

        internal static Brush CreateTileBrush(string systemName)
        {
            string key = (systemName ?? string.Empty).Trim().ToLowerInvariant();
            (Color Start, Color End) colors = key switch
            {
                var name when name.StartsWith("playstation 5", StringComparison.Ordinal) => (Color.FromRgb(0x24, 0x51, 0xC7), Color.FromRgb(0x0E, 0x1B, 0x47)),
                var name when name.StartsWith("playstation 4", StringComparison.Ordinal) => (Color.FromRgb(0x1E, 0x3A, 0x8A), Color.FromRgb(0x0C, 0x16, 0x3A)),
                var name when name.StartsWith("playstation", StringComparison.Ordinal) => (Color.FromRgb(0x2D, 0x3F, 0x9E), Color.FromRgb(0x11, 0x18, 0x3E)),
                var name when name.Contains("xbox", StringComparison.Ordinal) => (Color.FromRgb(0x1F, 0x7A, 0x3D), Color.FromRgb(0x0B, 0x2A, 0x16)),
                var name when name.Contains("nintendo", StringComparison.Ordinal) || name is "wii" or "gamecube" or "game boy" or "game boy advance" or "game boy color" or "snes" or "nes" =>
                    (Color.FromRgb(0xB3, 0x3A, 0x4B), Color.FromRgb(0x3A, 0x0F, 0x18)),
                "windows" or "pc" => (Color.FromRgb(0x17, 0x6B, 0x8A), Color.FromRgb(0x0A, 0x24, 0x33)),
                "arcade" or "mame" => (Color.FromRgb(0xB3, 0x6A, 0x1E), Color.FromRgb(0x3A, 0x1E, 0x0A)),
                _ => (Color.FromRgb(0x4A, 0x3F, 0x9F), Color.FromRgb(0x17, 0x14, 0x3A))
            };
            var brush = new LinearGradientBrush(colors.Start, colors.End, new Point(0, 0), new Point(1, 1));
            brush.Freeze();
            return brush;
        }

        private static void ApplyCheckResult(SystemCardViewModel card, SystemTitleCheckResult result)
        {
            var parts = new List<string>();
            if (result.IsFirstCheck)
            {
                string folderPart = result.HasFolder && result.FolderExists ? $", {result.FolderTitleCount} files in folder" : string.Empty;
                parts.Add($"Baseline saved: {result.LibraryTitleCount} library title{(result.LibraryTitleCount == 1 ? string.Empty : "s")}{folderPart}.");
            }
            else
            {
                if (result.NewLibraryTitles.Count > 0)
                    parts.Add($"{result.NewLibraryTitles.Count} new library title{(result.NewLibraryTitles.Count == 1 ? string.Empty : "s")}: {JoinTitles(result.NewLibraryTitles)}");
                if (result.HasFolder && result.FolderExists && result.NewFolderTitles.Count > 0)
                    parts.Add($"{result.NewFolderTitles.Count} new folder file{(result.NewFolderTitles.Count == 1 ? string.Empty : "s")}: {JoinTitles(result.NewFolderTitles)}");
                if (result.NewTitleCount == 0) parts.Add("No new titles since the last check.");
            }
            if (result.HasFolder && !result.FolderExists) parts.Add($"Folder not found: {result.FolderPath}");
            if (!result.HasFolder) parts.Add("No title folder set. Only library titles are checked.");
            foreach (string error in result.Errors)
                if (!error.StartsWith("Folder not found", StringComparison.OrdinalIgnoreCase)) parts.Add(error);

            card.CheckBadgeText = result.NewTitleCount > 0 ? $"{result.NewTitleCount} NEW" : string.Empty;
            card.CheckBadgeVisibility = result.NewTitleCount > 0 ? Visibility.Visible : Visibility.Collapsed;
            card.CheckResultText = string.Join(" ", parts);
            card.CheckResultVisibility = card.CheckResultText.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private static string JoinTitles(IReadOnlyList<string> titles)
        {
            const int limit = 5;
            string joined = string.Join(", ", titles.Take(limit));
            return titles.Count > limit ? joined + $" (+{titles.Count - limit} more)" : joined;
        }

        private void SetBusy(bool busy)
        {
            _isBusy = busy;
            CheckTitlesButton.IsEnabled = !busy;
            RefreshButton.IsEnabled = !busy;
            SystemsList.IsEnabled = !busy;
        }

        private async void DownloadEmulator_Click(object sender, RoutedEventArgs e)
        {
            if (_isBusy || _disposed) return;
            if ((sender as FrameworkElement)?.DataContext is not EmulatorOptionViewModel option) return;
            var entry = EmulatorDownloadCatalog.Find(option.EmulatorId);
            if (entry == null) return;

            var cts = new CancellationTokenSource();
            _operationCts = cts;
            SetBusy(true);
            OperationProgress.IsIndeterminate = true;
            OperationProgress.Value = 0;
            OperationProgress.Visibility = Visibility.Visible;
            try
            {
                StatusText.Text = $"Looking up the latest Windows x64 release of {entry.Name}...";
                var asset = await _releaseService.FindLatestWindowsReleaseAsync(entry, cts.Token);
                StatusText.Text = $"Downloading {entry.Name} {asset.Version} ({asset.AssetName}) from {asset.Host}...";
                OperationProgress.IsIndeterminate = false;
                var progress = new Progress<EmulatorDownloadProgress>(value =>
                {
                    if (_disposed) return;
                    OperationProgress.Value = value.Percent ?? 0;
                    StatusText.Text = value.TotalBytes is > 0
                        ? $"Downloading {entry.Name}... {value.Percent:0}% ({value.BytesReceived / 1048576.0:0.0} MB of {value.TotalBytes.Value / 1048576.0:0.0} MB)"
                        : $"Downloading {entry.Name}... {value.BytesReceived / 1048576.0:0.0} MB";
                });
                var result = await _releaseService.DownloadAndInstallAsync(entry, asset, _dataPaths.EmulatorDirectory, progress, cts.Token);
                if (_disposed) return;

                string finalStatus;
                try
                {
                    RegisterEmulator(entry, asset, result);
                    finalStatus = $"Installed {entry.Name} {asset.Version} to {result.InstallDirectory} and added it to Emulator Manager.";
                }
                catch (Exception ex)
                {
                    finalStatus = $"{entry.Name} {asset.Version} was extracted to {result.InstallDirectory}, but it could not be added to Emulator Manager: {ex.Message}";
                }
                RefreshSystems(finalStatus);
            }
            catch (OperationCanceledException)
            {
                if (!_disposed) StatusText.Text = $"{entry.Name} download canceled.";
            }
            catch (Exception ex)
            {
                if (!_disposed) StatusText.Text = $"{entry.Name} download failed: {ex.Message}";
            }
            finally
            {
                if (ReferenceEquals(_operationCts, cts)) _operationCts = null;
                cts.Dispose();
                if (!_disposed)
                {
                    OperationProgress.Visibility = Visibility.Collapsed;
                    SetBusy(false);
                }
            }
        }

        private void RegisterEmulator(EmulatorDownloadEntry entry, EmulatorReleaseAsset asset, EmulatorInstallResult result)
        {
            var existing = _emulatorManager.GetAll().FirstOrDefault(emulator =>
                string.Equals(emulator.Name, entry.Name, StringComparison.OrdinalIgnoreCase));
            var emulator = new Emulator
            {
                Id = existing?.Id ?? Guid.NewGuid().ToString("N"),
                Name = entry.Name,
                ExecutablePath = result.ExecutablePath,
                WorkingDirectory = result.InstallDirectory,
                SupportedPlatforms = entry.Platforms.ToList(),
                SupportedExtensions = entry.Extensions.ToList(),
                CommandLineTemplate = "{rom}",
                Version = asset.Version,
                SupportsAutoDownload = true,
                DownloadUrl = asset.DownloadUrl
            };
            _emulatorManager.Save(emulator);
        }

        private async void CheckTitles_Click(object sender, RoutedEventArgs e)
        {
            if (_isBusy || _disposed) return;
            var cts = new CancellationTokenSource();
            _operationCts = cts;
            SetBusy(true);
            OperationProgress.IsIndeterminate = true;
            OperationProgress.Visibility = Visibility.Visible;
            try
            {
                StatusText.Text = "Checking each system for new titles...";
                var games = _database.GetAllGames();
                var libraryMap = EmulatorRecommendationService.GroupLibraryTitles(games);
                var systems = _cards.Select(card => card.SystemName).ToList();
                var extensions = systems.ToDictionary(system => system,
                    system => SystemTitleTracker.DefaultExtensionsForSystem(system), StringComparer.OrdinalIgnoreCase);
                var results = await _titleTracker.CheckForNewTitlesAsync(systems, libraryMap, extensions, cts.Token);
                if (_disposed) return;

                foreach (var result in results)
                {
                    _lastCheckResults[result.SystemName] = result;
                    if (_cardsBySystem.TryGetValue(result.SystemName, out var card)) ApplyCheckResult(card, result);
                }
                int newCount = results.Sum(result => result.NewTitleCount);
                int warnings = results.Count(result => result.Errors.Count > 0 || (result.HasFolder && !result.FolderExists));
                StatusText.Text = $"Title check complete: {newCount} new title{(newCount == 1 ? string.Empty : "s")} found across {results.Count} system{(results.Count == 1 ? string.Empty : "s")}. " +
                    $"First checks save a baseline.{(warnings > 0 ? $" {warnings} system(s) reported a folder warning." : string.Empty)}";
            }
            catch (OperationCanceledException)
            {
                if (!_disposed) StatusText.Text = "Title check canceled.";
            }
            catch (Exception ex)
            {
                if (!_disposed) StatusText.Text = "Title check failed: " + ex.Message;
            }
            finally
            {
                if (ReferenceEquals(_operationCts, cts)) _operationCts = null;
                cts.Dispose();
                if (!_disposed)
                {
                    OperationProgress.Visibility = Visibility.Collapsed;
                    SetBusy(false);
                }
            }
        }

        private void Refresh_Click(object sender, RoutedEventArgs e)
        {
            if (_isBusy) return;
            RefreshSystems("Systems refreshed from the library and installed emulators.");
        }

        private void BrowseFolder_Click(object sender, RoutedEventArgs e)
        {
            if (_isBusy || _disposed) return;
            if ((sender as FrameworkElement)?.DataContext is not SystemCardViewModel card) return;
            var dialog = new OpenFolderDialog
            {
                Title = $"Choose the title folder for {card.SystemName}",
                Multiselect = false
            };
            if (dialog.ShowDialog() != true) return;
            try
            {
                _titleTracker.SetFolder(card.SystemName, dialog.FolderName);
                card.FolderPath = _titleTracker.GetFolder(card.SystemName);
                card.HasFolder = true;
                _lastCheckResults.Remove(card.SystemName);
                card.CheckBadgeVisibility = Visibility.Collapsed;
                card.CheckResultText = "Folder saved. Run CHECK ALL SYSTEMS FOR NEW TITLES to scan it.";
                card.CheckResultVisibility = Visibility.Visible;
                StatusText.Text = $"Saved title folder for {card.SystemName}: {card.FolderPath}";
            }
            catch (Exception ex)
            {
                StatusText.Text = "Folder could not be saved: " + ex.Message;
            }
        }

        private void ClearFolder_Click(object sender, RoutedEventArgs e)
        {
            if (_isBusy || _disposed) return;
            if ((sender as FrameworkElement)?.DataContext is not SystemCardViewModel card) return;
            try
            {
                _titleTracker.SetFolder(card.SystemName, null);
                card.FolderPath = string.Empty;
                card.HasFolder = false;
                _lastCheckResults.Remove(card.SystemName);
                card.CheckBadgeVisibility = Visibility.Collapsed;
                card.CheckResultText = "Title folder cleared. Only library titles will be checked.";
                card.CheckResultVisibility = Visibility.Visible;
                StatusText.Text = $"Cleared title folder for {card.SystemName}.";
            }
            catch (Exception ex)
            {
                StatusText.Text = "Folder could not be cleared: " + ex.Message;
            }
        }
    }

    public sealed class SystemCardViewModel : INotifyPropertyChanged
    {
        private string _folderPath = string.Empty;
        private bool _hasFolder;
        private string _checkResultText = string.Empty;
        private Visibility _checkResultVisibility = Visibility.Collapsed;
        private string _checkBadgeText = string.Empty;
        private Visibility _checkBadgeVisibility = Visibility.Collapsed;

        public string SystemName { get; set; } = string.Empty;
        public string Glyph { get; set; } = string.Empty;
        public Brush TileBrush { get; set; } = Brushes.Transparent;
        public ImageSource? TileImage { get; set; }
        public string TileSubtitle { get; set; } = string.Empty;
        public string TileEmulatorText { get; set; } = string.Empty;
        public string GameSummary { get; set; } = string.Empty;
        public string SampleTitles { get; set; } = string.Empty;
        public Visibility SampleTitlesVisibility { get; set; } = Visibility.Collapsed;
        public string RecommendationText { get; set; } = string.Empty;
        public string RecommendationReason { get; set; } = string.Empty;
        public ObservableCollection<EmulatorOptionViewModel> Options { get; } = new();

        public string FolderPath
        {
            get => _folderPath;
            set { if (_folderPath != value) { _folderPath = value; OnPropertyChanged(); } }
        }

        public bool HasFolder
        {
            get => _hasFolder;
            set { if (_hasFolder != value) { _hasFolder = value; OnPropertyChanged(); } }
        }

        public string CheckResultText
        {
            get => _checkResultText;
            set { if (_checkResultText != value) { _checkResultText = value; OnPropertyChanged(); } }
        }

        public Visibility CheckResultVisibility
        {
            get => _checkResultVisibility;
            set { if (_checkResultVisibility != value) { _checkResultVisibility = value; OnPropertyChanged(); } }
        }

        public string CheckBadgeText
        {
            get => _checkBadgeText;
            set { if (_checkBadgeText != value) { _checkBadgeText = value; OnPropertyChanged(); } }
        }

        public Visibility CheckBadgeVisibility
        {
            get => _checkBadgeVisibility;
            set { if (_checkBadgeVisibility != value) { _checkBadgeVisibility = value; OnPropertyChanged(); } }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    public sealed class EmulatorOptionViewModel
    {
        public string EmulatorId { get; set; } = string.Empty;
        public string EmulatorName { get; set; } = string.Empty;
        public string Summary { get; set; } = string.Empty;
        public string Details { get; set; } = string.Empty;
        public Visibility RecommendedBadgeVisibility { get; set; } = Visibility.Collapsed;
        public Visibility InstalledBadgeVisibility { get; set; } = Visibility.Collapsed;
        public string StatusText { get; set; } = string.Empty;
        public bool CanDownload { get; set; }
        public string DownloadButtonText { get; set; } = "DOWNLOAD";
    }
}
