using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Interfaces;
using LocalGPT.Runtime.Plugins;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace LocalGPT.Services;

/// <summary>
/// Maintains the authoritative directory of DevExpress AI function entries used for discovery, validation, and runtime lookup.
/// </summary>
/// <param name="humanCollaboration">Human collaboration service dependency used by the DevExpress AI function workflow to provide the corresponding application capability.</param>
/// <param name="deferredInvocations">Deferred devexpress ai invocation service dependency used by the DevExpress AI function workflow to provide the corresponding application capability.</param>
/// <param name="ambientContext">Ambient local gpt context dependency used by the DevExpress AI function workflow to provide the corresponding application capability.</param>
/// <param name="approvalExecutionContext">Human approval execution context dependency used by the DevExpress AI function workflow to provide the corresponding application capability.</param>
/// <param name="vocabulary">Local gpt vocabulary service dependency used by the DevExpress AI function workflow to provide the corresponding application capability.</param>
/// <param name="handlerMapService">Devexpress ai function handler map service dependency used by the DevExpress AI function workflow to provide the corresponding application capability.</param>
/// <param name="handlerResolver">Scope-bound handler resolver used to defer construction of the handler graph until the function directory is actually needed.</param>
/// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
/// <param name="userFunctions">User devexpress ai function service dependency used by the DevExpress AI function workflow to provide the corresponding application capability.</param>
/// <param name="runtimePlugins">Runtime plugin service dependency used to expose persisted runtime-extension functions through the central DevExpress AI function registry.</param>
/// <param name="runtimePluginDefinitionSupport">Reads the installed model binding of a runtime extension.</param>
/// <param name="databaseInitialization">Database initialization dependency used to read persisted function policy without creating a registry/catalog dependency cycle.</param>
/// <param name="dbContextFactory">Database context factory used to read persisted function policy without resolving the catalog service from the scoped service provider.</param>
/// <param name="audit">Devexpress ai function invocation audit service dependency used by the DevExpress AI function workflow to provide the corresponding application capability.</param>
/// <param name="publisherMediaDelivery">Delivery service for approved media generated for a paired PublisherStudio editor.</param>
/// <param name="mcpAccess">Resolves local MCP permissions for the active chat or Council participant.</param>
public sealed class DxAiFunctionRegistry(
    IHumanCollaborationService humanCollaboration,
    IDeferredDxAiInvocationService deferredInvocations,
    IAmbientLocalGptContext ambientContext,
    IHumanApprovalExecutionContext approvalExecutionContext,
    ILocalGptVocabularyService vocabulary,
    DxAiFunctionHandlerMapService handlerMapService,
    DxAiFunctionHandlerResolver handlerResolver,
    IUserDxAiFunctionService userFunctions,
    IRuntimePluginService runtimePlugins,
    RuntimePluginDefinitionSupport runtimePluginDefinitionSupport,
    IDatabaseInitializationService databaseInitialization,
    IDbContextFactory<LocalGptMemoryDbContext> dbContextFactory,
    IDxAiFunctionInvocationAuditService audit,
    ILogger<DxAiFunctionRegistry> logger,
    OneWire.PublisherMediaDeliveryService publisherMediaDelivery,
    McpAccessService? mcpAccess = null) : IDxAiFunctionRegistry
{
    internal async Task<bool> CanOfferMcpAsync(CancellationToken token)
    {
        try
        {
            if (mcpAccess is null || !handlersByName.Value.TryGetValue("mcp.client.tools", out var handler) ||
                handler is not McpClientTools tools) return false;
            var allowed = await mcpAccess.ResolveAsync(mcpAccess.Capture(), token);
            return tools.HasServers(allowed);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("DxAiFunctionRegistry.CanOfferMcpAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    // Keep the scoped registry itself on normal constructor injection. Handler construction is delayed until
    // the function directory is actually used, which prevents Chat page construction from eagerly resolving
    // the complete handler graph. The scoped resolver owns same-scope deferred resolution without creating a
    // child scope or changing registry identity. A handler that depends on IDxAiFunctionRegistry therefore
    // receives this already-constructed scoped instance when the lazy handler map is materialized.
    /// <summary>
    /// Gets the handlers by name collection maintained or exposed by this DevExpress AI function instance for downstream processing.
    /// </summary>
    /// <value>The handlers by name value exposed by <see cref="DxAiFunctionRegistry"/>.</value>
    private readonly Lazy<IReadOnlyDictionary<string, IDxAiFunctionHandler>> handlersByName = new(
        () => handlerMapService.Build(handlerResolver.Resolve()),
        LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>
    /// Retrieves functions in the DevExpress AI function directory so callers observe a consistent, authoritative runtime view.
    /// </summary>
    /// <returns>The collection produced by the operation.</returns>
    public IReadOnlyList<DxaichatFunctionInfo> GetFunctions()
    {
    try
    {
            var functions = handlersByName.Value.Values
                .Select(handler => handler.Descriptor)
                .Concat(userFunctions.GetDescriptors())
                .Concat(runtimePlugins.GetDescriptors())
                .GroupBy(function => function.Name, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.Count() == 1
                    ? group.Single()
                    : throw new InvalidOperationException($"DXAIFunction name '{group.Key}' is registered by more than one runtime source."))
                .OrderBy(function => function.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
            logger.LogDebug("Discovered {FunctionCount} DXAIFunction descriptor(s), including user-owned pipeline functions.", functions.Count);
            return functions;
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(DxAiFunctionRegistry)}.{nameof(GetFunctions)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(DxAiFunctionRegistry)}.{nameof(GetFunctions)} failed.");
        throw;
    }
}

    /// <summary>
    /// Performs invoke in the DevExpress AI function directory so callers observe a consistent, authoritative runtime view.
    /// </summary>
    /// <param name="functionName">Function name value supplied to the DevExpress AI function operation and used when producing its result.</param>
    /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The DevExpress AI function invocation result produced by the operation.</returns>
    public Task<DxAiFunctionInvocationResult> InvokeAsync(
        string functionName,
        DxAiFunctionInvocationRequest request,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return InvokeAuditedAsync(functionName, request, false, cancellationToken);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("DxAiFunctionRegistry.InvokeAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal Task<DxAiFunctionInvocationResult> InvokeWebAssemblyFromOperatorAsync(string functionName,
        DxAiFunctionInvocationRequest request, CancellationToken cancellationToken)
    {
        try
        {
            return InvokeAuditedAsync(functionName, request, true, cancellationToken);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("DxAiFunctionRegistry.InvokeWebAssemblyFromOperatorAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal Task<DxAiFunctionInvocationResult> InvokeFromOperatorWorkbenchAsync(string functionName,
        DxAiFunctionInvocationRequest request, CancellationToken cancellationToken)
    {
        try
        {
            return InvokeAuditedAsync(functionName, request, false, cancellationToken, localWorkbenchOperator: true);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("DxAiFunctionRegistry.InvokeFromOperatorWorkbenchAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<DxAiFunctionInvocationResult> InvokeAuditedAsync(string functionName,
        DxAiFunctionInvocationRequest request, bool localWebAssemblyOperator, CancellationToken cancellationToken,
        bool localWorkbenchOperator = false)
    {
        var context = ambientContext.Current;
        try
        {
            var result = await InvokeCoreAsync(functionName, request, localWebAssemblyOperator, localWorkbenchOperator,
                cancellationToken).ConfigureAwait(false);
            result.HandlerDispatched ??= false;
            if (!request.PreviewOnly)
            {
                if (request.ModelGeneratedArguments && result.Status == "InvalidParameters")
                    result.InputFeedback = ["InvalidParameters"];
                if (request.NativeCouncilParticipant is { } participant)
                    foreach (var code in result.InputFeedback)
                        participant.InputFeedback.TryAdd(code, 0);
                await audit.RecordAsync(result, request, context, CancellationToken.None).ConfigureAwait(false);
            }
            return result;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "DX function {FunctionName} failed outside the normal operation result boundary.", functionName);
            if (request is { PreviewOnly: false, OperationId: Guid operationId })
                await audit.RecordAsync(new DxAiFunctionInvocationResult
                {
                    OperationId = operationId, FunctionName = functionName, Succeeded = false,
                    Status = exception is OperationCanceledException ? "CancelledUnknown" : "FailedUnknown",
                    HandlerDispatched = null
                }, request, context, CancellationToken.None).ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Shared invocation engine for chat, Council, API and workbench. Previews return before any approval/execution.</summary>
    /// <param name="functionName">Function name value supplied to the DevExpress AI function operation and used when producing its result.</param>
    /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
    /// <param name="localWebAssemblyOperator">Allows the local terminal to select a WASM tool hidden from the AI catalog.</param>
    /// <param name="localWorkbenchOperator">Identifies the server-owned workbench route for operator-only functions.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The DevExpress AI function invocation result produced by the operation.</returns>
    private async Task<DxAiFunctionInvocationResult> InvokeCoreAsync(
        string functionName,
        DxAiFunctionInvocationRequest request,
        bool localWebAssemblyOperator,
        bool localWorkbenchOperator,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(functionName);
        ArgumentNullException.ThrowIfNull(request);
        var operationId = request.OperationId ?? Guid.NewGuid();
        request.OperationId = operationId;
        using var scope = logger.BeginScope(new Dictionary<string, object?>
        {
            ["OperationId"] = operationId,
            ["Operation"] = "InvokeDxAiFunction",
            ["FunctionName"] = functionName,
            ["RequestedBy"] = string.IsNullOrWhiteSpace(request.RequestedBy) ? "CurrentUser" : request.RequestedBy
        });

        handlersByName.Value.TryGetValue(functionName, out var handler);
        DxaichatFunctionInfo descriptor;
        var runtimeSource = handler is not null ? "Handler" : string.Empty;
        if (handler is not null)
        {
            descriptor = handler.Descriptor;
        }
        else if (userFunctions.TryGetDescriptor(functionName, out descriptor!))
        {
            runtimeSource = "UserFunction";
        }
        else if (runtimePlugins.TryGetDescriptor(functionName, out descriptor!))
        {
            runtimeSource = "RuntimePlugin";
        }
        else
        {
            logger.LogWarning("Rejected unknown DXAIFunction {FunctionName}.", functionName);
            return new DxAiFunctionInvocationResult
            {
                FunctionName = functionName,
                OperationId = operationId,
                Status = "NotFound",
                Error = "No registered DXAIFunction, enabled user-owned function, or enabled runtime extension exists with this name."
            };
        }
        if (!descriptor.SupportsDirectInvocation)
        {
            logger.LogWarning("Rejected direct invocation of DXAIFunction {FunctionName}; the descriptor is discovery-only.", functionName);
            return new DxAiFunctionInvocationResult
            {
                FunctionName = functionName,
                OperationId = operationId,
                Status = "DiscoveryOnly",
                Error = "This function is discoverable but cannot be invoked through the generic dispatcher."
            };
        }
        if (descriptor.WorkbenchOnly != localWorkbenchOperator || (localWorkbenchOperator && request.AutomaticInvocation))
            return new DxAiFunctionInvocationResult
            {
                FunctionName = functionName, OperationId = operationId, Status = "DisabledByUserPolicy",
                Error = "This function requires an interactive operator request from the DX Function workbench."
            };
        DxAiFunctionCatalogEntry? catalogPolicy = null;
        try
        {
            await databaseInitialization.InitializeAsync(cancellationToken).ConfigureAwait(false);
            var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
            await using var configuredDbAsyncDisposal = db.ConfigureAwait(false);
            var catalogPayloads = await db.SystemVariables
                .AsNoTracking()
                .Where(item => item.DataType == nameof(DxAiFunctionCatalogEntry))
                .Select(item => item.ValueString)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            catalogPolicy = catalogPayloads
                .Select(DeserializeCatalogPolicy)
                .FirstOrDefault(item => item is not null && string.Equals(item.FunctionName, functionName, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The runtime descriptor remains a safe fallback if catalog initialization is still catching up.
            // Consequential calls are never made automatic-safe by this fallback.
            logger.LogWarning(exception, "Could not read persisted DXAIFunction policy for {FunctionName}; descriptor safety defaults will be used.", functionName);
        }

        var localWebAssembly = runtimeSource == "RuntimePlugin" &&
            runtimePluginDefinitionSupport.HasWebAssemblyContentBinding(descriptor.ParameterSchemaJson);
        if ((localWebAssemblyOperator && !localWebAssembly) || (catalogPolicy is not null &&
            (!catalogPolicy.IsAvailable || !catalogPolicy.IsEnabled ||
                (!localWebAssemblyOperator && !localWorkbenchOperator && !catalogPolicy.ExposeToAiChat))))
        {
            logger.LogInformation("Rejected DXAIFunction {FunctionName} because the user-owned catalog policy disables AI-chat invocation.", functionName);
            return new DxAiFunctionInvocationResult
            {
                FunctionName = functionName,
                OperationId = operationId,
                Status = "DisabledByUserPolicy",
                Error = "This function is disabled for AI chat by the current LocalGPT permission policy."
            };
        }

        // Persisted display policy may require *more* approvals, never waive the mandatory
        // write/safety gate for a live function descriptor.
        var modelBoundPlugin = runtimeSource == "RuntimePlugin" &&
            runtimePluginDefinitionSupport.ReadModelInstallationId(descriptor.ParameterSchemaJson) is not null;
        var contentBoundPlugin = localWebAssembly || (runtimeSource == "RuntimePlugin" &&
            runtimePluginDefinitionSupport.HasManagedContentBinding(descriptor.ParameterSchemaJson));
        var remote = handler as IRemoteDxOperation;
        if (handler is McpClientTools or McpClientCall)
        {
            if (mcpAccess is null) return new() { FunctionName = functionName, Status = "DisabledByUserPolicy" };
            request.McpScope = request.DeferredMcpScope ?? mcpAccess.Capture(request.ConversationId);
            request.McpServers = await mcpAccess.ResolveAsync(request.McpScope, cancellationToken);
            if (handler is McpClientCall && (request.Parameters.ValueKind != JsonValueKind.Object ||
                !request.Parameters.TryGetProperty("revision", out var revision) || revision.ValueKind != JsonValueKind.String ||
                !request.McpServers.Allows(revision.GetString()!)))
                return new() { FunctionName = functionName, Status = "DisabledByUserPolicy",
                    Error = "This MCP server is outside the current chat or Council permissions." };
        }
        var requiresHumanConfirmation = remote is not null || modelBoundPlugin || contentBoundPlugin
            || (catalogPolicy?.RequiresFrontendConfirmation ?? descriptor.RequiresHumanConfirmation)
            || (!descriptor.IsReadOnly && !descriptor.IsCoordinationOnly)
            || (request.AutomaticInvocation && !descriptor.SupportsAutomaticInvocation);

        var schemaHash = descriptor.ParameterSchemaSha256;
        var parameterValidationError = ValidateInvocationParameters(
            descriptor.Name, descriptor.ParameterSchemaJson, request.Parameters, "parameters");
        string[] corrections = [];
        if (parameterValidationError.Length != 0 &&
            request is { ModelGeneratedArguments: true, AutomaticInvocation: true, PreviewOnly: false,
                UserConfirmed: false, ConfirmationSummaryHash: null, ExpectedPreviewFingerprint: null,
                DeferredMcpScope: null, CouncilReviewHandoff: false, AuthenticatedSpecialist: false } &&
            !requiresHumanConfirmation && !localWebAssemblyOperator && !localWorkbenchOperator &&
            descriptor is { IsReadOnly: true, RequiresHumanConfirmation: false, SupportsAutomaticInvocation: true } &&
            runtimeSource == "Handler" && handler is not null && remote is null &&
            handler is not (McpClientTools or McpClientCall or IDxAiFunctionPayloadSchema) &&
            new ModelInputNurse(logger).Propose(descriptor.ParameterSchemaJson, request.Parameters) is { } candidate &&
            ValidateInvocationParameters(descriptor.Name, descriptor.ParameterSchemaJson, candidate.Value, "parameters").Length == 0)
        {
            request = request.WithValidatedArguments(candidate.Value);
            corrections = candidate.Codes;
            parameterValidationError = string.Empty;
            logger.LogWarning("Model input corrected before a single read of {FunctionName} ({CorrectionCodes}).",
                descriptor.Name, string.Join(", ", corrections));
        }
        // The inbox and deferred invocation are separate writes. Never create a card the queue cannot store.
        if (string.IsNullOrEmpty(parameterValidationError) && requiresHumanConfirmation &&
            (request.AutomaticInvocation || descriptor.SupportsDeferredApprovalRequest) &&
            (remote is not null || !request.UserConfirmed || !ambientContext.Current.IsTrustedHumanInteraction(vocabulary.Get())) &&
            request.Parameters.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null) &&
            request.Parameters.GetRawText().Length > DeferredDxAiInvocationService.MaximumParameterCharacters)
            parameterValidationError = DeferredDxAiInvocationService.ParameterSizeError;
        if (string.IsNullOrEmpty(parameterValidationError) &&
            handler is IDxAiFunctionPayloadSchema payloadSchema &&
            payloadSchema.GetPayloadSchema(request.Parameters) is { } advertised)
        {
            parameterValidationError = ValidateInvocationParameters(
                descriptor.Name, advertised.Schema, advertised.Payload, advertised.Path);
        }
        var remotePlan = parameterValidationError.Length != 0 ? null : handler is McpClientCall mcp
            ? mcp.PrepareScoped(request.Parameters, mcpAccess!, request.McpScope!)
            : remote?.PrepareRemote(request.Parameters);
        if (parameterValidationError.Length == 0 && remote is not null && remotePlan is null)
            parameterValidationError = remote.InvalidPlan;
        if (!string.IsNullOrWhiteSpace(parameterValidationError))
        {
            logger.LogWarning("Rejected DXAIFunction {FunctionName} before human approval because its proposed parameters do not satisfy the registered schema.", functionName);
            return new DxAiFunctionInvocationResult
            {
                FunctionName = functionName,
                OperationId = operationId,
                Status = "InvalidParameters",
                Error = parameterValidationError,
                DescriptorReadOnly = descriptor.IsReadOnly,
                SchemaHash = schemaHash,
                ValidationIssues = [BuildValidationIssue(parameterValidationError)]
            };
        }

        var previewFingerprint = BuildPreviewFingerprint(functionName, descriptor, catalogPolicy, request);
        if (!string.IsNullOrWhiteSpace(request.ExpectedPreviewFingerprint) &&
            !string.Equals(request.ExpectedPreviewFingerprint, previewFingerprint, StringComparison.Ordinal))
        {
            return new DxAiFunctionInvocationResult
            {
                FunctionName = functionName,
                OperationId = operationId,
                Status = "StalePreview",
                DescriptorReadOnly = descriptor.IsReadOnly,
                SchemaHash = schemaHash,
                Error = "Parameters, function descriptor or saved policy changed after preview. Preview this exact call again."
            };
        }
        if (request.PreviewOnly)
        {
            return new DxAiFunctionInvocationResult
            {
                FunctionName = functionName,
                OperationId = operationId,
                Succeeded = true,
                Status = "PreviewReady",
                DescriptorReadOnly = descriptor.IsReadOnly,
                SchemaHash = schemaHash,
                Value = new DxAiFunctionInvocationPreview
                {
                    FunctionName = functionName,
                    PreviewFingerprint = previewFingerprint,
                    RequiresHumanApproval = requiresHumanConfirmation,
                    CanInvoke = true,
                    IsReadOnly = descriptor.IsReadOnly,
                    ParameterSchemaJson = descriptor.ParameterSchemaJson ?? string.Empty
                }
            };
        }

        IDisposable? approvalScope = null;
        if (requiresHumanConfirmation)
        {
            var parameterFingerprint = BuildInvocationFingerprint(functionName, request);
            if (modelBoundPlugin || contentBoundPlugin)
                parameterFingerprint = $"{parameterFingerprint}:{schemaHash}";
            var correlationId = remote is not null || modelBoundPlugin || contentBoundPlugin || string.IsNullOrWhiteSpace(request.ConfirmationSummaryHash)
                ? $"dxai:{functionName}:{parameterFingerprint}"
                : $"dxai:{functionName}:{request.ConfirmationSummaryHash.Trim()}";
            var gate = await humanCollaboration.AuthorizeOrEnqueueAsync(
                new HumanApprovalRequestSpec(
                    correlationId,
                    $"dxai.function.{functionName}",
                    $"Approve DXAI function: {functionName}",
                    BuildApprovalDescription(descriptor, request,
                        remotePlan?.Summary ?? (handler as OneWire.InvokeOrganicPluginFunction)?.DescribeWorkbookApproval(request.Parameters)),
                    remote is null && descriptor.IsReadOnly ? "Medium" : "High",
                    nameof(DxAiFunctionRegistry),
                    string.IsNullOrWhiteSpace(request.RequestedBy) ? ambientContext.Current.ActorDisplayName : request.RequestedBy,
                    "Function-call security reviewer",
                    ambientContext.Current.CouncilRunId,
                    ambientContext.Current.CouncilRound + 1,
                    RequiredBeforeCompletion: descriptor.ApprovalRequiredBeforeCompletion,
                    IsSensitive: remote is not null || !descriptor.IsReadOnly,
                    ParameterFingerprint: parameterFingerprint) { CouncilReviewHandoff = request.CouncilReviewHandoff },
                directHumanConfirmation: remote is null && request.UserConfirmed,
                cancellationToken).ConfigureAwait(false);

            if (gate.ExistingReviewCard)
            {
                // QueueAsync rechecks a concurrent decline and deduplicates by the original card id.
                // The ordinary dispatcher alone can execute this recovered work after approval.
                if (gate.RequestId is Guid original && descriptor.SupportsDeferredApprovalRequest)
                    await deferredInvocations.QueueAsync(functionName, request, original, gate.CorrelationId,
                        ambientContext.Current.CouncilRunId, cancellationToken).ConfigureAwait(false);
                return new DxAiFunctionInvocationResult
                {
                    FunctionName = functionName, OperationId = operationId,
                    Status = gate.RequestId is null ? "ReviewRecoveryBlocked" : gate.IsDeclined ? "HumanApprovalDeclined" :
                        gate.Status == vocabulary.Get().HumanStatusPending ? "HumanApprovalPending" : "HumanApprovalDeferred",
                    DescriptorReadOnly = descriptor.IsReadOnly, SchemaHash = schemaHash, Error = gate.Message,
                    Value = new { gate.RequestId, gate.CorrelationId }
                };
            }

            if (gate.IsDeclined)
            {
                return new DxAiFunctionInvocationResult
                {
                    FunctionName = functionName,
                    OperationId = operationId,
                    Status = "HumanApprovalDeclined",
                DescriptorReadOnly = descriptor.IsReadOnly,
                SchemaHash = schemaHash,
                    Error = string.IsNullOrWhiteSpace(gate.DecisionReason)
                        ? "The local human declined this exact function invocation."
                        : gate.DecisionReason,
                    Value = new { gate.RequestId, gate.CorrelationId }
                };
            }

            if (!gate.IsAuthorized)
            {
                if ((request.AutomaticInvocation || descriptor.SupportsDeferredApprovalRequest) &&
                    gate.RequestId is Guid pendingApprovalRequestId)
                {
                    if (localWorkbenchOperator && deferredInvocations is DeferredDxAiInvocationService localDeferred)
                        await localDeferred.QueueFromWorkbenchAsync(functionName, request, pendingApprovalRequestId,
                            gate.CorrelationId, cancellationToken).ConfigureAwait(false);
                    else
                        await deferredInvocations.QueueAsync(functionName, request, pendingApprovalRequestId,
                            gate.CorrelationId, ambientContext.Current.CouncilRunId, cancellationToken,
                            localWebAssemblyOperator).ConfigureAwait(false);
                }

                logger.LogInformation("DXAIFunction {FunctionName} is queued for non-blocking human review as request {RequestId}.", functionName, gate.RequestId);
                return new DxAiFunctionInvocationResult
                {
                    FunctionName = functionName,
                    OperationId = operationId,
                    Status = "HumanApprovalPending",
                DescriptorReadOnly = descriptor.IsReadOnly,
                SchemaHash = schemaHash,
                    Error = "This exact function invocation is waiting in the Human Collaboration Inbox. Other council work may continue; an approved deferred invocation can run immediately from the Human Collaboration Inbox or on a council heartbeat.",
                    Value = new
                    {
                        gate.RequestId,
                        gate.CorrelationId,
                        RetryAfterApproval = true,
                        DeferredExecutionAvailable = request.AutomaticInvocation || descriptor.SupportsDeferredApprovalRequest
                    }
                };
            }

            request.UserConfirmed = true;
            if (remote is not null && gate.RequestId is null)
                return new() { FunctionName = functionName, OperationId = operationId, Status = "ApprovalRequired" };
            if (gate.RequestId is Guid approvalRequestId && (remote is not null || !ambientContext.Current.HasHumanApproval(vocabulary.Get())))
            {
                var profile = await humanCollaboration.GetProfileAsync(cancellationToken).ConfigureAwait(false);
                approvalScope = approvalExecutionContext.PushHumanApproval(
                    profile.Id,
                    profile.DisplayName,
                    approvalRequestId,
                    $"DXAI function {functionName}",
                    gate.CorrelationId,
                    ambientContext.Current.CouncilRunId,
                    ambientContext.Current.CouncilRound,
                    ambientContext.Current.Phase);
            }
        }

        try
        {
            var result = runtimeSource switch
            {
                "Handler" when remote is not null && remotePlan is not null && ambientContext.Current.HasHumanApproval(vocabulary.Get())
                    => await remotePlan.Dispatch(cancellationToken).ConfigureAwait(false),
                "UserFunction" => await userFunctions.InvokeAsync(functionName, request, cancellationToken).ConfigureAwait(false),
                "RuntimePlugin" => await runtimePlugins.InvokeAsync(functionName, request, cancellationToken, descriptor.ParameterSchemaJson).ConfigureAwait(false),
                _ => await handler!.InvokeAsync(request, cancellationToken).ConfigureAwait(false)
            };
            result.FunctionName = functionName;
            result.OperationId = operationId;
            result.HandlerDispatched = true;
            result.InputFeedback = corrections;
            result.DescriptorReadOnly = descriptor.IsReadOnly;
            result.SchemaHash = schemaHash;
            publisherMediaDelivery.Record(ambientContext.Current.CouncilRunId, result);
            logger.LogInformation(
                "DXAIFunction {FunctionName} completed with status {FunctionStatus} and success={Succeeded}.",
                functionName,
                result.Status,
                result.Succeeded);
            return result;
        }
        catch (OperationCanceledException exception) when (cancellationToken.IsCancellationRequested)
        {
            logger.LogInformation(exception, "DXAIFunction {FunctionName} was cancelled.", functionName);
            throw;
        }
        catch (JsonException)
        {
            logger.LogWarning("DXAIFunction {FunctionName} received invalid JSON parameters; parameter content was omitted from logs.", functionName);
            return new DxAiFunctionInvocationResult
            {
                FunctionName = functionName,
                OperationId = operationId,
                HandlerDispatched = true,
                DescriptorReadOnly = descriptor.IsReadOnly,
                SchemaHash = schemaHash,
                Status = "InvalidParameters",
                Error = "The function parameters could not be parsed."
            };
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "DXAIFunction {FunctionName} failed; request and generated payload content were omitted from logs.", functionName);
            return new DxAiFunctionInvocationResult
            {
                FunctionName = functionName,
                OperationId = operationId,
                HandlerDispatched = true,
                DescriptorReadOnly = descriptor.IsReadOnly,
                SchemaHash = schemaHash,
                Status = "Failed",
                InputFeedback = corrections,
                Error = "The function failed. Review LocalGPT application logs using the operation ID."
            };
        }
        finally
        {
            approvalScope?.Dispose();
        }
    }

    /// <summary>
    /// Builds approval description in the DevExpress AI function directory so callers observe a consistent, authoritative runtime view.
    /// </summary>
    /// <param name="descriptor">Descriptor value supplied to the DevExpress AI function operation and used when producing its result.</param>
    /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
    /// <returns>The string produced by the operation.</returns>
    /// <param name="reviewSummary">Public action metadata appropriate for the approval inbox.</param>
    private string BuildApprovalDescription(DxaichatFunctionInfo descriptor, DxAiFunctionInvocationRequest request, string? reviewSummary)
    {
    try
    {
            var builder = new StringBuilder()
                .Append(descriptor.Purpose)
                .Append(' ')
                .Append(descriptor.SafetyNotes)
                .AppendLine();
            if (reviewSummary is not null)
                builder.AppendLine(reviewSummary);
            builder.Append("Exact request summary: ");

            if (request.Parameters.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
                builder.Append("no parameters");
            else if (request.Parameters.ValueKind == JsonValueKind.Object)
            {
                var parts = new List<string>();
                foreach (var property in request.Parameters.EnumerateObject().Take(24))
                    parts.Add($"{property.Name}={SummarizeApprovalValue(property.Name, property.Value)}");
                builder.Append(string.Join("; ", parts));
            }
            else
            {
                builder.Append(SummarizeApprovalValue("parameters", request.Parameters));
            }

            var text = builder.ToString();
            return text.Length <= 1900 ? text : text[..1900] + "...";
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(DxAiFunctionRegistry)}.{nameof(BuildApprovalDescription)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(DxAiFunctionRegistry)}.{nameof(BuildApprovalDescription)} failed.");
        throw;
    }
}

    /// <summary>
    /// Performs summarize approval value in the DevExpress AI function directory so callers observe a consistent, authoritative runtime view.
    /// </summary>
    /// <param name="name">Name value supplied to the DevExpress AI function operation and used when producing its result.</param>
    /// <param name="value">Value value supplied to the DevExpress AI function operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string SummarizeApprovalValue(string name, JsonElement value)
    {
    try
    {
            var sensitiveName = name.Contains("password", StringComparison.OrdinalIgnoreCase) ||
                name.Contains("secret", StringComparison.OrdinalIgnoreCase) ||
                name.Contains("token", StringComparison.OrdinalIgnoreCase) ||
                name.Contains("key", StringComparison.OrdinalIgnoreCase) ||
                name.Contains("connectionstring", StringComparison.OrdinalIgnoreCase);
            if (sensitiveName)
                return "<redacted sensitive value>";

            return value.ValueKind switch
            {
                JsonValueKind.String => QuoteAndTrim(value.GetString(), 180),
                JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False => value.GetRawText(),
                JsonValueKind.Null => "null",
                JsonValueKind.Array => $"array[{value.GetArrayLength()}]",
                JsonValueKind.Object when name.Equals("values", StringComparison.OrdinalIgnoreCase) =>
                    "{" + string.Join(", ", value.EnumerateObject().Take(24).Select(item =>
                        $"{item.Name}:{(item.Name.Contains("secret", StringComparison.OrdinalIgnoreCase) || item.Name.Contains("password", StringComparison.OrdinalIgnoreCase) || item.Name.Contains("token", StringComparison.OrdinalIgnoreCase) ? "<redacted>" : SummarizeApprovalValue(item.Name, item.Value))}")) + "}",
                JsonValueKind.Object => $"object[{value.EnumerateObject().Count()}]",
                _ => value.ValueKind.ToString()
            };
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(DxAiFunctionRegistry)}.{nameof(SummarizeApprovalValue)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(DxAiFunctionRegistry)}.{nameof(SummarizeApprovalValue)} failed.");
        throw;
    }
}

    /// <summary>
    /// Performs quote and trim in the DevExpress AI function directory so callers observe a consistent, authoritative runtime view.
    /// </summary>
    /// <param name="value">Value value supplied to the DevExpress AI function operation and used when producing its result.</param>
    /// <param name="maxLength">Max length value supplied to the DevExpress AI function operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string QuoteAndTrim(string? value, int maxLength)
    {
    try
    {
            var normalized = (value ?? string.Empty)
                .Replace("\r", " ", StringComparison.Ordinal)
                .Replace("\n", " ", StringComparison.Ordinal)
                .Trim();
            if (normalized.Length > maxLength)
                normalized = normalized[..maxLength] + "...";
            return $"\"{normalized}\"";
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(DxAiFunctionRegistry)}.{nameof(QuoteAndTrim)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(DxAiFunctionRegistry)}.{nameof(QuoteAndTrim)} failed.");
        throw;
    }
}

    /// <summary>Deserializes one persisted DXAIFunction catalog payload without resolving the catalog service that depends on this registry.</summary>
    /// <param name="payload">Persisted catalog JSON payload.</param>
    /// <returns>The parsed policy entry when the payload is valid; otherwise <see langword="null"/>.</returns>
    private DxAiFunctionCatalogEntry? DeserializeCatalogPolicy(string payload)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(payload))
                return null;

            return JsonSerializer.Deserialize<DxAiFunctionCatalogEntry>(payload, new JsonSerializerOptions(JsonSerializerDefaults.Web)
            {
                PropertyNameCaseInsensitive = true
            });
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Ignored an invalid persisted DXAIFunction catalog payload while resolving invocation policy.");
            return null;
        }
    }

    /// <summary>
    /// Turns a schema validation message into a structured issue with a parameter path and machine-readable error code.
    /// </summary>
    /// <param name="message">Human-readable schema validation failure emitted by the existing validator.</param>
    /// <returns>The structured validation issue shown by the workbench and returned to the calling model.</returns>
    private DxAiFunctionValidationIssue BuildValidationIssue(string message)
    {
        try
        {
        var firstQuote = message.IndexOf('\'');
        var secondQuote = firstQuote < 0 ? -1 : message.IndexOf('\'', firstQuote + 1);
        var path = firstQuote >= 0 && secondQuote > firstQuote ? message[(firstQuote + 1)..secondQuote] : "parameters";
        return new DxAiFunctionValidationIssue
        {
            Code = message.StartsWith("Required parameter", StringComparison.Ordinal) ? "Required" : "SchemaMismatch",
            Path = path,
            Message = message
        };
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Building a structured DX function schema diagnostic failed.");
            throw;
        }
    }

    /// <summary>Fingerprint includes the complete live descriptor and saved exposure/approval policy, not just arguments.</summary>
    /// <param name="functionName">Function name value supplied to the DevExpress AI function operation and used when producing its result.</param>
    /// <param name="descriptor">Descriptor value supplied to the DevExpress AI function operation and used when producing its result.</param>
    /// <param name="policy">Policy value supplied to the DevExpress AI function operation and used when producing its result.</param>
    /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
    /// <returns>The string produced by the operation.</returns>
    private string BuildPreviewFingerprint(string functionName, DxaichatFunctionInfo descriptor,
        DxAiFunctionCatalogEntry? policy, DxAiFunctionInvocationRequest request)
    {
        try
        {
            var input = BuildInvocationFingerprint(functionName, request) + "|" +
                JsonSerializer.Serialize(descriptor) + "|" +
                (policy is null ? "uninitialized" :
                    $"{policy.DescriptorHash}|{policy.IsAvailable}|{policy.IsEnabled}|{policy.ExposeToAiChat}|{policy.RequiresFrontendConfirmation}|{policy.UpdatedAtUtc.Ticks}");
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(input))).ToLowerInvariant();
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Computing a DX function preview fingerprint failed for {FunctionName}.", functionName);
            throw;
        }
    }

    /// <summary>
    /// Validates invocation parameters in the DevExpress AI function directory so callers observe a consistent, authoritative runtime view.
    /// </summary>
    /// <param name="functionName">Registered function name for diagnostics.</param>
    /// <param name="schema">Registered or advertised schema for the payload.</param>
    /// <param name="parameters">Parameters value supplied to the DevExpress AI function operation and used when producing its result.</param>
    /// <param name="path">Parameter path for validation feedback.</param>
    /// <returns>The string produced by the operation.</returns>
    private string ValidateInvocationParameters(string functionName, string? schema, JsonElement parameters, string path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(schema))
                return string.Empty;
            using var schemaDocument = JsonDocument.Parse(schema);
            var normalizedParameters = parameters;
            if (normalizedParameters.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
                normalizedParameters = JsonSerializer.SerializeToElement(new Dictionary<string, object?>());
            return ValidateSchemaElement(schemaDocument.RootElement, normalizedParameters, path, schemaDocument.RootElement, 0);
        }
        catch (JsonException exception)
        {
            logger.LogError(exception, "Parameter schema for DXAIFunction {FunctionName} is invalid.", functionName);
            return "The function parameter schema is invalid; the action was not queued for approval.";
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Pre-validating DXAIFunction {FunctionName} parameters failed; parameter content was omitted.", functionName);
            return "LocalGPT could not validate the proposed function parameters, so the action was not queued for approval.";
        }
    }

    /// <summary>Validates one JSON value against the bounded schema features used by LocalGPT's registered DXFunction descriptors.</summary>
    /// <param name="schema">Schema fragment.</param>
    /// <param name="value">Proposed JSON value.</param>
    /// <param name="path">Human-readable parameter path.</param>
    /// <param name="root">Registered schema document root for resolving local references.</param>
    /// <param name="depth">Current validation depth, including reference expansion.</param>
    /// <returns>An empty string when valid; otherwise the first bounded validation failure.</returns>
    private string ValidateSchemaElement(JsonElement schema, JsonElement value, string path, JsonElement root, int depth)
    {
        try
        {
            if (schema.ValueKind != JsonValueKind.Object)
                return string.Empty;

            if (depth > 64)
                throw new JsonException("The parameter schema nesting or reference depth exceeds the validation limit.");

            if (schema.TryGetProperty("$ref", out var reference))
            {
                var target = ResolveLocalSchemaReference(root, reference);
                var error = ValidateSchemaElement(target, value, path, root, depth + 1);
                if (!string.IsNullOrWhiteSpace(error))
                    return error;
            }

            if (schema.TryGetProperty("type", out var typeElement))
            {
                if (typeElement.ValueKind == JsonValueKind.String)
                {
                    var expectedType = typeElement.GetString();
                    if (!MatchesSchemaType(value, expectedType))
                        return $"Parameter '{path}' must be a JSON {expectedType}.";
                }
                else if (typeElement.ValueKind == JsonValueKind.Array &&
                         !typeElement.EnumerateArray().Any(type => MatchesSchemaType(value, type.GetString())))
                {
                    var expectedTypes = string.Join(" or ", typeElement.EnumerateArray().Select(type => type.GetString()));
                    return $"Parameter '{path}' must be one of these JSON types: {expectedTypes}.";
                }
            }

            if (value.ValueKind == JsonValueKind.String)
            {
                var text = value.GetString() ?? string.Empty;
                if (schema.TryGetProperty("format", out var formatElement))
                {
                    var format = formatElement.GetString();
                    if (string.Equals(format, "uuid", StringComparison.OrdinalIgnoreCase) && !Guid.TryParse(text, out _))
                        return $"Parameter '{path}' must be a valid UUID.";
                    if (string.Equals(format, "date-time", StringComparison.OrdinalIgnoreCase) &&
                        (!value.TryGetDateTimeOffset(out _) ||
                         !(text.EndsWith('Z') || text.LastIndexOf('+') > 10 || text.LastIndexOf('-') > 10)))
                        return $"Parameter '{path}' must be an ISO 8601 date and time with a UTC offset.";
                }
                if (schema.TryGetProperty("minLength", out var minLengthElement) && minLengthElement.TryGetInt32(out var minLength) && text.Length < minLength)
                    return $"Parameter '{path}' must contain at least {minLength} character(s).";
                if (schema.TryGetProperty("maxLength", out var maxLengthElement) && maxLengthElement.TryGetInt32(out var maxLength) && text.Length > maxLength)
                    return $"Parameter '{path}' must not exceed {maxLength} character(s).";
            }

            if (value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var numericValue))
            {
                if (schema.TryGetProperty("minimum", out var minimumElement) && minimumElement.TryGetDouble(out var minimum) && numericValue < minimum)
                    return $"Parameter '{path}' must be at least {minimum.ToString(System.Globalization.CultureInfo.InvariantCulture)}.";
                if (schema.TryGetProperty("maximum", out var maximumElement) && maximumElement.TryGetDouble(out var maximum) && numericValue > maximum)
                    return $"Parameter '{path}' must not exceed {maximum.ToString(System.Globalization.CultureInfo.InvariantCulture)}.";
                if (schema.TryGetProperty("exclusiveMinimum", out var exclusiveMinimumElement) &&
                    exclusiveMinimumElement.TryGetDouble(out var exclusiveMinimum) && numericValue <= exclusiveMinimum)
                    return $"Parameter '{path}' must be greater than {exclusiveMinimum.ToString(System.Globalization.CultureInfo.InvariantCulture)}.";
            }

            if (value.ValueKind == JsonValueKind.Array)
            {
                var itemCount = value.GetArrayLength();
                if (schema.TryGetProperty("minItems", out var minItemsElement) && minItemsElement.TryGetInt32(out var minItems) && itemCount < minItems)
                    return $"Parameter '{path}' must contain at least {minItems} item(s).";
                if (schema.TryGetProperty("maxItems", out var maxItemsElement) && maxItemsElement.TryGetInt32(out var maxItems) && itemCount > maxItems)
                    return $"Parameter '{path}' must not contain more than {maxItems} item(s).";
            }

            if (schema.TryGetProperty("enum", out var enumElement) && enumElement.ValueKind == JsonValueKind.Array)
            {
                var raw = value.GetRawText();
                if (!enumElement.EnumerateArray().Any(candidate => candidate.ValueKind == JsonValueKind.String && value.ValueKind == JsonValueKind.String
                    ? string.Equals(candidate.GetString(), value.GetString(), StringComparison.Ordinal)
                    : string.Equals(candidate.GetRawText(), raw, StringComparison.Ordinal)))
                    return $"Parameter '{path}' is not one of the registered allowed values: {enumElement.GetRawText()}.";
            }

            if (value.ValueKind == JsonValueKind.Object)
            {
                if (schema.TryGetProperty("minProperties", out var minPropertiesElement) &&
                    minPropertiesElement.TryGetInt32(out var minProperties) && value.GetPropertyCount() < minProperties)
                    return $"Parameter '{path}' must contain at least {minProperties} field(s).";

                if (schema.TryGetProperty("required", out var requiredElement) && requiredElement.ValueKind == JsonValueKind.Array)
                {
                    foreach (var required in requiredElement.EnumerateArray())
                    {
                        var propertyName = required.GetString();
                        if (!string.IsNullOrWhiteSpace(propertyName) && !value.TryGetProperty(propertyName, out _))
                            return $"Required parameter '{path}.{propertyName}' is missing.";
                    }
                }

                if (schema.TryGetProperty("properties", out var propertiesElement) && propertiesElement.ValueKind == JsonValueKind.Object)
                {
                    foreach (var property in propertiesElement.EnumerateObject())
                    {
                        if (!value.TryGetProperty(property.Name, out var propertyValue))
                            continue;
                        // A missing optional negative prompt (including explicit JSON null) is
                        // an empty exclusion set. Required fields retain strict schema checks.
                        if (string.Equals(property.Name, "negativePrompt", StringComparison.OrdinalIgnoreCase) &&
                            propertyValue.ValueKind == JsonValueKind.Null &&
                            (!schema.TryGetProperty("required", out var requiredNames) ||
                             requiredNames.ValueKind != JsonValueKind.Array ||
                             !requiredNames.EnumerateArray().Any(name =>
                                 string.Equals(name.GetString(), property.Name, StringComparison.Ordinal))))
                            continue;
                        var error = ValidateSchemaElement(property.Value, propertyValue, $"{path}.{property.Name}", root, depth + 1);
                        if (!string.IsNullOrWhiteSpace(error))
                            return error;
                    }
                }

                if (schema.TryGetProperty("additionalProperties", out var additionalElement) &&
                    additionalElement.ValueKind is JsonValueKind.False or JsonValueKind.Object)
                {
                    foreach (var proposedProperty in value.EnumerateObject())
                    {
                        if (propertiesElement.ValueKind == JsonValueKind.Object &&
                            propertiesElement.TryGetProperty(proposedProperty.Name, out _))
                            continue;

                        var propertyPath = $"{path}.{proposedProperty.Name}";
                        if (additionalElement.ValueKind == JsonValueKind.False)
                        {
                            var fields = propertiesElement.ValueKind == JsonValueKind.Object
                                ? string.Join(", ", propertiesElement.EnumerateObject().Select(property => property.Name).OrderBy(name => name, StringComparer.Ordinal))
                                : string.Empty;
                            return $"Parameter '{propertyPath}' is not allowed by the registered schema. Registered fields: {fields}.";
                        }
                        var error = ValidateSchemaElement(additionalElement, proposedProperty.Value, propertyPath, root, depth + 1);
                        if (!string.IsNullOrWhiteSpace(error))
                            return error;
                    }
                }
            }

            if (value.ValueKind == JsonValueKind.Array &&
                schema.TryGetProperty("items", out var itemsElement) && itemsElement.ValueKind == JsonValueKind.Object)
            {
                var index = 0;
                foreach (var item in value.EnumerateArray())
                {
                    var error = ValidateSchemaElement(itemsElement, item, $"{path}[{index}]", root, depth + 1);
                    if (!string.IsNullOrWhiteSpace(error))
                        return error;
                    index++;
                }
            }

            return string.Empty;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Validating one DXAIFunction parameter schema element failed; parameter content was omitted.");
            throw;
        }
    }

    private bool MatchesSchemaType(JsonElement value, string? type)
    {
        try
        {
            return type switch
    {
        "object" => value.ValueKind == JsonValueKind.Object,
        "array" => value.ValueKind == JsonValueKind.Array,
        "string" => value.ValueKind == JsonValueKind.String,
        "boolean" => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
        "integer" => value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out _),
        "number" => value.ValueKind == JsonValueKind.Number,
        "null" => value.ValueKind == JsonValueKind.Null,
        _ => true
    };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("DxAiFunctionRegistry.MatchesSchemaType failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private JsonElement ResolveLocalSchemaReference(JsonElement root, JsonElement reference)
    {
        try
        {
            var pointer = reference.ValueKind == JsonValueKind.String ? reference.GetString() : null;
            if (pointer == "#")
                return root;
            if (pointer is null || !pointer.StartsWith("#/", StringComparison.Ordinal))
                throw new JsonException("Only local JSON Pointer references are supported in parameter schemas.");

            var target = root;
            foreach (var segment in Uri.UnescapeDataString(pointer[2..]).Split('/'))
            {
                var property = segment.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal);
                if (target.ValueKind != JsonValueKind.Object || !target.TryGetProperty(property, out var propertySchema))
                    throw new JsonException("The parameter schema reference does not resolve to a local schema.");
                target = propertySchema;
            }

            if (target.ValueKind != JsonValueKind.Object)
                throw new JsonException("The parameter schema reference must resolve to a schema object.");
            return target;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("DxAiFunctionRegistry.ResolveLocalSchemaReference failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Builds a stable fingerprint for one exact registered DXFunction invocation.</summary>
    /// <param name="functionName">Registered function name.</param>
    /// <param name="request">Exact invocation request.</param>
    /// <returns>The deterministic invocation fingerprint.</returns>
    private string BuildInvocationFingerprint(string functionName, DxAiFunctionInvocationRequest request)
    {
    try
    {
            var canonical = new StringBuilder()
                .Append(functionName).Append('|')
                .Append(request.Parameters.ValueKind == JsonValueKind.Undefined ? "{}" : request.Parameters.GetRawText()).Append('|')
                .Append(request.ProjectId).Append('|')
                .Append(request.ProjectVersionId).Append('|')
                .Append(request.ConversationId)
                .Append(request.McpScope is null ? "" : "|" + JsonSerializer.Serialize(request.McpScope))
                .ToString();
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical))).ToLowerInvariant();
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(DxAiFunctionRegistry)}.{nameof(BuildInvocationFingerprint)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(DxAiFunctionRegistry)}.{nameof(BuildInvocationFingerprint)} failed.");
        throw;
    }
}
}

/// <summary>
/// Represents a list code generation reviews function application type, grouping the state and behavior that belong to that domain concept.
/// </summary>
/// <param name="json">Devexpress ai function json service dependency used by the list code generation reviews function workflow to provide the corresponding application capability.</param>
/// <param name="workflow">Code generation workflow service dependency used by the list code generation reviews function workflow to provide the corresponding application capability.</param>
/// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
public sealed class ListCodeGenerationReviewsFunction(
    IDxAiFunctionJsonService json,
    ICodeGenerationWorkflowService workflow,
    ILogger<ListCodeGenerationReviewsFunction> logger) : IDxAiFunctionHandler
{
    /// <summary>
    /// Gets the descriptor value that forms part of the list code generation reviews function state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The descriptor value exposed by <see cref="ListCodeGenerationReviewsFunction"/>.</value>
    public DxaichatFunctionInfo Descriptor { get; } = new(
        "codegen.review.list",
        "POST",
        "/api/dxai/functions/codegen.review.list/invoke",
        "List recent user-controlled code-generation change reviews, optionally filtered by LocalGPT project.",
        "JSON parameters: projectId optional GUID; take optional positive integer. No artificial review-list ceiling is imposed by the workflow service.",
        "Read-only database metadata. Source payload content is represented by paths, sizes, and hashes rather than returned as executable authority.",
        IsReadOnly: true,
        AvailableToAi: true,
        RequiresHumanConfirmation: false,
        SupportsDirectInvocation: true,
        SupportsAutomaticInvocation: true,
        Source: "DIHandler",
        ParameterSchemaJson: """
        {
          "type": "object",
          "properties": {
            "projectId": {
              "type": "string",
              "format": "uuid",
              "description": "Optional LocalGPT project GUID."
            },
            "take": {
              "type": "integer",
              "minimum": 1
            }
          },
          "additionalProperties": false
        }
        """);

    /// <summary>
    /// Performs invoke for <see cref="ListCodeGenerationReviewsFunction"/>, keeping the operation consistent with the state and invariants of the surrounding list code generation reviews function workflow.
    /// </summary>
    /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The DevExpress AI function invocation result produced by the operation.</returns>
    public async Task<DxAiFunctionInvocationResult> InvokeAsync(DxAiFunctionInvocationRequest request, CancellationToken cancellationToken = default)
    {
    try
    {
            var binding = json.Bind<CodeGenerationReviewListParameters>(request.Parameters);
            if (!binding.Succeeded)
                return json.InvalidParameters(binding.Error);
            var parameters = binding.Value;
            var reviews = await workflow.ListReviewsAsync(parameters.ProjectId, parameters.Take, cancellationToken).ConfigureAwait(false);
            logger.LogDebug("DXAIFunction listed {ReviewCount} change review(s).", reviews.Count);
            return json.Success(reviews);
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(ListCodeGenerationReviewsFunction)}.{nameof(InvokeAsync)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(ListCodeGenerationReviewsFunction)}.{nameof(InvokeAsync)} failed.");
        throw;
    }
}


}

/// <summary>
/// Represents a get code generation review function application type, grouping the state and behavior that belong to that domain concept.
/// </summary>
/// <param name="json">Devexpress ai function json service dependency used by the get code generation review function workflow to provide the corresponding application capability.</param>
/// <param name="workflow">Code generation workflow service dependency used by the get code generation review function workflow to provide the corresponding application capability.</param>
/// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
public sealed class GetCodeGenerationReviewFunction(
    IDxAiFunctionJsonService json,
    ICodeGenerationWorkflowService workflow,
    ILogger<GetCodeGenerationReviewFunction> logger) : IDxAiFunctionHandler
{
    /// <summary>
    /// Gets the descriptor value that forms part of the get code generation review function state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The descriptor value exposed by <see cref="GetCodeGenerationReviewFunction"/>.</value>
    public DxaichatFunctionInfo Descriptor { get; } = new(
        "codegen.review.get",
        "POST",
        "/api/dxai/functions/codegen.review.get/invoke",
        "Read one code-generation change review before presenting its heartbeat/decision summary to the user.",
        "JSON parameters: reviewId required GUID.",
        "Read-only. The returned review hash binds the exact reviewed payload and must be echoed by a later explicit user decision.",
        IsReadOnly: true,
        AvailableToAi: true,
        RequiresHumanConfirmation: false,
        SupportsDirectInvocation: true,
        SupportsAutomaticInvocation: true,
        Source: "DIHandler",
        ParameterSchemaJson: """
        {
          "type": "object",
          "properties": {
            "reviewId": {
              "type": "string",
              "format": "uuid"
            }
          },
          "required": [
            "reviewId"
          ],
          "additionalProperties": false
        }
        """);

    /// <summary>
    /// Performs invoke for <see cref="GetCodeGenerationReviewFunction"/>, keeping the operation consistent with the state and invariants of the surrounding get code generation review function workflow.
    /// </summary>
    /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The DevExpress AI function invocation result produced by the operation.</returns>
    public async Task<DxAiFunctionInvocationResult> InvokeAsync(DxAiFunctionInvocationRequest request, CancellationToken cancellationToken = default)
    {
    try
    {
            var binding = json.Bind<CodeGenerationReviewGetParameters>(request.Parameters);
            if (!binding.Succeeded)
                return json.InvalidParameters(binding.Error);
            var parameters = binding.Value;
            var review = await workflow.GetReviewAsync(parameters.ReviewId, cancellationToken).ConfigureAwait(false);
            logger.LogDebug("DXAIFunction loaded review {ReviewId}; found={Found}.", parameters.ReviewId, review is not null);
            return new DxAiFunctionInvocationResult
            {
                Succeeded = review is not null,
                Status = review is null ? "NotFound" : "Completed",
                Value = review,
                Error = review is null ? "The review was not found." : null
            };
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(GetCodeGenerationReviewFunction)}.{nameof(InvokeAsync)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(GetCodeGenerationReviewFunction)}.{nameof(InvokeAsync)} failed.");
        throw;
    }
}

}

/// <summary>
/// Represents a create code generation review function application type, grouping the state and behavior that belong to that domain concept.
/// </summary>
/// <param name="json">Devexpress ai function json service dependency used by the create code generation review function workflow to provide the corresponding application capability.</param>
/// <param name="workflow">Code generation workflow service dependency used by the create code generation review function workflow to provide the corresponding application capability.</param>
/// <param name="ambientContext">Ambient Council invocation context used to bind greenfield generation to the active database-backed Council project and revision.</param>
/// <param name="services">Service provider used to resolve the DXAI function registry lazily (avoids a constructor cycle) when raising the execute approval.</param>
/// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
public sealed class CreateCodeGenerationReviewFunction(
    IDxAiFunctionJsonService json,
    ICodeGenerationWorkflowService workflow,
    IAmbientLocalGptContext ambientContext,
    IServiceProvider services,
    ILogger<CreateCodeGenerationReviewFunction> logger) : IDxAiFunctionHandler
{
    /// <summary>
    /// Gets the descriptor value that forms part of the create code generation review function state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The descriptor value exposed by <see cref="CreateCodeGenerationReviewFunction"/>.</value>
    public DxaichatFunctionInfo Descriptor { get; } = new(
        "codegen.review.create",
        "POST",
        "/api/dxai/functions/codegen.review.create/invoke",
        "Create a database-backed change review containing the exact proposed files, CodeDOM types, output targets, current project-state summary, council summary, safety summary, and immutable review hash.",
        "For Council drafts set draftOperation to begin with goal, outputs and draftManifest (relative paths mapped to short work orders), optional draftSharedContract and draftDependencies. Do not include files or codeDomTypes in begin. The schema enum is authoritative; omit draftOperation for a direct review. If the configured Council assigns file authors, let the scheduler commit the individual file responses. In older sequential workflows call next and complete with exactly one file until readyToSubmit. Call submit without files to freeze the complete draft and queue approval. For an active draft, amend with its exact draftAmendmentDraftId, draftAmendmentManifestHash, additional file paths and/or draftAmendmentReopenHashes to explicitly reopen faulty existing source. Existing file bytes remain evidence, unchanged files keep their SHA256. For a completed file-authored review, repair with draftRepairReviewId, draftRepairReviewHash, draftManifest containing corrected/missing paths and optional draftRepairRemoveHashes for obsolete paths with exact old source hashes; the successor preserves all other source and needs fresh approval. For a direct review, goal is required. For exact generation provide files with relativePath/content and one or more outputs; for existing-project maintenance also provide projectId plus the approved projectRevisionId. currentProjectState, councilSummary, changeSummary, safetySummary, projectTopicId, councilRunId, and codeDomTypes are optional context. Do not invent a nested summaries object. Output kinds include SourceFiles, ClassLibrary, ConsoleApplication, Solution, LocalGptAddon, CSharpScript, PowerShellScript, and JavaScriptModule. Any reviewed text/source extension, including .ps1, can also be supplied directly in files; Put every real source file (including .csproj and Program.cs) in files with its complete content; codeDomTypes is only a one-method string stub demo and is rejected unless files with content are also supplied.",
        "Coordination-only review metadata. It does not build, execute, load, or integrate generated code; the proposal is written to CouncilArtifacts for inspection. LocalGPT itself immediately raises the approval-gated codegen.review.execute (write + build) request in the human inbox, so do not ask the human for this approval with human.collaboration.request; continue with other work or wait for the build result.",
        IsReadOnly: false,
        AvailableToAi: true,
        RequiresHumanConfirmation: false,
        SupportsDirectInvocation: true,
        SupportsAutomaticInvocation: true,
        Source: "DIHandler",
        IsCoordinationOnly: true,
        ParameterSchemaJson: """
        {
          "type": "object",
          "description": "CreateCodeGenerationReviewRequest with exact reviewed files, CodeDOM types, and output targets.",
          "properties": {
            "draftOperation": {"type":"string","enum":["begin","next","complete","amend","submit","repair"],"description":"begin: goal and draftManifest without source. next: claim file. complete: one file. amend: active draft ID, exact manifest hash, new source paths and/or exact existing source hashes to reopen; never source bytes. submit: full reviewed draft. repair: exact completed base review ID/hash plus changed/missing paths, requiring fresh approval. Omit for direct review."},
            "draftWorkspaceMode": {"type":"string","enum":["ReviewedSourceDraft","HyperlightSourceDraft"]},
            "draftGuestLanguageKey": {"type":"string"},
            "draftSharedContract": {"type":"string"},
            "draftDependencies": {"type":"object","additionalProperties":{"type":"array","items":{"type":"string"}}},
            "draftAmendmentDraftId": {"type":["string","null"],"format":"uuid"},
            "draftAmendmentManifestHash": {"type":"string"},
            "draftAmendmentReopenHashes": {"type":"object","additionalProperties":{"type":"string"},"description":"For amend, exact previous SHA256 per existing file to reopen for revision. Old candidate remains recorded and cannot be silently overwritten."},
            "draftRepairReviewId": {"type":["string","null"],"format":"uuid"},
            "draftRepairReviewHash": {"type":"string"},
            "draftRepairRemoveHashes": {"type":"object","additionalProperties":{"type":"string"},"description":"For a successor repair only: exact old SHA256 by path to remove from the new proposed manifest; old immutable review is retained and fresh approval is required."},
            "draftManifest": {"type":"object","additionalProperties":{"type":"string"}},
            "projectId": {
              "type": [
                "string",
                "null"
              ],
              "format": "uuid"
            },
            "projectRevisionId": {
              "type": [
                "string",
                "null"
              ],
              "format": "uuid",
              "description": "Optional approved/scanned project revision whose user-approved tracked files are cloned before reviewed changes are applied."
            },
            "projectTopicId": {
              "type": [
                "string",
                "null"
              ],
              "format": "uuid"
            },
            "councilRunId": {
              "type": [
                "string",
                "null"
              ],
              "format": "uuid"
            },
            "title": {
              "type": "string"
            },
            "goal": {
              "type": "string"
            },
            "currentProjectState": {
              "type": "string"
            },
            "councilSummary": {
              "type": "string"
            },
            "changeSummary": {
              "type": "string"
            },
            "safetySummary": {
              "type": "string"
            },
            "files": {
              "type": "array",
              "items": {
                "type": "object",
                "properties": {
                  "relativePath": {
                    "type": "string"
                  },
                  "content": {
                    "type": "string"
                  },
                  "purpose": {
                    "type": "string"
                  }
                },
                "required": [
                  "relativePath",
                  "content"
                ]
              }
            },
            "codeDomTypes": {
              "type": "array",
              "items": {
                "type": "object",
                "properties": {
                  "relativePath": {
                    "type": "string"
                  },
                  "namespace": {
                    "type": "string"
                  },
                  "typeName": {
                    "type": "string"
                  },
                  "methodName": {
                    "type": "string"
                  },
                  "methodResult": {
                    "type": "string"
                  },
                  "summary": {
                    "type": "string"
                  }
                }
              }
            },
            "outputs": {
              "type": "array",
              "items": {
                "type": "object",
                "properties": {
                  "kind": {
                    "type": "string",
                    "enum": [
                      "SourceFiles",
                      "ClassLibrary",
                      "ConsoleApplication",
                      "Solution",
                      "LocalGptAddon",
                      "CSharpScript",
                      "PowerShellScript",
                      "JavaScriptModule"
                    ]
                  },
                  "name": {
                    "type": "string"
                  },
                  "relativeDirectory": {
                    "type": "string"
                  },
                  "targetFramework": {
                    "type": "string"
                  },
                  "rootNamespace": {
                    "type": "string"
                  },
                  "description": {
                    "type": "string"
                  }
                }
              }
            }
          },
          "additionalProperties": false
        }
        """);

    /// <summary>
    /// Performs invoke for <see cref="CreateCodeGenerationReviewFunction"/>, keeping the operation consistent with the state and invariants of the surrounding create code generation review function workflow.
    /// </summary>
    /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The DevExpress AI function invocation result produced by the operation.</returns>
    public async Task<DxAiFunctionInvocationResult> InvokeAsync(DxAiFunctionInvocationRequest request, CancellationToken cancellationToken = default)
    {
    try
    {
            var binding = json.Bind<CreateCodeGenerationReviewRequest>(request.Parameters);
            if (!binding.Succeeded)
                return json.InvalidParameters(binding.Error);
            var parameters = binding.Value;
            if (parameters.CouncilRunId is null && ambientContext.Current.CouncilRunId is Guid activeCouncilRunId)
                parameters.CouncilRunId = activeCouncilRunId;
            if (parameters.DraftOperation is not null)
            {
                if (ambientContext.Current.CouncilRunId is not Guid councilRunId)
                    return json.InvalidParameters("Draft operations require an active Council run.");
                parameters.CouncilRunId = councilRunId;
                try
                {
                    var draft = await workflow.ProcessDraftAsync(parameters, cancellationToken).ConfigureAwait(false);
                    if (draft.Review is { } submitted)
                        await RaiseExecuteApprovalAsync(submitted, request, cancellationToken).ConfigureAwait(false);
                    return json.Success(draft.Progress);
                }
                catch (ArgumentException exception)
                {
                    return json.InvalidParameters(exception.Message);
                }
            }
            CodeGenerationReviewSnapshot review;
            try
            {
                review = await workflow.CreateReviewAsync(parameters, cancellationToken).ConfigureAwait(false);
            }
            catch (ArgumentException exception)
            {
                return json.InvalidParameters(exception.Message);
            }
            logger.LogInformation("DXAIFunction created review {ReviewId} with hash prefix {HashPrefix}.", review.Id, review.ReviewHash[..Math.Min(12, review.ReviewHash.Length)]);
            await RaiseExecuteApprovalAsync(review, request, cancellationToken).ConfigureAwait(false);
            return new DxAiFunctionInvocationResult { Succeeded = true, Status = review.Status, Value = review };
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(CreateCodeGenerationReviewFunction)}.{nameof(InvokeAsync)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(CreateCodeGenerationReviewFunction)}.{nameof(InvokeAsync)} failed.");
        throw;
    }
}

    /// <summary>
    /// Queues the exact codegen.review.execute (write + build) call for the new review through the normal DXAI approval gate,
    /// so the owner's single inbox approval writes and builds the files even when the model never calls execute itself
    /// (small models tend to ask a free-text human question instead, which cannot start the build).
    /// </summary>
    /// <param name="review">The review just created.</param>
    /// <param name="createRequest">The originating create invocation, used for requester and conversation context.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>A task that completes when the approval request has been raised or the failure has been logged.</returns>
    private async Task RaiseExecuteApprovalAsync(CodeGenerationReviewSnapshot review, DxAiFunctionInvocationRequest createRequest, CancellationToken cancellationToken)
    {
        try
        {
            if (!string.Equals(review.Status, CodeGenerationReviewStatuses.AwaitingUserDecision, StringComparison.Ordinal))
                return;
            var registry = services.GetRequiredService<IDxAiFunctionRegistry>();
            var executeParameters = JsonSerializer.SerializeToElement(new
            {
                reviewId = review.Id,
                request = new { expectedReviewHash = review.ReviewHash, buildAfterGeneration = true }
            });
            var execution = new DxAiFunctionInvocationRequest
            {
                CouncilReviewHandoff = review.CouncilRunId.HasValue && review.CouncilRunId == ambientContext.Current.CouncilRunId,
                Parameters = executeParameters,
                ConfirmationSummaryHash = review.ReviewHash,
                RequestedBy = createRequest.RequestedBy,
                ConversationId = createRequest.ConversationId,
                ProjectId = review.ProjectId,
                ProjectVersionId = review.ProjectRevisionId,
                ApplicationVersion = createRequest.ApplicationVersion
            };
            // A repeated submit acknowledges the same immutable draft. Asking the gate a second time could
            // consume its one-shot decision. A missing queue entry still requires the ordinary gate.
            if (review.CouncilRunId is Guid run && await services.GetRequiredService<IDeferredDxAiInvocationService>()
                .HasReviewExecutionRequestAsync(run, execution, cancellationToken).ConfigureAwait(false)) return;
            var result = await registry.InvokeAsync("codegen.review.execute", execution, cancellationToken).ConfigureAwait(false);
            logger.LogInformation("Raised codegen.review.execute approval for review {ReviewId}: {Status}.", review.Id, result.Status);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Could not raise the codegen.review.execute approval for review {ReviewId}; the model or owner can still call it.", review.Id);
        }
    }
}

/// <summary>
/// Represents an execute code generation review function application type, grouping the state and behavior that belong to that domain concept.
/// </summary>
/// <param name="json">Devexpress ai function json service dependency used by the execute code generation review function workflow to provide the corresponding application capability.</param>
/// <param name="workflow">Code generation workflow service dependency used by the execute code generation review function workflow to provide the corresponding application capability.</param>
/// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
public sealed class ExecuteCodeGenerationReviewFunction(
    IDxAiFunctionJsonService json,
    ICodeGenerationWorkflowService workflow,
    ILogger<ExecuteCodeGenerationReviewFunction> logger) : IDxAiFunctionHandler
{
    /// <summary>
    /// Gets the descriptor value that forms part of the execute code generation review function state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The descriptor value exposed by <see cref="ExecuteCodeGenerationReviewFunction"/>.</value>
    public DxaichatFunctionInfo Descriptor { get; } = new(
        "codegen.review.execute",
        "POST",
        "/api/dxai/functions/codegen.review.execute/invoke",
        "Write and optionally build the exact source/addon/solution payload previously shown in a code-generation change review.",
        "JSON parameters: reviewId plus ExecuteCodeGenerationReviewRequest fields expectedReviewHash, userConfirmed, buildAfterGeneration, userConfirmedBuild, and decisionNote.",
        "One-use approval. The exact review hash and fresh human confirmation are mandatory. Files are restricted to a LocalGPT artifact workspace. Scripts and generated programs are never executed or loaded automatically.",
        IsReadOnly: false,
        AvailableToAi: true,
        RequiresHumanConfirmation: true,
        SupportsDirectInvocation: true,
        SupportsAutomaticInvocation: false,
        Source: "DIHandler",
        ParameterSchemaJson: """
        {
          "type": "object",
          "properties": {
            "reviewId": {
              "type": "string",
              "format": "uuid"
            },
            "request": {
              "type": "object",
              "properties": {
                "expectedReviewHash": {
                  "type": "string"
                },
                "userConfirmed": {
                  "type": "boolean"
                },
                "buildAfterGeneration": {
                  "type": "boolean"
                },
                "userConfirmedBuild": {
                  "type": "boolean"
                },
                "decisionNote": {
                  "type": "string"
                }
              },
              "required": [
                "expectedReviewHash"
              ]
            }
          },
          "required": [
            "reviewId",
            "request"
          ],
          "additionalProperties": false
        }
        """,
        SupportsDeferredApprovalRequest: true,
        ApprovalRequiredBeforeCompletion: true);

    /// <summary>
    /// Performs invoke for <see cref="ExecuteCodeGenerationReviewFunction"/>, keeping the operation consistent with the state and invariants of the surrounding execute code generation review function workflow.
    /// </summary>
    /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The DevExpress AI function invocation result produced by the operation.</returns>
    public async Task<DxAiFunctionInvocationResult> InvokeAsync(DxAiFunctionInvocationRequest request, CancellationToken cancellationToken = default)
    {
    try
    {
            var binding = json.Bind<CodeGenerationReviewExecuteParameters>(request.Parameters);
            if (!binding.Succeeded)
                return json.InvalidParameters(binding.Error);
            var parameters = binding.Value;
            parameters.Request.UserConfirmed = request.UserConfirmed;
            if (request.UserConfirmed && parameters.Request.BuildAfterGeneration)
                parameters.Request.UserConfirmedBuild = true;
            if (string.IsNullOrWhiteSpace(parameters.Request.ExpectedReviewHash))
                parameters.Request.ExpectedReviewHash = request.ConfirmationSummaryHash ?? string.Empty;
            var result = await workflow.ExecuteReviewAsync(parameters.ReviewId, parameters.Request, cancellationToken).ConfigureAwait(false);
            logger.LogInformation("DXAIFunction executed review {ReviewId} with status {Status}.", parameters.ReviewId, result.Status);
            return new DxAiFunctionInvocationResult { Succeeded = result.Status is CodeGenerationReviewStatuses.Generated or CodeGenerationReviewStatuses.BuildPassed, Status = result.Status, Value = result };
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(ExecuteCodeGenerationReviewFunction)}.{nameof(InvokeAsync)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(ExecuteCodeGenerationReviewFunction)}.{nameof(InvokeAsync)} failed.");
        throw;
    }
}

}

/// <summary>
/// Represents a reject code generation review function application type, grouping the state and behavior that belong to that domain concept.
/// </summary>
/// <param name="json">Devexpress ai function json service dependency used by the reject code generation review function workflow to provide the corresponding application capability.</param>
/// <param name="workflow">Code generation workflow service dependency used by the reject code generation review function workflow to provide the corresponding application capability.</param>
/// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
public sealed class RejectCodeGenerationReviewFunction(
    IDxAiFunctionJsonService json,
    ICodeGenerationWorkflowService workflow,
    ILogger<RejectCodeGenerationReviewFunction> logger) : IDxAiFunctionHandler
{
    /// <summary>
    /// Gets the descriptor value that forms part of the reject code generation review function state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The descriptor value exposed by <see cref="RejectCodeGenerationReviewFunction"/>.</value>
    public DxaichatFunctionInfo Descriptor { get; } = new(
        "codegen.review.reject",
        "POST",
        "/api/dxai/functions/codegen.review.reject/invoke",
        "Reject a pending code-generation change review without writing or building its payload.",
        "JSON parameters: reviewId plus RejectCodeGenerationReviewRequest fields expectedReviewHash, userConfirmed, and decisionNote.",
        "Requires fresh human confirmation and the exact review hash. Rejection does not delete project files or private knowledge.",
        IsReadOnly: false,
        AvailableToAi: true,
        RequiresHumanConfirmation: true,
        SupportsDirectInvocation: true,
        SupportsAutomaticInvocation: false,
        Source: "DIHandler",
        ParameterSchemaJson: """
        {
          "type": "object",
          "properties": {
            "reviewId": {
              "type": "string",
              "format": "uuid"
            },
            "request": {
              "type": "object",
              "properties": {
                "expectedReviewHash": {
                  "type": "string"
                },
                "userConfirmed": {
                  "type": "boolean"
                },
                "decisionNote": {
                  "type": "string"
                }
              },
              "required": [
                "expectedReviewHash"
              ]
            }
          },
          "required": [
            "reviewId",
            "request"
          ],
          "additionalProperties": false
        }
        """,
        SupportsDeferredApprovalRequest: true);

    /// <summary>
    /// Performs invoke for <see cref="RejectCodeGenerationReviewFunction"/>, keeping the operation consistent with the state and invariants of the surrounding reject code generation review function workflow.
    /// </summary>
    /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The DevExpress AI function invocation result produced by the operation.</returns>
    public async Task<DxAiFunctionInvocationResult> InvokeAsync(DxAiFunctionInvocationRequest request, CancellationToken cancellationToken = default)
    {
    try
    {
            var binding = json.Bind<CodeGenerationReviewRejectParameters>(request.Parameters);
            if (!binding.Succeeded)
                return json.InvalidParameters(binding.Error);
            var parameters = binding.Value;
            parameters.Request.UserConfirmed = request.UserConfirmed;
            if (string.IsNullOrWhiteSpace(parameters.Request.ExpectedReviewHash))
                parameters.Request.ExpectedReviewHash = request.ConfirmationSummaryHash ?? string.Empty;
            var review = await workflow.RejectReviewAsync(parameters.ReviewId, parameters.Request, cancellationToken).ConfigureAwait(false);
            logger.LogInformation("DXAIFunction rejected review {ReviewId}.", parameters.ReviewId);
            return new DxAiFunctionInvocationResult { Succeeded = true, Status = review.Status, Value = review };
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(RejectCodeGenerationReviewFunction)}.{nameof(InvokeAsync)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(RejectCodeGenerationReviewFunction)}.{nameof(InvokeAsync)} failed.");
        throw;
    }
}

}

/// <summary>
/// Represents a list LocalGPT projects function application type, grouping the state and behavior that belong to that domain concept.
/// </summary>
/// <param name="projects">Local gpt project service dependency used by the list LocalGPT projects function workflow to provide the corresponding application capability.</param>
/// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
public sealed class ListLocalGptProjectsFunction(
    ILocalGptProjectService projects,
    ILogger<ListLocalGptProjectsFunction> logger) : IDxAiFunctionHandler
{
    /// <summary>
    /// Gets the descriptor value that forms part of the list LocalGPT projects function state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The descriptor value exposed by <see cref="ListLocalGptProjectsFunction"/>.</value>
    public DxaichatFunctionInfo Descriptor { get; } = new(
        "localgpt.projects.list",
        "POST",
        "/api/dxai/functions/localgpt.projects.list/invoke",
        "List LocalGPT project records and their version/topic counts for current project-state awareness.",
        "JSON parameters: includeArchived optional boolean.",
        "Read-only database metadata. Recorded paths are descriptive context and never authorize filesystem access.",
        IsReadOnly: true,
        AvailableToAi: true,
        RequiresHumanConfirmation: false,
        SupportsDirectInvocation: true,
        SupportsAutomaticInvocation: true,
        Source: "DIHandler",
        ParameterSchemaJson: """
        {
          "type": "object",
          "properties": {
            "includeArchived": {
              "type": "boolean"
            }
          },
          "additionalProperties": false
        }
        """);

    /// <summary>
    /// Performs invoke for <see cref="ListLocalGptProjectsFunction"/>, keeping the operation consistent with the state and invariants of the surrounding list LocalGPT projects function workflow.
    /// </summary>
    /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The DevExpress AI function invocation result produced by the operation.</returns>
    public async Task<DxAiFunctionInvocationResult> InvokeAsync(DxAiFunctionInvocationRequest request, CancellationToken cancellationToken = default)
    {
    try
    {
            var parameters = request.Parameters.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null
                ? new LocalGptProjectListParameters()
                : request.Parameters.Deserialize<LocalGptProjectListParameters>(JsonOptions) ?? new LocalGptProjectListParameters();
            var values = await projects.GetProjectsAsync(parameters.IncludeArchived, cancellationToken).ConfigureAwait(false);
            logger.LogInformation("DXAIFunction listed {ProjectCount} LocalGPT project record(s).", values.Count);
            return new DxAiFunctionInvocationResult { Succeeded = true, Status = "Completed", Value = values };
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(ListLocalGptProjectsFunction)}.{nameof(InvokeAsync)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(ListLocalGptProjectsFunction)}.{nameof(InvokeAsync)} failed.");
        throw;
    }
}

    /// <summary>
    /// Stores the internal JSON options state used by <see cref="ListLocalGptProjectsFunction"/> while executing its surrounding workflow.
    /// </summary>
    private readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { PropertyNameCaseInsensitive = true };
}

/// <summary>
/// Represents a get LocalGPT project function application type, grouping the state and behavior that belong to that domain concept.
/// </summary>
/// <param name="json">Devexpress ai function json service dependency used by the get LocalGPT project function workflow to provide the corresponding application capability.</param>
/// <param name="projects">Local gpt project service dependency used by the get LocalGPT project function workflow to provide the corresponding application capability.</param>
/// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
public sealed class GetLocalGptProjectFunction(
    IDxAiFunctionJsonService json,
    ILocalGptProjectService projects,
    ILogger<GetLocalGptProjectFunction> logger) : IDxAiFunctionHandler
{
    /// <summary>
    /// Gets the descriptor value that forms part of the get LocalGPT project function state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The descriptor value exposed by <see cref="GetLocalGptProjectFunction"/>.</value>
    public DxaichatFunctionInfo Descriptor { get; } = new(
        "localgpt.project.get",
        "POST",
        "/api/dxai/functions/localgpt.project.get/invoke",
        "Read one LocalGPT project with its approved topics and version history before a council change review is prepared.",
        "JSON parameters: projectId required GUID.",
        "Read-only metadata. The stored project path is not accessed and supplies no write, build, Git, or execution authority.",
        IsReadOnly: true,
        AvailableToAi: true,
        RequiresHumanConfirmation: false,
        SupportsDirectInvocation: true,
        SupportsAutomaticInvocation: true,
        Source: "DIHandler",
        ParameterSchemaJson: """
        {
          "type": "object",
          "properties": {
            "projectId": {
              "type": "string",
              "format": "uuid"
            }
          },
          "required": [
            "projectId"
          ],
          "additionalProperties": false
        }
        """);

    /// <summary>
    /// Performs invoke for <see cref="GetLocalGptProjectFunction"/>, keeping the operation consistent with the state and invariants of the surrounding get LocalGPT project function workflow.
    /// </summary>
    /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The DevExpress AI function invocation result produced by the operation.</returns>
    public async Task<DxAiFunctionInvocationResult> InvokeAsync(DxAiFunctionInvocationRequest request, CancellationToken cancellationToken = default)
    {
    try
    {
            var binding = json.Bind<LocalGptProjectGetParameters>(request.Parameters);
            if (!binding.Succeeded)
                return json.InvalidParameters(binding.Error);
            var parameters = binding.Value;
            var value = await projects.GetProjectAsync(parameters.ProjectId, cancellationToken).ConfigureAwait(false);
            logger.LogInformation("DXAIFunction loaded LocalGPT project {ProjectId}; found={Found}.", parameters.ProjectId, value is not null);
            return new DxAiFunctionInvocationResult
            {
                Succeeded = value is not null,
                Status = value is null ? "NotFound" : "Completed",
                Value = value,
                Error = value is null ? "The LocalGPT project was not found." : null
            };
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(GetLocalGptProjectFunction)}.{nameof(InvokeAsync)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(GetLocalGptProjectFunction)}.{nameof(InvokeAsync)} failed.");
        throw;
    }
}

}

/// <summary>
/// Represents a list recent application logs function application type, grouping the state and behavior that belong to that domain concept.
/// </summary>
/// <param name="applicationLogs">Application log reader service dependency used by the list recent application logs function workflow to provide the corresponding application capability.</param>
/// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
public sealed class ListRecentApplicationLogsFunction(
    IApplicationLogReaderService applicationLogs,
    ILogger<ListRecentApplicationLogsFunction> logger) : IDxAiFunctionHandler
{
    /// <summary>
    /// Gets the descriptor value that forms part of the list recent application logs function state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The descriptor value exposed by <see cref="ListRecentApplicationLogsFunction"/>.</value>
    public DxaichatFunctionInfo Descriptor { get; } = new(
        "localgpt.logs.recent",
        "POST",
        "/api/dxai/functions/localgpt.logs.recent/invoke",
        "Read a bounded set of recent LocalGPT operational log summaries for live troubleshooting memory.",
        "JSON parameters: minimumLevel optional Trace/Debug/Information/Warning/Error/Critical; take optional integer 1 to 50.",
        "Read-only and bounded. Exception bodies are omitted from function results; prompts, model output, generated source, and secrets must not be logged.",
        IsReadOnly: true,
        AvailableToAi: true,
        RequiresHumanConfirmation: false,
        SupportsDirectInvocation: true,
        SupportsAutomaticInvocation: true,
        Source: "DIHandler",
        ParameterSchemaJson: """
        {
          "type": "object",
          "properties": {
            "minimumLevel": {
              "type": "string",
              "enum": [
                "Trace",
                "Debug",
                "Information",
                "Warning",
                "Error",
                "Critical"
              ]
            },
            "take": {
              "type": "integer",
              "minimum": 1,
              "maximum": 50
            }
          },
          "additionalProperties": false
        }
        """);

    /// <summary>
    /// Performs invoke for <see cref="ListRecentApplicationLogsFunction"/>, keeping the operation consistent with the state and invariants of the surrounding list recent application logs function workflow.
    /// </summary>
    /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The DevExpress AI function invocation result produced by the operation.</returns>
    public async Task<DxAiFunctionInvocationResult> InvokeAsync(DxAiFunctionInvocationRequest request, CancellationToken cancellationToken = default)
    {
    try
    {
            var parameters = request.Parameters.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null
                ? new RecentApplicationLogListParameters()
                : request.Parameters.Deserialize<RecentApplicationLogListParameters>(JsonOptions) ?? new RecentApplicationLogListParameters();
            var level = Enum.TryParse<LogLevel>(parameters.MinimumLevel, true, out var parsed) ? parsed : LogLevel.Warning;
            var entries = await applicationLogs.GetRecentAsync(level, Math.Clamp(parameters.Take, 1, 50), cancellationToken).ConfigureAwait(false);
            var safeEntries = entries.Select(entry => new
            {
                entry.Id,
                entry.TimestampUtc,
                entry.Level,
                entry.Category,
                entry.EventId,
                entry.EventName,
                Message = Limit(entry.Message, 1200),
                HasTechnicalException = !string.IsNullOrWhiteSpace(entry.Exception)
            }).ToList();
            logger.LogInformation("DXAIFunction returned {LogCount} recent application log summary row(s) at minimum level {MinimumLevel}.", safeEntries.Count, level);
            return new DxAiFunctionInvocationResult { Succeeded = true, Status = "Completed", Value = safeEntries };
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(ListRecentApplicationLogsFunction)}.{nameof(InvokeAsync)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(ListRecentApplicationLogsFunction)}.{nameof(InvokeAsync)} failed.");
        throw;
    }
}

    /// <summary>
    /// Stores the internal JSON options state used by <see cref="ListRecentApplicationLogsFunction"/> while executing its surrounding workflow.
    /// </summary>
    private readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { PropertyNameCaseInsensitive = true };
    /// <summary>
    /// Performs limit for <see cref="ListRecentApplicationLogsFunction"/>, keeping the operation consistent with the state and invariants of the surrounding list recent application logs function workflow.
    /// </summary>
    /// <param name="value">Value value supplied to the list recent application logs function operation and used when producing its result.</param>
    /// <param name="max">Max value supplied to the list recent application logs function operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string Limit(string value, int max) {
    try
    {
        return value.Length <= max ? value : value[..max] + "...";
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(ListRecentApplicationLogsFunction)}.{nameof(Limit)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(ListRecentApplicationLogsFunction)}.{nameof(Limit)} failed.");
        throw;
    }
}
}

/// <summary>
/// Represents a list council knowledge function application type, grouping the state and behavior that belong to that domain concept.
/// </summary>
/// <param name="knowledge">Council knowledge service dependency used by the list council knowledge function workflow to provide the corresponding application capability.</param>
/// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
public sealed class ListCouncilKnowledgeFunction(
    ICouncilKnowledgeService knowledge,
    ILogger<ListCouncilKnowledgeFunction> logger) : IDxAiFunctionHandler
{
    /// <summary>
    /// Gets the descriptor value that forms part of the list council knowledge function state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The descriptor value exposed by <see cref="ListCouncilKnowledgeFunction"/>.</value>
    public DxaichatFunctionInfo Descriptor { get; } = new(
        "localgpt.knowledge.list",
        "POST",
        "/api/dxai/functions/localgpt.knowledge.list/invoke",
        "List bounded, approved Council knowledge summaries for source-backed project and architecture context.",
        "JSON parameters: optional query string for topic/content/tag filtering; includeArchived optional boolean; take optional integer 1 to 30.",
        "Read-only. Knowledge is context, not authority. Results include bounded excerpts, review metadata and an authoritative TrainingContentSha256 for eligible training revisions.",
        IsReadOnly: true,
        AvailableToAi: true,
        RequiresHumanConfirmation: false,
        SupportsDirectInvocation: true,
        SupportsAutomaticInvocation: true,
        Source: "DIHandler",
        ParameterSchemaJson: """
        {
          "type": "object",
          "properties": {
            "query": {
              "type": "string",
              "maxLength": 200
            },
            "includeArchived": {
              "type": "boolean"
            },
            "take": {
              "type": "integer",
              "minimum": 1,
              "maximum": 30
            }
          },
          "additionalProperties": false
        }
        """);

    /// <summary>
    /// Performs invoke for <see cref="ListCouncilKnowledgeFunction"/>, keeping the operation consistent with the state and invariants of the surrounding list council knowledge function workflow.
    /// </summary>
    /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The DevExpress AI function invocation result produced by the operation.</returns>
    public async Task<DxAiFunctionInvocationResult> InvokeAsync(DxAiFunctionInvocationRequest request, CancellationToken cancellationToken = default)
    {
    try
    {
            var parameters = request.Parameters.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null
                ? new CouncilKnowledgeListParameters()
                : request.Parameters.Deserialize<CouncilKnowledgeListParameters>(JsonOptions) ?? new CouncilKnowledgeListParameters();
            var requestedTake = Math.Clamp(parameters.Take, 1, 30);
            var query = (parameters.Query ?? string.Empty).Trim();
            var sourceTake = string.IsNullOrWhiteSpace(query) ? requestedTake : 100;
            // Full documents have a separate, verified global lookup. Project passages need scoped consent.
            var entries = await knowledge.GetNotesAsync(parameters.IncludeArchived, sourceTake, cancellationToken).ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(query))
            {
                entries = entries.Where(entry =>
                        (entry.Topic ?? string.Empty).Contains(query, StringComparison.OrdinalIgnoreCase) ||
                        (entry.Scope ?? string.Empty).Contains(query, StringComparison.OrdinalIgnoreCase) ||
                        (entry.Content ?? string.Empty).Contains(query, StringComparison.OrdinalIgnoreCase) ||
                        (entry.Source ?? string.Empty).Contains(query, StringComparison.OrdinalIgnoreCase) ||
                        (entry.Tags ?? string.Empty).Contains(query, StringComparison.OrdinalIgnoreCase))
                    .Take(requestedTake)
                    .ToList();
            }
            var snapshotUtc = DateTime.UtcNow;
            var summaries = entries.Take(requestedTake).Select(entry =>
            {
                var receipt = knowledge.InspectTrainingRevision(entry, snapshotUtc);
                return new
            {
                entry.Id,
                entry.Topic,
                entry.Scope,
                ContentExcerpt = Limit(entry.Content, 1200),
                ContentLength = entry.Content?.Length ?? 0,
                TrainingContentSha256 = receipt.ContentSha256,
                TrainingIneligibleReason = receipt.IneligibleReason,
                entry.Source,
                entry.Tags,
                entry.Confidence,
                entry.VerificationStatus,
                entry.ReviewStatus,
                entry.IsUserApproved,
                entry.IsArchived,
                entry.ExpiresAtUtc,
                entry.StalenessDetectedAtUtc,
                entry.SupersededByKnowledgeId,
                entry.UpdatedAtUtc
            };
            }).ToList();
            logger.LogInformation("DXAIFunction listed {KnowledgeCount} bounded Council knowledge summary row(s).", summaries.Count);
            return new DxAiFunctionInvocationResult { Succeeded = true, Status = "Completed", Value = summaries };
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(ListCouncilKnowledgeFunction)}.{nameof(InvokeAsync)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(ListCouncilKnowledgeFunction)}.{nameof(InvokeAsync)} failed.");
        throw;
    }
}

    /// <summary>
    /// Stores the internal JSON options state used by <see cref="ListCouncilKnowledgeFunction"/> while executing its surrounding workflow.
    /// </summary>
    private readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { PropertyNameCaseInsensitive = true };
    /// <summary>
    /// Performs limit for <see cref="ListCouncilKnowledgeFunction"/>, keeping the operation consistent with the state and invariants of the surrounding list council knowledge function workflow.
    /// </summary>
    /// <param name="value">Value value supplied to the list council knowledge function operation and used when producing its result.</param>
    /// <param name="max">Max value supplied to the list council knowledge function operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string Limit(string value, int max) {
    try
    {
        return value.Length <= max ? value : value[..max] + "...";
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(ListCouncilKnowledgeFunction)}.{nameof(Limit)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(ListCouncilKnowledgeFunction)}.{nameof(Limit)} failed.");
        throw;
    }
}
}

/// <summary>
/// Represents a list chat memory conversations function application type, grouping the state and behavior that belong to that domain concept.
/// </summary>
/// <param name="memory">Chat memory service dependency used by the list chat memory conversations function workflow to provide the corresponding application capability.</param>
/// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
public sealed class ListChatMemoryConversationsFunction(
    IChatMemoryService memory,
    ILogger<ListChatMemoryConversationsFunction> logger) : IDxAiFunctionHandler
{
    /// <summary>
    /// Gets the descriptor value that forms part of the list chat memory conversations function state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The descriptor value exposed by <see cref="ListChatMemoryConversationsFunction"/>.</value>
    public DxaichatFunctionInfo Descriptor { get; } = new(
        "localgpt.memory.conversations",
        "POST",
        "/api/dxai/functions/localgpt.memory.conversations/invoke",
        "List recent LocalGPT conversation metadata so the user and model can select an existing cooperation thread.",
        "JSON parameters: take optional integer 1 to 50.",
        "Read-only metadata only. Message bodies and hidden reasoning are not returned by this automatic function.",
        IsReadOnly: true,
        AvailableToAi: true,
        RequiresHumanConfirmation: false,
        SupportsDirectInvocation: true,
        SupportsAutomaticInvocation: true,
        Source: "DIHandler",
        ParameterSchemaJson: """
        {
          "type": "object",
          "properties": {
            "take": {
              "type": "integer",
              "minimum": 1,
              "maximum": 50
            }
          },
          "additionalProperties": false
        }
        """);

    /// <summary>
    /// Performs invoke for <see cref="ListChatMemoryConversationsFunction"/>, keeping the operation consistent with the state and invariants of the surrounding list chat memory conversations function workflow.
    /// </summary>
    /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The DevExpress AI function invocation result produced by the operation.</returns>
    public async Task<DxAiFunctionInvocationResult> InvokeAsync(DxAiFunctionInvocationRequest request, CancellationToken cancellationToken = default)
    {
    try
    {
            var parameters = request.Parameters.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null
                ? new ChatMemoryConversationListParameters()
                : request.Parameters.Deserialize<ChatMemoryConversationListParameters>(JsonOptions) ?? new ChatMemoryConversationListParameters();
            var entries = await memory.GetConversationsAsync(Math.Clamp(parameters.Take, 1, 50), cancellationToken).ConfigureAwait(false);
            logger.LogInformation("DXAIFunction listed {ConversationCount} chat-memory conversation summary row(s).", entries.Count);
            return new DxAiFunctionInvocationResult { Succeeded = true, Status = "Completed", Value = entries };
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(ListChatMemoryConversationsFunction)}.{nameof(InvokeAsync)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(ListChatMemoryConversationsFunction)}.{nameof(InvokeAsync)} failed.");
        throw;
    }
}

    /// <summary>
    /// Stores the internal JSON options state used by <see cref="ListChatMemoryConversationsFunction"/> while executing its surrounding workflow.
    /// </summary>
    private readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { PropertyNameCaseInsensitive = true };
}


/// <summary>
/// Represents a request human collaboration function application type, grouping the state and behavior that belong to that domain concept.
/// </summary>
/// <param name="vocabulary">Local gpt vocabulary service dependency used by the request human collaboration function workflow to provide the corresponding application capability.</param>
/// <param name="collaboration">Human collaboration service dependency used by the request human collaboration function workflow to provide the corresponding application capability.</param>
/// <param name="ambientContext">Ambient local gpt context dependency used by the request human collaboration function workflow to provide the corresponding application capability.</param>
/// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
public sealed class RequestHumanCollaborationFunction(ILocalGptVocabularyService vocabulary,

    IHumanCollaborationService collaboration,
    IAmbientLocalGptContext ambientContext,
    ILogger<RequestHumanCollaborationFunction> logger) : IDxAiFunctionHandler
{
    /// <summary>
    /// Stores the internal JSON options state used by <see cref="RequestHumanCollaborationFunction"/> while executing its surrounding workflow.
    /// </summary>
    private readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    /// <summary>
    /// Gets the descriptor value that forms part of the request human collaboration function state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The descriptor value exposed by <see cref="RequestHumanCollaborationFunction"/>.</value>
    public DxaichatFunctionInfo Descriptor { get; } = new(
        "human.collaboration.request",
        "POST",
        "/api/dxai/functions/human.collaboration.request/invoke",
        "Ask the local human participant for bounded feedback or guidance, with an explicit Council scope and execution gate. Reuse authoritative discovery and existing human guidance before asking; consolidate one missing topic instead of repeating equivalent questions from multiple members.",
        "JSON parameters: kind Feedback or Guidance; title and description required. questionScope is Member, SelectedMembers, or Consensus; use Consensus only when all participating members explicitly agreed on the same question. gate is None, NextPhase, NextRound, or Completion. targetMembers identifies affected models. Use a blocking gate only when that boundary genuinely cannot be crossed without the answer. Do not ask again for facts already present in the current Council briefing, attachments, onboarding discovery, hardware roads, or prior human answers.",
        "Coordination-only. This function may create a persistent inbox question and pause only its declared Council boundary. It cannot approve operations, create trusted human identity, or authorize tools and side effects.",
        IsReadOnly: false,
        AvailableToAi: true,
        RequiresHumanConfirmation: false,
        SupportsDirectInvocation: true,
        SupportsAutomaticInvocation: true,
        Source: "DIHandler",
        ParameterSchemaJson: """
        {
          "type": "object",
          "properties": {
            "kind": { "type": "string", "enum": ["Feedback", "Guidance"] },
            "title": { "type": "string", "maxLength": 240 },
            "description": { "type": "string", "maxLength": 2000 },
            "requestedRole": { "type": "string", "maxLength": 160 },
            "responsePrompt": { "type": "string", "maxLength": 500 },
            "inputType": { "type": "string", "enum": ["text", "memo", "number", "date", "yesno", "choice"], "description": "Optional Chat checklist item. One question at a time. Use 2-8 suggestedResponses for choice. Answers never authorize execution." },
            "suggestedResponses": {
              "type": "array",
              "items": { "type": "string", "maxLength": 200 },
              "maxItems": 8
            },
            "prefillText": { "type": "string", "maxLength": 2000 },
            "allowFreeText": { "type": "boolean" },
            "questionScope": { "type": "string", "enum": ["Member", "SelectedMembers", "Consensus"] },
            "gate": { "type": "string", "enum": ["None", "NextPhase", "NextRound", "Completion"] },
            "targetMembers": {
              "type": "array",
              "items": { "type": "string", "maxLength": 160 },
              "maxItems": 16
            },
            "requiredBeforeCompletion": { "type": "boolean", "description": "Backward-compatible alias for gate=Completion." }
          },
          "required": ["title", "description"],
          "additionalProperties": false
        }
        """,
        IsCoordinationOnly: true);

    /// <summary>
    /// Performs invoke for <see cref="RequestHumanCollaborationFunction"/>, keeping the operation consistent with the state and invariants of the surrounding request human collaboration function workflow.
    /// </summary>
    /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The DevExpress AI function invocation result produced by the operation.</returns>
    public async Task<DxAiFunctionInvocationResult> InvokeAsync(
        DxAiFunctionInvocationRequest request,
        CancellationToken cancellationToken = default)
    {
    try
    {
            var parameters = request.Parameters.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null
                ? new HumanCollaborationRequestParameters()
                : request.Parameters.Deserialize<HumanCollaborationRequestParameters>(JsonOptions) ?? new HumanCollaborationRequestParameters();
            if (string.IsNullOrWhiteSpace(parameters.Title) || string.IsNullOrWhiteSpace(parameters.Description))
                throw new JsonException("title and description are required.");

            var kind = string.Equals(parameters.Kind, vocabulary.Get().HumanRequestGuidance, StringComparison.OrdinalIgnoreCase)
                ? vocabulary.Get().HumanRequestGuidance
                : vocabulary.Get().HumanRequestFeedback;
            var ambient = ambientContext.Current;
            var questionScope = NormalizeQuestionScope(parameters.QuestionScope);
            var gateMode = NormalizeGateMode(parameters.Gate, parameters.RequiredBeforeCompletion);
            var targetMembers = (parameters.TargetMembers ?? [])
                .Where(item => !string.IsNullOrWhiteSpace(item))
                .Select(item => item.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(16)
                .ToArray();
            if (questionScope == "SelectedMembers" && targetMembers.Length == 0)
                questionScope = "Member";
            if (questionScope == "Member" && targetMembers.Length == 0 && !string.IsNullOrWhiteSpace(ambient.ActorDisplayName))
                targetMembers = [ambient.ActorDisplayName];
            var suggestions = (parameters.SuggestedResponses ?? [])
                .Where(item => !string.IsNullOrWhiteSpace(item))
                .Select(item => item.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(8)
                .ToArray();
            var label = parameters.EncodeLabel(suggestions);
            if (!string.IsNullOrWhiteSpace(parameters.InputType))
            {
                parameters.ResponsePrompt = label;
                parameters.PrefillText = string.Empty;
                parameters.AllowFreeText = parameters.InputType.Trim().ToLowerInvariant() is "text" or "memo" or "number" or "date";
            }
            var earliestCouncilRound = gateMode == "NextRound"
                ? Math.Max(0, ambient.CouncilRound + 1)
                : Math.Max(0, ambient.CouncilRound);
            // Equivalent coordination questions inside one Council run share a fingerprint even when
            // another member or later round asks them. Presentation scope remains stored on the request,
            // but it must not manufacture duplicate human work for the same question.
            var fingerprintSource = JsonSerializer.Serialize(new
            {
                kind,
                Title = parameters.Title.Trim(),
                Description = parameters.Description.Trim(),
                RequestedRole = parameters.RequestedRole?.Trim(),
                ResponsePrompt = parameters.ResponsePrompt?.Trim(),
                Suggestions = suggestions,
                PrefillText = parameters.PrefillText?.Trim(),
                parameters.AllowFreeText,
                questionScope,
                gateMode,
                parameters.RequiredBeforeCompletion,
                ambient.CouncilRunId
            }, JsonOptions);
            var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(fingerprintSource))).ToLowerInvariant();
            var gate = await collaboration.AuthorizeOrEnqueueAsync(
                new HumanApprovalRequestSpec(
                    $"human-question:{ambient.CouncilRunId?.ToString("N") ?? "general"}:{fingerprint}",
                    "human.collaboration.request",
                    parameters.Title,
                    parameters.Description,
                    "Low",
                    nameof(RequestHumanCollaborationFunction),
                    ambient.ActorDisplayName,
                    string.IsNullOrWhiteSpace(parameters.RequestedRole) ? "Human collaborator" : parameters.RequestedRole,
                    ambient.CouncilRunId,
                    earliestCouncilRound,
                    parameters.RequiredBeforeCompletion,
                    IsSensitive: false,
                    RequestKind: kind,
                    SuggestedResponsesText: string.Join('\n', suggestions),
                    ResponsePrompt: parameters.ResponsePrompt ?? string.Empty,
                    PrefillText: parameters.PrefillText ?? string.Empty,
                    AllowFreeText: parameters.AllowFreeText,
                    ParameterFingerprint: fingerprint,
                    QuestionScope: questionScope,
                    GateMode: gateMode,
                    TargetMembersText: string.Join('\n', targetMembers),
                    RequestedCouncilRound: Math.Max(0, ambient.CouncilRound),
                    RequestedCouncilPhase: ambient.Phase),
                directHumanConfirmation: false,
                cancellationToken).ConfigureAwait(false);

            logger.LogInformation(
                "DXAIFunction queued human {RequestKind} request {RequestId} for council run {CouncilRunId}; question content was omitted from logs.",
                kind,
                gate.RequestId,
                ambient.CouncilRunId);
            return new DxAiFunctionInvocationResult
            {
                Succeeded = gate.RequestId is not null,
                Status = gate.Status,
                Value = new
                {
                    gate.RequestId,
                    gate.CorrelationId,
                    RequestKind = kind,
                    QuestionScope = questionScope,
                    Gate = gateMode,
                    TargetMembers = targetMembers,
                    EntersNextHeartbeat = ambient.CouncilRunId is not null,
                    BlocksNextPhase = gateMode == "NextPhase",
                    BlocksNextRound = gateMode == "NextRound",
                    BlocksCompletion = gateMode == "Completion",
                    BlocksUnrelatedWork = false
                },
                Error = gate.RequestId is null ? gate.Message : null
            };
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(RequestHumanCollaborationFunction)}.{nameof(InvokeAsync)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(RequestHumanCollaborationFunction)}.{nameof(InvokeAsync)} failed.");
        throw;
    }
}


    /// <summary>
    /// Normalizes question scope for <see cref="RequestHumanCollaborationFunction"/>, keeping the operation consistent with the state and invariants of the surrounding request human collaboration function workflow.
    /// </summary>
    /// <param name="value">Value value supplied to the request human collaboration function operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string NormalizeQuestionScope(string? value)
    {
    try
    {
            if (string.Equals(value, "Consensus", StringComparison.OrdinalIgnoreCase))
                return "Consensus";
            if (string.Equals(value, "SelectedMembers", StringComparison.OrdinalIgnoreCase))
                return "SelectedMembers";
            return "Member";
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(RequestHumanCollaborationFunction)}.{nameof(NormalizeQuestionScope)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(RequestHumanCollaborationFunction)}.{nameof(NormalizeQuestionScope)} failed.");
        throw;
    }
}

    /// <summary>
    /// Normalizes gate mode for <see cref="RequestHumanCollaborationFunction"/>, keeping the operation consistent with the state and invariants of the surrounding request human collaboration function workflow.
    /// </summary>
    /// <param name="value">Value value supplied to the request human collaboration function operation and used when producing its result.</param>
    /// <param name="requiredBeforeCompletion">Value indicating whether required before completion should apply to this operation.</param>
    /// <returns>The string produced by the operation.</returns>
    private string NormalizeGateMode(string? value, bool requiredBeforeCompletion)
    {
    try
    {
            if (string.Equals(value, "NextPhase", StringComparison.OrdinalIgnoreCase))
                return "NextPhase";
            if (string.Equals(value, "NextRound", StringComparison.OrdinalIgnoreCase))
                return "NextRound";
            if (string.Equals(value, "Completion", StringComparison.OrdinalIgnoreCase) || requiredBeforeCompletion)
                return "Completion";
            return "None";
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(RequestHumanCollaborationFunction)}.{nameof(NormalizeGateMode)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(RequestHumanCollaborationFunction)}.{nameof(NormalizeGateMode)} failed.");
        throw;
    }
}
}

/// <summary>Expose only question states for the ambient Council. Neither model input nor a conversation id selects a run.</summary>
public sealed class CouncilChecklistStatusFunction(ILogger<CouncilChecklistStatusFunction> diagnosticLogger,
    IAmbientLocalGptContext context, IDbContextFactory<LocalGptMemoryDbContext> factory) : IDxAiFunctionHandler
{
    public DxaichatFunctionInfo Descriptor { get; } = new(
        "human.collaboration.progress", "POST", "/api/dxai/functions/human.collaboration.progress/invoke",
        "Inspect guidance and feedback progress for the active Council before asking again.",
        "No parameters. Shows the last 100 questions in this run with round, decision status and gate.",
        "Read-only. No answers, approval data or other sessions.",
        IsReadOnly: true, AvailableToAi: true, RequiresHumanConfirmation: false, SupportsDirectInvocation: true,
        SupportsAutomaticInvocation: true, Source: "DIHandler",
        ParameterSchemaJson: """{"type":"object","properties":{},"additionalProperties":false}""");

    public async Task<DxAiFunctionInvocationResult> InvokeAsync(DxAiFunctionInvocationRequest request,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (context.Current.CouncilRunId is not Guid run || run == Guid.Empty)
                return new() { Succeeded = false, Status = "NoCouncil", Error = "Join a Council to inspect its checklist." };
            await using var db = await factory.CreateDbContextAsync(cancellationToken);
            var questions = await db.HumanCollaborationRequests.AsNoTracking()
                .Where(item => item.CouncilRunId == run && item.OperationKey == "human.collaboration.request")
                .OrderByDescending(item => item.RequestedAtUtc).ThenBy(item => item.Id).Take(100)
                .Select(item => new { item.Id, item.RequestedCouncilRound, item.GateMode, item.Status, Answered = item.DecidedAtUtc != null })
                .ToArrayAsync(cancellationToken);
            return new() { Succeeded = true, Status = "Read", Value = questions };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("CouncilChecklistStatusFunction.InvokeAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
