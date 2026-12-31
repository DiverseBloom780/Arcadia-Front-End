// This file requires: Arcadia.Core project/assembly with Models.Game class
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Linq;
using System.Windows.Controls;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Arcadia.Core.Models;
using Arcadia.Core.Services;
using Arcadia.Launchers;
using Arcadia.Media;
using Arcadia.UI.Windows;

namespace Arcadia.UI.Tabs
{
    /// <summary>
    /// The LibraryTab provides a standard list view of all loaded games.
    /// </summary>
    public partial class LibraryTab : UserControl
    {
        private readonly List<Game> _games;
        private readonly GameDatabase? _gameDatabase;
        private readonly GameLauncher? _gameLauncher;
        private readonly EmulatorManagerService? _emulatorManager;
        private readonly MediaDownloaderService? _mediaDownloader;
        private readonly LibraryFilter _filter = new();
        private Game? _selectedGame;
        private bool _videoThemePlaying;
        private bool _isDownloadingArtwork;
        private bool _updatingFilters;

        /// <summary>
        /// Initializes a new instance of the LibraryTab UserControl.
        /// </summary>
        /// <param name="games">The list of games loaded from the database.</param>
        public LibraryTab(List<Game> games, GameDatabase? gameDatabase = null, GameLauncher? gameLauncher = null,
            EmulatorManagerService? emulatorManager = null, MediaDownloaderService? mediaDownloader = null)
        {
            InitializeComponent();
            _games = games;
            _gameDatabase = gameDatabase;
            _gameLauncher = gameLauncher;
            _emulatorManager = emulatorManager;
            _mediaDownloader = mediaDownloader;

            LoadFilterOptions();
            ApplyFilters();
            ClearGameDetails();
        }

        private void RefreshList()
        {
            GameListView.Items.Refresh();
        }

        public void RefreshLibrary(System.Collections.Generic.IEnumerable<Game>? latestGames = null)
        {
            if (latestGames != null)
            {
                _games.Clear();
                _games.AddRange(latestGames);
            }
            LoadFilterOptions();
            ApplyFilters();
            if (GameListView.SelectedItem is Game selectedGame && _selectedGame != null &&
                string.Equals(selectedGame.Id, _selectedGame.Id, StringComparison.Ordinal))
                ShowGameDetails(selectedGame);
        }

        private void LoadFilterOptions()
        {
            _updatingFilters = true;
            try
            {
                string currentPlatform = PlatformFilterCombo.SelectedItem as string ?? "All Platforms";
                string currentGenre = GenreFilterCombo.SelectedItem as string ?? "All Genres";

                var platforms = new[] { "All Platforms" }.Concat(_games.Select(game => game.Platform)
                    .Where(value => !string.IsNullOrWhiteSpace(value)).Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(value => value, StringComparer.OrdinalIgnoreCase)).ToList();
                var genres = new[] { "All Genres" }.Concat(_games.Select(game => game.Genre)
                    .Where(value => !string.IsNullOrWhiteSpace(value)).Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(value => value, StringComparer.OrdinalIgnoreCase)).ToList();

                PlatformFilterCombo.ItemsSource = platforms;
                GenreFilterCombo.ItemsSource = genres;
                PlatformFilterCombo.SelectedItem = platforms.Contains(currentPlatform) ? currentPlatform : "All Platforms";
                GenreFilterCombo.SelectedItem = genres.Contains(currentGenre) ? currentGenre : "All Genres";
            }
            finally
            {
                _updatingFilters = false;
            }
        }

        private void ApplyFilters()
        {
            string? selectedId = (GameListView.SelectedItem as Game)?.Id;
            var result = _filter.Apply(_games).ToList();
            GameListView.ItemsSource = result;
            if (selectedId != null)
            {
                var stillVisible = result.FirstOrDefault(game => string.Equals(game.Id, selectedId, StringComparison.Ordinal));
                if (stillVisible != null) GameListView.SelectedItem = stillVisible;
            }
            if (GameListView.SelectedItem is not Game)
                ClearGameDetails();
            if (LibraryStatusText != null)
                LibraryStatusText.Text = $"{result.Count} of {_games.Count} games shown";
        }

        private async void ImportRoms_Click(object sender, RoutedEventArgs e)
        {
            if (_emulatorManager == null || _gameDatabase == null)
            {
                MessageBox.Show("ROM importing is unavailable.", "Import ROMs", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            new RomImportWindow(_emulatorManager, new RomImportService(_gameDatabase), _gameDatabase) { Owner = Window.GetWindow(this) }.ShowDialog();
            var latest = await System.Threading.Tasks.Task.Run(_gameDatabase.GetAllGames);
            RefreshLibrary(latest);
        }

        /// <summary>
        /// Handles the selection change event in the game list, displaying details for the selected game.
        /// </summary>
        private void GameListView_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (SelectedGameTitle == null) return;
            if (GameListView.SelectedItem is Game selectedGame)
                ShowGameDetails(selectedGame);
            else
                ClearGameDetails();
        }

        private void ShowGameDetails(Game game)
        {
            StopVideoTheme();
            _selectedGame = game;
            SelectedGameTitle.Text = game.Title;
            var info = new List<string>
            {
                $"Genre: {ValueOrUnknown(game.Genre, "Unknown")}",
                $"Publisher: {ValueOrUnknown(game.Publisher, "Unknown")}",
                $"Developer: {ValueOrUnknown(game.Developer, "Unknown")}",
                $"Year: {game.ReleaseYear?.ToString() ?? "Unknown"}",
                $"Platform: {ValueOrUnknown(game.Platform, "N/A").ToUpperInvariant()}",
                $"Launch: {DescribeLaunch(game)}",
                $"Profile: {ValueOrUnknown(game.EmulatorProfileId, "Emulator default")}",
                $"Favorite: {(game.IsFavorite ? "Yes" : "No")}",
                $"Play time: {Math.Max(0, game.PlayTime):0.#} h · {Math.Max(0, game.TimesPlayed)} session{(Math.Max(0, game.TimesPlayed) == 1 ? string.Empty : "s")}",
                $"Last played: {game.LastPlayed?.ToString("yyyy-MM-dd HH:mm") ?? "Never"}"
            };
            if (game.Tags != null && game.Tags.Count > 0) info.Add("Tags: " + string.Join(", ", game.Tags));
            if (game.Collections != null && game.Collections.Count > 0) info.Add("Collections: " + string.Join(", ", game.Collections));
            SelectedGameInfo.Text = string.Join("\n", info);

            DetailArtworkImage.Source = LoadArtwork(game);
            if (DetailArtworkImage.Source == null)
            {
                DetailPlaceholderGlyph.Text = "▦";
                DetailPlaceholderText.Text = "No box art or fan art found for this game yet.";
            }
            ApplyArtworkDisplay();
            MediaStatusText.Text = HasVideoFile(game)
                ? "Video theme ready. Press PLAY VIDEO THEME to watch it."
                : string.Empty;
            SetDetailActionsEnabled(true);
        }

        private void ClearGameDetails()
        {
            if (SelectedGameTitle == null) return;
            _selectedGame = null;
            StopVideoTheme();
            SelectedGameTitle.Text = "Select a game";
            SelectedGameInfo.Text = string.Empty;
            DetailArtworkImage.Source = null;
            DetailPlaceholderGlyph.Text = "▦";
            DetailPlaceholderText.Text = "Select a game to view details";
            ApplyArtworkDisplay();
            if (MediaStatusText != null) MediaStatusText.Text = string.Empty;
            SetDetailActionsEnabled(false);
        }

        private void SetDetailActionsEnabled(bool enabled)
        {
            if (FavoriteButton != null) FavoriteButton.IsEnabled = enabled;
            if (EditMetadataButton != null) EditMetadataButton.IsEnabled = enabled;
            if (LaunchGameButton != null) LaunchGameButton.IsEnabled = enabled;
            if (RemoveGameButton != null) RemoveGameButton.IsEnabled = enabled;
            if (!enabled)
            {
                if (DownloadArtworkButton != null) DownloadArtworkButton.IsEnabled = false;
                if (SetVideoThemeButton != null) SetVideoThemeButton.IsEnabled = false;
                if (PlayVideoThemeButton != null) { PlayVideoThemeButton.IsEnabled = false; PlayVideoThemeButton.Content = "▶  PLAY VIDEO THEME"; }
                if (ClearVideoThemeButton != null) ClearVideoThemeButton.IsEnabled = false;
                if (VideoThemeBadge != null) VideoThemeBadge.Visibility = Visibility.Collapsed;
            }
            else if (_selectedGame != null)
            {
                UpdateMediaButtons(_selectedGame);
            }
        }

        private static bool HasVideoFile(Game game) =>
            !string.IsNullOrWhiteSpace(game.VideoPreviewPath) && File.Exists(game.VideoPreviewPath);

        private void UpdateMediaButtons(Game? game)
        {
            bool selected = game != null;
            if (DownloadArtworkButton != null) DownloadArtworkButton.IsEnabled = selected && !_isDownloadingArtwork;
            if (SetVideoThemeButton != null) SetVideoThemeButton.IsEnabled = selected;
            if (PlayVideoThemeButton != null)
            {
                PlayVideoThemeButton.IsEnabled = selected && !_isDownloadingArtwork && HasVideoFile(game!);
                PlayVideoThemeButton.Content = _videoThemePlaying ? "■  STOP VIDEO" : "▶  PLAY VIDEO THEME";
            }
            if (ClearVideoThemeButton != null)
                ClearVideoThemeButton.IsEnabled = selected && !string.IsNullOrWhiteSpace(game!.VideoPreviewPath);
        }

        private void ApplyArtworkDisplay()
        {
            if (DetailArtworkImage == null || DetailPlaceholderPanel == null) return;
            if (_videoThemePlaying)
            {
                DetailArtworkImage.Visibility = Visibility.Collapsed;
                DetailPlaceholderPanel.Visibility = Visibility.Collapsed;
                if (VideoThemeBadge != null) VideoThemeBadge.Visibility = Visibility.Visible;
                return;
            }
            if (VideoThemeBadge != null) VideoThemeBadge.Visibility = Visibility.Collapsed;
            if (DetailArtworkImage.Source != null)
            {
                DetailArtworkImage.Visibility = Visibility.Visible;
                DetailPlaceholderPanel.Visibility = Visibility.Collapsed;
            }
            else
            {
                DetailArtworkImage.Visibility = Visibility.Collapsed;
                DetailPlaceholderPanel.Visibility = Visibility.Visible;
            }
        }

        private void PlayVideoTheme_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedGame is not Game game) return;
            if (_videoThemePlaying)
            {
                StopVideoTheme();
                MediaStatusText.Text = string.Empty;
                return;
            }
            if (!StartVideoThemePlayback(game))
                MediaStatusText.Text = HasVideoFile(game)
                    ? "The video theme could not be played. Check the file format."
                    : "No video theme file found. Use SET VIDEO THEME to pick a video.";
        }

        private bool StartVideoThemePlayback(Game game)
        {
            if (!HasVideoFile(game)) return false;
            try
            {
                DetailVideoTheme.IsMuted = false;
                DetailVideoTheme.Volume = 0.5;
                DetailVideoTheme.Source = new Uri(Path.GetFullPath(game.VideoPreviewPath), UriKind.Absolute);
                _videoThemePlaying = true;
                DetailVideoTheme.Visibility = Visibility.Visible;
                ApplyArtworkDisplay();
                if (PlayVideoThemeButton != null) PlayVideoThemeButton.Content = "■  STOP VIDEO";
                DetailVideoTheme.Play();
                MediaStatusText.Text = "Playing video theme.";
                return true;
            }
            catch (Exception ex)
            {
                StopVideoTheme();
                MediaStatusText.Text = "The video theme could not be played: " + ex.Message;
                return false;
            }
        }

        private void StopVideoTheme()
        {
            try
            {
                if (DetailVideoTheme != null)
                {
                    DetailVideoTheme.Stop();
                    DetailVideoTheme.Close();
                    DetailVideoTheme.Source = null;
                    DetailVideoTheme.Visibility = Visibility.Collapsed;
                }
            }
            catch { }
            _videoThemePlaying = false;
            if (PlayVideoThemeButton != null) PlayVideoThemeButton.Content = "▶  PLAY VIDEO THEME";
            ApplyArtworkDisplay();
        }

        private void DetailVideoTheme_MediaEnded(object sender, RoutedEventArgs e)
        {
            if (!_videoThemePlaying || _selectedGame == null) return;
            try
            {
                DetailVideoTheme.Position = TimeSpan.Zero;
                DetailVideoTheme.Play();
            }
            catch { StopVideoTheme(); }
        }

        private void DetailVideoTheme_MediaFailed(object sender, ExceptionRoutedEventArgs e)
        {
            StopVideoTheme();
            if (_selectedGame != null)
            {
                MediaStatusText.Text = "The video theme could not be played. Check the file format.";
                UpdateMediaButtons(_selectedGame);
            }
        }

        private void SetVideoTheme_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedGame is not Game game)
            {
                MessageBox.Show("Select a game first.", "Video Theme", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "Video files (*.mp4;*.m4v;*.wmv;*.avi;*.mkv;*.webm;*.mov)|*.mp4;*.m4v;*.wmv;*.avi;*.mkv;*.webm;*.mov|All files (*.*)|*.*",
                Title = "Choose Video Theme"
            };
            if (dialog.ShowDialog() != true) return;
            try
            {
                StopVideoTheme();
                string storedPath = _mediaDownloader != null
                    ? _mediaDownloader.ImportLocalVideoTheme(game, dialog.FileName)
                    : Path.GetFullPath(dialog.FileName);
                game.VideoPreviewPath = storedPath;
                _gameDatabase?.UpdateGameMediaReference(game.Id, "VideoPreviewPath", storedPath);
                MediaStatusText.Text = _mediaDownloader != null
                    ? "Video theme saved to your Arcadia media folder."
                    : "Video theme set.";
                UpdateMediaButtons(game);
                if (HasVideoFile(game))
                {
                    StartVideoThemePlayback(game);
                    MediaStatusText.Text = "Video theme set. Playing preview.";
                }
            }
            catch (Exception ex)
            {
                MediaStatusText.Text = "Video theme could not be saved: " + ex.Message;
                UpdateMediaButtons(game);
            }
        }

        private void ClearVideoTheme_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedGame is not Game game) return;
            StopVideoTheme();
            game.VideoPreviewPath = string.Empty;
            try
            {
                _gameDatabase?.UpdateGameMediaReference(game.Id, "VideoPreviewPath", string.Empty);
                MediaStatusText.Text = "Video theme removed from this title.";
            }
            catch (Exception ex)
            {
                MediaStatusText.Text = "Video theme could not be removed: " + ex.Message;
            }
            UpdateMediaButtons(game);
        }

        private async void DownloadArtwork_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedGame is not Game game) return;
            if (_mediaDownloader == null)
            {
                MediaStatusText.Text = "Artwork download is not available in this view.";
                return;
            }
            if (_isDownloadingArtwork) return;
            _isDownloadingArtwork = true;
            UpdateMediaButtons(game);
            MediaStatusText.Text = "Downloading artwork...";
            try
            {
                MediaDownloadOutcome outcome = await _mediaDownloader.DownloadArtworkAsync(game);
                foreach (string column in outcome.ChangedColumns)
                {
                    string value = column switch
                    {
                        "BoxArtPath" => game.BoxArtPath,
                        "CartArtPath" => game.CartArtPath,
                        "LogoPath" => game.LogoPath,
                        "FanArtPath" => game.FanArtPath,
                        "VideoPreviewPath" => game.VideoPreviewPath,
                        "ThemePath" => game.ThemePath,
                        _ => string.Empty
                    };
                    _gameDatabase?.UpdateGameMediaReference(game.Id, column, value);
                }
                if (_selectedGame != null && string.Equals(_selectedGame.Id, game.Id, StringComparison.Ordinal))
                {
                    ShowGameDetails(game);
                    MediaStatusText.Text = outcome.Message;
                }
            }
            catch (Exception ex)
            {
                if (_selectedGame != null && string.Equals(_selectedGame.Id, game.Id, StringComparison.Ordinal))
                    MediaStatusText.Text = "Artwork download failed: " + ex.Message;
            }
            finally
            {
                _isDownloadingArtwork = false;
                if (_selectedGame != null) UpdateMediaButtons(_selectedGame);
            }
        }

        private string DescribeLaunch(Game game)
        {
            if (game.LaunchType == LaunchType.Emulator)
            {
                string emulatorName = string.IsNullOrWhiteSpace(game.EmulatorId)
                    ? "No emulator assigned"
                    : _emulatorManager?.GetAll().FirstOrDefault(emulator =>
                          string.Equals(emulator.Id, game.EmulatorId, StringComparison.OrdinalIgnoreCase))?.Name ?? game.EmulatorId;
                return $"Emulator · {emulatorName}";
            }
            return game.LaunchType.ToString();
        }

        private static ImageSource? LoadArtwork(Game game)
        {
            string? path = new[] { game.BoxArtPath, game.FanArtPath, game.CartArtPath }
                .FirstOrDefault(candidate => !string.IsNullOrWhiteSpace(candidate) && File.Exists(candidate));
            if (string.IsNullOrWhiteSpace(path)) return null;
            try
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                bitmap.UriSource = new Uri(Path.GetFullPath(path), UriKind.Absolute);
                bitmap.EndInit();
                bitmap.Freeze();
                return bitmap;
            }
            catch
            {
                return null;
            }
        }
        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            SearchPlaceholder.Visibility = string.IsNullOrEmpty(SearchBox.Text)
                ? System.Windows.Visibility.Visible
                : System.Windows.Visibility.Collapsed;
            _filter.SearchText = SearchBox.Text.Trim();
            ApplyFilters();
        }

        private void FilterCombo_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_updatingFilters) return;
            _filter.Platform = PlatformFilterCombo.SelectedItem as string == "All Platforms" ? string.Empty : PlatformFilterCombo.SelectedItem as string ?? string.Empty;
            _filter.Genre = GenreFilterCombo.SelectedItem as string == "All Genres" ? string.Empty : GenreFilterCombo.SelectedItem as string ?? string.Empty;
            ApplyFilters();
        }

        private void Filter_Changed(object sender, RoutedEventArgs e)
        {
            if (_updatingFilters) return;
            _filter.FavoritesOnly = FavoritesOnlyToggle.IsChecked == true;
            _filter.RecentlyPlayedOnly = RecentlyPlayedToggle.IsChecked == true;
            ApplyFilters();
        }

        private void ClearFilters_Click(object sender, RoutedEventArgs e)
        {
            SearchBox.Clear();
            _filter.SearchText = string.Empty;
            _filter.Platform = string.Empty;
            _filter.Genre = string.Empty;
            _filter.Tag = string.Empty;
            _filter.FavoritesOnly = false;
            _filter.RecentlyPlayedOnly = false;
            FavoritesOnlyToggle.IsChecked = false;
            RecentlyPlayedToggle.IsChecked = false;
            _updatingFilters = true;
            PlatformFilterCombo.SelectedIndex = 0;
            GenreFilterCombo.SelectedIndex = 0;
            _updatingFilters = false;
            ApplyFilters();
        }

        private void SearchBox_GotFocus(object sender, System.Windows.RoutedEventArgs e)
        {
            SearchPlaceholder.Visibility = System.Windows.Visibility.Collapsed;
        }

        private void SearchBox_LostFocus(object sender, System.Windows.RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(SearchBox.Text))
                SearchPlaceholder.Visibility = System.Windows.Visibility.Visible;
        }

        private void AddManualGame_Click(object sender, System.Windows.RoutedEventArgs e)
        {
            var openFileDialog = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "Games|*.exe;*.elf;*.pkg;eboot.bin|PC Executables (*.exe)|*.exe|PlayStation Games (*.elf;*.pkg;eboot.bin)|*.elf;*.pkg;eboot.bin|All files (*.*)|*.*",
                Title = "Select Game Executable"
            };

            if (openFileDialog.ShowDialog() != true) return;
            if (_gameDatabase == null)
            {
                MessageBox.Show("The game database is unavailable.", "Add Game", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            string fileName = GameTitleResolver.ResolveTitle(openFileDialog.FileName);
            var extension = Path.GetExtension(openFileDialog.FileName).ToLowerInvariant();
            bool isPlayStation = extension == ".elf" || extension == ".pkg" || GameTitleResolver.IsPlayStationEboot(openFileDialog.FileName);

            Emulator? playStationEmulator = null;
            if (isPlayStation)
            {
                playStationEmulator = FindPlayStationEmulator();
                if (playStationEmulator == null)
                {
                    MessageBox.Show("Add or detect a PlayStation emulator in Emulator Manager before adding PlayStation games.",
                        "PlayStation Emulator Needed", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }
            }
            string platform = isPlayStation ? ResolvePlayStationPlatform(playStationEmulator!) : "PC";

            var newGame = new Game
            {
                Id = "manual_" + Guid.NewGuid().ToString("N"),
                Title = fileName,
                ExecutablePath = isPlayStation ? playStationEmulator!.ExecutablePath : openFileDialog.FileName,
                RomPath = isPlayStation ? openFileDialog.FileName : string.Empty,
                Platform = platform,
                LaunchType = isPlayStation ? LaunchType.Emulator : LaunchType.Standalone,
                EmulatorId = isPlayStation ? playStationEmulator!.Id : string.Empty,
                CommandLineArgs = isPlayStation ? playStationEmulator!.CommandLineTemplate : string.Empty
            };

            try
            {
                _gameDatabase.AddGame(newGame);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"The game could not be saved: {ex.Message}", "Save Failed", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            _games.Insert(0, newGame);
            LoadFilterOptions();
            ApplyFilters();
            if (GameListView.ItemsSource is IEnumerable<Game> shown && shown.Contains(newGame))
                GameListView.SelectedItem = newGame;
            MessageBox.Show($"'{fileName}' has been added to your library.", "Game Added", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private Emulator? FindPlayStationEmulator()
        {
            if (_emulatorManager == null) return null;
            return _emulatorManager.GetAll().FirstOrDefault(emulator =>
                File.Exists(emulator.ExecutablePath) &&
                (ContainsAny(emulator.Name, "Layra", "PS4", "PS5", "PlayStation", "shadPS4", "SharpEmu", "Kyty") ||
                 emulator.SupportedPlatforms?.Any(platform => !string.IsNullOrWhiteSpace(platform) &&
                     (platform.Contains("PS4", StringComparison.OrdinalIgnoreCase) ||
                      platform.Contains("PS5", StringComparison.OrdinalIgnoreCase) ||
                      platform.Contains("PlayStation", StringComparison.OrdinalIgnoreCase))) == true));
        }

        private static bool ContainsAny(string? value, params string[] terms) =>
            value != null && terms.Any(term => value.Contains(term, StringComparison.OrdinalIgnoreCase));

        private static string ResolvePlayStationPlatform(Emulator emulator)
        {
            var platforms = emulator.SupportedPlatforms ?? new List<string>();
            bool supportsPs4 = platforms.Any(platform => !string.IsNullOrWhiteSpace(platform) &&
                (platform.Contains("PS4", StringComparison.OrdinalIgnoreCase) || platform.Contains("PlayStation 4", StringComparison.OrdinalIgnoreCase)));
            bool supportsPs5 = platforms.Any(platform => !string.IsNullOrWhiteSpace(platform) &&
                (platform.Contains("PS5", StringComparison.OrdinalIgnoreCase) || platform.Contains("PlayStation 5", StringComparison.OrdinalIgnoreCase)));
            if (supportsPs5 && !supportsPs4) return "PlayStation 5";
            if (!supportsPs4 && !supportsPs5 && ContainsAny(emulator.Name, "PS5", "SharpEmu", "Kyty")) return "PlayStation 5";
            return "PlayStation 4";
        }

        private static string ValueOrUnknown(string? value, string fallback) =>
            string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();

        private void LaunchGame_Click(object sender, RoutedEventArgs e)
        {
            if (GameListView.SelectedItem is not Game selectedGame)
            {
                MessageBox.Show("Select a game first.", "Launch Game", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            if (_gameLauncher == null)
            {
                MessageBox.Show("Game launching is not available in this view.", "Launch Game", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (!_gameLauncher.LaunchGame(selectedGame))
                MessageBox.Show($"Arcadia could not launch {selectedGame.Title}. Check its launch settings and file paths.",
                    "Launch Failed", MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        private void RemoveGame_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedGame is not Game game)
            {
                MessageBox.Show("Select a game first.", "Remove from Library", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            var answer = MessageBox.Show(
                $"Remove '{game.Title}' from your library?\n\nThe game files stay on your PC. This only removes the library entry.",
                "Remove from Library", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (answer != MessageBoxResult.Yes) return;
            try
            {
                RemoveGameFromLibrary(game);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"The game could not be removed: {ex.Message}", "Remove from Library", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        /// <summary>Removes one game entry from the database and the visible library. Game files on disk are kept.</summary>
        public void RemoveGameFromLibrary(Game game)
        {
            ArgumentNullException.ThrowIfNull(game);
            if (_gameDatabase == null)
                throw new InvalidOperationException("The game database is unavailable.");
            _gameDatabase.DeleteGame(game.Id);
            StopVideoTheme();
            _games.Remove(game);
            if (GameListView != null) GameListView.SelectedItem = null;
            ClearGameDetails();
            LoadFilterOptions();
            ApplyFilters();
        }

        private void ToggleFavorite_Click(object sender, RoutedEventArgs e)
        {
            if (GameListView.SelectedItem is not Game selectedGame || _gameDatabase == null)
            {
                MessageBox.Show("Select a game first.", "Favorite", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            selectedGame.IsFavorite = !selectedGame.IsFavorite;
            try
            {
                _gameDatabase.UpdateGameFavorite(selectedGame.Id, selectedGame.IsFavorite);
                ApplyFilters();
            }
            catch (Exception ex)
            {
                selectedGame.IsFavorite = !selectedGame.IsFavorite;
                MessageBox.Show($"The favorite state could not be saved: {ex.Message}", "Favorite", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void EditMetadata_Click(object sender, RoutedEventArgs e)
        {
            if (GameListView.SelectedItem is not Game selectedGame)
            {
                MessageBox.Show("Select a game first.", "Edit Metadata", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var dialog = new Window
            {
                Title = "Edit Game Metadata",
                Width = 560,
                Height = 620,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = Window.GetWindow(this),
                ResizeMode = ResizeMode.CanResize,
                Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(17, 17, 17))
            };
            var panel = new StackPanel { Margin = new Thickness(18) };
            var titleBox = AddMetadataField(panel, "Title", selectedGame.Title);
            var platformBox = AddMetadataField(panel, "Platform", selectedGame.Platform);
            var genreBox = AddMetadataField(panel, "Genre", selectedGame.Genre);
            var yearBox = AddMetadataField(panel, "Release year", selectedGame.ReleaseYear?.ToString() ?? string.Empty);
            var tagsBox = AddMetadataField(panel, "Tags (comma separated)", string.Join(", ", selectedGame.Tags));
            var collectionsBox = AddMetadataField(panel, "Collections (comma separated)", string.Join(", ", selectedGame.Collections));

            var profileChoices = new List<ProfileChoice> { new(string.Empty, "Emulator default") };
            var selectedEmulator = _emulatorManager?.GetAll().FirstOrDefault(emulator =>
                string.Equals(emulator.Id, selectedGame.EmulatorId, StringComparison.OrdinalIgnoreCase));
            if (selectedEmulator?.Profiles != null)
                profileChoices.AddRange(selectedEmulator.Profiles.Select(profile =>
                    new ProfileChoice(profile.Id, string.IsNullOrWhiteSpace(profile.Name) ? profile.Id : profile.Name)));
            var profileCombo = new ComboBox
            {
                ItemsSource = profileChoices,
                DisplayMemberPath = "Display",
                SelectedItem = profileChoices.FirstOrDefault(choice => string.Equals(choice.Id, selectedGame.EmulatorProfileId, StringComparison.OrdinalIgnoreCase)) ?? profileChoices[0],
                Margin = new Thickness(0, 2, 0, 12)
            };
            panel.Children.Add(new TextBlock { Text = "Emulator profile", Foreground = System.Windows.Media.Brushes.White, Margin = new Thickness(0, 0, 0, 4) });
            panel.Children.Add(profileCombo);

            var saveButton = new Button { Content = "SAVE", Width = 100, IsDefault = true, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) };
            saveButton.Click += (_, _) =>
            {
                string title = titleBox.Text.Trim();
                if (title.Length == 0)
                {
                    MessageBox.Show("Title cannot be empty.", "Edit Metadata", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                int? year = int.TryParse(yearBox.Text.Trim(), out int parsedYear) ? parsedYear : null;
                selectedGame.Title = title;
                selectedGame.Platform = platformBox.Text.Trim();
                selectedGame.Genre = genreBox.Text.Trim();
                selectedGame.ReleaseYear = year;
                selectedGame.Tags = SplitValues(tagsBox.Text);
                selectedGame.Collections = SplitValues(collectionsBox.Text);
                selectedGame.EmulatorProfileId = (profileCombo.SelectedItem as ProfileChoice)?.Id ?? string.Empty;
                try
                {
                    _gameDatabase?.UpdateGameMetadata(selectedGame);
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Metadata could not be saved: {ex.Message}", "Edit Metadata", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }
                dialog.DialogResult = true;
                dialog.Close();
            };
            panel.Children.Add(saveButton);
            dialog.Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            if (dialog.ShowDialog() == true)
            {
                LoadFilterOptions();
                ApplyFilters();
                bool stillShown = GameListView.ItemsSource is IEnumerable<Game> items && items.Contains(selectedGame);
                if (stillShown)
                {
                    GameListView.SelectedItem = selectedGame;
                    ShowGameDetails(selectedGame);
                }
                else
                {
                    ClearGameDetails();
                }
            }
        }

        private void RefreshDetails(Game game)
        {
            ShowGameDetails(game);
        }

        private static TextBox AddMetadataField(StackPanel panel, string label, string value)
        {
            panel.Children.Add(new TextBlock { Text = label, Foreground = System.Windows.Media.Brushes.White, Margin = new Thickness(0, 0, 0, 4) });
            var box = new TextBox { Text = value, Padding = new Thickness(5), Margin = new Thickness(0, 0, 0, 12) };
            panel.Children.Add(box);
            return box;
        }

        private static List<string> SplitValues(string text) => text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        private sealed record ProfileChoice(string Id, string Display);
    }
}
