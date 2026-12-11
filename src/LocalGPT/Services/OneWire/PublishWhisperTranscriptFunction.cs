using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;

namespace LocalGPT.Services.OneWire;

/// <summary>Sends the exact output of an approved GRAFT Whisper test to a reviewed PublisherStudio Story destination.</summary>
public sealed class PublishWhisperTranscriptFunction(ILocalAiRuntimeService runtime, IOrganicDxFunctionSupport support,
    IOneWirePeerRegistry peers, IOneWireConnectionRegistry connections, IOneWireWorkSpooler spooler,
    PublisherDocumentDeliveryStore deliveries, ILogger<PublishWhisperTranscriptFunction> logger) : IDxAiFunctionHandler
{
    private readonly JsonSerializerOptions transcriptJson = new(JsonSerializerDefaults.Web);

    /// <inheritdoc />
    public DxaichatFunctionInfo Descriptor { get; } = new(
        "localgpt.training.whisper-lora.publish-transcript", "POST",
        "/api/dxai/functions/localgpt.training.whisper-lora.publish-transcript/invoke",
        "Transcribe the exact approved Whisper adapter test input and request a new Story in an open PublisherStudio publication.",
        "Provide the recorded model installation, test deployment, workspace WAV, and exact PublisherStudio peer, session, publication, page and title.",
        "Requires LocalGPT approval and separate PublisherStudio approval. Sends the verified plaintext transcript to the selected paired application.",
        IsReadOnly: false, AvailableToAi: false, RequiresHumanConfirmation: true, SupportsDirectInvocation: true,
        SupportsAutomaticInvocation: false, SupportsDeferredApprovalRequest: true, ApprovalRequiredBeforeCompletion: true, Source: "DIHandler",
        ParameterSchemaJson: """
        {
          "type":"object",
          "required":["modelInstallationId","testDeploymentId","workspaceName","relativePath","peerId","sessionId","publicationId","page","title"],
          "properties":{
            "modelInstallationId":{"type":"string","minLength":1,"maxLength":120},
            "testDeploymentId":{"type":"string","format":"uuid"},
            "workspaceName":{"type":"string","minLength":1},
            "relativePath":{"type":"string","minLength":1},
            "peerId":{"type":"string","minLength":1},
            "sessionId":{"type":"string","format":"uuid"},
            "publicationId":{"type":"string","format":"uuid"},
            "page":{"type":"integer","minimum":1},
            "title":{"type":"string","minLength":1,"maxLength":120}
          },
          "additionalProperties":false
        }
        """) { WorkbenchOnly = true };

    /// <inheritdoc />
    public async Task<DxAiFunctionInvocationResult> InvokeAsync(DxAiFunctionInvocationRequest request,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (!request.UserConfirmed || request.OperationId is not { } operationId || operationId == Guid.Empty)
                return new() { Status = "HumanConfirmationRequired", Error = "Approve the exact recording and PublisherStudio destination." };
            var parameters = request.Parameters;
            if (parameters.ValueKind != JsonValueKind.Object)
                return support.Invalid("Supply the approved transcript parameters.");
            var modelInstallationId = support.GetString(parameters, "modelInstallationId").Trim();
            var workspace = support.GetString(parameters, "workspaceName").Trim();
            var relativePath = support.GetString(parameters, "relativePath");
            var peerId = support.GetString(parameters, "peerId").Trim();
            var title = support.GetString(parameters, "title").Trim();
            if (modelInstallationId.Length is 0 or > 120 || workspace.Length == 0 || string.IsNullOrWhiteSpace(relativePath) ||
                peerId.Length == 0 || title.Length is 0 or > 120 ||
                !Guid.TryParse(support.GetString(parameters, "testDeploymentId"), out var testId) || testId == Guid.Empty ||
                !Guid.TryParse(support.GetString(parameters, "sessionId"), out var sessionId) || sessionId == Guid.Empty ||
                !Guid.TryParse(support.GetString(parameters, "publicationId"), out var publicationId) || publicationId == Guid.Empty ||
                !parameters.TryGetProperty("page", out var number) || number.ValueKind != JsonValueKind.Number ||
                !number.TryGetInt32(out var page) || page < 1)
                return support.Invalid("Supply the exact approved model, audio, peer, session, publication, page and title.");

            if (deliveries.HasTranscriptDispatch(operationId))
                return new() { Status = "AlreadyDispatched", Error = "This exact approval has already attempted delivery. Check the original PublisherStudio approval and Story before making a new request." };

            var peer = peers.GetPeers().SingleOrDefault(item => string.Equals(item.PeerId, peerId, StringComparison.OrdinalIgnoreCase));
            var capability = peer is null ? null : support.FindCapability(peer, PublisherDocumentDeliveryStore.Capability);
            if (capability is null || !connections.IsConnected(peerId) ||
                !capability.UiActivationKeys.Contains("publisherstudio.transcript.verified", StringComparer.Ordinal))
                return new() { Status = "CapabilityUnavailable", Error = "The selected connected PublisherStudio does not advertise verified transcript insertion." };

            var transcription = await runtime.TranscribeWorkspaceAudioAsync(new()
            {
                ModelInstallationId = modelInstallationId, WorkspaceName = workspace, RelativePath = relativePath,
                GraftWhisperLoraTestDeploymentId = testId
            }, cancellationToken).ConfigureAwait(false);
            if (!transcription.Succeeded || transcription.GraftTranscript is not { } source || source.TestDeploymentId != testId)
                return new() { Status = "Failed", Error = "The approved Whisper test returned no verified transcript." };

            var content = transcription.Text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
            var payload = JsonSerializer.SerializeToElement(new
            {
                kind = "text", content, title, sessionId, publicationId, page, transcript = source
            }, transcriptJson);
            var envelope = support.CreateInvokeEnvelope(peerId, capability, payload, OneWireExecutionMode.SequentialSpool,
                $"verified-transcript:{operationId:N}", null, request.UserConfirmed, string.Empty);
            envelope.MessageId = operationId;
            envelope.CorrelationId = operationId;
            if (deliveries.RecordApprovedTranscript(peerId, envelope, request.ConversationId))
                return new() { Status = "AlreadyDispatched", Error = "This exact approval has already attempted delivery." };
            var work = spooler.Enqueue(envelope, request.ConversationId);
            if (await connections.SendAsync(peerId, envelope, cancellationToken).ConfigureAwait(false))
                return support.Queued(work, peerId, PublisherDocumentDeliveryStore.Capability);

            const string error = "PublisherStudio did not acknowledge the transcript request. Check the original approval before attempting another insertion.";
            spooler.Fail(work.Id, error);
            return new() { Status = "Failed", Error = error };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning("Could not send verified Whisper transcript ({ErrorType}).", exception.GetType().Name);
            return new() { Status = "Failed", Error = "The verified transcript could not be sent. Review LocalGPT diagnostics and the original PublisherStudio approval." };
        }
    }
}
