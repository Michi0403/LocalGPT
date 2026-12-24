using System.Net;
using System.Security.Cryptography;
using LocalGPT.Services.OneWire;
using LocalGPT.WireProtocol;
using LocalGPT.Interfaces;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Services;
using Microsoft.AspNetCore.Mvc;

namespace LocalGPT.Controller;

/// <summary>Direct browser transport. There is no public relay and no cookie-based authority.</summary>
/// <param name="sessions">Device grants issued on this host.</param>
/// <param name="wire">The same 1-Wire signing, encryption and peer verification as desktop integrations.</param>
/// <param name="replay">Shared 1-Wire freshness and duplicate-message policy.</param>
/// <param name="companion">Scoped connection to the chat and calendar workflows.</param>
/// <param name="environment">Allows the local preview origin only in development.</param>
/// <param name="logger">Diagnostics limited to failure types.</param>
[ApiController, Route("api/companion/v1")]
public sealed class CompanionController(CompanionSessions sessions, OneWireRuntimeSecurityService wire, IOneWireReplayGuard replay, MobileCompanionService companion,
    IWebHostEnvironment environment, ILogger<CompanionController> logger) : ControllerBase
{
    /// <summary>Allow browser preflight only for the Companion operations and the trusted origin.</summary>
    /// <param name="actionName">Requested version-one operation.</param>
    /// <returns>Empty HTTP response without any device information.</returns>
    [HttpOptions("{actionName}")]
    public IActionResult Options(string actionName)
    {
        try
        {
            if (!Allow(actionName) || Request.Headers.AccessControlRequestMethod != "POST") return StatusCode(403);
            Response.Headers.AccessControlAllowMethods = "POST";
            Response.Headers.AccessControlAllowHeaders = "Authorization, Content-Type";
            return NoContent();
        }
        catch (Exception ex) { logger.LogError("Companion preflight failed ({Type}).", ex.GetType().Name); throw; }
    }

    private bool Allow(string operation)
    {
        try
        {
            Response.Headers.CacheControl = "no-store";
            var origin = Request.Headers.Origin.ToString();
            var loopback = HttpContext.Connection.RemoteIpAddress is { } ip && IPAddress.IsLoopback(ip)
                && Request.Host.Host is "127.0.0.1" or "localhost" or "[::1]";
            if (operation is not ("request" or "review" or "withdraw" or "pair" or "catalog" or "chat" or "plan" or "activities" or "tools" or "tool" or "draft" or "file" or "leave") ||
                (!Request.IsHttps && !loopback) || (origin == CompanionSessions.Preview && !(loopback && environment.IsDevelopment())) ||
                (origin != CompanionSessions.Site && origin != CompanionSessions.Preview && !sessions.TrustedOrigin(origin))) return false;
            Response.Headers.AccessControlAllowOrigin = origin;
            Response.Headers.Append("Vary", "Origin");
            return true;
        }
        catch (Exception ex) { logger.LogError("Companion origin check failed ({Type}).", ex.GetType().Name); throw; }
    }

    /// <summary>Bootstrap over HTTPS or open one signed and encrypted 1-Wire command. No general-purpose dispatch.</summary>
    /// <param name="actionName">Allowlisted operation bound to the signed capability.</param>
    /// <param name="token">Cancels work when the client disconnects.</param>
    /// <returns>A pending review (202), confirmed withdrawal (204), host ticket or sealed, correlated 1-Wire result.</returns>
    [HttpPost("{actionName}"), RequestSizeLimit(32 * 1024 * 1024)]
    public async Task<IActionResult> Submit(string actionName, CancellationToken token)
    {
        try
        {
            if (!Allow(actionName) || !Request.HasJsonContentType()) return StatusCode(403);
            var options = new JsonSerializerOptions { AllowDuplicateProperties = false, RespectNullableAnnotations = true };
            OneWirePairingTicket? ticket = null;
            if (actionName is "pair" or "request" or "review" or "withdraw")
            {
                if (Request.ContentLength is not (> 0 and <= 4096)) return BadRequest();
                ticket = await JsonSerializer.DeserializeAsync<OneWirePairingTicket>(Request.Body, options, token);
                if (ticket == null) return BadRequest();
            }
            var origin = Request.Headers.Origin.ToString();
            CompanionSessions.Session? session;
            if (actionName == "request")
            {
                var response = await sessions.RequestAsync(origin, ticket!, token);
                if (response.Receipt is { } receipt)
                    return Accepted(new { id = receipt.Id.ToString("N"), identity = response.Identity, expires = receipt.Expires });
                session = response.Session;
                if (session == null)
                    return StatusCode(403, new { error = "Pairing was declined or expired. Review the request on the computer before trying again." });
            }
            else if (actionName is "review" or "withdraw")
            {
                var response = await sessions.ReviewAsync(origin, ticket!, actionName == "withdraw", token);
                if (!response.Accepted) return StatusCode(403);
                if (actionName == "withdraw") return NoContent();
                session = response.Session;
                if (session == null) return Accepted();
            }
            else session = await sessions.AuthenticateAsync(Request.Headers.Authorization.ToString(), origin, ticket, token);
            if (session?.Peer == null) return Unauthorized();
            if (ticket != null)
            {
                var host = await wire.CreatePairingTicketAsync(TimeSpan.FromMinutes(5), token);
                if (host.Fingerprint != session.Identity) return Unauthorized();
                return Content(JsonSerializer.Serialize(new { id = session.Device.Id.ToString("N"), host }), "application/json");
            }
            using var cancel = CancellationTokenSource.CreateLinkedTokenSource(token, session.Lifetime.Token);
            if (!await session.Active.WaitAsync(0, cancel.Token)) return Conflict();
            try
            {
                var frame = await JsonSerializer.DeserializeAsync<OneWireEnvelope>(Request.Body, options, cancel.Token);
                var now = DateTimeOffset.UtcNow;
                if (frame == null || frame.ProtocolVersion != OneWireProtocol.Version ||
                    frame.SourcePeerId != session.Peer.PeerId || frame.TargetPeerId != "localgpt" ||
                    frame.MessageType != OneWireMessageType.Invoke || frame.CapabilityKey != "companion." + actionName ||
                    frame.SecurityMode != OneWireSecurityMode.EncryptedAndSigned || frame.AuthenticationTag?.Length != 24 ||
                    frame.Sequence <= session.Sequence || frame.MessageId == Guid.Empty || frame.CorrelationId != frame.MessageId ||
                    frame.CreatedUtc > now.AddMinutes(1) || frame.ExpiresUtc is not { } expiry || expiry <= now ||
                    expiry - frame.CreatedUtc != TimeSpan.FromMinutes(2) || frame.UserConfirmed ||
                    frame.ApprovalMode != OneWireApprovalMode.AskEveryTime || frame.ExecutionMode != OneWireExecutionMode.Once ||
                    frame.Properties != null || frame.Organs == null || frame.Skills == null) return Unauthorized();
                await wire.UnprotectFrameAsync(frame, session, cancel.Token);
                if (!replay.TryAccept(frame.SourcePeerId, frame.MessageId, frame.CreatedUtc)) return Conflict();
                session.Sequence = frame.Sequence;
                var result = await DispatchAsync(session, actionName, frame.Properties, cancel.Token);
                var reply = new OneWireEnvelope
                {
                    SourcePeerId = "localgpt", TargetPeerId = session.Peer.PeerId,
                    MessageType = OneWireMessageType.WorkResult, Sequence = frame.Sequence,
                    ReplyToMessageId = frame.MessageId, CorrelationId = frame.CorrelationId,
                    CapabilityKey = frame.CapabilityKey, ExpiresUtc = DateTimeOffset.UtcNow.AddMinutes(2),
                    Properties = new() { ["result"] = JsonSerializer.SerializeToElement(result, JsonSerializerOptions.Web) }
                };
                await wire.ProtectFrameAsync(reply, session, cancel.Token);
                if (reply.SecurityMode != OneWireSecurityMode.EncryptedAndSigned) return Unauthorized();
                if (actionName == "leave") sessions.Revoke(session.Device.Id);
                return Content(JsonSerializer.Serialize(reply), "application/json");
            }
            finally { session.Active.Release(); }
        }
        catch (CryptographicException) { logger.LogWarning("Companion 1-Wire verification rejected."); return Unauthorized(); }
        catch (CompanionInputException ex)
        {
            logger.LogWarning("Companion input needs review.");
            return BadRequest(new { error = ex.Message });
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or BadHttpRequestException or ArgumentException or FormatException)
        {
            logger.LogWarning("Invalid Companion request ({Type}).", ex.GetType().Name);
            return BadRequest(new { error = "Check your selections, time and file format." });
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError("Companion request failed ({Type}).", ex.GetType().Name);
            return StatusCode(503, new { error = "The host could not confirm completion. Check LocalGPT before repeating this request." });
        }
    }

    /// <summary>Run only a grant-scoped action. Approval flags and controller names from the client confer no authority.</summary>
    /// <param name="session">The verified device on this host.</param>
    /// <param name="action">Verified capability suffix.</param>
    /// <param name="payload">Decrypted command and optional media.</param>
    /// <param name="token">Cancels on revocation, expiry or disconnect.</param>
    /// <returns>A result to protect for this browser alone.</returns>
    private async Task<object> DispatchAsync(CompanionSessions.Session session, string action,
        Dictionary<string, JsonElement>? payload, CancellationToken token)
    {
        try
        {
            if (action == "leave") return new { disconnected = true };
            var grant = session.Device.Grant;
            if (action == "catalog") return await companion.CatalogAsync(session, Request.IsHttps, token);
            if (action == "activities" && (grant.Calendar || Request.IsHttps && grant.Councils))
                return await companion.ActivitiesAsync(session, Request.IsHttps, token);
            if (action == "tools" && Request.IsHttps && grant.Tools)
                return await companion.ToolsAsync(session, null, token);
            if (payload == null || !payload.TryGetValue("request", out var data) || data.GetRawText().Length > 65536)
                throw new InvalidDataException();
            var json = new JsonSerializerOptions(JsonSerializerDefaults.Web)
                { AllowDuplicateProperties = false, RespectNullableAnnotations = true };
            if (action == "file" && Request.IsHttps && grant.Downloads)
                return await companion.FileAsync(session, data.Deserialize<CompanionFileRequest>(json) ?? throw new InvalidDataException(), token);
            if (action is "draft" or "tool" && Request.IsHttps && grant.Tools)
                return await companion.ToolsAsync(session, data.Deserialize<CompanionToolRequest>(json) ?? throw new InvalidDataException(), token, draft: action == "draft");
            var command = data.Deserialize<CompanionRequest>(json);
            if (command == null || command.Id == Guid.Empty || command.Models is not { Length: > 0 } ||
                command.Models.Any(string.IsNullOrWhiteSpace) || command.Prompt == null || command.Team == null ||
                command.Prompt.Length > 16000 || command.Models.Distinct().Count() != command.Models.Length) throw new InvalidDataException();
            if (session.Started.Contains(command.Id)) return new { error = "Already submitted. Check the original chat or calendar." };
            CompanionMedia? file = null;
            if (payload.TryGetValue("file", out var part))
            {
                if (action != "chat" || !session.Device.Grant.Media) throw new InvalidDataException();
                file = part.Deserialize<CompanionMedia>(JsonSerializerOptions.Web);
                if (file?.Bytes == null || string.IsNullOrEmpty(file.ContentType)) throw new InvalidDataException();
            }
            if (string.IsNullOrWhiteSpace(command.Prompt) && !(action == "chat" && command.Transcribe && file != null))
                throw new CompanionInputException("Type a message or include a WAV with transcription enabled.");
            if (action == "chat" && command.Team.Length != 0 && (!grant.Councils || !Request.IsHttps))
                throw new CompanionInputException("Use HTTPS and pair with Council access on the host.");
            if (action == "chat") return await companion.ChatAsync(session, command, file, token);
            if (action == "plan" && session.Device.Grant.Calendar) return await companion.ScheduleAsync(session, command, token);
            throw new InvalidDataException();
        }
        catch (CompanionInputException ex) { logger.LogWarning("Companion request needs review."); return new { error = ex.Message }; }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Companion action stopped ({Type}).", ex.GetType().Name);
            throw;
        }
    }
}
