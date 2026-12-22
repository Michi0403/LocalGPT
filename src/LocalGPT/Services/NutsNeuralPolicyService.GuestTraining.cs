using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using Microsoft.EntityFrameworkCore;

namespace LocalGPT.Services;

/// <summary>Classifies the training evidence available for guest tasks.</summary>
public sealed partial class NutsNeuralPolicyService
{
    private const string GuestEvaluator = "council.guest.stdout";
    private const string GuestEvidenceKind = "GuestVerdict";
    private const string TerminalDraftSource = "terminal-single-file-v1";

    private string TrainingEvidenceKind(NutsPolicyScope scope)
    {
        try
        {
            return scope.Evaluator == GuestEvaluator ? GuestEvidenceKind : "StructuredResponse";
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.TrainingEvidenceKind failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private object RegisterGuestTraining(LocalGptMemoryDbContext db, string key, NutsPolicyScope scope,
        NutsApprovedPolicyCommand command, Guid operation)
    {
        try
        {
            var spec = command.GuestTraining;
            if (scope.Evaluator != GuestEvaluator || spec is null || spec.SourceSelection is not (null or TerminalDraftSource) ||
                !ranker.IsDigest(spec.ConditionsSha256) ||
                string.IsNullOrWhiteSpace(spec.SandboxProviderId) || string.IsNullOrWhiteSpace(spec.LanguageKey) ||
                string.IsNullOrWhiteSpace(spec.Runtime) || spec.Families is not { Count: >= 2 and <= 10000 } ||
                spec.Families.Any(x => x == null || string.IsNullOrWhiteSpace(x.Id) || x.Id != x.Id.Trim() ||
                    !ranker.IsDigest(x.PromptSha256) || !ranker.IsDigest(x.ExpectedOutputSha256)) ||
                spec.Families.Select(x => x.Validation).Distinct().Count() != 2 ||
                spec.Families.DistinctBy(x => new NutsTaskText(x.Id).Normalized).Count() != spec.Families.Count ||
                spec.Families.DistinctBy(x => x.PromptSha256, StringComparer.OrdinalIgnoreCase).Count() != spec.Families.Count)
                throw new InvalidOperationException("Register new training and validation families with fixed stdout digests and exact Council and guest settings.");

            if (!Records<NutsPolicySelection>(db, "selection", key).Any(choice => choice.Revision == Baseline &&
                choice.TrialId is null && EqualDigest(choice.ConditionsSha256, spec.ConditionsSha256)))
                throw new InvalidOperationException("Use the settings digest from an observed configured-baseline Council in the exact scope.");

            RequireHistoricalSplits(spec.Families.Select(x => (x.Id, x.PromptSha256, x.Validation)),
                Records<NutsTrainedPolicy>(db, "policy").SelectMany(x => x.Examples)
                    .Select(x => (x.Family, x.PromptSha256, x.Validation)));
            var reserved = Records<NutsGuestTrainingPlan>(db, "guest-training-plan").SelectMany(x => x.Specification.Families)
                .Select(x => (x.Id, x.PromptSha256))
                .Concat(ReservedWorkbookFamilies(db).Select(x => (x.Id, x.PromptSha256)))
                .Concat(Records<NutsPolicyTrial>(db, "trial").SelectMany(x => x.Manifest.Families).Select(x => (x.Id, x.PromptSha256)))
                .ToArray();
            var usedNames = reserved.Select(x => new NutsTaskText(x.Id).Normalized).ToHashSet(StringComparer.Ordinal);
            var usedPrompts = reserved.Select(x => x.PromptSha256)
                .Concat(Records<NutsPolicySelection>(db, "selection").Select(x => x.PromptSha256))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            usedPrompts.UnionWith(db.CouncilLearningEvidence.AsNoTracking().Select(x => x.PromptSha256).Distinct());
            if (spec.Families.Any(x => usedNames.Contains(new NutsTaskText(x.Id).Normalized) || usedPrompts.Contains(x.PromptSha256)))
                throw new InvalidOperationException("A registered training family or prompt already appeared in an experiment or Council.");

            var plan = new NutsGuestTrainingPlan(operation, scope, DateTimeOffset.UtcNow, spec);
            Append(db, "guest-training-plan:" + operation, key, "guest-training-plan", plan);
            return new { GuestTrainingPlanId = operation, ContractSha256 = ranker.Hash(plan), FamilyCount = spec.Families.Count };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.RegisterGuestTraining failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private NutsGuestTrainingPlan? FindGuestTrainingPlan(LocalGptMemoryDbContext db, Guid id)
    {
        try
        {
            var plan = db.NutsNeuralRecords.AsNoTracking().SingleOrDefault(x => x.Key == "guest-training-plan:" + id);
            return plan is null ? null : Read<NutsGuestTrainingPlan>(plan);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.FindGuestTrainingPlan failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private string GuestEvidenceId(NutsSandboxObservation receipt)
    {
        try
        {
            return ranker.Hash(new { GuestEvaluator, receipt });
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.GuestEvidenceId failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private void AddGuestVerdict(LocalGptMemoryDbContext db, NutsGuestTrainingPlan plan, NutsSandboxObservation receipt,
        DateTimeOffset completed, bool passed)
    {
        try
        {
            var binding = receipt.Binding;
            var commit = db.CouncilLearningEvidence.AsNoTracking().SingleOrDefault(x => x.Id == binding.SourceReceiptId);
            if (commit is null || commit.RunId != binding.CouncilRunId || !EqualDigest(commit.RelatedSourceSha256, binding.SourceSha256)) return;
            var scope = plan.Scope;
            db.CouncilLearningEvidence.Add(new()
            {
                Id = GuestEvidenceId(receipt), CandidateId = ranker.Hash(new { Scope = scope, commit.RouteKey, commit.ModelRevision }),
                RunId = commit.RunId, ChatRunId = commit.ChatRunId, TeamKey = scope.TeamKey, Role = scope.Role,
                ProjectId = scope.ProjectId, ProjectRevisionId = scope.ProjectRevisionId, RouteKey = commit.RouteKey,
                ModelRevision = commit.ModelRevision, Phase = commit.Phase, Round = commit.Round, EvidenceKind = GuestEvidenceKind,
                Evaluator = scope.Evaluator, EvaluatorRevision = scope.EvaluatorRevision, Passed = passed, ObservedUtc = completed.UtcDateTime,
                SourceSha256 = binding.SourceSha256, PromptSha256 = commit.PromptSha256, RelatedSourceSha256 = binding.SourceSha256,
                RelatedRouteKey = commit.RouteKey, ExecutionConditionsSha256 = binding.InputConditionsSha256
            });
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.AddGuestVerdict failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private sealed record GuestTrainingSource(NutsGuestTrainingFamily Family, string? SourceSelection);

    private GuestTrainingSource? GuestTrainingFamily(LocalGptMemoryDbContext db, NutsPolicyScope scope, CouncilLearningEvidence item)
    {
        try
        {
            if (item.EvidenceKind != GuestEvidenceKind || item.Passed is not bool passed) return null;
            var claim = db.NutsNeuralRecords.AsNoTracking().SingleOrDefault(x => x.Key == "claim:" + item.RunId);
            if (claim?.Kind != "claim" || claim.Scope != ScopeKey(scope.TeamKey, scope.Role, scope.ProjectId, scope.ProjectRevisionId) ||
                !Issued(db, claim)) return null;
            var binding = Read<NutsSandboxBinding>(claim);
            if (binding.CouncilRunId != item.RunId || !EqualDigest(item.SourceSha256, binding.SourceSha256) ||
                !EqualDigest(item.ExecutionConditionsSha256, binding.InputConditionsSha256)) return null;
            var effect = db.NutsNeuralRecords.AsNoTracking().SingleOrDefault(x => x.Key == "effect:" + binding.GuestRunId &&
                x.Kind == "guest-training-effect" && x.Scope == claim.Scope);
            if (effect is null || effect.Sequence <= claim.Sequence || !Issued(db, effect)) return null;
            var observed = Read<NutsSandboxObservation>(effect);
            if (observed.Binding != binding || VerifiedGrade(observed) != passed || item.Id != GuestEvidenceId(observed) ||
                observed.CompletedUtc?.UtcDateTime != item.ObservedUtc) return null;
            var plan = FindGuestTrainingPlan(db, binding.ExperimentId);
            if (plan?.Scope != scope || plan.Id != binding.ExperimentId || !ApprovedContract(db, claim.Scope, plan.Id, ranker.Hash(plan))) return null;
            var spec = plan.Specification;
            var family = spec.Families.SingleOrDefault(x => EqualDigest(item.PromptSha256, x.PromptSha256));
            if (family is null) return null;
            var selection = db.NutsNeuralRecords.AsNoTracking().SingleOrDefault(x => x.Scope == claim.Scope &&
                x.Kind == "selection" && x.Key == $"selection:{item.RunId}:{claim.Scope}");
            if (selection is null || selection.Sequence >= claim.Sequence || !Issued(db, selection)) return null;
            var choice = Read<NutsPolicySelection>(selection);
            if (choice.TrialId != null || choice.TrainingPlanId != plan.Id || choice.StartedUtc < plan.RegisteredUtc ||
                choice.Revision != Baseline || !EqualDigest(choice.ConditionsSha256, spec.ConditionsSha256) ||
                !EqualDigest(choice.PromptSha256, item.PromptSha256) || choice.Selected is not [var route] ||
                route.RouteKey != item.RouteKey || route.ModelRevision != item.ModelRevision) return null;
            var commit = db.CouncilLearningEvidence.AsNoTracking().SingleOrDefault(x => x.Id == binding.SourceReceiptId);
            var draft = db.NutsNeuralRecords.AsNoTracking().SingleOrDefault(x => x.Scope == claim.Scope &&
                x.Kind == "draft-project" && x.Key == "draft-project:" + item.RunId);
            var contract = new GuestContract(scope, spec.SandboxProviderId, spec.Runtime, spec.LanguageKey, family.ExpectedOutputSha256, spec.SourceSelection);
            return MatchesSource(choice, contract, binding, commit, draft == null ? null : Read<NutsDraftProjectBinding>(draft),
                ReadTerminalDraftSource(db, claim.Scope, item.RunId)) ? new(family, spec.SourceSelection) : null;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.GuestTrainingFamily failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
