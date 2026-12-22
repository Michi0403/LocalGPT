using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace LocalGPT.Controller;

/// <summary>
/// Exposes the council game application operations through the web/API boundary and delegates domain work to the corresponding LocalGPT services.
/// </summary>
/// <param name="games">Council game session service dependency used by the council game workflow to provide the corresponding application capability.</param>
/// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
[ApiController]
[Route("api/council/games")]
public sealed class CouncilGameController(
    ICouncilGameSessionService games,
    ILogger<CouncilGameController> logger) : ControllerBase
{
    /// <summary>
    /// Returns the start projection for the council game API surface, obtaining current application state from the controller's collaborators and translating it into the HTTP-facing result.
    /// </summary>
    /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The HTTP-facing result produced for the caller.</returns>
    [HttpPost("start")]
    public async Task<ActionResult<CouncilGameSessionSnapshot>> Start(
        [FromBody] StartCouncilGameRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await games.StartAsync(request, cancellationToken).ConfigureAwait(false));
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or KeyNotFoundException)
        {
            logger.LogWarning(exception, "Council game start was rejected.");
            return BadRequest(new { error = exception.Message });
        }
        catch (OperationCanceledException exception) when (cancellationToken.IsCancellationRequested)
        {
            logger.LogInformation(exception, "Council game start was cancelled.");
            return Conflict(new { error = "The Council game start was cancelled." });
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Council game start failed; request and frame content were omitted.");
            return Problem(statusCode: StatusCodes.Status500InternalServerError, title: "Council game start failed");
        }
    }

    /// <summary>
    /// Returns the list projection for the council game API surface, obtaining current application state from the controller's collaborators and translating it into the HTTP-facing result.
    /// </summary>
    /// <param name="includeCompleted">Value indicating whether include completed should apply to this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The HTTP-facing result produced for the caller.</returns>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<CouncilGameSessionSnapshot>>> List(
        [FromQuery] bool includeCompleted,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await games.ListAsync(includeCompleted, cancellationToken).ConfigureAwait(false));
        }
        catch (OperationCanceledException exception) when (cancellationToken.IsCancellationRequested)
        {
            logger.LogInformation(exception, "Council game list was cancelled.");
            return Conflict(new { error = "The Council game list was cancelled." });
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Council game list failed; frame content was omitted.");
            return Problem(statusCode: StatusCodes.Status500InternalServerError, title: "Council game list failed");
        }
    }

    /// <summary>
    /// Returns the get projection for the council game API surface, obtaining current application state from the controller's collaborators and translating it into the HTTP-facing result.
    /// </summary>
    /// <param name="sessionId">Identifier of the session to use for this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The HTTP-facing result produced for the caller.</returns>
    [HttpGet("{sessionId:guid}")]
    public async Task<ActionResult<CouncilGameSessionSnapshot>> Get(
        Guid sessionId,
        CancellationToken cancellationToken)
    {
        try
        {
            var snapshot = await games.GetAsync(sessionId, cancellationToken).ConfigureAwait(false);
            return snapshot is null ? NotFound() : Ok(snapshot);
        }
        catch (OperationCanceledException exception) when (cancellationToken.IsCancellationRequested)
        {
            logger.LogInformation(exception, "Council game read was cancelled for session {GameSessionId}.", sessionId);
            return Conflict(new { error = "The Council game read was cancelled." });
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Council game read failed for session {GameSessionId}; frame content was omitted.", sessionId);
            return Problem(statusCode: StatusCodes.Status500InternalServerError, title: "Council game read failed");
        }
    }

    /// <summary>Ends only one Council game runtime and leaves the surrounding chat/provider session available.</summary>
    /// <param name="sessionId">Identifier of the game session to end.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The final game snapshot, or 404 when the game is no longer known.</returns>
    [HttpPost("{sessionId:guid}/end")]
    public async Task<ActionResult<CouncilGameSessionSnapshot>> End(Guid sessionId, CancellationToken cancellationToken)
    {
        try
        {
            var snapshot = await games.EndAsync(sessionId, "HTTP caller", cancellationToken).ConfigureAwait(false);
            return snapshot is null ? NotFound() : Ok(snapshot);
        }
        catch (OperationCanceledException exception) when (cancellationToken.IsCancellationRequested)
        {
            logger.LogInformation(exception, "Council game end was cancelled for session {GameSessionId}.", sessionId);
            return Conflict(new { error = "The Council game end was cancelled." });
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Council game end failed for session {GameSessionId}.", sessionId);
            return Problem(statusCode: StatusCodes.Status500InternalServerError, title: "Council game end failed");
        }
    }

    /// <summary>
    /// Previews control for the council game API operation, delegating application logic to the controller's services and returning the resulting HTTP-facing value.
    /// </summary>
    /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The HTTP-facing result produced for the caller.</returns>
    [HttpPost("control/preview")]
    public async Task<ActionResult<CouncilGameDirectorDecision>> PreviewControl(
        [FromBody] CouncilGameControlRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await games.PreviewControlAsync(request, cancellationToken).ConfigureAwait(false));
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or KeyNotFoundException)
        {
            logger.LogWarning(exception, "Council game control preview was rejected for session {GameSessionId}.", request.SessionId);
            return BadRequest(new { error = exception.Message });
        }
        catch (OperationCanceledException exception) when (cancellationToken.IsCancellationRequested)
        {
            logger.LogInformation(exception, "Council game control preview was cancelled for session {GameSessionId}.", request.SessionId);
            return Conflict(new { error = "The Council game control preview was cancelled." });
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Council game control preview failed for session {GameSessionId}; control content was omitted.", request.SessionId);
            return Problem(statusCode: StatusCodes.Status500InternalServerError, title: "Council game control preview failed");
        }
    }

    /// <summary>
    /// Returns the control projection for the council game API surface, obtaining current application state from the controller's collaborators and translating it into the HTTP-facing result.
    /// </summary>
    /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The HTTP-facing result produced for the caller.</returns>
    [HttpPost("control")]
    public async Task<ActionResult<CouncilGameSessionSnapshot>> Control(
        [FromBody] CouncilGameControlRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await games.ApplyControlAsync(request, cancellationToken).ConfigureAwait(false));
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or KeyNotFoundException)
        {
            logger.LogWarning(exception, "Council game control was rejected for session {GameSessionId}.", request.SessionId);
            return BadRequest(new { error = exception.Message });
        }
        catch (OperationCanceledException exception) when (cancellationToken.IsCancellationRequested)
        {
            logger.LogInformation(exception, "Council game control was cancelled for session {GameSessionId}.", request.SessionId);
            return Conflict(new { error = "The Council game control was cancelled." });
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Council game control failed for session {GameSessionId}; control and frame content were omitted.", request.SessionId);
            return Problem(statusCode: StatusCodes.Status500InternalServerError, title: "Council game control failed");
        }
    }

    /// <summary>
    /// Returns the frame projection for the council game API surface, obtaining current application state from the controller's collaborators and translating it into the HTTP-facing result.
    /// </summary>
    /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The HTTP-facing result produced for the caller.</returns>
    [HttpPost("frame")]
    public async Task<ActionResult<CouncilGameSessionSnapshot>> Frame(
        [FromBody] SubmitCouncilGameFrameRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await games.SubmitFrameAsync(request, cancellationToken).ConfigureAwait(false));
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or KeyNotFoundException)
        {
            logger.LogWarning(exception, "Council game frame was rejected for session {GameSessionId}.", request.SessionId);
            return BadRequest(new { error = exception.Message });
        }
        catch (OperationCanceledException exception) when (cancellationToken.IsCancellationRequested)
        {
            logger.LogInformation(exception, "Council game frame submission was cancelled for session {GameSessionId}.", request.SessionId);
            return Conflict(new { error = "The Council game frame submission was cancelled." });
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Council game frame submission failed for session {GameSessionId}; frame content was omitted.", request.SessionId);
            return Problem(statusCode: StatusCodes.Status500InternalServerError, title: "Council game frame submission failed");
        }
    }

    /// <summary>
    /// Returns the control mode projection for the council game API surface, obtaining current application state from the controller's collaborators and translating it into the HTTP-facing result.
    /// </summary>
    /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The HTTP-facing result produced for the caller.</returns>
    [HttpPost("control-mode")]
    public async Task<ActionResult<CouncilGameSessionSnapshot>> ControlMode(
        [FromBody] SetCouncilGameControlModeRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await games.SetControlModeAsync(
                request.SessionId,
                request.ControlMode,
                request.AutoplayEnabled,
                request.AutoplayDelayMilliseconds,
                cancellationToken).ConfigureAwait(false));
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or KeyNotFoundException)
        {
            logger.LogWarning(exception, "Council game control mode was rejected for session {GameSessionId}.", request.SessionId);
            return BadRequest(new { error = exception.Message });
        }
        catch (OperationCanceledException exception) when (cancellationToken.IsCancellationRequested)
        {
            logger.LogInformation(exception, "Council game control-mode change was cancelled for session {GameSessionId}.", request.SessionId);
            return Conflict(new { error = "The Council game control-mode change was cancelled." });
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Council game control-mode change failed for session {GameSessionId}.", request.SessionId);
            return Problem(statusCode: StatusCodes.Status500InternalServerError, title: "Council game control-mode change failed");
        }
    }

    /// <summary>
    /// Returns the input gate projection for the council game API surface, obtaining current application state from the controller's collaborators and translating it into the HTTP-facing result.
    /// </summary>
    /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The HTTP-facing result produced for the caller.</returns>
    [HttpPost("input-gate")]
    public async Task<ActionResult<CouncilGameSessionSnapshot>> InputGate(
        [FromBody] SetCouncilGameInputGateRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await games.SetInputGateAsync(request, cancellationToken).ConfigureAwait(false));
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or KeyNotFoundException)
        {
            logger.LogWarning(exception, "Council game input gate was rejected for session {GameSessionId}.", request.SessionId);
            return BadRequest(new { error = exception.Message });
        }
        catch (OperationCanceledException exception) when (cancellationToken.IsCancellationRequested)
        {
            logger.LogInformation(exception, "Council game input-gate change was cancelled for session {GameSessionId}.", request.SessionId);
            return Conflict(new { error = "The Council game input-gate change was cancelled." });
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Council game input-gate change failed for session {GameSessionId}.", request.SessionId);
            return Problem(statusCode: StatusCodes.Status500InternalServerError, title: "Council game input-gate change failed");
        }
    }

    /// <summary>
    /// Returns the display projection for the council game API surface, obtaining current application state from the controller's collaborators and translating it into the HTTP-facing result.
    /// </summary>
    /// <param name="sessionId">Identifier of the session to use for this operation.</param>
    /// <param name="x">X value supplied to the council game operation and used when producing its result.</param>
    /// <param name="y">Y value supplied to the council game operation and used when producing its result.</param>
    /// <param name="width">Width value supplied to the council game operation and used when producing its result.</param>
    /// <param name="height">Height value supplied to the council game operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The HTTP-facing result produced for the caller.</returns>
    [HttpGet("display/{sessionId:guid}")]
    public async Task<ActionResult<CouncilGameDisplaySnapshot>> Display(Guid sessionId, [FromQuery] int x, [FromQuery] int y, [FromQuery] int width, [FromQuery] int height, CancellationToken cancellationToken)
    {
        try { return Ok(await games.GetDisplayAsync(new() { SessionId = sessionId, X = x, Y = y, Width = width, Height = height }, cancellationToken).ConfigureAwait(false)); }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or KeyNotFoundException) { logger.LogWarning(ex, "Council display read was rejected for session {GameSessionId}.", sessionId); return BadRequest(new { error = ex.Message }); }
    }

    /// <summary>
    /// Returns the display text projection for the council game API surface, obtaining current application state from the controller's collaborators and translating it into the HTTP-facing result.
    /// </summary>
    /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The HTTP-facing result produced for the caller.</returns>
    [HttpPost("display/text")]
    public async Task<ActionResult<CouncilGameSessionSnapshot>> DisplayText([FromBody] WriteCouncilGameTextRequest request, CancellationToken cancellationToken)
    {
        try
        {
            return await RunDisplayMutationAsync(request.SessionId, () => games.WriteTextAsync(request, cancellationToken)).ConfigureAwait(false);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("CouncilGameController.DisplayText failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Returns the display cell projection for the council game API surface, obtaining current application state from the controller's collaborators and translating it into the HTTP-facing result.
    /// </summary>
    /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The HTTP-facing result produced for the caller.</returns>
    [HttpPost("display/cell")]
    public async Task<ActionResult<CouncilGameSessionSnapshot>> DisplayCell([FromBody] SetCouncilGameCellRequest request, CancellationToken cancellationToken)
    {
        try
        {
            return await RunDisplayMutationAsync(request.SessionId, () => games.SetCellAsync(request, cancellationToken)).ConfigureAwait(false);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("CouncilGameController.DisplayCell failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Fills one clipped Council ASCII display rectangle.</summary>
    /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The HTTP-facing result produced for the caller.</returns>
    [HttpPost("display/fill")]
    public async Task<ActionResult<CouncilGameSessionSnapshot>> DisplayFill([FromBody] FillCouncilGameRegionRequest request, CancellationToken cancellationToken)
    {
        try
        {
            return await RunDisplayMutationAsync(request.SessionId, () => games.FillRegionAsync(request, cancellationToken)).ConfigureAwait(false);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("CouncilGameController.DisplayFill failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Blits a multiline ASCII block into the Council display.</summary>
    /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The HTTP-facing result produced for the caller.</returns>
    [HttpPost("display/blit")]
    public async Task<ActionResult<CouncilGameSessionSnapshot>> DisplayBlit([FromBody] BlitCouncilGameRegionRequest request, CancellationToken cancellationToken)
    {
        try
        {
            return await RunDisplayMutationAsync(request.SessionId, () => games.BlitRegionAsync(request, cancellationToken)).ConfigureAwait(false);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("CouncilGameController.DisplayBlit failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Submits pregenerated ASCII animation frames for local client-side playback.</summary>
    /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The HTTP-facing result produced for the caller.</returns>
    [HttpPost("animation")]
    public async Task<ActionResult<CouncilGameSessionSnapshot>> Animation([FromBody] SubmitCouncilGameAnimationRequest request, CancellationToken cancellationToken)
    {
        try
        {
            return await RunDisplayMutationAsync(request.SessionId, () => games.SubmitAnimationAsync(request, cancellationToken)).ConfigureAwait(false);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("CouncilGameController.Animation failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Returns the run display mutation projection for the council game API surface, obtaining current application state from the controller's collaborators and translating it into the HTTP-facing result.
    /// </summary>
    /// <param name="sessionId">Identifier of the session to use for this operation.</param>
    /// <param name="operation">Operation value supplied to the council game operation and used when producing its result.</param>
    /// <returns>The HTTP-facing result produced for the caller.</returns>
    private async Task<ActionResult<CouncilGameSessionSnapshot>> RunDisplayMutationAsync(Guid sessionId, Func<Task<CouncilGameSessionSnapshot>> operation)
    {
        try { return Ok(await operation().ConfigureAwait(false)); }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or KeyNotFoundException)
        {
            logger.LogWarning(ex, "Council display mutation was rejected for session {GameSessionId}.", sessionId);
            return BadRequest(new { error = ex.Message });
        }
    }

}
