using Arcadia.Multiplayer;
using Arcadia.Core.Services;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Arcadia.SmartWizard;

/// <summary>Reports real registered multiplayer provider availability; it does not configure adapters or modify the network.</summary>
public sealed class NetworkDiagnosticProvider : IDiagnosticProvider, IAsyncDiagnosticProvider
{
    private readonly MultiplayerService _multiplayer;
    public string Id => "multiplayer-network";
    public NetworkDiagnosticProvider(MultiplayerService multiplayer) => _multiplayer = multiplayer;

    public IEnumerable<DiagnosticResult> Diagnose(DiagnosticContext context) =>
        DiagnoseAsync(context).GetAwaiter().GetResult();

    public async Task<IEnumerable<DiagnosticResult>> DiagnoseAsync(DiagnosticContext context, CancellationToken cancellationToken = default)
    {
        var providers = _multiplayer.Providers;
        if (providers.Count == 0)
            return new[] { new DiagnosticResult { Id = "multiplayer:no-provider", ProviderId = Id,
                Severity = DiagnosticSeverity.Information, AffectedItem = "LAN Play",
                Explanation = "No multiplayer provider adapter is installed or registered.",
                ProposedRepair = "Install a supported provider when an Arcadia adapter is available.", SupportsAutomaticRepair = false } };

        var statuses = await _multiplayer.GetProviderStatusesAsync(cancellationToken).ConfigureAwait(false);
        return statuses.Select(status => new DiagnosticResult
        {
            Id = "multiplayer:" + status.ProviderId,
            ProviderId = Id,
            Severity = status.Availability switch
            {
                ProviderAvailability.Faulted => DiagnosticSeverity.Error,
                ProviderAvailability.Unavailable or ProviderAvailability.NeedsConfiguration or ProviderAvailability.NeedsPermission => DiagnosticSeverity.Warning,
                _ when status.ConnectionState is ProviderConnectionState.Faulted or ProviderConnectionState.Degraded => DiagnosticSeverity.Warning,
                _ => DiagnosticSeverity.Information
            },
            AffectedItem = status.ProviderId,
            Explanation = status.Summary,
            ProposedRepair = status.Detail ?? "Review the provider's documented setup and permissions.",
            SupportsAutomaticRepair = false
        }).ToArray();
    }
}
