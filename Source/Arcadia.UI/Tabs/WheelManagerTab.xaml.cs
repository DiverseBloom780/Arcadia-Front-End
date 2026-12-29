using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Arcadia.Core.Models;
using Arcadia.Core.Services;
using Arcadia.Emulators;

namespace Arcadia.UI.Tabs
{
    /// <summary>
    /// Orders the system wheel and sets which systems the Game Wheel shows.
    /// Changes save immediately to the Arcadia-owned wheel configuration file.
    /// </summary>
    public partial class WheelManagerTab : UserControl
    {
        private readonly GameDatabase _database;
        private readonly EmulatorManagerService _emulatorManager;
        private readonly WheelManagerService _wheelManager;
        private readonly ObservableCollection<WheelSystemRow> _rows = new();
        private bool _rebuilding;

        public WheelManagerTab(GameDatabase database, EmulatorManagerService emulatorManager, WheelManagerService wheelManager)
        {
            _database = database ?? throw new ArgumentNullException(nameof(database));
            _emulatorManager = emulatorManager ?? throw new ArgumentNullException(nameof(emulatorManager));
            _wheelManager = wheelManager ?? throw new ArgumentNullException(nameof(wheelManager));
            InitializeComponent();
            SystemsList.ItemsSource = _rows;
            LoadSystems();
        }

        private void LoadSystems()
        {
            _rebuilding = true;
            try
            {
                foreach (var existing in _rows) existing.EnabledChanged -= Row_EnabledChanged;
                _rows.Clear();
                var games = _database.GetAllGames();
                var installed = new List<Emulator>(_emulatorManager.GetAll());
                foreach (var detected in EmulatorCatalog.DetectInstalled())
                {
                    if (!installed.Any(existing => string.Equals(existing.ExecutablePath, detected.ExecutablePath, StringComparison.OrdinalIgnoreCase)))
                        installed.Add(detected);
                }
                var recommendations = new EmulatorRecommendationService().Recommend(games, EmulatorDownloadCatalog.Entries, installed);
                var counts = recommendations.ToDictionary(item => item.SystemName, item => item.GameCount, StringComparer.OrdinalIgnoreCase);
                var settings = _wheelManager.Synchronize(recommendations.Select(item => item.SystemName));
                for (int index = 0; index < settings.Count; index++)
                {
                    var setting = settings[index];
                    int gameCount = counts.TryGetValue(setting.SystemName, out int count) ? count : 0;
                    var row = new WheelSystemRow(
                        systemName: setting.SystemName,
                        glyph: SystemsTab.GetSystemGlyph(setting.SystemName),
                        tileBrush: SystemsTab.CreateTileBrush(setting.SystemName),
                        titleSubtitle: gameCount == 0 ? "No titles in library yet" : $"{gameCount} title{(gameCount == 1 ? string.Empty : "s")} in library",
                        titleCountText: gameCount.ToString(),
                        enabled: setting.Enabled,
                        rank: index + 1,
                        canMoveUp: index > 0,
                        canMoveDown: index < settings.Count - 1);
                    row.EnabledChanged += Row_EnabledChanged;
                    _rows.Add(row);
                }
                EmptyText.Visibility = _rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            }
            catch (Exception ex)
            {
                StatusText.Text = "Wheel systems could not be loaded: " + ex.Message;
                return;
            }
            finally
            {
                _rebuilding = false;
            }
            UpdateStatus("Wheel settings save automatically.");
        }

        private void Row_EnabledChanged(object? sender, bool enabled)
        {
            if (_rebuilding || sender is not WheelSystemRow row) return;
            _wheelManager.SetEnabled(row.SystemName, enabled);
            SaveAndReport($"{row.SystemName} {(enabled ? "shown in" : "hidden from")} the Game Wheel.");
        }

        private void MoveUp_Click(object sender, RoutedEventArgs e) => MoveRow(sender, up: true);

        private void MoveDown_Click(object sender, RoutedEventArgs e) => MoveRow(sender, up: false);

        private void MoveRow(object sender, bool up)
        {
            if ((sender as FrameworkElement)?.DataContext is not WheelSystemRow row) return;
            bool moved = up ? _wheelManager.MoveUp(row.SystemName) : _wheelManager.MoveDown(row.SystemName);
            if (!moved) return;
            SaveAndReport($"{row.SystemName} moved {(up ? "up" : "down")}.");
            ReloadRows();
        }

        private void EnableAll_Click(object sender, RoutedEventArgs e)
        {
            _wheelManager.EnableAll();
            SaveAndReport("All systems are now shown in the Game Wheel.");
            ReloadRows();
        }

        private void DisableAll_Click(object sender, RoutedEventArgs e)
        {
            _wheelManager.DisableAll();
            SaveAndReport("All systems are now hidden from the Game Wheel.");
            ReloadRows();
        }

        private void Refresh_Click(object sender, RoutedEventArgs e) => LoadSystems();

        private void ReloadRows() => LoadSystems();

        private void SaveAndReport(string message)
        {
            try
            {
                _wheelManager.Save();
                UpdateStatus(message);
            }
            catch (Exception ex)
            {
                StatusText.Text = "Wheel settings could not be saved: " + ex.Message;
            }
        }

        private void UpdateStatus(string message)
        {
            int enabled = _wheelManager.Systems.Count(setting => setting.Enabled);
            int total = _wheelManager.Systems.Count;
            StatusText.Text = $"{message} {enabled} of {total} system{(total == 1 ? string.Empty : "s")} enabled.";
        }
    }

    public sealed class WheelSystemRow : INotifyPropertyChanged
    {
        private bool _enabled;

        public WheelSystemRow(string systemName, string glyph, Brush tileBrush, string titleSubtitle,
            string titleCountText, bool enabled, int rank, bool canMoveUp, bool canMoveDown)
        {
            SystemName = systemName;
            Glyph = glyph;
            TileBrush = tileBrush;
            TileSubtitle = titleSubtitle;
            TitleCountText = titleCountText;
            _enabled = enabled;
            Rank = rank;
            CanMoveUp = canMoveUp;
            CanMoveDown = canMoveDown;
        }

        public string SystemName { get; }
        public string Glyph { get; }
        public Brush TileBrush { get; }
        public string TileSubtitle { get; }
        public string TitleCountText { get; }
        public int Rank { get; }
        public bool CanMoveUp { get; }
        public bool CanMoveDown { get; }

        public bool Enabled
        {
            get => _enabled;
            set
            {
                if (_enabled == value) return;
                _enabled = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Enabled)));
                EnabledChanged?.Invoke(this, value);
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        public event EventHandler<bool>? EnabledChanged;
    }
}
