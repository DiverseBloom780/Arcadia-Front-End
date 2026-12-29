using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Arcadia.SmartWizard;

namespace Arcadia.UI.Tabs
{
    public partial class SmartWizardTab : UserControl
    {
        private readonly SmartWizardService _wizardService;
        private readonly Action<int, int>? _runtimeVirtualizationSample;
        private CancellationTokenSource? _diagnosticCancellation;

        public SmartWizardTab(SmartWizardService wizardService, Action<int, int>? runtimeVirtualizationSample = null)
        {
            InitializeComponent();
            _wizardService = wizardService;
            _runtimeVirtualizationSample = runtimeVirtualizationSample;
            Loaded += async (_, _) => await RunDiagnosticsAsync();
        }

        private void Diagnose_Click(object sender, RoutedEventArgs e) => _ = RunDiagnosticsAsync();

        private void CancelDiagnostics_Click(object sender, RoutedEventArgs e) => _diagnosticCancellation?.Cancel();

        private async void Ask_Click(object sender, RoutedEventArgs e) => await AskAssistantAsync();

        private void AssistantInput_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter) return;
            _ = AskAssistantAsync();
            e.Handled = true;
        }

        private async Task AskAssistantAsync()
        {
            try
            {
                var suggestions = (SuggestionsList.ItemsSource as IEnumerable<WizardSuggestion>)?.ToList()
                    ?? new List<WizardSuggestion>();
                var reply = await _wizardService.AskAsync(AssistantInput.Text, suggestions);
                SuggestionsList.ItemsSource = reply.Suggestions;
                AssistantReplyText.Text = reply.Message;
            }
            catch (Exception ex)
            {
                AssistantReplyText.Text = $"The local assistant could not answer: {ex.Message}";
            }
        }

        private async Task RunDiagnosticsAsync()
        {
            if (_diagnosticCancellation != null) return;
            var cancellation = new CancellationTokenSource();
            _diagnosticCancellation = cancellation;
            DiagnoseButton.IsEnabled = false;
            CancelDiagnosticsButton.Visibility = Visibility.Visible;
            CancelDiagnosticsButton.IsEnabled = true;
            DiagnosticProgressBar.Visibility = Visibility.Visible;
            DiagnosticProgressBar.IsIndeterminate = true;
            DiagnosticProgressText.Text = "Starting diagnostics...";
            var progress = new Progress<DiagnosticProgress>(UpdateDiagnosticProgress);
            try
            {
                var suggestions = await _wizardService.GetSuggestionsAsync(cancellation.Token, progress);
                cancellation.Token.ThrowIfCancellationRequested();
                SuggestionsList.ItemsSource = suggestions;
                AssistantReplyText.Text = string.Empty;
                if (_runtimeVirtualizationSample != null)
                {
                    await Dispatcher.Yield(DispatcherPriority.Background);
                    SuggestionsList.UpdateLayout();
                    _runtimeVirtualizationSample(suggestions.Count, CountRealizedRows(SuggestionsList));
                }
                DiagnosticProgressText.Text = suggestions.Count == 0
                    ? "Diagnostics complete · no issues found"
                    : $"Diagnostics complete · {suggestions.Count:N0} findings";
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
                DiagnosticProgressText.Text = "Diagnostics cancelled · existing results retained";
            }
            catch (Exception ex)
            {
                DiagnosticProgressText.Text = "Diagnostics failed";
                MessageBox.Show($"Smart Wizard diagnostics failed: {ex.Message}", "Smart Wizard", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                cancellation.Dispose();
                if (ReferenceEquals(_diagnosticCancellation, cancellation)) _diagnosticCancellation = null;
                DiagnoseButton.IsEnabled = true;
                CancelDiagnosticsButton.IsEnabled = false;
                CancelDiagnosticsButton.Visibility = Visibility.Collapsed;
                DiagnosticProgressBar.Visibility = Visibility.Collapsed;
            }
            
            void UpdateDiagnosticProgress(DiagnosticProgress value)
            {
                if (value.TotalItems > 0)
                {
                    DiagnosticProgressBar.IsIndeterminate = false;
                    DiagnosticProgressBar.Maximum = value.TotalItems;
                    DiagnosticProgressBar.Value = Math.Min(value.CompletedItems, value.TotalItems);
                    DiagnosticProgressText.Text = $"{value.Message} · {value.CompletedItems:N0}/{value.TotalItems:N0}";
                }
                else if (value.TotalProviders > 0)
                {
                    DiagnosticProgressBar.IsIndeterminate = false;
                    DiagnosticProgressBar.Maximum = value.TotalProviders;
                    DiagnosticProgressBar.Value = value.CompletedProviders;
                    DiagnosticProgressText.Text = $"{value.Message} · {value.CompletedProviders}/{value.TotalProviders}";
                }
                else
                {
                    DiagnosticProgressBar.IsIndeterminate = true;
                    DiagnosticProgressText.Text = value.Message;
                }
            }
        }

        private static int CountRealizedRows(DependencyObject parent)
        {
            int count = parent is ListBoxItem ? 1 : 0;
            for (int index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
                count += CountRealizedRows(VisualTreeHelper.GetChild(parent, index));
            return count;
        }

        private async void FixButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.DataContext is WizardSuggestion suggestion)
            {
                btn.IsEnabled = false;
                try
                {
                    if (!string.IsNullOrWhiteSpace(suggestion.EmulatorId) && suggestion.ActionAvailable)
                    {
                        var preview = _wizardService.EmulatorRepairs.Preview(suggestion.EmulatorId);
                        var selectedFields = ShowEmulatorRepairPreview(preview);
                        if (selectedFields == null) { btn.IsEnabled = true; return; }
                        if (MessageBox.Show($"Apply {selectedFields.Count} selected emulator field change(s) for {preview.EmulatorName}?\n\nA configuration backup will be saved before the change.",
                                "Confirm Emulator Repair", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                        { btn.IsEnabled = true; return; }
                        await Task.Run(() => _wizardService.EmulatorRepairs.Apply(preview, selectedFields));
                        MessageBox.Show($"Emulator configuration repaired for {preview.EmulatorName}.", "Smart Wizard", MessageBoxButton.OK, MessageBoxImage.Information);
                        await RunDiagnosticsAsync();
                        return;
                    }
                    if (suggestion.DiagnosticId.StartsWith("missing-game-file", StringComparison.Ordinal))
                    {
                        using var picker = new System.Windows.Forms.FolderBrowserDialog { Description = "Choose a folder to search for the game's replacement file" };
                        if (picker.ShowDialog() != System.Windows.Forms.DialogResult.OK) { btn.IsEnabled = true; return; }
                        var candidates = await Task.Run(() => _wizardService.FindPathCandidates(suggestion.GameId, picker.SelectedPath));
                        string? selectedPath = ChooseCandidate(candidates);
                        if (selectedPath == null) { btn.IsEnabled = true; return; }
                        var preview = _wizardService.PreviewPathRepair(suggestion.GameId, selectedPath);
                        var confirmation = MessageBox.Show($"Repair preview for {preview.GameTitle}\n\nCurrent path:\n{preview.CurrentPath}\n\nNew path:\n{preview.ProposedPath}\n\nThe previous path will be recorded for rollback. Apply this change?",
                            "Preview Path Repair", MessageBoxButton.YesNo, MessageBoxImage.Question);
                        if (confirmation != MessageBoxResult.Yes) { btn.IsEnabled = true; return; }
                        await Task.Run(() => _wizardService.ApplyPathRepair(preview));
                        MessageBox.Show($"Path repaired for {preview.GameTitle}.", "Smart Wizard", MessageBoxButton.OK, MessageBoxImage.Information);
                        await RunDiagnosticsAsync();
                        return;
                    }
                    if (suggestion.DiagnosticId.StartsWith("missing-media", StringComparison.Ordinal) &&
                        !string.IsNullOrWhiteSpace(suggestion.RepairTarget))
                    {
                        var preview = _wizardService.PreviewMediaRepair(suggestion.GameId, suggestion.RepairTarget);
                        var confirmation = MessageBox.Show(
                            $"Clear the missing media reference for {preview.GameTitle}?\n\nCurrent value:\n{preview.CurrentValue}\n\nThe previous value will be recorded for rollback.",
                            "Preview Media Repair", MessageBoxButton.YesNo, MessageBoxImage.Question);
                        if (confirmation != MessageBoxResult.Yes) { btn.IsEnabled = true; return; }
                        await Task.Run(() => _wizardService.ApplyMediaRepair(preview));
                        MessageBox.Show($"Media reference cleared for {preview.GameTitle}.", "Smart Wizard", MessageBoxButton.OK, MessageBoxImage.Information);
                        await RunDiagnosticsAsync();
                        return;
                    }
                    bool success = await _wizardService.ApplyFix(suggestion);
                    if (success)
                    {
                        MessageBox.Show($"Successfully resolved: {suggestion.Title}", "Smart Wizard", MessageBoxButton.OK, MessageBoxImage.Information);
                        await RunDiagnosticsAsync();
                    }
                    else
                    {
                        MessageBox.Show($"Could not resolve: {suggestion.Title}. No matching metadata source or repair was available.",
                            "Smart Wizard", MessageBoxButton.OK, MessageBoxImage.Warning);
                        btn.IsEnabled = true;
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Could not resolve {suggestion.Title}: {ex.Message}", "Smart Wizard", MessageBoxButton.OK, MessageBoxImage.Error);
                    btn.IsEnabled = true;
                }
            }
        }

        private List<string>? ShowEmulatorRepairPreview(EmulatorRepairPreview preview)
        {
            if (preview.Errors.Count > 0)
            {
                MessageBox.Show(string.Join(Environment.NewLine, preview.Errors), "Emulator Repair Preview",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return null;
            }

            var panel = new StackPanel { Margin = new Thickness(16) };
            panel.Children.Add(new TextBlock
            {
                Text = $"Preview for {preview.EmulatorName}",
                Foreground = System.Windows.Media.Brushes.White,
                FontSize = 18,
                FontWeight = FontWeights.Bold
            });
            panel.Children.Add(new TextBlock
            {
                Text = "Select only the fields you want to change. Arcadia will save a backup and record the repair for rollback.",
                Foreground = System.Windows.Media.Brushes.LightGray,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 6, 0, 12)
            });
            if (!string.IsNullOrWhiteSpace(preview.DetectedConfigPath))
                panel.Children.Add(new TextBlock
                {
                    Text = "Detected configuration file: " + preview.DetectedConfigPath,
                    Foreground = System.Windows.Media.Brushes.LightGray,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 0, 0, 10)
                });
            foreach (string warning in preview.Warnings)
                panel.Children.Add(new TextBlock
                {
                    Text = "Warning: " + warning,
                    Foreground = System.Windows.Media.Brushes.Orange,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 0, 0, 6)
                });

            var boxes = new List<CheckBox>();
            foreach (var change in preview.Changes)
            {
                var box = new CheckBox
                {
                    IsChecked = change.Selected,
                    Tag = change,
                    Margin = new Thickness(0, 8, 0, 0),
                    Content = new StackPanel
                    {
                        Children =
                        {
                            new TextBlock { Text = change.Label, Foreground = System.Windows.Media.Brushes.White, FontWeight = FontWeights.SemiBold },
                            new TextBlock { Text = "Before: " + change.Before, Foreground = System.Windows.Media.Brushes.LightGray, TextWrapping = TextWrapping.Wrap },
                            new TextBlock { Text = "After:  " + change.After, Foreground = System.Windows.Media.Brushes.DeepSkyBlue, TextWrapping = TextWrapping.Wrap }
                        }
                    }
                };
                boxes.Add(box);
                panel.Children.Add(box);
            }

            var apply = new Button
            {
                Content = "APPLY SELECTED CHANGES",
                IsDefault = true,
                Margin = new Thickness(16),
                Padding = new Thickness(14, 7, 14, 7)
            };
            var dialog = new Window
            {
                Title = "Emulator Repair Preview",
                Width = 780,
                Height = 560,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = Window.GetWindow(this),
                Content = new DockPanel
                {
                    Children =
                    {
                        apply,
                        new ScrollViewer
                        {
                            Content = panel,
                            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
                        }
                    }
                }
            };
            DockPanel.SetDock(apply, Dock.Bottom);
            apply.Click += (_, _) =>
            {
                if (boxes.Any(box => box.IsChecked == true)) dialog.DialogResult = true;
                else MessageBox.Show("Select at least one field to repair.", "Emulator Repair",
                    MessageBoxButton.OK, MessageBoxImage.Information);
            };
            if (dialog.ShowDialog() != true) return null;
            return boxes.Where(box => box.IsChecked == true)
                .Select(box => ((EmulatorFieldChange)box.Tag).Field)
                .ToList();
        }

        private string? ChooseCandidate(System.Collections.Generic.IReadOnlyList<string> candidates)
        {
            if (candidates.Count == 0)
            {
                MessageBox.Show("No files matched the game's existing filename or title in that folder.", "No Matches", MessageBoxButton.OK, MessageBoxImage.Information);
                return null;
            }
            var list = new ListBox { Margin = new Thickness(12), ItemsSource = candidates, MinWidth = 620, MinHeight = 260 };
            list.SelectedIndex = 0;
            var choose = new Button { Content = "Preview selected path", IsDefault = true, Margin = new Thickness(12), Padding = new Thickness(12, 6, 12, 6) };
            var dialog = new Window { Title = "Matching game files", Width = 760, Height = 400, WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = Window.GetWindow(this), Content = new DockPanel { Children = { choose, list } } };
            DockPanel.SetDock(choose, Dock.Bottom);
            choose.Click += (_, _) => { if (list.SelectedItem != null) dialog.DialogResult = true; };
            return dialog.ShowDialog() == true ? list.SelectedItem as string : null;
        }

        private async void EmulatorRepairs_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var history = await Task.Run(() => _wizardService.EmulatorRepairs.GetHistory());
                if (history.Count == 0)
                {
                    MessageBox.Show("No emulator configuration repairs have been applied yet.", "Emulator Repairs", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }
                var items = history.Select((entry, index) =>
                    $"{index + 1}. {entry.EmulatorName} · {entry.AppliedAt.ToLocalTime():g}\n   Fields: {string.Join(", ", entry.Fields)}").ToList();
                var list = new ListBox { Margin = new Thickness(12), ItemsSource = items, MinWidth = 700, MinHeight = 300 };
                list.SelectedIndex = items.Count - 1;
                var rollback = new Button { Content = "Roll back selected emulator repair", IsDefault = true, Margin = new Thickness(12), Padding = new Thickness(12, 6, 12, 6) };
                var dialog = new Window { Title = "Emulator Repair History", Width = 820, Height = 440, WindowStartupLocation = WindowStartupLocation.CenterOwner,
                    Owner = Window.GetWindow(this), Content = new DockPanel { Children = { rollback, list } } };
                DockPanel.SetDock(rollback, Dock.Bottom);
                rollback.Click += (_, _) => { if (list.SelectedIndex >= 0) dialog.DialogResult = true; };
                if (dialog.ShowDialog() != true) return;
                if (MessageBox.Show("Restore the emulator configuration from the backup? If any field changed since the repair, rollback will be refused.",
                        "Roll Back Emulator Repair", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                await Task.Run(() => _wizardService.EmulatorRepairs.Rollback(list.SelectedIndex));
                MessageBox.Show("The emulator configuration was restored.", "Repair Rolled Back", MessageBoxButton.OK, MessageBoxImage.Information);
                await RunDiagnosticsAsync();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Emulator repair history action failed: {ex.Message}", "Emulator Repairs", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void RepairHistory_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var history = await Task.Run(_wizardService.GetRepairHistory);
                if (history.Count == 0)
                {
                    MessageBox.Show("No repairs have been applied yet.", "Repair History", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }
                var items = history.Select((entry, index) =>
                    entry.RepairKind == "media"
                        ? $"{index + 1}. {entry.GameTitle} · {entry.AppliedAt.ToLocalTime():g}\n   Cleared {entry.MediaColumn}\n   Previous: {entry.PreviousPath}"
                        : $"{index + 1}. {entry.GameTitle} · {entry.AppliedAt.ToLocalTime():g}\n   {entry.NewPath}\n   Previous: {entry.PreviousPath}").ToList();
                var list = new ListBox { Margin = new Thickness(12), ItemsSource = items, MinWidth = 700, MinHeight = 300 };
                list.SelectedIndex = items.Count - 1;
                var rollback = new Button { Content = "Roll back selected repair", IsDefault = true, Margin = new Thickness(12), Padding = new Thickness(12, 6, 12, 6) };
                var dialog = new Window { Title = "Path Repair History", Width = 820, Height = 440, WindowStartupLocation = WindowStartupLocation.CenterOwner,
                    Owner = Window.GetWindow(this), Content = new DockPanel { Children = { rollback, list } } };
                DockPanel.SetDock(rollback, Dock.Bottom);
                rollback.Click += (_, _) => { if (list.SelectedIndex >= 0) dialog.DialogResult = true; };
                if (dialog.ShowDialog() != true) return;
                await Task.Run(() => _wizardService.RollbackRepair(list.SelectedIndex));
                MessageBox.Show("The previous value has been restored.", "Repair Rolled Back", MessageBoxButton.OK, MessageBoxImage.Information);
                await RunDiagnosticsAsync();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Repair history action failed: {ex.Message}", "Repair History", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}
