using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using LocalGPT.Services.OneWire;
using Microsoft.Extensions.Options;

namespace LocalGPT.Services;

/// <summary>
/// First-class goal orchestration boundary above Council. The live DI capability directory and persisted
/// teams are the only routing catalogs; no task-category switch or second executable tool registry is used.
/// Council still owns rounds, model roles, tools, approvals, recovery, persistence and streaming callbacks.
/// </summary>
/// <param name="directory">Current executable DXFunctions and available organic skills.</param>
/// <param name="teams">Persisted, user-configurable Council team definitions.</param>
/// <param name="council">The existing Council run engine.</param>
/// <param name="gameBootstrap">Ensures the configured game session before delegating to Council.</param>
/// <param name="readReview">Optional local-only facts for the active goal step.</param>
/// <param name="logger">Execution diagnostics without user prompt or source contents.</param>
/// <param name="providerModels">Bounded planning-only inference with registered model routes.</param>
/// <param name="configuration">Live user configuration for preferred Council model selection when no explicit model route is assigned.</param>
/// <param name="runtimePolicy">Database-configurable planner instructions and limits.</param>
/// <param name="configurationSteward">Injected configuration steward providing automatic run-local resource advice without changing approved settings.</param>
/// <param name="ledger">Durable step checkpoints and per-goal coordination.</param>
/// <param name="aiHelpEscalator">Shared recovery diagnostics for exhausted goal steps.</param>
/// <param name="wirePeers">Live advertised 1-Wire peer capabilities.</param>
/// <param name="wireConnections">Authoritative active 1-Wire connection state.</param>
/// <param name="deferredInvocations">Approval-gated function requests recorded per Council run (delivery evidence).</param>
/// <param name="vocabulary">Database-owned status vocabulary for deferred invocation states.</param>
/// <param name="hardwareRoadPlanner">Existing provider-qualified hardware-road planner shared with Council execution.</param>
/// <param name="staffing">Distinct-model staffing estimate for saved Council teams.</param>
/// <param name="storyDeliveries">Reads authenticated PublisherStudio draft outcomes.</param>
/// <param name="documentDeliveries">Reads authenticated PublisherStudio document creation outcomes.</param>
/// <param name="councilSpooler">Retained project and execution identity when a cancelled Council cannot return its result.</param>
/// <param name="humanCollaboration">Confirmed user choices recorded for the Council run.</param>
/// <param name="learningCandidates">Records receiver-verified delivery outcomes for opted-in Council runs.</param>
/// <param name="serviceScopeFactory">Resolves the ordinary scoped approval dispatcher for an authenticated Goal handoff.</param>
public sealed partial class GoalExecutionService(
    IRuntimeCapabilityDirectoryService directory,
    ICouncilTeamConfigurationService teams,
    IMultiModelCouncilService council,
    CouncilGameWorkflowBootstrapService gameBootstrap,
    IProviderModelRuntimeService providerModels,
    IOptionsMonitor<LocalGPT.BusinessObjects.ConfigurationRoot> configuration,
    ILocalGptRuntimePolicyDataService runtimePolicy,
    IConfigurationStewardService configurationSteward,
    IGoalExecutionLedgerService ledger,
    IAiHelpEscalatorService aiHelpEscalator,
    IOneWirePeerRegistry wirePeers,
    IOneWireConnectionRegistry wireConnections,
    IDeferredDxAiInvocationService deferredInvocations,
    ILocalGptVocabularyService vocabulary,
    ICouncilTeamStaffingEstimator staffing,
    ICouncilHardwareRoadPlanner hardwareRoadPlanner,
    ICouncilSpoolerService councilSpooler,
    PublisherStoryDeliveryStore storyDeliveries,
    PublisherDocumentDeliveryStore documentDeliveries,
    IHumanCollaborationService humanCollaboration,
    CouncilLearningCandidateService learningCandidates,
    IServiceScopeFactory serviceScopeFactory,
    ILogger<GoalExecutionService> logger,
    CouncilReadReviewService? readReview = null) : IGoalExecutionService
{
    /// <inheritdoc />
    public async Task<GoalExecutionResult> PlanAsync(GoalExecutionRequest request, CancellationToken cancellationToken = default)
    {
        try
        {
            ArgumentNullException.ThrowIfNull(request);
            ArgumentNullException.ThrowIfNull(request.CouncilRequest);
            cancellationToken.ThrowIfCancellationRequested();
            var text = string.IsNullOrWhiteSpace(request.GoalText) ? request.CouncilRequest.Prompt : request.GoalText;
            if (string.IsNullOrWhiteSpace(text))
                throw new ArgumentException("A nonempty goal is required.", nameof(request));
            if (request.CouncilRequest.UnavailableModelSelections.Count > 0)
                return BlockUnavailableAssignment(request);

            var snapshot = await directory.SynchronizeAsync(cancellationToken).ConfigureAwait(false);
            var configuredTeams = GetEligibleGoalTeams(
                await teams.GetTeamsAsync(cancellationToken: cancellationToken).ConfigureAwait(false),
                request.PreserveSelectedTeam, request.CouncilRequest.CouncilTeamKey);
            var functions = snapshot.GetAiExposedFunctions().Select(row => row.Function)
                .Where(function => !function.IsCoordinationOnly &&
                    (function.SupportsAutomaticInvocation || function.SupportsDirectInvocation || function.SupportsDeferredApprovalRequest))
                .ToArray();
            var skills = snapshot.Skills.Where(skill => skill.IsEnabled && skill.IsOnline).ToArray();
            var requiredFunctions = request.RequiredFunctions.Where(value => !string.IsNullOrWhiteSpace(value))
                .Select(value => value.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            var requiredCapabilities = request.RequiredCapabilities.Concat(request.CouncilRequest.RequestedOrganicCapabilities)
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Select(value => value.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            var knownFunctions = functions.Select(function => function.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            // A publisher.* key is a capability of a CONNECTED 1-Wire peer, not a LocalGPT
            // organic skill key. Validate against advertised executable peers rather than
            // rejecting every PublisherStudio request at the goal-planning boundary.
            var peerCapabilities = wirePeers.GetPeers()
                .Where(peer => wireConnections.IsConnected(peer.PeerId))
                .SelectMany(peer => peer.Capabilities)
                .Where(capability => capability.IsEnabled && capability.IsOnline)
                .ToArray();
            var knownCapabilities = skills.Select(skill => skill.Key)
                .Concat(peerCapabilities.Select(capability => capability.Key))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var missing = requiredFunctions.Where(key => !knownFunctions.Contains(key))
                .Concat(requiredCapabilities.Where(key => !knownCapabilities.Contains(key)))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var goalTokens = Tokens(text);
            var matchingFunctions = functions
                .Select(function => new { function.Name, Score = Match(goalTokens, function.Name, function.Purpose, function.Parameters) })
                .Where(item => item.Score >= 2 || requiredFunctions.Contains(item.Name, StringComparer.OrdinalIgnoreCase))
                .OrderByDescending(item => item.Score).ThenBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
                .Select(item => item.Name).ToList();
            var matchingSkills = skills
                .Select(skill => new { skill.Key, Score = Match(goalTokens, skill.Key) })
                .Where(item => item.Score >= 2 || requiredCapabilities.Contains(item.Key, StringComparer.OrdinalIgnoreCase))
                .OrderByDescending(item => item.Score).ThenBy(item => item.Key, StringComparer.OrdinalIgnoreCase)
                .Select(item => item.Key).ToList();
            matchingSkills.AddRange(peerCapabilities
                .Select(capability => new { capability.Key,
                    Score = Match(goalTokens, capability.Key, capability.DisplayName, capability.Description) })
                .Where(item => item.Score >= 2 || requiredCapabilities.Contains(item.Key, StringComparer.OrdinalIgnoreCase))
                .OrderByDescending(item => item.Score).ThenBy(item => item.Key, StringComparer.OrdinalIgnoreCase)
                .Select(item => item.Key));
            matchingSkills = matchingSkills.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var ranked = configuredTeams
                .Select(team => new
                {
                    Team = team,
                    Missing = requiredFunctions.Except(team.AllowedAutomaticFunctions.Concat(team.RequiredCompletedFunctions), StringComparer.OrdinalIgnoreCase).Count()
                        + requiredCapabilities.Except(team.PreferredCapabilities, StringComparer.OrdinalIgnoreCase).Count(),
                    Score = Match(goalTokens, team.Key, team.DisplayName, team.Purpose)
                        + team.PreferredCapabilities.Sum(key => Match(goalTokens, key))
                        + team.Roles.Sum(role => Match(goalTokens, role.Role))
                        + team.AllowedAutomaticFunctions.Count(key => matchingFunctions.Contains(key, StringComparer.OrdinalIgnoreCase)) * 2
                })
                .OrderBy(entry => entry.Missing).ThenByDescending(entry => entry.Score)
                .ThenBy(entry => entry.Team.Key, StringComparer.OrdinalIgnoreCase).ToArray();
            // Preserve caller/provider-authoritative model assignments. Council applies configured role assignments;
            // the goal layer never silently switches to a different remote provider or grants new tool permissions.
            var models = RequestedModelKeys(request.CouncilRequest);
            // Provider candidates are supplied by the Council runtime, never inferred from catalog prose.
            var installed = new List<MultiModelCouncilModelCandidate>();
            IReadOnlyList<MultiModelCouncilModelCandidate> inventory = [];
            var smallModelKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var fallbackMinimumBillions = 0;
            if (models.Count == 0)
            {
                var preferredKeys = configuration.CurrentValue.AICore?.PreferredCouncilModelKeys ?? [];
                fallbackMinimumBillions = ReadFallbackMinimumModelBillionParameters();
                inventory = await council.GetCandidatesAsync(cancellationToken).ConfigureAwait(false);
                installed = OrderFallbackCandidates(
                    inventory
                        // Newly pulled Ollama models are installed but are intentionally not marked
                        // as user-configured. The goal planner must see them just like Council does.
                        // Explicit role bindings remain authoritative below; this is not a rewrite.
                        .Where(candidate => candidate.IsInstalled || (candidate.IsConfigured && !candidate.IsLocal)),
                    preferredKeys, fallbackMinimumBillions, out smallModelKeys);
            }
            // A team whose distinct-assignment roles need more models than this run can supply would only fail inside
            // Council role assignment. Unstaffable teams are never auto-selected; an explicitly preserved one is reported.
            var availableModelCount = models.Count > 0 ? models.Count : installed.Count;
            var selected = SelectGoalTeam(request, configuredTeams,
                ranked.Select(entry => (entry.Team, entry.Missing, entry.Score)).ToList(),
                requiredFunctions.Length + requiredCapabilities.Length > 0, availableModelCount, missing);
            if (selected is null)
                missing.Add("CouncilTeam");

            var discoveredModels = new List<ProviderModelReference>();
            if (models.Count == 0)
            {
                // Concurrency is not participant count. Let the persisted role assignment policy
                // determine participant needs independently of MaxParallelModels.
                var requiredParticipants = selected is null ? 1 : Math.Max(staffing.Estimate(selected).MinimumDistinctModels, selected.Roles
                    .Where(role => role.HumanParticipationMode != HumanParticipationMode.HumanOnly)
                    .Select(role => Math.Max(1, role.MinimumAiParticipants))
                    .DefaultIfEmpty(1).Max());
                var assignedKeys = selected?.Roles
                    .Where(role => role.HumanParticipationMode != HumanParticipationMode.HumanOnly &&
                        (role.AiSelectionMode is CouncilRoleAiSelectionMode.AssignedModels or CouncilRoleAiSelectionMode.AssignedModelsRandomRange))
                    .SelectMany(role => role.AssignedModelKeys)
                    .Where(key => !string.IsNullOrWhiteSpace(key))
                    .ToHashSet(StringComparer.OrdinalIgnoreCase)
                    ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (assignedKeys.Count > 0)
                {
                    var identity = new ProviderModelIdentity();
                    foreach (var key in assignedKeys.OrderBy(value => value, StringComparer.OrdinalIgnoreCase))
                    {
                        // Resolve before filtering offline hosts. Losing one of two hosts must not disambiguate a bare name.
                        var candidate = identity.ResolveEquivalentCandidate(key, inventory, out _);
                        if (candidate is null || !installed.Contains(candidate))
                        {
                            // Do not silently replace a missing exact host/model binding
                            // with an unrelated newly installed model.
                            missing.Add("AssignedModelUnavailable");
                            continue;
                        }
                        if (!discoveredModels.Any(model => model.SelectionKey.Equals(candidate.SelectionKey, StringComparison.OrdinalIgnoreCase)))
                            discoveredModels.Add(candidate.ToReference());
                    }
                }
                else
                    discoveredModels = installed.Take(requiredParticipants).Select(candidate => candidate.ToReference()).ToList();
                models.AddRange(discoveredModels.Select(model => model.SelectionKey));
                var preferences = configuration.CurrentValue.AICore?.PreferredCouncilModelKeys ?? [];
                foreach (var model in discoveredModels)
                {
                    var priority = preferences.FindIndex(key => string.Equals(key, model.SelectionKey, StringComparison.OrdinalIgnoreCase));
                    var skippedSmall = smallModelKeys.Count(key => !discoveredModels.Any(item => item.SelectionKey.Equals(key, StringComparison.OrdinalIgnoreCase)));
                    var reason = assignedKeys.Count > 0 ? "saved team assignment"
                        : priority >= 0 ? $"user-preferred priority {priority + 1}"
                        : $"installed-model fallback (largest first; {skippedSmall} model(s) below {fallbackMinimumBillions}B parameters skipped)";
                    logger.LogInformation("Goal {GoalId} selected {ModelKey}: {SelectionReason}, team={TeamKey}.",
                        request.CouncilRequest.RunId, model.SelectionKey, reason, selected?.Key);
                }
            }
            if (models.Count == 0)
                missing.Add("CouncilParticipants");

            // The signed caller specified one receiving editor and artifact. The selected Council can reason about
            // that task without letting a planning response add unrelated teams or additional external effects.
            var scopedWorkbook = IsVerifiedWorkbookGoal(request.CouncilRequest.ExternalProjectContextJson,
                request.RequestingPeerId, requiredCapabilities);
            var workflowOwnsDelivery = scopedWorkbook || request.CouncilRequest.RequestsScheduledWorkbook || (request.PreserveSelectedTeam && selected is not null &&
                selected.RequiredCompletedFunctions.Count > 0 && selected.WorkflowSteps.Count(step => step.IsEnabled) > 1);
            var semantic = workflowOwnsDelivery || missing.Contains("AssignedModelUnavailable") ? null
                : await TrySemanticPlanAsync(text, request, configuredTeams, functions, skills,
                    models, cancellationToken).ConfigureAwait(false);
            var source = scopedWorkbook ? "ConfiguredWorkbookDelivery" :
                workflowOwnsDelivery ? "ConfiguredWorkflow" : semantic is null ? "CatalogFallback" : "ModelSemantic";
            var staffableKeys = configuredTeams.Where(team => staffing.CanStaff(team, Math.Max(availableModelCount, models.Count)))
                .Select(team => team.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (!request.PreserveSelectedTeam && semantic is not null)
            {
                var semanticTeam = configuredTeams.FirstOrDefault(team => string.Equals(team.Key,
                    semantic.TeamKey, StringComparison.OrdinalIgnoreCase));
                if (semanticTeam is not null && staffableKeys.Contains(semanticTeam.Key)) selected = semanticTeam;
                else if (semanticTeam is not null)
                    logger.LogWarning("Goal planner proposed team {TeamKey}, which needs more distinct AI models than the {Count} available; keeping team {Selected}.",
                        semanticTeam.Key, Math.Max(availableModelCount, models.Count), selected?.Key);
            }
            var validKeys = configuredTeams.Select(team => team.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var steps = semantic?.Steps
                .Where(step => !string.IsNullOrWhiteSpace(step.Objective)
                    && validKeys.Contains(step.TeamKey)
                    && (!request.PreserveSelectedTeam || string.Equals(step.TeamKey, selected?.Key, StringComparison.OrdinalIgnoreCase)))
                .Take(Math.Max(1, runtimePolicy.GetInt("GoalMaximumPlanSteps")))
                .Select((step, index) => new GoalExecutionPlanStep
                {
                    Key = "goal-" + (index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
                    Objective = step.Objective.Trim(),
                    // A planned step for an unstaffable team runs with the selected team instead of failing in role assignment.
                    TeamKey = request.PreserveSelectedTeam || staffableKeys.Contains(step.TeamKey) || selected is null
                        ? step.TeamKey : selected.Key
                }).ToList() ?? [];
            if (steps.Count == 0 && selected is not null)
                steps.Add(new GoalExecutionPlanStep { Key = "goal-1", Objective = text, TeamKey = selected.Key });
            if (semantic is not null)
            {
                matchingFunctions = semantic.Functions.Where(knownFunctions.Contains)
                    .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                matchingSkills = semantic.Capabilities.Where(knownCapabilities.Contains)
                    .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            }

            return new GoalExecutionResult
            {
                GoalId = request.CouncilRequest.RunId,
                GoalText = text,
                SelectedTeamKey = selected?.Key ?? string.Empty,
                SelectedModels = models,
                PlannedModelSelections = discoveredModels,
                AvailableFunctions = matchingFunctions,
                AvailableCapabilities = matchingSkills,
                MissingRequirements = missing.Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
                PlannerSource = source,
                PlanSteps = steps,
                State = GoalExecutionState.Blocked
            };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GoalExecutionService.PlanAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private List<string> RequestedModelKeys(MultiModelCouncilRequest request)
    {
        try
        {
            var identity = new ProviderModelIdentity();
            // Mirror Council participant selection. Preserve an explicit legacy Ollama host in the checkpoint too.
            var keys = request.ModelSelections.Count > 0
                ? request.ModelSelections.Select(model => model.SelectionKey)
                : request.ModelNames.Where(name => !string.IsNullOrWhiteSpace(name)).Select(name =>
                    string.IsNullOrWhiteSpace(request.BaseUri) || identity.LooksProviderQualified(name)
                        ? name.Trim() : identity.CreateSelectionKey("Ollama", request.BaseUri, name));
            return keys.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GoalExecutionService.RequestedModelKeys failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private GoalExecutionResult BlockUnavailableAssignment(GoalExecutionRequest request)
    {
        try
        {
            return new()
    {
        GoalId = request.CouncilRequest.RunId,
        GoalText = string.IsNullOrWhiteSpace(request.GoalText) ? request.CouncilRequest.Prompt : request.GoalText,
        SelectedTeamKey = request.CouncilRequest.CouncilTeamKey ?? string.Empty,
        MissingRequirements = ["AssignedModelUnavailable"],
        State = GoalExecutionState.Blocked
    };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GoalExecutionService.BlockUnavailableAssignment failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <inheritdoc />
    public async Task<GoalExecutionResult> ExecuteAsync(GoalExecutionRequest request, CancellationToken cancellationToken = default)
    {
        try
        {
            ArgumentNullException.ThrowIfNull(request);
            ArgumentNullException.ThrowIfNull(request.CouncilRequest);
            cancellationToken.ThrowIfCancellationRequested();
            if (request.CouncilRequest.RunId == Guid.Empty)
                request.CouncilRequest.RunId = Guid.NewGuid();
            var cachedPlan = request.CouncilRequest.PrecomputedGoalPlan;
            if (request.CouncilRequest.UnavailableModelSelections.Count > 0 ||
                (cachedPlan is not null && cachedPlan.GoalId == request.CouncilRequest.RunId &&
                 !RequestedModelKeys(request.CouncilRequest).SequenceEqual(cachedPlan.SelectedModels, StringComparer.OrdinalIgnoreCase)))
                return BlockUnavailableAssignment(request);
            AnnounceGoalAgent(request, "GoalExecution AI", "Observing the original goal and available execution routes.");
            var resourceAdvice = await configurationSteward.AdviseGoalResourcesAsync(request,
                cancellationToken: cancellationToken).ConfigureAwait(false);
            AnnounceGoalAgent(request, "Configuration Steward", resourceAdvice.Reason);
            if (!resourceAdvice.IsManual &&
                resourceAdvice.RecommendedContextTokens > request.CouncilRequest.MaxContextTokens)
            {
                request.CouncilRequest.MaxContextTokens = resourceAdvice.RecommendedContextTokens;
                // Preserve the selected resource-load setting. A context recommendation is not a new resource-load tier.
                AnnounceGoalAgent(request, "GoalExecution AI",
                    $"Selected the verified benchmark context {resourceAdvice.RecommendedContextTokens:N0} for this run.");
            }
            using var lease = await ledger.AcquireAsync(request.CouncilRequest.RunId, cancellationToken).ConfigureAwait(false);
            var existing = await ledger.LoadAsync(request.CouncilRequest.RunId, cancellationToken).ConfigureAwait(false);
            if (existing is not null)
                return await ContinueAsync(request, existing, retryInterrupted: false, cancellationToken).ConfigureAwait(false);
            var plan = cachedPlan is not null && cachedPlan.GoalId == request.CouncilRequest.RunId
                && string.Equals(cachedPlan.GoalText, request.GoalText, StringComparison.Ordinal)
                && cachedPlan.MissingRequirements.Count == 0
                    ? cachedPlan : await PlanAsync(request, cancellationToken).ConfigureAwait(false);
            request.CouncilRequest.PrecomputedGoalPlan = null;
            request.KeyaccountReviewEnabled = request.CouncilRequest.KeyaccountReviewEnabled;
            request.KeyaccountContinuationLimit = request.CouncilRequest.KeyaccountContinuationLimit;
            var checkpoint = CreateCheckpoint(request, plan);
            if (plan.MissingRequirements.Count > 0)
            {
                checkpoint.State = GoalExecutionState.Blocked;
                await ledger.SaveAsync(checkpoint, cancellationToken).ConfigureAwait(false);
                plan.Checkpoint = checkpoint;
                return plan;
            }
            await ledger.SaveAsync(checkpoint, cancellationToken).ConfigureAwait(false);
            if (request.CouncilRequest.ModelSelections.Count == 0 && request.CouncilRequest.ModelNames.Count == 0)
            {
                request.CouncilRequest.ModelSelections = plan.PlannedModelSelections.ToList();
                request.CouncilRequest.ModelNames = plan.PlannedModelSelections.Select(model => model.ModelName).ToList();
            }
            return await ContinueAsync(request, checkpoint, retryInterrupted: false, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GoalExecutionService.ExecuteAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <inheritdoc />
    public async Task<GoalExecutionCheckpoint?> GetCheckpointAsync(Guid goalId, CancellationToken cancellationToken = default)
    {
        try
        {
            var checkpoint = await ledger.LoadAsync(goalId, cancellationToken).ConfigureAwait(false);
            if (checkpoint?.AwaitingChatFiles == true)
                return await ReconcileChatFilesAsync(goalId, cancellationToken).ConfigureAwait(false);
            return checkpoint is not null && IsWorkbookOnlyVerificationPending(checkpoint)
                ? await ReconcileVerifiedWorkbookGoalAsync(goalId, cancellationToken).ConfigureAwait(false)
                : checkpoint;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GoalExecutionService.GetCheckpointAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <inheritdoc />
    public async Task<GoalExecutionResult> ResumeAsync(Guid goalId, bool confirmInterruptedRetry, CancellationToken cancellationToken = default)
    {
        try
        {
            using var lease = await ledger.AcquireAsync(goalId, cancellationToken).ConfigureAwait(false);
            var checkpoint = await ledger.LoadAsync(goalId, cancellationToken).ConfigureAwait(false)
                ?? throw new KeyNotFoundException("Goal checkpoint not found.");
            var request = RestoreRequest(checkpoint);
            return await ContinueAsync(request, checkpoint, confirmInterruptedRetry, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GoalExecutionService.ResumeAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <inheritdoc />
    public async Task<GoalExecutionResult> ContinueWithNewObjectiveAsync(Guid goalId, string? objective,
        int additionalRounds, CancellationToken cancellationToken = default)
    {
        try
        {
            if (additionalRounds < 1 || additionalRounds > 100)
                throw new ArgumentOutOfRangeException(nameof(additionalRounds), "Select between 1 and 100 new Council rounds per continuation request.");
            using var lease = await ledger.AcquireAsync(goalId, cancellationToken).ConfigureAwait(false);
            var checkpoint = await ledger.LoadAsync(goalId, cancellationToken).ConfigureAwait(false)
                ?? throw new KeyNotFoundException("Goal checkpoint not found.");
            if (checkpoint.State is GoalExecutionState.Running or GoalExecutionState.Interrupted or GoalExecutionState.NeedsApproval)
                throw new InvalidOperationException("Resolve running or interrupted Council work before adding new objectives.");
            var newObjective = (string.IsNullOrWhiteSpace(objective) ? checkpoint.KeyaccountPendingObjective : objective).Trim();
            if (newObjective.Length < 4 || newObjective.Length > 2000)
                throw new ArgumentException("Specify a distinct objective between 4 and 2000 characters.", nameof(objective));
            if (checkpoint.Steps.Any(step => string.Equals(step.Objective.Trim(), newObjective, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("The objective already exists; do not replay an earlier Council operation.");
            // This method is invoked only from the human-approval-gated continuation endpoint.
            // It extends the original goal journal; earlier successful steps are immutable.
            checkpoint.KeyaccountContinuationLimit = checked(checkpoint.KeyaccountContinuationsScheduled + additionalRounds);
            checkpoint.KeyaccountContinuationApproved = true;
            checkpoint.KeyaccountPendingObjective = string.Empty;
            checkpoint.Steps.Add(new GoalExecutionPlanStep
            {
                Key = "keyaccount-manual-" + Guid.NewGuid().ToString("N"),
                Objective = newObjective,
                TeamKey = checkpoint.Steps.LastOrDefault()?.TeamKey ?? checkpoint.RequestedTeamKey
            });
            checkpoint.KeyaccountContinuationsScheduled++;
            checkpoint.State = GoalExecutionState.Running;
            await ledger.SaveAsync(checkpoint, cancellationToken).ConfigureAwait(false);
            return await ContinueAsync(RestoreRequest(checkpoint), checkpoint, retryInterrupted: false, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GoalExecutionService.ContinueWithNewObjectiveAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Extracts comparable terms from user input and persisted capability/team metadata without an embedded task vocabulary.</summary>
    /// <param name="text">Untrusted task or catalog description.</param>
    /// <returns>Normalized significant terms.</returns>
    private HashSet<string> Tokens(string? text)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(text)) return new(StringComparer.OrdinalIgnoreCase);
            var terms = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var buffer = new System.Text.StringBuilder();
            foreach (var character in text)
            {
                if (char.IsLetterOrDigit(character)) buffer.Append(char.ToLowerInvariant(character));
                else Flush();
            }
            Flush();
            return terms;

            void Flush()
            {
                if (buffer.Length >= 4) terms.Add(buffer.ToString());
                buffer.Clear();
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GoalExecutionService.Tokens failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Scores catalog descriptions by concrete token overlap; no application task categories are hardcoded.</summary>
    /// <param name="goalTokens">Significant original goal terms.</param>
    /// <param name="descriptions">Saved team or registered function descriptions.</param>
    /// <returns>The count of matching terms across the descriptors.</returns>
    private int Match(HashSet<string> goalTokens, params string?[] descriptions)
    {
        try
        {
            var searchable = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var description in descriptions)
                searchable.UnionWith(Tokens(description));
            return goalTokens.Count(term => searchable.Contains(term)
                || searchable.Any(candidate => candidate.Length >= 5 && term.Length >= 5
                    && string.Equals(candidate[..5], term[..5], StringComparison.OrdinalIgnoreCase)));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GoalExecutionService.Match failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
