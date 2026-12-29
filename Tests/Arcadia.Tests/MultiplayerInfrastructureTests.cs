using Arcadia.Multiplayer;
using Arcadia.SmartWizard;
using Arcadia.Core.Services;

namespace Arcadia.Tests;

public sealed class MultiplayerInfrastructureTests
{
    [Fact]
    public async Task ProviderRegistrationAndCapabilityReportingAreTruthful()
    {
        var service = new MultiplayerService();
        var provider = new MockProvider();
        service.RegisterProvider(provider);

        Assert.Equal("mock", Assert.Single(service.Providers).Descriptor.Id);
        Assert.Equal(ProviderAvailability.Available, Assert.Single(await service.GetProviderStatusesAsync()).Availability);
        Assert.Throws<InvalidOperationException>(() => service.RegisterProvider(provider));
    }

    [Fact]
    public async Task SessionLifecycleTracksOnlyJoinedSessionsAndPassesPrivateInviteSecretToProvider()
    {
        var service = new MultiplayerService();
        var provider = new MockProvider();
        service.RegisterProvider(provider);
        var request = new SessionRequest(new GameCompatibilityRequest("Switch", "game-1", "Test Game"), "Friends room",
            MultiplayerSessionVisibility.Private, 4, "user-chosen-secret");

        var created = await service.CreateSessionAsync("mock", request);

        Assert.True(created.IsSuccess);
        Assert.Equal("user-chosen-secret", provider.LastPassphrase);
        Assert.Equal(MultiplayerSessionState.Created, Assert.Single(service.ActiveSessions).State);
        Assert.Empty((await service.ListSessionsAsync("mock")).Value!);
        Assert.Single(service.ActiveSessions); // Discovery results are not misreported as local active sessions.

        var left = await service.LeaveSessionAsync("mock", "session-1");
        Assert.True(left.IsSuccess);
        Assert.Empty(service.ActiveSessions);
    }

    [Fact]
    public async Task MissingCapabilityIsRejectedAndProviderFailuresAreStructured()
    {
        var service = new MultiplayerService();
        var provider = new MockProvider { Capabilities = MultiplayerCapability.CompatibilityCheck };
        service.RegisterProvider(provider);

        await Assert.ThrowsAsync<NotSupportedException>(() => service.CreateSessionAsync("mock",
            new SessionRequest(new GameCompatibilityRequest("PC", "g", "Game"), "Room", MultiplayerSessionVisibility.Public)));

        provider.ThrowOnStatus = true;
        var status = Assert.Single(await service.GetProviderStatusesAsync());
        Assert.Equal(ProviderAvailability.Faulted, status.Availability);
        Assert.Equal("mock.status_failed", status.Detail);
    }

    [Fact]
    public async Task CancellationFlowsToProviderWithoutBeingConvertedToSuccess()
    {
        var service = new MultiplayerService();
        var provider = new MockProvider { BlockStatus = true };
        service.RegisterProvider(provider);
        using var cancellation = new CancellationTokenSource();
        var statusTask = service.GetProviderStatusesAsync(cancellation.Token);
        Assert.True(provider.StatusStarted.Wait(TimeSpan.FromSeconds(2)));
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => statusTask);
    }

    [Fact]
    public async Task SmartWizardReportsNetworkProviderAvailabilityWithoutClaimingConnectivity()
    {
        using var temp = new TemporaryDirectory();
        var service = new MultiplayerService();
        var provider = new MockProvider { Status = new ProviderStatus("mock", ProviderAvailability.NeedsConfiguration,
            ProviderConnectionState.Disconnected, "Provider needs setup.", "Select an installed provider executable.") };
        service.RegisterProvider(provider);
        var diagnosticProvider = new NetworkDiagnosticProvider(service);
        var context = new DiagnosticContext(new GameDatabase(Path.Combine(temp.Path, "library.db")),
            Array.Empty<Arcadia.Core.Models.Game>(), null);

        var diagnostic = Assert.Single(await diagnosticProvider.DiagnoseAsync(context));

        Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.Equal("Provider needs setup.", diagnostic.Explanation);
        Assert.False(diagnostic.SupportsAutomaticRepair);
    }

    [Fact]
    public async Task XemuProviderReportsConfiguredExecutableAndLeavesGameCompatibilityUnknown()
    {
        using var temp = new TemporaryDirectory();
        string executable = Path.Combine(temp.Path, "xemu.exe");
        File.WriteAllText(executable, "test executable placeholder");
        var database = new GameDatabase(Path.Combine(temp.Path, "library.db"));
        var emulators = new EmulatorManagerService(database);
        emulators.Save(new Arcadia.Core.Models.Emulator
        {
            Id = "xemu-test", Name = "xemu", ExecutablePath = executable,
            SupportedPlatforms = { "Original Xbox" }, SupportedExtensions = { ".iso" }
        });
        var provider = new XemuNetworkProvider(emulators);

        var status = await provider.GetStatusAsync();
        var compatibility = await provider.CheckCompatibilityAsync(
            new GameCompatibilityRequest("Original Xbox", "halo-ce", "Halo: Combat Evolved", "US 1.0"));

        Assert.Equal(ProviderAvailability.Available, status.Availability);
        Assert.Equal(ProviderConnectionState.Disconnected, status.ConnectionState);
        Assert.Contains("not connected", status.Summary, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(CompatibilityLevel.Unknown, compatibility.Level);
        Assert.Contains(compatibility.Requirements, requirement => requirement.Contains("System Link", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("https://xemu.app/docs/networking/", compatibility.EvidenceUri);
        Assert.False(provider.Descriptor.Capabilities.HasFlag(MultiplayerCapability.PhysicalConsoleInterop));
    }

    [Fact]
    public async Task XemuProviderReportsMissingConfigurationAndRejectsOtherPlatforms()
    {
        using var temp = new TemporaryDirectory();
        var provider = new XemuNetworkProvider(new EmulatorManagerService(new GameDatabase(Path.Combine(temp.Path, "library.db"))));

        var status = await provider.GetStatusAsync();
        var compatibility = await provider.CheckCompatibilityAsync(
            new GameCompatibilityRequest("PlayStation 2", "game", "Game"));

        Assert.Equal(ProviderAvailability.NeedsConfiguration, status.Availability);
        Assert.Equal(CompatibilityLevel.Incompatible, compatibility.Level);
    }

    private sealed class MockProvider : IMultiplayerSessionProvider
    {
        public MultiplayerCapability Capabilities { get; set; } = MultiplayerCapability.CompatibilityCheck |
            MultiplayerCapability.LobbyCreate | MultiplayerCapability.LobbyJoin | MultiplayerCapability.LobbyDiscovery |
            MultiplayerCapability.LobbyLeave | MultiplayerCapability.PublicLobby | MultiplayerCapability.PrivateLobby;
        public ProviderStatus Status { get; set; } = new("mock", ProviderAvailability.Available, ProviderConnectionState.Disconnected, "Ready.");
        public bool ThrowOnStatus { get; set; }
        public bool BlockStatus { get; set; }
        public ManualResetEventSlim StatusStarted { get; } = new();
        public string? LastPassphrase { get; private set; }
        public ProviderDescriptor Descriptor => new("mock", "Mock provider", "test", new[] { "PC", "Switch" }, Capabilities);

        public async Task<ProviderStatus> GetStatusAsync(CancellationToken cancellationToken = default)
        {
            StatusStarted.Set();
            if (BlockStatus) await Task.Delay(Timeout.Infinite, cancellationToken);
            if (ThrowOnStatus) throw new InvalidOperationException("mock.status_failed");
            return Status;
        }

        public Task<CompatibilityResult> CheckCompatibilityAsync(GameCompatibilityRequest request, CancellationToken cancellationToken = default) =>
            Task.FromResult(new CompatibilityResult("mock", CompatibilityLevel.Compatible, "Mock compatibility result.", Array.Empty<string>()));

        public Task<ProviderResult<MultiplayerSession>> CreateSessionAsync(SessionRequest request, CancellationToken cancellationToken = default)
        {
            LastPassphrase = request.Passphrase;
            return Task.FromResult(ProviderResult<MultiplayerSession>.Success(new MultiplayerSession("session-1", "mock", request.DisplayName,
                request.Game, request.Visibility, MultiplayerSessionState.Created, ProviderConnectionState.Disconnected,
                Array.Empty<MultiplayerParticipant>(), request.MaximumParticipants, DateTimeOffset.UtcNow)));
        }

        public Task<ProviderResult<MultiplayerSession>> JoinSessionAsync(SessionJoinRequest request, CancellationToken cancellationToken = default) =>
            Task.FromResult(ProviderResult<MultiplayerSession>.Failure("mock.not_found", "No mock lobby."));

        public Task<ProviderResult<IReadOnlyList<MultiplayerSession>>> ListSessionsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(ProviderResult<IReadOnlyList<MultiplayerSession>>.Success(Array.Empty<MultiplayerSession>()));

        public Task<ProviderResult<bool>> LeaveSessionAsync(string sessionId, CancellationToken cancellationToken = default) =>
            Task.FromResult(ProviderResult<bool>.Success(true));
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ArcadiaNetTests_" + Guid.NewGuid().ToString("N"));
        public TemporaryDirectory() => Directory.CreateDirectory(Path);
        public void Dispose()
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            Directory.Delete(Path, recursive: true);
        }
    }
}
