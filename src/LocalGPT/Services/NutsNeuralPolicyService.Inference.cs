using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using Microsoft.EntityFrameworkCore;

namespace LocalGPT.Services;

public sealed partial class NutsNeuralPolicyService
{
    private readonly CheckedGuestProtocol guestProtocol = new(diagnosticLogger);

    internal (IReadOnlyList<string> Models, string Reason) Select(MultiModelCouncilRequest request,
        MultiModelCouncilResult result, OrganicCouncilTeamDefinition team, string role,
        IReadOnlyList<string> pool, IReadOnlyList<string> baseline)
    {
        try
        {
            if (!learning.Enabled || !request.IncludeMemory || !request.SaveToMemory || request.GoalRecoveryCompactContext ||
                team.PreferredCapabilities.Contains(CouncilContextCapabilities.RoleIsolated, StringComparer.OrdinalIgnoreCase))
                return (baseline, $"NUTS {role}: deterministic selection under the current memory policy.");
            if (baseline.Count != 1)
                return (baseline, $"NUTS {role}: the qualified selection scope requires one role member.");
            var catalog = request.ModelSelections.Where(x => x.IsReachable && !string.IsNullOrWhiteSpace(x.RevisionDigest))
                .ToDictionary(x => x.SelectionKey, StringComparer.Ordinal);
            if (pool.Any(x => !catalog.ContainsKey(x)) || catalog.Count != request.ModelSelections.Count)
                return (baseline, $"NUTS {role}: deterministic selection because a route has no current revision.");
            var routes = pool.Order(StringComparer.Ordinal).Select(x => new NutsRouteRevision(x, catalog[x].RevisionDigest)).ToArray();
            var singleTurnChat = request.SingleTurnChat.HasValue;
            if (request.SingleTurnChat is { } original && (original.Goal != request.GoalText ||
                original.Prompt != request.Prompt || request.AttachedWorkspaceNames is not { Count: 0 }))
                return (baseline, $"NUTS {role}: the original single-turn chat request changed.");
            var conditions = ranker.Hash(new
            {
                Schema = 2, Application = typeof(NutsNeuralPolicyService).Module.ModuleVersionId, Team = team, Role = role, singleTurnChat,
                Routes = routes, Participants = request.ModelSelections.Select(x => new NutsRouteRevision(x.SelectionKey, x.RevisionDigest)),
                request.MaxRounds, request.MaxOutputTokens, request.MaxParallelModels, request.MaxContextTokens,
                request.ModelTimeoutSeconds, request.ResourceLoadPercent, request.AllowParallelHardwareRoads,
                request.ModelRoutes, request.OllamaKeepAlive, request.OllamaNumGpu, request.UseChangeReviewWorkflow,
                request.ProjectId, request.ProjectRevisionId, request.ProjectTopicId, request.UseOrganicCouncilWorkflow,
                request.ModelPresetId, request.HardwarePerformancePresetId, request.CouncilLeaderModelName,
                request.RequestedOrganicCapabilities, request.ExternalProjectContextJson, request.AttachedWorkspaceNames,
                request.FollowOnTeamLineage, request.PrecomputedGoalPlan, request.KeyaccountReviewEnabled,
                request.KeyaccountContinuationLimit, request.KeyaccountExpectedArtifacts, request.GenerateImplementationArtifact
            });
            var prompt = learning.ComputePromptSha256(string.IsNullOrWhiteSpace(request.GoalText) ? request.Prompt : request.GoalText);
            if (!singleTurnChat && !string.IsNullOrWhiteSpace(request.Prompt) && !EqualDigest(prompt, learning.ComputePromptSha256(request.Prompt)))
                return (baseline, $"NUTS {role}: the prompt and goal name different tasks.");
            var scope = ScopeKey(team.Key, role, request.ProjectId, request.ProjectRevisionId);
            var selectionKey = $"selection:{result.RunId}:{scope}";
            using var db = database.CreateDbContext();
            using var transaction = db.Database.BeginTransaction();
            var existing = db.NutsNeuralRecords.AsNoTracking().SingleOrDefault(x => x.Key == selectionKey);
            if (existing != null)
            {
                var replay = Read<NutsPolicySelection>(existing);
                if (existing.Kind != "selection" || existing.Scope != scope || replay.RunId != result.RunId ||
                    replay.ConditionsSha256 != conditions || !EqualDigest(replay.PromptSha256, prompt) ||
                    !ConsistentRoleChoice(replay) || !replay.Baseline.SequenceEqual(baseline) ||
                    !replay.Eligible.SequenceEqual(routes))
                    throw new InvalidOperationException("The same Council run attempted to change its frozen role choice.");
                result.RouteNeutralRoles.Add(role);
                return Describe(role, replay);
            }

            var selected = baseline;
            var revision = Baseline;
            Guid? trialId = null;
            string? family = null;
            string? arm = null;
            var reason = "No active trial or qualified policy";
            var candidate = false;
            int repetition = 0;
            IReadOnlyDictionary<string, double> scores = new Dictionary<string, double>();
            var record = Latest(db, scope, "decision");
            if (record != null && !Issued(db, record))
                reason = "The policy decision cannot be verified in this profile";
            else if (record != null)
            {
                var state = Read<NutsPolicyDecision>(record);
                reason = state.Action == "rollback" ? "Rolled back" : "Changed execution conditions";
                if (EqualDigest(state.ConditionsSha256, conditions) && state.Action is "activate" or "freeze")
                {
                    var trial = Read<NutsPolicyTrial>(db.NutsNeuralRecords.Single(x => x.Key == "trial:" + state.TrialId));
                    var policy = LoadPolicy(db, trial.Manifest.CandidateRevision);
                    reason = "Training source or eligible route revisions changed";
                    if (state.TrialId == trial.Manifest.Id && ApprovedContract(db, scope, state.TrialId, ranker.Hash(trial)) &&
                        routes.Length == policy.Routes.Count && routes.ToHashSet().SetEquals(policy.Routes) && CurrentProvenance(db, policy))
                    {
                        if (state.Action == "activate")
                        {
                            reason = "Qualification evidence changed or is incomplete";
                            if (!IsGuestStrategy(trial.Specification.Comparison) && state.Policy == trial.Manifest.CandidateRevision &&
                                ranker.IsDigest(state.EvidenceSha256) &&
                                AuditTrial(db, scope, trial, policy, CancellationToken.None).EvidenceSha256 == state.EvidenceSha256)
                            {
                                revision = state.Policy;
                                reason = "Qualified policy active";
                            }
                        }
                        else
                        {
                            reason = "Task outside the open trial or repetitions complete";
                            var frozen = trial.Manifest.Families.SingleOrDefault(x => EqualDigest(x.PromptSha256, prompt));
                            if (frozen != null)
                            {
                                var allocated = Records<NutsPolicySelection>(db, "selection", scope)
                                    .Count(x => x.TrialId == state.TrialId && x.Family == frozen.Id);
                                var perBlock = IsGuestStrategy(trial.Specification.Comparison) ? 3 : 2;
                                if (allocated < perBlock * trial.Manifest.Repetitions)
                                {
                                    trialId = state.TrialId;
                                    family = frozen.Id;
                                    repetition = allocated / perBlock + 1;
                                    if (perBlock == 3)
                                    {
                                        arm = StrategySlot(state.TrialId, frozen.Id, repetition, allocated % perBlock);
                                        candidate = arm == "Learned";
                                    }
                                    else
                                    {
                                        var firstCandidate = Convert.ToInt32(ranker.Hash(new { state.TrialId, frozen.Id, repetition })[..2], 16) % 2 == 0;
                                        candidate = allocated % 2 == 0 ? firstCandidate : !firstCandidate;
                                    }
                                    if (candidate) revision = trial.Manifest.CandidateRevision;
                                    reason = arm != null ? $"Assigned {arm} strategy" : candidate ? "Assigned candidate arm" : "Assigned baseline arm";
                                }
                            }
                        }
                        if (revision != Baseline)
                        {
                            scores = ranker.Score(policy, routes);
                            selected = [HighestScoringRoute(scores)];
                        }
                    }
                }
            }
            var choice = new NutsPolicySelection(result.RunId, DateTimeOffset.UtcNow, conditions, prompt, revision,
                selected.Select(x => new NutsRouteRevision(x, catalog[x].RevisionDigest)).ToArray(), baseline, scores,
                trialId, family, repetition, candidate, routes, reason)
            {
                StrategyArm = arm,
                TrainingPlanId = trialId is null && revision == Baseline
                    ? Records<NutsGuestTrainingPlan>(db, "guest-training-plan", scope).SingleOrDefault(plan =>
                        EqualDigest(plan.Specification.ConditionsSha256, conditions) &&
                        plan.Specification.Families.Any(item => EqualDigest(item.PromptSha256, prompt)))?.Id
                    : null
            };
            Append(db, selectionKey, scope, "selection", choice);
            db.SaveChanges();
            transaction.Commit();
            result.RouteNeutralRoles.Add(role);
            return Describe(role, choice);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.Select failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private string HighestScoringRoute(IReadOnlyDictionary<string, double> scores)
    {
        try
        {
            return scores.OrderByDescending(x => x.Value).ThenBy(x => x.Key, StringComparer.Ordinal).First().Key;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.HighestScoringRoute failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    // The conditions digest describes the request. The stored winner and candidate revisions are separate fields.
    private bool ConsistentRoleChoice(NutsPolicySelection choice)
    {
        try
        {
            if (choice.Selected is not [{ } selected] || choice.Baseline is not [{ } baseline] ||
                choice.Eligible is not { Count: > 0 } eligible || choice.Scores is not { } scores ||
                !ranker.IsDigest(choice.ConditionsSha256)) return false;
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var route in eligible)
                if (route is null || string.IsNullOrWhiteSpace(route.RouteKey) ||
                    string.IsNullOrWhiteSpace(route.ModelRevision) || !keys.Add(route.RouteKey)) return false;
            if (!keys.Contains(baseline) || !eligible.Contains(selected)) return false;
            if (choice.Revision == Baseline)
                return scores.Count == 0 && selected.RouteKey == baseline;
            return ranker.IsDigest(choice.Revision) && keys.SetEquals(scores.Keys) &&
                scores.Values.All(double.IsFinite) && selected.RouteKey == HighestScoringRoute(scores);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.ConsistentRoleChoice failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private (IReadOnlyList<string> Models, string Reason) Describe(string role, NutsPolicySelection choice)
    {
        try
        {
            var scores = string.Join(", ", choice.Scores.Select(x => $"{x.Key}={x.Value:G5}"));
            var trial = choice.TrialId.HasValue ? $", trial {choice.TrialId}, family {choice.Family}, repetition {choice.Repetition}" : "";
            var prediction = scores.Length > 0 ? $", predicted pass probabilities {scores}" : "";
            return (choice.Selected.Select(x => x.RouteKey).ToArray(),
                $"NUTS {role}: {choice.Reason}, {choice.Revision}, conditions {choice.ConditionsSha256}{trial}{prediction}.");
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.Describe failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal void ObservePlanningInput(MultiModelCouncilRequest request, MultiModelCouncilResult result, string team,
        string role, MultiModelCouncilStep step, IReadOnlyDictionary<string, CouncilRoleRuntimeAssignment> assignments,
        long authorLimit)
    {
        try
        {
            if (!learning.Enabled || !request.IncludeMemory || !request.SaveToMemory || !result.RouteNeutralRoles.Contains(role)) return;
            var failure = step.PlanningTransportFailure;
            var route = failure?.Route ?? step.ExecutionRoute;
            var input = failure?.InputSha256;
            if (failure == null && step.ProjectContext?.OllamaResponses.Where(x => x.Status is >= 200 and < 300)
                .ToArray() is [{ InputConditionsSha256: var transmitted }]) input = transmitted;
            if (route == null || !ranker.IsDigest(input)) return;
            var scope = ScopeKey(team, role, request.ProjectId, request.ProjectRevisionId);
            using var db = database.CreateDbContext();
            using var transaction = db.Database.BeginTransaction();
            var row = db.NutsNeuralRecords.AsNoTracking().SingleOrDefault(x => x.Key == $"selection:{result.RunId}:{scope}");
            if (row == null) return;
            var choice = Read<NutsPolicySelection>(row);
            if (choice.TrialId is not Guid trialId || choice.Selected.Single() != route) return;
            var trial = Read<NutsPolicyTrial>(db.NutsNeuralRecords.Single(x => x.Key == "trial:" + trialId));
            var comparison = trial.Specification.Comparison;
            if (comparison != PlannerComparison && !IsGuestStrategy(comparison)) return;
            if (comparison == GuestStrategiesV3 && trial.Specification.StrategyAuthorAssignments != authorLimit) return;
            var terminalScoring = comparison is GuestStrategiesV2 or GuestStrategiesV3;
            if (failure != null && !terminalScoring) return;
            if (terminalScoring && step.PlanningRetry is { } retry)
            {
                // The recovery instruction and resource limits differ from the first planning request.
                if (retry.InitialFailure is not { } initial || initial.Route != route || !ranker.IsDigest(initial.InputSha256)) return;
                input = initial.InputSha256;
            }
            var key = "planning-input:" + choice.RunId;
            if (db.NutsNeuralRecords.Any(x => x.Key == key)) return;
            var otherRoles = ranker.Hash(assignments.Where(x => !x.Key.Equals(role, StringComparison.OrdinalIgnoreCase))
                .OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => new { Role = x.Key, x.Value.AiParticipants }));
            Append(db, key, scope, "planning-input", new NutsPlanningInput(choice.RunId, trialId, input!, otherRoles)
                { AuthorAssignments = trial.Specification.StrategyAuthorAssignments });
            db.SaveChanges();
            transaction.Commit();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.ObservePlanningInput failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Called only by the live sandbox issuer on queue and terminal transitions, never from imported history or a DX payload.</summary>
    internal void ObserveSandbox(SessionSandboxRunSnapshot guest)
    {
        try
        {
            // A reviewed revision cannot stand in for the trial's original committed source.
            if (guest.GuestExecution?.Previous is not null)
            {
                if (learning.Enabled && guest.CompletedUtc.HasValue) ObserveStrategyRevision(guest);
                return;
            }
            if (guest.RunId == Guid.Empty || guest.SessionId == Guid.Empty) return;
            if (!learning.Enabled || guest.OutputEvaluatorRevision != SessionSandboxRunSnapshot.StdoutEvaluatorRevision ||
                !ranker.IsDigest(guest.ExpectedOutputSha256) || !ranker.IsDigest(guest.SourceSha256)) return;
            if (guest.ProviderId == "hyperlight-unikraft" &&
                (guest.GuestExecution is not { } execution || execution.Decision != guestProtocol.DecideGuest(guest) ||
                 execution.Attempt != guestProtocol.GuestAttempt(guest, guest.RunId))) return;
            var launch = new NutsGuestLaunch(guest.ProjectId, guest.ProviderId, guest.LanguageKey, guest.Runtime,
                guest.StartedUtc, guest.GuestExecution?.Decision.Contract.InputSha256);
            using var db = database.CreateDbContext();
            using var transaction = db.Database.BeginTransaction();
            if (guest.Status == "Queued")
            {
                var prefix = $"selection:{guest.SessionId}:";
                var selections = db.NutsNeuralRecords.AsNoTracking().Where(x => x.Kind == "selection" && x.Key.StartsWith(prefix))
                    .ToArray().Select(x => (x.Scope, Choice: Read<NutsPolicySelection>(x))).Where(x => x.Choice.GuestExperimentId != null).ToArray();
                if (selections.Length != 1) return;
                var (scope, selection) = selections[0];
                var contract = ResolveGuestContract(db, scope, selection);
                if (contract is null || guest.StartedUtc <= selection.StartedUtc ||
                    guest.ProviderId != contract.ProviderId || guest.Runtime != contract.Runtime ||
                    guest.LanguageKey != contract.LanguageKey || !EqualDigest(contract.ExpectedSha256, guest.ExpectedOutputSha256)) return;
                var origin = contract.Scope;
                var experiment = selection.GuestExperimentId!.Value;
                var draftRecord = db.NutsNeuralRecords.AsNoTracking().SingleOrDefault(x => x.Scope == scope && x.Key == "draft-project:" + selection.RunId);
                var draft = draftRecord == null ? null : Read<NutsDraftProjectBinding>(draftRecord);
                if (draft != null && (draft.ExperimentId != experiment || draft.CouncilRunId != selection.RunId ||
                    draft.OriginProjectId != origin.ProjectId || draft.OriginRevisionId != origin.ProjectRevisionId)) return;
                var outputProject = draft?.OutputProjectId ?? origin.ProjectId;
                var outputRevision = draft?.OutputRevisionId ?? origin.ProjectRevisionId;
                if (guest.ProjectId != outputProject) return;
                var commits = CommittedSources(db, selection, origin, outputProject, outputRevision);
                NutsTerminalSource? terminal = null;
                if (contract.SourceSelection == TerminalDraftSource)
                {
                    terminal = ReadTerminalDraftSource(db, scope, selection.RunId);
                    if (terminal is null || terminal.ProjectId != outputProject || terminal.ProjectRevisionId != outputRevision ||
                        terminal.SealedUtc >= guest.StartedUtc || !EqualDigest(terminal.SourceSha256, guest.SourceSha256)) return;
                    commits = commits.Where(x => x.Id == terminal.SourceReceiptId);
                }
                // The original contract requires one committed source. The terminal contract requires one sealed receipt.
                if (commits.ToArray() is not [var commit] || !EqualDigest(commit.PromptSha256, selection.PromptSha256) ||
                    !ranker.IsDigest(commit.ExecutionConditionsSha256) || !EqualDigest(commit.RelatedSourceSha256, guest.SourceSha256) ||
                    commit.ObservedUtc < selection.StartedUtc.UtcDateTime || commit.ObservedUtc > guest.StartedUtc.UtcDateTime) return;
                var key = "claim:" + selection.RunId;
                if (db.NutsNeuralRecords.Any(x => x.Key == key || x.Key == "council-terminal:" + selection.RunId ||
                    x.Key == "guest-proof:council-terminal:" + selection.RunId)) return;
                Append(db, key, scope, "claim", new NutsSandboxBinding(guest.RunId, selection.RunId, experiment,
                    commit.Id, guest.SourceSha256, guest.ExpectedOutputSha256!, commit.ExecutionConditionsSha256!, draft)
                {
                    Launch = launch,
                    ProvenanceSha256 = GuestProvenance(selection, commit, draft, terminal, launch)
                });
            }
            else
            {
                var claim = db.NutsNeuralRecords.AsNoTracking().SingleOrDefault(x => x.Key == "claim:" + guest.SessionId);
                if (claim?.Kind != "claim" || !Issued(db, claim) || !guest.CompletedUtc.HasValue || guest.CompletedUtc < guest.StartedUtc) return;
                var binding = Read<NutsSandboxBinding>(claim);
                if (binding.CouncilRunId != guest.SessionId || binding.Launch != launch ||
                    binding.GuestRunId != guest.RunId || !EqualDigest(binding.SourceSha256, guest.SourceSha256) ||
                    !EqualDigest(binding.ExpectedOutputSha256, guest.ExpectedOutputSha256) ||
                    db.NutsNeuralRecords.Any(x => x.Key == "effect:" + guest.RunId)) return;
                var plan = FindGuestTrainingPlan(db, binding.ExperimentId);
                var observed = new NutsSandboxObservation(binding,
                    guest.ObservedOutputSha256, guest.OutputEvaluatorRevision!, guest.Status, guest.ExitCode, guest.OutputMatchesExpected)
                {
                    RuntimeIdentity = guest.RuntimeIdentity,
                    Outcome = guest.Outcome,
                    OutcomeEvaluatorRevision = guest.OutcomeEvaluatorRevision,
                    CompletedUtc = guest.CompletedUtc
                };
                Append(db, "effect:" + guest.RunId, claim.Scope, plan == null ? "effect" : "guest-training-effect", observed);
                if (plan != null && VerifiedGrade(observed) is bool passed)
                    AddGuestVerdict(db, plan, observed, guest.CompletedUtc.Value, passed);
            }
            db.SaveChanges();
            transaction.Commit();
            if (guest.OutputMatchesExpected.HasValue) learning.NotifyChanged();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.ObserveSandbox failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private sealed record GuestContract(NutsPolicyScope Scope, string ProviderId, string Runtime, string LanguageKey,
        string ExpectedSha256, string? SourceSelection);

    private GuestContract? ResolveGuestContract(LocalGptMemoryDbContext db, string scope, NutsPolicySelection selection)
    {
        try
        {
            if (selection.TrainingPlanId is Guid planId)
            {
                var plan = FindGuestTrainingPlan(db, planId);
                if (plan is null || selection.StartedUtc < plan.RegisteredUtc ||
                    !EqualDigest(selection.ConditionsSha256, plan.Specification.ConditionsSha256)) return null;
                var spec = plan.Specification;
                var family = spec.Families.Single(x => EqualDigest(x.PromptSha256, selection.PromptSha256));
                return new(plan.Scope, spec.SandboxProviderId, spec.Runtime, spec.LanguageKey, family.ExpectedOutputSha256, spec.SourceSelection);
            }

            var current = Latest(db, scope, "decision");
            if (current == null || Read<NutsPolicyDecision>(current) is not { Action: "freeze" } decision ||
                decision.TrialId != selection.TrialId) return null;
            var trial = Read<NutsPolicyTrial>(db.NutsNeuralRecords.Single(x => x.Key == "trial:" + decision.TrialId));
            var policy = LoadPolicy(db, trial.Manifest.CandidateRevision);
            var frozen = trial.Specification.Families.Single(x => x.Id == selection.Family);
            return new(policy.Scope, trial.Specification.SandboxProviderId, trial.Specification.Runtime,
                trial.Specification.LanguageKey, frozen.ExpectedOutputSha256, trial.Specification.SourceSelection);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.ResolveGuestContract failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
