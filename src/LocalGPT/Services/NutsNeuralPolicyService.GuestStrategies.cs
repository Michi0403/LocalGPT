using System.Security.Cryptography;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Services.NutsComparison;
using Microsoft.EntityFrameworkCore;

namespace LocalGPT.Services;

/// <summary>Selects strategies applicable to a sandbox guest.</summary>
public sealed partial class NutsNeuralPolicyService
{
    private const string GuestStrategies = "guest-revision-v1";
    private const string GuestStrategiesV2 = "guest-revision-v2";
    private const string GuestStrategiesV3 = "guest-revision-v3";

    private bool IsGuestStrategy(string? comparison)
    {
        try
        {
            return comparison is GuestStrategies or GuestStrategiesV2 or GuestStrategiesV3;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.IsGuestStrategy failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    // One permutation per family and repetition. No scores, output checks or task text influence the order.
    private string StrategySlot(Guid trialId, string family, int repetition, int index)
    {
        try
        {
            return Enum.GetNames<Strategy>().OrderBy(arm => ranker.Hash(new { trialId, family, repetition, arm }), StringComparer.Ordinal)
            .ElementAt(index);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.StrategySlot failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private StrategyPlan BuildStrategyPlan(NutsPolicyTrial trial)
    {
        try
        {
            var spec = trial.Specification;
            var manifest = trial.Manifest;
            var conditions = ranker.Hash(new
            {
                Protocol = spec.Comparison, manifest.ConditionsSha256, spec.SandboxProviderId, spec.LanguageKey, spec.Runtime,
                spec.SourceSelection, spec.StrategyMaxMilliseconds, Actions = 4, Allocation = "sha256-block-v1"
            });
            if (spec.Comparison == GuestStrategiesV3)
                conditions = ranker.Hash(new { Conditions = conditions, spec.StrategyAuthorAssignments });
            string Policy(string role, int attempts) => ranker.Hash(new { Protocol = spec.Comparison, role, attempts });
            return new(1, manifest.Id, manifest.FrozenAtUtc, conditions, Policy(Baseline, 1), Policy(Baseline, 2),
                Policy(manifest.CandidateRevision, 2), 4, spec.StrategyMaxMilliseconds!.Value, manifest.MinimumGain, manifest.Repetitions,
                spec.Families.Select(x => new StrategyFamily(x.Id, x.PromptSha256, ranker.Hash(new
                {
                    spec.SandboxProviderId, spec.LanguageKey, spec.Runtime, x.ExpectedOutputSha256,
                    SessionSandboxRunSnapshot.StdoutEvaluatorRevision, SessionSandboxRunSnapshot.TypedOutcomeEvaluatorRevision
                }), x.NegativeControl)).ToArray());
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.BuildStrategyPlan failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private string PinStrategies(NutsPolicyTrial trial)
    {
        try
        {
            var evaluator = new StrategyComparison(diagnosticLogger, transfer);
            var bytes = JsonSerializer.SerializeToUtf8Bytes(BuildStrategyPlan(trial), evaluator.Json);
            var pin = Convert.ToHexStringLower(SHA256.HashData(bytes));
            evaluator.Evaluate(bytes, pin, []);
            return pin;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.PinStrategies failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    // Operational failures count against task delivery. They never become stdout training labels.
    private Delivery? GuestDelivery(NutsSandboxObservation effect)
    {
        try
        {
            if (VerifiedGrade(effect) is bool grade) return grade ? Delivery.Verified : Delivery.Incorrect;
            if (effect.Passed.HasValue || effect.Binding.Launch is not { } launch || effect.CompletedUtc is not { } end ||
                end < launch.StartedUtc || effect.RuntimeIdentity is not { } runtime || string.IsNullOrWhiteSpace(runtime.ProtocolVersion) ||
                !ranker.IsDigest(runtime.GuestImageSha256) || !ranker.IsDigest(runtime.LauncherSha256) ||
                effect.EvaluatorRevision != SessionSandboxRunSnapshot.StdoutEvaluatorRevision ||
                effect.OutcomeEvaluatorRevision != SessionSandboxRunSnapshot.TypedOutcomeEvaluatorRevision) return null;
            return effect.Outcome switch
            {
                SessionSandboxOutcomeKind.TimedOut when effect.Status == "Timed out" => Delivery.TimedOut,
                SessionSandboxOutcomeKind.NonzeroExitUnclassified when effect.Status == "Failed" &&
                    effect.ExitCode.HasValue && effect.ExitCode != 0 => Delivery.Failed,
                SessionSandboxOutcomeKind.OutputTruncated or SessionSandboxOutcomeKind.OutputCaptureIncomplete
                    when effect.Status == "Completed" && effect.ExitCode == 0 => Delivery.Failed,
                _ => null
            };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.GuestDelivery failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private sealed record GuestPath(Guid RunId, string Strategy, int Actions, long Milliseconds, string Delivery,
        Guid? OriginalId, Guid? RevisionId, Guid? AuthorCallId, string? DecisionSha256,
        Guid? CouncilTerminalId = null, string? PlanningFailure = null, int? PlanningAttempts = null,
        int? AuthorAssignments = null, int? AuthorAttempts = null, string? DraftSha256 = null);
    private sealed record StrategyAudit(GuestPath[] Paths, StrategyReceipt[] Receipts, int UnmatchedBlocks, int OverBudget);

    private StrategyAudit StrategyPaths(LocalGptMemoryDbContext db, string key, NutsPolicyTrial trial, GuestAudit audit,
        StrategyPlan plan, CancellationToken token)
    {
        try
        {
            var records = db.NutsNeuralRecords.AsNoTracking().Where(x => x.Scope == key &&
                (x.Kind == "guest-proposal" || x.Kind == "guest-proposal-end" || x.Kind == "guest-revision" ||
                 x.Kind == "guest-proof" && x.Key.StartsWith("guest-proof:guest-"))).ToDictionary(x => x.Key);
            T? Protected<T>(string kind, Guid id) where T : class =>
                records.TryGetValue(kind + ":" + id, out var row) && row.Kind == kind && Issued(db, row, records) ? Read<T>(row) : null;

            var families = plan.Families.ToDictionary(x => x.Id);
            var paths = new List<GuestPath>();
            var receipts = new List<StrategyReceipt>();
            var unmatched = 0;
            var overBudget = 0;
            var authorCalls = new HashSet<Guid>();
            foreach (var block in audit.Choices.GroupBy(x => (x.Family, x.Repetition)))
            {
                token.ThrowIfCancellationRequested();
                var members = block.ToArray();
                var inputs = members.Select(x => audit.PlanningInputs.GetValueOrDefault(x.RunId)).ToArray();
                var matched = members.Length == 3 && inputs.All(x => x != null) &&
                    inputs.All(x => EqualDigest(x!.InputSha256, inputs[0]!.InputSha256) &&
                        EqualDigest(x.OtherRolesSha256, inputs[0]!.OtherRolesSha256));
                if (!matched) unmatched++;
                for (var index = 0; index < members.Length; index++)
                {
                    var choice = members[index];
                    var stop = audit.PlanningStops.GetValueOrDefault(choice.RunId);
                    var first = audit.Receipts.GetValueOrDefault(choice.RunId);
                    if (choice.Family == null || !families.TryGetValue(choice.Family, out var family) || index >= 3 ||
                        choice.Repetition < 1 || choice.Repetition > plan.Repetitions || choice.StartedUtc <= plan.FrozenAtUtc ||
                        choice.StrategyArm != StrategySlot(plan.TrialId, choice.Family, choice.Repetition, index) ||
                        !Enum.TryParse<Strategy>(choice.StrategyArm, out var arm) || choice.Candidate != (arm == Strategy.Learned) ||
                        choice.Revision != (choice.Candidate ? trial.Manifest.CandidateRevision : Baseline) ||
                        (first == null) == (stop == null))
                    {
                        paths.Add(new(choice.RunId, choice.StrategyArm ?? "", 0, 0, "Unmeasured", null, null, null, null));
                        continue;
                    }
                    var original = first?.Binding.GuestRunId;
                    var outcome = stop?.Failure switch
                    {
                        SourcePlanningFailure.ManifestExhausted or SourcePlanningFailure.AuthorExhausted => Delivery.Exhausted,
                        SourcePlanningFailure.PlannerTimedOut => Delivery.TimedOut,
                        SourcePlanningFailure.PlannerFailed => Delivery.Failed,
                        _ => GuestDelivery(first!)!.Value
                    };
                    var finish = stop?.CompletedUtc ?? first!.CompletedUtc!.Value;
                    var actions = first == null ? 1 : 2; // The Council is one action, even when its planner retried.
                    Guid? revisionId = null, authorCall = null;
                    if (first != null && original is Guid initial && arm != Strategy.Ordinary && outcome == Delivery.Incorrect)
                    {
                        outcome = Delivery.Unmeasured;
                        if (Protected<GuestProposal>("guest-proposal", initial) is { } proposal &&
                            proposal.Scope == key && proposal.TrialId == plan.TrialId && proposal.RunId == choice.RunId &&
                            proposal.OriginalId == original && proposal.OriginalReceiptSha256 == ranker.Hash(first) &&
                            proposal.StartedUtc >= finish && authorCalls.Add(proposal.AuthorCallId))
                        {
                            actions++;
                            authorCall = proposal.AuthorCallId;
                            finish = proposal.StartedUtc;
                            if (Protected<GuestProposalEnd>("guest-proposal-end", initial) is { } end &&
                                end.AuthorCallId == authorCall && end.CompletedUtc >= finish)
                            {
                                finish = end.CompletedUtc;
                                if (!end.Cancelled && end.Evidence == null) outcome = Delivery.Failed;
                                else if (!end.Cancelled && end.Evidence != null &&
                                    Protected<GuestRevisionResult>("guest-revision", initial) is { } revised &&
                                    revised.OriginalId == original && revised.Evidence == end.Evidence &&
                                    revised.Measurement.Binding.Launch?.StartedUtc >= finish &&
                                    revised.Measurement.RuntimeIdentity == first.RuntimeIdentity &&
                                    GuestDelivery(revised.Measurement) is { } second)
                                {
                                    actions++;
                                    revisionId = revised.Measurement.Binding.GuestRunId;
                                    finish = revised.Measurement.CompletedUtc!.Value;
                                    outcome = second;
                                }
                            }
                        }
                    }
                    // Compare the selected model and the contingent action, never the arm name or whether it happened to fail.
                    var decision = ranker.Hash(new { Route = choice.Selected.Single(), ReviseOnMismatch = arm != Strategy.Ordinary });
                    var elapsed = (long)Math.Ceiling((finish - choice.StartedUtc).TotalMilliseconds);
                    var late = elapsed < 0 || elapsed > plan.MaxMilliseconds;
                    if (late) overBudget++;
                    if (!matched || late) outcome = Delivery.Unmeasured;
                    paths.Add(new(choice.RunId, choice.StrategyArm, actions, elapsed, outcome.ToString(), original, revisionId, authorCall,
                        decision, stop?.Id, stop?.Failure.ToString(), stop?.Attempts,
                        stop?.Draft?.Assignments, stop?.Draft?.AuthorAttempts, stop?.Draft?.ReviewSha256));
                    if (!late)
                        receipts.Add(new(trial.StrategyPlanSha256!, family.Id, choice.Repetition, arm, choice.RunId,
                            revisionId ?? original ?? stop!.Id, choice.StartedUtc, plan.ConditionsSha256, choice.PromptSha256, family.VerifierSha256,
                            plan.Policy(arm), decision, actions, (int)elapsed, outcome));
                }
            }
            return new(paths.ToArray(), receipts.ToArray(), unmatched, overBudget);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.StrategyPaths failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private object AssessStrategies(LocalGptMemoryDbContext db, string key, NutsPolicyTrial trial, GuestAudit audit, CancellationToken token)
    {
        try
        {
            if (!audit.ContractCurrent || trial.StrategyPlanSha256 == null)
                throw new InvalidOperationException("The approved strategy contract cannot be verified.");
            var evaluator = new StrategyComparison(diagnosticLogger, transfer);
            var plan = BuildStrategyPlan(trial);
            var joined = StrategyPaths(db, key, trial, audit, plan, token);
            StrategyReport report;
            try
            {
                report = evaluator.Evaluate(JsonSerializer.SerializeToUtf8Bytes(plan, evaluator.Json), trial.StrategyPlanSha256, joined.Receipts);
            }
            catch (InvalidDataException)
            {
                throw new InvalidOperationException("The protected allocation and measured strategy receipts do not agree.");
            }
            if (report.MeetsThresholds && (audit.Choices.Length != trial.PlannedRuns || joined.UnmatchedBlocks != 0 ||
                joined.OverBudget != 0 || audit.UnmatchedRecords != 0))
                throw new InvalidOperationException("Additional or unmatched strategy records prevent assessment.");
            return new
            {
                TrialId = trial.Manifest.Id, trial.StrategyPlanSha256, Activated = false,
                StrategyEvidenceSha256 = evaluator.EvidencePin(trial.StrategyPlanSha256, joined.Receipts),
                audit.RuntimeChanged, audit.UnmatchedRecords, joined.UnmatchedBlocks, joined.OverBudget,
                RecordedActions = joined.Paths.Sum(x => (long)x.Actions), RecordedMilliseconds = joined.Paths.Sum(x => x.Milliseconds),
                FirstMeasurements = audit.Receipts.Count, CouncilFailures = audit.PlanningStops.Count,
                ExhaustedDrafts = audit.PlanningStops.Values.Count(x => x.Draft != null),
                ReviewedRevisions = joined.Paths.Count(x => x.RevisionId.HasValue),
                StrategyEvaluation = JsonSerializer.SerializeToElement(report, evaluator.Json)
            };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.AssessStrategies failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private object InspectStrategies(LocalGptMemoryDbContext db, string key, NutsPolicyTrial trial, GuestAudit audit, int page, CancellationToken token)
    {
        try
        {
            var plan = BuildStrategyPlan(trial);
            var joined = StrategyPaths(db, key, trial, audit, plan, token);
            var evaluator = new StrategyComparison(diagnosticLogger, transfer);
            return new
            {
                plan.OrdinarySha256, plan.FixedSha256, plan.LearnedSha256, plan.ConditionsSha256, plan.MaxActions,
                joined.UnmatchedBlocks, joined.OverBudget, Paths = joined.Paths.Skip(page * 50).Take(50),
                ReceiptCount = joined.Receipts.Length,
                Export = audit.ContractCurrent && trial.StrategyPlanSha256 != null
                    ? JsonSerializer.SerializeToElement(evaluator.Export(plan, trial.StrategyPlanSha256, joined.Receipts, page), evaluator.Json)
                    : (JsonElement?)null
            };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.InspectStrategies failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
