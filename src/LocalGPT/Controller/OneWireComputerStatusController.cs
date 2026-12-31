using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using LocalGPT.Services.OneWire;
using Microsoft.AspNetCore.Connections.Features;
using Microsoft.AspNetCore.Mvc;

namespace LocalGPT.Controller;

/// <summary>Handles protected status and operator review requests on the configured private HTTPS listener.</summary>
/// <param name="checks">Authenticates the request and correlates the reply.</param>
/// <param name="participant">Scoped Council inventory on an authenticated connection.</param>
/// <param name="network">Classifies the actual peer address.</param>
/// <param name="listener">The single configured application HTTPS listener.</param>
/// <param name="logger">Reports rejection categories without device identifiers.</param>
[ApiController]
public sealed class OneWireComputerStatusController(OneWireComputerCheckService checks, INetworkCertificateService network,
    CompanionListener listener, MaintenanceParticipantService participant, ILogger<OneWireComputerStatusController> logger) : ControllerBase
{
    /// <summary>Return only the signed and encrypted running application status to a trusted LocalGPT.</summary>
    /// <param name="body">A protected 1-Wire capability request.</param>
    /// <param name="cancellationToken">Stops processing when the caller disconnects.</param>
    /// <returns>Protected JSON or a generic rejection without details about enrolled hosts.</returns>
    [HttpPost(OneWireComputerStatus.Route), HttpPost(OneWireComputerStatus.ReviewRoute), HttpPost(OneWireComputerStatus.PairRoute),
        Consumes("application/json"), RequestSizeLimit(OneWireComputerCheckService.MaximumBytes)]
    public async Task<IActionResult> Check([FromBody] JsonElement body, CancellationToken cancellationToken)
    {
        try
        {
            Response.Headers.CacheControl = "no-store";
            var ip = HttpContext.Connection.RemoteIpAddress;
            if (ip is { IsIPv4MappedToIPv6: true }) ip = ip.MapToIPv4();
            var local = HttpContext.Connection.LocalIpAddress;
            if (local is { IsIPv4MappedToIPv6: true }) local = local.MapToIPv4();
            if (!listener.Tls || listener.Port != HttpContext.Connection.LocalPort || local is null || !network.IsPrivateAddress(local) ||
                !Request.IsHttps || HttpContext.Features.Get<ITlsHandshakeFeature>() is null || ip is null ||
                !network.IsPrivateAddress(ip) || Request.Headers.ContainsKey("Origin"))
                return StatusCode(StatusCodes.Status403Forbidden);
            var frame = body.GetRawText();
            if (Encoding.UTF8.GetByteCount(frame) > OneWireComputerCheckService.MaximumBytes)
                return StatusCode(StatusCodes.Status413PayloadTooLarge);
            if (string.Equals(Request.Path.Value?.TrimEnd('/'), "/" + OneWireComputerStatus.PairRoute, StringComparison.OrdinalIgnoreCase))
                return Content(checks.ExchangePublicTicket(frame), "application/json", Encoding.UTF8);
            var review = string.Equals(Request.Path.Value?.TrimEnd('/'), "/" + OneWireComputerStatus.ReviewRoute, StringComparison.OrdinalIgnoreCase);
            return Content(await checks.AnswerAsync(frame, cancellationToken, review, participant).ConfigureAwait(false), "application/json", Encoding.UTF8);
        }
        catch (Exception ex) when (ex is InvalidDataException or CryptographicException or JsonException or ArgumentException or FormatException)
        {
            logger.LogWarning("Rejected a computer status request ({Type}).", ex.GetType().Name);
            return StatusCode(StatusCodes.Status403Forbidden);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError("Cannot answer a computer status request ({Type}).", ex.GetType().Name);
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        }
    }
}
