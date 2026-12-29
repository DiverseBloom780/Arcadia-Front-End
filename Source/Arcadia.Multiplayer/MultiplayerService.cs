using System.Collections.Concurrent;

namespace Arcadia.Multiplayer;

/// <summary>Registers providers and coordinates user-requested lobby operations without implementing a tunnel or relay.</summary>
public sealed class MultiplayerService
{
    private readonly ConcurrentDictionary<string, IMultiplayerProvider> _providers = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, MultiplayerSession> _sessions = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _operationGate = new(1, 1);

    public IReadOnlyList<IMultiplayerProvider> Providers => _providers.Values.OrderBy(provider => provider.Descriptor.DisplayName).ToArray();
    public IReadOnlyList<MultiplayerSession> ActiveSessions => _sessions.Values.OrderByDescending(session => session.CreatedAt).ToArray();

    public void RegisterProvider(IMultiplayerProvider provider)
    {
        ArgumentNullException.ThrowIfNull(provider);
        if (string.IsNullOrWhiteSpace(provider.Descriptor.Id)) throw new ArgumentException("A provider ID is required.", nameof(provider));
        if (!_providers.TryAdd(provider.Descriptor.Id, provider))
            throw new InvalidOperationException($"A multiplayer provider with ID '{provider.Descriptor.Id}' is already registered.");
    }

    public async Task<IReadOnlyList<ProviderStatus>> GetProviderStatusesAsync(CancellationToken cancellationToken = default)
    {
        var statuses = new List<ProviderStatus>();
        foreach (var provider in Providers)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var status = await provider.GetStatusAsync(cancellationToken).ConfigureAwait(false);
                if (!string.Equals(status.ProviderId, provider.Descriptor.Id, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("The provider returned a status for a different provider ID.");
                statuses.Add(status);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                statuses.Add(new ProviderStatus(provider.Descriptor.Id, ProviderAvailability.Faulted,
                    ProviderConnectionState.Faulted, "The provider status check failed.", ex.Message, DateTimeOffset.UtcNow));
            }
        }
        return statuses;
    }

    public async Task<CompatibilityResult> CheckCompatibilityAsync(string providerId, GameCompatibilityRequest request,
        CancellationToken cancellationToken = default)
    {
        var provider = GetProvider(providerId);
        if (!provider.Descriptor.Capabilities.HasFlag(MultiplayerCapability.CompatibilityCheck))
            return new CompatibilityResult(providerId, CompatibilityLevel.Unknown, "This provider does not publish compatibility checks.", Array.Empty<string>());
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            var result = await provider.CheckCompatibilityAsync(request, cancellationToken).ConfigureAwait(false);
            return string.Equals(result.ProviderId, providerId, StringComparison.OrdinalIgnoreCase)
                ? result
                : new CompatibilityResult(providerId, CompatibilityLevel.Unknown, "The provider returned mismatched compatibility data.", Array.Empty<string>());
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            return new CompatibilityResult(providerId, CompatibilityLevel.Unknown, "Compatibility could not be checked: " + ex.Message, Array.Empty<string>());
        }
    }

    public async Task<ProviderResult<MultiplayerSession>> CreateSessionAsync(string providerId, SessionRequest request,
        CancellationToken cancellationToken = default)
    {
        ValidateSessionRequest(request);
        var visibilityCapability = request.Visibility == MultiplayerSessionVisibility.Public ? MultiplayerCapability.PublicLobby : MultiplayerCapability.PrivateLobby;
        var provider = GetSessionProvider(providerId, MultiplayerCapability.LobbyCreate, visibilityCapability);
        await _operationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var result = await provider.CreateSessionAsync(request, cancellationToken).ConfigureAwait(false);
            if (result.IsSuccess && result.Value is { } session)
            {
                ValidateReturnedSession(providerId, session);
                _sessions[SessionKey(session.ProviderId, session.Id)] = session;
            }
            return result;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex) { return ProviderResult<MultiplayerSession>.Failure("provider.create_failed", ex.Message, true); }
        finally { _operationGate.Release(); }
    }

    public async Task<ProviderResult<MultiplayerSession>> JoinSessionAsync(string providerId, SessionJoinRequest request,
        CancellationToken cancellationToken = default)
    {
        var provider = GetSessionProvider(providerId, MultiplayerCapability.LobbyJoin);
        await _operationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var result = await provider.JoinSessionAsync(request, cancellationToken).ConfigureAwait(false);
            if (result.IsSuccess && result.Value is { } session)
            {
                ValidateReturnedSession(providerId, session);
                _sessions[SessionKey(session.ProviderId, session.Id)] = session;
            }
            return result;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex) { return ProviderResult<MultiplayerSession>.Failure("provider.join_failed", ex.Message, true); }
        finally { _operationGate.Release(); }
    }

    public async Task<ProviderResult<IReadOnlyList<MultiplayerSession>>> ListSessionsAsync(string providerId,
        CancellationToken cancellationToken = default)
    {
        var provider = GetSessionProvider(providerId, MultiplayerCapability.LobbyDiscovery);
        try
        {
            var result = await provider.ListSessionsAsync(cancellationToken).ConfigureAwait(false);
            if (result.IsSuccess && result.Value != null)
                foreach (var session in result.Value) ValidateReturnedSession(providerId, session);
            return result;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex) { return ProviderResult<IReadOnlyList<MultiplayerSession>>.Failure("provider.list_failed", ex.Message, true); }
    }

    public async Task<ProviderResult<bool>> LeaveSessionAsync(string providerId, string sessionId,
        CancellationToken cancellationToken = default)
    {
        var provider = GetSessionProvider(providerId, MultiplayerCapability.LobbyLeave);
        await _operationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var result = await provider.LeaveSessionAsync(sessionId, cancellationToken).ConfigureAwait(false);
            if (result.IsSuccess && result.Value) _sessions.TryRemove(SessionKey(providerId, sessionId), out _);
            return result;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex) { return ProviderResult<bool>.Failure("provider.leave_failed", ex.Message, true); }
        finally { _operationGate.Release(); }
    }

    private IMultiplayerProvider GetProvider(string providerId) => _providers.TryGetValue(providerId, out var provider)
        ? provider : throw new KeyNotFoundException($"Multiplayer provider '{providerId}' is not registered.");

    private IMultiplayerSessionProvider GetSessionProvider(string providerId, params MultiplayerCapability[] requiredAny)
    {
        var provider = GetProvider(providerId);
        if (provider is not IMultiplayerSessionProvider sessionProvider)
            throw new NotSupportedException($"Provider '{providerId}' does not implement lobby sessions.");
        if (requiredAny.Length > 0 && !requiredAny.All(capability => provider.Descriptor.Capabilities.HasFlag(capability)))
            throw new NotSupportedException($"Provider '{providerId}' does not support this session operation.");
        return sessionProvider;
    }

    private static void ValidateSessionRequest(SessionRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.DisplayName)) throw new ArgumentException("Enter a lobby name.", nameof(request));
        if (request.MaximumParticipants is < 2 or > 64) throw new ArgumentOutOfRangeException(nameof(request), "Lobby capacity must be between 2 and 64.");
        if (request.Visibility == MultiplayerSessionVisibility.Private && string.IsNullOrWhiteSpace(request.Passphrase))
            throw new ArgumentException("Private lobbies require a passphrase or an equivalent provider-managed invite token.", nameof(request));
    }

    private static void ValidateReturnedSession(string providerId, MultiplayerSession session)
    {
        if (string.IsNullOrWhiteSpace(session.Id)) throw new InvalidOperationException("The provider returned a session without an ID.");
        if (!string.Equals(providerId, session.ProviderId, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The provider returned a session owned by a different provider.");
    }

    private static string SessionKey(string providerId, string sessionId) => providerId + ":" + sessionId;
}
