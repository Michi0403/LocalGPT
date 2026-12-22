using System.Text.Json;
using System.Text.Json.Serialization;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;

namespace LocalGPT.Services;

/// <summary>Human Collaboration approves exact evidence IDs, family assignments, a frozen experiment, or a specific policy transition.</summary>
public sealed class NutsNeuralPolicyFunction(ILogger<NutsNeuralPolicyFunction> diagnosticLogger, NutsNeuralPolicyService policies, IDxAiFunctionJsonService json) : IDxAiFunctionHandler
{
    public DxaichatFunctionInfo Descriptor { get; } = new("localgpt.nuts.policy", "POST", "/api/dxai/functions/localgpt.nuts.policy/invoke",
        "Register guest training, train, freeze, assess, activate or roll back a versioned neural Council role policy.",
        "scope identifies the exact team, role, project/revision and evaluator. For council.guest.stdout / stdout-sha256-v1, register-guest-training fixes new task families, their validation split and expected stdout digests before dispatch. Set sourceSelection to terminal-single-file-v1 on both guestTraining and trial to use the Council's sealed terminal source revision. train takes a recipe and reviewed receipt IDs with task families and validation split. freeze takes the candidate SHA, ordinary Council conditions digest, distinct unseen families and expected sandbox stdout digests. When one role plans and authors the source, set trial.comparison to source-planning-input-v1 for paired trials or guest-revision-v2 for an evaluation-only three-strategy Hyperlight trial that counts verified planning failures. guest-revision-v3 also counts fully observed single-file draft exhaustion and requires strategyAuthorAssignments matching the configured maximum file attempts plus all recovery assignments. guest-revision-v1 retains its original guest-only scoring. assess, activate and rollback take the frozen trialId. Functional effects are read directly from the Council and sandbox. For workbook training use separate revision 1 datasets for acorn.workbook.proposal-envelope (structure), acorn.workbook.typed-cells (types and SUM ranges) or acorn.workbook.balance-v1 (original stock quantities and total against supplied movements). Keep identical movements in one split. Workbook candidates cannot qualify delivery or activate.",
        "Writes versioned learning and approval records to the profile. A frozen trial can select the candidate only for its held-out tasks. Activation requires a qualifying paired comparison. Both guest-revision comparisons are evaluation only. Fixed and learned arms allow one separately requested and reviewed revision after a mismatch. Set strategyMaxMilliseconds including review time.",
        IsReadOnly: false, AvailableToAi: true, RequiresHumanConfirmation: true, SupportsDirectInvocation: true,
        SupportsAutomaticInvocation: false, SupportsDeferredApprovalRequest: true, ApprovalRequiredBeforeCompletion: true, Source: "DIHandler",
        ParameterSchemaJson: """
        {"type":"object","required":["action","scope"],"additionalProperties":false,"properties":{
        "action":{"type":"string","enum":["register-guest-training","train","freeze","assess","activate","rollback"]},
        "scope":{"type":"object","required":["teamKey","role","evaluator","evaluatorRevision"],"properties":{"teamKey":{"type":"string"},"role":{"type":"string"},"projectId":{"type":["string","null"]},"projectRevisionId":{"type":["string","null"]},"evaluator":{"type":"string"},"evaluatorRevision":{"type":"string"}}},
        "recipe":{"type":"object","required":["hiddenUnits","epochs","learningRate","seed"],"properties":{"hiddenUnits":{"type":"integer"},"epochs":{"type":"integer"},"learningRate":{"type":"number"},"seed":{"type":"integer"}}},
        "dataset":{"type":"array","items":{"type":"object","required":["evidenceId","family","validation"],"properties":{"evidenceId":{"type":"string"},"family":{"type":"string"},"validation":{"type":"boolean"}}}},
        "guestTraining":{"type":"object","required":["conditionsSha256","sandboxProviderId","languageKey","runtime","families"],"properties":{"conditionsSha256":{"type":"string"},"sandboxProviderId":{"type":"string"},"languageKey":{"type":"string"},"runtime":{"type":"string"},"sourceSelection":{"type":"string","enum":["terminal-single-file-v1"]},"families":{"type":"array","items":{"type":"object","required":["id","promptSha256","validation","expectedOutputSha256"],"properties":{"id":{"type":"string"},"promptSha256":{"type":"string"},"validation":{"type":"boolean"},"expectedOutputSha256":{"type":"string"}}}}}},
        "policy":{"type":"string"},"trialId":{"type":"string"},
        "trial":{"type":"object","required":["conditionsSha256","minimumGain","repetitions","sandboxProviderId","languageKey","runtime","families"],"properties":{"conditionsSha256":{"type":"string"},"minimumGain":{"type":"number"},"repetitions":{"type":"integer"},"sandboxProviderId":{"type":"string"},"languageKey":{"type":"string"},"runtime":{"type":"string"},"comparison":{"type":"string","enum":["source-planning-input-v1","guest-revision-v1","guest-revision-v2","guest-revision-v3"]},"strategyAuthorAssignments":{"type":"integer","minimum":1,"maximum":2147483647},"strategyMaxMilliseconds":{"type":"integer","minimum":1000,"maximum":86400000},"sourceSelection":{"type":"string","enum":["terminal-single-file-v1"]},"families":{"type":"array","items":{"type":"object","required":["id","promptSha256","negativeControl","expectedOutputSha256"],"properties":{"id":{"type":"string"},"promptSha256":{"type":"string"},"negativeControl":{"type":"boolean"},"expectedOutputSha256":{"type":"string"}}}}}}}}
        """);

    public async Task<DxAiFunctionInvocationResult> InvokeAsync(DxAiFunctionInvocationRequest request, CancellationToken cancellationToken = default)
    {
        try
        {
            if (!request.UserConfirmed || request.OperationId is not Guid operation || operation == Guid.Empty)
                return json.InvalidParameters("This operation requires an exact Human Collaboration approval.");
            try
            {
                var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
                {
                    AllowDuplicateProperties = false, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
                };
                var command = request.Parameters.Deserialize<NutsApprovedPolicyCommand>(options)
                    ?? throw new JsonException();
                return json.Success(await policies.ApplyAsync(operation, command, cancellationToken).ConfigureAwait(false));
            }
            catch (JsonException)
            {
                return json.InvalidParameters("The policy parameters do not match the typed command schema.");
            }
            catch (InvalidOperationException ex)
            {
                return json.InvalidParameters(ex.Message);
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyFunction.InvokeAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}

/// <summary>Operator inspection provides admission IDs and revision history without exposing evaluator oracles to Council members.</summary>
public sealed class NutsNeuralInspectFunction(ILogger<NutsNeuralInspectFunction> diagnosticLogger, NutsNeuralPolicyService policies, IDxAiFunctionJsonService json) : IDxAiFunctionHandler
{
    private sealed record ReviewInputs(JsonElement Scope, IReadOnlyList<NutsDatasetSelection> Dataset, NutsTrainingRecipe Recipe);

    private async Task<DxAiFunctionInvocationResult> CheckDatasetAsync(JsonElement parameters, CancellationToken token)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            try
            {
                if (!parameters.TryGetProperty("dataset", out var rows) || rows.ValueKind != JsonValueKind.Array ||
                    rows.GetArrayLength() is < 3 or > 20000)
                    return json.InvalidParameters("Select between 3 and 20,000 saved observations for review.");
                var options = new JsonSerializerOptions
                {
                    PropertyNamingPolicy = JsonNamingPolicy.CamelCase, AllowDuplicateProperties = false,
                    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, RespectRequiredConstructorParameters = true
                };
                var review = parameters.Deserialize<ReviewInputs>(options);
                if (review?.Recipe == null || review.Scope.ValueKind != JsonValueKind.Object) throw new JsonException();
                // The project and project revision can be omitted for a global scope.
                var scope = review.Scope.Deserialize<NutsPolicyScope>(new JsonSerializerOptions(options)
                    { RespectRequiredConstructorParameters = false }) ?? throw new JsonException();
                var report = await policies.ReviewDatasetAsync(scope, review.Dataset, review.Recipe, token).ConfigureAwait(false);
                return json.Success(report);
            }
            catch (NutsDatasetValidationException ex) { return json.InvalidParameters(ex.Message); }
            catch (JsonException)
            {
                return json.InvalidParameters("Supply only scope, dataset and recipe. Include a family and validation flag for every receipt.");
            }
            catch (InvalidDataException)
            {
                return json.InvalidParameters("The saved evidence could not be verified. Inspect the original records before proceeding.");
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralInspectFunction.CheckDatasetAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    public DxaichatFunctionInfo Descriptor { get; } = new("localgpt.nuts.inspect", "POST", "/api/dxai/functions/localgpt.nuts.inspect/invoke",
        "Inspects scoped neural training candidates and policy decisions, 50 receipts and journal records per page.",
        "Supply scope with teamKey, role, projectId, projectRevisionId, evaluator, evaluatorRevision and a zero-based page. Supply policy for the dataset, recipe and weights, or trialId for a guest trial or reviewed stock reservation. A stock reservation returns its current check and planned strategy order without starting work. To check a proposed training set before approval, send only scope, dataset and recipe. This returns split counts and the dataset digest without training, reserving families or changing policy.",
        "Read-only operator inspection.", IsReadOnly: true, AvailableToAi: false, SupportsDirectInvocation: true,
        SupportsAutomaticInvocation: false, Source: "DIHandler", ParameterSchemaJson: """
        {"type":"object","required":["scope"],"additionalProperties":false,"properties":{"scope":{"type":"object","required":["teamKey","role","evaluator","evaluatorRevision"],"properties":{"teamKey":{"type":"string"},"role":{"type":"string"},"projectId":{"type":["string","null"]},"projectRevisionId":{"type":["string","null"]},"evaluator":{"type":"string"},"evaluatorRevision":{"type":"string"}}},
        "page":{"type":"integer","minimum":0,"maximum":60000},"policy":{"type":"string"},"trialId":{"type":"string"},
        "recipe":{"type":"object","additionalProperties":false,"required":["hiddenUnits","epochs","learningRate","seed"],"properties":{"hiddenUnits":{"type":"integer"},"epochs":{"type":"integer"},"learningRate":{"type":"number"},"seed":{"type":"integer"}}},
        "dataset":{"type":"array","minItems":3,"maxItems":20000,"items":{"type":"object","additionalProperties":false,"required":["evidenceId","family","validation"],"properties":{"evidenceId":{"type":"string"},"family":{"type":"string"},"validation":{"type":"boolean"}}}}
        }}
        """) { WorkbenchOnly = true };

    public async Task<DxAiFunctionInvocationResult> InvokeAsync(DxAiFunctionInvocationRequest request, CancellationToken cancellationToken = default)
    {
        try
        {
            try
            {
                if (!request.Parameters.TryGetProperty("scope", out var value)) return json.InvalidParameters("Supply a policy scope.");
                if (request.Parameters.EnumerateObject().Any(x => x.Name.Equals("dataset", StringComparison.OrdinalIgnoreCase) ||
                    x.Name.Equals("recipe", StringComparison.OrdinalIgnoreCase)))
                    return await CheckDatasetAsync(request.Parameters, cancellationToken).ConfigureAwait(false);
                var scope = value.Deserialize<NutsPolicyScope>(new JsonSerializerOptions(JsonSerializerDefaults.Web));
                if (scope == null || string.IsNullOrWhiteSpace(scope.TeamKey) || string.IsNullOrWhiteSpace(scope.Role))
                    return json.InvalidParameters("Supply the exact Council team and role.");
                int page = request.Parameters.TryGetProperty("page", out var item) ? item.GetInt32() : 0;
                var policy = request.Parameters.TryGetProperty("policy", out var revision) ? revision.GetString() : null;
                Guid? trial = request.Parameters.TryGetProperty("trialId", out var id) ? id.GetGuid() : null;
                return json.Success(await policies.InspectAsync(scope, page, cancellationToken, policy, trial).ConfigureAwait(false));
            }
            catch (Exception ex) when (ex is JsonException or FormatException or InvalidOperationException)
            {
                return json.InvalidParameters("Supply a valid scope and page with Council learning enabled.");
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralInspectFunction.InvokeAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
