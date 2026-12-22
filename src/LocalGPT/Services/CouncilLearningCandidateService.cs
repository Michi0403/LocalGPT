using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Interfaces;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace LocalGPT.Services;

/// <summary>Persists attributable Council observations and projects version-bound operator decisions.</summary>
public sealed partial class CouncilLearningCandidateService(
    IDbContextFactory<LocalGptMemoryDbContext> database,
    ILocalGptRuntimePolicyDataService policy,
    ILogger<CouncilLearningCandidateService> logger)
{
    public event Action? Changed;
    public bool Enabled => policy.GetInt("CouncilLearningEnabled") != 0;
    public int SummaryEvidenceCount => Math.Max(1, policy.GetInt("CouncilLearningSummaryEvidenceCount"));
    internal IReadOnlyList<CouncilLearningCandidate> Filter(IReadOnlyList<CouncilLearningCandidate> candidates,
        string state, string? search)
    {
        try
        {
            return candidates.Where(candidate =>
        (state == "All" || candidate.State == state) && candidate.Evidence.Any(receipt =>
            string.Join(" ", receipt.Role, receipt.TeamKey, receipt.RouteKey, receipt.ModelRevision, receipt.Evaluator)
                .Contains(search ?? string.Empty, StringComparison.OrdinalIgnoreCase))).ToList();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("CouncilLearningCandidateService.Filter failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
    public int ReminderHours => Math.Clamp(policy.GetInt("CouncilLearningReminderHours"), 1,
        (int)(DateTime.MaxValue - DateTime.UtcNow).TotalHours - 1);

    /// <summary>Fingerprints equivalent whitespace, Unicode forms and case without retaining the task.</summary>
    public string ComputePromptSha256(string prompt)
    {
        try
        {
            return new NutsTaskText(prompt).Sha256;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("CouncilLearningCandidateService.ComputePromptSha256 failed ({FailureType}).", operationFailure.GetType().Name);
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
            logger.LogError("CouncilLearningCandidateService.Hash failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Captures facts issued by coordinator validators. A null result is observation-only.</summary>
    internal Task ObserveAsync(MultiModelCouncilRequest request, MultiModelCouncilResult result,
        MultiModelCouncilStep step, string kind, string evaluator, bool? passed, CancellationToken token,
        string relatedRoute = "", string relatedSource = "")
    {
        try
        {
            if (!request.SaveToMemory || !Enabled || result.RunId == Guid.Empty) return Task.CompletedTask;
            return RecordParticipantAsync(result, step, kind, evaluator, passed, token,
                ComputePromptSha256(string.IsNullOrWhiteSpace(request.GoalText) ? request.Prompt : request.GoalText),
                relatedRoute, relatedSource);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("CouncilLearningCandidateService.ObserveAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal async Task ObserveToolAsync(MultiModelCouncilResult result, MultiModelCouncilStep step, string evaluator,
        string call, bool? passed, CancellationToken token)
    {
        if (!Enabled || result.RunId == Guid.Empty) return;
        try
        {
            await using var db = await database.CreateDbContextAsync(token).ConfigureAwait(false);
            var anchor = await db.CouncilLearningEvidence.FindAsync([Hash($"CouncilLearningRun/1/{result.RunId:D}")], token).ConfigureAwait(false);
            if (anchor is null || anchor.EvidenceKind != "RunConsent") return;
            await RecordParticipantAsync(result, step, passed.HasValue ? "StructuredResponse" : "ToolExecution",
                evaluator, passed, token, anchor.PromptSha256, "", Hash(call)).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is SqliteException or DbUpdateException)
        {
            logger.LogWarning("Could not capture tool observation {Evaluator} for Council {RunId} ({ErrorType}).",
                evaluator, result.RunId, ex.GetType().Name);
        }
    }

    private string ParticipantCandidateId(CouncilLearningEvidence receipt)
    {
        try
        {
            return Hash(JsonSerializer.Serialize(new { receipt.ProjectId, receipt.ProjectRevisionId,
            CouncilTeamKey = receipt.TeamKey, receipt.Role, SelectionKey = receipt.RouteKey,
            revision = receipt.ModelRevision, evaluator = receipt.Evaluator, Schema = receipt.EvaluatorRevision }));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("CouncilLearningCandidateService.ParticipantCandidateId failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task RecordParticipantAsync(MultiModelCouncilResult result, MultiModelCouncilStep step,
        string kind, string evaluator, bool? passed, CancellationToken token, string promptHash, string relatedRoute, string relatedSource)
    {
        try
        {
            var route = result.ModelSelections.FirstOrDefault(model =>
                string.Equals(model.SelectionKey, step.ModelName, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(model.ProviderName, step.ProviderName, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(model.Endpoint, step.ProviderEndpoint, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(model.ModelName, step.ProviderModelName, StringComparison.OrdinalIgnoreCase));
            if (route is null || string.IsNullOrWhiteSpace(step.Role)) return;
            // A stale selection retained for an offline host has no discovery-verified revision.
            var revision = route.IsReachable ? route.RevisionDigest : string.Empty;
            var receipt = new CouncilLearningEvidence
            {
                RunId = result.RunId, ChatRunId = result.ChatRunId, ProjectId = result.ProjectId,
                ProjectRevisionId = result.ProjectRevisionId, TeamKey = result.CouncilTeamKey, Role = step.Role,
                RouteKey = route.SelectionKey, ModelRevision = revision, Round = step.Round, Phase = step.Phase,
                EvidenceKind = kind, Evaluator = evaluator, EvaluatorRevision = "1", Passed = passed,
                ObservedUtc = step.CompletedAtUtc, RelatedRouteKey = relatedRoute, RelatedSourceSha256 = relatedSource,
                SourceSha256 = Hash(step.VisibleContentHtmlEncoded
                    ? System.Net.WebUtility.HtmlDecode(step.VisibleContent) : step.VisibleContent),
                // Only a successful provider receipt can establish that a reviewed reference reached a participant.
                PromptSha256 = promptHash, ExecutionConditionsSha256 = evaluator == "council.source.commit" ||
                    (kind == "StructuredResponse" && step.ProjectContext?.OllamaResponses.Any(x =>
                        x.Status is >= 200 and < 300 && x.IncludedKnowledgeIds.Length > 0) == true)
                    ? GetExecutionConditions(step.ProjectContext) : null
            };
            receipt.CandidateId = ParticipantCandidateId(receipt);
            receipt.Id = Hash(JsonSerializer.Serialize(new { receipt.RunId, receipt.Round, receipt.Phase, receipt.RouteKey,
                step.StartedAtUtc, receipt.Evaluator, receipt.EvaluatorRevision, receipt.RelatedSourceSha256, receipt.RelatedRouteKey }));
            await PersistObservationAsync(receipt, result, token).ConfigureAwait(false);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("CouncilLearningCandidateService.RecordParticipantAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private string? GetExecutionConditions(CouncilContextReceipt? context)
    {
        try
        {
            var accepted = context?.OllamaResponses.Where(response => response.Status is >= 200 and < 300).ToArray();
            return accepted is [{ InputConditionsSha256: { Length: 64 } hash }] && hash.All(Uri.IsHexDigit)
                ? hash.ToUpperInvariant() : null;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("CouncilLearningCandidateService.GetExecutionConditions failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task PersistObservationAsync(CouncilLearningEvidence receipt, MultiModelCouncilResult result, CancellationToken token)
    {
        try { await PersistAsync(receipt, token).ConfigureAwait(false); }
        catch (Exception ex) when (ex is DbUpdateException or SqliteException)
        {
            logger.LogWarning("Learning observation {Evaluator} for Council {RunId} could not be stored ({ErrorType}).",
                receipt.Evaluator, receipt.RunId, ex.GetType().Name);
            const string notice = "A Council learning observation could not be saved.";
            lock (result.Warnings)
                if (!result.Warnings.Contains(notice)) result.Warnings.Add(notice);
        }
    }

    private async Task<bool> PersistAsync(CouncilLearningEvidence receipt, CancellationToken token)
    {
        try
        {
            await using var db = await database.CreateDbContextAsync(token).ConfigureAwait(false);
            db.CouncilLearningEvidence.Add(receipt);
            try
            {
                await db.SaveChangesAsync(token).ConfigureAwait(false);
            }
            catch (DbUpdateException error) when (error.InnerException is SqliteException { SqliteExtendedErrorCode: 1555 })
            {
                var prior = await db.CouncilLearningEvidence.AsNoTracking().SingleAsync(item => item.Id == receipt.Id, token).ConfigureAwait(false);
                if (prior.CandidateId != receipt.CandidateId || prior.Passed != receipt.Passed ||
                    prior.SourceSha256 != receipt.SourceSha256 || prior.PromptSha256 != receipt.PromptSha256 ||
                    prior.ExecutionConditionsSha256 != receipt.ExecutionConditionsSha256)
                    throw new InvalidOperationException("A Council learning receipt conflicted with an existing observation.", error);
                return false;
            }
            if (receipt.Passed.HasValue) NotifyChanged();
            return true;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("CouncilLearningCandidateService.PersistAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Returns recorded observations in execution order; training must perform its own admission checks.</summary>
    public async Task<IReadOnlyList<CouncilLearningEvidence>> GetEvidenceAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            if (!Enabled) return [];
            await using var db = await database.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
            return await db.CouncilLearningEvidence.AsNoTracking().OrderBy(item => item.ObservedUtc).ThenBy(item => item.Id)
                .ToListAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("CouncilLearningCandidateService.GetEvidenceAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal async Task<IReadOnlyList<CouncilLearningEvidence>> GetRelatedEvidenceAsync(CouncilLearningCandidate candidate,
        CancellationToken token)
    {
        try
        {
            if (!Enabled) return [];
            await using var db = await database.CreateDbContextAsync(token).ConfigureAwait(false);
            var runs = candidate.Evidence.Select(item => item.RunId).Distinct().ToArray();
            return await db.CouncilLearningEvidence.AsNoTracking().Where(item => runs.Contains(item.RunId) &&
                item.CandidateId != candidate.Id && item.EvidenceKind != "RunConsent")
                .OrderByDescending(item => item.ObservedUtc).ThenBy(item => item.Id).ToListAsync(token).ConfigureAwait(false);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("CouncilLearningCandidateService.GetRelatedEvidenceAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Only objective failures form a candidate. Its triage follows the exact set of failure identities.</summary>
    public async Task<IReadOnlyList<CouncilLearningCandidate>> GetCandidatesAsync(CancellationToken token = default)
    {
        try
        {
            if (!Enabled) return [];
            await using var db = await database.CreateDbContextAsync(token).ConfigureAwait(false);
            var receipts = await db.CouncilLearningEvidence.AsNoTracking()
                .Where(item => db.CouncilLearningEvidence.Any(failure => failure.CandidateId == item.CandidateId && failure.Passed == false))
                .OrderByDescending(item => item.ObservedUtc).ThenBy(item => item.Id).ToListAsync(token).ConfigureAwait(false);
            var history = await db.CouncilLearningDecisions.AsNoTracking().OrderByDescending(item => item.Id)
                .ToListAsync(token).ConfigureAwait(false);
            var latest = history.GroupBy(item => (item.CandidateId, item.EvidenceVersion)).ToDictionary(group => group.Key, group => group.First());
            var now = DateTime.UtcNow;
            return receipts.GroupBy(item => item.CandidateId).Select(group =>
            {
                var version = Hash(string.Join(',', group.Where(item => item.Passed == false).Select(item => item.Id).Order(StringComparer.Ordinal)));
                latest.TryGetValue((group.Key, version), out var decision);
                var state = decision is null || (decision.State == "Snoozed" && decision.RemindUtc <= now) ? "Open" : decision.State;
                return new CouncilLearningCandidate(group.Key, version, state, decision?.RemindUtc, group.ToList());
            }).ToList();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("CouncilLearningCandidateService.GetCandidatesAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Records triage against the displayed failures. Subsequent new failures reopen the group automatically.</summary>
    internal async Task DecideAsync(CouncilLearningCandidate candidate, string state, CancellationToken token = default)
    {
        try
        {
            if (!Enabled || state is not ("Reviewed" or "Dismissed" or "Snoozed" or "Open"))
                throw new InvalidOperationException("The selected candidate decision is unavailable.");
            await using var db = await database.CreateDbContextAsync(token).ConfigureAwait(false);
            var now = DateTime.UtcNow;
            db.CouncilLearningDecisions.Add(new CouncilLearningDecision { CandidateId = candidate.Id,
                EvidenceVersion = candidate.EvidenceVersion, State = state, DecidedUtc = now,
                RemindUtc = state == "Snoozed" ? now.AddHours(ReminderHours) : null });
            await db.SaveChangesAsync(token).ConfigureAwait(false);
            NotifyChanged();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("CouncilLearningCandidateService.DecideAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal void NotifyChanged()
    {
        try
        {
            foreach (Action observer in Changed?.GetInvocationList() ?? [])
            {
                try { observer(); }
                catch (Exception ex) { logger.LogWarning(ex, "Could not notify a Council learning view of new evidence."); }
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("CouncilLearningCandidateService.NotifyChanged failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
