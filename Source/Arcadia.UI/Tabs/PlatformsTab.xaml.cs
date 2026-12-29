using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Arcadia.Core.Models;
using Arcadia.Core.Services;
using Arcadia.Emulators;
using Arcadia.UI.Windows;
using Microsoft.Win32;

namespace Arcadia.UI.Tabs
{
    /// <summary>
    /// Shows each platform with its assigned emulator, editable launch settings, firmware notes
    /// and local notes. Changes stay inside Arcadia's own records and configuration files.
    /// </summary>
    public partial class PlatformsTab : UserControl
    {
        private readonly GameDatabase _database;
        private readonly EmulatorManagerService _emulatorManager;
        private readonly PlatformConfigService _platformConfig;
        private readonly ApplicationDataPaths _dataPaths;
        private readonly Dictionary<string, int> _gameCounts = new(StringComparer.OrdinalIgnoreCase);
        private List<Game> _games = new();
        private List<EmulatorChoice> _choices = new();
        private string? _currentSystem;
        private Emulator? _editingEmulator;
        private bool _refreshing;
        private bool _loading;

        public PlatformsTab(GameDatabase database, EmulatorManagerService emulatorManager,
            PlatformConfigService platformConfig, ApplicationDataPaths dataPaths)
        {
            _database = database ?? throw new ArgumentNullException(nameof(database));
            _emulatorManager = emulatorManager ?? throw new ArgumentNullException(nameof(emulatorManager));
            _platformConfig = platformConfig ?? throw new ArgumentNullException(nameof(platformConfig));
            _dataPaths = dataPaths ?? throw new ArgumentNullException(nameof(dataPaths));
            InitializeComponent();
            RefreshPlatforms();
        }

        private void RefreshPlatforms(string? selectSystem = null)
        {
            _refreshing = true;
            try
            {
                _games = _database.GetAllGames();
                _gameCounts.Clear();
                foreach (var game in _games)
                {
                    string system = EmulatorRecommendationService.NormalizeSystem(game.Platform);
                    if (system.Length == 0 || system.Equals("Unknown", StringComparison.OrdinalIgnoreCase) ||
                        system.Equals("Other", StringComparison.OrdinalIgnoreCase)) continue;
                    _gameCounts[system] = _gameCounts.TryGetValue(system, out int existing) ? existing + 1 : 1;
                }

                var emulators = GetKnownEmulators();
                var systems = new Dictionary<string, int>(_gameCounts, StringComparer.OrdinalIgnoreCase);
                foreach (var emulator in emulators)
                    foreach (string platform in emulator.SupportedPlatforms ?? new List<string>())
                        AddSystem(systems, platform);
                foreach (var entry in EmulatorCatalog.Entries)
                    foreach (string platform in entry.Platforms)
                        AddSystem(systems, platform);
                foreach (var entry in EmulatorDownloadCatalog.Entries)
                    foreach (string platform in entry.Platforms)
                        AddSystem(systems, platform);

                var rows = systems
                    .OrderByDescending(pair => pair.Value)
                    .ThenBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
                    .Select(pair => new PlatformRow
                    {
                        SystemName = pair.Key,
                        Title = pair.Key,
                        Subtitle = BuildSubtitle(pair.Key, pair.Value, emulators)
                    })
                    .ToList();
                PlatformList.ItemsSource = rows;
                string? target = selectSystem ?? _currentSystem;
                var selected = rows.FirstOrDefault(row => string.Equals(row.SystemName, target, StringComparison.OrdinalIgnoreCase))
                    ?? rows.FirstOrDefault();
                PlatformList.SelectedItem = selected;
                if (selected != null) LoadPlatform(selected.SystemName);
                else ClearPlatformPanel();
            }
            catch (Exception ex)
            {
                PlatformStatusText.Text = "Platforms could not be loaded: " + ex.Message;
            }
            finally
            {
                _refreshing = false;
            }
        }

        /// <summary>Returns saved emulators plus installed emulators found in common folders.</summary>
        private List<Emulator> GetKnownEmulators()
        {
            var known = _emulatorManager.GetAll().ToList();
            foreach (var detected in EmulatorCatalog.DetectInstalled())
            {
                if (known.Any(existing => string.Equals(existing.ExecutablePath, detected.ExecutablePath, StringComparison.OrdinalIgnoreCase)))
                    continue;
                known.Add(detected);
            }
            return known;
        }

        private static void AddSystem(Dictionary<string, int> systems, string? platform)
        {
            string system = EmulatorRecommendationService.NormalizeSystem(platform);
            if (system.Length == 0) return;
            if (!systems.ContainsKey(system)) systems[system] = 0;
        }

        private string BuildSubtitle(string system, int count, IReadOnlyList<Emulator> emulators)
        {
            string countText = count == 0 ? "No titles yet" : $"{count} title{(count == 1 ? string.Empty : "s")}";
            var config = _platformConfig.Get(system);
            Emulator? preferred = !string.IsNullOrWhiteSpace(config.PreferredEmulatorId)
                ? emulators.FirstOrDefault(emulator => string.Equals(emulator.Id, config.PreferredEmulatorId, StringComparison.OrdinalIgnoreCase))
                : null;
            preferred ??= emulators.FirstOrDefault(emulator => (emulator.SupportedPlatforms ?? new List<string>())
                .Any(platform => string.Equals(EmulatorRecommendationService.NormalizeSystem(platform), system, StringComparison.OrdinalIgnoreCase)));
            return preferred == null ? countText : $"{countText} · {preferred.Name}";
        }

        private void PlatformList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_refreshing) return;
            if (PlatformList.SelectedItem is PlatformRow row) LoadPlatform(row.SystemName);
            else ClearPlatformPanel();
        }

        private void LoadPlatform(string system)
        {
            _currentSystem = system;
            _loading = true;
            try
            {
                ConfigPanel.IsEnabled = true;
                var config = _platformConfig.Get(system);
                var savedIds = _emulatorManager.GetAll().Select(emulator => emulator.Id)
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);
                var emulators = GetKnownEmulators();
                _choices = new List<EmulatorChoice> { new(string.Empty, "No emulator assigned", null) };
                foreach (var emulator in emulators)
                {
                    string display = string.IsNullOrWhiteSpace(emulator.Version)
                        ? emulator.Name
                        : $"{emulator.Name} {emulator.Version}";
                    bool detected = !savedIds.Contains(emulator.Id);
                    if (detected) display += " (installed)";
                    _choices.Add(new EmulatorChoice(emulator.Id, display, emulator, detected));
                }

                EmulatorChoice? preferred = !string.IsNullOrWhiteSpace(config.PreferredEmulatorId)
                    ? _choices.FirstOrDefault(choice => string.Equals(choice.Id, config.PreferredEmulatorId, StringComparison.OrdinalIgnoreCase))
                    : null;
                preferred ??= _choices.Skip(1).FirstOrDefault(choice => (choice.Emulator?.SupportedPlatforms ?? new List<string>())
                    .Any(platform => string.Equals(EmulatorRecommendationService.NormalizeSystem(platform), system, StringComparison.OrdinalIgnoreCase)));
                preferred ??= _choices[0];

                EmulatorCombo.ItemsSource = _choices;
                EmulatorCombo.SelectedItem = preferred;
                NotesBox.Text = config.Notes;
                PlatformTitleText.Text = system;
                int count = _gameCounts.TryGetValue(system, out int found) ? found : 0;
                PlatformSummaryText.Text = count == 0
                    ? "No library titles use this platform yet. You can still prepare an emulator."
                    : $"{count} library title{(count == 1 ? string.Empty : "s")} use this platform.";
                PlatformStatusText.Text = "Platform settings are local to Arcadia. Firmware and game files stay on your computer.";
                ShowEmulator(preferred.Emulator);
            }
            finally
            {
                _loading = false;
            }
        }

        private void ClearPlatformPanel()
        {
            _currentSystem = null;
            _editingEmulator = null;
            ConfigPanel.IsEnabled = false;
            PlatformTitleText.Text = "Platforms";
            PlatformSummaryText.Text = "Select a platform on the left.";
            PlatformStatusText.Text = string.Empty;
        }

        private void EmulatorCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_loading) return;
            ShowEmulator((EmulatorCombo.SelectedItem as EmulatorChoice)?.Emulator);
            if (_editingEmulator != null && !string.IsNullOrWhiteSpace(_currentSystem))
                PlatformStatusText.Text = $"Select SAVE PLATFORM to keep {_editingEmulator.Name} as the emulator for {_currentSystem}.";
        }

        private void ShowEmulator(Emulator? emulator)
        {
            _editingEmulator = emulator;
            bool hasEmulator = emulator != null;
            EmulatorFieldsPanel.IsEnabled = hasEmulator;
            SaveEmulatorButton.IsEnabled = hasEmulator;
            if (emulator == null)
            {
                ExecutablePathBox.Text = string.Empty;
                WorkingDirectoryBox.Text = string.Empty;
                CommandLineBox.Text = string.Empty;
                ExtensionsBox.Text = string.Empty;
                FirmwareText.Text = "Choose an emulator above to see its firmware or BIOS notes. Arcadia never downloads firmware.";
                UpdateAssignButton();
                return;
            }

            ExecutablePathBox.Text = emulator.ExecutablePath;
            WorkingDirectoryBox.Text = emulator.WorkingDirectory;
            CommandLineBox.Text = emulator.CommandLineTemplate;
            ExtensionsBox.Text = string.Join(", ", emulator.SupportedExtensions ?? new List<string>());
            FirmwareText.Text = DescribeFirmware(emulator);
            UpdateAssignButton();
        }

        private void UpdateAssignButton()
        {
            int count = _currentSystem != null && _gameCounts.TryGetValue(_currentSystem, out int found) ? found : 0;
            AssignEmulatorButton.Content = count == 0
                ? "NO LIBRARY TITLES ON THIS PLATFORM"
                : $"SET EMULATOR ON {count} TITLE{(count == 1 ? string.Empty : "S")}";
            AssignEmulatorButton.IsEnabled = _editingEmulator != null && count > 0;
        }

        private string DescribeFirmware(Emulator emulator)
        {
            var lines = new List<string>();
            var requirements = emulator.BiosRequirements ?? new List<BiosRequirement>();
            if (requirements.Count > 0)
            {
                foreach (var requirement in requirements)
                {
                    string file = !string.IsNullOrWhiteSpace(requirement.FileName) ? requirement.FileName : requirement.Name;
                    bool present = !string.IsNullOrWhiteSpace(requirement.ExpectedPath) && File.Exists(requirement.ExpectedPath);
                    string name = string.IsNullOrWhiteSpace(requirement.Name) ? file : requirement.Name;
                    lines.Add($"{name} ({file}): {(present ? "found" : "not found")}" +
                              (string.IsNullOrWhiteSpace(requirement.ExpectedPath) ? string.Empty : " at " + requirement.ExpectedPath));
                }
            }
            else
            {
                var entry = FindDownloadEntry(emulator);
                if (entry != null && !string.IsNullOrWhiteSpace(entry.FirmwareNote))
                {
                    lines.Add(entry.FirmwareNote);
                }
                else
                {
                    var catalog = EmulatorCatalog.Match(emulator);
                    lines.Add(catalog == null
                        ? "No BIOS or firmware requirements are listed for this emulator."
                        : $"No BIOS files are listed for {catalog.Name}.");
                }
                lines.Add("Users supply their own legally obtained firmware and game files.");
            }
            lines.Add("Firmware folder: " + _dataPaths.BiosDirectory);
            return string.Join("\n", lines);
        }

        private static EmulatorDownloadEntry? FindDownloadEntry(Emulator emulator)
        {
            static string Compact(string? value) => new((value ?? string.Empty)
                .Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
            string name = Compact(emulator.Name);
            if (name.Length == 0) return null;
            return EmulatorDownloadCatalog.Entries.FirstOrDefault(entry =>
            {
                string candidate = Compact(entry.Name);
                return candidate.Length > 0 && (candidate == name ||
                    candidate.Contains(name, StringComparison.Ordinal) ||
                    name.Contains(candidate, StringComparison.Ordinal));
            });
        }

        private void BrowseExecutable_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog
            {
                Filter = "Windows executables (*.exe)|*.exe|All files (*.*)|*.*",
                Title = "Choose the emulator executable"
            };
            if (dialog.ShowDialog() != true) return;
            ExecutablePathBox.Text = dialog.FileName;
            string? directory = Path.GetDirectoryName(dialog.FileName);
            if (!string.IsNullOrWhiteSpace(directory)) WorkingDirectoryBox.Text = directory;
        }

        private void SaveEmulator_Click(object sender, RoutedEventArgs e)
        {
            if (_editingEmulator == null) return;
            var emulator = _editingEmulator;
            emulator.ExecutablePath = ExecutablePathBox.Text.Trim();
            emulator.WorkingDirectory = WorkingDirectoryBox.Text.Trim();
            emulator.CommandLineTemplate = CommandLineBox.Text.Trim();
            emulator.SupportedExtensions = ExtensionsBox.Text
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
            var validation = _emulatorManager.Validate(emulator);
            if (!validation.IsValid)
            {
                PlatformStatusText.Text = "Emulator not saved: " + string.Join(" ", validation.Errors);
                return;
            }
            try
            {
                _emulatorManager.Save(emulator);
                ExecutablePathBox.Text = emulator.ExecutablePath;
                WorkingDirectoryBox.Text = emulator.WorkingDirectory;
                CommandLineBox.Text = emulator.CommandLineTemplate;
                ExtensionsBox.Text = string.Join(", ", emulator.SupportedExtensions);
                PlatformStatusText.Text = $"Saved {emulator.Name}. The launch template applies to every game that uses this emulator.";
            }
            catch (Exception ex)
            {
                PlatformStatusText.Text = "Emulator could not be saved: " + ex.Message;
            }
        }

        private void AddEmulator_Click(object sender, RoutedEventArgs e)
        {
            if (_currentSystem == null) return;
            string system = _currentSystem;
            var existingIds = _emulatorManager.GetAll().Select(emulator => emulator.Id)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            try
            {
                new EmulatorManagerWindow(_emulatorManager, system) { Owner = Window.GetWindow(this) }.ShowDialog();
            }
            catch (Exception ex)
            {
                PlatformStatusText.Text = "Emulator Manager could not be opened: " + ex.Message;
                return;
            }
            var added = _emulatorManager.GetAll()
                .Where(emulator => !existingIds.Contains(emulator.Id))
                .OrderByDescending(emulator => (emulator.SupportedPlatforms ?? new List<string>())
                    .Any(platform => string.Equals(EmulatorRecommendationService.NormalizeSystem(platform), system, StringComparison.OrdinalIgnoreCase)))
                .FirstOrDefault();
            RefreshPlatforms(system);
            if (added == null) return;
            var choice = _choices.FirstOrDefault(item => string.Equals(item.Id, added.Id, StringComparison.OrdinalIgnoreCase));
            if (choice == null) return;
            _loading = true;
            EmulatorCombo.SelectedItem = choice;
            _loading = false;
            ShowEmulator(choice.Emulator);
            PlatformStatusText.Text = $"Select SAVE PLATFORM to keep {added.Name} as the emulator for {system}.";
        }

        private void SavePlatform_Click(object sender, RoutedEventArgs e)
        {
            if (_currentSystem == null) return;
            string system = _currentSystem;
            try
            {
                var choice = EmulatorCombo.SelectedItem as EmulatorChoice;
                if (choice?.Emulator != null && choice.NeedsSave) _emulatorManager.Save(choice.Emulator);
                string emulatorId = choice?.Id ?? string.Empty;
                _platformConfig.Set(system, emulatorId, NotesBox.Text);
                _platformConfig.Save();
                RefreshPlatforms(system);
                PlatformStatusText.Text = $"Saved platform settings for {system}.";
            }
            catch (Exception ex)
            {
                PlatformStatusText.Text = "Platform settings could not be saved: " + ex.Message;
            }
        }

        private void AssignEmulator_Click(object sender, RoutedEventArgs e)
        {
            if (_currentSystem == null || _editingEmulator == null) return;
            string system = _currentSystem;
            var matchingIds = _games
                .Where(game => string.Equals(EmulatorRecommendationService.NormalizeSystem(game.Platform), system, StringComparison.OrdinalIgnoreCase))
                .Select(game => game.Id)
                .Distinct(StringComparer.Ordinal)
                .ToList();
            if (matchingIds.Count == 0) return;
            var confirm = MessageBox.Show(
                $"Set {_editingEmulator.Name} as the selected emulator for {matchingIds.Count} {system} title{(matchingIds.Count == 1 ? string.Empty : "s")}?\n\nLaunch type and file paths do not change.",
                "Assign Emulator", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
            if (confirm != MessageBoxResult.Yes) return;
            try
            {
                var choice = EmulatorCombo.SelectedItem as EmulatorChoice;
                if (choice?.Emulator != null && choice.NeedsSave) _emulatorManager.Save(choice.Emulator);
                int updated = _database.UpdateEmulatorForGames(matchingIds, _editingEmulator.Id);
                _platformConfig.Set(system, _editingEmulator.Id, NotesBox.Text);
                _platformConfig.Save();
                PlatformStatusText.Text = $"Updated {updated} title{(updated == 1 ? string.Empty : "s")} on {system} to use {_editingEmulator.Name}.";
            }
            catch (Exception ex)
            {
                PlatformStatusText.Text = "Library titles were not updated: " + ex.Message;
            }
        }
    }

    public sealed class PlatformRow
    {
        public string SystemName { get; init; } = string.Empty;
        public string Title { get; init; } = string.Empty;
        public string Subtitle { get; init; } = string.Empty;
    }

    public sealed class EmulatorChoice
    {
        public EmulatorChoice(string id, string display, Emulator? emulator, bool needsSave = false)
        {
            Id = id;
            Display = display;
            Emulator = emulator;
            NeedsSave = needsSave;
        }

        public string Id { get; }
        public string Display { get; }
        public Emulator? Emulator { get; }
        public bool NeedsSave { get; }
    }
}
