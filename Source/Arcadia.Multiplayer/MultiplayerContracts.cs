namespace Arcadia.Multiplayer;

[Flags]
public enum MultiplayerCapability
{
    None = 0,
    CompatibilityCheck = 1,
    LobbyCreate = 2,
    LobbyJoin = 4,
    LobbyDiscovery = 8,
    PublicLobby = 16,
    PrivateLobby = 32,
    LanTunneling = 64,
    NativeEmulatorNetplay = 128,
    PhysicalConsoleInterop = 256,
    PcGameNetworking = 512,
    LobbyLeave = 1024
}

public enum ProviderAvailability { Unknown, Available, NeedsConfiguration, NeedsPermission, Unavailable, Faulted }
public enum ProviderConnectionState { Disconnected, Connecting, Connected, Degraded, Faulted }
public enum MultiplayerSessionVisibility { Public, Private }
public enum MultiplayerSessionState { Created, Connecting, Connected, Degraded, Disconnected, Ended, Failed }
public enum CompatibilityLevel { Unknown, Compatible, Partial, Incompatible }

public sealed record ProviderDescriptor(
    string Id,
    string DisplayName,
    string Version,
    IReadOnlyList<string> Platforms,
    MultiplayerCapability Capabilities,
    string LicenseIdentifier = "Unknown",
    string InstallationSource = "User-installed third-party software");

public sealed record ProviderStatus(
    string ProviderId,
    ProviderAvailability Availability,
    ProviderConnectionState ConnectionState,
    string Summary,
    string? Detail = null,
    DateTimeOffset? CheckedAt = null);

public sealed record GameCompatibilityRequest(
    string Platform,
    string GameId,
    string GameTitle,
    string? GameRevision = null,
    string? EmulatorId = null,
    string? EmulatorVersion = null);

public sealed record CompatibilityResult(
    string ProviderId,
    CompatibilityLevel Level,
    string Summary,
    IReadOnlyList<string> Requirements,
    string? EvidenceUri = null,
    DateTimeOffset? EvidenceCheckedAt = null);

public sealed record SessionRequest(
    GameCompatibilityRequest Game,
    string DisplayName,
    MultiplayerSessionVisibility Visibility,
    int MaximumParticipants = 2,
    string? Passphrase = null);

public sealed record SessionJoinRequest(string SessionId, string? Passphrase = null);

public sealed record MultiplayerParticipant(string Id, string DisplayName, bool IsHost);

public sealed record MultiplayerSession(
    string Id,
    string ProviderId,
    string DisplayName,
    GameCompatibilityRequest Game,
    MultiplayerSessionVisibility Visibility,
    MultiplayerSessionState State,
    ProviderConnectionState ConnectionState,
    IReadOnlyList<MultiplayerParticipant> Participants,
    int MaximumParticipants,
    DateTimeOffset CreatedAt);

public sealed record ProviderError(string Code, string Message, bool IsTransient = false);

public sealed record ProviderResult<T>(bool IsSuccess, T? Value, ProviderError? Error)
{
    public static ProviderResult<T> Success(T value) => new(true, value, null);
    public static ProviderResult<T> Failure(string code, string message, bool transient = false) =>
        new(false, default, new ProviderError(code, message, transient));
}

/// <summary>Base contract for installed networking technologies. It describes real provider capabilities; it creates no network traffic.</summary>
public interface IMultiplayerProvider
{
    ProviderDescriptor Descriptor { get; }
    Task<ProviderStatus> GetStatusAsync(CancellationToken cancellationToken = default);
    Task<CompatibilityResult> CheckCompatibilityAsync(GameCompatibilityRequest request, CancellationToken cancellationToken = default);
}

/// <summary>Optional lobby/session capability. Providers that do not implement this contract cannot create or join Arcadia sessions.</summary>
public interface IMultiplayerSessionProvider : IMultiplayerProvider
{
    Task<ProviderResult<MultiplayerSession>> CreateSessionAsync(SessionRequest request, CancellationToken cancellationToken = default);
    Task<ProviderResult<MultiplayerSession>> JoinSessionAsync(SessionJoinRequest request, CancellationToken cancellationToken = default);
    Task<ProviderResult<IReadOnlyList<MultiplayerSession>>> ListSessionsAsync(CancellationToken cancellationToken = default);
    Task<ProviderResult<bool>> LeaveSessionAsync(string sessionId, CancellationToken cancellationToken = default);
}
