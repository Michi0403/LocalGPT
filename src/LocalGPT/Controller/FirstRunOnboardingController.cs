using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace LocalGPT.Controller;

/// <summary>
/// Exposes the bounded first-run setup status and completion operation to LocalGPT frontends.
/// </summary>
/// <param name="onboarding">Builds and persists the first-run guide.</param>
/// <param name="diagnosticLogger">Receives operation failures without user or document content.</param>
[ApiController]
[Route("api/onboarding")]
[DocumentationUpdated("2.1.20")]
public sealed class FirstRunOnboardingController(ILogger<FirstRunOnboardingController> diagnosticLogger, IFirstRunOnboardingService onboarding) : ControllerBase
{
    /// <summary>
    /// Returns installer profiles, discovered local models, seeded councils and quick-start routes.
    /// </summary>
    /// <param name="refreshConnectivity">When true, performs a bounded loopback provider discovery.</param>
    /// <param name="cancellationToken">Cancels the asynchronous request.</param>
    /// <returns>An action result containing the current onboarding status.</returns>
    [HttpGet("status")]
    public async Task<ActionResult<FirstRunOnboardingStatus>> GetStatus(
        [FromQuery] bool refreshConnectivity = false,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return Ok(await onboarding.GetStatusAsync(refreshConnectivity, cancellationToken).ConfigureAwait(false));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("FirstRunOnboardingController.GetStatus failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Records that the user reviewed or dismissed the first-run guide.
    /// </summary>
    /// <param name="request">Contains the required current confirmation flag.</param>
    /// <param name="cancellationToken">Cancels the asynchronous persistence operation.</param>
    /// <returns>An action result indicating successful completion.</returns>
    [HttpPost("complete")]
    public async Task<IActionResult> Complete(
        [FromBody] CompleteFirstRunOnboardingRequest request,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await onboarding.CompleteAsync(request.UserConfirmed, cancellationToken).ConfigureAwait(false);
            return Ok(new { completed = true });
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("FirstRunOnboardingController.Complete failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}

/// <summary>
/// Carries the explicit confirmation required to dismiss first-run onboarding.
/// </summary>
[DocumentationUpdated("2.1.20")]
public sealed class CompleteFirstRunOnboardingRequest
{
    /// <summary>
    /// Gets or sets a value indicating whether user confirmed applies to the complete first run onboarding state.
    /// </summary>
    /// <value>The user confirmed value exposed by <see cref="CompleteFirstRunOnboardingRequest"/>.</value>
    public bool UserConfirmed { get; set; }
}
