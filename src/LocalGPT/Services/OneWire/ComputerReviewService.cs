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
public sealed class ComputerReviewService(IOneWireRuntimeSecurityService security, IHostApplicationLifetime lifetime,
    IPlatformRuntimeService platform, IOptions<OneWireOptions> options, ILogger<ComputerReviewService> logger)
{
    internal const int RestartExitCode = 86;
    private readonly Dictionary<string, ComputerReview> pending = new(StringComparer.Ordinal);
    private int approved;

    /// <summary>True only for a locally approved restart during this host lifetime.</summary>
    internal bool RestartApproved => Volatile.Read(ref approved) == 1;

    /// <summary>Packaged launchers preserve the enclosing macOS application or Linux package mount.</summary>
    internal bool LauncherOwnsRestart { get; } = Environment.GetEnvironmentVariable("LOCALGPT_RESTART_SUPERVISOR") == "1";

    /// <summary>Accept at most one pending request per peer. Do not silently replace another review.</summary>
    /// <param name="sender">Current authenticated trust binding.</param>
    /// <param name="id">Message ID verified by the computer route.</param>
    /// <param name="kind">Fixed action to present to the receiving operator.</param>
    internal void Offer(OneWireTrustedPeerDescriptor sender, Guid id, ComputerReviewKind kind)
    {
        try
        {
            var now = DateTimeOffset.UtcNow;
            if (!options.Value.Enabled || id == Guid.Empty || !Enum.IsDefined(kind) ||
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
                pending[sender.PeerId] = new(id, sender.PeerId, sender.TrustedUtc, kind, until);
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
                return pending.TryGetValue(item.PeerId, out var current) && current == item &&
                    pending.Remove(item.PeerId) && item.Expires > DateTimeOffset.UtcNow;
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
            if (!Dismiss(item) || Interlocked.CompareExchange(ref approved, 1, 0) != 0) return false;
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
