using LocalGPT.BusinessObjects;
using LocalGPT.Services;
using Microsoft.AspNetCore.Components;

namespace LocalGPT.Components.Shared;

/// <summary>Hosts independent Hyperlight and browser execution controls on compiler surfaces.</summary>
public partial class IsolatedCompilerWorkbench : IDisposable
{
    /// <summary>Show checked ACORN exercises and ZERG attempt summaries.</summary>
    [Parameter] public bool BenchmarkMode { get; set; }

    private void StageCheck(bool mismatch)
    {
        try
        {
            var addend = mismatch ? 3 : 4;
            sandboxSource = selectedSandboxLanguage switch
            {
                "hyperlight-python" => $"print(11 + {addend})",
                "hyperlight-csharp" => $"System.Console.WriteLine(11 + {addend});",
                "hyperlight-node" or "hyperlight-quickjs" => $"console.log(11 + {addend});",
                "hyperlight-java" => $"System.out.println(11 + {addend});",
                "hyperlight-php" => $"<?php echo 11 + {addend};",
                "hyperlight-powershell" => $"Write-Output (11 + {addend})",
                "hyperlight-bash" => $"echo $((11 + {addend}))",
                _ => string.Empty
            };
            sandboxCodeDomDerived = false;
            staged = preview = null;
            expectedSandboxOutput = "15";
            checkSandboxOutput = true;
            sandboxFeedback = "Review the example before running. No code has been executed.";
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("IsolatedCompilerWorkbench.StageCheck failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Enables the browser compiler on cross-origin isolated pages.</summary>
    [Parameter] public bool InlineBrowserCompiler { get; set; } = true;

    /// <summary>The saved conversation associated with guest receipts on this surface.</summary>
    [Parameter] public Guid? ConversationId { get; set; }
    /// <summary>The project associated with guest receipts on this surface.</summary>
    [Parameter] public Guid? ProjectId { get; set; }
    /// <summary>The active Council run available in the guest session selector.</summary>
    [Parameter] public Guid? CouncilRunId { get; set; }
    /// <summary>Chat's discovered model choices for an explicitly requested guest revision.</summary>
    [Parameter] public IReadOnlyList<MultiModelCouncilModelCandidate>? GuestAuthors { get; set; }

    /// <summary>Shows the download control on the Install workbench.</summary>
    [Parameter] public bool EnableHyperlightRepair { get; set; }

    private readonly CancellationTokenSource repairLifetime = new();
    private bool repairingHyperlight;
    private string guestProgress = string.Empty;
    private bool isDisposed;
    /// <summary>Temporary identifier for an unsaved Chat execution session.</summary>
    private readonly Guid scratchSandboxSessionId = Guid.NewGuid();
    /// <summary>Selected backend session for sandbox inspection and execution.</summary>
    private string selectedSandboxSession = string.Empty;
    /// <summary>Selected explicitly supported isolated guest runtime.</summary>
    private string selectedSandboxLanguage = "hyperlight-python";
    /// <summary>Editable source to review before launching a guest.</summary>
    private string sandboxSource = string.Empty;
    private bool checkSandboxOutput;
    private string expectedSandboxOutput = string.Empty;
    /// <summary>Visible feedback for the current generation or execution operation.</summary>
    private string sandboxFeedback = string.Empty;
    /// <summary>Namespace of the staged CodeDOM test type.</summary>
    private string sandboxCodeDomNamespace = "LocalGPT.Generated";
    /// <summary>Class name of the staged CodeDOM test type.</summary>
    private string sandboxCodeDomTypeName = "SandboxExample";
    /// <summary>Method name of the staged CodeDOM test type.</summary>
    private string sandboxCodeDomMethodName = "Describe";
    /// <summary>String returned by the CodeDOM test method.</summary>
    private string sandboxCodeDomMethodResult = "Generated with CodeDOM, executed only after user approval.";
    /// <summary>Marks code initially staged from the reviewed CodeDOM generator.</summary>
    private bool sandboxCodeDomDerived;
    private string revisionAuthor = string.Empty;
    private string revisionTask = string.Empty;
    private CancellationTokenSource? revisionCancellation;
    private GuestRevisionService.Draft? preview;
    private GuestRevisionService.Draft? staged;
    private string previewOriginal = string.Empty;

    private IEnumerable<MultiModelCouncilModelCandidate> EligibleAuthors => (GuestAuthors ?? [])
        .Where(author => author.IsInstalled && !string.IsNullOrWhiteSpace(author.RevisionDigest) && author.ToReference().CanParticipateInChat);
    private string AuthorId(MultiModelCouncilModelCandidate author)
    {
        try
        {
            return author.SelectionKey + "|" + author.RevisionDigest;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("IsolatedCompilerWorkbench.AuthorId failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
    private IReadOnlyList<LocalGptSelectionOption<string>> GuestAuthorOptions => EligibleAuthors.Select(author =>
        new LocalGptSelectionOption<string>(AuthorId(author), author.SelectionKey)).ToArray();
    private bool CanRequestRevision => revisionCancellation is null && !string.IsNullOrWhiteSpace(revisionTask)
        && revisionTask.Length <= 2000 && !string.IsNullOrWhiteSpace(sandboxSource) && sandboxSource.Length <= 12000
        && EligibleAuthors.Count(author => AuthorId(author) == revisionAuthor) == 1;

    private void ClearPreview()
    {
        try
        {
            preview = null;
            previewOriginal = string.Empty;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("IsolatedCompilerWorkbench.ClearPreview failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task RequestRevisionAsync(SessionSandboxRunSnapshot original)
    {
        if (!CanRequestRevision || isDisposed) return;
        var author = EligibleAuthors.Single(item => AuthorId(item) == revisionAuthor);
        var source = sandboxSource;
        var task = revisionTask;
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(repairLifetime.Token);
        revisionCancellation = lifetime;
        preview = null;
        sandboxFeedback = "Requesting a draft. The guest will not run until you submit the reviewed source.";
        try
        {
            await using var scope = RevisionScopes.CreateAsyncScope();
            var service = scope.ServiceProvider.GetRequiredService<GuestRevisionService>();
            var proposal = await service.ProposeAsync(original.RunId, EffectiveSandboxSessionId, ConversationId, ProjectId,
                selectedSandboxLanguage, source, task, author, lifetime.Token);
            lifetime.Token.ThrowIfCancellationRequested();
            if (source != sandboxSource || task != revisionTask || revisionAuthor != AuthorId(author) || !StillEligible(original))
            {
                sandboxFeedback = "The request or editor changed. No draft was applied.";
                return;
            }
            previewOriginal = source;
            preview = proposal;
            sandboxFeedback = "Review the proposed source on the failed run. Your editor is unchanged.";
        }
        catch (OperationCanceledException) { sandboxFeedback = "Draft request cancelled."; }
        catch (Exception error)
        {
            Logger.LogWarning("Guest draft for run {RunId} unavailable ({ErrorType}).", original.RunId, error.GetType().Name);
            sandboxFeedback = "No draft was applied. Check the original source, task, model and runtime. You can still revise manually.";
        }
        finally { revisionCancellation = null; }
    }

    private bool StillEligible(SessionSandboxRunSnapshot original)
    {
        try
        {
            return original.SessionId == EffectiveSandboxSessionId && original.ConversationId == ConversationId &&
        original.ProjectId == ProjectId && original.LanguageKey == selectedSandboxLanguage &&
        SessionSandboxRuns.Any(run => run.RunId == original.RunId && run.RepairGuidance is not null);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("IsolatedCompilerWorkbench.StillEligible failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private void UseRevision(SessionSandboxRunSnapshot original)
    {
        try
        {
            if (preview is null || preview.Evidence.OriginalRunId != original.RunId || sandboxSource != previewOriginal || !StillEligible(original))
            {
                sandboxFeedback = "The original source or check changed. Request a fresh draft.";
                return;
            }
            staged = preview;
            preview = null;
            sandboxSource = staged.Source;
            sandboxCodeDomDerived = false;
            sandboxFeedback = "Draft copied. Review the editor, then run the revision against the saved check. Edited drafts count as manual source.";
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("IsolatedCompilerWorkbench.UseRevision failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Stages a runnable C# CodeDOM test for human review; this does not start a sandbox.</summary>
    private Task StageCodeDomSandboxSourceAsync()
    {
        try
        {
            sandboxSource = CodeDomSources.GenerateCSharpSandboxProgram(new CodeDomTypeSpec
            {
                Namespace = sandboxCodeDomNamespace, TypeName = sandboxCodeDomTypeName,
                MethodName = sandboxCodeDomMethodName, MethodResult = sandboxCodeDomMethodResult,
                Summary = "Sandbox test from the shared reviewed CodeDOM emitter."
            });
            sandboxCodeDomDerived = true;
            selectedSandboxLanguage = "hyperlight-csharp";
            sandboxFeedback = "CodeDOM source staged. Inspect or edit it below and explicitly select Run inside sandbox to execute it.";
        }
        catch (Exception exception)
        {
            sandboxFeedback = "CodeDOM source could not be generated: " + exception.Message;
            Logger.LogWarning(exception, "The requested CodeDOM sandbox preview could not be generated.");
        }
        return Task.CompletedTask;
    }

    private Guid CurrentSandboxSessionId => ConversationId
        ?? CouncilRunId
        ?? scratchSandboxSessionId;

    private Guid EffectiveSandboxSessionId =>
        Guid.TryParse(selectedSandboxSession, out var sessionId) && sessionId != Guid.Empty
            ? sessionId : CurrentSandboxSessionId;

    private IReadOnlyList<LocalGptSelectionOption<string>> SandboxLanguageOptions => SandboxRuns.Languages
        .Select(language => new LocalGptSelectionOption<string>(language.Key, language.DisplayName))
        .ToArray();

    private IReadOnlyList<SessionSandboxRunSnapshot> SessionSandboxRuns => SandboxRuns.ListRuns(EffectiveSandboxSessionId);
    private int TotalRunningSandboxes => SandboxRuns.ListRuns().Count(run => run.Status is "Queued" or "Running");

    private IReadOnlyList<LocalGptSelectionOption<string>> SandboxSessionOptions
    {
        get
        {
            var ids = SandboxRuns.ListRuns().Select(run => run.SessionId).ToList();
            ids.Add(CurrentSandboxSessionId);
            if (ConversationId is Guid conversationId) ids.Add(conversationId);
            if (CouncilRunId is Guid councilId) ids.Add(councilId);
            return ids.Distinct().Select(id => new LocalGptSelectionOption<string>(id.ToString("D"),
                ConversationId == id ? "Current saved conversation" :
                CouncilRunId == id ? "Active Council run" :
                id == CurrentSandboxSessionId ? "Current unsaved sandbox session" :
                $"Previous session {id.ToString("N")[..8]}"))
                .ToArray();
        }
    }

    /// <summary>Show registry progress in the active Toolchains panel, then refresh guest readiness.</summary>
    private async Task RestoreHyperlightAsync()
    {
        if (!EnableHyperlightRepair || repairingHyperlight)
            return;

        repairingHyperlight = true;
        guestProgress = "Checking the installed guests…";
        try
        {
            using var client = HttpClients.CreateClient("LocalGPTHyperlight");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(repairLifetime.Token);
            timeout.CancelAfter(TimeSpan.FromMinutes(15));
            var progress = new Progress<string>(guest =>
            {
                if (isDisposed || !repairingHyperlight) return;
                guestProgress = $"Downloading and checking {guest}…";
                StateHasChanged();
            });
            await Task.Run(() => Hyperlight.RestoreAsync(client, null, Logger, timeout.Token, progress), timeout.Token);
            guestProgress = "Hyperlight files are verified. Select Test Hyperlight to confirm guest execution on this host.";
        }
        catch (OperationCanceledException) when (isDisposed) { }
        catch (OperationCanceledException)
        {
            guestProgress = "Download timed out. Check your connection and try again.";
        }
        catch (Exception exception)
        {
            guestProgress = "Could not verify the guest files. Check access to ghcr.io and free space, then retry. If the launcher is damaged, reinstall LocalGPT.";
            Logger.LogWarning("Hyperlight guest download did not complete ({FailureType}).", exception.GetType().Name);
        }
        finally
        {
            repairingHyperlight = false;
        }
    }

    private Task TestHyperlightAsync()
    {
        try
        {
            var run = SandboxRuns.Start(new(EffectiveSandboxSessionId, ConversationId, ProjectId,
                "hyperlight-python", "print('LocalGPT Hyperlight OK')", "Hyperlight setup test", UserConfirmed: true)
            {
                ExpectedStandardOutput = "LocalGPT Hyperlight OK"
            });
            sandboxFeedback = $"Hyperlight test queued. Its receipt starts with {run.RunId.ToString("N")[..8]}.";
        }
        catch (Exception exception)
        {
            sandboxFeedback = exception.Message;
            Logger.LogWarning(exception, "The Hyperlight setup test could not be queued.");
        }
        return Task.CompletedTask;
    }

    private Task StartSandboxExecutionAsync()
    {
        try
        {
            return SubmitSandboxSourceAsync(null);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("IsolatedCompilerWorkbench.StartSandboxExecutionAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private Task SubmitSandboxSourceAsync(Guid? repairOfRunId)
    {
        try
        {
            var request = new SessionSandboxRunRequest(
                EffectiveSandboxSessionId,
                ConversationId,
                ProjectId,
                selectedSandboxLanguage,
                sandboxSource,
                sandboxCodeDomDerived && selectedSandboxLanguage == "hyperlight-csharp" ? "CodeDOM-derived" : "Manual",
                UserConfirmed: true)
            {
                RepairOfRunId = repairOfRunId,
                ExpectedStandardOutput = repairOfRunId is null && checkSandboxOutput ? expectedSandboxOutput : null
            };
            var run = SandboxRuns.Start(staged?.Attribute(request) ?? request);
            if (repairOfRunId is not null)
            {
                staged = preview = null;
                previewOriginal = revisionTask = string.Empty;
            }
            sandboxFeedback = $"Isolated {run.Runtime} run queued for session {run.SessionId.ToString("N")[..8]}. The run continues if you leave this page.";
        }
        catch (Exception exception)
        {
            sandboxFeedback = exception.Message;
            Logger.LogWarning(exception, "The explicitly requested isolated execution could not be queued.");
        }
        return Task.CompletedTask;
    }

    private Task StopSandboxExecutionAsync(Guid runId)
    {
        try
        {
            sandboxFeedback = SandboxRuns.Stop(runId)
                ? "Stop requested. The execution provider will terminate its micro-VM process tree."
                : "That sandbox already finished or is no longer available.";
            return Task.CompletedTask;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("IsolatedCompilerWorkbench.StopSandboxExecutionAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private Task RefreshSandboxExecutionAsync()
    {
        try
        {
            return InvokeAsync(StateHasChanged);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("IsolatedCompilerWorkbench.RefreshSandboxExecutionAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <inheritdoc />
    protected override void OnAfterRender(bool firstRender)
    {
        try
        {
            if (firstRender)
                SandboxRuns.Changed += OnSandboxExecutionChanged;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("IsolatedCompilerWorkbench.OnAfterRender failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            isDisposed = true;
            repairLifetime.Cancel();
            repairLifetime.Dispose();
            SandboxRuns.Changed -= OnSandboxExecutionChanged;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("IsolatedCompilerWorkbench.Dispose failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private void OnSandboxExecutionChanged()
    {
        try
        {
            if (isDisposed)
                return;

            TaskRunner.Run(nameof(IsolatedCompilerWorkbench), nameof(OnSandboxExecutionChanged), cancellationToken =>
                InvokeAsync(() =>
                {
                    if (!cancellationToken.IsCancellationRequested && !isDisposed)
                        StateHasChanged();
                }));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("IsolatedCompilerWorkbench.OnSandboxExecutionChanged failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
