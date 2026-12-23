using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DevExpress.AIIntegration.Blazor.Chat;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using Microsoft.Extensions.AI;
using Session = LocalGPT.Services.CompanionSessions.Session;

namespace LocalGPT.Services;

/// <summary>Contains only a safe, fixed message for the remote browser.</summary>
internal sealed class CompanionInputException(string message) : Exception(message);

/// <summary>Runs a browser request against the owner's normal model, workspace, approval and calendar services.</summary>
/// <param name="providers">Configured runtime and installed model inventory.</param>
/// <param name="teams">Enabled team definitions.</param>
/// <param name="memory">Normal saved conversation store.</param>
/// <param name="uploads">Managed file quarantine.</param>
/// <param name="media">Installed local speech models.</param>
/// <param name="limits">Owner-configured upload limits.</param>
/// <param name="approvals">Existing human approval inbox.</param>
/// <param name="calendar">Host-owned calendar and its missed-run semantics.</param>
/// <param name="logger">Diagnostics without user content.</param>
public sealed class MobileCompanionService(IProviderModelRuntimeService providers, ICouncilTeamConfigurationService teams,
    IChatMemoryService memory, IChatUploadWorkspaceService uploads, ILocalAiRuntimeService media, LocalGptCatalogService limits,
    IHumanCollaborationService approvals, ICouncilActivityScheduler calendar, ILogger<MobileCompanionService> logger)
{
    internal async Task<object> CatalogAsync(Session session, CancellationToken token)
    {
        try
        {
            var models = await ModelsAsync(token);
            var grant = session.Device.Grant;
            return new
            {
                calendar = grant.Calendar, expires = session.Device.Expires,
                models = models.Select(pair => new { id = pair.Key, name = pair.Value.ModelName,
                    vision = pair.Value.Capabilities.Contains("vision", StringComparer.OrdinalIgnoreCase) }).ToArray(),
                teams = grant.Calendar ? (await teams.GetTeamsAsync(false, token)).Select(t => new { id = t.Key, name = t.DisplayName }).ToArray() : [],
                maxBytes = grant.Media ? Math.Min(Math.Min(limits.MaxSingleFileBytes, limits.MaxTotalFileBytes), 16L * 1024 * 1024) : 0,
                speech = grant.Media && media.GetInstalledModels().Any(m => m.Capabilities.Contains(LocalAiCapability.SpeechRecognition))
            };
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError("Companion catalog unavailable ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    private async Task<Dictionary<string, MultiModelCouncilModelCandidate>> ModelsAsync(CancellationToken token)
    {
        try
        {
            // Do not export endpoints, credentials or cloud providers. Bind the picker to the installed revision.
            return (await providers.GetCandidatesAsync(token)).Where(m => m.IsLocal && m.IsInstalled)
                .OrderBy(m => m.ModelName, StringComparer.Ordinal).ThenBy(m => m.SelectionKey, StringComparer.Ordinal)
                .DistinctBy(m => m.SelectionKey).ToDictionary(m => Convert.ToHexString(SHA256.HashData(
                    Encoding.UTF8.GetBytes(m.SelectionKey + "\n" + m.RevisionDigest))));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError("Companion model lookup failed ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    internal async Task<object> ChatAsync(Session session, CompanionRequest request, CompanionMedia? file, CancellationToken token)
    {
        try
        {
            if (request.Models.Length != 1 || !(await ModelsAsync(token)).TryGetValue(request.Models[0], out var selected))
                throw new CompanionInputException("Refresh and select one installed model.");
            ChatMemoryConversationSnapshot? history = null;
            if (request.Conversation is Guid old)
            {
                if (!session.Conversations.Contains(old)) throw new CompanionInputException("Start a new chat on this device.");
                history = await memory.LoadConversationAsync(old, token);
                if (history == null || history.ProviderName != selected.SelectionKey)
                    throw new CompanionInputException("The saved conversation changed. Start a new chat.");
            }
            var id = history?.Id ?? Guid.NewGuid();
            var prompt = request.Prompt.Trim();
            var messages = history?.Messages.ToList() ?? [];
            var message = new ChatMessage(ChatRole.User, prompt);
            string? receipt = null;
            session.Started.Add(request.Id);
            if (file != null)
            {
                if (!session.Device.Grant.Media) throw new CompanionInputException("Reconnect with media permission.");
                var attachment = await AttachAsync(id, file, request.Transcribe, token);
                receipt = attachment.Receipt;
                if (attachment.Picture != null && selected.Capabilities.Contains("vision", StringComparer.OrdinalIgnoreCase))
                {
                    message.Contents.Add(attachment.Picture);
                    message.AdditionalProperties = new() { ["CompanionVision"] = true };
                    receipt += " · Image sent to vision model.";
                }
                else if (attachment.Text.Length == 0) receipt += " · Saved only. The model received text only.";
                if (attachment.Text.Length > 0) message.Contents.Add(new TextContent("\nVoice transcript: " + attachment.Text));
            }
            var pipeline = messages.Where(m => m.Role is ChatMessageRole.User or ChatMessageRole.Assistant)
                .Select(m => new ChatMessage(m.Role == ChatMessageRole.User ? ChatRole.User : ChatRole.Assistant, m.Text)).ToList();
            pipeline.Add(message);
            using var client = providers.CreateChatClient(selected.ToReference(), "5m", 4096, TimeSpan.FromMinutes(3),
                null, enableAutomaticTools: false, throwOnFailure: true, automaticFunctionAllowList: []);
            var answer = await client.GetResponseAsync(pipeline, new ChatOptions { MaxOutputTokens = 1024 }, token);
            if (string.IsNullOrWhiteSpace(answer.Text))
                throw new CompanionInputException("No text returned. Check the original workspace before trying again.");
            messages.Add(new BlazorChatMessage(ChatRole.User, message.Text + (receipt == null ? "" : "\n" + receipt), []));
            messages.Add(new BlazorChatMessage(ChatRole.Assistant, answer.Text, []));
            var saved = history == null ? await memory.SaveConversationAsync(selected.SelectionKey, messages, id, token)
                : await memory.SaveContinuationAsync(selected.SelectionKey, messages, history, token);
            if (saved.HasValue) session.Conversations.Add(saved.Value);
            return new { answer = answer.Text, conversation = saved, receipt };
        }
        catch (CompanionInputException) { logger.LogWarning("Companion chat input rejected."); throw; }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError("Companion chat failed ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    private async Task<(string Receipt, DataContent? Picture, string Text)> AttachAsync(Guid conversation,
        CompanionMedia file, bool transcribe, CancellationToken token)
    {
        try
        {
            if (file.Bytes.Length < 16 || file.Bytes.Length > Math.Min(Math.Min(limits.MaxSingleFileBytes, limits.MaxTotalFileBytes), 16L * 1024 * 1024))
                throw new CompanionInputException("The file is empty or above this host's mobile upload limit.");
            var bytes = file.Bytes;
            var (ext, type) = file.ContentType.ToLowerInvariant() switch
            {
                "image/jpeg" when bytes.AsSpan().StartsWith(new byte[] { 255, 216, 255 }) => ("jpg", "image/jpeg"),
                "image/png" when bytes.AsSpan().StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }) => ("png", "image/png"),
                "audio/wav" or "audio/x-wav" when bytes.AsSpan().StartsWith("RIFF"u8) && bytes.AsSpan(8,4).SequenceEqual("WAVE"u8) => ("wav", "audio/wav"),
                "video/mp4" or "video/quicktime" when bytes.AsSpan(4,4).SequenceEqual("ftyp"u8) => file.ContentType == "video/quicktime" ? ("mov", "video/quicktime") : ("mp4", "video/mp4"),
                "video/webm" when bytes.AsSpan().StartsWith(new byte[] { 26, 69, 223, 163 }) => ("webm", "video/webm"),
                _ => throw new CompanionInputException("Choose a JPEG, PNG, WAV, MP4, MOV or WebM with matching file content.")
            };
            var speech = transcribe && ext == "wav" ? media.GetInstalledModels().FirstOrDefault(m =>
                m.Capabilities.Contains(LocalAiCapability.SpeechRecognition)) : null;
            if (transcribe && speech == null) throw new CompanionInputException("Check the installed speech model and select a WAV.");
            var name = "companion." + ext;
            var workspace = await uploads.CreateWorkspaceAsync("", [new(name, type, bytes.Length, bytes)], token, conversation);
            var stored = workspace.Files.FirstOrDefault(f => Path.GetFileName(f.RelativePath) == name);
            if (stored == null) throw new CompanionInputException("The host did not confirm this file. Check the workspace.");
            var transcript = "";
            if (speech != null)
            {
                var job = await media.TranscribeWorkspaceAudioAsync(new LocalAiSpeechRecognitionRequest
                {
                    ModelInstallationId = speech.InstallationId, WorkspaceName = workspace.WorkspaceName, RelativePath = stored.RelativePath
                }, token);
                if (!job.Succeeded || string.IsNullOrWhiteSpace(job.Text))
                    throw new CompanionInputException("WAV saved, but transcription failed. Review it in LocalGPT.");
                transcript = job.Text;
            }
            return ($"Saved {name} · {bytes.Length:N0} bytes · {workspace.WorkspaceName}",
                type.StartsWith("image/", StringComparison.Ordinal) ? new DataContent(bytes, type) : null, transcript);
        }
        catch (CompanionInputException) { logger.LogWarning("Companion media needs review."); throw; }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError("Companion upload failed ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    internal async Task<object> ScheduleAsync(Session session, CompanionRequest request, CancellationToken token)
    {
        try
        {
            var grant = session.Device.Grant;
            if (request.RequiredResponse is null || request.RequiredResponse.Length > 600 || request.RequiredResponse.Any(char.IsControl))
                throw new CompanionInputException("Use one line of up to 600 characters for required answer text.");
            if (!grant.Calendar || request.Start is not { } start || start <= DateTimeOffset.UtcNow ||
                string.IsNullOrWhiteSpace(request.Title) || request.Title.Length > 160 || request.Title.Any(char.IsControl) ||
                !Enum.TryParse<ActivityRepeat>(request.Repeat, out var repeat) || !Enum.IsDefined(repeat) || repeat.ToString() != request.Repeat ||
                request.Team == null || request.Team.Length > 160 || request.Prompt.Length > 600)
                throw new CompanionInputException("Check the title, future start, repeat and instructions (600 characters).");
            var models = await ModelsAsync(token);
            if (request.Models.Any(key => !models.ContainsKey(key)) || (request.Team == "" && request.Models.Length != 1))
                throw new CompanionInputException("Refresh and select installed models for this meeting.");
            var council = request.Team != "";
            if (council && !(await teams.GetTeamsAsync(false, token)).Any(team => team.Key == request.Team))
                throw new CompanionInputException("Select an enabled Council team.");
            var plan = new CouncilActivityPlan
            {
                Title = request.Title, Prompt = request.Prompt, Start = start.UtcDateTime, Zone = TimeZoneInfo.Utc.Id, Repeat = repeat,
                Kind = council ? ScheduledActivityKind.Council : ScheduledActivityKind.SoloChat, TeamKey = request.Team,
                RequiredResponse = request.RequiredResponse.Trim(), DisableAutomaticTools = !council,
                Models = request.Models.Select(key => new ScheduledModel(models[key].SelectionKey, models[key].ModelName, models[key].RevisionDigest)).ToList()
            };
            var fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { session.Device.Id, request, plan })));
            var check = plan.RequiredResponse.Length == 0 ? "" : "\nRequired answer text: " + plan.RequiredResponse;
            var decision = await approvals.AuthorizeOrEnqueueAsync(new HumanApprovalRequestSpec(
                "companion:" + fingerprint, "companion.schedule", "Schedule " + plan.Title,
                $"{grant.Device} · {start:u} · {repeat} UTC · {(council ? request.Team : "Solo (tools off)")} · {string.Join(", ", plan.Models.Select(m => m.Name))}{check}\n{plan.Prompt}",
                "High", "LocalGPT Companion", grant.Device, "Calendar owner", ParameterFingerprint: fingerprint),
                directHumanConfirmation: false, cancellationToken: token);
            if (decision.IsDeclined) throw new CompanionInputException("Your host declined this meeting.");
            if (!decision.IsAuthorized || decision.RequestId == null) return new { pending = true, decision.RequestId };
            if (start <= DateTimeOffset.UtcNow) throw new CompanionInputException("Start time passed. Review a new time.");
            session.Started.Add(request.Id);
            var id = await calendar.ScheduleAsync(plan, null, null, token);
            session.Meetings.Add(id);
            return new { scheduled = id };
        }
        catch (CompanionInputException) { logger.LogWarning("Companion calendar request rejected."); throw; }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError("Companion calendar request failed ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    internal async Task<object> ActivitiesAsync(Session session, CancellationToken token)
    {
        try
        {
            if (!session.Device.Grant.Calendar) throw new CompanionInputException("Calendar access was not approved.");
            var entries = await calendar.ListAsync(false, token);
            var series = entries.Where(entry => session.Meetings.Contains(entry.Item.Id)).Select(entry => entry.Item.SeriesId).ToHashSet();
            return new { activities = entries.Where(entry => series.Contains(entry.Item.SeriesId)).Select(entry => new
            {
                entry.Item.Id, entry.Item.Title, entry.Item.DueUtc, phase = entry.PhaseLabel, summary = entry.Result?.Summary,
                warning = entry.Result?.Warning
            }).ToArray() };
        }
        catch (CompanionInputException) { logger.LogWarning("Companion calendar access denied."); throw; }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError("Companion activity list unavailable ({Type}).", ex.GetType().Name);
            throw;
        }
    }
}
