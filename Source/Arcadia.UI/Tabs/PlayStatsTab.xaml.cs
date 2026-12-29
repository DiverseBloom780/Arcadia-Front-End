using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Arcadia.Core.Services;

namespace Arcadia.UI.Tabs
{
    /// <summary>
    /// Read-only play activity view built from the local library records.
    /// It never writes to the database and makes no network requests.
    /// </summary>
    public partial class PlayStatsTab : UserControl
    {
        private readonly GameDatabase _database;
        private readonly PlayStatsService _service = new();

        public PlayStatsTab(GameDatabase database)
        {
            _database = database ?? throw new ArgumentNullException(nameof(database));
            InitializeComponent();
            Refresh();
        }

        private void Refresh_Click(object sender, RoutedEventArgs e) => Refresh();

        private void Refresh()
        {
            var stats = _service.Build(_database.GetAllGames());
            TotalGamesText.Text = stats.TotalGames.ToString("N0");
            TotalHoursText.Text = $"{stats.TotalHours:0.#} h";
            TotalSessionsText.Text = stats.TotalSessions.ToString("N0");
            FavoritesText.Text = stats.Favorites.ToString("N0");
            CompletionText.Text = stats.CompletedGames.ToString("N0");
            CompletionDetailText.Text = stats.MasteredGames > 0 ? $"{stats.MasteredGames} mastered" : "Completed or mastered";

            string summary = stats.TotalGames == 0
                ? "No games in the library yet."
                : $"{stats.PlayedGames} of {stats.TotalGames} titles played";
            if (stats.LastPlayed.HasValue) summary += $" · last played {stats.LastPlayed.Value:yyyy-MM-dd HH:mm}";
            PlayedSummaryText.Text = summary;

            EmptyLibraryText.Visibility = stats.TotalGames == 0 ? Visibility.Visible : Visibility.Collapsed;

            MostPlayedList.ItemsSource = stats.MostPlayed.Select(entry => new PlayStatLine
            {
                Title = entry.Title,
                Subtitle = entry.Platform,
                Value = $"{entry.Hours:0.#} h",
                Detail = $"{entry.Sessions} session{(entry.Sessions == 1 ? string.Empty : "s")}"
            }).ToList();
            MostPlayedEmptyText.Visibility = stats.MostPlayed.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            RecentlyPlayedList.ItemsSource = stats.RecentlyPlayed.Select(entry => new PlayStatLine
            {
                Title = entry.Title,
                Subtitle = entry.Platform,
                Value = entry.LastPlayed?.ToString("yyyy-MM-dd HH:mm") ?? string.Empty,
                Detail = $"{entry.Hours:0.#} h · {entry.Sessions} session{(entry.Sessions == 1 ? string.Empty : "s")}"
            }).ToList();
            RecentlyPlayedEmptyText.Visibility = stats.RecentlyPlayed.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            int maxCount = stats.Platforms.Count > 0 ? stats.Platforms.Max(item => item.GameCount) : 0;
            PlatformStatsList.ItemsSource = stats.Platforms.Select(item => new PlatformBarLine
            {
                Platform = item.Platform,
                Summary = $"{item.GameCount} title{(item.GameCount == 1 ? string.Empty : "s")} · {item.Hours:0.#} h",
                BarWidth = maxCount > 0 ? 280.0 * item.GameCount / maxCount : 0
            }).ToList();
        }
    }

    public sealed class PlayStatLine
    {
        public string Title { get; init; } = string.Empty;
        public string Subtitle { get; init; } = string.Empty;
        public string Value { get; init; } = string.Empty;
        public string Detail { get; init; } = string.Empty;
    }

    public sealed class PlatformBarLine
    {
        public string Platform { get; init; } = string.Empty;
        public string Summary { get; init; } = string.Empty;
        public double BarWidth { get; init; }
    }
}
