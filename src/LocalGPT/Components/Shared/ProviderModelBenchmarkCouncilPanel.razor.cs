using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using LocalGPT.Services;
using Microsoft.JSInterop;

namespace LocalGPT.Components.Shared;

/// <summary>Links the selected benchmark to its practice and Council review controls.</summary>
public partial class ProviderModelBenchmarkCouncilPanel
{
    private string nativeQualificationId = string.Empty;
    private string nativeLookupId = string.Empty;
    private List<NativeNutsAssessmentService.CaseReceipt> nativeCases = [];
    private NutsDifficultyPlan? difficulty;
    private string difficultySource = string.Empty;
    private string difficultyRunId = string.Empty;

    private void OpenPractice(NutsBenchmarkScenario batch)
    {
        try
        {
            if (isBusy || scenarioEditor == null) return;
            try
            {
                scenarioEditor.OpenPractice(batch);
                runNutsScenario = true;
                statusText = "The exercises are ready for review in the editor.";
            }
            catch (ArgumentException ex) { statusText = ex.Message; }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("ProviderModelBenchmarkCouncilPanel.OpenPractice failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task LoadDifficultyAsync()
    {
        if (isBusy) return;
        difficulty = null;
        difficultySource = string.Empty;
        if (!Guid.TryParse(difficultyRunId, out var id) || id == Guid.Empty)
        {
            difficulty = new([], [], "Enter the direct assessment run ID.");
            return;
        }
        isBusy = true;
        try
        {
            var scenario = GetEditedScenario();
            await using var scope = ScopeFactory.CreateAsyncScope();
            var service = (ProviderModelBenchmarkService)scope.ServiceProvider.GetRequiredService<IProviderModelBenchmarkService>();
            difficulty = await service.LoadDifficultyAsync(id, scenario, CancellationToken.None);
            difficultySource = $"Direct assessment {id:D}.";
        }
        catch (ArgumentException ex) { difficulty = new([], [], ex.Message); }
        catch (Exception ex)
        {
            Logger.LogWarning("Cannot read NUTS difficulty for {Run} ({Reason}).", id, ex.GetType().Name);
            difficulty = new([], [], "The saved assessment could not be opened.");
        }
        finally { isBusy = false; }
    }

    private async Task JoinRegisteredBenchmarkAsync(Guid runId)
    {
        try
        {
            if (!isDisposed)
                await InvokeAsync(() => BenchmarkStarted.InvokeAsync(runId)).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            Logger.LogWarning(exception, "The benchmark {RunId} could not open its Chat attachment in the originating circuit.", runId);
        }
    }

    private Task RunNativeAsync()
    {
        try
        {
            return ExecuteNativeAsync(resume: false);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("ProviderModelBenchmarkCouncilPanel.RunNativeAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
    private Task ResumeNativeAsync()
    {
        try
        {
            return ExecuteNativeAsync(resume: true);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("ProviderModelBenchmarkCouncilPanel.ResumeNativeAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task ExecuteNativeAsync(bool resume)
    {
        if (isBusy) return;
        Guid? qualification = null;
        if (!resume && !string.IsNullOrWhiteSpace(nativeQualificationId))
        {
            if (!Guid.TryParse(nativeQualificationId, out var parsed))
            {
                statusText = "Enter the ID of the held-out reviewer qualification run.";
                return;
            }
            qualification = parsed;
        }
        using var cancellation = new CancellationTokenSource();
        benchmarkCts = cancellation;
        isBusy = true;
        nativeCases = [];
        difficulty = null;
        report = null;
        var id = resume ? Guid.Parse(nativeLookupId) : Guid.NewGuid();
        nativeLookupId = id.ToString("D");
        try
        {
            var subjects = Models.ToList();
            var reviewers = subjects.Where(model => reviewerSelectionKeys.Contains(model.SelectionKey))
                .OrderBy(ReviewerPolicy.GetPriority).ThenBy(model => model.SelectionKey, StringComparer.OrdinalIgnoreCase).ToList();
            await using var scope = ScopeFactory.CreateAsyncScope();
            var runner = scope.ServiceProvider.GetRequiredService<NativeNutsAssessmentService>();
            async Task Started(NativeNutsAssessmentService.CaseRun run)
            {
                    if (!isDisposed) await InvokeAsync(() =>
                    {
                        nativeCases.Add(new(run.RunId, run.Name, "Running", []));
                        activeRunId = run.RunId;
                        statusText = $"Native assessment {id:D} · {run.Name}";
                        StateHasChanged();
                    }).ConfigureAwait(false);
            }
            var result = resume
                ? await runner.ResumeAsync(id, Started, cancellation.Token).ConfigureAwait(false)
                : await runner.RunAsync(id, GetEditedScenario(), subjects, reviewers, qualification, maxCouncilReviewers, minimumIndependentReviews,
                    maximumContext, maximumOutput, maxSeconds, Started, cancellation.Token).ConfigureAwait(false);
            if (!isDisposed) await InvokeAsync(() =>
            {
                nativeCases = result.Cases;
                difficulty = result.Difficulty;
                difficultySource = $"Native assessment {id:D}.";
                statusText = $"Native assessment {id:D} has {result.Cases.Count} stored case records.";
            }).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            if (!isDisposed) await InvokeAsync(() => statusText = $"Native assessment {id:D} stopped. Open its stored record to inspect completed turns.").ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            Logger.LogWarning("Native assessment {AssessmentId} ended with {ExceptionType}.", id, exception.GetType().Name);
            if (!isDisposed) await InvokeAsync(() => statusText = exception is ArgumentException ? exception.Message : $"Native assessment {id:D} could not finish. Open its stored record for case status.").ConfigureAwait(false);
        }
        finally
        {
            if (!isDisposed) await InvokeAsync(() => { isBusy = false; benchmarkCts = null; }).ConfigureAwait(false);
        }
    }

    private async Task LoadNativeAsync()
    {
        try
        {
            if (isBusy || !Guid.TryParse(nativeLookupId, out var id)) return;
            isBusy = true;
            try
            {
                await using var scope = ScopeFactory.CreateAsyncScope();
                var result = await scope.ServiceProvider.GetRequiredService<NativeNutsAssessmentService>().LoadPracticeAsync(id, CancellationToken.None);
                nativeCases = result.Cases;
                difficulty = result.Difficulty;
                difficultySource = $"Native assessment {id:D}.";
                statusText = $"Stored native assessment {id:D}";
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException or ArgumentException)
            {
                difficulty = null;
                nativeCases = [];
                statusText = "The native assessment record is unavailable.";
            }
            finally { isBusy = false; }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("ProviderModelBenchmarkCouncilPanel.LoadNativeAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task ExportNativeAsync()
    {
        if (isBusy || !Guid.TryParse(nativeLookupId, out var id)) return;
        isBusy = true;
        try
        {
            await using var scope = ScopeFactory.CreateAsyncScope();
            var service = scope.ServiceProvider.GetRequiredService<NativeNutsAssessmentService>();
            using var reference = new DotNetStreamReference(await service.OpenSummaryExportAsync(id, CancellationToken.None));
            await JavaScript.InvokeVoidAsync("localGptChatUi.downloadBenchmarkEvidence", $"native-assessment-{id:N}.json", reference);
            statusText = $"Native assessment {id:D} summary export prepared.";
        }
        catch (Exception exception)
        {
            Logger.LogWarning("Native assessment {AssessmentId} export failed with {ExceptionType}.", id, exception.GetType().Name);
            statusText = "The native assessment summary could not be exported.";
        }
        finally
        {
            isBusy = false;
        }
    }
}
