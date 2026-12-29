using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Arcadia.Core.Models;
using Arcadia.Multiplayer;

namespace Arcadia.UI.Tabs
{
    public partial class LanPlayTab : UserControl, IDisposable
    {
        private readonly MultiplayerService _multiplayer;
        private readonly IReadOnlyList<Game> _games;
        private CancellationTokenSource? _refreshCancellation;
        private bool _disposed;

        public LanPlayTab(MultiplayerService multiplayer, IReadOnlyList<Game> games)
        {
            InitializeComponent();
            _multiplayer = multiplayer;
            _games = games;
            GameSelector.ItemsSource = games;
            Loaded += async (_, _) => await RefreshAsync();
            Unloaded += (_, _) => _refreshCancellation?.Cancel();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _refreshCancellation?.Cancel();
        }

        private async void Refresh_Click(object sender, RoutedEventArgs e) => await RefreshAsync();

        private async Task RefreshAsync()
        {
            if (_disposed || _refreshCancellation != null) return;
            var cancellation = new CancellationTokenSource();
            _refreshCancellation = cancellation;
            RefreshButton.IsEnabled = false;
            try
            {
                var statuses = await _multiplayer.GetProviderStatusesAsync(cancellation.Token);
                if (_disposed) return;
                var descriptors = _multiplayer.Providers.ToDictionary(provider => provider.Descriptor.Id, StringComparer.OrdinalIgnoreCase);
                ProviderList.ItemsSource = statuses.Select(status =>
                {
                    descriptors.TryGetValue(status.ProviderId, out var provider);
                    var definition = LanCompatibilityCatalog.Providers
                        .FirstOrDefault(item => string.Equals(item.Id, status.ProviderId, StringComparison.OrdinalIgnoreCase));
                    return new ProviderStatusView
                    {
                        DisplayName = provider?.Descriptor.DisplayName ?? status.ProviderId,
                        ModeText = definition?.ModeText ?? "Unspecified",
                        OperationText = definition?.OperationText ?? "No documented Arcadia operation",
                        Summary = status.Summary,
                        Detail = status.Detail ?? string.Empty,
                        AvailabilityText = status.Availability.ToString()
                    };
                }).ToList();
                if (statuses.Count == 0)
                    CompatibilityText.Text = "No multiplayer provider is registered. LAN Play remains unavailable.";
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
            catch (Exception ex)
            {
                if (!_disposed) CompatibilityText.Text = "Provider status check failed: " + ex.Message;
            }
            finally
            {
                if (ReferenceEquals(_refreshCancellation, cancellation)) _refreshCancellation = null;
                cancellation.Dispose();
                if (!_disposed) RefreshButton.IsEnabled = true;
            }
        }

        private async void Check_Click(object sender, RoutedEventArgs e)
        {
            if (_disposed) return;
            if (GameSelector.SelectedItem is not Game game)
            {
                CompatibilityText.Text = "Select a game first.";
                return;
            }
            CheckButton.IsEnabled = false;
            try
            {
                var request = new GameCompatibilityRequest(game.Platform, game.Id, game.Title, EmulatorId: game.EmulatorId);
                var lines = new List<string>();
                foreach (var provider in _multiplayer.Providers)
                {
                    var result = await _multiplayer.CheckCompatibilityAsync(provider.Descriptor.Id, request);
                    lines.Add($"{provider.Descriptor.DisplayName}: {result.Level} — {result.Summary}");
                }
                CompatibilityText.Text = lines.Count == 0
                    ? "No multiplayer provider is registered."
                    : string.Join(Environment.NewLine, lines);
            }
            catch (Exception ex)
            {
                CompatibilityText.Text = "Compatibility check failed: " + ex.Message;
            }
            finally
            {
                if (!_disposed) CheckButton.IsEnabled = true;
            }
        }

        public sealed class ProviderStatusView
        {
            public string DisplayName { get; init; } = string.Empty;
            public string ModeText { get; init; } = string.Empty;
            public string OperationText { get; init; } = string.Empty;
            public string Summary { get; init; } = string.Empty;
            public string Detail { get; init; } = string.Empty;
            public string AvailabilityText { get; init; } = string.Empty;
        }
    }
}
