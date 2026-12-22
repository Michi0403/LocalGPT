using System.Security.Cryptography;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace LocalGPT.Services;

/// <summary>Associates a guest revision with its evidence journal.</summary>
public sealed partial class NutsNeuralPolicyService
{
    private readonly IDataProtector guestProtector = protection.CreateProtector("LocalGPT.Nuts.GuestJournal.v1");

    // Keep the original payload format and the protection key outside the evidence database.
    // The unique journal key prevents a valid receipt from being attached to another run or scope.
    private string JournalDigest(NutsNeuralRecord row)
    {
        try
        {
            return ranker.Hash(new { row.Key, row.Scope, row.Kind, row.Payload });
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.JournalDigest failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private void SealGuestRecord(LocalGptMemoryDbContext db, NutsNeuralRecord row)
    {
        try
        {
            db.NutsNeuralRecords.Add(new()
        {
            Key = "guest-proof:" + row.Key, Scope = row.Scope, Kind = "guest-proof",
            Payload = guestProtector.Protect(JournalDigest(row))
        });
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.SealGuestRecord failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool Issued(LocalGptMemoryDbContext db, NutsNeuralRecord row,
        IReadOnlyDictionary<string, NutsNeuralRecord>? journal = null)
    {
        try
        {
            var key = "guest-proof:" + row.Key;
            var proof = journal == null ? db.NutsNeuralRecords.AsNoTracking().SingleOrDefault(x => x.Key == key)
                : journal.GetValueOrDefault(key);
            if (proof?.Kind != "guest-proof" || proof.Scope != row.Scope) return false;
            try { return guestProtector.Unprotect(proof.Payload) == JournalDigest(row); }
            catch (Exception ex) when (ex is CryptographicException or FormatException) { return false; }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.Issued failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    // Hash only the facts used at queue time. A later selection, source, project or seal cannot replace them.
    private string GuestProvenance(NutsPolicySelection choice, CouncilLearningEvidence commit, NutsDraftProjectBinding? draft,
        NutsTerminalSource? terminal, NutsGuestLaunch launch)
    {
        try
        {
            return ranker.Hash(new
    {
        Schema = 1, choice, draft, terminal, launch, commit.Id, commit.RunId, commit.ChatRunId, commit.TeamKey, commit.Role,
        commit.ProjectId, commit.ProjectRevisionId, commit.RouteKey, commit.ModelRevision, commit.Round, commit.Phase,
        commit.EvidenceKind, commit.Evaluator, commit.EvaluatorRevision, commit.PromptSha256, commit.SourceSha256,
        commit.RelatedSourceSha256, commit.RelatedRouteKey, commit.ExecutionConditionsSha256, commit.ObservedUtc.Ticks
    });
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.GuestProvenance failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool? VerifiedGrade(NutsSandboxObservation effect)
    {
        try
        {
            if (effect.Binding.Launch is not { } launch || effect.CompletedUtc is not { } end || end < launch.StartedUtc ||
                effect.Status != "Completed" || effect.ExitCode != 0 ||
                effect.EvaluatorRevision != SessionSandboxRunSnapshot.StdoutEvaluatorRevision ||
                effect.OutcomeEvaluatorRevision != SessionSandboxRunSnapshot.TypedOutcomeEvaluatorRevision ||
                effect.RuntimeIdentity is not { } runtime || string.IsNullOrWhiteSpace(runtime.ProtocolVersion) ||
                !ranker.IsDigest(runtime.GuestImageSha256) || !ranker.IsDigest(runtime.LauncherSha256) ||
                !ranker.IsDigest(effect.Binding.ExpectedOutputSha256) || !ranker.IsDigest(effect.ObservedOutputSha256)) return null;
            var matched = EqualDigest(effect.Binding.ExpectedOutputSha256, effect.ObservedOutputSha256);
            var outcome = matched ? SessionSandboxOutcomeKind.Verified : SessionSandboxOutcomeKind.OutputMismatch;
            return effect.Outcome == outcome && effect.Passed == matched ? matched : null;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.VerifiedGrade failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool MatchesSource(NutsPolicySelection choice, GuestContract contract, NutsSandboxBinding binding,
        CouncilLearningEvidence? commit, NutsDraftProjectBinding? draft, NutsTerminalSource? terminal)
    {
        try
        {
            if (choice.Selected is not [var route] || binding.Launch is not { } launch || commit is null ||
                choice.RunId != binding.CouncilRunId || choice.GuestExperimentId != binding.ExperimentId ||
                binding.GuestRunId == Guid.Empty || binding.DraftProject != draft || launch.StartedUtc <= choice.StartedUtc ||
                launch.ProviderId != contract.ProviderId || launch.LanguageKey != contract.LanguageKey || launch.Runtime != contract.Runtime ||
                launch.ProviderId == "hyperlight-unikraft" && !ranker.IsDigest(launch.CheckedContractSha256) ||
                !EqualDigest(binding.ExpectedOutputSha256, contract.ExpectedSha256)) return false;
            var scope = contract.Scope;
            var project = draft?.OutputProjectId ?? scope.ProjectId;
            var revision = draft?.OutputRevisionId ?? scope.ProjectRevisionId;
            if (draft != null && (draft.CouncilRunId != choice.RunId || draft.ExperimentId != binding.ExperimentId ||
                draft.OriginProjectId != scope.ProjectId || draft.OriginRevisionId != scope.ProjectRevisionId)) return false;
            if (contract.SourceSelection == TerminalDraftSource && (terminal is null || terminal.ReviewId != choice.RunId ||
                terminal.ProjectId != project || terminal.ProjectRevisionId != revision || terminal.SealedUtc >= launch.StartedUtc ||
                terminal.SourceReceiptId != commit.Id || !EqualDigest(terminal.SourceSha256, binding.SourceSha256))) return false;
            return launch.ProjectId == project && commit.ProjectId == project && commit.ProjectRevisionId == revision &&
                commit.RunId == choice.RunId && commit.Id == binding.SourceReceiptId &&
                commit.TeamKey == scope.TeamKey && commit.Role == scope.Role && commit.EvidenceKind == "CommittedSource" &&
                commit.Evaluator == "council.source.commit" && commit.EvaluatorRevision == "1" &&
                commit.RouteKey == route.RouteKey && commit.RelatedRouteKey == route.RouteKey && commit.ModelRevision == route.ModelRevision &&
                EqualDigest(commit.PromptSha256, choice.PromptSha256) && EqualDigest(commit.RelatedSourceSha256, binding.SourceSha256) &&
                EqualDigest(commit.ExecutionConditionsSha256, binding.InputConditionsSha256) &&
                GuestProvenance(choice, commit, draft, terminal, launch) == binding.ProvenanceSha256;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.MatchesSource failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool ApprovedContract(LocalGptMemoryDbContext db, string key, Guid id, string hash)
    {
        try
        {
            var row = db.NutsNeuralRecords.AsNoTracking().SingleOrDefault(x => x.Scope == key && x.Key == "operation:" + id && x.Kind == "approval");
            return row != null && Issued(db, row) && Read<ApprovedOperation>(row).Result.TryGetProperty("ContractSha256", out var digest) &&
                digest.GetString() == hash;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.ApprovedContract failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private sealed record GuestAudit(NutsPolicySelection[] Choices, Dictionary<Guid, NutsSandboxObservation> Receipts,
        Dictionary<Guid, NutsCouncilTerminal> PlanningStops, Dictionary<Guid, NutsPlanningInput> PlanningInputs,
        HashSet<string> InputDrift, bool ContractCurrent,
        int UnmatchedRecords, bool RuntimeChanged, string? EvidenceSha256);

    private GuestAudit AuditTrial(LocalGptMemoryDbContext db, string key, NutsPolicyTrial trial, NutsTrainedPolicy policy, CancellationToken token)
    {
        try
        {
            try { return JoinGuestRecords(db, key, trial, policy, token); }
            catch (Exception ex) when (ex is JsonException or InvalidDataException)
            {
                // Corrupt local evidence must not prevent configured routing or be counted as a failed guest.
                return new([], [], [], [], [], false, 1, false, null);
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.AuditTrial failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private GuestAudit JoinGuestRecords(LocalGptMemoryDbContext db, string key, NutsPolicyTrial trial, NutsTrainedPolicy policy, CancellationToken token)
    {
        try
        {
            var id = trial.Manifest.Id;
            var spec = trial.Specification;
            var contractHash = ranker.Hash(trial);
            var current = ApprovedContract(db, key, id, contractHash);
            var journal = db.NutsNeuralRecords.AsNoTracking().Where(x => x.Scope == key &&
                (x.Kind == "selection" || x.Kind == "claim" || x.Kind == "effect" || x.Kind == "planning-input" ||
                 x.Kind == "draft-project" || x.Kind == "terminal-source" || x.Kind == "guest-proof" ||
                 x.Kind == "council-terminal")).OrderBy(x => x.Sequence).ToArray();
            var rows = journal.ToDictionary(x => x.Key);
            T? Find<T>(string kind, Guid run) where T : class =>
                rows.TryGetValue(kind + ":" + run, out var row) && row.Kind == kind ? Read<T>(row) : null;

            var choices = journal.Where(x => x.Kind == "selection").Select(Read<NutsPolicySelection>).Where(x => x.TrialId == id).ToArray();
            var effects = journal.Where(x => x.Kind == "effect").Select(x => (Row: x, Receipt: Read<NutsSandboxObservation>(x)))
                .Where(x => (x.Receipt.Binding ?? throw new InvalidDataException("A guest result has no binding.")).ExperimentId == id)
                .ToLookup(x => x.Receipt.Binding.CouncilRunId);
            var claims = journal.Where(x => x.Kind == "claim").Select(x => (x.Key, Binding: Read<NutsSandboxBinding>(x)))
                .Where(x => x.Binding.ExperimentId == id).ToArray();
            var sources = new Dictionary<string, CouncilLearningEvidence>();
            foreach (var ids in claims.Select(x => x.Binding.SourceReceiptId).Distinct().Chunk(500))
            {
                token.ThrowIfCancellationRequested();
                foreach (var source in db.CouncilLearningEvidence.AsNoTracking().Where(x => ids.Contains(x.Id)))
                    sources.Add(source.Id, source);
            }
            var planner = spec.Comparison == PlannerComparison || IsGuestStrategy(spec.Comparison);
            var families = spec.Families.ToDictionary(x => x.Id);
            var runs = choices.Select(x => x.RunId).ToHashSet();
            var unmatched = claims.Count(x => x.Key != "claim:" + x.Binding.CouncilRunId || !runs.Contains(x.Binding.CouncilRunId)) +
                effects.Where(g => !runs.Contains(g.Key)).Sum(g => g.Count());
            var scores = ranker.Score(policy, policy.Routes);
            var winner = scores.OrderByDescending(x => x.Value).ThenBy(x => x.Key, StringComparer.Ordinal).First().Key;
            var planning = new Dictionary<Guid, NutsPlanningInput>();
            var receipts = new Dictionary<Guid, NutsSandboxObservation>();
            var stops = new Dictionary<Guid, NutsCouncilTerminal>();
            var terminalScoring = spec.Comparison is GuestStrategiesV2 or GuestStrategiesV3;
            var sourceStates = TerminalSources(db, runs.Where(run => terminalScoring && rows.ContainsKey("council-terminal:" + run)), token);
            var inputs = new Dictionary<string, string>();
            var drift = new HashSet<string>();
            foreach (var choice in choices)
            {
                token.ThrowIfCancellationRequested();
                var run = choice.RunId;
                var selectionKey = $"selection:{run}:{key}";
                if (!rows.TryGetValue(selectionKey, out var selection) || selection.Kind != "selection" || !Issued(db, selection, rows) ||
                    choice.Family is null || !families.TryGetValue(choice.Family, out var family) ||
                    choice.TrainingPlanId.HasValue || choice.Selected is not [var route] || choice.Baseline is not [var baseline] ||
                    !policy.Routes.Contains(route) || !policy.Routes.Any(x => x.RouteKey == baseline) ||
                    choice.Eligible.Count != policy.Routes.Count || !choice.Eligible.ToHashSet().SetEquals(policy.Routes) ||
                    route.RouteKey != (choice.Candidate ? winner : baseline) || !EqualDigest(family.PromptSha256, choice.PromptSha256) ||
                    !EqualDigest(spec.ConditionsSha256, choice.ConditionsSha256)) continue;

                if (planner && Find<NutsPlanningInput>("planning-input", run) is { } plan &&
                    plan.AuthorAssignments == spec.StrategyAuthorAssignments &&
                    plan.CouncilRunId == run && plan.TrialId == id && ranker.IsDigest(plan.InputSha256) && ranker.IsDigest(plan.OtherRolesSha256))
                    planning.TryAdd(run, plan);
                var terminalKey = "council-terminal:" + run;
                if (terminalScoring && (rows.ContainsKey(terminalKey) || rows.ContainsKey("guest-proof:" + terminalKey)))
                {
                    if (!current ||
                        rows.ContainsKey("terminal-source:" + run) || rows.ContainsKey("claim:" + run) || effects.Contains(run) ||
                        !planning.ContainsKey(run) || !rows.TryGetValue("planning-input:" + run, out var input) ||
                        !Issued(db, input, rows) || input.Sequence <= selection.Sequence ||
                        !rows.TryGetValue(terminalKey, out var stopped) || !Issued(db, stopped, rows) || stopped.Sequence <= input.Sequence ||
                        Find<NutsCouncilTerminal>("council-terminal", run) is not { Attempts: > 0 } stop ||
                        stop.Id == Guid.Empty || stop.CouncilRunId != run || stop.TrialId != id || !Enum.IsDefined(stop.Failure) ||
                        stop.PlanSha256 != trial.StrategyPlanSha256 || stop.SelectionSha256 != JournalDigest(selection) ||
                        stop.PlanningSha256 != JournalDigest(input) || stop.CompletedUtc <= choice.StartedUtc ||
                        !ValidTerminalSource(db, spec, stop, rows, sourceStates, input.Sequence, stopped.Sequence))
                        unmatched++;
                    else
                        stops.Add(run, stop);
                    continue;
                }
                if (effects[run].ToArray() is not [(var terminal, var effect)]) continue;
                var binding = effect.Binding;
                if (!planner && !inputs.TryAdd(choice.Family, binding.InputConditionsSha256) &&
                    !EqualDigest(inputs[choice.Family], binding.InputConditionsSha256)) drift.Add(choice.Family);
                var contract = new GuestContract(policy.Scope, spec.SandboxProviderId, spec.Runtime, spec.LanguageKey,
                    family.ExpectedOutputSha256, spec.SourceSelection);
                if (!current || Find<NutsSandboxBinding>("claim", run) != binding ||
                    terminal.Key != "effect:" + binding.GuestRunId || !Issued(db, terminal, rows) ||
                    !Issued(db, rows["claim:" + run], rows) ||
                    planner && planning.ContainsKey(run) && (!Issued(db, rows["planning-input:" + run], rows) ||
                        rows["planning-input:" + run].Sequence <= selection.Sequence ||
                        rows["planning-input:" + run].Sequence >= rows["claim:" + run].Sequence) ||
                    terminal.Sequence <= rows["claim:" + run].Sequence || rows["claim:" + run].Sequence <= selection.Sequence ||
                    (IsGuestStrategy(spec.Comparison) ? GuestDelivery(effect) == null : VerifiedGrade(effect) is null) ||
                    !MatchesSource(choice, contract, binding, sources.GetValueOrDefault(binding.SourceReceiptId),
                        Find<NutsDraftProjectBinding>("draft-project", run), Find<NutsTerminalSource>("terminal-source", run))) continue;
                receipts.TryAdd(run, effect);
            }
            var changed = receipts.Values.Select(x => x.RuntimeIdentity).Distinct().Skip(1).Any();
            if (changed || unmatched != 0)
            {
                receipts.Clear();
                stops.Clear();
            }
            var complete = current && !IsGuestStrategy(spec.Comparison) && choices.Length == trial.PlannedRuns && receipts.Count == choices.Length &&
                (!planner || planning.Count == choices.Length);
            // Keep the approved set exact across process restarts without serializing an entire trial into a single buffer.
            var stamp = complete ? ranker.Hash(new { contractHash, Rows = choices.Select(x =>
                ranker.Hash(new { Effect = receipts[x.RunId], Input = planning.GetValueOrDefault(x.RunId) })) }) : null;
            return new(choices, receipts, stops, planning, drift, current, unmatched, changed, stamp);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.JoinGuestRecords failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
