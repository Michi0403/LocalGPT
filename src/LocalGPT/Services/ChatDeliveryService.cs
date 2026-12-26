using System.Text.Json;
using System.Text.RegularExpressions;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using LocalGPT.Services.OneWire;
using LocalGPT.WireProtocol;

namespace LocalGPT.Services;

/// <summary>Resolves returned files and submits reviewed documents through the ordinary two-party broker.</summary>
public sealed class ChatDeliveryService(ILogger<ChatDeliveryService> diagnosticLogger, ICouncilArtifactService council, ILocalAiArtifactService media,
    IOneWirePeerRegistry peers, IOneWireConnectionRegistry connections, IOneWireWorkSpooler work,
    IGoalExecutionLedgerService ledger, IServiceScopeFactory scopes, PublisherDocumentDeliveryStore deliveries)
{
    internal bool IsLocalTab(string url)
    {
        try
        {
            return url.StartsWith('/') && !url.StartsWith("//", StringComparison.Ordinal) &&
        !url.Contains('\\') && !url.Any(char.IsControl);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ChatDeliveryService.IsLocalTab failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal string? MediaType(ChatUploadWorkspaceInputFile source)
    {
        try
        {
            if (source.Data.IsEmpty) return null;
            return Path.GetExtension(source.Name).ToLowerInvariant() switch
            {
                ".pdf" when source.Data.Span.StartsWith("%PDF-"u8) => "application/pdf",
                ".png" => "image/png", ".jpg" or ".jpeg" => "image/jpeg", ".webp" => "image/webp",
                ".avif" => "image/avif", ".gif" => "image/gif", ".webm" => "video/webm", ".mp4" => "video/mp4",
                ".mp3" => "audio/mpeg", ".wav" => "audio/wav", ".flac" => "audio/flac", ".ogg" => "audio/ogg",
                ".m4a" => "audio/mp4", ".mov" => "video/quicktime", _ => null
            };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ChatDeliveryService.MediaType failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal const string Capability = PublisherDocumentDeliveryStore.Capability;
    internal const string Broker = DeferredDxAiInvocationService.OrganicBrokerFunction;
    internal IReadOnlyList<string> Documents { get; } = ["pdf", "text", "rtf", "txt", "html", "csv", "spreadsheet"];

    // The most recent user turn is a hint for checklist creation only. Never infer consent from text.
    internal List<ChatOutputRequirement> Requested(string? turn)
    {
        try
        {
        if (string.IsNullOrWhiteSpace(turn)) return [];
        var input = turn[..Math.Min(turn.Length, 12000)];
        // Exclusions in another sentence ("No other outputs") must not erase a positive request.
        input = string.Join(" ", Regex.Split(input, @"(?<=[.!?])\s+").Where(sentence =>
            !Regex.IsMatch(sentence, @"\b(no|never|without|not|don't|kein\w*|ohne|nicht|read|summarize|explain|review|analyse|analyze|lies|erkläre)\b",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)));
        const RegexOptions options = RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.NonBacktracking;
        if (!Regex.IsMatch(input, @"\b(create|make|write|export|return|give|produce|deliver|save|generate|send|render|provide|download|attach|draw|build|need|want|brauche|möchte|mach\w*|erstell\w*|schreib\w*|liefer\w*|speicher\w*|exportier\w*|gib|als|as)\b", options)) return [];
        return Regex.Matches(input, @"\b(pdf|docx|xlsx|excel(?:tabelle|datei)?|spreadsheet|workbook|arbeitsmappe|rtf|html|txt|csv|zip|png|jpg|jpeg|mp4|wav|mp3|image|picture|illustration|video|audio|gallery|bild|galerie)\b", options)
            .Select(m => m.Value.ToLowerInvariant() switch
            {
                "docx" => "text", "xlsx" or "excel" or "exceltabelle" or "exceldatei" or "spreadsheet" or "workbook" or "arbeitsmappe" => "spreadsheet",
                "bild" or "picture" or "illustration" => "image", "galerie" => "gallery",
                var value => value
            }).Distinct().Select(kind => new ChatOutputRequirement { Kind = kind }).ToList();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ChatDeliveryService.Requested failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal string[] Publishers()
    {
        try
        {
            return peers.GetPeers().Where(peer => connections.IsConnected(peer.PeerId) &&
        peer.Capabilities.Any(c => c.Key == Capability && c.IsOnline && c.IsEnabled && c.IsExposedToPeer && c.AllowPeerInvocation))
        .Select(p => p.PeerId).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ChatDeliveryService.Publishers failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal string[] CapturePeers(bool recording)
    {
        try
        {
            return peers.GetPeers().Where(peer => connections.IsConnected(peer.PeerId) &&
        peer.Capabilities.Any(c => c.Key == (recording ? "publisher.screen.record" : "publisher.screen.capture") &&
            c.IsOnline && c.IsEnabled && c.IsExposedToPeer && c.AllowPeerInvocation)).Select(p => p.PeerId).Distinct().ToArray();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ChatDeliveryService.CapturePeers failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal async Task<string> CaptureAsync(Guid chat, string peer, bool recording, bool audio, int seconds, CancellationToken token)
    {
        try
        {
            if (chat == Guid.Empty || !CapturePeers(recording).Contains(peer)) return "Connect a PublisherStudio with this capture capability.";
            await using var scope = scopes.CreateAsyncScope();
            var operation = Guid.NewGuid();
            var parameters = new Dictionary<string, object>
            {
                ["peerId"] = peer, ["workOrderKey"] = $"chat-capture:{operation:N}",
                ["reason"] = recording ? "Record the chosen tab for media review in this chat." :
                    "Capture the selected page or video frame for review in this chat."
            };
            if (recording)
            {
                parameters["maximumSeconds"] = seconds;
                parameters["includeAudio"] = audio;
            }
            var result = await scope.ServiceProvider.GetRequiredService<IDxAiFunctionRegistry>().InvokeAsync(
                recording ? "publisher.screen.record.request" : "publisher.screen.capture.request",
                new DxAiFunctionInvocationRequest
                {
                    OperationId = operation, ConversationId = chat, RequestedBy = "Chat media review",
                    Parameters = JsonSerializer.SerializeToElement(parameters)
                }, token).ConfigureAwait(false);
            return result.Status == "HumanApprovalPending" || result.Succeeded
                ? "Check approvals in both apps. Select just the source tab in PublisherStudio. The result will appear in this chat."
                : $"Capture request stopped ({result.Status}). Check the original request in Approvals & team.";
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ChatDeliveryService.CaptureAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal async Task<string> GuidanceAsync(string team, CancellationToken token)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var models = await scope.ServiceProvider.GetRequiredService<IProviderModelRuntimeService>()
                .GetCandidatesAsync(token).ConfigureAwait(false);
            var tested = await scope.ServiceProvider.GetRequiredService<Benchmarking.ModelReadinessService>()
                .ReviewersAsync(models.Where(m => m.IsInstalled && m.IsLocal), team, token).ConfigureAwait(false);
            var matches = tested.Where(row => row.Pass > 0).Take(4).Select(row =>
                $"{row.Model.DisplayName} ({row.Pass}/{row.Total} correct on this team)").ToArray();
            return matches.Length == 0
                ? "No local result matches this model revision and team. In Install, try Find teams for my models, then benchmark a reviewer and a tool user. Set a recovery curator in runtime settings."
                : "Local NUTS results to compare before changing roles: " + string.Join(", ", matches) +
                    ". Test the actual delivery tool and host before changing assignments.";
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ChatDeliveryService.GuidanceAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal async Task<string> CheckEditorAsync(string peer, Guid conversation, CancellationToken token)
    {
        try
        {
            const string list = "publisher.sessions.list";
            if (!Publishers().Contains(peer) || peers.GetPeer(peer)?.Capabilities.Any(c => c.Key == list &&
                c.IsEnabled && c.IsOnline && c.IsExposedToPeer && c.AllowPeerInvocation && c.IsReadOnly) != true)
                return "This peer has no available read-only session list. Verify the open publication in PublisherStudio before continuing.";
            await using var scope = scopes.CreateAsyncScope();
            var result = await scope.ServiceProvider.GetRequiredService<IDxAiFunctionRegistry>().InvokeAsync(Broker,
                new DxAiFunctionInvocationRequest
                {
                    OperationId = Guid.NewGuid(), ConversationId = conversation, RequestedBy = "Check PublisherStudio editor availability",
                    Parameters = JsonSerializer.SerializeToElement(new { peerId = peer, capabilityKey = list, payload = new { },
                        workOrderKey = $"editor-check:{Guid.NewGuid():N}" })
                }, token).ConfigureAwait(false);
            return result.Status == "HumanApprovalPending" ? "Review the read-only editor check in Approvals & team." :
                result.Succeeded ? "Checking editor availability. Refresh delivery after the peer responds." :
                $"Editor check unavailable ({result.Status}). Verify the target in PublisherStudio.";
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ChatDeliveryService.CheckEditorAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private sealed record SessionList(ChatEditorTarget[]? Sessions);
    private sealed record Placement(Guid PublicationId, Guid PageId, Guid ObjectId, int Page);
    private sealed record Step(string? Id, string? Side, string? Method, string[]? Kinds);

    private ChatEditorTarget[]? ReadTargets(OneWireWorkItem item)
    {
        try
        {
            if (item.Status != OneWireWorkStatus.Completed || string.IsNullOrEmpty(item.ResultJson)) return null;
            try
            {
                using var json = JsonDocument.Parse(item.ResultJson);
                var value = json.RootElement;
                var sessions = value.ValueKind == JsonValueKind.Array
                    ? value.Deserialize<ChatEditorTarget[]>(JsonSerializerOptions.Web)
                    : value.Deserialize<SessionList>(JsonSerializerOptions.Web)?.Sessions;
                if (sessions == null || sessions.Any(s => s == null || s.Id == Guid.Empty || s.PublicationId == Guid.Empty ||
                    s.CurrentPage < 1 || s.CurrentPageId == Guid.Empty) || sessions.DistinctBy(s => s.Id).Count() != sessions.Length) return null;
                return sessions;
            }
            catch (JsonException) { return null; }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ChatDeliveryService.ReadTargets failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private OneWireWorkItem? LatestCheck(string peer, Guid conversation)
    {
        try
        {
            return work.GetConversation(conversation)
        .Where(i => i.Request.TargetPeerId == peer && i.CapabilityKey == "publisher.sessions.list" &&
            i.Request.WorkOrderKey?.StartsWith("editor-check:", StringComparison.Ordinal) == true)
        .OrderByDescending(i => i.CreatedUtc).FirstOrDefault();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ChatDeliveryService.LatestCheck failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal ChatEditorTarget[]? Targets(string peer, Guid conversation)
    {
        try
        {
            return LatestCheck(peer, conversation) is { } item ? ReadTargets(item) ?? [] : null;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ChatDeliveryService.Targets failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal string? CheckStatus(string peer, Guid conversation)
    {
        try
        {
            return LatestCheck(peer, conversation) is { } check ? EditorStatus(check) : null;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ChatDeliveryService.CheckStatus failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal string EditorStatus(OneWireWorkItem item)
    {
        try
        {
            if (item.Status != OneWireWorkStatus.Completed) return $"Publication check · {item.Status}";
            return ReadTargets(item)?.Length switch
            {
                null => "Invalid session receipt. Check the publication again.",
                0 => "Open the main publication in PublisherStudio, then check again.",
                1 => "One publication available. Check the page before approval.",
                _ => "Multiple publications available. Select the destination page."
            };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ChatDeliveryService.EditorStatus failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    // Capability metadata informs presentation only. It never authorizes or invokes a method.
    internal string RenderSide(string peer, string kind)
    {
        try
        {
            var schema = peers.GetPeer(peer)?.Capabilities.FirstOrDefault(c => c.Key == Capability)?.ParameterSchemaJson;
            if (!string.IsNullOrEmpty(schema))
            {
                try
                {
                    using var json = JsonDocument.Parse(schema);
                    if (json.RootElement.ValueKind == JsonValueKind.Object && json.RootElement.TryGetProperty("x-1wire-workflow", out var workflow) &&
                        workflow.Deserialize<Step[]>(JsonSerializerOptions.Web)?.FirstOrDefault(step => step?.Id == "render" &&
                            step.Method == Capability && step.Kinds?.Contains(kind) == true) is { Side: "client" or "server" } render)
                        return render.Side == "server" ? "Server render" : "Client render · Story control";
                }
                catch (JsonException) { return "Renderer unknown · check the receiver"; }
            }
            return "Renderer unspecified · keep the publication tab visible";
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ChatDeliveryService.RenderSide failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal IEnumerable<(string Label, bool Verified)> Checklist(OneWireWorkItem item)
    {
        try
        {
            var peer = item.Request.TargetPeerId;
            var ready = item.Status == OneWireWorkStatus.Completed && item.DocumentBytes is { Length: > 0 } &&
                (item.DocumentKind != "pdf" || item.SupportsPdfPreview);
            var placed = VerifyPlacement(item);
            yield return ("LocalGPT · Dispatch approved order", true);
            yield return ("PublisherStudio · Accept and render · " + RenderSide(peer, item.ApprovedDocumentKind ?? ""), ready);
            yield return ("Main publication · " + (placed == "" ? "Await object receipt" : placed), placed == "Placement confirmed in the main publication");
            yield return ("LocalGPT · Verify returned download", ready);
        }
        finally
        {
            diagnosticLogger.LogTrace("ChatDeliveryService.Checklist enumeration ended.");
        }
    }

    internal string VerifyPlacement(OneWireWorkItem item)
    {
        try
        {
            if (item.DocumentConversationId is not Guid conversation || string.IsNullOrWhiteSpace(item.ResultJson)) return "";
            try
            {
                var placement = JsonSerializer.Deserialize<Placement>(item.ResultJson, JsonSerializerOptions.Web);
                if (placement == null || placement.ObjectId == Guid.Empty || placement.PublicationId == Guid.Empty ||
                    placement.PageId == Guid.Empty) return "Placement receipt unavailable";
                var check = LatestCheck(item.Request.TargetPeerId, conversation);
                if (check == null || check.CreatedUtc < item.UpdatedUtc) return "Check the publication to confirm placement";
                var list = ReadTargets(check);
                if (list == null) return EditorStatus(check);
                return list.Any(t => t.PublicationId == placement.PublicationId &&
                    t.Objects?.Any(obj => obj != null && obj.Id == placement.ObjectId && (obj.PageId == placement.PageId ||
                        obj.PageId == Guid.Empty && obj.Page == placement.Page)) == true)
                    ? "Placement confirmed in the main publication" : "Object not confirmed. Reopen the original publication and check again.";
            }
            catch (JsonException) { return "Invalid placement receipt"; }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ChatDeliveryService.VerifyPlacement failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal string FileName(string link)
    {
        try
        {
            return Uri.UnescapeDataString(Path.GetFileName(link));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ChatDeliveryService.FileName failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
    internal string MediaLinks(IEnumerable<string> links)
    {
        try
        {
            return string.Join("\n", links);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ChatDeliveryService.MediaLinks failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal bool IsCouncilDownload(string? url, string? path = null)
    {
        try
        {
            const string prefix = "/__artifacts/council/";
            if (url?.StartsWith(prefix, StringComparison.Ordinal) != true) return false;
            var name = Uri.UnescapeDataString(url[prefix.Length..]);
            return council.IsDownloadAvailable(name) && url == prefix + Uri.EscapeDataString(name) &&
                (path == null || string.Equals(Path.Combine(council.ArtifactRoot, name), path, StringComparison.Ordinal));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ChatDeliveryService.IsCouncilDownload failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Read a freshly produced artifact from one of the two owned stores for encrypted delivery.</summary>
    /// <param name="file">File recorded by the scheduler, never a link submitted by a browser.</param>
    /// <param name="startedUtc">Reject older artifacts, even if a model mentions their names.</param>
    /// <param name="token">Cancels the bounded read.</param>
    /// <returns>Bytes within the browser transfer limit or null for unavailable artifacts.</returns>
    internal async Task<byte[]?> ReadCompanionOutputAsync(ScheduledFile file, DateTime startedUtc, CancellationToken token)
    {
        try
        {
            if (file.Digest != null) return null;
            var path = IsCouncilDownload(file.Url)
                ? Path.Combine(council.ArtifactRoot, Uri.UnescapeDataString(Path.GetFileName(file.Url)))
                : media.GetChatPreviews(file.Url).SingleOrDefault(item => item.DownloadUrl == file.Url)?.FullPath;
            if (path == null) return null;
            var info = new FileInfo(path);
            if (!info.Exists || info.LinkTarget != null || info.Directory?.LinkTarget != null ||
                info.Attributes.HasFlag(FileAttributes.ReparsePoint) || info.CreationTimeUtc < startedUtc ||
                info.Length is <= 0 or > 16 * 1024 * 1024) return null;
            await using var stream = new FileStream(info.FullName, FileMode.Open, FileAccess.Read, FileShare.Read,
                65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
            if (stream.Length != info.Length) return null;
            var bytes = new byte[(int)info.Length];
            await stream.ReadExactlyAsync(bytes, token);
            return stream.Length == bytes.Length ? bytes : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            diagnosticLogger.LogWarning("Companion result unavailable ({Type}).", ex.GetType().Name);
            return null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            diagnosticLogger.LogError("Companion result read failed ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    internal bool IsAvailable(string url)
    {
        try
        {
            return IsCouncilDownload(url) ||
        media.GetChatPreviews(url).Any(item => item.DownloadUrl == url && item.Length > 0);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ChatDeliveryService.IsAvailable failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal bool Matches(string kind, string link)
    {
        try
        {
            return kind switch
    {
        "image" => Path.GetExtension(link).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".webp" or ".avif" or ".gif",
        "audio" => Path.GetExtension(link).ToLowerInvariant() is ".mp3" or ".wav" or ".ogg" or ".flac" or ".m4a",
        "video" => Path.GetExtension(link).ToLowerInvariant() is ".mp4" or ".webm" or ".mov",
        "gallery" => link.EndsWith("/gallery.pubstudio.json", StringComparison.Ordinal),
        "text" => link.EndsWith(".docx", StringComparison.OrdinalIgnoreCase),
        "spreadsheet" => link.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase),
        _ => link.EndsWith("." + kind, StringComparison.OrdinalIgnoreCase)
    };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ChatDeliveryService.Matches failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal (string Title, string Body) Draft(string answer)
    {
        try
        {
            var lines = answer.ReplaceLineEndings("\n").Split('\n');
            var heading = Array.FindIndex(lines, line => line.StartsWith("#", StringComparison.Ordinal) && line.Contains(' '));
            var title = heading < 0 ? "Council result" : lines[heading].TrimStart('#', ' ', '*').TrimEnd('*');
            var divider = title.IndexOf(": ", StringComparison.Ordinal);
            if (divider >= 0) title = title[(divider + 2)..];
            var body = heading < 0 ? answer : string.Join("\n", lines.Skip(heading + 1)
                .TakeWhile(line => line.Trim() is not ("---" or "***" or "___"))).Trim();
            return (title.Trim(), string.IsNullOrWhiteSpace(body) ? answer.Trim() : body);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ChatDeliveryService.Draft failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal async Task<(bool Submitted, string Note)> RequestReviewedAsync(Guid? goalId, Guid conversation, string peerId, string kind,
        string title, string body, CancellationToken token, Guid? selected = null, bool markdown = false)
    {
        try
        {
            var targets = Targets(peerId, conversation);
            var chosen = targets?.SingleOrDefault(t => t.Id == selected);
            if ((targets != null || selected.HasValue) && chosen == null)
                return (false, "Check open publications again and select the intended page.");
            var file = new ChatOutputRequirement { OperationId = Guid.NewGuid(), PeerId = peerId, Kind = kind };
            if (goalId is Guid id)
            {
                using var lease = await ledger.AcquireAsync(id, token).ConfigureAwait(false);
                var goal = await ledger.LoadAsync(id, token).ConfigureAwait(false);
                if (goal != null && goal.DeliveryConversationId == conversation &&
                    goal.ChatOutputs.FirstOrDefault(item => item.Kind == kind) is { } target)
                {
                    if (goal.State == GoalExecutionState.Running || target.RunId != Guid.Empty || target.OperationId != Guid.Empty || target.DownloadUrl.Length > 0)
                        return (true, "An order or result already exists. Review the current delivery before requesting another.");
                    target.OperationId = file.OperationId;
                    target.PeerId = peerId;
                    target.RunId = file.RunId = goal.Receipts.LastOrDefault()?.CouncilRunId ?? Guid.Empty;
                    target.Status = "Check LocalGPT and PublisherStudio approvals.";
                    goal.AwaitingChatFiles = goal.State == GoalExecutionState.NeedsVerification &&
                        goal.RequiredFunctions.Count == 0 && goal.RequiredCapabilities.Count == 0 &&
                        goal.KeyaccountReviews.LastOrDefault()?.Reason.StartsWith("Delivery incomplete.", StringComparison.Ordinal) == true;
                    await ledger.SaveAsync(goal, token).ConfigureAwait(false);
                }
            }
            return (true, await ProposeAsync(file, conversation, title, body, token, chosen, markdown).ConfigureAwait(false));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ChatDeliveryService.RequestReviewedAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Propose a single reviewed document through the normal deferred approval broker.</summary>
    /// <param name="file">Goal output with an allocated operation and peer.</param>
    /// <param name="conversation">Owning chat or mobile occurrence.</param>
    /// <param name="title">Proposed document title.</param>
    /// <param name="content">Reviewed text when no typed worksheet is supplied.</param>
    /// <param name="token">Cancels the proposal.</param>
    /// <param name="chosen">Optional approved editor and page.</param>
    /// <param name="markdown">Use Story formatting for approved Word text.</param>
    /// <param name="workbook">Validated worksheet cells instead of a text or CSV payload.</param>
    /// <returns>Approval or validation status. File completion requires a later verified receipt.</returns>
    internal async Task<string> ProposeAsync(ChatOutputRequirement file, Guid conversation, string title,
        string content, CancellationToken token, ChatEditorTarget? chosen = null, bool markdown = false,
        JsonElement? workbook = null)
    {
        try
        {
            if (!Documents.Contains(file.Kind) || conversation == Guid.Empty || file.OperationId == Guid.Empty ||
                string.IsNullOrWhiteSpace(title) || (workbook.HasValue ? file.Kind != "spreadsheet" : string.IsNullOrWhiteSpace(content)) ||
                !Publishers().Contains(file.PeerId))
                return "Choose an available PublisherStudio and review the document title and content.";
            await using var scope = scopes.CreateAsyncScope();
            var services = scope.ServiceProvider;
            var payload = new Dictionary<string, object>
            {
                ["kind"] = file.Kind, ["title"] = title, ["presentation"] = "visible"
            };
            if (workbook.HasValue) payload["workbook"] = workbook.Value;
            else payload["content"] = content;
            if (markdown && file.Kind == "text") payload["contentFormat"] = "markdown";
            if (chosen != null)
            {
                payload["sessionId"] = chosen.Id;
                payload["page"] = chosen.CurrentPage;
                if (chosen.CurrentPageId.HasValue)
                {
                    payload["publicationId"] = chosen.PublicationId;
                    payload["targetPageId"] = chosen.CurrentPageId.Value;
                }
            }
            using var context = file.RunId == Guid.Empty ? null :
                services.GetRequiredService<IAmbientLocalGptContext>().PushCouncil(file.RunId, 0, "Delivery steward");
            var result = await services.GetRequiredService<IDxAiFunctionRegistry>().InvokeAsync(Broker,
                new DxAiFunctionInvocationRequest
                {
                    OperationId = file.OperationId, ConversationId = conversation, RequestedBy = "Chat document delivery",
                    Parameters = JsonSerializer.SerializeToElement(new
                    {
                        peerId = file.PeerId, capabilityKey = Capability, workOrderKey = $"chat-file:{file.OperationId:N}",
                        payload
                    })
                }, token).ConfigureAwait(false);
            return result.Status == "HumanApprovalPending" ? "Review the document in Approvals & team, then in PublisherStudio."
                : result.Succeeded ? "Waiting for PublisherStudio to return the file."
                : $"PublisherStudio request stopped ({result.Status}). Check the approval inbox before trying again.";
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ChatDeliveryService.ProposeAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal async Task<bool> RecoverAsync(Guid chat, Guid orderId, CancellationToken token)
    {
        try
        {
            if (work.GetConversation(chat).FirstOrDefault(i => i.Id == orderId) is not { } item ||
                !Publishers().Contains(item.Request.TargetPeerId)) return false;
            return await deliveries.RecoverAsync(connections, item, token).ConfigureAwait(false);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ChatDeliveryService.RecoverAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal string Progress(OneWireWorkItem item)
    {
        try
        {
            return item.Status switch
    {
        OneWireWorkStatus.Declined => "Declined. Review the decision before starting a new order.",
        OneWireWorkStatus.Cancelled => "Cancelled. No automatic retry.",
        OneWireWorkStatus.Failed when item.Error.Contains("No clear space", StringComparison.OrdinalIgnoreCase) =>
            "PublisherStudio had no clear space. Check the page size, shared objects and any fixed page selection before retrying.",
        OneWireWorkStatus.Failed when item.Error.Contains("editor", StringComparison.OrdinalIgnoreCase) =>
            "Open the target publication in PublisherStudio and keep its editor tab active. Check for an existing document before requesting a new copy.",
        OneWireWorkStatus.Failed => "PublisherStudio could not confirm delivery. Check the original page and use Recover existing file before considering a new order.",
        OneWireWorkStatus.Running when item.DocumentTransferId != null => "Receiving and verifying the returned file.",
        OneWireWorkStatus.Completed when item.DocumentBytes == null && item.DocumentTransferId == null =>
            "PublisherStudio returned no usable file. Check the existing publication before requesting another.",
        OneWireWorkStatus.Completed when item.DocumentBytes != null => "File returned",
        _ => "Waiting for PublisherStudio approval or file transfer. Keep the editor tab open."
    };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ChatDeliveryService.Progress failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal OneWireWorkItem? Order(ChatOutputRequirement file, Guid conversation)
    {
        try
        {
            if (file.OperationId == Guid.Empty && file.Dispatch == null) return null;
            return work.GetConversation(conversation).FirstOrDefault(item => item.DocumentConversationId == conversation &&
                item.Request.TargetPeerId == file.PeerId && item.CapabilityKey == Capability &&
                (file.Dispatch is { } dispatch ? item.Id == dispatch.WorkItemId && item.CorrelationId == dispatch.CorrelationId :
                    item.Request.WorkOrderKey == $"chat-file:{file.OperationId:N}" ||
                    (file.Kind == "spreadsheet" && item.ApprovedWorkbookParametersSha256 != null &&
                     item.Request.MessageId == file.OperationId && item.CorrelationId == file.OperationId &&
                     item.Request.WorkOrderKey == $"workbook:{file.OperationId:N}")));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ChatDeliveryService.Order failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal OneWireWorkItem? Returned(ChatOutputRequirement file, Guid conversation)
    {
        try
        {
            var item = Order(file, conversation);
            return item is { Status: OneWireWorkStatus.Completed, DocumentBytes.Length: > 0 } &&
                item.DocumentKind == file.Kind && (file.Kind != "pdf" || item.SupportsPdfPreview) ? item : null;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ChatDeliveryService.Returned failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
