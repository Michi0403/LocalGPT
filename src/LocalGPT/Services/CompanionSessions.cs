using System.Security.Cryptography;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using LocalGPT.Services.OneWire;
using LocalGPT.WireProtocol;

namespace LocalGPT.Services;

/// <summary>Owns MFA invitations and scoped 1-Wire peers for this process. Browser private keys never leave their tab.</summary>
/// <param name="security">The host's enrolled 1-Wire authenticator.</param>
/// <param name="replay">Shared 1-Wire freshness and replay policy.</param>
/// <param name="logger">Diagnostics without device names, network addresses or credentials.</param>
public sealed class CompanionSessions(OneWireRuntimeSecurityService security, IOneWireReplayGuard replay, ILogger<CompanionSessions> logger)
{
    internal const string Site = "https://localgptbymichi0403.legendarymichi.eu";
    internal const string Preview = "http://127.0.0.1:61073";
    internal sealed class Session(CompanionDevice device, string identity)
    {
        internal CompanionDevice Device { get; set; } = device;
        internal string Identity { get; } = identity;
        internal OneWireTrustedPeerDescriptor? Peer { get; set; }
        internal int Sequence { get; set; }
        internal string Origin { get; set; } = "";
        internal CancellationTokenSource Lifetime { get; } = new(device.Expires - DateTimeOffset.UtcNow);
        internal SemaphoreSlim Active { get; } = new(1, 1);
        internal HashSet<Guid> Conversations { get; } = [];
        internal HashSet<Guid> Meetings { get; } = [];
        internal HashSet<Guid> Started { get; } = [];
    }
    private readonly Dictionary<string, Session> sessions = [];
    private readonly Lock sync = new();
    private DateTimeOffset nextAttempt;
    private DateTimeOffset nextRequest;
    private sealed record Decision(CompanionGrant Grant, string Identity);
    private sealed record Pending(CompanionPairing View, TaskCompletionSource<Decision?> Result);
    private readonly Dictionary<Guid, Pending> waiting = [];

    /// <summary>Notify interactive 1-Wire surfaces about changes without polling or exposing approval codes.</summary>
    internal event Func<Task>? RequestsChanged;

    /// <summary>Get the requests that can still be approved, ordered by expiry.</summary>
    /// <returns>Safe display information only.</returns>
    internal CompanionPairing[] Requests()
    {
        try
        {
            lock (sync) return waiting.Values.Where(item => !item.Result.Task.IsCompleted && item.View.Expires > DateTimeOffset.UtcNow)
                .Select(item => item.View).OrderBy(view => view.Expires).ThenBy(view => view.Id).ToArray();
        }
        catch (Exception ex) { logger.LogError("Pairing list failed ({Type}).", ex.GetType().Name); throw; }
    }

    private async Task NotifyRequestsAsync()
    {
        try
        {
            var listeners = RequestsChanged?.GetInvocationList() ?? [];
            await Task.WhenAll(listeners.Cast<Func<Task>>().Select(async listener => await listener()));
        }
        catch (Exception ex)
        {
            // A closed Blazor circuit must not prevent another tab from reviewing the request.
            logger.LogWarning("Pairing display unavailable ({Type}).", ex.GetType().Name);
        }
    }

    /// <summary>Keep the original browser request open for one local decision. Disconnect, denial or expiry removes it.</summary>
    /// <param name="origin">Allowed website origin checked by the controller.</param>
    /// <param name="ticket">Signed public ticket for this browser tab.</param>
    /// <param name="token">The original HTTP request lifetime.</param>
    /// <returns>A peer restricted to the approved permissions, or null when the operator declines.</returns>
    internal async Task<Session?> RequestAsync(string origin, OneWirePairingTicket ticket, CancellationToken token)
    {
        var id = Guid.NewGuid();
        var registered = false;
        try
        {
            var now = DateTimeOffset.UtcNow;
            if (ticket.ProtocolVersion != OneWireProtocol.Version || ticket.Application != "LocalGPT Companion" ||
                ticket.PeerId != "browser-" + ticket.KeyId || !Guid.TryParseExact(ticket.KeyId, "N", out var key) ||
                ticket.ExpiresUtc <= now || ticket.CreatedUtc > now.AddMinutes(1) ||
                ticket.ExpiresUtc - ticket.CreatedUtc != TimeSpan.FromMinutes(5) ||
                ticket.Nonce.Length != 64 || !ticket.Nonce.All(char.IsAsciiHexDigit)) throw new InvalidDataException();
            lock (sync)
            {
                if (waiting.Count >= 8 || nextRequest > now) throw new CompanionInputException("Please wait before requesting another connection.");
                nextRequest = now.AddSeconds(1);
            }
            security.ValidateBrowserTicket(ticket);
            if (!replay.TryAccept("companion-pair", key, ticket.CreatedUtc)) throw new InvalidDataException();
            var identity = (await security.GetPublicDescriptorAsync(token)).Fingerprint;
            if (string.IsNullOrEmpty(identity)) throw new CompanionInputException("Set up 1-Wire Security on the computer first.");
            var deadline = ticket.ExpiresUtc < now.AddMinutes(5) ? ticket.ExpiresUtc : now.AddMinutes(5);
            var pending = new Pending(new(id, origin, ticket.Fingerprint[..12].ToUpperInvariant(), deadline),
                new(TaskCreationOptions.RunContinuationsAsynchronously));
            lock (sync)
            {
                if (waiting.Count >= 8) throw new CompanionInputException("Pairing is busy. Please try again later.");
                waiting.Add(id, pending);
                registered = true;
            }
            await NotifyRequestsAsync();
            var remaining = deadline - DateTimeOffset.UtcNow;
            if (remaining <= TimeSpan.Zero) return null;
            var decision = await pending.Result.Task.WaitAsync(remaining, token);
            if (decision == null || decision.Identity != identity || DateTimeOffset.UtcNow >= deadline) return null;
            token.ThrowIfCancellationRequested();
            var device = new CompanionDevice(id, decision.Grant, DateTimeOffset.UtcNow.AddMinutes(decision.Grant.Minutes), false);
            lock (sync)
            {
                Prune();
                return Connect(new(device, identity) { Origin = origin }, ticket);
            }
        }
        catch (TimeoutException) { logger.LogInformation("Browser pairing request expired."); return null; }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Browser pairing request stopped ({Type}).", ex.GetType().Name);
            throw;
        }
        finally
        {
            if (registered)
            {
                lock (sync) waiting.Remove(id);
                await NotifyRequestsAsync();
            }
        }
    }

    /// <summary>Approve precisely the reviewed browser key with host MFA. A null grant explicitly declines.</summary>
    /// <param name="id">Selected pending request, never supplied by a browser to this method.</param>
    /// <param name="grant">Host-selected access and duration.</param>
    /// <param name="code">Authenticator code entered on the host.</param>
    /// <param name="token">Cancels local verification.</param>
    /// <returns>Whether a live request accepted this one-time decision.</returns>
    internal async Task<bool> DecideAsync(Guid id, CompanionGrant? grant, string code, CancellationToken token)
    {
        try
        {
            Pending? request;
            lock (sync) if (!waiting.TryGetValue(id, out request) || request.Result.Task.IsCompleted) return false;
            Decision? decision = null;
            if (grant != null)
            {
                var identity = await VerifyGrantAsync(grant, code, token, request.View.Origin);
                if (identity == null) return false;
                decision = new(grant, identity);
            }
            lock (sync) return request.View.Expires > DateTimeOffset.UtcNow && waiting.ContainsKey(id) &&
                request.Result.TrySetResult(decision);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Browser review failed ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Approve one device with the current authenticator code. No identity is created here.</summary>
    /// <param name="grant">Device name, permissions and expiry displayed by the host.</param>
    /// <param name="code">Current authenticator code entered on the host only.</param>
    /// <param name="token">Cancels verification.</param>
    /// <returns>A single-use invitation valid for five minutes, or null on rejection.</returns>
    /// <param name="origin">Exact trusted website selected by the operator for this device.</param>
    public async Task<string?> InviteAsync(CompanionGrant grant, string code, CancellationToken token, string origin)
    {
        try
        {
            var identity = await VerifyGrantAsync(grant, code, token, origin);
            if (identity == null) return null;
            var secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
            var record = new CompanionDevice(Guid.NewGuid(), grant, DateTimeOffset.UtcNow.AddMinutes(5), false);
            lock (sync)
            {
                Prune();
                sessions.Add(Digest(secret), new(record, identity) { Origin = origin });
            }
            logger.LogInformation("Approved temporary Companion invitation {Id}.", record.Id);
            return secret;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError("Companion invitation failed ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    private async Task<string?> VerifyGrantAsync(CompanionGrant grant, string code, CancellationToken token, string origin)
    {
        try
        {
            if (!Uri.TryCreate(origin, UriKind.Absolute, out var site) ||
                (site.Scheme != "https" && origin != Preview) || site.UserInfo.Length != 0 ||
                origin != site.GetLeftPart(UriPartial.Authority) ||
                string.IsNullOrWhiteSpace(grant.Device) || grant.Device.Length > 60 || grant.Device.Any(char.IsControl)
                || grant.Minutes is < 1 or > 1440 || code.Length != 6) return null;
            lock (sync)
            {
                if (DateTimeOffset.UtcNow < nextAttempt) return null;
                nextAttempt = DateTimeOffset.UtcNow.AddSeconds(3);
            }
            var identity = (await security.GetPublicDescriptorAsync(token)).Fingerprint;
            if (string.IsNullOrEmpty(identity) || !await security.VerifyCurrentMfaCodeAsync(code, token))
            {
                logger.LogWarning("Companion invitation denied by the host authenticator.");
                return null;
            }
            return identity;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError("Companion approval failed ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Return active session and invitation summaries without any credentials.</summary>
    /// <returns>Devices ordered by expiry.</returns>
    public CompanionDevice[] Devices()
    {
        try
        {
            lock (sync)
            {
                Prune();
                return sessions.Values.Select(item => item.Device).OrderBy(item => item.Expires).ToArray();
            }
        }
        catch (Exception ex) { logger.LogError("Companion list failed ({Type}).", ex.GetType().Name); throw; }
    }

    /// <summary>Invalidate a specific invitation or device and stop its active request.</summary>
    /// <param name="id">Host-visible device identifier.</param>
    public void Revoke(Guid id)
    {
        try
        {
            Session? removed = null;
            lock (sync)
            {
                var key = sessions.FirstOrDefault(pair => pair.Value.Device.Id == id).Key;
                if (key != null) sessions.Remove(key, out removed);
            }
            removed?.Lifetime.Cancel();
            logger.LogInformation("Closed Companion grant {Id}.", id);
        }
        catch (Exception ex) { logger.LogError("Companion revoke failed ({Type}).", ex.GetType().Name); throw; }
    }

    internal bool TrustedOrigin(string origin)
    {
        try
        {
            lock (sync) return sessions.Values.Any(item => item.Origin == origin && item.Device.Expires > DateTimeOffset.UtcNow);
        }
        catch (Exception ex) { logger.LogError("Companion origin check failed ({Type}).", ex.GetType().Name); throw; }
    }

    /// <summary>Resolve the exact origin and grant. After bootstrap the identifier is public and the signed frame proves possession.</summary>
    /// <param name="authorization">An invitation or a 1-Wire grant identifier.</param>
    /// <param name="origin">Exact approved origin.</param>
    /// <param name="ticket">Signed browser ticket for bootstrap only.</param>
    /// <param name="token">Cancels identity verification.</param>
    /// <returns>Active browser grant, or null when the operator must pair again.</returns>
    internal async Task<Session?> AuthenticateAsync(string authorization, string origin, OneWirePairingTicket? ticket, CancellationToken token)
    {
        try
        {
            if (!System.Net.Http.Headers.AuthenticationHeaderValue.TryParse(authorization, out var header) ||
                !header.Scheme.Equals(ticket == null ? "OneWire" : "Bearer", StringComparison.OrdinalIgnoreCase) ||
                header.Parameter is not { Length: 32 } secret || !secret.All(char.IsAsciiHexDigit)) return null;
            var digest = ticket == null ? "peer:" + secret : Digest(secret);
            Session? found;
            lock (sync)
            {
                Prune();
                if (!sessions.TryGetValue(digest, out found) || found.Device.Connected != (ticket == null) ||
                    found.Origin != origin) return null;
            }
            if (ticket != null)
            {
                if (ticket.ProtocolVersion != OneWireProtocol.Version || ticket.Application != "LocalGPT Companion" ||
                    ticket.Nonce != digest || ticket.PeerId != "browser-" + ticket.KeyId ||
                    !Guid.TryParseExact(ticket.KeyId, "N", out _) || ticket.CreatedUtc > DateTimeOffset.UtcNow.AddMinutes(1) ||
                    ticket.ExpiresUtc - ticket.CreatedUtc != TimeSpan.FromMinutes(5)) return null;
                security.ValidateBrowserTicket(ticket);
            }
            var identity = (await security.GetPublicDescriptorAsync(token)).Fingerprint;
            lock (sync)
            {
                if (identity != found.Identity || found.Lifetime.IsCancellationRequested ||
                    !sessions.TryGetValue(digest, out var active) || found != active) return default;
                if (ticket == null) return found;
                sessions.Remove(digest);
                return Connect(found, ticket);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError("Companion session check failed ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    private Session Connect(Session found, OneWirePairingTicket ticket)
    {
        try
        {
            lock (sync)
            {
                found.Device = found.Device with { Connected = true, Expires = DateTimeOffset.UtcNow.AddMinutes(found.Device.Grant.Minutes) };
                found.Peer = new OneWireTrustedPeerDescriptor
                {
                    PeerId = ticket.PeerId, DisplayName = found.Device.Grant.Device, Fingerprint = ticket.Fingerprint,
                    KeyAgreementPublicKey = ticket.KeyAgreementPublicKey, SigningPublicKey = ticket.SigningPublicKey,
                    TrustLevel = OneWireTrustLevel.MfaVerified, ValidUntilUtc = found.Device.Expires,
                    MfaVerifiedUntilUtc = found.Device.Expires
                };
                found.Lifetime.CancelAfter(TimeSpan.FromMinutes(found.Device.Grant.Minutes));
                sessions.Add("peer:" + found.Device.Id.ToString("N"), found);
                return found;
            }
        }
        catch (Exception ex)
        {
            logger.LogError("Companion grant registration failed ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    private string Digest(string value)
    {
        try { return Convert.ToHexString(SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(value))); }
        catch (Exception ex) { logger.LogError("Companion credential processing failed ({Type}).", ex.GetType().Name); throw; }
    }

    private void Prune()
    {
        try
        {
            foreach (var key in sessions.Where(item => item.Value.Device.Expires <= DateTimeOffset.UtcNow ||
                item.Value.Lifetime.IsCancellationRequested).Select(item => item.Key).ToArray()) sessions.Remove(key);
        }
        catch (Exception ex) { logger.LogError("Companion expiry check failed ({Type}).", ex.GetType().Name); throw; }
    }
}
