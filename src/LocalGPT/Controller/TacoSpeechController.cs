using System.Net;
using LocalGPT.Services;
using Microsoft.AspNetCore.Mvc;

namespace LocalGPT.Controller;

/// <summary>Provides an explicit, same-origin local speaker for browsers lacking a matching offline voice.</summary>
/// <param name="speech">System voice renderer.</param>
/// <param name="logger">Reports request failures without text, request headers or audio.</param>
[ApiController]
[Route("api/taco/speech")]
public sealed class TacoSpeechController(TacoSpeechService speech, ILogger<TacoSpeechController> logger) : ControllerBase
{
    /// <summary>Reads one short local preview. The response is never persisted or shared with a peer.</summary>
    /// <param name="token">Cancels generation when the user stops reading.</param>
    /// <returns>In-memory WAV, or an empty status response if the local service is unavailable.</returns>
    [HttpPost, RequestSizeLimit(2048), Consumes("text/plain")]
    public async Task<IActionResult> ReadAsync(CancellationToken token)
    {
        try
        {
            Response.Headers.CacheControl = "no-store";
            Response.Headers["Cross-Origin-Resource-Policy"] = "same-origin";
            if (HttpContext.Connection.RemoteIpAddress is not { } client || !IPAddress.IsLoopback(client.IsIPv4MappedToIPv6 ? client.MapToIPv4() : client)
                || Request.Host.Host is not ("127.0.0.1" or "localhost" or "[::1]")
                || Request.Headers.Origin != $"{Request.Scheme}://{Request.Host}"
                || Request.Headers["Sec-Fetch-Site"] != "same-origin" || Request.Headers["X-Taco-Voice"] != "read")
                return StatusCode(403);
            if (Request.ContentLength is not (>= 1 and <= 2048)) return BadRequest();
            using var reader = new StreamReader(Request.Body, System.Text.Encoding.UTF8, false, leaveOpen: true);
            var text = await reader.ReadToEndAsync(token);
            return File(await speech.RenderAsync(text, Request.Headers["X-Taco-Language"].ToString(), token), "audio/wav");
        }
        catch (OperationCanceledException) { logger.LogDebug("Local reading stopped."); throw; }
        catch (ArgumentException) { logger.LogWarning("Rejected invalid speech preview."); return BadRequest(); }
        catch (Exception exception)
        {
            logger.LogWarning("Could not read the selected text ({Type}).", exception.GetType().Name);
            return StatusCode(503);
        }
    }
}
