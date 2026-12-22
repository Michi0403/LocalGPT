using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;

namespace LocalGPT.Services;

/// <summary>Selects the curator for participants sharing one conversation.</summary>
public sealed partial class MultiModelCouncilService
{
    // Tool preferences are not grants. A shared role always uses two exclusive surfaces,
    // including for textual recovery. Only a strict persisted policy can add actions.
    private (CouncilAutomaticFunctionPolicyResolution Members, CouncilAutomaticFunctionPolicyResolution Curator)
        SplitCouncilAuthority(CouncilAutomaticFunctionPolicyResolution configured, bool curatorCanRead,
            IReadOnlyList<(DxaichatFunctionInfo Function, DxAiFunctionCatalogEntry Policy)> catalog)
    {
        try
        {
            var scope = configured.AutomaticFunctionAllowList?.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var reads = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            var actions = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (function, policy) in catalog)
            {
                if (!configured.Enabled || !function.AvailableToAi || function.WorkbenchOnly ||
                    !policy.ExposeToAiChat || !policy.IsEnabled || !policy.IsAvailable ||
                    !string.Equals(policy.FunctionName, function.Name, StringComparison.OrdinalIgnoreCase) ||
                    function.Name.StartsWith("dxai.tools.", StringComparison.OrdinalIgnoreCase) ||
                    (scope is not null && !scope.Contains(function.Name)) || (configured.IsStrict && scope is null))
                    continue;
                if (function.IsReadOnly && policy.IsReadOnly && function.SupportsAutomaticInvocation &&
                    !function.RequiresHumanConfirmation && !policy.RequiresFrontendConfirmation &&
                    !function.SupportsDeferredApprovalRequest && !function.IsCoordinationOnly &&
                    !function.Name.StartsWith("council.x.", StringComparison.OrdinalIgnoreCase))
                    reads.Add(function.Name);
                else if (configured.IsStrict && (function.SupportsAutomaticInvocation || function.RequiresHumanConfirmation ||
                                                 function.SupportsDeferredApprovalRequest))
                    actions.Add(function.Name);
            }
            var actionCount = actions.Count;
            if (curatorCanRead) actions.UnionWith(reads);
            return (new(reads.Count > 0, [.. reads], $"Member · {reads.Count} automatic reads", true),
                    new(actions.Count > 0, [.. actions], $"Curator · {actions.Count - actionCount} reads and {actionCount} scoped actions", true));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("MultiModelCouncilService.SplitCouncilAuthority failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private string ResolveSharedCurator(CouncilWorkflowStepDefinition step, IReadOnlyList<string> members)
    {
        try
        {
            var matches = members.Distinct(StringComparer.OrdinalIgnoreCase)
                .Where(name => string.Equals(name, step.RoleResultSynthesisModelName, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (step.RoleResultSynthesisMemberMode != CouncilRoleResultSynthesisMemberMode.AssignedRoleMember ||
                matches.Length != 1 || !step.IncludePriorTranscript || step.TranscriptVisibility == CouncilTranscriptVisibilityMode.None)
                throw new InvalidOperationException($"Shared role '{step.Role}' needs its selected curator on the exact route and transcript sharing. No substitute was authorized.");
            return matches[0];
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("MultiModelCouncilService.ResolveSharedCurator failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private IReadOnlyList<string> RankZergPool(MultiModelCouncilResult result, OrganicCouncilTeamDefinition team,
        CouncilWorkflowStepDefinition step, CouncilRoleRuntimeAssignment assignment,
        IReadOnlyList<string> pool, string curator)
    {
        try
        {
            if (!step.XFunctionsEnabled || !step.XCanStartSingleModel || step.ZergInitialMembers < 1 ||
                assignment.Definition is not { } role || !string.IsNullOrWhiteSpace(role.PairedRole) ||
                team.Roles.Any(r => string.Equals(r.PairedRole, role.Role, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("ZERG requires an unpaired shared role, an initial investigator and selected-model X-Rounds.");

            var available = pool.Where(key => !string.Equals(key, curator, StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (available.Length == 0)
                throw new InvalidOperationException($"Assign another investigator alongside the curator for {step.DisplayName}.");
            if (string.IsNullOrWhiteSpace(step.ZergEvidencePlatform)) return available;
            var platforms = roleReadiness.EvidencePlatforms();
            if (!platforms.Contains(step.ZergEvidencePlatform))
            {
                result.Warnings.Add("The selected NUTS platform is unavailable. ZERG retains the assigned order.");
                return available;
            }

            // Public grades can reorder an existing pool. They cannot select a new route or grant tools.
            var grades = roleReadiness.RoleEvidence(team.Key, role, step.ZergEvidencePlatform, result.ModelSelections)
                .Where(item => item.Graded > 0).ToDictionary(item => item.Model.SelectionKey, StringComparer.OrdinalIgnoreCase);
            return available.OrderByDescending(key => grades.ContainsKey(key))
                .ThenByDescending(key => grades.TryGetValue(key, out var item) ? (item.First + 1d) / (item.Graded + 2d) : 0)
                .ToArray();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("MultiModelCouncilService.RankZergPool failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<bool> ApproveZergMemberAsync(MultiModelCouncilResult result, MultiModelCouncilRequest request,
        OrganicCouncilTeamDefinition team, CouncilWorkflowStepDefinition step, int round, string phase,
        string model, string reason, CancellationToken token)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            if (!councilXRounds.TryConsumeTransitionBudget(result.RunId, step.Key, step.XMaximumTransitions, out var spent))
            {
                result.Warnings.Add($"ZERG · {step.DisplayName} has exhausted its X-Round budget. Review the role in Council Teams.");
                return false;
            }
            var directive = new CouncilXRoundDirective(Guid.NewGuid(), result.RunId, round, phase, step.Key,
                CouncilXRoundAction.StartSingleModel, string.Empty,
                $"ZERG · {reason} Request {model} for {step.Role} with the current shared context and member reads only. " +
                $"Transition {spent}/{step.XMaximumTransitions}. No write access or automatic replay.",
                string.Empty, string.Empty, string.Empty, model, "LocalGPT ZERG", DateTime.UtcNow);
            return await WaitForXRoundApprovalAsync(result, request, team, step, directive, token).ConfigureAwait(false);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("MultiModelCouncilService.ApproveZergMemberAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private string RoleTrackRecord(MultiModelCouncilRequest request, OrganicCouncilTeamDefinition team,
        CouncilWorkflowStepDefinition step, CouncilRoleRuntimeAssignment assignment, string model)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(step.ZergEvidencePlatform) || assignment.Definition is not { } role ||
                !roleReadiness.EvidencePlatforms().Contains(step.ZergEvidencePlatform)) return string.Empty;
            var routes = request.ModelSelections.Where(r =>
                string.Equals(r.SelectionKey, model, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (routes.Length != 1) return string.Empty;
            var record = roleReadiness.RoleEvidence(team.Key, role, step.ZergEvidencePlatform, routes).SingleOrDefault();
            if (record is not { Graded: > 0 }) return string.Empty;
            return $"\nMatching NUTS reference role for this model tag: {record.First}/{record.Graded} first try, " +
                $"{record.Passed}/{record.Graded} overall. Historical evidence only. Verify this request independently. No extra permissions.";
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("MultiModelCouncilService.RoleTrackRecord failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private string SharedEvidence(IReadOnlyList<MultiModelCouncilStep> steps, int budget)
    {
        try
        {
            // Preserve corrections, failures and provenance. Never feed hidden reasoning back as an observation.
            var evidence = string.Join("\n\n", steps.Select(step =>
                $"[{step.SortOrder} · {step.ModelName} · {step.Phase} · {(string.IsNullOrEmpty(step.Error) ? "recorded" : "failed")}]\n{step.VisibleContent}"));
            if (evidence.Length > budget)
                throw new InvalidOperationException($"Shared context requires {evidence.Length} characters of evidence. The configured allowance is {budget}. Increase context or narrow the role’s visible history.");
            return evidence;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("MultiModelCouncilService.SharedEvidence failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
