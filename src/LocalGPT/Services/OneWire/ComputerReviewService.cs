using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using LocalGPT.WireProtocol;
using Microsoft.Extensions.Options;

namespace LocalGPT.Services.OneWire;

/// <summary>Holds short-lived, operator-visible computer requests without persisting commands or approval.</summary>
/// <param name="security">Provides the current MFA grant and verifies a fresh code on the receiving computer.</param>
/// <param name="lifetime">Coordinates graceful shutdown only after local approval.</param>
/// <param name="platform">Checks the executable for native application startup.</param>
/// <param name="options">The receiving operator's 1-Wire policy.</param>
/// <param name="logger">Reports decisions without recording codes, peers or device details.</param>
public sealed partial class ComputerReviewService(IOneWireRuntimeSecurityService security, IHostApplicationLifetime lifetime,
    IPlatformRuntimeService platform, IOptions<OneWireOptions> options, ILogger<ComputerReviewService> logger)
{
    internal const int RestartExitCode = 86;

    /// <summary>Check the grant and receipt under the same lock as insertion of a restart review.</summary>
    /// <param name="sender">Authenticated computer requesting the review.</param>
    /// <param name="id">Unique message for this review.</param>
    /// <param name="expected">Exact completed build the sender observed.</param>
    internal void OfferAfterBuild(OneWireTrustedPeerDescriptor sender, Guid id, Guid expected)
    {
        try
        {
            lock (pending)
            {
                if (expected == Guid.Empty || ResultFor(sender) is not { State: "Passed" } result || result.RequestId != expected)
                    throw new InvalidDataException("No matching successful build.");
                Offer(sender, id, ComputerReviewKind.Restart, null);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Build-linked review unavailable ({Type}).", ex.GetType().Name);
            throw;
        }
    }
    private readonly Dictionary<string, ComputerReview> pending = new(StringComparer.Ordinal);
    private int approved;
    private ComputerReview? runningBuild;
    private Guid? localBuild;

    /// <summary>Serialize locally assigned and remotely reviewed jobs against host restart.</summary>
    /// <param name="id">Unique local job.</param>
    /// <param name="begin">Acquire the host slot or release only the matching job.</param>
    internal void LocalMeetingBuild(Guid id, bool begin)
    {
        try
        {
            lock (pending)
            {
                if (begin && (RestartApproved || runningBuild != null || localBuild != null))
                    throw new InvalidOperationException("The selected host is busy.");
                if (begin) localBuild = id;
                else if (localBuild == id) localBuild = null;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Meeting builder unavailable ({Type}).", ex.GetType().Name);
            throw;
        }
    }
    private readonly Dictionary<string, (DateTimeOffset Grant, DateTimeOffset Until, ComputerBuildReceipt Receipt)> receipts = new(StringComparer.Ordinal);

    /// <summary>Local interactive circuits subscribe while mounted. Only an invalidation is broadcast.</summary>
    internal event Func<Task>? Changed;

    /// <summary>Refresh subscribed local views without disclosing any caller data over a shared hub.</summary>
    /// <returns>Completion after the currently connected listeners have handled the change.</returns>
    internal async Task NotifyAsync()
    {
        try
        {
            foreach (var listener in Changed?.GetInvocationList() ?? [])
            {
                try { await ((Func<Task>)listener)().ConfigureAwait(false); }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogWarning("A computer review display disconnected ({Type}).", ex.GetType().Name);
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError("Computer review notification failed ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Read the requesting computer’s latest result, scoped to its exact trust grant.</summary>
    /// <param name="peer">Authenticated peer, already checked by the 1-Wire route.</param>
    /// <returns>Bounded progress or null when no request is current.</returns>
    internal ComputerBuildReceipt? ResultFor(OneWireTrustedPeerDescriptor peer)
    {
        try
        {
            lock (pending)
            {
                if (!receipts.TryGetValue(peer.PeerId, out var item) || item.Grant != peer.TrustedUtc ||
                    item.Until <= DateTimeOffset.UtcNow) return null;
                if (item.Receipt.State == "Pending" && (!pending.TryGetValue(peer.PeerId, out var request) ||
                    request.Id != item.Receipt.RequestId || request.Expires <= DateTimeOffset.UtcNow))
                    return item.Receipt with { State = "Expired" };
                return item.Receipt;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Cannot read a build result ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Claim a pending request once, immediately before running the locally approved compiler.</summary>
    /// <param name="review">Exact item shown to the receiving operator.</param>
    /// <param name="token">Cancels the grant check.</param>
    /// <returns>Whether this operator won the claim while trust was still active.</returns>
    internal async Task<bool> ClaimBuildAsync(ComputerReview review, CancellationToken token)
    {
        try
        {
            if (review.Build is not { Valid: true } || !options.Value.Enabled ||
                !List(await security.GetTrustedPeersAsync(token).ConfigureAwait(false)).Contains(review)) return false;
            lock (pending)
            {
                if (RestartApproved || runningBuild != null || localBuild != null || review.Expires <= DateTimeOffset.UtcNow ||
                    !pending.TryGetValue(review.PeerId, out var current) || current != review ||
                    !receipts.TryGetValue(review.PeerId, out var item) || item.Receipt.RequestId != review.Id) return false;
                runningBuild = review;
                pending.Remove(review.PeerId);
                receipts[review.PeerId] = (item.Grant, item.Until, new(review.Id, "Running"));
                return true;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Cannot claim a build request ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Publish only the outcome of an already claimed local verification.</summary>
    /// <param name="review">Request associated with this verification.</param>
    /// <param name="handbookSha256">Digest of the verified meeting PDF if produced.</param>
    /// <param name="verification">Persisted local evidence or null after an interruption.</param>
    /// <returns>The same bounded receipt shown to the sender, or null for a stale claim.</returns>
    internal ComputerBuildReceipt? CompleteBuild(ComputerReview review, ProjectBuildVerification? verification, string? handbookSha256 = null)
    {
        try
        {
            lock (pending)
            {
                if (runningBuild != review) return null;
                runningBuild = null;
                if (!receipts.TryGetValue(review.PeerId, out var item) || item.Receipt.RequestId != review.Id ||
                    item.Grant != review.Grant || item.Receipt.State != "Running") return null;
                var passed = verification is { BuildSucceeded: true, SourceChangedDuringVerification: false } &&
                    (verification.TestsExecuted ? verification.TestsSucceeded : review.Build?.IncludeTests == false);
                receipts[review.PeerId] = (item.Grant, item.Until, new(review.Id,
                    verification is null ? "Incomplete" : passed ? "Passed" : "Failed") { HandbookSha256 = passed ? handbookSha256 : null });
                return receipts[review.PeerId].Receipt;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Cannot complete a build request ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>True only for a locally approved restart during this host lifetime.</summary>
    internal bool RestartApproved => Volatile.Read(ref approved) == 1;

    /// <summary>Packaged launchers preserve the enclosing macOS application or Linux package mount.</summary>
    internal bool LauncherOwnsRestart { get; } = Environment.GetEnvironmentVariable("LOCALGPT_RESTART_SUPERVISOR") == "1";

    /// <summary>Accept at most one pending request per peer. Do not silently replace another review.</summary>
    /// <param name="sender">Current authenticated trust binding.</param>
    /// <param name="id">Message ID verified by the computer route.</param>
    /// <param name="kind">Fixed action to present to the receiving operator.</param>
    /// <param name="build">Reviewed Git coordinates for build requests only.</param>
    internal void Offer(OneWireTrustedPeerDescriptor sender, Guid id, ComputerReviewKind kind, ComputerBuildBrief? build)
    {
        try
        {
            var now = DateTimeOffset.UtcNow;
            if (!options.Value.Enabled || id == Guid.Empty || !Enum.IsDefined(kind) ||
                (kind == ComputerReviewKind.Build ? build is not { Valid: true } : build != null) ||
                sender.PeerId != OneWireComputerStatus.PeerPrefix + sender.Fingerprint ||
                sender.TrustLevel < OneWireTrustLevel.MfaVerified ||
                sender.ValidUntilUtc is not { } valid || sender.MfaVerifiedUntilUtc is not { } mfa ||
                valid <= now || mfa <= now)
                throw new InvalidDataException("A current computer grant is required.");
            var until = new[] { now.AddMinutes(5), valid, mfa }.Min();
            lock (pending)
            {
                foreach (var key in pending.Values.Where(item => item.Expires <= now).Select(item => item.PeerId).ToArray())
                    pending.Remove(key);
                if (pending.TryGetValue(sender.PeerId, out var current) && current.Grant == sender.TrustedUtc ||
                    pending.Count >= 64 || RestartApproved)
                    throw new InvalidDataException("A review is already pending or unavailable.");
                foreach (var key in receipts.Where(entry => entry.Value.Until <= now).Select(entry => entry.Key).ToArray())
                    receipts.Remove(key);
                if (receipts.TryGetValue(sender.PeerId, out var last) && last.Grant == sender.TrustedUtc && last.Receipt.State == "Running")
                    throw new InvalidDataException("This computer already has a running build.");
                if (build != null)
                {
                    if (receipts.Count >= 64 && !receipts.ContainsKey(sender.PeerId))
                        throw new InvalidDataException("The computer review inbox is full.");
                    receipts[sender.PeerId] = (sender.TrustedUtc, valid < mfa ? valid : mfa, new(id, "Pending"));
                }
                pending[sender.PeerId] = new(id, sender.PeerId, sender.TrustedUtc, kind, until) { Build = build };
            }
            logger.LogInformation("Received a computer {Kind} request for local review.", kind);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Cannot accept a computer review ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Read only unexpired requests that still belong to the displayed MFA grants.</summary>
    /// <param name="peers">Current trusted peers from the security page.</param>
    /// <returns>Pending items in deterministic expiration order.</returns>
    internal ComputerReview[] List(IReadOnlyList<OneWireTrustedPeerDescriptor> peers)
    {
        try
        {
            var now = DateTimeOffset.UtcNow;
            lock (pending)
                return pending.Values.Where(r => r.Expires > now && peers.Any(p => p.PeerId == r.PeerId &&
                    p.TrustedUtc == r.Grant && p.ValidUntilUtc > now && p.MfaVerifiedUntilUtc > now &&
                    p.TrustLevel >= OneWireTrustLevel.MfaVerified))
                    .OrderBy(r => r.Expires).ThenBy(r => r.PeerId, StringComparer.Ordinal).ToArray();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Cannot list computer requests ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Dismiss the exact reviewed item. A stale page cannot consume a replacement request.</summary>
    /// <param name="item">The request seen by the operator.</param>
    /// <returns>True when the matching request was still pending and unexpired.</returns>
    internal bool Dismiss(ComputerReview item)
    {
        try
        {
            lock (pending)
            {
                if (!pending.TryGetValue(item.PeerId, out var current) || current != item ||
                    item.Expires <= DateTimeOffset.UtcNow) return false;
                if (item.Kind == ComputerReviewKind.Build && receipts.TryGetValue(item.PeerId, out var entry))
                    receipts[item.PeerId] = (entry.Grant, entry.Until, new(item.Id, "Dismissed"));
                return pending.Remove(item.PeerId);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Cannot dismiss a computer request ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Only the loopback review form can approve the current restart. The network route cannot call this operation.</summary>
    /// <param name="item">The exact request selected on the receiving computer.</param>
    /// <param name="code">Fresh local MFA code, never sent to the peer.</param>
    /// <param name="token">Cancels checks before the final shutdown decision.</param>
    /// <returns>True when the current host was asked to stop and relaunch.</returns>
    internal async Task<bool> ApproveRestartAsync(ComputerReview item, string code, CancellationToken token)
    {
        try
        {
            if (item.Kind != ComputerReviewKind.Restart || !options.Value.Enabled || item.Expires <= DateTimeOffset.UtcNow ||
                code.Length != 6 || !code.All(char.IsAsciiDigit) || lifetime.ApplicationStopping.IsCancellationRequested)
                return false;
            var executable = Environment.ProcessPath;
            if (executable is null || !File.Exists(executable) ||
                executable != Path.Combine(AppContext.BaseDirectory, platform.GetNativeExecutableName("LocalGPT")) ||
                !LauncherOwnsRestart && (Environment.GetEnvironmentVariable("APPIMAGE") != null ||
                    Environment.GetEnvironmentVariable("FLATPAK_ID") != null || LocalGptApplicationDataPaths.MacLauncherLog != null))
                throw new InvalidOperationException("Reopen this installation with its original launcher.");
            if (!await security.VerifyCurrentMfaCodeAsync(code, token).ConfigureAwait(false) ||
                !List(await security.GetTrustedPeersAsync(token).ConfigureAwait(false)).Contains(item))
                return false;
            token.ThrowIfCancellationRequested();
            lock (pending)
            {
                if (runningBuild != null || localBuild != null ||
                    !Dismiss(item) || Interlocked.CompareExchange(ref approved, 1, 0) != 0) return false;
            }
            logger.LogInformation("Local operator approved a graceful LocalGPT restart.");
            lifetime.StopApplication();
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError("Computer restart unavailable ({Type}).", ex.GetType().Name);
            throw;
        }
    }
}
