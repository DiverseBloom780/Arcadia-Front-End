using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Arcadia.Core.Services;

namespace Arcadia.UI.Tabs
{
    /// <summary>
    /// Lists Arcadia's built-in connectors and tools. Only the library connectors
    /// map to real scan settings; the rest are shown as included built-in features.
    /// </summary>
    public partial class PluginsTab : UserControl
    {
        private readonly PluginManagerService _pluginManager;
        private readonly Action? _pluginsChanged;
        private readonly List<PluginCardViewModel> _cards = new();
        private bool _ready;

        public PluginsTab(PluginManagerService pluginManager, Action? pluginsChanged = null)
        {
            _pluginManager = pluginManager ?? throw new ArgumentNullException(nameof(pluginManager));
            _pluginsChanged = pluginsChanged;
            InitializeComponent();
            LoadCards();
            FilterCombo.ItemsSource = new[] { "All plugins", "Library connectors", "Built-in tools" };
            FilterCombo.SelectedIndex = 0;
            _ready = true;
            ApplyFilter();
        }

        private void LoadCards()
        {
            _cards.Clear();
            foreach (var descriptor in _pluginManager.GetPlugins())
                _cards.Add(new PluginCardViewModel(descriptor));
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_ready) ApplyFilter();
        }

        private void FilterCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_ready) ApplyFilter();
        }

        private void ApplyFilter()
        {
            string search = SearchBox.Text.Trim();
            string filter = FilterCombo.SelectedItem as string ?? "All plugins";
            var shown = _cards
                .Where(card => (search.Length == 0 || Contains(card.Name, search) || Contains(card.Description, search) ||
                                Contains(card.Category, search)) && MatchesFilter(card.Category, filter))
                .ToList();
            PluginsList.ItemsSource = shown;
            PluginCountText.Text = $"{shown.Count} of {_cards.Count} plugins";
            EmptyText.Visibility = shown.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private static bool MatchesFilter(string category, string filter) => filter switch
        {
            "Library connectors" => category.StartsWith("Library connector", StringComparison.OrdinalIgnoreCase),
            "Built-in tools" => category.StartsWith("Built-in tool", StringComparison.OrdinalIgnoreCase),
            _ => true
        };

        private static bool Contains(string? value, string query) =>
            !string.IsNullOrWhiteSpace(value) && value.Contains(query, StringComparison.OrdinalIgnoreCase);

        private void TogglePlugin_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is not PluginCardViewModel card || !card.IsToggleable) return;
            bool next = !card.IsEnabled;
            try
            {
                _pluginManager.SetEnabled(card.Id, next);
                _pluginManager.Save();
                card.IsEnabled = next;
                _pluginsChanged?.Invoke();
                PluginStatusText.Text = $"{card.Name} {(next ? "enabled" : "disabled")}. Library scans use this setting on the next scan.";
            }
            catch (Exception ex)
            {
                PluginStatusText.Text = "Plugin setting could not be saved: " + ex.Message;
            }
        }
    }

    public sealed class PluginCardViewModel : INotifyPropertyChanged
    {
        private static readonly Brush MintBrush = Frozen(0x3D, 0xE0, 0xB4);
        private static readonly Brush AmberBrush = Frozen(0xFF, 0xB8, 0x6B);
        private static readonly Brush MutedBrush = Frozen(0x7C, 0x89, 0xA6);
        private bool _enabled;

        public PluginCardViewModel(PluginDescriptor descriptor)
        {
            Id = descriptor.Id;
            Name = descriptor.Name;
            Category = descriptor.Category;
            Description = descriptor.Description;
            IsToggleable = descriptor.IsToggleable;
            _enabled = descriptor.IsEnabled;
        }

        public string Id { get; }
        public string Name { get; }
        public string Category { get; }
        public string Description { get; }
        public bool IsToggleable { get; }

        public bool IsEnabled
        {
            get => _enabled;
            set
            {
                if (_enabled == value) return;
                _enabled = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsEnabled)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(StatusText)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(StatusBrush)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ActionText)));
            }
        }

        public string StatusText => !IsToggleable ? "INCLUDED" : (_enabled ? "ENABLED" : "DISABLED");
        public Brush StatusBrush => !IsToggleable ? MutedBrush : (_enabled ? MintBrush : AmberBrush);
        public string ActionText => _enabled ? "DISABLE" : "ENABLE";
        public Visibility ToggleVisibility => IsToggleable ? Visibility.Visible : Visibility.Collapsed;
        public Visibility IncludedVisibility => IsToggleable ? Visibility.Collapsed : Visibility.Visible;

        public event PropertyChangedEventHandler? PropertyChanged;

        private static Brush Frozen(byte red, byte green, byte blue)
        {
            var brush = new SolidColorBrush(Color.FromRgb(red, green, blue));
            brush.Freeze();
            return brush;
        }
    }
}
