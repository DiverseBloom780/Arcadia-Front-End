using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Arcadia.Core.Models;
using Arcadia.Core.Services;
using Arcadia.Emulators;
using Arcadia.Launchers;
using Arcadia.UI.Tabs;
using WinForms = System.Windows.Forms;

namespace Arcadia.UI.Windows
{
    public partial class RomImportWindow : Window
    {
        private readonly EmulatorManagerService _emulators;
        private readonly RomImportService _importer;
        private readonly GameDatabase? _database;
        private CancellationTokenSource? _cancellation;
        private bool _refreshing;

        public RomImportWindow(EmulatorManagerService emulators, RomImportService importer, GameDatabase? database = null)
        {
            InitializeComponent();
            _emulators = emulators;
            _importer = importer;
            _database = database;
            LoadPlatforms();
            LoadEmulators();
        }

        private void BrowseFolder_Click(object sender, RoutedEventArgs e)
        {
            using var dialog = new WinForms.FolderBrowserDialog { Description = "Select the folder containing ROM files", UseDescriptionForTitle = true };
            if (dialog.ShowDialog() == WinForms.DialogResult.OK) FolderBox.Text = dialog.SelectedPath;
        }

        private void LoadPlatforms()
        {
            _refreshing = true;
            try
            {
                string? current = PlatformCombo.SelectedItem as string;
                var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var emulator in GetKnownEmulators())
                    foreach (string platform in emulator.SupportedPlatforms ?? new List<string>())
                        AddSystemName(names, platform);
                foreach (var entry in EmulatorCatalog.Entries)
                    foreach (string platform in entry.Platforms)
                        AddSystemName(names, platform);
                foreach (var entry in EmulatorDownloadCatalog.Entries)
                    foreach (string platform in entry.Platforms)
                        AddSystemName(names, platform);
                if (_database != null)
                {
                    foreach (var game in _database.GetAllGames())
                        AddSystemName(names, game.Platform);
                }
                var platforms = names.OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToList();
                PlatformCombo.ItemsSource = platforms;
                var selected = current == null ? null : platforms.FirstOrDefault(name => name.Equals(current, StringComparison.OrdinalIgnoreCase));
                PlatformCombo.SelectedItem = selected ?? platforms.FirstOrDefault();
            }
            catch (Exception ex)
            {
                StatusText.Text = "Systems could not be loaded: " + ex.Message;
            }
            finally
            {
                _refreshing = false;
            }
        }

        private static void AddSystemName(HashSet<string> names, string? platform)
        {
            string system = EmulatorRecommendationService.NormalizeSystem(platform);
            if (system.Length == 0 || system.Equals("Unknown", StringComparison.OrdinalIgnoreCase) ||
                system.Equals("Other", StringComparison.OrdinalIgnoreCase)) return;
            names.Add(system);
        }

        private List<Emulator> GetKnownEmulators()
        {
            var known = _emulators.GetAll().ToList();
            foreach (var detected in EmulatorCatalog.DetectInstalled())
            {
                if (known.Any(existing => string.Equals(existing.ExecutablePath, detected.ExecutablePath, StringComparison.OrdinalIgnoreCase)))
                    continue;
                known.Add(detected);
            }
            return known;
        }

        private void LoadEmulators(string? selectId = null)
        {
            string? previousId = selectId ?? (EmulatorCombo.SelectedItem as EmulatorChoice)?.Id;
            _refreshing = true;
            try
            {
                var saved = _emulators.GetAll().ToList();
                var choices = new List<EmulatorChoice>();
                foreach (var emulator in saved)
                {
                    string display = string.IsNullOrWhiteSpace(emulator.Version)
                        ? emulator.Name
                        : $"{emulator.Name} {emulator.Version}";
                    choices.Add(new EmulatorChoice(emulator.Id, display, emulator));
                }
                foreach (var detected in EmulatorCatalog.DetectInstalled())
                {
                    if (saved.Any(existing => string.Equals(existing.ExecutablePath, detected.ExecutablePath, StringComparison.OrdinalIgnoreCase)))
                        continue;
                    string display = (string.IsNullOrWhiteSpace(detected.Version) ? detected.Name : $"{detected.Name} {detected.Version}") + " (installed)";
                    choices.Add(new EmulatorChoice(detected.Id, display, detected, true));
                }
                EmulatorCombo.ItemsSource = choices;
                EmulatorCombo.SelectedItem = choices.FirstOrDefault(choice => string.Equals(choice.Id, previousId, StringComparison.OrdinalIgnoreCase))
                    ?? choices.FirstOrDefault();
            }
            finally
            {
                _refreshing = false;
            }
            ApplyEmulatorChoice(EmulatorCombo.SelectedItem as EmulatorChoice);
        }

        private void EmulatorCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_refreshing) return;
            ApplyEmulatorChoice(EmulatorCombo.SelectedItem as EmulatorChoice);
        }

        private void PlatformCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_refreshing) return;
            UpdateSelectionHint();
        }

        private void ApplyEmulatorChoice(EmulatorChoice? choice)
        {
            var emulator = choice?.Emulator;
            if (emulator == null)
            {
                ExtensionsBox.Text = string.Empty;
                UpdateSelectionHint();
                return;
            }
            ExtensionsBox.Text = string.Join(", ", emulator.SupportedExtensions ?? Enumerable.Empty<string>());
            AlignPlatformWithEmulator(emulator);
            UpdateSelectionHint();
        }

        private void AlignPlatformWithEmulator(Emulator emulator)
        {
            var supported = emulator.SupportedPlatforms ?? new List<string>();
            if (supported.Count == 0) return;
            string? current = PlatformCombo.SelectedItem as string;
            if (!string.IsNullOrWhiteSpace(current) && supported.Any(platform => IsSameSystem(platform, current))) return;
            var platforms = PlatformCombo.Items.OfType<string>().ToList();
            string first = EmulatorRecommendationService.NormalizeSystem(supported[0]);
            var match = platforms.FirstOrDefault(name => name.Equals(first, StringComparison.OrdinalIgnoreCase))
                ?? platforms.FirstOrDefault(name => IsSameSystem(name, first));
            if (match != null) PlatformCombo.SelectedItem = match;
        }

        private void UpdateSelectionHint()
        {
            if (SelectionHintText == null) return;
            var choice = EmulatorCombo.SelectedItem as EmulatorChoice;
            string platform = PlatformCombo.SelectedItem as string ?? string.Empty;
            if (choice?.Emulator == null)
            {
                SelectionHintText.Text = "Choose an emulator. Use MANAGE EMULATORS to add one.";
                return;
            }
            if (choice.NeedsSave)
            {
                SelectionHintText.Text = $"{choice.Emulator.Name} is installed on this PC. Arcadia will save it to Emulator Manager when you import.";
                return;
            }
            if (platform.Length > 0 && !(choice.Emulator.SupportedPlatforms ?? new List<string>()).Any(item => IsSameSystem(item, platform)))
            {
                SelectionHintText.Text = $"{choice.Emulator.Name} is not marked for {platform}, but Arcadia can still use it.";
                return;
            }
            SelectionHintText.Text = "Ready to import. Choose a ROM folder and press IMPORT ROMS.";
        }

        private static bool IsSameSystem(string? left, string? right) =>
            string.Equals(EmulatorRecommendationService.NormalizeSystem(left),
                EmulatorRecommendationService.NormalizeSystem(right), StringComparison.OrdinalIgnoreCase);

        private void ManageEmulators_Click(object sender, RoutedEventArgs e)
        {
            string? previousId = (EmulatorCombo.SelectedItem as EmulatorChoice)?.Id;
            string? preset = EmulatorCombo.Items.Count == 0 ? PlatformCombo.SelectedItem as string : null;
            new EmulatorManagerWindow(_emulators, preset) { Owner = this }.ShowDialog();
            LoadPlatforms();
            LoadEmulators(previousId);
        }

        private async void Import_Click(object sender, RoutedEventArgs e)
        {
            if (_cancellation != null) { _cancellation.Cancel(); StatusText.Text = "Canceling import…"; return; }
            if (PlatformCombo.SelectedItem is not string platform || string.IsNullOrWhiteSpace(platform))
            {
                StatusText.Text = "Choose a platform first.";
                return;
            }
            if (EmulatorCombo.SelectedItem is not EmulatorChoice choice || choice.Emulator == null)
            {
                StatusText.Text = "Add or select an emulator first.";
                return;
            }
            string folder = FolderBox.Text.Trim();
            if (folder.Length == 0 || !Directory.Exists(folder))
            {
                StatusText.Text = "Choose a ROM folder first.";
                return;
            }
            var emulator = choice.Emulator;
            bool savedDetectedEmulator = false;
            if (choice.NeedsSave)
            {
                try
                {
                    _emulators.Save(emulator);
                    savedDetectedEmulator = true;
                }
                catch (Exception ex)
                {
                    StatusText.Text = "Emulator could not be saved: " + ex.Message;
                    return;
                }
            }
            _cancellation = new CancellationTokenSource();
            ImportButton.Content = "CANCEL IMPORT";
            ImportProgress.IsIndeterminate = true;
            try
            {
                var progress = new Progress<RomImportProgress>(value =>
                    StatusText.Text = $"Checked {value.FilesChecked} ROMs · {value.GamesAdded} added · {Path.GetFileName(value.CurrentPath)}");
                var result = await _importer.ImportAsync(folder, platform, emulator,
                    ExtensionsBox.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
                    RecursiveCheck.IsChecked == true, progress, _cancellation.Token);
                StatusText.Text = result.IsCanceled ? "Import canceled." :
                    $"Import complete · {result.GamesAdded} added · {result.DuplicatesSkipped} duplicates skipped · {result.Errors.Count} errors.";
                if (result.Errors.Count > 0)
                    StatusText.Text += Environment.NewLine + string.Join(Environment.NewLine, result.Errors.Take(8).Select(error => $"{error.Path}: {error.Message}"));
                if (savedDetectedEmulator)
                    SelectionHintText.Text = $"{emulator.Name} was saved to Emulator Manager.";
            }
            catch (OperationCanceledException) { StatusText.Text = "Import canceled."; }
            catch (Exception ex) { StatusText.Text = $"Import failed: {ex.Message}"; }
            finally
            {
                _cancellation.Dispose();
                _cancellation = null;
                ImportButton.Content = "IMPORT ROMS";
                ImportProgress.IsIndeterminate = false;
                if (savedDetectedEmulator) LoadEmulators(emulator.Id);
            }
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            if (_cancellation != null) { _cancellation.Cancel(); StatusText.Text = "Canceling import. Wait for the current file to finish before closing."; return; }
            Close();
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (_cancellation != null)
            {
                e.Cancel = true;
                _cancellation.Cancel();
                StatusText.Text = "Canceling import. Wait for the current file to finish before closing.";
                return;
            }
            base.OnClosing(e);
        }

        protected override void OnClosed(EventArgs e)
        {
            base.OnClosed(e);
        }
    }
}
