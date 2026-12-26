using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace LocalGPT.PublicSite.Client;

/// <summary>Device-scoped conversations, editable drafts and owner-approved calendar proposals.</summary>
public partial class App
{
    private readonly CancellationTokenSource lifetime = new();
    private readonly List<HostState> hosts = [];
    private readonly string[] repeats = ["Once", "Hourly", "Daily", "Weekdays", "Weekly", "Monthly"];
    private HostState? active;
    private DotNetObjectReference<App>? self;
    private ElementReference surface, fileInput, preview;
    private string name = "", address = "", invitation = "", notice = "", draft = "", match = "";
    private string browserAccess = "";
    private bool connecting, planning, previewDirty, showReply;
    private bool locked => connecting || active?.Recording == true;

    /// <inheritdoc />
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        try
        {
            if (firstRender)
            {
                self = DotNetObjectReference.Create(this);
                var state = await Devices.CallAsync<Startup>("init", self);
                hosts.AddRange(state.Hosts.Select(host => new HostState(host)));
                active = hosts.FirstOrDefault(host => host.Host.Address == state.Address);
                name = active?.Host.Name ?? "";
                address = state.Address;
                invitation = state.Invitation;
                if (invitation.Length != 0) notice = "Check that the QR address belongs to your computer before connecting.";
                StateHasChanged();
            }
            if (showReply && !planning && active?.Catalog != null)
            {
                showReply = false;
                await Devices.CallAsync<object?>("showReply", surface);
            }
            if (previewDirty && !planning && active?.Catalog?.MaxBytes > 0)
            {
                previewDirty = false;
                await Devices.CallAsync<object?>("preview", active.Host.Address, preview);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Logger.LogWarning("Companion setup unavailable ({Type}).", ex.GetType().Name);
            notice = "Check browser support and reload the workspace.";
            if (firstRender) StateHasChanged();
        }
    }

    private void Select(HostState? host)
    {
        try
        {
            if (locked) return;
            active = host;
            address = host?.Host.Address ?? "";
            name = host?.Host.Name ?? "";
            invitation = notice = browserAccess = "";
            planning = false;
            showReply = host?.Messages.Count > 0;
            previewDirty = true;
        }
        catch (Exception ex) { Logger.LogError("Host selection failed ({Type}).", ex.GetType().Name); throw; }
    }

    private void Add()
    {
        try { Select(null); }
        catch (Exception ex) { Logger.LogError("Host form failed ({Type}).", ex.GetType().Name); throw; }
    }

    private async Task<bool> RememberAsync()
    {
        try
        {
            var origin = await Devices.CallAsync<string>("normalize", address);
            if (origin.Length == 0) { notice = "Use an HTTPS host address without a path. HTTP works on loopback only."; return false; }
            var host = hosts.FirstOrDefault(item => item.Host.Address == origin);
            if (host?.Catalog != null) { notice = "This host is already linked. Choose it on the left."; return false; }
            if (host == null)
            {
                host = new(new(string.IsNullOrWhiteSpace(name) ? new Uri(origin).Host : name.Trim(), origin));
                hosts.Add(host);
            }
            active = host;
            address = origin;
            name = host.Host.Name;
            notice = await Devices.CallAsync<bool>("save", (object)hosts.Select(h => h.Host).ToArray())
                ? "" : "Storage blocked. Only this tab will remember the address.";
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Logger.LogWarning("Could not save host ({Type}).", ex.GetType().Name);
            notice = "Check the computer address."; return false;
        }
    }

    private async Task SaveAsync()
    {
        try { await RememberAsync(); }
        catch (Exception ex) when (ex is not OperationCanceledException) { Logger.LogError("Save failed ({Type}).", ex.GetType().Name); throw; }
    }

    /// <summary>Fill the new-computer form from a dropped or pasted origin without saving or contacting the host.</summary>
    /// <param name="origin">Normalized address without credentials, path or invitation. Empty for an unsafe link.</param>
    [JSInvokable]
    public void OfferAddress(string origin)
    {
        try
        {
            if (locked || active != null) return;
            invitation = browserAccess = "";
            address = origin;
            notice = origin.Length == 0
                ? "Use a single HTTPS LocalGPT link. HTTP is available only on this computer."
                : "Only the computer address was kept. Check it before requesting pairing.";
            StateHasChanged();
        }
        catch (Exception ex) { Logger.LogError("Address review failed ({Type}).", ex.GetType().Name); throw; }
    }

    /// <summary>Show the current tab's fingerprint without claiming the host received a blocked request.</summary>
    /// <param name="host">Selected computer origin.</param>
    /// <param name="reference">First twelve hexadecimal digits of this tab's public-key fingerprint.</param>
    /// <param name="access">Browser permission state, independent of host approval.</param>
    [JSInvokable]
    public void CompareBrowser(string host, string reference, string access)
    {
        try
        {
            if (!connecting || active?.Host.Address != host || (active.Reviewing && match.Length > 0) || reference.Length != 12 || !reference.All(char.IsAsciiHexDigit) ||
                (match.Length > 0 && match != reference)) return;
            match = reference;
            browserAccess = access;
            active.Status = access switch
            {
                "denied" => "Browser access blocked. Open the permission help on this page.",
                "prompt" => "Look below the address bar for Allow / Zulassen. If there is no prompt, check 1-Wire Security.",
                "granted" => "Browser access allowed. Check 1-Wire Security on " + active.Host.Name + ".",
                _ => "Check for a browser permission prompt, then open 1-Wire Security on " + active.Host.Name + "."
            };
            StateHasChanged();
        }
        catch (Exception ex) { Logger.LogWarning("Pairing display failed ({Type}).", ex.GetType().Name); throw; }
    }

    /// <summary>Request host review of the tab's public keys or redeem an existing invitation.</summary>
    /// <param name="useInvitation">True only for the explicit manual invitation action.</param>
    /// <returns>Completion of pairing and the protected catalog request.</returns>
    private async Task PairAsync(bool useInvitation)
    {
        try
        {
            if (connecting) return;
            browserAccess = "";
            connecting = true;
            if (!await RememberAsync() || active == null) return;
            var target = active;
            var secret = useInvitation ? invitation.Trim() : null;
            invitation = "";
            await ExchangeAsync(target, useInvitation ? "pair" : "request", null, secret);
            match = "";
            if (target.Catalog != null) await ExchangeAsync(target, "catalog");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Logger.LogWarning("Pairing failed ({Type}).", ex.GetType().Name); notice = "Recheck the invitation and address.";
        }
        finally { match = ""; connecting = false; }
    }

    private async Task RemoveAsync()
    {
        try
        {
            if (active == null || active.Busy) return;
            await Devices.CallAsync<object?>("forget", active.Host.Address);
            hosts.Remove(active);
            Select(null);
            if (!await Devices.CallAsync<bool>("save", (object)hosts.Select(h => h.Host).ToArray()))
                notice = "Address was removed only for this session. Check browser storage.";
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Logger.LogWarning("Forget failed ({Type}).", ex.GetType().Name); notice = "Check saved hosts.";
        }
    }

    private async Task ExchangeAsync(HostState target, string operation, object? body = null, string? code = null)
    {
        if (target.Busy) return;
        try
        {
            target.Busy = true;
            target.ShowNetworkHelp = false;
            target.Error = null;
            target.Status = operation == "chat" && target.Transcribe
                ? "Transcribing on " + target.Host.Name + " and sending your prompt…"
                : "Waiting for " + target.Host.Name + "…";
            var result = await Devices.CallAsync<DeviceReply>("exchange", target.Host.Address, operation, body, code);
            target.ShowNetworkHelp = result.ShowNetworkHelp;
            if (operation == "request") target.Reviewing = result.Pending;
            if (result.Expired || operation == "leave")
            {
                await Devices.CallAsync<object?>("forget", target.Host.Address);
                var replacement = new HostState(target.Host) { Status = result.Error ?? "Disconnected." };
                hosts[hosts.IndexOf(target)] = replacement;
                if (active == target) active = replacement;
                return;
            }
            if (result.Error != null) { target.Status = target.Error = result.Error; return; }
            switch (operation)
            {
                case "request":
                case "pair":
                case "catalog":
                    var firstCatalog = target.Catalog?.Councils != true && result.Councils;
                    target.Catalog = result;
                    if (!result.Models.Any(m => m.Id == target.Model))
                    {
                        target.Model = "";
                        if (target.Preset.Length == 0) target.Conversation = null;
                    }
                    if (!result.Models.Any(m => m.Id == target.MeetingModel)) target.MeetingModel = "";
                    target.Council.RemoveWhere(id => !result.Models.Any(m => m.Id == id));
                    target.Members.RemoveWhere(id => !result.Models.Any(m => m.Id == id));
                    if (!result.Councils || result.Teams.Length == 0) target.Preset = "";
                    else if (firstCatalog || target.Preset != "" && !result.Teams.Any(t => t.Id == target.TeamForChat))
                    {
                        target.Preset = HostState.Automatic;
                        SelectPreset(target, false);
                    }
                    target.Status = operation == "catalog" ? result.Models.Length + " local models available." : "Connected. Loading models…";
                    break;
                case "chat":
                    if (result.ReviewPrompt != null)
                    {
                        if (target.Catalog?.Councils == true && target.Catalog.Teams.Length > 0)
                        {
                            if (target.Preset.Length == 0)
                            {
                                target.Preset = HostState.Automatic;
                                SelectPreset(target, false);
                                if (target.Model.Length > 0) target.Members.Add(target.Model);
                            }
                            target.Format = result.Proposed ?? "";
                        }
                        if (result.Transcript != null)
                        {
                            target.Messages.Add(new("You · voice transcript", result.Transcript));
                            target.File = null;
                            target.Transcribe = false;
                            if (target == active) previewDirty = true;
                        }
                        target.Prompt = result.ReviewPrompt;
                        target.Status = result.Advice ?? "Review the file request before sending.";
                        target.Messages.Add(new("LocalGPT", target.Status));
                        if (target == active) showReply = true;
                        break;
                    }
                    if (result.Run == null && string.IsNullOrEmpty(result.Answer)) { target.Status = "Missing reply. Check LocalGPT before trying again."; break; }
                    if (result.Transcript != null) target.Messages.Add(new("You · voice transcript", result.Transcript));
                    else if (target.Transcribe) target.Messages.Add(new("You", "Voice note · update LocalGPT to see the transcript here."));
                    if (!string.IsNullOrWhiteSpace(target.Prompt)) target.Messages.Add(new("You", target.Prompt));
                    if (result.Receipt != null) target.Messages.Add(new("Host receipt", result.Receipt));
                    if (result.Run != null)
                    {
                        target.CurrentRun = result.Run;
                        target.AwaitingRun = true;
                        target.Status = "Council accepted. You can check results after switching apps.";
                    }
                    else
                    {
                        target.Messages.Add(new(target.Catalog!.Models.First(m => m.Id == target.Model).Name, result.Answer!));
                        target.Conversation = result.Conversation;
                        target.Status = result.Conversation == null ? "Reply received. Host could not save the chat." : "Saved in LocalGPT.";
                    }
                    if (target == active) showReply = true;
                    target.Prompt = target.Format = "";
                    target.RequireFiles = false;
                    target.File = null;
                    target.Transcribe = false;
                    previewDirty = true;
                    break;
                case "tools":
                    target.Tools = result.Tools;
                    target.Tool = target.ToolResult = target.Filter = "";
                    target.Arguments = "{}";
                    target.Status = result.Tools.Length + " available tools. Review the inputs before sending.";
                    break;
                case "draft":
                    if (result.Draft != null)
                    {
                        target.Arguments = result.Draft;
                        target.Status = "Draft only. Review each input before requesting the tool.";
                    }
                    break;
                case "tool":
                    target.ToolResult = string.Join("\n", result.State, result.Output).Trim();
                    target.Status = result.State ?? "Check the host for the outcome.";
                    break;
                case "file":
                    if (result.Download?.StartsWith("blob:", StringComparison.Ordinal) == true)
                    {
                        target.Download = result.Download;
                        target.DownloadName = result.Name;
                        target.Status = "File verified. Tap Save to keep a copy on this device.";
                    }
                    break;
                case "plan":
                    if (result.Pending) target.Status = "Waiting in Approvals & team on " + target.Host.Name + ".";
                    else if (result.Scheduled.HasValue)
                    {
                        target.Proposal = null;
                        target.Title = target.Instructions = target.RequiredResponse = "";
                        target.Status = "Saved on host. Choose Check results to refresh.";
                    }
                    else target.Status = "No schedule receipt. Check the host.";
                    break;
                case "activities":
                    target.Events = result.Activities;
                    UpdateCouncilReplies(target);
                    var current = target.Events.SingleOrDefault(e => e.Run && e.Id == target.CurrentRun);
                    if (current != null)
                    {
                        target.AwaitingRun = current.Active;
                        target.Status = current.Title + " · " + current.Phase;
                        if (!current.Active && current.Conversation != null) target.Conversation = current.Conversation;
                    }
                    else target.Status = target.Events.Length == 1 ? "1 occurrence." : target.Events.Length + " occurrences.";
                    break;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Logger.LogWarning("Browser exchange failed ({Type}).", ex.GetType().Name);
            target.Status = target.Error = "No confirmed reply. Check the host before repeating a request.";
        }
        finally { target.Busy = false; }
    }

    /// <summary>Refresh the existing reply when a file arrives after Council completion.
    /// Only the current run may add a new reply, so a cleared conversation stays empty.</summary>
    /// <param name="target">The paired host whose activity list just refreshed.</param>
    private void UpdateCouncilReplies(HostState target)
    {
        try
        {
            foreach (var item in target.Events)
            {
                if (!item.Run || item.Active || string.IsNullOrWhiteSpace(item.Summary)) continue;
                var index = target.Messages.FindIndex(line => line.RunId == item.Id);
                if (index < 0 && (item.Id != target.CurrentRun || !target.Displayed.Add(item.Id))) continue;

                var reply = new Line(item.Title, item.Summary, item.Id);
                if (index < 0)
                {
                    target.Messages.Add(reply);
                    if (target == active) showReply = true;
                }
                else if (target.Messages[index] != reply)
                {
                    target.Messages[index] = reply;
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Logger.LogError("Council reply refresh failed ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    private async Task RefreshAsync()
    {
        try { if (active != null) await ExchangeAsync(active, "catalog"); }
        catch (Exception ex) when (ex is not OperationCanceledException) { Logger.LogError("Refresh failed ({Type}).", ex.GetType().Name); throw; }
    }
    private async Task DisconnectAsync()
    {
        try { if (active != null) await ExchangeAsync(active, "leave"); }
        catch (Exception ex) when (ex is not OperationCanceledException) { Logger.LogError("Disconnect failed ({Type}).", ex.GetType().Name); throw; }
    }
    /// <summary>Show the host receipt only for the computer being paired in this tab.</summary>
    /// <param name="host">Selected host origin.</param>
    /// <param name="until">Review deadline in this device’s local time.</param>
    [JSInvokable]
    public void ReviewWaiting(string host, string until)
    {
        try
        {
            if (!connecting || active?.Host.Address != host) return;
            active.Reviewing = true;
            active.Status = "Waiting for review until " + until + ". Switch apps for MFA if needed. Keep this tab and LocalGPT open.";
            StateHasChanged();
        }
        catch (Exception ex) { Logger.LogWarning("Pairing receipt display failed ({Type}).", ex.GetType().Name); throw; }
    }

    /// <summary>Pause a resumable request without withdrawing it or saving credentials to disk.</summary>
    private async Task ReviewLaterAsync()
    {
        try { if (connecting && active?.Reviewing == true) await Devices.CallAsync<object?>("interrupt", active.Host.Address, true); }
        catch (Exception ex) when (ex is not OperationCanceledException) { Logger.LogWarning("Pause failed ({Type}).", ex.GetType().Name); throw; }
    }

    private async Task CancelAsync()
    {
        try { if (active != null) await Devices.CallAsync<object?>("interrupt", active.Host.Address); }
        catch (Exception ex) when (ex is not OperationCanceledException) { Logger.LogWarning("Cancel failed ({Type}).", ex.GetType().Name); }
    }

    /// <summary>Switch views without discarding the conversation, pending attachment or meeting choices.</summary>
    /// <param name="show">True for the calendar, false to restore the chat preview.</param>
    private void ShowCalendar(bool show)
    {
        try
        {
            if (active == null || active.Recording) return;
            planning = show;
            if (show && active.MeetingModel.Length == 0) active.MeetingModel = active.Model;
            if (!show) previewDirty = true;
        }
        catch (Exception ex) { Logger.LogError("View change failed ({Type}).", ex.GetType().Name); throw; }
    }

    private void NewChat()
    {
        try
        {
            if (active == null || active.Busy) return;
            active.Messages.Clear(); active.Conversation = active.CurrentRun = null;
            active.AwaitingRun = false;
            active.Status = "New context. Previous messages stay on the host.";
        }
        catch (Exception ex) { Logger.LogError("New chat failed ({Type}).", ex.GetType().Name); throw; }
    }

    /// <summary>Apply only installed members assigned to the selected host preset. Keep calendar drafts separate.</summary>
    private void SelectPreset(HostState target, bool calendar)
    {
        try
        {
            var members = calendar ? target.Council : target.Members;
            members.Clear();
            if (target.Catalog?.Teams.FirstOrDefault(t => t.Id == (calendar ? target.Team : target.TeamForChat)) is { } preset)
                members.UnionWith(preset.Members ?? []);
            if (!calendar)
            {
                if (members.Count == 0 && target.Preset == HostState.Automatic && target.Model.Length > 0)
                    members.Add(target.Model);
                if (target == active) NewChat();
            }
        }
        catch (Exception ex) { Logger.LogError("Preset selection failed ({Type}).", ex.GetType().Name); throw; }
    }

    /// <summary>Submit a voice or typed prompt once. Subsequent requests only read the host’s activity list.</summary>
    private async Task ChatAsync()
    {
        try
        {
            if (active is not { CanSend: true } target || target.AwaitingRun) return;
            var models = target.Preset == "" ? new[] { target.Model } : target.Members.Order().ToArray();
            var prompt = target.Prompt ?? "";
            if (string.IsNullOrWhiteSpace(prompt) && target.Catalog?.VoicePrompt != true)
                prompt = "Use my voice transcript as my request and answer it directly.";
            await ExchangeAsync(target, "chat", new { id = Guid.NewGuid(), models, prompt, team = target.TeamForChat, autoCouncil = target.Preset == HostState.Automatic,
                target.Conversation, target.Transcribe, target.RequireFiles, format = target.Preset == "" ? "" : target.Format });
            var run = target.CurrentRun;
            if (run == null || !target.AwaitingRun || target.Error != null) return;
            StateHasChanged();
            var token = lifetime.Token;
            for (var attempt = 0; attempt < 60; attempt++)
            {
                await Task.Delay(TimeSpan.FromSeconds(attempt < 4 ? 2 : 8), token);
                if (active != target || target.CurrentRun != run || target.Busy || planning || !target.AwaitingRun) break;
                await ExchangeAsync(target, "activities");
                StateHasChanged();
                if (target.Error != null || !target.AwaitingRun) break;
            }
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { Logger.LogDebug("Stopped observing mobile work."); }
        catch (Exception ex) when (ex is not OperationCanceledException) { Logger.LogError("Chat failed ({Type}).", ex.GetType().Name); throw; }
    }

    /// <summary>Send the currently reviewed tool selection to the host without forwarding confirmation flags.</summary>
    private async Task ToolAsync(HostState target, bool draft = false)
    {
        try
        {
            if (target.Catalog?.ToolsAllowed != true || !target.Tools.Any(t => t.Id == target.Tool)) return;
            target.ToolResult = "";
            if (draft)
            {
                await ExchangeAsync(target, "draft", new { id = Guid.NewGuid(), key = target.Tool, arguments = target.ToolNote, model = target.DraftModel });
                return;
            }
            await ExchangeAsync(target, "tool", new { id = Guid.NewGuid(), key = target.Tool, arguments = target.Arguments });
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { Logger.LogWarning("Tool request failed ({Type}).", ex.GetType().Name); throw; }
    }

    private void Member(HostState target, string key, ChangeEventArgs args)
    {
        try
        {
            var members = planning ? target.Council : target.Members;
            if (args.Value is true) members.Add(key); else members.Remove(key);
            if (!planning) NewChat();
        }
        catch (Exception ex) { Logger.LogWarning("Member selection failed ({Type}).", ex.GetType().Name); throw; }
    }

    private async Task PlanAsync()
    {
        try
        {
            if (active is not { } target) return;
            if (target.Proposal == null)
            {
                string[] models = target.Team.Length == 0 ? [target.MeetingModel] : target.Council.Order().ToArray();
                if (models.Length == 0 || models.Any(string.IsNullOrEmpty) || target.Start <= DateTime.Now ||
                    string.IsNullOrWhiteSpace(target.Instructions) || string.IsNullOrWhiteSpace(target.Title) ||
                    TimeZoneInfo.Local.IsInvalidTime(target.Start) || TimeZoneInfo.Local.IsAmbiguousTime(target.Start))
                {
                    target.Status = "Choose models, a future unambiguous date, a title and instructions."; return;
                }
                target.Proposal = new { id = Guid.NewGuid(), models, prompt = target.Instructions,
                    target.Title, target.Team, start = new DateTimeOffset(target.Start), target.Repeat, target.RequiredResponse };
            }
            await ExchangeAsync(target, "plan", target.Proposal);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Logger.LogWarning("Proposal failed ({Type}).", ex.GetType().Name); notice = "Check meeting details and the host calendar.";
        }
    }

    private async Task AgendaAsync()
    {
        try { if (active != null) await ExchangeAsync(active, "activities"); }
        catch (Exception ex) when (ex is not OperationCanceledException) { Logger.LogError("Agenda failed ({Type}).", ex.GetType().Name); throw; }
    }

    private void Discard()
    {
        try
        {
            if (active == null) return;
            active.Proposal = null;
            active.Status = "Draft unlocked. Decline any outstanding approval on the host. An approval alone does not schedule it.";
        }
        catch (Exception ex) { Logger.LogWarning("Draft reset failed ({Type}).", ex.GetType().Name); throw; }
    }

    private async Task ChooseAsync()
    {
        var target = active;
        try
        {
            if (target?.Catalog == null) return;
            target.File = await Devices.CallAsync<string>("choose", target.Host.Address, fileInput, target.Catalog.MaxBytes);
            target.Transcribe = target.Catalog.Speech && target.File?.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) == true;
            previewDirty = true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Logger.LogWarning("Unsupported media ({Type}).", ex.GetType().Name);
            notice = "File was not added. Check size and format. Remove the previous selection before sending if needed.";
        }
    }

    private async Task ClearAsync()
    {
        try
        {
            if (active == null) return;
            await Devices.CallAsync<object?>("clearMedia", active.Host.Address);
            active.File = null; active.Transcribe = false; previewDirty = true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { Logger.LogWarning("Attachment cleanup failed ({Type}).", ex.GetType().Name); }
    }

    private async Task VoiceAsync()
    {
        var target = active;
        try
        {
            if (target?.Catalog == null) return;
            if (target.Recording)
            {
                await Devices.CallAsync<object?>("stop", target.Host.Address);
                target.Recording = false;
            }
            else
            {
                target.Recording = true;
                await Devices.CallAsync<object?>("record", target.Host.Address, surface, target.Catalog.MaxBytes);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Logger.LogWarning("Voice capture unavailable ({Type}).", ex.GetType().Name);
            if (target != null) target.Recording = false;
            notice = "Check microphone permission or attach a WAV.";
        }
    }

    /// <summary>Expose only a reviewed local WAV attachment after recording has ended.</summary>
    /// <param name="origin">Computer selected when recording began.</param>
    /// <param name="ready">Indicates the local file passed size checks.</param>
    [JSInvokable]
    public void VoiceReady(string origin, bool ready)
    {
        try
        {
            var target = hosts.FirstOrDefault(h => h.Host.Address == origin);
            if (target == null) return;
            target.Recording = false;
            if (ready) { target.File = "voice.wav"; target.Transcribe = target.Catalog?.Speech == true; previewDirty = true; }
            else target.Status = "Recording stopped without a usable WAV. Check microphone access and try again.";
            StateHasChanged();
        }
        catch (Exception ex) { Logger.LogWarning("Voice review failed ({Type}).", ex.GetType().Name); }
    }

    /// <summary>Offer generated plain text for review without authority to send it.</summary>
    /// <param name="value">Local browser Council's draft.</param>
    [JSInvokable]
    public void OfferDraft(string value)
    {
        try { draft = value; StateHasChanged(); }
        catch (Exception ex) { Logger.LogWarning("Draft unavailable ({Type}).", ex.GetType().Name); }
    }

    private void ApplyDraft()
    {
        try
        {
            if (active == null || active.Busy || active.Proposal != null) return;
            if (planning) active.Instructions = draft; else active.Prompt = draft;
            draft = "";
        }
        catch (Exception ex) { Logger.LogWarning("Draft insertion failed ({Type}).", ex.GetType().Name); }
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        try { lifetime.Cancel(); lifetime.Dispose(); self?.Dispose(); return ValueTask.CompletedTask; }
        catch (Exception ex) { Logger.LogWarning("Companion cleanup failed ({Type}).", ex.GetType().Name); throw; }
    }
}
