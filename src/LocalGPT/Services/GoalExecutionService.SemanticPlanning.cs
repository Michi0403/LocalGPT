using LocalGPT.BusinessObjects;
using Microsoft.Extensions.AI;
using LocalGPT.WireProtocol;
using System.Text;
using System.Text.Json;

namespace LocalGPT.Services;

/// <summary>Model-assisted, schema-validated goal decomposition using the existing provider-qualified runtime.</summary>
public sealed partial class GoalExecutionService
{
    /// <summary>Uses configured or user-preferred provider routes for goal planning and validates proposals against live catalogs.</summary>
    /// <param name="goalText">Original requested outcome.</param>
    /// <param name="request">Original non-escalating caller constraints.</param>
    /// <param name="configuredTeams">Current persisted teams.</param>
    /// <param name="functions">Registered executable DXFunctions.</param>
    /// <param name="skills">Online organic capabilities.</param>
    /// <param name="models">Selected participant keys, or auto-selected installed keys.</param>
    /// <param name="cancellationToken">Cancels planning.</param>
    /// <returns>Untrusted proposal, or null if model planning cannot be completed.</returns>
    /// <param name="recoveryContext">Optional recorded failure evidence for bounded semantic replanning.</param>
    private async Task<GoalSemanticProposal?> TrySemanticPlanAsync(
        string goalText, GoalExecutionRequest request,
        IReadOnlyCollection<OrganicCouncilTeamDefinition> configuredTeams,
        IReadOnlyCollection<DxaichatFunctionInfo> functions,
        IReadOnlyCollection<OneWireSkillDescriptor> skills,
        IReadOnlyCollection<string> models,
        CancellationToken cancellationToken, string? recoveryContext = null)
    {
        // Types of directory entries are inferred from the existing directory contract, not redefined.
        try
        {
            var candidates = await providerModels.GetCandidatesAsync(cancellationToken).ConfigureAwait(false);
            var preferredKeys = configuration.CurrentValue.AICore?.PreferredCouncilModelKeys ?? [];
            // The caller's selected provider-qualified model is an explicit assignment;
            // it does not need a second Installed+Configured/Preferred declaration to plan.
            // Resolve against the *whole* inventory so an ambiguous bare name cannot
            // accidentally send the goal planner to a different provider or host.
            var modelIdentity = new ProviderModelIdentity();
            var resolved = models.Select(key => modelIdentity.ResolveEquivalentCandidate(key, candidates, out _)).ToList();
            if (resolved.Count == 0 || resolved.Any(candidate => candidate is null || (candidate.IsLocal && !candidate.IsInstalled)))
                return null;
            var selectedCandidates = resolved
                .Select(candidate => candidate!.ToReference())
                .DistinctBy(candidate => candidate.SelectionKey, StringComparer.OrdinalIgnoreCase)
                .ToList();
            await providerModels.InspectSelectedModelCapabilitiesAsync(selectedCandidates, cancellationToken).ConfigureAwait(false);
            var chosen = selectedCandidates
                .Where(candidate => candidate.CanParticipateInChat)
                .OrderBy(candidate =>
                {
                    var index = preferredKeys.FindIndex(key => string.Equals(key,
                        candidate.SelectionKey, StringComparison.OrdinalIgnoreCase));
                    return index >= 0 ? index : int.MaxValue;
                })
                .FirstOrDefault();
            if (chosen is null) return null;
            logger.LogInformation("Goal {GoalId} semantic planner selected {ModelKey}; reason={Reason}.",
                request.CouncilRequest.RunId, chosen.SelectionKey,
                preferredKeys.Contains(chosen.SelectionKey, StringComparer.OrdinalIgnoreCase)
                    ? "user-preferred provider-qualified route"
                    : request.CouncilRequest.ModelSelections.Count == 0 && request.CouncilRequest.ModelNames.Count == 0
                        ? "team assignment or automatic discovery" : "request-supplied route");
            var policy = runtimePolicy.GetJson<ProviderModelRuntimeParameters>("ProviderModelRuntimeParametersJson");
            var road = hardwareRoadPlanner.BuildPlans(request.CouncilRequest.ModelRoutes, [chosen.SelectionKey],
                request.CouncilRequest.MaxOutputTokens, request.CouncilRequest.MaxContextTokens,
                request.CouncilRequest.ResourceLoadPercent, request.CouncilRequest.OllamaNumGpu)[chosen.SelectionKey];
            // Present only a bounded, goal-relevant catalog to the planner. The proposal is
            // still checked against the entire live directory in GoalExecutionService.PlanAsync;
            // this is an inference budget, not an authorization filter.
            var goalTerms = Tokens(goalText);
            var relevantTeams = configuredTeams
                .OrderByDescending(team => string.Equals(team.Key, request.CouncilRequest.CouncilTeamKey,
                    StringComparison.OrdinalIgnoreCase) ? int.MaxValue : Match(goalTerms, team.Key, team.DisplayName, team.Purpose))
                .Take(16).ToList();
            var exposedNames = functions.Select(function => function.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var requiredFunctions = request.RequiredFunctions.Where(exposedNames.Contains).ToArray();
            var relevantFunctions = functions
                .OrderByDescending(function => request.RequiredFunctions.Contains(function.Name, StringComparer.OrdinalIgnoreCase)
                    ? int.MaxValue : Match(goalTerms, function.Name, function.Purpose))
                .Take(48).ToList();
            var connected = wirePeers.GetPeers()
                .Where(peer => wireConnections.IsConnected(peer.PeerId))
                .SelectMany(peer => peer.Capabilities)
                .Where(capability => capability.IsEnabled && capability.IsOnline)
                .OrderByDescending(capability => request.RequiredCapabilities.Contains(capability.Key, StringComparer.OrdinalIgnoreCase)
                    ? int.MaxValue : Match(goalTerms, capability.Key, capability.DisplayName, capability.Description))
                .Take(48).ToList();
            var relevantSkills = skills.OrderByDescending(skill => request.RequiredCapabilities.Contains(skill.Key, StringComparer.OrdinalIgnoreCase)
                ? int.MaxValue : Match(goalTerms, skill.Key)).Take(32).Select(skill => skill.Key).ToList();
            var participantPreview = selectedCandidates.Where(candidate => candidate.CanParticipateInChat)
                .Select(candidate => candidate.SelectionKey).Take(8).ToArray();
            var explicitTeam = request.PreserveSelectedTeam ? request.CouncilRequest.CouncilTeamKey : null;
            var catalog = JsonSerializer.Serialize(new
            {
                goal = goalText,
                previousFailure = recoveryContext,
                explicitTeam,
                requiredFunctions,
                requiredCapabilities = request.RequiredCapabilities,
                teams = relevantTeams.Select(team => new
                {
                    team.Key, team.DisplayName, team.Purpose,
                    roles = team.Roles.Select(role => role.Role),
                    functions = team.AllowedAutomaticFunctions.Where(exposedNames.Contains),
                    capabilities = team.PreferredCapabilities
                }),
                functions = relevantFunctions.Select(function => new { function.Name, function.Purpose }),
                skills = relevantSkills,
                connectedCapabilities = connected.Select(capability => new { capability.Key, capability.DisplayName, capability.Description }),
                participants = participantPreview,
                participantCount = models.Count
            });
            // GoalExecution owns corrective planning. The existing injected provider runtime
            // receives a *database-managed* instruction when called after a failed Council
            // step. This is an actual model instruction, not a commented helper wrapper.
            var plannerInstruction = runtimePolicy.GetString("GoalSemanticPlannerSystemPrompt")
                + Environment.NewLine + runtimePolicy.GetString("HelpEscalatorGlobalInstruction");
            if (!string.IsNullOrWhiteSpace(recoveryContext))
                plannerInstruction += Environment.NewLine +
                    runtimePolicy.GetString("GoalContextRecoveryPlannerInstruction");

            var outputTokens = Math.Min(road.EffectiveMaxOutputTokens, Math.Max(256, runtimePolicy.GetInt("GoalPlannerOutputTokens")));
            var budget = runtimePolicy.GetJson<OllamaRequestBudgetPolicy>("OllamaRequestBudgetPolicyJson");
            var reasoningReserve = string.Equals(chosen.ProviderKind, ProviderModelKinds.Ollama, StringComparison.OrdinalIgnoreCase)
                ? Math.Max(0, budget.ThinkingReserveTokens) : 0;
            var charactersPerToken = budget.CharactersPerToken is > 0.5 and < 16 ? budget.CharactersPerToken : 3.2;
            var safetyMargin = Math.Max(0, budget.ContextSafetyMarginTokens);
            var instructionBytes = Encoding.UTF8.GetByteCount(plannerInstruction);
            if (instructionBytes + Encoding.UTF8.GetByteCount(catalog) >
                (road.EffectiveMaxContextTokens - outputTokens - reasoningReserve - safetyMargin) * charactersPerToken)
            {
                // This JSON has the same keys and full caller constraints. PlanAsync still validates against the live catalogs.
                catalog = JsonSerializer.Serialize(new
                {
                    goal = goalText,
                    previousFailure = recoveryContext,
                    explicitTeam,
                    requiredFunctions,
                    requiredCapabilities = request.RequiredCapabilities,
                    teams = relevantTeams.Take(4).Select(team => new { team.Key }),
                    functions = relevantFunctions.Take(8).Select(function => new { function.Name }),
                    skills = relevantSkills.Take(6),
                    connectedCapabilities = connected.Take(6).Select(capability => new { capability.Key }),
                    participants = participantPreview.Take(2),
                    participantCount = models.Count
                });
                var inputTokens = (int)Math.Ceiling((instructionBytes + Encoding.UTF8.GetByteCount(catalog)) / charactersPerToken);
                var remainingOutput = road.EffectiveMaxContextTokens - inputTokens - reasoningReserve - safetyMargin;
                if (remainingOutput < Math.Min(256, outputTokens))
                {
                    logger.LogInformation("Goal {GoalId} semantic planner context is too small for the compact catalog; using live catalog fallback.",
                        request.CouncilRequest.RunId);
                    return null;
                }
                outputTokens = Math.Min(outputTokens, remainingOutput);
                logger.LogInformation("Goal {GoalId} uses the compact semantic catalog for {ParticipantCount} participants with {OutputTokens} planned output tokens.",
                    request.CouncilRequest.RunId, models.Count, outputTokens);
            }
            using var client = providerModels.CreateChatClient(chosen, policy.DefaultSessionKeepAlive,
                road.EffectiveMaxContextTokens,
                TimeSpan.FromSeconds(Math.Max(10, runtimePolicy.GetInt("GoalPlannerTimeoutSeconds"))),
                road.OllamaNumGpu, enableAutomaticTools: false, throwOnFailure: true, fitContextToRequest: true);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(10,
                runtimePolicy.GetInt("GoalPlannerTimeoutSeconds"))));
            var response = await client.GetResponseAsync(
                [new ChatMessage(ChatRole.System, plannerInstruction),
                 new ChatMessage(ChatRole.User, catalog)],
                new ChatOptions
                {
                    MaxOutputTokens = outputTokens,
                    Temperature = 0f
                }, timeout.Token).ConfigureAwait(false);
            var responseText = response.Text ?? string.Empty;
            // Some compatible model gateways return HTML-encoded JSON (for example
            // {&quot;steps&quot;:...}); decode the transport representation before parsing.
            // Preserve literal ampersands in otherwise valid JSON strings.
            var objectStart = responseText.IndexOf('{');
            if (objectStart >= 0)
            {
                var objectBody = responseText[(objectStart + 1)..].TrimStart();
                if (objectBody.StartsWith("&quot;", StringComparison.OrdinalIgnoreCase) ||
                    objectBody.StartsWith("&#34;", StringComparison.OrdinalIgnoreCase) ||
                    objectBody.StartsWith("&#x22;", StringComparison.OrdinalIgnoreCase) ||
                    objectBody.StartsWith("&amp;quot;", StringComparison.OrdinalIgnoreCase))
                {
                    responseText = System.Net.WebUtility.HtmlDecode(responseText);
                    if (responseText.Contains("&quot;", StringComparison.OrdinalIgnoreCase))
                        responseText = System.Net.WebUtility.HtmlDecode(responseText);
                }
            }
            var start = responseText.IndexOf('{');
            var end = responseText.LastIndexOf('}');
            if (start < 0 || end <= start) return null;
            var json = responseText.Substring(start, end - start + 1);
            // An LLM sometimes emits illustrative ellipses in JSON values, e.g. "teams": ... .
            // Reject that incomplete response as ordinary failed planning *before* invoking the
            // strict JSON parser. Deterministic catalog routing will handle the request.
            if (ContainsInvalidBarePeriod(json))
            {
                logger.LogWarning("Goal {GoalId} semantic model returned incomplete JSON; using catalog fallback.",
                    request.CouncilRequest.RunId);
                return null;
            }
            GoalSemanticProposal? proposal;
            try
            {
                proposal = JsonSerializer.Deserialize<GoalSemanticProposal>(json,
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            }
            catch (JsonException)
            {
                logger.LogWarning("Goal {GoalId} semantic model returned malformed JSON; using catalog fallback.",
                    request.CouncilRequest.RunId);
                return null;
            }
            return proposal is { Steps.Count: > 0, Functions: not null, Capabilities: not null } ? proposal : null;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            // Inference failure must not remove the deterministic capability-based fallback.
            logger.LogWarning(exception, "Semantic planner unavailable for goal {GoalId}; using live catalog fallback.",
                request.CouncilRequest.RunId);
            return null;
        }
    }

    /// <summary>Detects unquoted model placeholders without changing legitimate quoted text.</summary>
    /// <param name="text">Untrusted JSON candidate.</param>
    /// <returns>True when a non-numeric period appears outside a JSON string.</returns>
    private bool ContainsInvalidBarePeriod(string text)
    {
        try
        {
            var quoted = false;
            var escaped = false;
            for (var index = 0; index < text.Length; index++)
            {
                var character = text[index];
                if (quoted)
                {
                    if (escaped) escaped = false;
                    else if (character == '\\') escaped = true;
                    else if (character == '"') quoted = false;
                    continue;
                }
                if (character == '"') { quoted = true; continue; }
                // Bare periods are legal only inside numeric JSON literals, e.g. 1.25.
                // An LLM's placeholder "." or "..." is not a JSON value.
                if (character == '.' && (index == 0 || index + 1 >= text.Length ||
                    !char.IsDigit(text[index - 1]) || !char.IsDigit(text[index + 1])))
                    return true;
            }
            return false;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Failed to inspect semantic-plan response syntax.");
            return true;
        }
    }

}
