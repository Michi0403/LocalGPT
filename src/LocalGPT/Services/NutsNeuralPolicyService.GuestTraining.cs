using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using Microsoft.EntityFrameworkCore;

namespace LocalGPT.Services;

public sealed partial class NutsNeuralPolicyService
{
    private const string GuestEvaluator = "council.guest.stdout";
    private const string GuestEvidenceKind = "GuestVerdict";
    private const string TerminalDraftSource = "terminal-single-file-v1";

    private string TrainingEvidenceKind(NutsPolicyScope scope) =>
        scope.Evaluator == GuestEvaluator ? GuestEvidenceKind : "StructuredResponse";

    private object RegisterGuestTraining(LocalGptMemoryDbContext db, string key, NutsPolicyScope scope,
        NutsApprovedPolicyCommand command, Guid operation)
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

        var reserved = Records<NutsGuestTrainingPlan>(db, "guest-training-plan").SelectMany(x => x.Specification.Families)
            .Select(x => (x.Id, x.PromptSha256))
            .Concat(Records<NutsPolicyTrial>(db, "trial").SelectMany(x => x.Manifest.Families).Select(x => (x.Id, x.PromptSha256)))
            .ToArray();
        var usedNames = reserved.Select(x => new NutsTaskText(x.Id).Normalized).ToHashSet(StringComparer.Ordinal);
        var usedPrompts = reserved.Select(x => x.PromptSha256)
            .Concat(Records<NutsPolicySelection>(db, "selection").Select(x => x.PromptSha256))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        usedPrompts.UnionWith(db.CouncilLearningEvidence.AsNoTracking().Select(x => x.PromptSha256).Distinct());
        if (spec.Families.Any(x => usedNames.Contains(new NutsTaskText(x.Id).Normalized) || usedPrompts.Contains(x.PromptSha256)))
            throw new InvalidOperationException("A registered training family or prompt already appeared in an experiment or Council.");

        Append(db, "guest-training-plan:" + operation, key, "guest-training-plan",
            new NutsGuestTrainingPlan(operation, scope, DateTimeOffset.UtcNow, spec));
        return new { GuestTrainingPlanId = operation, FamilyCount = spec.Families.Count };
    }

    private NutsGuestTrainingPlan? FindGuestTrainingPlan(LocalGptMemoryDbContext db, Guid id)
    {
        var plan = db.NutsNeuralRecords.AsNoTracking().SingleOrDefault(x => x.Key == "guest-training-plan:" + id);
        return plan is null ? null : Read<NutsGuestTrainingPlan>(plan);
    }

    private string GuestEvidenceId(NutsSandboxBinding binding) =>
        ranker.Hash(new { GuestEvaluator, binding.GuestRunId, binding.CouncilRunId, binding.SourceReceiptId });

    private void AddGuestVerdict(LocalGptMemoryDbContext db, NutsGuestTrainingPlan plan, NutsSandboxBinding binding,
        DateTimeOffset completed, bool passed)
    {
        var commit = db.CouncilLearningEvidence.AsNoTracking().SingleOrDefault(x => x.Id == binding.SourceReceiptId);
        if (commit is null || commit.RunId != binding.CouncilRunId || !EqualDigest(commit.RelatedSourceSha256, binding.SourceSha256)) return;
        var scope = plan.Scope;
        db.CouncilLearningEvidence.Add(new()
        {
            Id = GuestEvidenceId(binding), CandidateId = ranker.Hash(new { Scope = scope, commit.RouteKey, commit.ModelRevision }),
            RunId = commit.RunId, ChatRunId = commit.ChatRunId, TeamKey = scope.TeamKey, Role = scope.Role,
            ProjectId = scope.ProjectId, ProjectRevisionId = scope.ProjectRevisionId, RouteKey = commit.RouteKey,
            ModelRevision = commit.ModelRevision, Phase = commit.Phase, Round = commit.Round, EvidenceKind = GuestEvidenceKind,
            Evaluator = scope.Evaluator, EvaluatorRevision = scope.EvaluatorRevision, Passed = passed, ObservedUtc = completed.UtcDateTime,
            SourceSha256 = binding.SourceSha256, PromptSha256 = commit.PromptSha256, RelatedSourceSha256 = binding.SourceSha256,
            RelatedRouteKey = commit.RouteKey, ExecutionConditionsSha256 = binding.InputConditionsSha256
        });
    }

    private sealed record GuestTrainingSource(NutsGuestTrainingFamily Family, string? SourceSelection);

    private GuestTrainingSource? GuestTrainingFamily(LocalGptMemoryDbContext db, NutsPolicyScope scope, CouncilLearningEvidence item)
    {
        if (item.EvidenceKind != GuestEvidenceKind || item.Passed is not bool passed) return null;
        var claim = db.NutsNeuralRecords.AsNoTracking().SingleOrDefault(x => x.Key == "claim:" + item.RunId);
        if (claim is null || claim.Scope != ScopeKey(scope.TeamKey, scope.Role, scope.ProjectId, scope.ProjectRevisionId)) return null;
        var binding = Read<NutsSandboxBinding>(claim);
        if (item.Id != GuestEvidenceId(binding) || !EqualDigest(item.SourceSha256, binding.SourceSha256)) return null;
        var effect = db.NutsNeuralRecords.AsNoTracking().SingleOrDefault(x => x.Key == "effect:" + binding.GuestRunId &&
            x.Kind == "guest-training-effect" && x.Scope == claim.Scope);
        if (effect is null) return null;
        var observed = Read<NutsSandboxObservation>(effect);
        if (observed.Binding != binding || observed.Passed != passed || observed.EvaluatorRevision != scope.EvaluatorRevision ||
            observed.Status != "Completed" || observed.ExitCode != 0 || !ranker.IsDigest(observed.ObservedOutputSha256) ||
            EqualDigest(observed.ObservedOutputSha256, binding.ExpectedOutputSha256) != passed) return null;
        var commit = db.CouncilLearningEvidence.AsNoTracking().SingleOrDefault(x => x.Id == binding.SourceReceiptId);
        if (commit is null || commit.RunId != item.RunId || commit.TeamKey != item.TeamKey || commit.Role != item.Role ||
            commit.RouteKey != item.RouteKey || commit.ModelRevision != item.ModelRevision ||
            !EqualDigest(commit.PromptSha256, item.PromptSha256) || !EqualDigest(commit.RelatedSourceSha256, binding.SourceSha256)) return null;
        var plan = FindGuestTrainingPlan(db, binding.ExperimentId);
        if (plan?.Scope != scope) return null;
        if (plan.Specification.SourceSelection == TerminalDraftSource &&
            (ReadTerminalDraftSource(db, claim.Scope, item.RunId) is not { } terminal ||
             terminal.SourceReceiptId != binding.SourceReceiptId || !EqualDigest(terminal.SourceSha256, binding.SourceSha256))) return null;
        var family = plan.Specification.Families.SingleOrDefault(x => EqualDigest(item.PromptSha256, x.PromptSha256) &&
            EqualDigest(binding.ExpectedOutputSha256, x.ExpectedOutputSha256));
        return family is null ? null : new(family, plan.Specification.SourceSelection);
    }
}
