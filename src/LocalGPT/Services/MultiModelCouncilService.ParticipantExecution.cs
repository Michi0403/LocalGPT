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
        /// Performs run participant as part of the multi model council service workflow, applying the service's runtime policy, state management, and diagnostics as required.
        /// </summary>
        /// <param name="baseUri">Base uri value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="modelName">Model name value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="councilMembers">String dependency used by the multi model council workflow to provide the corresponding application capability.</param>
        /// <param name="round">Round value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="phase">Phase value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="role">Role value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="prompt">Prompt value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="bootstrap">Bootstrap value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="maxOutputTokens">Max output tokens value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="keepAlive">Keep alive value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="ollamaNumGpu">Ollama num gpu value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="maxContextTokens">Max context tokens value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="modelTimeoutSeconds">Model timeout seconds value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="streamUpdate">Stream update value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
        /// <param name="allowRecovery">Value indicating whether allow recovery should apply to this operation.</param>
        /// <param name="fallbackPlan">Fallback plan value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="progressMessage">Progress message value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="useRunConfiguration">Value indicating whether use run configuration should apply to this operation.</param>
        /// <param name="enableAutomaticTools">Whether provider-native/DX automatic tool metadata is exposed for this exact workflow step.</param>
        /// <param name="automaticFunctionAllowList">Optional exact registered-function allow-list for this workflow step.</param>
        /// <param name="roleComplianceRetryCount">Number of bounded corrective retries allowed for generic refusal or non-performance of the assigned role task.</param>
        /// <param name="finalAnswerRecoveryEnabled">Whether a separate provider turn may recover a missing final answer after streamed thinking/tool activity.</param>
        /// <param name="finalAnswerRecoveryMaxOutputTokens">Maximum output-token budget for the optional final-answer recovery turn.</param>
        /// <param name="requestOutputCeiling">Optional output limit for this unit of work, applied after acquiring the live hardware road.</param>
        /// <param name="preferVisibleAnswer">Request a visible-answer-first response when the provider supports it.</param>
        /// <param name="pinnedAuthor">Require the selected installed route and revision before sending a guest draft.</param>
        /// <returns>The multi model council step produced by the operation.</returns>
        private async Task<MultiModelCouncilStep?> RunParticipantAsync(
            string baseUri,
            string modelName,
            IReadOnlyList<string> councilMembers,
            int round,
            string phase,
            string role,
            string prompt,
            string bootstrap,
            int maxOutputTokens,
            string keepAlive,
            int? ollamaNumGpu,
            int maxContextTokens,
            int modelTimeoutSeconds,
            Action<string>? streamUpdate,
            CancellationToken cancellationToken,
            bool allowRecovery = true,
            CouncilHardwareRoadPlan? fallbackPlan = null,
            Action<string>? progressMessage = null,
            bool useRunConfiguration = true,
            bool enableAutomaticTools = true,
            IReadOnlyCollection<string>? automaticFunctionAllowList = null,
            int roleComplianceRetryCount = 1,
            bool finalAnswerRecoveryEnabled = true,
            int finalAnswerRecoveryMaxOutputTokens = 8192,
            int? requestOutputCeiling = null,
            bool preferVisibleAnswer = false,
            MultiModelCouncilModelCandidate? pinnedAuthor = null)
        {
            CouncilContextDelivery? projectContext = null;
            try
            {
                var started = DateTime.UtcNow;
                var stopwatch = Stopwatch.StartNew();
                var providerModel = await providerModels.ResolveAsync(modelName, cancellationToken).ConfigureAwait(false);
                if (pinnedAuthor is not null && (!providerModel.IsReachable || !providerModel.CanParticipateInChat ||
                    providerModel.SelectionKey != pinnedAuthor.SelectionKey || providerModel.ProviderKind != pinnedAuthor.ProviderKind ||
                    providerModel.RevisionDigest != pinnedAuthor.RevisionDigest || string.IsNullOrWhiteSpace(providerModel.RevisionDigest)))
                {
                    logger.LogWarning("Guest draft skipped because the selected author or revision is no longer available.");
                    return null;
                }
                var providerLacksNativeTools = providerModel.ProviderKind.Equals(ProviderModelKinds.Ollama, StringComparison.OrdinalIgnoreCase) &&
                    providerModel.Capabilities.Length > 0 &&
                    !providerModel.Capabilities.Contains("tools", StringComparer.OrdinalIgnoreCase);
                if (providerLacksNativeTools && (automaticFunctionAllowList is null ||
                    automaticFunctionAllowList.Contains("dxai.tools.invoke", StringComparer.OrdinalIgnoreCase)))
                    enableAutomaticTools = false;
                var councilRunId = ambientContext.Current.CouncilRunId;
                var current = ambientContext.Current;
                using var participantScope = current.ExecutionIdentity is { McpScope: { } scope } identity &&
                    councilRunId is Guid activeRun && scope.RunId == activeRun
                    ? ambientContext.PushCouncil(activeRun, current.CouncilRound, current.Phase, current.CorrelationId,
                        identity with { McpScope = scope with { Role = role, ModelKey = providerModel.SelectionKey } })
                    : null;
                var roundSkipToken = councilRunId is Guid runId
                    ? runConfigurations.GetRoundCancellationToken(runId, round, phase)
                    : CancellationToken.None;
                var providerOllamaNumGpu = providerModel.ProviderKind.Equals(ProviderModelKinds.Ollama, StringComparison.OrdinalIgnoreCase)
                    ? ollamaNumGpu
                    : null;
                var executionPlan = fallbackPlan ?? new CouncilHardwareRoadPlan(
                    modelName,
                    providerOllamaNumGpu == 0 ? OneWireHardwareKind.Cpu : OneWireHardwareKind.Auto,
                    providerOllamaNumGpu == 0 ? 0 : -1,
                    providerOllamaNumGpu == 0 ? "CPU" : "Automatic",
                    providerOllamaNumGpu == 0 ? "cpu:0:CPU" : $"auto:{modelName}",
                    100,
                    maxOutputTokens,
                    maxContextTokens,
                    providerOllamaNumGpu,
                    1);
                ICouncilModelRequestLease? runtimeLease = null;
                var participantRequestStarted = false;
                var awaitingInitialProviderResponse = false;
                var initialProviderResponseObserved = false;
                var startupWaitSeconds = 0;

                async Task<(MultiModelCouncilStep? Step, PlannerTransportFailure? Failure)> RetryAsync(
                    string message, PlannerTransportFailure? failure)
                {
                    var policy = new ParticipantRetryPolicy(enableAutomaticTools, automaticFunctionAllowList,
                        roleComplianceRetryCount, finalAnswerRecoveryEnabled, finalAnswerRecoveryMaxOutputTokens,
                        requestOutputCeiling, preferVisibleAnswer, pinnedAuthor);
                    var step = await RetryParticipantWithSafeLimitsAsync(
                        baseUri, modelName, councilMembers, round, phase, role, prompt, bootstrap,
                        maxOutputTokens, keepAlive, maxContextTokens, modelTimeoutSeconds,
                        streamUpdate, cancellationToken, message, executionPlan, policy).ConfigureAwait(false);
                    if (step != null) step.PlanningRetry = new(failure);
                    // A host refusal leaves the original failure intact. A lost retry result leaves a gap.
                    return (step, policy.Started ? null : failure);
                }

                try
                {
                    OllamaThinkingChoice? effort = null;
                    if (useRunConfiguration && councilRunId is Guid activeRunId)
                    {
                        runtimeLease = await runConfigurations
                            .AcquireModelRequestAsync(activeRunId, modelName, executionPlan, cancellationToken)
                            .ConfigureAwait(false);
                        executionPlan = runtimeLease.Plan;
                        if (!runtimeLease.IsEnabled)
                        {
                            stopwatch.Stop();
                            var skipped = new MultiModelCouncilStep
                            {
                                Round = round,
                                Phase = phase,
                                ModelName = modelName,
                                ProviderName = providerModel.ProviderName,
                                ProviderEndpoint = providerModel.Endpoint,
                                ProviderModelName = providerModel.ModelName,
                                CouncilMembers = councilMembers.ToList(),
                                Role = role,
                                Content = $"_{modelName} was disabled for this running Council session before its next request started._",
                                VisibleContent = $"_{modelName} was disabled for this running Council session before its next request started._",
                                StartedAtUtc = started,
                                CompletedAtUtc = DateTime.UtcNow,
                                DurationSeconds = stopwatch.Elapsed.TotalSeconds
                            };
                            ApplyHardwarePlan(skipped, executionPlan);
                            progressMessage?.Invoke($"Skipped {modelName} because run-scoped settings revision {runtimeLease.Revision} disabled this member before its request started.");
                            return skipped;
                        }

                        if (requestOutputCeiling is int workCeiling)
                            executionPlan = executionPlan with { EffectiveMaxOutputTokens = Math.Min(executionPlan.EffectiveMaxOutputTokens, Math.Max(64, workCeiling)) };
                        maxOutputTokens = executionPlan.EffectiveMaxOutputTokens;
                        maxContextTokens = executionPlan.EffectiveMaxContextTokens;
                        ollamaNumGpu = executionPlan.OllamaNumGpu;
                        var currentRunConfiguration = runConfigurations.Get(activeRunId);
                        if (!preferVisibleAnswer && providerModel.ProviderKind == ProviderModelKinds.Ollama &&
                            performancePresets is not null && currentRunConfiguration?.HardwarePerformancePresetId is Guid presetId &&
                            currentRunConfiguration.Revision == runtimeLease.Revision)
                        {
                            var preset = await performancePresets.GetPresetAsync(presetId, cancellationToken).ConfigureAwait(false);
                            effort = preset?.EffortFor(providerModel);
                        }
                        if (currentRunConfiguration is { IsRunning: true })
                            modelTimeoutSeconds = Math.Clamp(currentRunConfiguration.ModelTimeoutSeconds, runtimePolicy.GetJson<CouncilExecutionRuntimeParameters>("CouncilExecutionRuntimeParametersJson").MinimumModelTimeoutSeconds, runtimePolicy.GetJson<CouncilExecutionRuntimeParameters>("CouncilExecutionRuntimeParametersJson").MaximumModelTimeoutSeconds);
                        var accelerationSummary = providerModel.ProviderKind.Equals(ProviderModelKinds.Ollama, StringComparison.OrdinalIgnoreCase)
                            ? $"Ollama num_gpu={(ollamaNumGpu?.ToString() ?? "auto")}"
                            : $"{providerModel.ProviderName} provider route";
                        progressMessage?.Invoke(
                            $"Starting {modelName}: {phase} / {role} on {executionPlan.LaneKey} at {executionPlan.EffectiveLoadPercent}% of its run-scoped road. " +
                            $"Settings revision {runtimeLease.Revision}; {accelerationSummary}; output={maxOutputTokens}; context={maxContextTokens}.");
                    }

                    if (councilRunId is Guid admissionRunId
                        && providerModel.ProviderKind.Equals(ProviderModelKinds.Ollama, StringComparison.OrdinalIgnoreCase))
                    {
                        // A host that the goal recovery helper marked down in this run is checked once instead of being
                        // sent a full request; an excluded host is not contacted at all. Round recovery continues the slot.
                        var admission = await goalRecovery
                            .AdmitHostAsync(admissionRunId, GetCouncilExecutionHostKey(modelName), modelName, providerModel, cancellationToken)
                            .ConfigureAwait(false);
                        if (!admission.IsAllowed)
                        {
                            stopwatch.Stop();
                            var hostStep = new MultiModelCouncilStep
                            {
                                Round = round,
                                Phase = phase,
                                ModelName = modelName,
                                ProviderName = providerModel.ProviderName,
                                ProviderEndpoint = providerModel.Endpoint,
                                ProviderModelName = providerModel.ModelName,
                                CouncilMembers = councilMembers.ToList(),
                                Role = role,
                                Content = $"**{admission.Message}**",
                                VisibleContent = $"**{admission.Message}**",
                                StartedAtUtc = DateTime.UtcNow,
                                CompletedAtUtc = DateTime.UtcNow,
                                DurationSeconds = 0,
                                Error = admission.Message,
                                HostUnreachable = true
                            };
                            ApplyHardwarePlan(hostStep, executionPlan);
                            progressMessage?.Invoke(admission.Message);
                            streamUpdate?.Invoke(
                                Environment.NewLine + Environment.NewLine + "> " + WebUtility.HtmlEncode(admission.Message) + Environment.NewLine + Environment.NewLine);
                            return hostStep;
                        }
                    }

                    if (requestOutputCeiling is int unitCeiling)
                    {
                        maxOutputTokens = Math.Min(maxOutputTokens, Math.Max(64, unitCeiling));
                        executionPlan = executionPlan with { EffectiveMaxOutputTokens = maxOutputTokens };
                    }
                    // DurationSeconds is provider execution time, not time spent waiting for this host/lane lease.
                    // This keeps small-model timing comparable in large sequential-per-host Councils.
                    started = DateTime.UtcNow;
                    stopwatch.Restart();
                    participantRequestStarted = true;
                    using var participantCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, roundSkipToken);
                    participantCts.CancelAfter(TimeSpan.FromSeconds(modelTimeoutSeconds));
                    if (ambientContext.Current.ExecutionIdentity is { } execution)
                    {
                        projectContext = await knowledgeService.PrepareCouncilContextAsync(execution, role, maxContextTokens, participantCts.Token).ConfigureAwait(false);
                        if (councilRunId is Guid activeCouncil)
                            projectContext.NativeToolParticipant = new(activeCouncil, role, providerModel.SelectionKey,
                                providerModel.IsReachable ? providerModel.RevisionDigest : string.Empty);
                    }
                    using var client = providerModels.CreateChatClient(
                        providerModel,
                        keepAlive,
                        maxContextTokens,
                        TimeSpan.FromSeconds(modelTimeoutSeconds + 15),
                        providerModel.ProviderKind.Equals(ProviderModelKinds.Ollama, StringComparison.OrdinalIgnoreCase)
                            ? ollamaNumGpu
                            : null,
                        enableAutomaticTools: enableAutomaticTools,
                        automaticFunctionAllowList: automaticFunctionAllowList,
                        fitContextToRequest: true, contextDelivery: projectContext);

                    if (councilRunId.HasValue && providerModel.ProviderKind.Equals(ProviderModelKinds.Ollama, StringComparison.OrdinalIgnoreCase))
                    {
                        startupWaitSeconds = Math.Clamp(
                            runtimePolicy.GetJson<CouncilExecutionRuntimeParameters>("CouncilExecutionRuntimeParametersJson").MaximumProviderStartupWaitSeconds,
                            1, modelTimeoutSeconds);
                    }

                    var participantBootstrap = bootstrap;
                    var observedContributionIds = new HashSet<Guid>();
                    if (councilRunId is Guid heartbeatRunId)
                    {
                        // A direct message queued after the phase heartbeat but before this participant
                        // starts belongs to the shared Council context. Include it from the beginning
                        // without claiming/restarting this model. Only a model that was already streaming
                        // may atomically claim the immediate interrupt path below.
                        var queuedHeartbeatMessages = (await humanCollaboration
                            .ReadQueuedContributionsAsync(heartbeatRunId, round, cancellationToken)
                            .ConfigureAwait(false))
                            .Where(item => item.HumanRole.Equals("Direct user message", StringComparison.OrdinalIgnoreCase))
                            .ToList();
                        if (queuedHeartbeatMessages.Count > 0)
                        {
                            foreach (var contribution in queuedHeartbeatMessages)
                                observedContributionIds.Add(contribution.Id);
                            participantBootstrap = MultiModelCouncilServiceAppendPromptSection(
                                participantBootstrap,
                                "Queued direct user messages for the current Council heartbeat",
                                BuildHumanContributionBriefing(queuedHeartbeatMessages),
                                logger);
                            progressMessage?.Invoke(
                                $"Included {queuedHeartbeatMessages.Count} queued direct user heartbeat message(s) in {modelName}'s initial context without restarting the model.");
                        }
                    }

                    var messages = new List<ChatMessage>();
                    if (!string.IsNullOrWhiteSpace(participantBootstrap))
                        messages.Add(new ChatMessage(ChatRole.System, participantBootstrap));
                    var asciiGuidance = asciiExperience.BuildModelGuidance();
                    if (!string.IsNullOrWhiteSpace(asciiGuidance))
                        messages.Add(new ChatMessage(ChatRole.System, asciiGuidance));
                    var compactOllamaPrompt = maxContextTokens <= 8192 &&
                        providerModel.ProviderKind.Equals(ProviderModelKinds.Ollama, StringComparison.OrdinalIgnoreCase);
                    var neutralIdentity = ambientContext.Current.ExecutionIdentity?.RouteNeutralRoles?.Contains(role) == true;
                    var systemPrompt = councilText.MultiModelCouncilServiceCreateCouncilSystemPrompt(modelName, councilMembers, logger, compactOllamaPrompt, neutralIdentity);
                    messages.Add(new ChatMessage(ChatRole.System, systemPrompt));
                    if (projectContext != null)
                        foreach (var reference in projectContext.References.Values)
                            messages.Add(new ChatMessage(ChatRole.User, reference));
                    if (councilRunId is Guid browserRunId && browserRuns?.ForParticipant(browserRunId) is { } advice)
                    {
                        messages.Add(new ChatMessage(ChatRole.User, advice));
                        streamUpdate?.Invoke("\n\n_Tiny Council · untrusted suggestions supplied for review._\n\n");
                    }
                    messages.Add(new ChatMessage(ChatRole.User, prompt));
                    logger.LogInformation("Council request assembly for {Model} in {Phase}: bootstrap {BootstrapChars}, participant policy {PolicyChars}, task {TaskChars}, context {ContextTokens}, compact {Compact}.",
                        modelName, phase, participantBootstrap?.Length ?? 0, systemPrompt.Length, prompt.Length, maxContextTokens, compactOllamaPrompt);

                    var allContent = new StringBuilder();
                    var finalAttemptContent = string.Empty;
                    var liveInputRestarts = 0;
                    var providerAttempts = 0;
                    const int maximumLiveInputRestarts = 12;

                    ArgumentNullException.ThrowIfNull(client);
                    ArgumentNullException.ThrowIfNull(messages);

                    while (true)
                    {
                        var streamId = Guid.NewGuid().ToString("N");
                        var streamPanelOpened = streamUpdate is not null;
                        var continuationLabel = liveInputRestarts == 0 ? "live output" : $"live continuation {liveInputRestarts}";
                        streamUpdate?.Invoke($"<details class=\"council-step council-live\" data-localgpt-stream-id=\"{streamId}\" open><summary>{WebUtility.HtmlEncode($"{modelName} — {phase} / {role} {continuationLabel}")}</summary>\n\n");
                        if (liveInputRestarts == 0)
                        {
                            var toolAvailability = !enableAutomaticTools
                                ? providerLacksNativeTools ? "unavailable on this model" : "disabled for this workflow step"
                                : automaticFunctionAllowList is not { Count: > 0 }
                                    ? "all registered policy-approved automatic functions directly"
                                    : automaticFunctionAllowList.Contains("dxai.tools.invoke", StringComparer.OrdinalIgnoreCase)
                                        ? $"preferred direct tools {string.Join(", ", automaticFunctionAllowList.Where(name => !name.StartsWith("dxai.tools.", StringComparison.OrdinalIgnoreCase)))}; full catalog via broker"
                                        : $"strictly restricted to {string.Join(", ", automaticFunctionAllowList)}";
                            streamUpdate?.Invoke(
                                $"> **Knowledge & capability state:** automatic/native tools are **{toolAvailability}**. " +
                                "Local/project/role evidence already supplied in the prompt is passive context and does not create a function-call event. Any active DX/native function call is rendered in this same provider stream.\n\n");
                        }

                        var attemptBuilder = new StringBuilder();
                        // 6.9.4: every Council participant stream is a bounded workflow step with its own failure policy, so the
                        // repetition guard is always on here (before, only three game phases forced it and e.g. "Trainer commands"
                        // loops ran until the token limit). The general operator switch still governs non-Council chat streams.
                        var repetitionWatchdog = new ProviderStreamRepetitionWatchdog(catalog, logger, forceEnabled: true);
                        using var streamCts = CancellationTokenSource.CreateLinkedTokenSource(participantCts.Token);
                        using var monitorCts = CancellationTokenSource.CreateLinkedTokenSource(participantCts.Token);
                        var liveInputSignal = new TaskCompletionSource<IReadOnlyList<HumanCouncilContribution>>(
                            TaskCreationOptions.RunContinuationsAsynchronously);
                        var monitorTask = councilRunId is Guid monitoredRunId
                            ? MonitorLiveCouncilInputAsync(
                                monitoredRunId,
                                round,
                                BuildLiveInputConsumerKey(modelName, phase, role),
                                observedContributionIds,
                                liveInputSignal,
                                streamCts,
                                monitorCts.Token)
                            : Task.CompletedTask;

                        IReadOnlyList<HumanCouncilContribution>? liveContributions = null;
                        var streamCompletedWithoutLiveInput = false;
                        try
                        {
                            providerAttempts++;
                            await foreach (var update in client.GetStreamingResponseAsync(
                                messages,
                                new ChatOptions
                                {
                                    MaxOutputTokens = Math.Clamp(maxOutputTokens, catalog.MinOutputTokens, catalog.MaxOutputTokens),
                                    Temperature = 0.2f,
                                    AdditionalProperties = preferVisibleAnswer
                                        ? new AdditionalPropertiesDictionary
                                        {
                                            [OllamaThinkingChatClient.PreferVisibleAnswerOption] = true
                                        }
                                        : effort is null ? null : new AdditionalPropertiesDictionary
                                        {
                                            [OllamaThinkingChoice.Option] = effort
                                        }
                                },
                                streamCts.Token).WithCancellation(streamCts.Token).ConfigureAwait(false))
                            {
                                var isStatusUpdate = councilRuntime.IsLocalGptStreamingStatusUpdate(update.Text, logger);
                                // Only the first native request is eligible for a startup handoff. A later
                                // provider turn may follow an already executed function and is not replay-safe.
                                if (startupWaitSeconds > 0 && !initialProviderResponseObserved)
                                {
                                    if (isStatusUpdate && update.Text?.Contains("Waiting for the local runtime to accept the stream...", StringComparison.Ordinal) == true && !awaitingInitialProviderResponse)
                                    {
                                        awaitingInitialProviderResponse = true;
                                        participantCts.CancelAfter(TimeSpan.FromSeconds(Math.Min(startupWaitSeconds, Math.Max(1d, modelTimeoutSeconds - stopwatch.Elapsed.TotalSeconds))));
                                    }
                                    else if (awaitingInitialProviderResponse &&
                                        ((isStatusUpdate && update.Text?.Contains("Ollama accepted the request.", StringComparison.Ordinal) == true) ||
                                         (!isStatusUpdate && !string.IsNullOrEmpty(update.Text))))
                                    {
                                        awaitingInitialProviderResponse = false;
                                        initialProviderResponseObserved = true;
                                        participantCts.CancelAfter(TimeSpan.FromSeconds(Math.Max(1d, modelTimeoutSeconds - stopwatch.Elapsed.TotalSeconds)));
                                    }
                                }
                                streamUpdate?.Invoke(update.Text ?? string.Empty);
                                if (!isStatusUpdate)
                                {
                                    attemptBuilder.Append(update.Text);
                                    allContent.Append(update.Text);
                                    var repetitionFailure = repetitionWatchdog.Observe(update.Text);
                                    if (repetitionFailure is not null)
                                    {
                                        var loopedAttempt = attemptBuilder.ToString();
                                        var salvagedAttempt = repetitionWatchdog.TrimRepeatedTail(loopedAttempt);
                                        if (!string.IsNullOrWhiteSpace(salvagedAttempt) && salvagedAttempt.Length < loopedAttempt.Length)
                                        {
                                            // The model printed the same block again and again. Keep everything before the loop plus its first
                                            // copy as this participant's answer, stop only this provider request and continue the workflow.
                                            var removedCharacters = loopedAttempt.Length - salvagedAttempt.Length;
                                            attemptBuilder.Length = salvagedAttempt.Length;
                                            allContent.Length -= removedCharacters;
                                            streamCts.Cancel();
                                            logger.LogWarning(
                                                "Council repetition watchdog stopped {ModelName} in {Phase}/{Role}: {PeriodTokens}-token cycle at {Agreement:P1} agreement after {ObservedSeconds:0.0}s; kept the first copy and removed {RemovedCharacters} repeated characters.",
                                                modelName,
                                                phase,
                                                role,
                                                repetitionFailure.PeriodTokens,
                                                repetitionFailure.Agreement,
                                                repetitionFailure.ObservedSeconds,
                                                removedCharacters);
                                            progressMessage?.Invoke(
                                                $"Repetition watchdog stopped a repeated-output loop from {modelName} during {phase}; LocalGPT kept the first copy as the answer and continues the workflow.");
                                            streamUpdate?.Invoke(
                                                $"\n\n> **LocalGPT repetition watchdog:** {WebUtility.HtmlEncode(modelName)} kept printing the same text. Only this provider request was stopped; " +
                                                $"the first copy is kept as the answer and {removedCharacters} repeated characters were removed from it. {WebUtility.HtmlEncode(repetitionFailure.Message)}\n\n");
                                            break;
                                        }

                                        logger.LogWarning(
                                            "Council repetition watchdog stopped {ModelName} in {Phase}/{Role}: {PeriodTokens}-token cycle at {Agreement:P1} agreement after {ObservedSeconds:0.0}s; no character-exact first copy could be kept.",
                                            modelName,
                                            phase,
                                            role,
                                            repetitionFailure.PeriodTokens,
                                            repetitionFailure.Agreement,
                                            repetitionFailure.ObservedSeconds);
                                        progressMessage?.Invoke(
                                            $"Repetition watchdog stopped runaway generation from {modelName} during {phase}; LocalGPT will preserve the partial stream and apply the configured workflow failure policy without an immediate same-model retry.");
                                        streamUpdate?.Invoke(
                                            $"\n\n> **LocalGPT repetition watchdog:** sustained repeated generation was detected and only this provider request is being stopped. " +
                                            $"The partial stream remains evidence; LocalGPT will not immediately restart this same looping provider request. {WebUtility.HtmlEncode(repetitionFailure.Message)}\n\n");
                                        streamCts.Cancel();
                                        throw repetitionFailure;
                                    }
                                }

                                foreach (var providerTrace in councilRuntime.BuildUserVisibleProviderTrace(update, logger))
                                {
                                    streamUpdate?.Invoke(providerTrace);
                                    attemptBuilder.Append(providerTrace);
                                    allContent.Append(providerTrace);
                                }
                            }

                            // A user message can arrive after Ollama emitted its last token but before
                            // LocalGPT has finalized the participant. Give the synchronous service
                            // notification a short grace window and honor it instead of silently
                            // accepting the old answer.
                            // OllamaThinkingChatClient absorbs the framework-level ReadLineAsync cancellation
                            // so debugger-attached overnight Councils are not paused by a user-unhandled
                            // TaskCanceledException. Re-surface the caller-owned cancellation here, in LocalGPT
                            // user code, where the existing round-skip / run-stop / participant-timeout handlers
                            // below can classify it correctly without losing timeout recovery semantics.
                            if (streamCts.IsCancellationRequested && !liveInputSignal.Task.IsCompletedSuccessfully)
                                participantCts.Token.ThrowIfCancellationRequested();

                            if (!liveInputSignal.Task.IsCompleted)
                            {
                                await Task.WhenAny(
                                    liveInputSignal.Task,
                                    Task.Delay(TimeSpan.FromMilliseconds(250), CancellationToken.None))
                                    .ConfigureAwait(false);
                            }

                            if (liveInputSignal.Task.IsCompletedSuccessfully)
                                liveContributions = await liveInputSignal.Task.ConfigureAwait(false);
                            else
                                streamCompletedWithoutLiveInput = true;
                        }
                        catch (OperationCanceledException) when (
                            liveInputSignal.Task.IsCompletedSuccessfully &&
                            !participantCts.IsCancellationRequested &&
                            !cancellationToken.IsCancellationRequested)
                        {
                            liveContributions = await liveInputSignal.Task.ConfigureAwait(false);
                        }
                        finally
                        {
                            monitorCts.Cancel();
                            try
                            {
                                await monitorTask.ConfigureAwait(false);
                            }
                            catch (OperationCanceledException) when (monitorCts.IsCancellationRequested || participantCts.IsCancellationRequested)
                            {
                            }

                            if (streamPanelOpened)
                                streamUpdate?.Invoke($"\n\n</details><!--localgpt-council-stream-complete:{streamId}-->\n\n");
                        }

                        if (streamCompletedWithoutLiveInput || liveContributions is null || liveContributions.Count == 0)
                        {
                            finalAttemptContent = attemptBuilder.ToString();
                            break;
                        }

                        foreach (var contribution in liveContributions)
                            observedContributionIds.Add(contribution.Id);

                        liveInputRestarts++;
                        if (liveInputRestarts > maximumLiveInputRestarts)
                        {
                            logger.LogWarning(
                                "Stopped live-input restarts for Council model {ModelName} after {RestartCount} interruptions in {Phase}.",
                                modelName,
                                maximumLiveInputRestarts,
                                phase);
                            finalAttemptContent = attemptBuilder.ToString();
                            break;
                        }

                        var partial = attemptBuilder.ToString();
                        if (!string.IsNullOrWhiteSpace(partial))
                        {
                            messages.Add(new ChatMessage(
                                ChatRole.Assistant,
                                "Partial response produced before the user interrupted this model:\n\n" +
                                LimitLiveCouncilContext(partial, 24_000)));
                        }

                        messages.Add(new ChatMessage(
                            ChatRole.User,
                            BuildLiveCouncilInterruptionPrompt(liveContributions)));

                        var deliveredMessageCount = liveContributions.Count;
                        streamUpdate?.Invoke(
                            $"> **Live user input delivered to {WebUtility.HtmlEncode(modelName)}.** " +
                            $"LocalGPT atomically assigned {deliveredMessageCount} new direct user message(s) to this active model, added them to its prompt and restarted only this model. " +
                            "The same message remains shared Council heartbeat context for later participants/rounds without restarting every active stream. " +
                            "The following continuation is generated with that input present.\n\n");
                        logger.LogInformation(
                            "Restarting Council model {ModelName} in phase {Phase} after receiving {ContributionCount} live user message(s).",
                            modelName,
                            phase,
                            liveContributions.Count);
                    }

                    var content = allContent.ToString();
                    var thinking = councilText.MultiModelCouncilServiceExtractThinking(content, logger);
                    var visibleContent = councilText.MultiModelCouncilServiceStripThinking(
                        string.IsNullOrWhiteSpace(finalAttemptContent) ? content : finalAttemptContent,
                        logger);
                    if (string.IsNullOrWhiteSpace(visibleContent) && !string.IsNullOrWhiteSpace(thinking))
                        visibleContent = $"_{modelName} returned thinking during {phase}, but no final visible answer. Increase max output tokens or ask for a shorter final answer._";

                    // A guest draft is source text. A self-assessment marker inside it is not a registry update.
                    if (pinnedAuthor is null)
                        visibleContent = await modelSelfAssessment
                            .CaptureAndStripAsync(modelName, visibleContent, participantCts.Token)
                            .ConfigureAwait(false);

                    string? finalAnswerError = null;
                    // The provider preflight reports expected context-capacity failures as
                    // data, not exceptions. Turn that result into a Council failure receipt
                    // so GoalExecutionService can call its existing safe recovery methods.
                    if (visibleContent.Contains("OllamaContextBudgetExceeded;", StringComparison.OrdinalIgnoreCase))
                    {
                        var diagnosticIndex = visibleContent.IndexOf("OllamaContextBudgetExceeded;", StringComparison.OrdinalIgnoreCase);
                        finalAnswerError = visibleContent[diagnosticIndex..].Trim();
                        logger.LogWarning(
                            "Council received Ollama context-fit preflight result for model {Model} during {Phase}; " +
                            "this slot is failed and its goal observer may safely replan after Council returns.",
                            modelName, phase);
                    }
                    var roleComplianceFailureDetected = finalAnswerError is null && MultiModelCouncilServiceLooksLikeGenericRoleRefusal(visibleContent, logger);
                    var roleComplianceSucceeded = !roleComplianceFailureDetected;
                    var remainingRoleComplianceRetries = Math.Clamp(roleComplianceRetryCount, 0, runtimePolicy.GetJson<CouncilExecutionRuntimeParameters>("CouncilExecutionRuntimeParametersJson").MaximumRoleComplianceRetries);
                    while (remainingRoleComplianceRetries > 0 && !roleComplianceSucceeded)
                    {
                        var retryNumber = Math.Clamp(roleComplianceRetryCount, 0, runtimePolicy.GetJson<CouncilExecutionRuntimeParameters>("CouncilExecutionRuntimeParametersJson").MaximumRoleComplianceRetries) - remainingRoleComplianceRetries + 1;
                        progressMessage?.Invoke($"{modelName} did not perform its assigned {role} task. LocalGPT is issuing corrective role retry {retryNumber}/{Math.Clamp(roleComplianceRetryCount, 0, runtimePolicy.GetJson<CouncilExecutionRuntimeParameters>("CouncilExecutionRuntimeParametersJson").MaximumRoleComplianceRetries)} to the same member and role.");
                        streamUpdate?.Invoke($"<p class=\"localgpt-stream-status\"><em>LocalGPT detected generic role non-performance. Corrective same-member retry {retryNumber}/{Math.Clamp(roleComplianceRetryCount, 0, runtimePolicy.GetJson<CouncilExecutionRuntimeParameters>("CouncilExecutionRuntimeParametersJson").MaximumRoleComplianceRetries)} is starting; this is additional model work, not delayed UI rendering.</em></p>\n\n");
                        var complianceRecovery = await MultiModelCouncilServiceRunRoleComplianceRecoveryAsync(
                            client,
                            modelName,
                            phase,
                            role,
                            messages,
                            Math.Clamp(Math.Max(maxOutputTokens, catalog.MinOutputTokens), catalog.MinOutputTokens, catalog.MaxOutputTokens),
                            streamUpdate,
                            participantCts.Token,
                            logger).ConfigureAwait(false);
                        if (!string.IsNullOrWhiteSpace(complianceRecovery.Content))
                            content = $"{content}{Environment.NewLine}{Environment.NewLine}{complianceRecovery.Content}";
                        if (!string.IsNullOrWhiteSpace(complianceRecovery.Thinking))
                            thinking = string.Join(Environment.NewLine, new[] { thinking, complianceRecovery.Thinking }.Where(text => !string.IsNullOrWhiteSpace(text)));
                        if (MultiModelCouncilServiceIsSubstantiveCouncilContent(complianceRecovery.VisibleContent, logger) &&
                            !MultiModelCouncilServiceLooksLikeGenericRoleRefusal(complianceRecovery.VisibleContent, logger))
                        {
                            visibleContent = complianceRecovery.VisibleContent;
                            roleComplianceSucceeded = true;
                            break;
                        }

                        visibleContent = complianceRecovery.VisibleContent;
                        remainingRoleComplianceRetries--;
                    }

                    if (roleComplianceFailureDetected && !roleComplianceSucceeded)
                    {
                        var configuredRetryCount = Math.Clamp(roleComplianceRetryCount, 0, runtimePolicy.GetJson<CouncilExecutionRuntimeParameters>("CouncilExecutionRuntimeParametersJson").MaximumRoleComplianceRetries);
                        finalAnswerError = configuredRetryCount == 0
                            ? $"{modelName} declined or ignored its assigned {role} task and role-compliance retry is disabled for this workflow step."
                            : $"{modelName} declined or ignored its assigned {role} task after {configuredRetryCount} configured corrective retry attempt(s).";
                        visibleContent = $"_{finalAnswerError}_";
                        logger.LogWarning("Council model {ModelName} failed role compliance for {Role} in phase {Phase} after {RetryCount} configured retry attempt(s).", modelName, role, phase, configuredRetryCount);
                    }

                    if (finalAnswerError is null && finalAnswerRecoveryEnabled && MultiModelCouncilServiceIsThinkingOnlyCouncilContent(visibleContent, logger))
                    {
                        progressMessage?.Invoke($"{modelName} returned provider thinking/non-final content without a substantive final answer. LocalGPT is starting the configured final-answer recovery pass.");
                        streamUpdate?.Invoke("<p class=\"localgpt-stream-status\"><em>Provider stream ended without a substantive final answer. The configured final-answer recovery pass is starting now; this is additional model work and does not wait for frontend rendering.</em></p>\n\n");
                        var recovery = await MultiModelCouncilServiceRunFinalOnlyRecoveryAsync(
                            client,
                            modelName,
                            phase,
                            messages,
                            // The recovery may need the whole answer budget (a complete codegen call carries every file), so the
                            // step's recovery ceiling only raises, never lowers, the run's own output budget.
                            Math.Clamp(Math.Min(maxOutputTokens, Math.Clamp(finalAnswerRecoveryMaxOutputTokens, runtimePolicy.GetJson<CouncilExecutionRuntimeParameters>("CouncilExecutionRuntimeParametersJson").MinimumFinalRecoveryOutputTokens, runtimePolicy.GetJson<CouncilExecutionRuntimeParameters>("CouncilExecutionRuntimeParametersJson").MaximumFinalRecoveryOutputTokens)), catalog.MinOutputTokens, catalog.MaxOutputTokens),
                            streamUpdate,
                            participantCts.Token,
                            logger,
                            visibleContent).ConfigureAwait(false);

                        if (!string.IsNullOrWhiteSpace(recovery.Content))
                            content = $"{content}{Environment.NewLine}{Environment.NewLine}{recovery.Content}";
                        if (!string.IsNullOrWhiteSpace(recovery.Thinking))
                            thinking = string.Join(Environment.NewLine, new[] { thinking, recovery.Thinking }.Where(text => !string.IsNullOrWhiteSpace(text)));
                        if (MultiModelCouncilServiceIsSubstantiveCouncilContent(recovery.VisibleContent, logger))
                        {
                            visibleContent = recovery.VisibleContent;
                        }
                        else
                        {
                            finalAnswerError = $"{modelName} did not emit a substantive final answer during {phase}, including the bounded final-answer recovery.";
                            visibleContent = $"_{finalAnswerError}_";
                            logger.LogWarning(
                                "Council model {ModelName} did not emit a substantive final answer during {Phase} after bounded recovery.",
                                modelName,
                                phase);
                        }
                    }

                    if (finalAnswerError is null && !finalAnswerRecoveryEnabled && MultiModelCouncilServiceIsThinkingOnlyCouncilContent(visibleContent, logger))
                    {
                        finalAnswerError = $"{modelName} did not emit a substantive final answer during {phase}; final-answer recovery is disabled for this workflow step.";
                        visibleContent = $"_{finalAnswerError}_";
                    }

                    if (finalAnswerError is null && string.IsNullOrWhiteSpace(visibleContent))
                    {
                        // An empty answer is a failure, not a quiet success: the Error makes FormatStepProgress print a failure block
                        // and lets round recovery classify the slot as an empty answer before the replacement member starts.
                        finalAnswerError = $"{modelName} returned no answer during {phase} (possible model crash, out-of-memory or context overflow).";
                        logger.LogWarning("Council model {ModelName} returned no answer during {Phase}; the member step is marked failed so recovery is visible.", modelName, phase);
                        progressMessage?.Invoke(finalAnswerError);
                    }

                    if (finalAnswerError is null && MultiModelCouncilServiceIsPlaceholderTokenContent(visibleContent, logger))
                    {
                        // Placeholder-only text is how an overflowing model fails; show it as a failed step instead of a consensus.
                        finalAnswerError = $"{modelName} produced placeholder tokens instead of text (likely context or memory overflow for this model) during {phase}.";
                        visibleContent = $"_{finalAnswerError}_";
                        logger.LogWarning("Council model {ModelName} produced placeholder tokens instead of text during {Phase}; the member step is marked failed.", modelName, phase);
                        progressMessage?.Invoke(finalAnswerError);
                    }

                    stopwatch.Stop();
                    var completedStep = new MultiModelCouncilStep
                    {
                        ProviderAttempts = providerAttempts,
                        InputFeedback = projectContext?.NativeToolParticipant?.InputFeedback.Keys.Order(StringComparer.Ordinal).ToArray() ?? [],
                        ProjectContext = projectContext?.Receipt,
                        ExecutionRoute = providerModel.IsReachable
                            ? new(providerModel.SelectionKey, providerModel.RevisionDigest) : null,
                        Round = round,
                        Phase = phase,
                        ModelName = modelName,
                        ProviderName = providerModel.ProviderName,
                        ProviderEndpoint = providerModel.Endpoint,
                        ProviderModelName = providerModel.ModelName,
                        CouncilMembers = councilMembers.ToList(),
                        Role = role,
                        Content = content,
                        VisibleContent = visibleContent,
                        VisibleContentHtmlEncoded = providerModel.ProviderKind.Equals(ProviderModelKinds.Ollama, StringComparison.OrdinalIgnoreCase),
                        Thinking = thinking,
                        StartedAtUtc = started,
                        CompletedAtUtc = DateTime.UtcNow,
                        DurationSeconds = stopwatch.Elapsed.TotalSeconds,
                        Error = finalAnswerError
                    };
                    ApplyHardwarePlan(completedStep, executionPlan);
                    return completedStep;
                }
                catch (OperationCanceledException) when (
                    roundSkipToken.IsCancellationRequested &&
                    !cancellationToken.IsCancellationRequested)
                {
                    stopwatch.Stop();
                    logger.LogInformation(
                        "Council participant {ModelName} stopped because the user skipped round {Round}, phase {Phase}.",
                        modelName,
                        round,
                        phase);
                    return CreateRoundSkippedStep(modelName, councilMembers, round, phase, role, executionPlan);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (OperationCanceledException)
                {
                    stopwatch.Stop();
                    var startupTimeout = awaitingInitialProviderResponse && !initialProviderResponseObserved;
                    var message = startupTimeout
                        ? runtimePolicy.GetString("CouncilProviderStartupTimeoutNotice")
                            .Replace("{Model}", modelName, StringComparison.Ordinal)
                            .Replace("{Seconds}", startupWaitSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)
                        : $"{modelName} exceeded the {modelTimeoutSeconds}s council timeout during {phase}.";
                    logger.LogWarning("{Message}", message);
                    var retryTimedOutMember = allowRecovery && !startupTimeout;
                    var timeoutNotice = retryTimedOutMember ? $"{message} LocalGPT is starting the safe-limit retry for this member." : message;
                    streamUpdate?.Invoke($"<p class=\"localgpt-stream-status\"><em>{WebUtility.HtmlEncode(timeoutNotice)}</em></p>\n\n");
                    runtimeLease?.Dispose();
                    runtimeLease = null;
                    var failure = providerModel.IsReachable
                        ? projectContext?.TransportFailure(new(providerModel.SelectionKey, providerModel.RevisionDigest), true) : null;
                    if (retryTimedOutMember)
                    {
                        var (recovered, remaining) = await RetryAsync(message, failure).ConfigureAwait(false);
                        if (recovered is not null)
                            return recovered;
                        failure = remaining;
                    }
                    var timeoutStep = new MultiModelCouncilStep
                    {
                        InputFeedback = projectContext?.NativeToolParticipant?.InputFeedback.Keys.Order(StringComparer.Ordinal).ToArray() ?? [],
                        ProjectContext = projectContext?.Receipt,
                        PlanningTransportFailure = failure,
                        Round = round,
                        Phase = phase,
                        ModelName = modelName,
                        ProviderName = providerModel.ProviderName,
                        ProviderEndpoint = providerModel.Endpoint,
                        ProviderModelName = providerModel.ModelName,
                        CouncilMembers = councilMembers.ToList(),
                        Role = role,
                        Content = $"**{message}**",
                        VisibleContent = $"**{message}**",
                        StartedAtUtc = started,
                        CompletedAtUtc = DateTime.UtcNow,
                        DurationSeconds = stopwatch.Elapsed.TotalSeconds,
                        Error = startupTimeout ? $"CouncilProviderStartupTimeout;{message}" : message,
                        HostUnreachable = !startupTimeout && IsCouncilHostUnavailableForCurrentRun(modelName)
                    };
                    ApplyHardwarePlan(timeoutStep, executionPlan);
                    return timeoutStep;
                }
                catch (Exception ex)
                {
                    stopwatch.Stop();
                    logger.LogWarning(ex, "Council participant {ModelName} failed in {Phase}.", modelName, phase);
                    // A context rejection is deterministic at this prompt and model limit.
                    // Do not promise or attempt an identical safe-limit retry.
                    const string contextDiagnostic = "OllamaContextBudgetExceeded;";
                    var hasContextDiagnostic = ex.Message.Contains(contextDiagnostic, StringComparison.OrdinalIgnoreCase);
                    var contextOverflow = hasContextDiagnostic ||
                        councilRuntime.OllamaThinkingChatClientIsProviderContextRejection(ex.Message);
                    var chatUnsupported = providerModel.ProviderKind.Equals(ProviderModelKinds.Ollama, StringComparison.OrdinalIgnoreCase) &&
                        councilRuntime.IsOllamaChatUnsupportedError(ex.Message);
                    var failureDetail = ex.Message;
                    if (contextOverflow)
                        failureDetail += $" This route used {maxContextTokens:N0} context tokens. In Chat configuration → AI Council, choose a larger context supported by this model and host, or use a shorter request.";
                    if (chatUnsupported)
                        failureDetail += " Choose a model that supports chat completion for this Council role.";
                    var failureNotice = $"{modelName} failed during {phase}: {failureDetail}";
                    var retryFailedMember = allowRecovery && ex is not (ProviderStreamRepetitionException or CouncilContextConsentException) && !contextOverflow && !chatUnsupported;
                    if (retryFailedMember)
                        failureNotice += " LocalGPT is starting the safe-limit retry for this member.";
                    streamUpdate?.Invoke($"<p class=\"localgpt-stream-status\"><em>{WebUtility.HtmlEncode(failureNotice)}</em></p>\n\n");
                    runtimeLease?.Dispose();
                    runtimeLease = null;
                    var failure = ex is not CouncilContextConsentException && providerModel.IsReachable && (ex is HttpRequestException or TimeoutException ||
                        projectContext?.Receipt.OllamaResponses is [{ Status: >= 400 and <= 599 }])
                        ? projectContext?.TransportFailure(new(providerModel.SelectionKey, providerModel.RevisionDigest), ex is TimeoutException) : null;
                    if (retryFailedMember)
                    {
                        var (recovered, remaining) = await RetryAsync(ex.Message, failure).ConfigureAwait(false);
                        if (recovered is not null)
                            return recovered;
                        failure = remaining;
                    }
                    var failedStep = new MultiModelCouncilStep
                    {
                        InputFeedback = projectContext?.NativeToolParticipant?.InputFeedback.Keys.Order(StringComparer.Ordinal).ToArray() ?? [],
                        ProjectContext = projectContext?.Receipt,
                        PlanningTransportFailure = failure,
                        Round = round,
                        Phase = phase,
                        ModelName = modelName,
                        ProviderName = providerModel.ProviderName,
                        ProviderEndpoint = providerModel.Endpoint,
                        ProviderModelName = providerModel.ModelName,
                        CouncilMembers = councilMembers.ToList(),
                        Role = role,
                        Content = $"**{modelName} failed during {phase}.**{Environment.NewLine}{failureDetail}",
                        VisibleContent = $"**{modelName} failed during {phase}.**{Environment.NewLine}{failureDetail}",
                        StartedAtUtc = started,
                        CompletedAtUtc = DateTime.UtcNow,
                        DurationSeconds = stopwatch.Elapsed.TotalSeconds,
                        Error = ex is CouncilContextConsentException ? $"{MultiModelCouncilStep.ConsentBlockedDiagnostic} {failureDetail}"
                            : chatUnsupported ? $"{MultiModelCouncilStep.ChatUnsupportedDiagnostic} {failureDetail}"
                            : contextOverflow && !hasContextDiagnostic ? $"{contextDiagnostic} {failureDetail}" : failureDetail,
                        RepetitionWatchdogStopped = ex is ProviderStreamRepetitionException,
                        HostUnreachable = ex is not ProviderStreamRepetitionException && IsCouncilHostUnavailableForCurrentRun(modelName)
                    };
                    ApplyHardwarePlan(failedStep, executionPlan);
                    return failedStep;
                }
                finally
                {
                    runtimeLease?.Dispose();
                    if (participantRequestStarted
                        && providerModel.ProviderKind.Equals(ProviderModelKinds.Ollama, StringComparison.OrdinalIgnoreCase)
                        && MultiModelCouncilServiceShouldUnloadAfterParticipant(keepAlive, logger))
                    {
                        // The originating Ollama request already carries keep_alive=0s. Do not issue a second
                        // blocking unload HTTP request on the host-queue critical path after the model has finished.
                        logger.LogDebug("Ollama model {ModelName} completed with keep_alive={KeepAlive}; the runtime request itself owns unload semantics.", providerModel.ModelName, keepAlive);
                    }
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Council participant failed for model {ModelName}, round {Round}, phase {Phase}, role {Role}, max output {MaxOutputTokens}, max context {MaxContextTokens}, timeout {TimeoutSeconds}s.", modelName, round, phase, role, maxOutputTokens, maxContextTokens, modelTimeoutSeconds);
                var failedStep = new MultiModelCouncilStep
                {
                    InputFeedback = projectContext?.NativeToolParticipant?.InputFeedback.Keys.Order(StringComparer.Ordinal).ToArray() ?? [],
                    ProjectContext = projectContext?.Receipt,
                    Round = round,
                    Phase = phase,
                    ModelName = modelName,
                    CouncilMembers = councilMembers.ToList(),
                    Role = role,
                    Content = $"**{modelName} failed before its {phase} request could complete.**{Environment.NewLine}{ex.Message}",
                    VisibleContent = $"**{modelName} failed before its {phase} request could complete.**{Environment.NewLine}{ex.Message}",
                    StartedAtUtc = DateTime.UtcNow,
                    CompletedAtUtc = DateTime.UtcNow,
                    DurationSeconds = 0,
                    Error = ex.Message
                };
                // Provider resolution failed before a trustworthy transport identity existed. Do not
                // mislabel an unknown/cloud route as an Ollama CPU road merely because the global legacy
                // Ollama override was zero.
                ApplyHardwarePlan(failedStep, fallbackPlan ?? new CouncilHardwareRoadPlan(
                    modelName,
                    OneWireHardwareKind.Auto,
                    -1,
                    "Automatic provider route",
                    $"auto:{modelName}",
                    100,
                    maxOutputTokens,
                    maxContextTokens,
                    null,
                    1));
                return failedStep;
            }
        }

        /// <summary>
        /// Performs monitor live council input as part of the multi model council service workflow, applying the service's runtime policy, state management, and diagnostics as required.
        /// </summary>
        /// <param name="councilRunId">Identifier of the council run to use for this operation.</param>
        /// <param name="currentRound">Current round value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="consumerKey">Consumer key value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="observedContributionIds">Guid dependency used by the multi model council workflow to provide the corresponding application capability.</param>
        /// <param name="signal">Signal value supplied to the multi model council operation and used when producing its result.</param>
        /// <param name="streamCancellation">Cancellation token that allows the caller to stop the asynchronous operation.</param>
        /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
        /// <returns>A task that completes when the operation has finished.</returns>
        private async Task MonitorLiveCouncilInputAsync(
            Guid councilRunId,
            int currentRound,
            string consumerKey,
            IReadOnlySet<Guid> observedContributionIds,
            TaskCompletionSource<IReadOnlyList<HumanCouncilContribution>> signal,
            CancellationTokenSource streamCancellation,
            CancellationToken cancellationToken)
        {
            void Deliver(HumanCouncilContribution contribution)
            {
                if (contribution.CouncilRunId != councilRunId ||
                    contribution.EarliestCouncilRound > currentRound ||
                    observedContributionIds.Contains(contribution.Id))
                {
                    return;
                }

                // Direct user input is shared Council heartbeat context, but exactly one currently
                // running model may claim the immediate interrupt/restart. Without this atomic
                // claim every parallel participant subscribed to the same event and restarted.
                if (!humanCollaboration.TryClaimDirectUserMessage(contribution.Id, councilRunId, consumerKey))
                    return;

                if (signal.TrySetResult([contribution]))
                    streamCancellation.Cancel();
            }

            humanCollaboration.DirectUserMessageQueued += Deliver;
            try
            {
                // Catch a message persisted immediately before this model subscribed. This is
                // the only database read performed by the active-stream monitor; subsequent
                // delivery is event-driven and does not compete with Ollama or Blazor rendering.
                var queued = await humanCollaboration
                    .ReadQueuedContributionsAsync(councilRunId, currentRound, cancellationToken)
                    .ConfigureAwait(false);
                var claimedDirectMessage = queued
                    .Where(item =>
                        item.HumanRole.Equals("Direct user message", StringComparison.OrdinalIgnoreCase) &&
                        !observedContributionIds.Contains(item.Id))
                    .FirstOrDefault(item =>
                        humanCollaboration.TryClaimDirectUserMessage(item.Id, councilRunId, consumerKey));
                if (claimedDirectMessage is not null)
                {
                    if (signal.TrySetResult([claimedDirectMessage]))
                        streamCancellation.Cancel();
                    return;
                }

                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
            }
            catch (ObjectDisposedException) when (cancellationToken.IsCancellationRequested)
            {
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Could not monitor live Council user messages for run {CouncilRunId}; the active model stream will continue.", councilRunId);
            }
            finally
            {
                humanCollaboration.DirectUserMessageQueued -= Deliver;
            }
        }

    }
}
