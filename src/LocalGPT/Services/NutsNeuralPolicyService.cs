using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace LocalGPT.Services;

/// <summary>Owns the append-only policy journal. Only the ordinary Council and live sandbox can issue observations.</summary>
public sealed partial class NutsNeuralPolicyService(ILogger<NutsNeuralPolicyService> diagnosticLogger, IDbContextFactory<LocalGptMemoryDbContext> database,
    CouncilLearningCandidateService learning, NutsNeuralRanker ranker, NutsTransferEvaluation transfer,
    IDataProtectionProvider protection)
{
    private const string Baseline = "deterministic-configured-role-v1";
    private const string PlannerComparison = "source-planning-input-v1";

    private string ScopeKey(string team, string role, Guid? project, Guid? revision)
    {
        try
        {
            return ranker.Hash(new { Team = team, Role = role, Project = project, Revision = revision });
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.ScopeKey failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private T Read<T>(NutsNeuralRecord record) where T : class
    {
        try
        {
            return JsonSerializer.Deserialize<T>(record.Payload) ?? throw new InvalidDataException("A policy journal entry is unreadable.");
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.Read failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private NutsNeuralRecord? Latest(LocalGptMemoryDbContext db, string scope, string kind)
    {
        try
        {
            return db.NutsNeuralRecords.AsNoTracking().Where(x => x.Scope == scope && x.Kind == kind)
            .OrderByDescending(x => x.Sequence).FirstOrDefault();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.Latest failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private void Append<T>(LocalGptMemoryDbContext db, string key, string scope, string kind, T payload)
    {
        try
        {
            var row = new NutsNeuralRecord { Key = key, Scope = scope, Kind = kind, Payload = JsonSerializer.Serialize(payload) };
            db.NutsNeuralRecords.Add(row);
            if (kind is "claim" or "effect" or "guest-training-effect" or "planning-input" or "decision" or
                "guest-proposal" or "guest-proposal-end" or "guest-revision" or "council-terminal" or "draft-project" or "workbook-reservation" ||
                payload is NutsPolicySelection { GuestExperimentId: not null } ||
                payload is ApprovedOperation approval && (approval.Result.TryGetProperty("ContractSha256", out _) ||
                    approval.Result.TryGetProperty("StrategyEvidenceSha256", out _)))
                SealGuestRecord(db, row);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.Append failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private NutsTrainedPolicy LoadPolicy(LocalGptMemoryDbContext db, string? revision)
    {
        try
        {
            if (!ranker.IsDigest(revision)) throw new InvalidOperationException("Supply the saved policy SHA-256.");
            var record = db.NutsNeuralRecords.AsNoTracking().SingleOrDefault(x => x.Key == "policy:" + revision)
                ?? throw new InvalidOperationException("The selected neural policy does not exist.");
            var policy = Read<NutsTrainedPolicy>(record);
            if (ranker.Hash(policy) != revision) throw new InvalidDataException("The policy content differs from its stored revision.");
            return policy;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.LoadPolicy failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool EqualDigest(string? first, string? second)
    {
        try
        {
            return !string.IsNullOrEmpty(first) &&
        string.Equals(first, second, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.EqualDigest failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool CurrentProvenance(LocalGptMemoryDbContext db, NutsTrainedPolicy policy)
    {
        try
        {
            var ids = policy.Examples.Select(x => x.EvidenceId).ToArray();
            var originals = db.CouncilLearningEvidence.AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionary(x => x.Id);
            return policy.Examples.All(x => originals.TryGetValue(x.EvidenceId, out var item) &&
                x.RunId == item.RunId && x.Route.RouteKey == item.RouteKey && x.Route.ModelRevision == item.ModelRevision &&
                x.EvidenceKind == item.EvidenceKind && x.Passed == item.Passed && EqualDigest(x.SourceSha256, item.SourceSha256) &&
                EqualDigest(x.PromptSha256, item.PromptSha256) && policy.Scope.Role == item.Role && policy.Scope.TeamKey == item.TeamKey &&
                (item.EvidenceKind != "StructuredResponse" || x.ReferenceInputSha256 == item.ExecutionConditionsSha256) &&
                policy.Scope.ProjectId == item.ProjectId && policy.Scope.ProjectRevisionId == item.ProjectRevisionId &&
                policy.Scope.Evaluator == item.Evaluator && policy.Scope.EvaluatorRevision == item.EvaluatorRevision &&
                (policy.Scope.Evaluator != CouncilLearningCandidateService.WorkbookBalanceEvaluator ||
                    ranker.IsDigest(x.WorkbookMovementsSha256) && EqualDigest(x.WorkbookMovementsSha256, item.RelatedSourceSha256)) &&
                (policy.Scope.Evaluator != GuestEvaluator || GuestTrainingFamily(db, policy.Scope, item) is { } family &&
                    family.Family.Id == x.Family && family.Family.Validation == x.Validation && family.SourceSelection == policy.SourceSelection));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.CurrentProvenance failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private IReadOnlyList<T> Records<T>(LocalGptMemoryDbContext db, string kind, string? scope = null) where T : class
    {
        try
        {
            return db.NutsNeuralRecords.AsNoTracking().Where(x => x.Kind == kind && (scope == null || x.Scope == scope))
            .OrderBy(x => x.Sequence).AsEnumerable().Select(Read<T>).ToArray();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.Records failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private sealed record ApprovedOperation(string InputDigest, JsonElement Result);

    private bool IsWorkbookProposal(NutsPolicyScope scope)
    {
        try
        {
            return scope.Evaluator is CouncilLearningCandidateService.WorkbookProposalEvaluator
            or CouncilLearningCandidateService.WorkbookCellsEvaluator
            or CouncilLearningCandidateService.WorkbookBalanceEvaluator;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.IsWorkbookProposal failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal Task<JsonElement> ApplyAsync(Guid operation, NutsApprovedPolicyCommand command, CancellationToken token)
    {
        try
        {
            return ApplyApprovedAsync(operation, command, null, token);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.ApplyAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<JsonElement> ApplyApprovedAsync(Guid operation, NutsApprovedPolicyCommand command,
        NutsWorkbookReservationRequest? reservation, CancellationToken token)
    {
        try
        {
            if (!learning.Enabled || operation == Guid.Empty)
                throw new InvalidOperationException("Enable Council learning and approve an exact operation in Human Collaboration.");
            await using var db = await database.CreateDbContextAsync(token).ConfigureAwait(false);
            // SQLite's immediate writer transaction serializes allocation, replay and activation with ordinary role resolution.
            await using var transaction = await db.Database.BeginTransactionAsync(token).ConfigureAwait(false);
            var inputDigest = reservation is null ? ranker.Hash(command) : ranker.Hash(new { command, reservation });
            var operationKey = "operation:" + operation;
            var prior = await db.NutsNeuralRecords.AsNoTracking().SingleOrDefaultAsync(x => x.Key == operationKey, token).ConfigureAwait(false);
            if (prior != null)
            {
                var replay = Read<ApprovedOperation>(prior);
                if (replay.InputDigest != inputDigest) throw new InvalidOperationException("This approval already identifies another action.");
                if (replay.Result.TryGetProperty("StrategyPlanSha256", out var pin) && pin.ValueKind == JsonValueKind.String &&
                    !Issued(db, prior)) throw new InvalidOperationException("This profile cannot verify the original strategy approval.");
                if (reservation is not null && !WorkbookReservations(db, token)
                    .Any(x => x.Operation == operation && x.Request.TrialId == reservation.TrialId))
                    throw new InvalidOperationException("This profile cannot verify the original workbook reservation.");
                return replay.Result;
            }
            var scope = command.Scope ?? throw new InvalidOperationException("Supply the exact policy scope.");
            ValidateScope(scope);
            if (IsWorkbookProposal(scope) && command.Action != "train" && reservation is null)
                throw new InvalidOperationException("Workbook proposal evidence supports candidate training. Qualification requires independent workbook delivery outcomes.");
            var key = ScopeKey(scope.TeamKey, scope.Role, scope.ProjectId, scope.ProjectRevisionId);
            object outcome = command.Action switch
            {
                "reserve-workbook" when reservation is not null =>
                    await RegisterWorkbookAsync(db, key, reservation, operation, token).ConfigureAwait(false),
                "register-guest-training" => RegisterGuestTraining(db, key, scope, command, operation),
                "train" => Train(db, key, scope, command, token),
                "freeze" => Freeze(db, key, scope, command, operation),
                "assess" or "activate" => Assess(db, key, scope, command, operation, token),
                "rollback" => Rollback(db, key, command, operation),
                _ => throw new InvalidOperationException("Unknown policy operation.")
            };
            var result = JsonSerializer.SerializeToElement(outcome);
            Append(db, operationKey, key, "approval", new ApprovedOperation(inputDigest, result));
            await db.SaveChangesAsync(token).ConfigureAwait(false);
            await transaction.CommitAsync(token).ConfigureAwait(false);
            return result;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.ApplyApprovedAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private void ValidateScope(NutsPolicyScope scope)
    {
        try
        {
            var workbook = IsWorkbookProposal(scope);
            var supportedEvaluator = scope.Evaluator == GuestEvaluator
                ? scope.EvaluatorRevision == SessionSandboxRunSnapshot.StdoutEvaluatorRevision
                : scope.EvaluatorRevision == "1" && (workbook || scope.Evaluator is "council.source-manifest.json" or CouncilLearningCandidateService.ManifestAdmissionEvaluator or "council.source-inspection.schema"
                    or "council.dx-call.schema" or "council.artifact-source-plan.schema" or "council.source-repair.schema"
                    or "council.source-file.schema");
            if (string.IsNullOrWhiteSpace(scope.TeamKey) || string.IsNullOrWhiteSpace(scope.Role) || !supportedEvaluator)
                throw new NutsDatasetValidationException("Select a versioned Council evaluator and exact team and role.");
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.ValidateScope failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private (List<NutsTrainingExample> Rows, string? SourceSelection) ResolveDataset(LocalGptMemoryDbContext db,
        NutsPolicyScope scope, IReadOnlyList<NutsDatasetSelection>? selections, NutsTrainingRecipe? recipe, CancellationToken token)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            if (selections is not { Count: >= 3 and <= 20000 } dataset || recipe is null ||
                dataset.Any(x => x == null || string.IsNullOrWhiteSpace(x.EvidenceId) || string.IsNullOrWhiteSpace(x.Family) || x.Family != x.Family.Trim()))
                throw new NutsDatasetValidationException("Supply a bounded dataset with a reviewed family and split for every source receipt.");
            var ids = dataset.Select(x => x.EvidenceId).ToArray();
            var sources = db.CouncilLearningEvidence.AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionary(x => x.Id);
            var rows = new List<NutsTrainingExample>();
            var balance = scope.Evaluator == CouncilLearningCandidateService.WorkbookBalanceEvaluator;
            var sourceSelections = new HashSet<string?>();
            foreach (var selection in dataset)
            {
                token.ThrowIfCancellationRequested();
                if (!sources.TryGetValue(selection.EvidenceId, out var item) || item.Passed is not bool passed ||
                    item.EvidenceKind != TrainingEvidenceKind(scope) || item.TeamKey != scope.TeamKey || item.Role != scope.Role ||
                    item.ProjectId != scope.ProjectId || item.ProjectRevisionId != scope.ProjectRevisionId ||
                    item.Evaluator != scope.Evaluator || item.EvaluatorRevision != scope.EvaluatorRevision)
                    throw new NutsDatasetValidationException("A selected receipt lacks an objective result in this exact scope and evaluator revision.");
                if (scope.Evaluator == GuestEvaluator)
                {
                    if (GuestTrainingFamily(db, scope, item) is not { } frozen || selection.Family != frozen.Family.Id ||
                        selection.Validation != frozen.Family.Validation)
                        throw new NutsDatasetValidationException("Use the live guest verdict with its preregistered family and split.");
                    sourceSelections.Add(frozen.SourceSelection);
                }
                if (balance && !ranker.IsDigest(item.RelatedSourceSha256))
                    throw new NutsDatasetValidationException("Each balance verdict needs the digest of the independently supplied movements.");
                var input = item.EvidenceKind == "StructuredResponse" ? item.ExecutionConditionsSha256 : null;
                if (input != null && !ranker.IsDigest(input))
                    throw new NutsDatasetValidationException("Check the recorded provider input for this reference-assisted response.");
                rows.Add(new(item.Id, item.RunId, selection.Family, selection.Validation, new(item.RouteKey, item.ModelRevision),
                    item.PromptSha256, item.SourceSha256, passed, item.EvidenceKind)
                    { WorkbookMovementsSha256 = balance ? item.RelatedSourceSha256 : null, ReferenceInputSha256 = input });
            }
            var workbooks = ReservedWorkbookFamilies(db, token).ToArray();
            var reserved = Records<NutsPolicyTrial>(db, "trial").SelectMany(x => x.Manifest.Families)
                .Concat(workbooks.Select(x => new NutsTransferFamily(x.Id, x.PromptSha256, x.NegativeControl)));
            RejectOverlap(rows, reserved);
            if (balance && workbooks.Length != 0)
            {
                var movements = workbooks.Select(x => x.MovementsSha256).ToHashSet(StringComparer.OrdinalIgnoreCase);
                if (rows.Any(x => movements.Contains(x.WorkbookMovementsSha256)))
                    throw new NutsDatasetValidationException("These stock movements are reserved for a held-out workbook comparison.");
            }
            var priorExamples = Records<NutsTrainedPolicy>(db, "policy").SelectMany(x => x.Examples).ToArray();
            if (balance && rows.Concat(priorExamples).Where(x => x.WorkbookMovementsSha256 is not null)
                .GroupBy(x => x.WorkbookMovementsSha256, StringComparer.OrdinalIgnoreCase)
                .Any(group => group.Select(x => x.Validation).Distinct().Count() > 1))
                throw new NutsDatasetValidationException("Keep the same stock movements in one split, including earlier balance training.");
            // A guest plan fixes its split at registration, even before a usable verdict exists.
            var guestFamilies = Records<NutsGuestTrainingPlan>(db, "guest-training-plan").SelectMany(x => x.Specification.Families);
            RequireHistoricalSplits(rows.Select(x => (x.Family, x.PromptSha256, x.Validation)),
                priorExamples.Select(x => (x.Family, x.PromptSha256, x.Validation))
                    .Concat(guestFamilies.Select(x => (x.Id, x.PromptSha256, x.Validation))));
            if (sourceSelections.Count > 1)
                throw new NutsDatasetValidationException("Use one preregistered source selection contract for the whole candidate.");
            return (rows, sourceSelections.SingleOrDefault());
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.ResolveDataset failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private void RequireHistoricalSplits(
        IEnumerable<(string Family, string PromptSha256, bool Validation)> proposed,
        IEnumerable<(string Family, string PromptSha256, bool Validation)> history)
    {
        try
        {
            foreach (var split in proposed.GroupBy(x => x.Validation))
            {
                var families = split.Select(x => new NutsTaskText(x.Family).Normalized).ToHashSet(StringComparer.Ordinal);
                var prompts = split.Select(x => x.PromptSha256).ToHashSet(StringComparer.OrdinalIgnoreCase);
                if (history.Any(x => x.Validation != split.Key &&
                    (families.Contains(new NutsTaskText(x.Family).Normalized) || prompts.Contains(x.PromptSha256))))
                    throw new NutsDatasetValidationException("Keep the historical training and validation assignments of reused task families and prompts.");
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.RequireHistoricalSplits failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private object Train(LocalGptMemoryDbContext db, string key, NutsPolicyScope scope, NutsApprovedPolicyCommand command,
        CancellationToken token)
    {
        try
        {
            var (rows, sourceSelection) = ResolveDataset(db, scope, command.Dataset, command.Recipe, token);
            var policy = ranker.Train(scope, rows, command.Recipe!, token) with { SourceSelection = sourceSelection };
            var revision = ranker.Hash(policy);
            if (!db.NutsNeuralRecords.Any(x => x.Key == "policy:" + revision))
                Append(db, "policy:" + revision, key, "policy", policy);
            return new { Revision = revision, policy.DatasetSha256, policy.ValidationLogLoss,
                TrainingExamples = rows.Count(x => !x.Validation), ValidationExamples = rows.Count(x => x.Validation),
                Status = "Trained candidate" };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.Train failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private void RejectOverlap(IEnumerable<NutsTrainingExample> examples, IEnumerable<NutsTransferFamily> heldOut)
    {
        try
        {
            var families = heldOut.ToArray();
            var ids = families.Select(x => new NutsTaskText(x.Id).Normalized).ToHashSet();
            var hashes = families.Select(x => x.PromptSha256).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (examples.Any(x => ids.Contains(new NutsTaskText(x.Family).Normalized) || hashes.Contains(x.PromptSha256)))
                throw new NutsDatasetValidationException("A reviewed family or normalized prompt overlaps a reserved held-out family.");
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.RejectOverlap failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private object Freeze(LocalGptMemoryDbContext db, string key, NutsPolicyScope scope, NutsApprovedPolicyCommand command, Guid operation)
    {
        try
        {
            if (db.NutsNeuralRecords.AsNoTracking().Any(row => row.Key == "workbook-reservation:" + operation))
                throw new InvalidOperationException("This comparison identifier is already in use.");
            var policy = LoadPolicy(db, command.Policy);
            var spec = command.Trial ?? throw new InvalidOperationException("Supply the frozen functional trial specification.");
            var strategies = IsGuestStrategy(spec.Comparison);
            if (spec.Comparison == GuestStrategiesV3 ? spec.StrategyAuthorAssignments is not > 0 : spec.StrategyAuthorAssignments.HasValue)
                throw new InvalidOperationException("Only a version 3 strategy trial requires the positive assignment limit per file including recovery.");
            if (strategies ? spec.SandboxProviderId != "hyperlight-unikraft" || spec.MinimumGain < 0.1 ||
                spec.StrategyMaxMilliseconds is not (>= 1000 and <= 86400000) : spec.StrategyMaxMilliseconds.HasValue)
                throw new InvalidOperationException("Only a three-strategy Hyperlight trial accepts an elapsed time budget. Freeze at least 0.10 gain and 1000 to 86400000 milliseconds.");
            if (scope != policy.Scope || !CurrentProvenance(db, policy) || !ranker.IsDigest(spec.ConditionsSha256) || !double.IsFinite(spec.MinimumGain) ||
                spec.Comparison is not (null or PlannerComparison) && !strategies || spec.SourceSelection != policy.SourceSelection ||
                spec.MinimumGain is <= 0 or > 1 || spec.Repetitions is < 3 or > 100 ||
                string.IsNullOrWhiteSpace(spec.SandboxProviderId) || string.IsNullOrWhiteSpace(spec.LanguageKey) ||
                string.IsNullOrWhiteSpace(spec.Runtime) || spec.Families is not { Count: >= 51 and <= 10000 } ||
                spec.Families.Any(x => x == null || string.IsNullOrWhiteSpace(x.Id) || x.Id != x.Id.Trim() ||
                    !ranker.IsDigest(x.PromptSha256) || !ranker.IsDigest(x.ExpectedOutputSha256)) ||
                spec.Families.DistinctBy(x => new NutsTaskText(x.Id).Normalized).Count() != spec.Families.Count ||
                spec.Families.DistinctBy(x => x.PromptSha256, StringComparer.OrdinalIgnoreCase).Count() != spec.Families.Count ||
                spec.Families.Count(x => !x.NegativeControl) < 50 || !spec.Families.Any(x => x.NegativeControl))
                throw new InvalidOperationException("Freeze 50 independent held-out families, a control, exact guest and per-family stdout contracts, settings, gain and repetitions.");
            var decision = Latest(db, key, "decision");
            if (decision != null && Read<NutsPolicyDecision>(decision).Action != "rollback")
                throw new InvalidOperationException("Close the current trial or active policy before freezing a new comparison.");
            var families = spec.Families.Select(x => new NutsTransferFamily(x.Id, x.PromptSha256, x.NegativeControl)).ToArray();
            RejectOverlap(Records<NutsTrainedPolicy>(db, "policy").SelectMany(x => x.Examples), families);
            var priorFamilies = Records<NutsPolicyTrial>(db, "trial").SelectMany(x => x.Manifest.Families)
                .Concat(ReservedWorkbookFamilies(db).Select(x => new NutsTransferFamily(x.Id, x.PromptSha256, x.NegativeControl))).ToArray();
            var priorIds = priorFamilies.Select(x => new NutsTaskText(x.Id).Normalized).ToHashSet();
            var priorDigests = priorFamilies.Select(x => x.PromptSha256).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (families.Any(x => priorIds.Contains(new NutsTaskText(x.Id).Normalized) || priorDigests.Contains(x.PromptSha256)))
                throw new InvalidOperationException("A previous experiment already reserved a proposed family or task.");
            var trainingFamilies = Records<NutsGuestTrainingPlan>(db, "guest-training-plan").SelectMany(x => x.Specification.Families).ToArray();
            var trainingIds = trainingFamilies.Select(x => new NutsTaskText(x.Id).Normalized).ToHashSet();
            var trainingPrompts = trainingFamilies.Select(x => x.PromptSha256).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (families.Any(x => trainingIds.Contains(new NutsTaskText(x.Id).Normalized) || trainingPrompts.Contains(x.PromptSha256)))
                throw new InvalidOperationException("A proposed held-out family was registered for guest training.");
            var previousTasks = db.CouncilLearningEvidence.AsNoTracking().Select(x => x.PromptSha256).Distinct().ToList()
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            previousTasks.UnionWith(Records<NutsPolicySelection>(db, "selection").Select(x => x.PromptSha256));
            if (families.Any(x => previousTasks.Contains(x.PromptSha256)))
                throw new InvalidOperationException("A proposed held-out task already appeared in an ordinary Council.");
            if (!Records<NutsPolicySelection>(db, "selection", key).Any(x => x.TrialId == null && x.Revision == Baseline &&
                x.Eligible != null && x.Eligible.ToHashSet().SetEquals(policy.Routes) && EqualDigest(x.ConditionsSha256, spec.ConditionsSha256)))
                throw new InvalidOperationException("Use the conditions from an observed ordinary single-member Council with the candidate's exact eligible routes.");
            var manifest = new NutsTransferManifest(strategies ? 2 : 1, operation, DateTimeOffset.UtcNow, Baseline, command.Policy!,
                spec.ConditionsSha256, spec.MinimumGain, spec.Repetitions, families);
            var trial = new NutsPolicyTrial(manifest, spec);
            if (strategies) trial = trial with { StrategyPlanSha256 = PinStrategies(trial) };
            Append(db, "trial:" + operation, key, "trial", trial);
            Append(db, "decision:" + operation, key, "decision", new NutsPolicyDecision(Baseline, Baseline, operation, spec.ConditionsSha256, "freeze"));
            return new { TrialId = operation, Candidate = command.Policy, ContractSha256 = ranker.Hash(trial),
                trial.StrategyPlanSha256, trial.PlannedRuns };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.Freeze failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private object Rollback(LocalGptMemoryDbContext db, string key, NutsApprovedPolicyCommand command, Guid operation)
    {
        try
        {
            var record = Latest(db, key, "decision") ?? throw new InvalidOperationException("No policy or trial exists in this role.");
            var prior = Read<NutsPolicyDecision>(record);
            if (command.TrialId != prior.TrialId) throw new InvalidOperationException("The approved trial is no longer current.");
            if (prior.Action != "rollback")
                Append(db, "decision:" + operation, key, "decision", new NutsPolicyDecision(Baseline, prior.Policy, prior.TrialId, prior.ConditionsSha256, "rollback"));
            return new { Active = Baseline, RolledBack = prior.Policy, prior.TrialId };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.Rollback failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private object Assess(LocalGptMemoryDbContext db, string key, NutsPolicyScope scope, NutsApprovedPolicyCommand command,
        Guid operation, CancellationToken token)
    {
        try
        {
            var decisionRecord = Latest(db, key, "decision") ?? throw new InvalidOperationException("No trial exists.");
            if (!Issued(db, decisionRecord)) throw new InvalidOperationException("The trial decision cannot be verified in this profile.");
            var decision = Read<NutsPolicyDecision>(decisionRecord);
            if (command.TrialId != decision.TrialId || decision.Action == "rollback")
                throw new InvalidOperationException("This trial has been closed or replaced.");
            var trial = Read<NutsPolicyTrial>(db.NutsNeuralRecords.Single(x => x.Key == "trial:" + decision.TrialId));
            var trained = LoadPolicy(db, trial.Manifest.CandidateRevision);
            if (trained.Scope != scope || !CurrentProvenance(db, trained)) throw new InvalidOperationException("The candidate scope or source evidence changed.");
            if (trial.Manifest.Id != decision.TrialId || !EqualDigest(trial.Manifest.ConditionsSha256, decision.ConditionsSha256))
                throw new InvalidOperationException("The selected trial differs from the current decision.");
            if (IsGuestStrategy(trial.Specification.Comparison) && command.Action == "activate")
                throw new InvalidOperationException("Three-strategy trials are evaluation only. No activation is available.");
            var audit = AuditTrial(db, key, trial, trained, token);
            if (IsGuestStrategy(trial.Specification.Comparison))
                return AssessStrategies(db, key, trial, audit, token);
            var receipts = audit.Receipts;
            var choices = audit.Choices;
            var plannerComparison = trial.Specification.Comparison == PlannerComparison;
            var differingInputs = audit.InputDrift;
            var comparableRuns = new HashSet<Guid>();
            var sameModelRuns = new HashSet<Guid>();
            var comparablePairs = 0;
            var changedModelPairs = 0;
            var pairsMissingPlanningInput = 0;
            if (plannerComparison)
            {
                var planningInputs = audit.PlanningInputs;
                foreach (var pair in choices.GroupBy(x => (x.Family, x.Repetition)))
                {
                    if (pair.ToArray() is not [var first, var second] || first.Candidate == second.Candidate) continue;
                    if (!planningInputs.TryGetValue(first.RunId, out var firstInput) || !planningInputs.TryGetValue(second.RunId, out var secondInput))
                    {
                        pairsMissingPlanningInput++;
                        continue;
                    }
                    if (!EqualDigest(firstInput.InputSha256, secondInput.InputSha256) ||
                        !EqualDigest(firstInput.OtherRolesSha256, secondInput.OtherRolesSha256))
                    {
                        differingInputs.Add(first.Family!);
                        continue;
                    }
                    comparablePairs++;
                    comparableRuns.Add(first.RunId);
                    comparableRuns.Add(second.RunId);
                    if (EqualDigest(first.Selected.Single().ModelRevision, second.Selected.Single().ModelRevision))
                    {
                        sameModelRuns.Add(first.RunId);
                        sameModelRuns.Add(second.RunId);
                    }
                    else changedModelPairs++;
                }
            }
            var outcomes = choices.Select(x =>
            {
                receipts.TryGetValue(x.RunId, out var receipt);
                var comparable = plannerComparison ? comparableRuns.Contains(x.RunId) : !differingInputs.Contains(x.Family!);
                return new NutsTransferOutcome(x.Family!, x.Repetition, x.Candidate, x.RunId,
                    receipt?.Binding.GuestRunId.ToString() ?? "unmeasured:" + x.RunId, x.StartedUtc,
                    x.Revision, x.ConditionsSha256, x.PromptSha256, comparable ? receipt?.Passed : null)
                    { SameModelRevisionInBothArms = sameModelRuns.Contains(x.RunId) };
            }).ToArray();
            var report = transfer.Evaluate(trial.Manifest, outcomes);
            var activate = command.Action == "activate" && report.Qualified && audit.EvidenceSha256 != null && decision.Action != "activate";
            if (activate)
                Append(db, "decision:" + operation, key, "decision", new NutsPolicyDecision(trial.Manifest.CandidateRevision,
                    Baseline, decision.TrialId, decision.ConditionsSha256, "activate") { EvidenceSha256 = audit.EvidenceSha256 });
            return new { decision.TrialId, Evaluation = report, FamiliesWithInputDrift = differingInputs.Count,
                Comparison = trial.Specification.Comparison, ComparablePairs = plannerComparison ? (int?)comparablePairs : null,
                PairsChangingModel = plannerComparison ? (int?)changedModelPairs : null,
                PairsMissingPlanningInput = plannerComparison ? (int?)pairsMissingPlanningInput : null,
                audit.ContractCurrent, audit.UnmatchedRecords, audit.RuntimeChanged, audit.EvidenceSha256,
                JoinedGuestRuns = receipts.Count, Activated = activate || decision.Action == "activate" && report.Qualified &&
                    audit.EvidenceSha256 != null && decision.EvidenceSha256 == audit.EvidenceSha256 };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.Assess failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal async Task<object> InspectAsync(NutsPolicyScope scope, int page, CancellationToken token, string? revision = null, Guid? trialId = null)
    {
        try
        {
            if (!learning.Enabled || page is < 0 or > 60000) throw new InvalidOperationException("Enable Council learning and choose a valid page.");
            await using var db = await database.CreateDbContextAsync(token).ConfigureAwait(false);
            var key = ScopeKey(scope.TeamKey, scope.Role, scope.ProjectId, scope.ProjectRevisionId);
            if (revision != null && trialId.HasValue) throw new InvalidOperationException("Select one policy revision or frozen trial.");
            if (revision != null)
            {
                var policy = LoadPolicy(db, revision);
                if (policy.Scope != scope) throw new InvalidOperationException("The selected revision belongs to another scope.");
                return new
                {
                    Revision = revision, policy.SchemaVersion, policy.Scope, policy.DatasetSha256, policy.Recipe, policy.ValidationLogLoss,
                    policy.SourceSelection, Feature = "One-hot index of exact provider route and discovered model revision",
                    Target = scope.Evaluator switch
                    {
                        GuestEvaluator => "Probability of matching the predeclared isolated guest stdout",
                        CouncilLearningCandidateService.WorkbookProposalEvaluator => "Probability of producing a readable workbook proposal",
                        CouncilLearningCandidateService.WorkbookCellsEvaluator => "Probability that a readable proposal passes cell type and SUM range checks",
                        CouncilLearningCandidateService.WorkbookBalanceEvaluator => "Probability that the original balances and total match the supplied stock movements",
                        _ => "Probability of passing the reviewed versioned structured-response evaluator"
                    },
                    ProvenanceCurrent = CurrentProvenance(db, policy), Page = page, ExampleCount = policy.Examples.Count,
                    Examples = policy.Examples.Skip(page * 50).Take(50), RouteCount = policy.Routes.Count,
                    Routes = policy.Routes.Select((route, i) => new { Route = route, InputWeights = policy.Weights.Input[i] }).Skip(page * 50).Take(50),
                    policy.Weights.HiddenBias, OutputWeights = policy.Weights.Output, policy.Weights.OutputBias
                };
            }
            if (trialId.HasValue)
            {
                if (scope.Evaluator == CouncilLearningCandidateService.WorkbookBalanceEvaluator)
                    return await InspectWorkbookScheduleAsync(db, scope, trialId.Value, page, token).ConfigureAwait(false);
                var trialRecord = await db.NutsNeuralRecords.AsNoTracking().SingleOrDefaultAsync(x => x.Scope == key &&
                    x.Key == "trial:" + trialId.Value, token).ConfigureAwait(false);
                if (trialRecord == null) throw new InvalidOperationException("The selected trial does not exist in this scope.");
                var trial = Read<NutsPolicyTrial>(trialRecord);
                var policy = LoadPolicy(db, trial.Manifest.CandidateRevision);
                if (policy.Scope != scope || trial.Manifest.Id != trialId.Value) throw new InvalidOperationException("The trial evaluator scope differs.");
                var audit = AuditTrial(db, key, trial, policy, token);
                return new
                {
                    trial.Manifest.Id, trial.Manifest.SchemaVersion, trial.Manifest.FrozenAtUtc, trial.Manifest.BaselineRevision,
                    trial.Manifest.CandidateRevision, trial.Manifest.ConditionsSha256, trial.Manifest.MinimumGain, trial.Manifest.Repetitions,
                    trial.Specification.SandboxProviderId, trial.Specification.LanguageKey, trial.Specification.Runtime,
                    trial.Specification.Comparison, trial.Specification.SourceSelection, Page = page,
                    trial.PlannedRuns, trial.StrategyPlanSha256, trial.Specification.StrategyMaxMilliseconds, trial.Specification.StrategyAuthorAssignments,
                    StrategyEvidence = IsGuestStrategy(trial.Specification.Comparison)
                        ? InspectStrategies(db, key, trial, audit, page, token) : null,
                    FamilyCount = trial.Specification.Families.Count, Families = trial.Specification.Families.Skip(page * 50).Take(50),
                    audit.ContractCurrent, audit.UnmatchedRecords, audit.RuntimeChanged, audit.EvidenceSha256,
                    JoinedGuestRuns = audit.Receipts.Count, ChoiceCount = audit.Choices.Length,
                    GuestEvidence = audit.Choices.Skip(page * 50).Take(50).Select(choice =>
                    {
                        var receipt = audit.Receipts.GetValueOrDefault(choice.RunId);
                        return new
                        {
                            choice.RunId, choice.Family, choice.Repetition, choice.Candidate, choice.StrategyArm, choice.StartedUtc, choice.Revision,
                            choice.Selected, receipt?.Binding.GuestRunId, receipt?.Binding.SourceReceiptId, receipt?.Binding.SourceSha256,
                            receipt?.Binding.Launch, receipt?.CompletedUtc, receipt?.RuntimeIdentity, receipt?.EvaluatorRevision,
                            receipt?.OutcomeEvaluatorRevision, receipt?.Passed
                        };
                    }).ToArray()
                };
            }
            var kind = TrainingEvidenceKind(scope);
            var candidates = db.CouncilLearningEvidence.AsNoTracking().Where(x => x.TeamKey == scope.TeamKey && x.Role == scope.Role &&
                    x.ProjectId == scope.ProjectId && x.ProjectRevisionId == scope.ProjectRevisionId && x.Evaluator == scope.Evaluator &&
                    x.EvaluatorRevision == scope.EvaluatorRevision && x.EvidenceKind == kind && x.Passed != null &&
                    x.ModelRevision.Trim() != "" && x.RouteKey.Trim() != "");
            var inventory = await candidates.GroupBy(x => x.Passed).Select(g => new { Passed = g.Key, Count = g.Count() })
                .ToListAsync(token).ConfigureAwait(false);
            var routes = await candidates.Select(x => x.RouteKey.ToUpper()).Distinct().CountAsync(token).ConfigureAwait(false);
            var passes = inventory.Where(x => x.Passed == true).Sum(x => x.Count);
            var failures = inventory.Where(x => x.Passed == false).Sum(x => x.Count);
            var next = new List<string>();
            if (!learning.Enabled) next.Add("Council learning is disabled. Enable it before collecting new graded work.");
            if (passes + failures == 0)
                next.Add("Collect graded Council work with learning consent in this exact scope. Imported passages and direct calibration scores do not count as outcomes.");
            if (routes < 2) next.Add("Collect objective results from at least two routes with known model revisions.");
            if (passes == 0 || failures == 0) next.Add("Training needs both a pass and a failure.");
            if (passes + failures < 3) next.Add("Reserve a different task family on a known route for validation.");
            if (scope.Evaluator == GuestEvaluator) next.Add("Use the preregistered guest families and splits.");
            if (next.Count == 0) next.Add("Review families and compare like inputs. Check the exact dataset and recipe before training.");
            var evidence = await candidates.OrderBy(x => x.Id).Skip(page * 50).Take(50)
                .ToListAsync(token).ConfigureAwait(false);
            var journal = await db.NutsNeuralRecords.AsNoTracking().Where(x => x.Scope == key && x.Kind != "guest-proof")
                .OrderByDescending(x => x.Sequence).Skip(page * 50).Take(50).ToListAsync(token).ConfigureAwait(false);
            return new { Scope = scope, Page = page, Inventory = new { Routes = routes, Passes = passes, Failures = failures, NextSteps = next },
                AdmissionCandidates = evidence.Select(x =>
            {
                var family = scope.Evaluator == GuestEvaluator ? GuestTrainingFamily(db, scope, x) : null;
                return new { x.Id, x.RunId, x.RouteKey, x.ModelRevision, x.PromptSha256, x.SourceSha256, x.Passed, x.ObservedUtc,
                    ReferenceInputSha256 = kind == "StructuredResponse" ? x.ExecutionConditionsSha256 : null,
                    WorkbookMovementsSha256 = scope.Evaluator == CouncilLearningCandidateService.WorkbookBalanceEvaluator
                        ? x.RelatedSourceSha256 : null,
                    Family = family?.Family.Id, Validation = family?.Family.Validation, SourceSelection = family?.SourceSelection };
            }).ToArray(), History = journal.Select(x => new
            {
                x.Sequence, x.Key, x.Kind, Detail = x.Kind switch
                {
                    "selection" => (object)Read<NutsPolicySelection>(x),
                    "draft-project" => Read<NutsDraftProjectBinding>(x),
                    "terminal-source" => Read<NutsTerminalSource>(x),
                    "planning-input" => Read<NutsPlanningInput>(x),
                    "claim" => Read<NutsSandboxBinding>(x),
                    "effect" => Read<NutsSandboxObservation>(x),
                    "decision" => Read<NutsPolicyDecision>(x),
                    "approval" => Read<ApprovedOperation>(x).Result,
                    _ => null
                }
            }) };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.InspectAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
