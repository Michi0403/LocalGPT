using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;

namespace LocalGPT.Services;

/// <summary>Requests a proposed change to an eligible guest without launching it or disclosing its stdout check.</summary>
public sealed class GuestRevisionService(ILogger<GuestRevisionService> diagnosticLogger, ISessionSandboxExecutionService sandbox, IMultiModelCouncilService council,
    NutsNeuralPolicyService? policies = null)
{
    /// <summary>An in-memory review copy. Only its attribution can be saved on a later execution.</summary>
    public sealed class Draft
    {
        internal Draft(string source, GuestRevisionEvidence evidence) => (Source, Evidence) = (source, evidence);
        /// <summary>The proposed code, available for review before the operator replaces the editor contents.</summary>
        public string Source { get; }
        /// <summary>Identifies the Council call and exact revision without retaining source in the run journal.</summary>
        public GuestRevisionEvidence Evidence { get; }

        /// <summary>Preserves the caller's confirmation choice and attaches attribution only to an unchanged draft.</summary>
        public SessionSandboxRunRequest Attribute(SessionSandboxRunRequest request) =>
            request.RepairOfRunId == Evidence.OriginalRunId && request.Source == Source
                ? request with { ReviewedRevision = Evidence } : request;
    }

    /// <summary>Checks the active session, original source, task and selected model before requesting a review copy.</summary>
    public async Task<Draft> ProposeAsync(Guid originalId, Guid session, Guid? conversation, Guid? project,
        string language, string source, string task, MultiModelCouncilModelCandidate author, CancellationToken token)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(task) || task.Length > 2000 || string.IsNullOrWhiteSpace(source) || source.Length > 12000 ||
                !author.IsInstalled || !author.ToReference().CanParticipateInChat || string.IsNullOrWhiteSpace(author.RevisionDigest))
                throw new InvalidOperationException("Choose an installed chat model and supply the task and original snippet.");
            var original = Eligible();
            if (Hash(source) != original.SourceSha256)
                throw new InvalidOperationException("Restore the exact failed source before requesting a revision.");

            // Never serialize the receipt or the surrounding conversation into the author's context.
            var prompt = JsonSerializer.Serialize(new { task, runtime = original.Runtime, failedSource = source,
                feedback = "The program ran but its output did not match. " + original.RepairGuidance });
            var id = Guid.NewGuid();
            var proposal = policies?.ReserveStrategyProposal(original, id, task, new(author.SelectionKey, author.RevisionDigest));
            GuestRevisionEvidence? attribution = null;
            try
            {
                var step = await council.DraftGuestSourceAsync(id, author, prompt, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                if (step is null || !string.IsNullOrWhiteSpace(step.Error) || step.IsInfrastructureFailure ||
                    step.RepetitionWatchdogStopped || step.ModelName != author.SelectionKey ||
                    step.ExecutionRoute != new NutsRouteRevision(author.SelectionKey, author.RevisionDigest) ||
                    step.ProviderModelName != author.ModelName || step.ProviderName != author.Provider || step.ProviderEndpoint != author.Endpoint)
                    throw new InvalidOperationException("The selected author did not return a usable response.");
                var answer = step.VisibleContentHtmlEncoded ? WebUtility.HtmlDecode(step.VisibleContent) : step.VisibleContent;
                var revised = ReadSingleBlock(answer.Trim(), original.Runtime);
                if (revised.Trim() == source.Trim() || Eligible() != original)
                    throw new InvalidOperationException("The draft is unchanged or the original check is no longer available.");
                attribution = new(originalId, id, Hash(task), Hash(author.SelectionKey), Hash(author.RevisionDigest), Hash(revised));
                return new(revised, attribution);
            }
            finally
            {
                if (proposal != null) policies!.FinishStrategyProposal(proposal, attribution, token.IsCancellationRequested);
            }

            SessionSandboxRunSnapshot Eligible()
            {
                var run = sandbox.ListRuns(session).SingleOrDefault(item => item.RunId == originalId);
                if (run is not { RepairGuidance: not null, Outcome: SessionSandboxOutcomeKind.OutputMismatch } ||
                    run.SessionId != session || run.ConversationId != conversation || run.ProjectId != project || run.LanguageKey != language)
                    throw new InvalidOperationException("The original guest is no longer eligible in this session.");
                return run;
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("GuestRevisionService.ProposeAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private string Hash(string value)
    {
        try
        {
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("GuestRevisionService.Hash failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private string ReadSingleBlock(string answer, string runtime)
    {
        try
        {
            var start = answer.IndexOf('\n');
            var end = answer.LastIndexOf('\n');
            if (start >= 3 && end > start && answer.StartsWith("```", StringComparison.Ordinal) && answer[(end + 1)..] == "```")
            {
                var tag = answer[3..start].Trim();
                var body = answer[(start + 1)..(end + 1)];
                if (MatchesRuntime(tag, runtime) &&
                    !string.IsNullOrWhiteSpace(body) && !body.Contains("```", StringComparison.Ordinal) && !body.Contains('\0') &&
                    body.Length <= 12000)
                    return body;
            }
            throw new InvalidOperationException("A single source block for the selected runtime is required.");
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("GuestRevisionService.ReadSingleBlock failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool MatchesRuntime(string tag, string runtime)
    {
        try
        {
            return tag.Length == 0 || tag.Equals(runtime, StringComparison.OrdinalIgnoreCase) || (runtime, tag.ToLowerInvariant()) switch
        {
            ("python", "py") or ("dotnet-jit", "csharp" or "cs" or "c#") or ("powershell", "ps1" or "pwsh")
                or ("node" or "quickjs", "js" or "javascript" or "mjs") or ("java", "jshell")
                or ("bash", "sh" or "shell") => true,
            _ => false
        };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("GuestRevisionService.MatchesRuntime failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
