using LocalGPT.BusinessObjects;
using Microsoft.Extensions.AI;
using System.Text.Json;

namespace LocalGPT.Services;

/// <summary>
/// Read-only, team-independent final review after every GoalExecution Council subrun.
/// This role is NOT an additional team, function registry or approval authority: it can only
/// propose the next distinct goal. It cannot claim tool writes from its own prose.
/// </summary>
public sealed partial class GoalExecutionService
{
    /// <summary>Checks remaining user intent against observed output and technical evidence, without invoking any tool.</summary>
    private async Task<GoalKeyaccountReview> ReviewKeyaccountCompletionAsync(
        GoalExecutionRequest request, GoalExecutionCheckpoint checkpoint, GoalExecutionPlanStep step,
        MultiModelCouncilResult result, GoalExecutionStepReceipt receipt, CancellationToken cancellationToken)
    {
        var review = new GoalKeyaccountReview { CouncilRunId = result.RunId, StepKey = step.Key,
            Complete = false, NeedsHumanReview = false, Reason = "Keyaccount reviewer unavailable" };
        if (string.IsNullOrWhiteSpace(receipt.Answer))
        {
            review.Reason = "Council step returned no final answer or had participant failures";
            review.NeedsHumanReview = true;
            return review;
        }
        try
        {
            var choices = await providerModels.GetCandidatesAsync(cancellationToken).ConfigureAwait(false);
            // A user-configured reviewer may be independent of the chosen Council team;
            // blank inherits one of its explicit provider selections. Never auto-switch a
            // deliberately configured reviewer to an unrelated provider.
            var reviewerKey = runtimePolicy.GetString("GoalKeyaccountReviewerModelKey")?.Trim();
            // Blank reviewer = a model the run actually used. Installed-but-unslotted Ollama models are
            // IsConfigured=false yet usable by Council, so only an explicit reviewer key requires IsConfigured.
            var identity = new ProviderModelIdentity();
            var usedKeys = result.ModelSelections.Select(model => model.SelectionKey)
                .Concat(checkpoint.ModelSelectionKeys)
                .Where(key => !string.IsNullOrWhiteSpace(key)).ToList();
            var selected = choices.OrderByDescending(candidate => EstimateModelBillionParameters(candidate))
                .ThenByDescending(candidate => candidate.DownloadSizeBytes).FirstOrDefault(candidate =>
                (candidate.IsInstalled || !candidate.IsLocal) &&
                (string.IsNullOrWhiteSpace(reviewerKey)
                    ? usedKeys.Any(key => identity.IsEquivalentCandidate(key, candidate) ||
                        string.Equals(key, candidate.ModelName, StringComparison.OrdinalIgnoreCase))
                    : candidate.IsConfigured &&
                      string.Equals(reviewerKey, candidate.SelectionKey, StringComparison.OrdinalIgnoreCase)));
            if (selected is null)
            {
                logger.LogWarning("Keyaccount review for Council run {RunId} found no reviewer among {CandidateCount} candidates; reviewer setting '{ReviewerKey}', used models: {UsedKeys}.",
                    result.RunId, choices.Count, reviewerKey, string.Join("; ", usedKeys));
                review.NeedsHumanReview = true;
                review.Reason = "Configured Keyaccount reviewer or selected Council model is unavailable";
                return review;
            }
            var policy = runtimePolicy.GetJson<ProviderModelRuntimeParameters>("ProviderModelRuntimeParametersJson");
            var road = hardwareRoadPlanner.BuildPlans(request.CouncilRequest.ModelRoutes, [selected.SelectionKey],
                request.CouncilRequest.MaxOutputTokens, request.CouncilRequest.MaxContextTokens,
                request.CouncilRequest.ResourceLoadPercent, request.CouncilRequest.OllamaNumGpu)[selected.SelectionKey];
            using var client = providerModels.CreateChatClient(selected.ToReference(), policy.DefaultSessionKeepAlive,
                road.EffectiveMaxContextTokens,
                TimeSpan.FromSeconds(Math.Max(10, runtimePolicy.GetInt("GoalPlannerTimeoutSeconds"))),
                road.OllamaNumGpu, enableAutomaticTools: false, throwOnFailure: true, fitContextToRequest: true);
            // The review operates on bounded text and source-attributed receipts. Untrusted Council
            // prose is data only. It does not become a higher-priority instruction or evidence.
            var decisions = await humanCollaboration.GetSourcePlanningDecisionsAsync(result.RunId, cancellationToken).ConfigureAwait(false);
            var setupChoice = decisions.LastOrDefault(decision => decision.OperationKey == MultiModelCouncilService.InitialSetupChoiceOperation);
            var reviewInput = JsonSerializer.Serialize(new
            {
                confirmedSetupRequest = setupChoice is null ? null : new { selectedTask = setupChoice.Answer, userNote = setupChoice.Reason },
                originalGoal = checkpoint.GoalText.Length > 12000 ? checkpoint.GoalText[..12000] : checkpoint.GoalText,
                originalPrompt = checkpoint.Prompt.Length > 12000 ? checkpoint.Prompt[..12000] : checkpoint.Prompt,
                currentObjective = step.Objective,
                plan = checkpoint.Steps.Select(item => new { item.Key, item.Objective }),
                completed = checkpoint.Receipts.Where(item => item.State == GoalExecutionState.Completed)
                    .Select(item => new { item.StepKey, answer = item.Answer.Length > 1500 ? item.Answer[..1500] : item.Answer }).TakeLast(12),
                thisAnswer = receipt.Answer.Length > 10000 ? receipt.Answer[..10000] : receipt.Answer,
                evidence = receipt.Evidence.Where(item => item.ReadOperationId is null).Select(item => new { item.Kind, item.Source, item.Succeeded }),
                dispatchedReads = receipt.Evidence.Where(item => item.ReadOperationId.HasValue)
                    .TakeLast(24).Select(item => new
                    {
                        function = item.Source, item.Succeeded, operation = item.ReadOperationId,
                        observed = readReview?.ForReviewer(selected.IsLocal, result.RunId, item)
                    }),
                approvalGatedDelivery = IsApprovalGatedDeliveryGoal(checkpoint),
                requiredCapabilities = checkpoint.RequiredCapabilities,
                warnings = result.Warnings.Take(16).Select(warning => warning.Length > 500 ? warning[..500] : warning),
                alreadyAdded = checkpoint.KeyaccountContinuationsScheduled,
                requiredVerifiedArtifactCount = checkpoint.KeyaccountExpectedArtifacts,
                verifiedArtifactCount = checkpoint.Receipts.SelectMany(item => item.Evidence)
                    .Where(item => item.Kind == "CouncilArtifact" && item.Succeeded)
                    .Select(item => item.Source).Distinct(StringComparer.OrdinalIgnoreCase).Count(),
                permittedAdditionalRounds = checkpoint.KeyaccountContinuationLimit
            });
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(10, runtimePolicy.GetInt("GoalPlannerTimeoutSeconds"))));
            var response = await client.GetResponseAsync(
                [new ChatMessage(ChatRole.System, runtimePolicy.GetString("GoalKeyaccountManagerSystemPrompt")
                    + Environment.NewLine + runtimePolicy.GetString("HelpEscalatorGlobalInstruction")
                    + (receipt.Evidence.Any(item => item.ReadOperationId.HasValue)
                        ? "\nDispatched reads are service receipts for this run. A successful read proves invocation. When present, observed contains only facts from the matching built-in handler. A null model count is unknown. A read never proves an external effect or file delivery. Do not demand a second call just to prove invocation. Evaluate the stated acceptance criteria, including any explicitly permitted fallback. If evidence cannot establish a required fact and repeating the same read cannot resolve it, ask for human review."
                        : string.Empty)
                    + (IsContextRead(checkpoint, receipt) ? "\nPublisher context is available for this question. It does not by itself require a generated file. Check the original goal against the actual reads and answer. A read cannot prove a write, delivery or other external action." : string.Empty)
                    + (setupChoice is null ? string.Empty : "\nUse confirmedSetupRequest to interpret the current scope of the setup task. If the user requested only a design, assess the design as the deliverable and treat future validation instructions as optional. Live changes still require evidence and approval.")),
                 new ChatMessage(ChatRole.User, reviewInput)],
                new ChatOptions
                {
                    MaxOutputTokens = Math.Min(512, road.EffectiveMaxOutputTokens),
                    Temperature = 0f,
                    AdditionalProperties = new AdditionalPropertiesDictionary
                    {
                        [OllamaThinkingChatClient.PreferVisibleAnswerOption] = true
                    }
                }, timeout.Token).ConfigureAwait(false);
            var text = System.Net.WebUtility.HtmlDecode(response.Text ?? string.Empty);
            using var document = ReadKeyaccountReviewObject(text);
            if (document is null)
            {
                review.NeedsHumanReview = true;
                review.Reason = "Keyaccount reviewer returned no valid JSON review; original Council evidence is preserved";
                logger.LogWarning("Keyaccount reviewer for Council run {RunId} returned no valid bounded JSON review; response content was omitted.", result.RunId);
                return review;
            }
            var data = document.RootElement;
            review.ReviewerResponded = true;
            review.Complete = data.GetProperty("complete").GetBoolean();
            review.NextObjective = ReadString(data, "nextObjective", 2000);
            review.Reason = ReadString(data, "reason", 1000);
            review.NeedsHumanReview = data.TryGetProperty("needsHumanReview", out var human) &&
                human.ValueKind == JsonValueKind.True;
            // Model evaluation is not evidence of external modifications. Only the existing
            // DXFunction/tool approval and artifact contracts may attest those effects.
            // Approval-gated delivery goals are evaluated by ApplyApprovalGatedDeliveryRule from recorded delivery
            // requests; a local file artifact is not the expected evidence for a PublisherStudio text proposal.
            if ((checkpoint.RequiredFunctions.Count > 0 || checkpoint.RequiredCapabilities.Count > 0) &&
                !IsApprovalGatedDeliveryGoal(checkpoint) && !IsContextRead(checkpoint, receipt))
            {
                if (!receipt.Evidence.Any(item => item.Succeeded && item.Kind == "CouncilArtifact"))
                {
                    review.Complete = false;
                    review.NeedsHumanReview = true;
                    review.Reason = "Required external work lacks a recorded generated artifact; review receipts";
                }
            }
            var verifiedFiles = checkpoint.Receipts.SelectMany(item => item.Evidence)
                .Where(item => item.Kind == "CouncilArtifact" && item.Succeeded)
                .Select(item => item.Source).Distinct(StringComparer.OrdinalIgnoreCase).Count();
            if (checkpoint.KeyaccountExpectedArtifacts > verifiedFiles)
            {
                var remaining = checkpoint.KeyaccountExpectedArtifacts - verifiedFiles;
                review.Complete = false;
                review.Reason = $"Only {verifiedFiles} of {checkpoint.KeyaccountExpectedArtifacts} required distinct generated files were verified";
                if (string.IsNullOrWhiteSpace(review.NextObjective))
                    review.NextObjective = $"Produce the next distinct, nonduplicating deliverables toward the original goal; {remaining} verified files are still missing. Obtain approval for all applicable functions.";
            }
            if (!review.Complete && string.IsNullOrWhiteSpace(review.NextObjective))
                review.NeedsHumanReview = true;
            return review;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception error)
        {
            logger.LogWarning(error, "Keyaccount review failed for Council run {RunId}; retaining incomplete state.", result.RunId);
            review.NeedsHumanReview = true;
            review.Reason = "Keyaccount review could not be completed; inspect the Council log";
            return review;
        }
    }

    /// <summary>
    /// Selects a complete reviewer JSON object from mixed model prose without concatenating separate
    /// objects or trailing text. Invalid candidates are not completion evidence.
    /// </summary>
    /// <param name="text">Untrusted response body.</param>
    /// <returns>The first valid review object, or null if no such object exists.</returns>
    private JsonDocument? ReadKeyaccountReviewObject(string text)
    {
        try
        {
            // The reviewer is restricted to 512 output tokens. The explicit cap also bounds
            // defensive scanning if a provider ignores that limit.
            if (string.IsNullOrWhiteSpace(text))
                return null;
            var limit = Math.Min(text.Length, 32768);
            var start = -1;
            var depth = 0;
            var quoted = false;
            var escaped = false;
            for (var cursor = 0; cursor < limit; cursor++)
            {
                var character = text[cursor];
                if (start < 0)
                {
                    if (character != '{') continue;
                    start = cursor;
                    depth = 1;
                    quoted = false;
                    escaped = false;
                    continue;
                }
                if (quoted)
                {
                    if (escaped) escaped = false;
                    else if (character == '\\') escaped = true;
                    else if (character == '"') quoted = false;
                    continue;
                }
                if (character == '"') { quoted = true; continue; }
                if (character == '{') depth++;
                else if (character == '}' && --depth == 0)
                {
                    // A single balanced object is a candidate; prose after it is not JSON.
                    // Avoid speculative parser exceptions for obvious pseudo-JSON such as {v:1}.
                    var bodyStart = start + 1;
                    while (bodyStart < cursor && char.IsWhiteSpace(text[bodyStart])) bodyStart++;
                    if (bodyStart == cursor || text[bodyStart] == '"')
                    {
                        try
                        {
                            var candidate = JsonDocument.Parse(text.AsMemory(start, cursor - start + 1));
                            if (candidate.RootElement.ValueKind == JsonValueKind.Object &&
                                candidate.RootElement.TryGetProperty("complete", out var complete) &&
                                complete.ValueKind is JsonValueKind.True or JsonValueKind.False)
                                return candidate;
                            candidate.Dispose();
                        }
                        catch (JsonException)
                        {
                            // A malformed LLM review is not completion evidence or an operation crash.
                        }
                    }
                    start = -1;
                }
            }
            return null;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GoalExecutionService.ReadKeyaccountReviewObject failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Extracts a bounded, untrusted reviewer JSON string without trusting it as a capability.</summary>
    /// <param name="value">Parsed reviewer object.</param>
    /// <param name="property">Expected property name.</param>
    /// <param name="maxLength">Maximum returned length.</param>
    /// <returns>Sanitized reviewer text, or empty when absent.</returns>
    private string ReadString(JsonElement value, string property, int maxLength)
    {
        try
        {
            if (!value.TryGetProperty(property, out var field) || field.ValueKind != JsonValueKind.String)
                return string.Empty;
            var text = (field.GetString() ?? string.Empty).Trim();
            return text.Length <= maxLength ? text : text[..maxLength];
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GoalExecutionService.ReadString failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
