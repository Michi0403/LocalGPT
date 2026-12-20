using DevExpress.AIIntegration.Blazor.Chat;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using System.Diagnostics;
using System.Net;
using System.Text;
using System.Threading.Channels;

namespace LocalGPT.Services
{
    /// <summary>
    /// Coordinates multi model council behavior for the application, centralizing the workflow, policy, and diagnostics needed by its callers.
    /// </summary>
    public sealed partial class MultiModelCouncilService
    {
        /// <summary>
        /// Performs run configured workflow as part of the multi model council service workflow, applying the service's runtime policy, state management, and diagnostics as required.
        /// </summary>
        /// <param name="result">Result value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
        /// <param name="team">Team value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="baseUri">Base uri value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="participants">String dependency used by the multi model council workflow to provide the corresponding application capability.</param>
        /// <param name="bootstrap">Bootstrap value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="modelRoutes">Council hardware road plan dependency used by the multi model council workflow to provide the corresponding application capability.</param>
        /// <param name="maxParallelModels">Max parallel models value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="keepAlive">Keep alive value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="ollamaNumGpu">Ollama num gpu value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="maxContextTokens">Max context tokens value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="modelTimeoutSeconds">Model timeout seconds value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
        /// <returns>The string produced by the operation.</returns>
        private async Task<string> RunConfiguredWorkflowAsync(
            MultiModelCouncilResult result,
            MultiModelCouncilRequest request,
            OrganicCouncilTeamDefinition team,
            string baseUri,
            IReadOnlyList<string> participants,
            string bootstrap,
            IReadOnlyDictionary<string, CouncilHardwareRoadPlan> modelRoutes,
            int maxParallelModels,
            string keepAlive,
            int? ollamaNumGpu,
            int maxContextTokens,
            int modelTimeoutSeconds,
            CancellationToken cancellationToken)
        {
            try
            {
                var configuredSteps = team.WorkflowSteps
                    .Where(step => step.IsEnabled)
                    .OrderBy(step => step.SortOrder)
                    .ThenBy(step => step.Key, StringComparer.OrdinalIgnoreCase)
                    .ToList();
                if (configuredSteps.Count == 0)
                    throw new InvalidOperationException($"Council team '{team.DisplayName}' has no enabled workflow step.");

                var filePolicy = ResolveFileWorkPolicy(runtimePolicy.GetJson<CouncilFileWorkRuntimeParameters>("CouncilFileWorkRuntimeParametersJson"),
                    team.Key, out var additionalFileWorkTeam);
                var configuredFileWork = filePolicy.Enabled && string.Equals(team.Key, filePolicy.TeamKey, StringComparison.OrdinalIgnoreCase) &&
                    configuredSteps.Any(item => item.Key == filePolicy.PlanStepKey) &&
                    configuredSteps.Any(item => item.Key == filePolicy.GenerationStepKey) &&
                    configuredSteps.Any(item => item.Key == filePolicy.VerificationStepKey);
                // Listed development teams take the coordinated route only for new projects with artifacts on;
                // otherwise they run their own workflow exactly as before.
                if (configuredFileWork && additionalFileWorkTeam)
                {
                    configuredFileWork = CanUseAdditionalTeamFileWork(request, team, configuredSteps, filePolicy);
                    if (configuredFileWork)
                    {
                        var routeNotice = $"GoalExecution AI · {team.DisplayName}: coordinated source route (plan, files, recovery, build, verification, ZIP) active.";
                        request.ProgressMessage?.Invoke(routeNotice);
                        request.StreamUpdate?.Invoke("<p class=\"localgpt-stream-status\">" + System.Net.WebUtility.HtmlEncode(routeNotice) + "</p>\n\n");
                    }
                }
                var existingSourceAvailable = false;
                object? technicalAuthority = null;
                if (configuredFileWork)
                {
                    // Provisioning a project is not evidence of existing source. Only a caller-bound
                    // revision with recorded source or explicitly supplied attachments can qualify.
                    existingSourceAvailable = request.AttachedWorkspaceNames.Count > 0;
                    if (!request.CreateProjectForRun && request.ProjectId is Guid selectedProjectId &&
                        selectedProjectId == result.ProjectId && result.ProjectRevisionId is Guid selectedRevisionId)
                    {
                        var selectedProject = await projectService.GetProjectAsync(selectedProjectId, cancellationToken).ConfigureAwait(false);
                        var selectedRevision = selectedProject?.Revisions.FirstOrDefault(item => item.Id == selectedRevisionId);
                        existingSourceAvailable |= selectedRevision is not null &&
                            (!string.IsNullOrWhiteSpace(selectedRevision.SourceSnapshotHash) ||
                             (!string.IsNullOrWhiteSpace(selectedRevision.SourceRootPath) && Directory.Exists(selectedRevision.SourceRootPath) &&
                              selectedProject!.TrackedFiles.Any(item => item.RevisionId == selectedRevisionId && File.Exists(item.AbsolutePath))));
                    }
                    if (!existingSourceAvailable)
                        result.CoordinatedSourceWork = true; // Intent, not proof of a persisted draft or successful artifact.
                    councilSpooler.UpdateIdentity(result);
                    // The same server-owned snapshot reaches Intake, planning and the persisted draft.
                    var goal = string.IsNullOrWhiteSpace(request.GoalText) ? request.Prompt : request.GoalText;
                    var requiredTargets = GetExplicitFileWorkTargets(goal);
                    var excludeDevExpress = runtimePolicy.GetPattern("runtime.codegen.explicit-no-devexpress").IsMatch(goal);
                    var planningStep = configuredSteps.Single(item => item.Key == filePolicy.PlanStepKey);
                    var researchPolicy = councilAutomaticFunctionPolicy.Resolve(team, planningStep, false, request.RequestedOrganicCapabilities);
                    technicalAuthority = await BuildFileWorkAuthorityAsync(result, request, researchPolicy, goal, requiredTargets,
                        excludeDevExpress, 0, planningStep.Phase, cancellationToken).ConfigureAwait(false);
                    var routeReceipt = System.Text.Json.JsonSerializer.Serialize(new
                    {
                        result.RunId, result.ProjectId, result.ProjectRevisionId,
                        CallerSelectedProjectId = request.ProjectId, CallerSelectedRevisionId = request.ProjectRevisionId,
                        request.CreateProjectForRun, ExistingSourceAvailable = existingSourceAvailable,
                        RequiredDotNetTargets = requiredTargets, ExcludeDevExpress = excludeDevExpress
                    });
                    var routeStep = new MultiModelCouncilStep
                    {
                        ModelName = "LocalGPT: source route gate", Role = "Source routing", Phase = "Intake",
                        Content = routeReceipt, VisibleContent = routeReceipt, FileWorkReceiptJson = routeReceipt,
                        StartedAtUtc = DateTime.UtcNow, CompletedAtUtc = DateTime.UtcNow
                    };
                    MultiModelCouncilServiceAddOrderedStep(result, routeStep, logger);
                    request.StepCompleted?.Invoke(routeStep);
                    bootstrap = MultiModelCouncilServiceAppendPromptSection(bootstrap,
                        runtimePolicy.GetString("CouncilFileWorkIdentityHeading"),
                        runtimePolicy.GetString("CouncilFileWorkSourceRouteInstruction") + "\n" + routeReceipt + "\n" +
                        councilText.FileWorkAuthorityForModel(System.Text.Json.JsonSerializer.Serialize(technicalAuthority),
                            result.RouteNeutralRoles.Count != 0), logger);
                }

                var requestedLeader = participants.FirstOrDefault(model => string.Equals(model, request.CouncilLeaderModelName, StringComparison.OrdinalIgnoreCase));
                var leaderModel = SelectHealthyParticipant(result, participants, requestedLeader);
                var roleAssignments = BuildConfiguredRoleAssignments(result, request, team, participants);
                var rolePairings = BuildConfiguredRolePairings(result, request, team, roleAssignments);
                if (team.AllMembersReadinessPreflightMode == CouncilAllMembersReadinessPreflightMode.RoleAwareProbe)
                {
                    await RunConfiguredAllMembersReadinessPreflightAsync(
                        result,
                        request,
                        team,
                        baseUri,
                        participants,
                        bootstrap,
                        modelRoutes,
                        keepAlive,
                        ollamaNumGpu,
                        maxContextTokens,
                        modelTimeoutSeconds,
                        roleAssignments,
                        cancellationToken).ConfigureAwait(false);
                }
                var state = new ConfiguredWorkflowExecutionState(0, 0, string.Empty, string.Empty, string.Empty);
                var workflowRevisions = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                var nextExecutionIsReconsideration = false;
                var nextXRoundCause = string.Empty;

                for (var stepIndex = 0; stepIndex < configuredSteps.Count;)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var firstStep = configuredSteps[stepIndex];
                    if (configuredFileWork && !existingSourceAvailable &&
                        stepIndex > configuredSteps.FindIndex(item => item.Key == filePolicy.PlanStepKey))
                    {
                        // An X-Round may not bypass the source manifest and assignment prerequisites.
                        var notice = runtimePolicy.GetString("CouncilFileWorkPlanPrerequisiteNotice");
                        result.Warnings.Add(notice);
                        request.ProgressMessage?.Invoke(notice);
                        return notice;
                    }
                    if (configuredFileWork && firstStep.Key == filePolicy.PlanStepKey)
                    {
                        var delivered = await RunCoordinatedFileWorkAsync(result, request, team, configuredSteps, filePolicy,
                            baseUri, participants, modelRoutes, maxParallelModels, keepAlive, ollamaNumGpu, maxContextTokens,
                            modelTimeoutSeconds, state.Round, roleAssignments, existingSourceAvailable, technicalAuthority!, cancellationToken).ConfigureAwait(false);
                        if (delivered is not null)
                        {
                            result.CoordinatedSourceWork = true;
                            return delivered;
                        }
                    }
                    if (string.IsNullOrWhiteSpace(firstStep.LoopGroup))
                    {
                        var revision = workflowRevisions.TryGetValue(firstStep.Key, out var previousRevision)
                            ? previousRevision + 1
                            : 1;
                        workflowRevisions[firstStep.Key] = revision;
                        state = await ExecuteConfiguredWorkflowDefinitionAsync(
                            result,
                            request,
                            team,
                            firstStep,
                            baseUri,
                            participants,
                            bootstrap,
                            modelRoutes,
                            maxParallelModels,
                            keepAlive,
                            ollamaNumGpu,
                            maxContextTokens,
                            modelTimeoutSeconds,
                            leaderModel,
                            roleAssignments,
                            rolePairings,
                            state,
                            loopGroup: string.Empty,
                            loopIteration: 1,
                            loopMaximumIterations: 1,
                            workflowRevision: revision,
                            xRoundCause: nextXRoundCause,
                            suppressOrganicFunctions: nextExecutionIsReconsideration,
                            cancellationToken: cancellationToken).ConfigureAwait(false);
                        if (ShouldYieldCouncilPreflightToGoalExecution(result))
                        {
                            var notice = "Configuration Steward / GoalExecution AI: Council yielded a request-size preflight failure before inference. " +
                                "GoalExecution can now plan a smaller verified task or a measured-context retry.";
                            request.ProgressMessage?.Invoke(notice);
                            request.StreamUpdate?.Invoke("<p class=\"localgpt-stream-status\">" + notice + "</p>\n\n");
                            return notice;
                        }
                        nextExecutionIsReconsideration = false;
                        nextXRoundCause = string.Empty;

                        // Curation proves every byte was inventoried, not that the assigned AI
                        // reviewed any source. Require complete, distinct registered file reads
                        // from THIS configured round (including progressive read intervals).
                        if (firstStep.RequiresVerifiedWorkspaceFileRead &&
                            result.Steps.Any(step => string.Equals(step.ModelName, "LocalGPT: workspace curator gate", StringComparison.Ordinal)))
                        {
                            var progress = GetVerifiedWorkspaceReadProgress(
                                result, request, firstStep, bootstrap, cancellationToken);
                            var requiredFiles = Math.Max(1, firstStep.RequiredCompletedWorkspaceFiles);
                            var goalMet = progress.CompletedFiles >= requiredFiles &&
                                (!firstStep.RequireEachWorkspaceArchiveRead ||
                                 (progress.RequiredRoots == 0 || progress.CoveredRoots == progress.RequiredRoots));
                            if (!goalMet)
                            {
                                var configuredSourceRetries = Math.Clamp(
                                    firstStep.MissingWorkspaceFileReadRecoveryAttempts > 0
                                        ? firstStep.MissingWorkspaceFileReadRecoveryAttempts
                                        : firstStep.RetryMissingWorkspaceFileReadOnce ? 1 : 0,
                                    0, runtimePolicy.GetJson<CouncilExecutionRuntimeParameters>(
                                        "CouncilExecutionRuntimeParametersJson").MaximumWorkspaceFileReadRecoveryAttempts);
                                var recoveredSources = configuredSourceRetries > 0 && firstStep.IncludeWorkspaceSourceExcerptsOnRecovery
                                    ? await BuildSourceReviewRecoveryEvidenceAsync(request, bootstrap, firstStep, cancellationToken).ConfigureAwait(false)
                                    : (Evidence: string.Empty, Paths: (IReadOnlyList<string>)Array.Empty<string>(),
                                       Pages: (IReadOnlyList<ChatUploadWorkspaceFileReadResult>)Array.Empty<ChatUploadWorkspaceFileReadResult>());
                                if (firstStep.IncludeWorkspaceSourceExcerptsOnRecovery &&
                                    configuredSourceRetries > 0 && recoveredSources.Paths.Count == 0)
                                    throw new InvalidOperationException($"Configured source review '{firstStep.DisplayName}' requested source excerpts but has no readable extracted source files.");

                                // An empty initial read ledger means the AI has not called the file reader yet.
                                // It must trigger the first source-backed recovery turn, not suppress every
                                // configured retry. Stop ONLY after that turn produces no further verified progress.
                                var stalled = false;
                                for (var sourceRepairRound = 1; sourceRepairRound <= configuredSourceRetries && !goalMet && !stalled; sourceRepairRound++)
                                {
                                    cancellationToken.ThrowIfCancellationRequested();
                                    request.ProgressMessage?.Invoke(
                                        $"Configured source review '{firstStep.DisplayName}' continuing {sourceRepairRound}/{configuredSourceRetries}: " +
                                        $"{progress.CompletedFiles}/{requiredFiles} distinct complete source files, " +
                                        $"{progress.CoveredRoots}/{progress.RequiredRoots} archive roots inspected; " +
                                        $"{progress.ReviewedCharacters:n0} unique source character(s) delivered, " +
                                        $"{progress.TruncatedReadAttempts} truncated read attempt(s).");
                                    var previousProgress = progress;
                                    var nextRevision = workflowRevisions.TryGetValue(firstStep.Key, out var previousSourceReviewRevision)
                                        ? previousSourceReviewRevision + 1 : 1;
                                    workflowRevisions[firstStep.Key] = nextRevision;
                                    state = await ExecuteConfiguredWorkflowDefinitionAsync(
                                        result, request, team, firstStep, baseUri, participants,
                                        bootstrap + Environment.NewLine + recoveredSources.Evidence,
                                        modelRoutes, maxParallelModels, keepAlive, ollamaNumGpu,
                                        maxContextTokens, modelTimeoutSeconds, leaderModel,
                                        roleAssignments, rolePairings, state,
                                        loopGroup: string.Empty, loopIteration: 1,
                                        loopMaximumIterations: 1, workflowRevision: nextRevision,
                                        xRoundCause: firstStep.WorkspaceFileReadRecoveryPromptTemplate,
                                        suppressOrganicFunctions: false, cancellationToken: cancellationToken).ConfigureAwait(false);
                                    if (ShouldYieldCouncilPreflightToGoalExecution(result))
                                    {
                                        var notice = "Configuration Steward / GoalExecution AI: Council yielded a request-size preflight failure before inference. " +
                                            "GoalExecution can now plan a smaller verified task or a measured-context retry.";
                                        request.ProgressMessage?.Invoke(notice);
                                        request.StreamUpdate?.Invoke("<p class=\"localgpt-stream-status\">" + notice + "</p>\n\n");
                                        return notice;
                                    }
                                    // The recovery service read these exact pages and supplied their
                                    // content to this completed model turn. Record server-origin page
                                    // receipts only after a real Council response, never on curator
                                    // hashing alone or when the source text was not delivered.
                                    if (recoveredSources.Pages.Count > 0 && result.Steps.Any(item =>
                                        string.Equals(item.WorkflowStepKey, firstStep.Key, StringComparison.OrdinalIgnoreCase) &&
                                        item.WorkflowRevision == nextRevision &&
                                        string.IsNullOrWhiteSpace(item.Error) &&
                                        !string.IsNullOrWhiteSpace(item.VisibleContent) &&
                                        !string.Equals(item.ModelName, "LocalGPT DXFunction gateway", StringComparison.Ordinal)))
                                    {
                                        foreach (var page in recoveredSources.Pages)
                                        {
                                            result.Steps.Add(new MultiModelCouncilStep
                                            {
                                                Round = firstStep.SortOrder,
                                                Phase = firstStep.Phase + " source recovery",
                                                ModelName = "LocalGPT: source recovery gateway",
                                                Role = "Service-verified source page supplied to the Council; not evidence of knowledge persistence",
                                                WorkflowStepKey = firstStep.Key,
                                                WorkflowRevision = nextRevision,
                                                VisibleContent = "Verified source page supplied to Council",
                                                VerifiedWorkspaceReadMetadataJson = System.Text.Json.JsonSerializer.Serialize(new
                                                {
                                                    succeeded = true,
                                                    truncated = false,
                                                    readProgress = new
                                                    {
                                                        workspaceName = page.WorkspaceName,
                                                        relativePath = page.RelativePath,
                                                        kind = page.Kind,
                                                        characterOffset = page.CharacterOffset,
                                                        charactersReturned = page.CharactersReturned,
                                                        hasMore = page.HasMore
                                                    }
                                                }),
                                                StartedAtUtc = DateTime.UtcNow,
                                                CompletedAtUtc = DateTime.UtcNow
                                            });
                                        }
                                    }
                                    progress = GetVerifiedWorkspaceReadProgress(
                                        result, request, firstStep, bootstrap, cancellationToken);
                                    goalMet = progress.CompletedFiles >= requiredFiles &&
                                        (!firstStep.RequireEachWorkspaceArchiveRead ||
                                         (progress.RequiredRoots == 0 || progress.CoveredRoots == progress.RequiredRoots));
                                    stalled = firstStep.ContinueWorkspaceReviewOnlyOnProgress &&
                                        progress.CompletedFiles <= previousProgress.CompletedFiles &&
                                        progress.CoveredRoots <= previousProgress.CoveredRoots &&
                                        progress.ReviewedCharacters <= previousProgress.ReviewedCharacters &&
                                        progress.TruncatedReadAttempts <= previousProgress.TruncatedReadAttempts;
                                    if (stalled)
                                        logger.LogWarning(
                                            "Council run {RunId} stopped step {StepKey} after a retry added no new source-file coverage or completed archive-root evidence.",
                                            result.RunId, firstStep.Key);
                                }
                                if (!goalMet)
                                {
                                    var warning = $"Configured source review '{firstStep.DisplayName}' remains incomplete: " +
                                        $"{progress.CompletedFiles}/{requiredFiles} distinct fully read files; " +
                                        $"{progress.CoveredRoots}/{progress.RequiredRoots} archive roots. " +
                                        (stalled ? "Further retries stopped because the round made no new verified progress." :
                                            $"The configured {configuredSourceRetries} recovery turns were insufficient.");
                                    result.Warnings.Add(warning);
                                    request.ProgressMessage?.Invoke(warning);
                                    throw new InvalidOperationException(warning);
                                }
                            }
                            request.ProgressMessage?.Invoke(
                                $"Configured source review '{firstStep.DisplayName}' accepted: " +
                                $"{progress.CompletedFiles} distinct complete file(s), " +
                                $"{progress.CoveredRoots}/{progress.RequiredRoots} archive roots; " +
                                $"{progress.ReviewedCharacters:n0} unique source character(s) read.");
                        }

                        var resolution = await ResolveConfiguredXDirectiveAsync(
                            result,
                            request,
                            team,
                            firstStep,
                            configuredSteps,
                            state,
                            baseUri,
                            participants,
                            bootstrap,
                            modelRoutes,
                            keepAlive,
                            ollamaNumGpu,
                            maxContextTokens,
                            modelTimeoutSeconds,
                            leaderModel,
                            cancellationToken).ConfigureAwait(false);
                        state = resolution.State;
                        if (resolution.StopWorkflow)
                            return state.FinalAnswer;
                        if (resolution.JumpStepIndex is int jumpIndex)
                        {
                            stepIndex = jumpIndex;
                            nextExecutionIsReconsideration = resolution.ReconsiderTarget;
                            nextXRoundCause = resolution.Cause;
                            continue;
                        }

                        stepIndex++;
                        continue;
                    }

                    var loopGroup = firstStep.LoopGroup.Trim();
                    var loopSteps = new List<CouncilWorkflowStepDefinition>();
                    while (stepIndex + loopSteps.Count < configuredSteps.Count &&
                           string.Equals(configuredSteps[stepIndex + loopSteps.Count].LoopGroup, loopGroup, StringComparison.OrdinalIgnoreCase))
                    {
                        loopSteps.Add(configuredSteps[stepIndex + loopSteps.Count]);
                    }

                    var maximumIterations = loopSteps.Max(step => Math.Clamp(step.MaximumLoopIterations, 1, runtimePolicy.GetJson<CouncilExecutionRuntimeParameters>("CouncilExecutionRuntimeParametersJson").MaximumLoopIterations));
                    var completionMarker = loopSteps
                        .Select(step => step.LoopCompletionMarker?.Trim() ?? string.Empty)
                        .FirstOrDefault(marker => !string.IsNullOrWhiteSpace(marker)) ?? string.Empty;
                    var completed = false;
                    var xJumpedFromLoop = false;
                    request.ProgressMessage?.Invoke(
                        $"Starting bounded workflow loop '{loopGroup}' with {loopSteps.Count} step(s), up to {maximumIterations} iteration(s)" +
                        (string.IsNullOrWhiteSpace(completionMarker) ? "." : $", stopping when '{completionMarker}' appears."));

                    for (var loopIteration = 1; loopIteration <= maximumIterations && !xJumpedFromLoop; loopIteration++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var completionReportedThisIteration = false;
                        request.ProgressMessage?.Invoke($"Workflow loop '{loopGroup}' iteration {loopIteration}/{maximumIterations} started.");
                        foreach (var loopStep in loopSteps)
                        {
                            var firstLoopStepResultIndex = result.Steps.Count;
                            var revision = workflowRevisions.TryGetValue(loopStep.Key, out var previousRevision)
                                ? previousRevision + 1
                                : 1;
                            workflowRevisions[loopStep.Key] = revision;
                            state = await ExecuteConfiguredWorkflowDefinitionAsync(
                                result,
                                request,
                                team,
                                loopStep,
                                baseUri,
                                participants,
                                bootstrap,
                                modelRoutes,
                                maxParallelModels,
                                keepAlive,
                                ollamaNumGpu,
                                maxContextTokens,
                                modelTimeoutSeconds,
                                leaderModel,
                                roleAssignments,
                                rolePairings,
                                state,
                                loopGroup,
                                loopIteration,
                                maximumIterations,
                                revision,
                                nextXRoundCause,
                                nextExecutionIsReconsideration,
                                cancellationToken).ConfigureAwait(false);
                            if (ShouldYieldCouncilPreflightToGoalExecution(result))
                            {
                                var notice = "Configuration Steward / GoalExecution AI: Council yielded a request-size preflight failure before inference. " +
                                    "GoalExecution can now plan a smaller verified task or a measured-context retry.";
                                request.ProgressMessage?.Invoke(notice);
                                request.StreamUpdate?.Invoke("<p class=\"localgpt-stream-status\">" + notice + "</p>\n\n");
                                return notice;
                            }
                            nextExecutionIsReconsideration = false;
                            nextXRoundCause = string.Empty;

                            var resolution = await ResolveConfiguredXDirectiveAsync(
                                result,
                                request,
                                team,
                                loopStep,
                                configuredSteps,
                                state,
                                baseUri,
                                participants,
                                bootstrap,
                                modelRoutes,
                                keepAlive,
                                ollamaNumGpu,
                                maxContextTokens,
                                modelTimeoutSeconds,
                                leaderModel,
                                cancellationToken).ConfigureAwait(false);
                            state = resolution.State;
                            if (resolution.StopWorkflow)
                                return state.FinalAnswer;
                            if (resolution.JumpStepIndex is int jumpIndex)
                            {
                                stepIndex = jumpIndex;
                                nextExecutionIsReconsideration = resolution.ReconsiderTarget;
                                nextXRoundCause = resolution.Cause;
                                xJumpedFromLoop = true;
                                break;
                            }

                            var configuredStepMarker = loopStep.LoopCompletionMarker?.Trim() ?? string.Empty;
                            if (!string.IsNullOrWhiteSpace(configuredStepMarker) &&
                                string.Equals(configuredStepMarker, completionMarker, StringComparison.OrdinalIgnoreCase) &&
                                ContainsConfiguredLoopCompletionMarker(result.Steps.Skip(firstLoopStepResultIndex), completionMarker))
                            {
                                completionReportedThisIteration = true;
                            }
                        }

                        if (xJumpedFromLoop)
                            break;

                        if (!string.IsNullOrWhiteSpace(completionMarker) && completionReportedThisIteration)
                        {
                            completed = true;
                            request.ProgressMessage?.Invoke(
                                $"Workflow loop '{loopGroup}' completed after iteration {loopIteration}/{maximumIterations}; marker '{completionMarker}' was reported by the configured workflow.");
                            logger.LogInformation(
                                "Council run {RunId} completed configured workflow loop {LoopGroup} after {LoopIteration} of {MaximumIterations} iterations using marker {CompletionMarker}.",
                                result.RunId,
                                loopGroup,
                                loopIteration,
                                maximumIterations,
                                completionMarker);
                            break;
                        }
                    }

                    if (xJumpedFromLoop)
                        continue;

                    if (!string.IsNullOrWhiteSpace(completionMarker) && !completed)
                    {
                        var warning = $"Workflow loop '{loopGroup}' reached its safety limit of {maximumIterations} iteration(s) without completion marker '{completionMarker}'. The run stopped the loop instead of continuing indefinitely.";
                        result.Warnings.Add(warning);
                        request.ProgressMessage?.Invoke(warning);
                        logger.LogWarning(
                            "Council run {RunId} reached the configured safety limit for loop {LoopGroup} without marker {CompletionMarker}.",
                            result.RunId,
                            loopGroup,
                            completionMarker);
                    }

                    stepIndex += loopSteps.Count;
                }

                // Completion recovery uses explicit, persisted function/step rules. No
                // built-in team key, game-specific dependency or implicit retry policy.
                var recoveredCompletion = false;
                var pendingRecoveryRules = team.CompletionRecovery.Rules.ToList();
                // A required function without an explicit rule is still a goal of the team: recover it
                // through the step configured to call it instead of only reporting it as missing at the end.
                pendingRecoveryRules.AddRange(BuildImplicitCompletionRecoveryRules(result, team, configuredSteps));
                var recoveryPassLimit = pendingRecoveryRules.Count;
                // A prerequisite may be recovered by a later rule. Resolve all eligible
                // rules over a bounded number of passes rather than assuming user list order.
                for (var recoveryPass = 0; recoveryPass < recoveryPassLimit &&
                     pendingRecoveryRules.Count > 0; recoveryPass++)
                {
                    var advanced = false;
                    foreach (var rule in pendingRecoveryRules.ToList())
                    {
                        if (HasVerifiedCouncilFunctionResult(result, rule.FunctionName))
                        {
                            pendingRecoveryRules.Remove(rule);
                            advanced = true;
                            continue;
                        }
                        if (rule.PrerequisiteFunctions.Any(name =>
                            !HasVerifiedCouncilFunctionResult(result, name)))
                            continue;
                        pendingRecoveryRules.Remove(rule);
                        advanced = true;
                        var recoveryStep = configuredSteps.FirstOrDefault(step =>
                            string.Equals(step.Key, rule.WorkflowStepKey, StringComparison.OrdinalIgnoreCase));
                        var permitted = recoveryStep is not null && recoveryStep.CanUseOrganicFunctions &&
                            (recoveryStep.AutomaticFunctionPolicyMode != CouncilAutomaticFunctionPolicyMode.StrictStepAllowList ||
                             recoveryStep.AllowedAutomaticFunctions.Contains(rule.FunctionName, StringComparer.OrdinalIgnoreCase)) &&
                            (recoveryStep.AutomaticFunctionPolicyMode != CouncilAutomaticFunctionPolicyMode.StrictTeamAllowList ||
                             team.AllowedAutomaticFunctions.Contains(rule.FunctionName, StringComparer.OrdinalIgnoreCase));
                        if (!permitted || recoveryStep is null)
                        {
                            result.Warnings.Add($"Configured recovery step '{rule.WorkflowStepKey}' cannot invoke required function '{rule.FunctionName}' under its active function policy.");
                            continue;
                        }
                        var maximumAttempts = Math.Clamp(rule.MaximumAttempts, 0,
                            runtimePolicy.GetJson<CouncilExecutionRuntimeParameters>(
                                "CouncilExecutionRuntimeParametersJson").MaximumCompletionRecoveryAttempts);
                        for (var attempt = 1; attempt <= maximumAttempts &&
                             !HasVerifiedCouncilFunctionResult(result, rule.FunctionName); attempt++)
                        {
                            request.ProgressMessage?.Invoke($"Council completion recovery '{rule.FunctionName}': attempt {attempt}/{maximumAttempts} in step '{recoveryStep.Key}'.");
                            var revision = workflowRevisions.TryGetValue(recoveryStep.Key, out var previousRevision)
                                ? previousRevision + 1 : 1;
                            workflowRevisions[recoveryStep.Key] = revision;
                            state = await ExecuteConfiguredWorkflowDefinitionAsync(
                                result, request, team, recoveryStep, baseUri, participants,
                                bootstrap, modelRoutes, maxParallelModels, keepAlive, ollamaNumGpu,
                                maxContextTokens, modelTimeoutSeconds, leaderModel, roleAssignments,
                                rolePairings, state, loopGroup: string.Empty, loopIteration: 1,
                                loopMaximumIterations: 1, workflowRevision: revision,
                                xRoundCause: rule.RecoveryPromptTemplate,
                                suppressOrganicFunctions: false, cancellationToken: cancellationToken).ConfigureAwait(false);
                            if (ShouldYieldCouncilPreflightToGoalExecution(result))
                            {
                                var notice = "Configuration Steward / GoalExecution AI: Council yielded a request-size preflight failure before inference. " +
                                    "GoalExecution can now plan a smaller verified task or a measured-context retry.";
                                request.ProgressMessage?.Invoke(notice);
                                request.StreamUpdate?.Invoke("<p class=\"localgpt-stream-status\">" + notice + "</p>\n\n");
                                return notice;
                            }
                            recoveredCompletion = true;
                        }
                        if (!HasVerifiedCouncilFunctionResult(result, rule.FunctionName))
                            result.Warnings.Add($"Configured completion recovery exhausted for '{rule.FunctionName}'; verification is still missing.");
                    }
                    if (!advanced) break;
                }
                foreach (var blockedRule in pendingRecoveryRules)
                {
                    var missing = blockedRule.PrerequisiteFunctions
                        .Where(name => !HasVerifiedCouncilFunctionResult(result, name));
                    result.Warnings.Add($"Configured recovery for '{blockedRule.FunctionName}' is blocked by missing prerequisite receipts: {string.Join(", ", missing)}.");
                }
                if (recoveredCompletion && team.CompletionRecovery.RepeatFinalAnswerAfterRecovery)
                {
                    var finalStep = configuredSteps.LastOrDefault(step => step.ProducesFinalAnswer);
                    if (finalStep is not null)
                    {
                        var revision = workflowRevisions.TryGetValue(finalStep.Key, out var previousRevision)
                            ? previousRevision + 1 : 1;
                        workflowRevisions[finalStep.Key] = revision;
                        state = await ExecuteConfiguredWorkflowDefinitionAsync(
                            result, request, team, finalStep, baseUri, participants,
                            bootstrap, modelRoutes, maxParallelModels, keepAlive, ollamaNumGpu,
                            maxContextTokens, modelTimeoutSeconds, leaderModel, roleAssignments,
                            rolePairings, state, loopGroup: string.Empty, loopIteration: 1,
                            loopMaximumIterations: 1, workflowRevision: revision,
                            xRoundCause: team.CompletionRecovery.FinalReviewPromptTemplate,
                            suppressOrganicFunctions: false, cancellationToken: cancellationToken).ConfigureAwait(false);
                        if (ShouldYieldCouncilPreflightToGoalExecution(result))
                        {
                            var notice = "Configuration Steward / GoalExecution AI: Council yielded a request-size preflight failure before inference. " +
                                "GoalExecution can now plan a smaller verified task or a measured-context retry.";
                            request.ProgressMessage?.Invoke(notice);
                            request.StreamUpdate?.Invoke("<p class=\"localgpt-stream-status\">" + notice + "</p>\n\n");
                            return notice;
                        }
                    }
                }

                var configuredAnswer = !string.IsNullOrWhiteSpace(state.FinalAnswer)
                    ? state.FinalAnswer
                    : !string.IsNullOrWhiteSpace(state.FallbackAnswer)
                        ? state.FallbackAnswer
                        : "The configured council workflow completed without a substantive visible answer. Review the round prompts, role policies, selected models and local logs.";
                if (!string.IsNullOrWhiteSpace(team.CompletionNoticeTemplate))
                {
                    var completionNotice = team.CompletionNoticeTemplate
                        .Replace("{{RunId}}", result.RunId.ToString("N"), StringComparison.Ordinal)
                        .Replace("{{ExpandedStepCount}}", state.ExpandedStepIndex.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)
                        .Replace("{{TeamName}}", team.DisplayName, StringComparison.Ordinal);
                    request.ProgressMessage?.Invoke(completionNotice);
                    configuredAnswer = $"{configuredAnswer.Trim()}{Environment.NewLine}{Environment.NewLine}---{Environment.NewLine}_{completionNotice}_";
                }
                return await RunConfiguredFollowOnAsync(result, request, team, configuredSteps,
                    configuredAnswer, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogError(
                    ex,
                    "Council run {RunId} failed while executing configured workflow for team {TeamKey}.",
                    result.RunId,
                    team.Key);
                throw;
            }
        }

        /// <summary>Resolves one accepted X-Round directive after a configured workflow step completes.</summary>
        /// <param name="result">Result value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
        /// <param name="team">Team value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="sourceDefinition">Source definition value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="configuredSteps">Council workflow step definition dependency used by the multi model council workflow to provide the corresponding application capability.</param>
        /// <param name="state">State value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="baseUri">Base uri value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="participants">String dependency used by the multi model council workflow to provide the corresponding application capability.</param>
        /// <param name="bootstrap">Bootstrap value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="modelRoutes">Council hardware road plan dependency used by the multi model council workflow to provide the corresponding application capability.</param>
        /// <param name="keepAlive">Keep alive value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="ollamaNumGpu">Ollama num gpu value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="maxContextTokens">Max context tokens value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="modelTimeoutSeconds">Model timeout seconds value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="leaderModel">Leader model value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
        /// <returns>The configured workflow execution state state int jump step index bool stop workflow bool reconsider target string cause produced by the operation.</returns>
        private async Task<(ConfiguredWorkflowExecutionState State, int? JumpStepIndex, bool StopWorkflow, bool ReconsiderTarget, string Cause)> ResolveConfiguredXDirectiveAsync(
            MultiModelCouncilResult result,
            MultiModelCouncilRequest request,
            OrganicCouncilTeamDefinition team,
            CouncilWorkflowStepDefinition sourceDefinition,
            IReadOnlyList<CouncilWorkflowStepDefinition> configuredSteps,
            ConfiguredWorkflowExecutionState state,
            string baseUri,
            IReadOnlyList<string> participants,
            string bootstrap,
            IReadOnlyDictionary<string, CouncilHardwareRoadPlan> modelRoutes,
            string keepAlive,
            int? ollamaNumGpu,
            int maxContextTokens,
            int modelTimeoutSeconds,
            string leaderModel,
            CancellationToken cancellationToken)
        {
            try
            {
                var directive = state.XDirective;
                if (directive is null)
                    return (state, null, false, false, string.Empty);

                var clearedState = state with { XDirective = null };
                switch (directive.Action)
                {
                    case CouncilXRoundAction.ReturnText:
                    {
                        var returned = string.IsNullOrWhiteSpace(directive.Text)
                            ? clearedState.FallbackAnswer
                            : directive.Text.Trim();
                        if (string.IsNullOrWhiteSpace(returned))
                        {
                            result.Warnings.Add($"X-Round text return from '{sourceDefinition.DisplayName}' was empty and therefore did not stop the workflow.");
                            return (clearedState, null, false, false, string.Empty);
                        }

                        request.ProgressMessage?.Invoke(
                            $"X-Round from '{sourceDefinition.DisplayName}' returned an explicit parent result. Earlier round revisions remain immutable in the transcript.");
                        return (clearedState with { FinalAnswer = returned, FallbackAnswer = returned }, null, true, false, directive.Reason);
                    }
                    case CouncilXRoundAction.ReconsiderStep:
                    case CouncilXRoundAction.ReexecuteStep:
                    {
                        var targetIndex = configuredSteps
                            .Select((step, index) => new { step, index })
                            .Where(item => string.Equals(item.step.Key, directive.TargetStepKey, StringComparison.OrdinalIgnoreCase))
                            .Select(item => (int?)item.index)
                            .FirstOrDefault();
                        if (targetIndex is null)
                        {
                            var warning = $"X-Round requested unknown workflow step '{directive.TargetStepKey}'. The current workflow continues instead of guessing a target.";
                            result.Warnings.Add(warning);
                            request.ProgressMessage?.Invoke(warning);
                            return (clearedState, null, false, false, string.Empty);
                        }

                        var sourceIndex = configuredSteps
                            .Select((step, index) => new { step, index })
                            .Where(item => string.Equals(item.step.Key, sourceDefinition.Key, StringComparison.OrdinalIgnoreCase))
                            .Select(item => (int?)item.index)
                            .FirstOrDefault();
                        if (sourceIndex is null || targetIndex.Value > sourceIndex.Value)
                        {
                            var warning = $"X-Round revisit from '{sourceDefinition.Key}' to later step '{directive.TargetStepKey}' was rejected. Revisit control may re-enter the current or an earlier step, but it cannot jump forward across workflow gates.";
                            result.Warnings.Add(warning);
                            request.ProgressMessage?.Invoke(warning);
                            return (clearedState, null, false, false, string.Empty);
                        }

                        var reconsider = directive.Action == CouncilXRoundAction.ReconsiderStep;
                        var cause = string.IsNullOrWhiteSpace(directive.Reason)
                            ? $"{sourceDefinition.Key} requested {directive.Action}."
                            : directive.Reason.Trim();
                        request.ProgressMessage?.Invoke(
                            $"X-Round {directive.Action} routes the workflow from '{sourceDefinition.Key}' to '{configuredSteps[targetIndex.Value].Key}'. " +
                            (reconsider
                                ? "This revision is reasoning-only and cannot repeat DX/organic side effects."
                                : "This revision deliberately re-executes the target's normal configured function policy."));
                        return (clearedState, targetIndex, false, reconsider, cause);
                    }
                    case CouncilXRoundAction.StartSingleModel:
                    {
                        var subtaskText = await RunXRoundSingleModelAsync(
                            result, request, sourceDefinition, directive, baseUri, participants, bootstrap, modelRoutes,
                            keepAlive, ollamaNumGpu, maxContextTokens, modelTimeoutSeconds, leaderModel, cancellationToken).ConfigureAwait(false);
                        if (string.IsNullOrWhiteSpace(subtaskText))
                            return (clearedState, null, false, false, string.Empty);
                        return (clearedState with { PreviousStep = subtaskText, FallbackAnswer = subtaskText }, null, false, false, directive.Reason);
                    }
                    case CouncilXRoundAction.StartCouncil:
                    {
                        var subtaskText = await RunXRoundChildCouncilAsync(
                            result, request, team, sourceDefinition, directive, cancellationToken).ConfigureAwait(false);
                        if (string.IsNullOrWhiteSpace(subtaskText))
                            return (clearedState, null, false, false, string.Empty);
                        return (clearedState with { PreviousStep = subtaskText, FallbackAnswer = subtaskText }, null, false, false, directive.Reason);
                    }
                    default:
                        return (clearedState, null, false, false, string.Empty);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Council run {RunId} failed while resolving X-Round control from step {StepKey}.", result.RunId, sourceDefinition.Key);
                throw;
            }
        }

        /// <summary>Runs one selected parent-Council model as a bounded X-Function subtask and records the returned text as a separate immutable step.</summary>
        /// <param name="result">Result value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
        /// <param name="sourceDefinition">Source definition value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="directive">Directive value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="baseUri">Base uri value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="participants">String dependency used by the multi model council workflow to provide the corresponding application capability.</param>
        /// <param name="bootstrap">Bootstrap value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="modelRoutes">Council hardware road plan dependency used by the multi model council workflow to provide the corresponding application capability.</param>
        /// <param name="keepAlive">Keep alive value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="ollamaNumGpu">Ollama num gpu value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="maxContextTokens">Max context tokens value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="modelTimeoutSeconds">Model timeout seconds value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="leaderModel">Leader model value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
        /// <returns>The string produced by the operation.</returns>
        private async Task<string> RunXRoundSingleModelAsync(
            MultiModelCouncilResult result,
            MultiModelCouncilRequest request,
            CouncilWorkflowStepDefinition sourceDefinition,
            CouncilXRoundDirective directive,
            string baseUri,
            IReadOnlyList<string> participants,
            string bootstrap,
            IReadOnlyDictionary<string, CouncilHardwareRoadPlan> modelRoutes,
            string keepAlive,
            int? ollamaNumGpu,
            int maxContextTokens,
            int modelTimeoutSeconds,
            string leaderModel,
            CancellationToken cancellationToken)
        {
            try
            {
                var requestedModel = directive.ModelName?.Trim() ?? string.Empty;
                var shared = sourceDefinition.ExecutionMode == "SharedContextCouncil";
                if (shared && !participants.Contains(requestedModel, StringComparer.OrdinalIgnoreCase))
                {
                    result.Warnings.Add("Shared X-Round requests require an exact participating route. No replacement was launched.");
                    return string.Empty;
                }
                var selectedModel = shared ? requestedModel : string.IsNullOrWhiteSpace(requestedModel)
                    ? leaderModel
                    : participants.FirstOrDefault(model =>
                        string.Equals(model, requestedModel, StringComparison.OrdinalIgnoreCase) ||
                        model.Contains($"— {requestedModel} @", StringComparison.OrdinalIgnoreCase) ||
                        model.EndsWith($"— {requestedModel}", StringComparison.OrdinalIgnoreCase));
                if (string.IsNullOrWhiteSpace(selectedModel))
                {
                    var warning = $"X-Function requested single model '{requestedModel}', but that model is not already a member of this Council run. No substitute was chosen.";
                    result.Warnings.Add(warning);
                    request.ProgressMessage?.Invoke(warning);
                    return string.Empty;
                }

                var phase = $"X Function · single model · {sourceDefinition.Key}";
                var plan = modelRoutes.TryGetValue(selectedModel, out var configuredPlan)
                    ? configuredPlan
                    : new CouncilHardwareRoadPlan(
                        selectedModel, OneWireHardwareKind.Auto, -1, "Automatic", $"auto:{selectedModel}",
                        request.ResourceLoadPercent, request.MaxOutputTokens, maxContextTokens, ollamaNumGpu, 1);
                MultiModelCouncilStep? step;
                using (ambientContext.PushCouncil(result.RunId, directive.Round, phase, executionIdentity: result.ExecutionIdentity()))
                {
                    step = await RunParticipantAsync(
                        baseUri,
                        selectedModel,
                        participants,
                        directive.Round,
                        phase,
                        "X-Function derived single-model subtask",
                        directive.Prompt,
                        bootstrap,
                        plan.EffectiveMaxOutputTokens,
                        keepAlive,
                        plan.OllamaNumGpu,
                        plan.EffectiveMaxContextTokens,
                        modelTimeoutSeconds,
                        request.StreamUpdate,
                        cancellationToken,
                        allowRecovery: !shared,
                        fallbackPlan: plan,
                        enableAutomaticTools: !shared,
                        progressMessage: request.ProgressMessage).ConfigureAwait(false);
                }

                if (step is null)
                    return string.Empty;
                step.WorkflowStepKey = sourceDefinition.Key;
                step.WorkflowRevision = 1;
                step.XRoundCause = directive.Reason;
                MultiModelCouncilServiceAddOrderedStep(result, step, logger);
                result.LogPath = await WriteLogAsync(result, CancellationToken.None, logger).ConfigureAwait(false);
                request.StepCompleted?.Invoke(step);
                request.ProgressMessage?.Invoke($"X-Function single-model subtask returned from {selectedModel}.");
                return step.VisibleContent?.Trim() ?? string.Empty;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Council run {RunId} failed while running an X-Function single-model subtask.", result.RunId);
                throw;
            }
        }

        /// <summary>Runs another configured Council team as a bounded child X-Function and records the child run identity plus returned text in the parent transcript.</summary>
        /// <param name="result">Result value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
        /// <param name="parentTeam">Parent team value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="sourceDefinition">Source definition value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="directive">Directive value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
        /// <param name="configuredChildDepthOverride">Optional saved team-chain depth bound; ordinary X-Rounds retain their workflow-step bound.</param>
        /// <returns>The string produced by the operation.</returns>
        private async Task<string> RunXRoundChildCouncilAsync(
            MultiModelCouncilResult result,
            MultiModelCouncilRequest request,
            OrganicCouncilTeamDefinition parentTeam,
            CouncilWorkflowStepDefinition sourceDefinition,
            CouncilXRoundDirective directive,
            CancellationToken cancellationToken,
            int? configuredChildDepthOverride = null)
        {
            try
            {
                var teamKey = directive.TeamKey?.Trim() ?? string.Empty;
                if (string.IsNullOrWhiteSpace(teamKey))
                {
                    var warning = $"X-Function from '{sourceDefinition.DisplayName}' requested a child Council without a team key. Configure a default child team or provide teamKey.";
                    result.Warnings.Add(warning);
                    request.ProgressMessage?.Invoke(warning);
                    return string.Empty;
                }

                // X-Rounds use the source step's own bound; configured team chains have
                // their separately saved follow-on bound. Both respect the global cap.
                var maximumDepth = Math.Clamp(
                    configuredChildDepthOverride ?? sourceDefinition.XMaximumChildCouncilDepth,
                    1, runtimePolicy.GetJson<CouncilExecutionRuntimeParameters>(
                        "CouncilExecutionRuntimeParametersJson").MaximumChildCouncilDepth);
                if (request.XRoundChildDepth >= maximumDepth)
                {
                    var warning = $"X-Function child Council '{teamKey}' was not started because step '{sourceDefinition.DisplayName}' allows at most {maximumDepth} nested child-Council level(s).";
                    result.Warnings.Add(warning);
                    request.ProgressMessage?.Invoke(warning);
                    return string.Empty;
                }

                var childPrompt = string.IsNullOrWhiteSpace(directive.Prompt)
                    ? $"Derived Council task requested by parent team '{parentTeam.DisplayName}'. Return a concise text result to the parent Council."
                    : directive.Prompt.Trim();
                var childRequest = new MultiModelCouncilRequest
                {
                    RunId = Guid.NewGuid(),
                    ChatRunId = request.ChatRunId ?? result.RunId,
                    Prompt = childPrompt,
                    ModelNames = request.ModelNames.ToList(),
                    AttachedWorkspaceNames = request.AttachedWorkspaceNames.ToList(),
                    FollowOnTeamLineage = request.FollowOnTeamLineage
                        .Append(parentTeam.Key).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
                    FollowOnChainDepthLimit = configuredChildDepthOverride is int chainMaximumDepth
                        ? Math.Min(request.FollowOnChainDepthLimit ?? int.MaxValue, chainMaximumDepth)
                        : request.FollowOnChainDepthLimit,
                    ModelSelections = request.ModelSelections.ToList(),
                    UnavailableModelSelections = request.UnavailableModelSelections.ToList(),
                    BaseUri = request.BaseUri,
                    MaxRounds = request.MaxRounds,
                    MaxOutputTokens = request.MaxOutputTokens,
                    MaxParallelModels = request.MaxParallelModels,
                    AllowParallelHardwareRoads = request.AllowParallelHardwareRoads,
                    ResourceLoadPercent = request.ResourceLoadPercent,
                    ModelRoutes = request.ModelRoutes.ToList(),
                    MaxContextTokens = request.MaxContextTokens,
                    ModelTimeoutSeconds = request.ModelTimeoutSeconds,
                    OllamaKeepAlive = request.OllamaKeepAlive,
                    OllamaNumGpu = request.OllamaNumGpu,
                    IncludeMemory = request.IncludeMemory,
                    SaveToMemory = false,
                    GenerateImplementationArtifact = false,
                    UseChangeReviewWorkflow = request.UseChangeReviewWorkflow,
                    ProjectId = result.ProjectId ?? request.ProjectId,
                    ProjectTopicId = request.ProjectTopicId,
                    ProjectRevisionId = result.ProjectRevisionId ?? request.ProjectRevisionId,
                    CreateProjectForRun = false,
                    UseOrganicCouncilWorkflow = true,
                    CouncilTeamKey = teamKey,
                    CouncilLeaderModelName = request.CouncilLeaderModelName,
                    RequestedOrganicCapabilities = request.RequestedOrganicCapabilities.ToList(),
                    ExternalProjectContextJson = request.ExternalProjectContextJson,
                    XRoundChildDepth = request.XRoundChildDepth + 1,
                    ProgressMessage = message => request.ProgressMessage?.Invoke($"X child Council {teamKey}: {message}"),
                    StreamUpdate = request.StreamUpdate,
                    StepCompleted = request.StepCompleted
                };
                request.ProgressMessage?.Invoke(
                    $"X-Function starting child Council team '{teamKey}' at depth {childRequest.XRoundChildDepth}/{maximumDepth}. The child has its own run identity and normal approval boundaries.");
                var childResult = await RunAsync(childRequest, cancellationToken).ConfigureAwait(false);
                var returned = childResult.FinalAnswer?.Trim() ?? string.Empty;
                if (string.IsNullOrWhiteSpace(returned))
                    returned = "The child Council completed without a visible text result.";

                var visible = $"### X-Function child Council · {teamKey}{Environment.NewLine}" +
                    $"Child run: `{childResult.RunId}`{Environment.NewLine}{Environment.NewLine}{returned}";
                var parentStep = new MultiModelCouncilStep
                {
                    Round = directive.Round,
                    Phase = $"X Function · child Council · {teamKey}",
                    ModelName = $"Council: {teamKey}",
                    CouncilMembers = result.ModelNames.ToList(),
                    Role = "X-Function derived Council",
                    Content = visible,
                    VisibleContent = visible,
                    StartedAtUtc = childResult.StartedAtUtc,
                    CompletedAtUtc = childResult.CompletedAtUtc ?? DateTime.UtcNow,
                    DurationSeconds = Math.Max(0, ((childResult.CompletedAtUtc ?? DateTime.UtcNow) - childResult.StartedAtUtc).TotalSeconds),
                    WorkflowStepKey = sourceDefinition.Key,
                    WorkflowRevision = 1,
                    XRoundCause = directive.Reason
                };
                MultiModelCouncilServiceAddOrderedStep(result, parentStep, logger);
                result.LogPath = await WriteLogAsync(result, CancellationToken.None, logger).ConfigureAwait(false);
                request.StepCompleted?.Invoke(parentStep);
                return returned;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Council run {RunId} failed while running an X-Function child Council.", result.RunId);
                throw;
            }
        }

        /// <summary>Waits for the local human when the configured source step requires explicit approval of an X-Round control transition.</summary>
        /// <param name="result">Result value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
        /// <param name="team">Team value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="sourceDefinition">Source definition value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="directive">Directive value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
        /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
        private async Task<bool> WaitForXRoundApprovalAsync(
            MultiModelCouncilResult result,
            MultiModelCouncilRequest request,
            OrganicCouncilTeamDefinition team,
            CouncilWorkflowStepDefinition sourceDefinition,
            CouncilXRoundDirective directive,
            CancellationToken cancellationToken)
        {
            try
            {
                var fingerprintSource = $"{result.RunId:N}|{sourceDefinition.Key}|{directive.Id:N}|{directive.Action}|{directive.TargetStepKey}|{directive.TeamKey}|{directive.ModelName}";
                var fingerprint = Convert.ToHexString(
                    System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(fingerprintSource))).ToLowerInvariant();
                var spec = new HumanApprovalRequestSpec(
                    CorrelationId: $"council:x:{result.RunId:N}:{directive.Id:N}",
                    OperationKey: $"council.x.{directive.Action.ToString().ToLowerInvariant()}",
                    Title: $"Approve X-Round {directive.Action} — {sourceDefinition.DisplayName}",
                    Description:
                        $"Council team '{team.DisplayName}' requested X-Round action {directive.Action} from step '{sourceDefinition.Key}'. " +
                        $"Reason: {(string.IsNullOrWhiteSpace(directive.Reason) ? "No reason supplied." : directive.Reason)} " +
                        "Approval changes workflow control only; consequential child/tool actions retain their own normal approval boundaries.",
                    RiskLevel: directive.Action == CouncilXRoundAction.ReexecuteStep ? "Medium" : "Low",
                    Source: nameof(MultiModelCouncilService),
                    RequestedBy: directive.RequestedBy,
                    RequestedRole: "Local owner",
                    CouncilRunId: result.RunId,
                    EarliestCouncilRound: directive.Round,
                    RequiredBeforeCompletion: true,
                    IsSensitive: false,
                    RequestKind: vocabulary.Get().HumanRequestApproval,
                    SuggestedResponsesText: "Approve\nDecline",
                    ResponsePrompt: "Approve or decline this exact X-Round workflow transition.",
                    PrefillText: string.Empty,
                    AllowFreeText: false,
                    ParameterFingerprint: fingerprint,
                    QuestionScope: "Council",
                    GateMode: "Completion",
                    TargetMembersText: string.Empty,
                    RequestedCouncilRound: directive.Round,
                    RequestedCouncilPhase: directive.Phase);

                var waitingNoticeAdded = false;
                while (true)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var gate = await humanCollaboration.AuthorizeOrEnqueueAsync(spec, cancellationToken: cancellationToken).ConfigureAwait(false);
                    if (gate.IsAuthorized)
                    {
                        humanCollaboration.UpdateCouncilRun(result.RunId, directive.Round, directive.Phase);
                        return true;
                    }
                    if (gate.IsDeclined)
                    {
                        var warning = $"Local human declined X-Round action {directive.Action} from '{sourceDefinition.DisplayName}'. The workflow continues normally.";
                        result.Warnings.Add(warning);
                        request.ProgressMessage?.Invoke(warning);
                        return false;
                    }

                    if (!waitingNoticeAdded)
                    {
                        var visible = $"Council paused for approval of X-Round action **{directive.Action}** from `{sourceDefinition.Key}`. Use Approvals & team to approve or decline the exact transition.";
                        var waitingStep = new MultiModelCouncilStep
                        {
                            Round = directive.Round,
                            Phase = directive.Phase,
                            ModelName = "LocalGPT: X-Round approval",
                            CouncilMembers = result.ModelNames.ToList(),
                            Role = "Human X-Round gate",
                            Content = visible,
                            VisibleContent = visible,
                            StartedAtUtc = DateTime.UtcNow,
                            CompletedAtUtc = DateTime.UtcNow,
                            WorkflowStepKey = sourceDefinition.Key,
                            XRoundCause = directive.Reason
                        };
                        MultiModelCouncilServiceAddOrderedStep(result, waitingStep, logger);
                        request.StepCompleted?.Invoke(waitingStep);
                        waitingNoticeAdded = true;
                    }

                    humanCollaboration.UpdateCouncilRun(result.RunId, directive.Round, $"Awaiting X-Round approval: {directive.Action}", true);
                    var changed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                    void HandleChanged() => changed.TrySetResult(true);
                    humanCollaboration.Changed += HandleChanged;
                    try
                    {
                        var fallback = Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
                        await Task.WhenAny(changed.Task, fallback).ConfigureAwait(false);
                    }
                    finally
                    {
                        humanCollaboration.Changed -= HandleChanged;
                    }
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Council run {RunId} failed while waiting for X-Round human approval.", result.RunId);
                throw;
            }
        }

        /// <summary>
        /// Let the owning GoalExecutionService regain control on a deterministic provider
        /// preflight failure. A completed model step or possible external side effect
        /// prevents automatic replay; the existing receipt/approval workflow remains authoritative.
        /// </summary>
        private bool ShouldYieldCouncilPreflightToGoalExecution(MultiModelCouncilResult result)
        {
            try
            {
                var failed = result.Steps.Any(step =>
                    !string.IsNullOrWhiteSpace(step.Error) &&
                    step.Error.Contains("OllamaContextBudgetExceeded;", StringComparison.OrdinalIgnoreCase));
                if (!failed || result.Artifacts.Count > 0)
                    return false;
                // A genuine participating model result, not a health/preflight notice,
                // must never be discarded just to satisfy a context estimator.
                var usefulWork = result.Steps.Any(step =>
                    string.IsNullOrWhiteSpace(step.Error) &&
                    !step.ModelName.StartsWith("LocalGPT:", StringComparison.OrdinalIgnoreCase) &&
                    !step.ModelName.StartsWith("Human:", StringComparison.OrdinalIgnoreCase) &&
                    (!string.IsNullOrWhiteSpace(step.VisibleContent) ||
                     !string.IsNullOrWhiteSpace(step.Content)));
                return !usefulWork;
            }
            catch (Exception exception)
            {
                logger.LogWarning(exception,
                    "Council run {RunId} could not classify safe preflight handoff; preserving ordinary execution.", result.RunId);
                return false;
            }
        }

    }
}
