using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;

namespace LocalGPT.Services.OneWire;

/// <summary>Runs a single reviewed build for either the local Council or the project editor.</summary>
/// <param name="reviews">Owns pending reviews and grant-scoped receipts for the running host.</param>
/// <param name="maintenance">Applies the local workspace, compiler and exact checkout checks.</param>
/// <param name="security">Reads current computer grants from the local trust store.</param>
/// <param name="tools">Resolves Git on this computer.</param>
/// <param name="logger">Reports outcome categories without project or peer data.</param>
public sealed class ComputerBuildService(ComputerReviewService reviews, IProjectMaintenanceService maintenance,
    IOneWireRuntimeSecurityService security, IToolchainEnvironmentService tools, ILogger<ComputerBuildService> logger)
{
    /// <summary>Read the current build inbox without disclosing unrelated restart or update requests.</summary>
    /// <param name="token">Cancels the local grant lookup.</param>
    /// <returns>Unexpired build requests in deterministic review order.</returns>
    internal async Task<ComputerReview[]> GetPendingAsync(CancellationToken token)
    {
        try
        {
            var grants = await security.GetTrustedPeersAsync(token).ConfigureAwait(false);
            return reviews.List(grants).Where(r => r.Kind == ComputerReviewKind.Build && r.Build != null).ToArray();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Cannot read incoming builds ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Claim a current review once and publish a bounded outcome even after interruption.</summary>
    /// <param name="review">Exact pending item selected on this computer.</param>
    /// <param name="projectId">Local project registered for this revision.</param>
    /// <param name="local">Builder-owned settings after the operator's decision.</param>
    /// <param name="token">Cancels the grant check and local verification.</param>
    /// <returns>The shared receipt, or null if the request can no longer be claimed.</returns>
    internal async Task<ComputerBuildReceipt?> RunApprovedAsync(ComputerReview review, Guid projectId,
        RunProjectBuildVerificationRequest local, CancellationToken token)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            if (!local.UserConfirmed || projectId == Guid.Empty || local.RevisionId == Guid.Empty ||
                review.Kind != ComputerReviewKind.Build || review.Build is not { Valid: true } brief ||
                brief.IncludeTests && string.IsNullOrWhiteSpace(local.TestArguments))
                throw new ArgumentException("Review the project, revision, compiler and required tests.");
            var git = tools.PreviewPath("git").First;
            if (string.IsNullOrWhiteSpace(git))
                throw new InvalidOperationException("Verify Git in Install → Toolchains before reviewing a build.");
            local.PeerCheckout = (git, brief);
            if (!await reviews.ClaimBuildAsync(review, token).ConfigureAwait(false)) return null;

            ProjectBuildVerification? result = null;
            ComputerBuildReceipt? receipt;
            try
            {
                await reviews.NotifyAsync().ConfigureAwait(false);
                result = await maintenance.RunBuildVerificationAsync(projectId, local, token).ConfigureAwait(false);
            }
            finally
            {
                receipt = reviews.CompleteBuild(review, result);
                await reviews.NotifyAsync().ConfigureAwait(false);
            }
            return receipt;
        }
        catch (ArgumentException)
        {
            logger.LogWarning("Incomplete local build review.");
            throw;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError("Computer build verification failed ({Type}).", ex.GetType().Name);
            throw;
        }
    }
}
