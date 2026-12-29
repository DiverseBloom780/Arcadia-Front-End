using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Arcadia.Core.Models;
using Arcadia.Core.Services;
using Microsoft.Win32;

namespace Arcadia.UI.Windows
{
    public partial class EmulatorManagerWindow : Window
    {
        private readonly EmulatorManagerService _service;

        public EmulatorManagerWindow(EmulatorManagerService service, string? presetPlatform = null)
        {
            InitializeComponent();
            _service = service;
            RefreshList();
            if (!string.IsNullOrWhiteSpace(presetPlatform)) StartNewEmulator(presetPlatform.Trim());
        }

        private void RefreshList(string? selectId = null)
        {
            EmulatorList.ItemsSource = _service.GetAll().ToList();
            if (selectId != null)
                EmulatorList.SelectedItem = ((System.Collections.Generic.IEnumerable<Emulator>)EmulatorList.ItemsSource)
                    .FirstOrDefault(item => item.Id == selectId);
        }

        private void EmulatorList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (EmulatorList.SelectedItem is not Emulator emulator) return;
            NameBox.Text = emulator.Name;
            ExecutableBox.Text = emulator.ExecutablePath;
            PlatformsBox.Text = string.Join(", ", emulator.SupportedPlatforms ?? Enumerable.Empty<string>());
            ExtensionsBox.Text = string.Join(", ", emulator.SupportedExtensions ?? Enumerable.Empty<string>());
            TemplateBox.Text = emulator.CommandLineTemplate;
            WorkingDirectoryBox.Text = emulator.WorkingDirectory;
            ValidationText.Text = string.Empty;
        }

        private void NewEmulator_Click(object sender, RoutedEventArgs e)
        {
            StartNewEmulator(null);
        }

        private void StartNewEmulator(string? platform)
        {
            EmulatorList.SelectedItem = null;
            NameBox.Clear(); ExecutableBox.Clear(); PlatformsBox.Text = platform ?? string.Empty;
            ExtensionsBox.Clear(); TemplateBox.Text = "{rom}"; WorkingDirectoryBox.Clear();
            ValidationText.Text = platform == null
                ? "Enter the executable, supported platforms, and file extensions."
                : $"Add an emulator for {platform}. Enter the name, executable and file extensions.";
            NameBox.Focus();
        }

        private void BrowseExecutable_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog { Filter = "Applications (*.exe)|*.exe|All files (*.*)|*.*", Title = "Select Emulator Executable" };
            if (dialog.ShowDialog(this) == true)
            {
                ExecutableBox.Text = dialog.FileName;
                if (string.IsNullOrWhiteSpace(NameBox.Text)) NameBox.Text = System.IO.Path.GetFileNameWithoutExtension(dialog.FileName);
                if (string.IsNullOrWhiteSpace(WorkingDirectoryBox.Text)) WorkingDirectoryBox.Text = System.IO.Path.GetDirectoryName(dialog.FileName);
            }
        }

        private void SaveEmulator_Click(object sender, RoutedEventArgs e)
        {
            var emulator = EmulatorList.SelectedItem as Emulator ?? new Emulator();
            emulator.Name = NameBox.Text;
            emulator.ExecutablePath = ExecutableBox.Text;
            emulator.SupportedPlatforms = Split(PlatformsBox.Text, false);
            emulator.SupportedExtensions = Split(ExtensionsBox.Text, true);
            emulator.CommandLineTemplate = TemplateBox.Text;
            emulator.WorkingDirectory = WorkingDirectoryBox.Text;
            var validation = _service.Validate(emulator);
            if (!validation.IsValid)
            {
                ValidationText.Text = string.Join(Environment.NewLine, validation.Errors);
                return;
            }
            try
            {
                _service.Save(emulator);
                RefreshList(emulator.Id);
                FooterStatus.Text = "Emulator configuration saved.";
            }
            catch (Exception ex) { ValidationText.Text = $"Save failed: {ex.Message}"; }
        }

        private void RemoveEmulator_Click(object sender, RoutedEventArgs e)
        {
            if (EmulatorList.SelectedItem is not Emulator emulator) { FooterStatus.Text = "Select an emulator to remove."; return; }
            if (MessageBox.Show($"Remove the saved configuration for {emulator.Name}? Existing games and files will be kept.",
                    "Remove Emulator", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            try
            {
                _service.Remove(emulator.Id);
                RefreshList();
                NewEmulator_Click(sender, e);
                FooterStatus.Text = "Emulator configuration removed.";
            }
            catch (InvalidOperationException ex)
            {
                FooterStatus.Text = ex.Message;
            }
            catch (Exception ex)
            {
                FooterStatus.Text = $"Could not remove emulator: {ex.Message}";
            }
        }

        private void DetectEmulators_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var knownPaths = _service.GetAll().Select(item => item.ExecutablePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var found = _service.DetectSupported().Where(item => !knownPaths.Contains(item.ExecutablePath)).ToList();
                foreach (var emulator in found) _service.Save(emulator);
                RefreshList(found.FirstOrDefault()?.Id);
                FooterStatus.Text = found.Count == 0 ? "No new supported emulators found." : $"Added {found.Count} detected emulator(s).";
            }
            catch (Exception ex) { FooterStatus.Text = $"Detection failed: {ex.Message}"; }
        }

        private static System.Collections.Generic.List<string> Split(string text, bool extensions) => text
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(value => extensions && !value.StartsWith('.') ? "." + value : value).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        private void Done_Click(object sender, RoutedEventArgs e) => Close();
    }
}
