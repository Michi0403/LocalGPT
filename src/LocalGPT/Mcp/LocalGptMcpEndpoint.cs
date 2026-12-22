using LocalGPT.BusinessObjects;
using LocalGPT.Services.OneWire;
using LocalGPT.Interfaces;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace LocalGPT.Mcp;

/// <summary>
/// Implements the LocalGPT MCP Streamable HTTP JSON-RPC boundary without duplicating the underlying project,
/// knowledge, toolchain or DX-function business logic. LocalGPT remains authoritative for approvals and data policy.
/// </summary>
/// <param name="optionMonitor">Mcp gateway options dependency used by the local GPT mcp endpoint workflow to provide the corresponding application capability.</param>
/// <param name="accessor">Accessor value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
/// <param name="functions">Devexpress ai function registry dependency used by the local GPT mcp endpoint workflow to provide the corresponding application capability.</param>
/// <param name="dataProtectionProvider">Data protection provider dependency used by the local GPT mcp endpoint workflow to provide the corresponding application capability.</param>
/// <param name="runtimePolicy">Local gpt runtime policy data service dependency used by the local GPT mcp endpoint workflow to provide the corresponding application capability.</param>
/// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
public sealed class LocalGptMcpEndpoint(
    IOptionsMonitor<McpGatewayOptions> optionMonitor,
    LocalGptMcpGatewayAccessor accessor,
    IDxAiFunctionRegistry functions,
    IDataProtectionProvider dataProtectionProvider,
    ILocalGptRuntimePolicyDataService runtimePolicy,
    ILogger<LocalGptMcpEndpoint> logger)
{
    /// <summary>
    /// Stores the internal JSON options state used by <see cref="LocalGptMcpEndpoint"/> while executing its surrounding workflow.
    /// </summary>
    private readonly JsonSerializerOptions JsonOptions = new(new FamilyWireJsonConventions().CreateWebOptions())
    {
        WriteIndented = false
    };
    /// <summary>
    /// Stores the data protector dependency used by <see cref="LocalGptMcpEndpoint"/> to delegate that application responsibility to its owning collaborator.
    /// </summary>
    private readonly IDataProtector ApprovalStateProtector = dataProtectionProvider.CreateProtector("LocalGPT.Mcp.ApprovalMrtr.v1");
    /// <summary>
    /// Gets the parameters value that forms part of the local GPT mcp endpoint state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The parameters value exposed by <see cref="LocalGptMcpEndpoint"/>.</value>
    private McpGatewayRuntimeParameters Parameters => runtimePolicy.GetJson<McpGatewayRuntimeParameters>("McpGatewayRuntimeParametersJson");

    /// <summary>Handles one MCP Streamable HTTP POST containing a JSON-RPC request or notification.</summary>
    /// <param name="context">Context value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    public async Task HandlePostAsync(HttpContext context)
    {
        var options = optionMonitor.CurrentValue;
        if (!TryAuthorize(context, options, out var denial))
        {
            context.Response.StatusCode = denial;
            return;
        }

        context.Response.Headers.CacheControl = "no-store";

        try
        {
            if (context.Request.ContentLength is long length && length > Math.Clamp(options.MaxRequestBodyBytes, Parameters.MinimumRequestBodyBytes, Parameters.MaximumRequestBodyBytes))
            {
                context.Response.StatusCode = StatusCodes.Status413PayloadTooLarge;
                return;
            }

            using var body = await JsonDocument.ParseAsync(context.Request.Body, cancellationToken: context.RequestAborted).ConfigureAwait(false);
            if (body.RootElement.ValueKind != JsonValueKind.Object)
            {
                await WriteErrorAsync(context, null, -32600, "Invalid Request").ConfigureAwait(false);
                return;
            }

            var request = body.RootElement;
            var hasId = request.TryGetProperty("id", out var id);
            var idNode = hasId ? JsonNode.Parse(id.GetRawText()) : null;
            if (!request.TryGetProperty("jsonrpc", out var jsonrpc) || jsonrpc.GetString() != "2.0" ||
                !request.TryGetProperty("method", out var methodElement) || string.IsNullOrWhiteSpace(methodElement.GetString()))
            {
                await WriteErrorAsync(context, idNode, -32600, "Invalid Request").ConfigureAwait(false);
                return;
            }

            var method = methodElement.GetString()!;
            request.TryGetProperty("params", out var parameters);
            var protocol = ResolveProtocol(context, method, parameters, options);
            if (protocol.ErrorCode is int protocolError)
            {
                await WriteErrorAsync(
                    context,
                    idNode,
                    protocolError,
                    protocol.ErrorMessage ?? "Unsupported MCP protocol request.",
                    protocol.ErrorData,
                    StatusCodes.Status400BadRequest).ConfigureAwait(false);
                return;
            }

            SetProtocolResponseHeader(context, protocol.ProtocolVersion);
            if (!hasId)
            {
                await HandleNotificationAsync(method, parameters, protocol, context.RequestAborted).ConfigureAwait(false);
                context.Response.StatusCode = StatusCodes.Status202Accepted;
                return;
            }

            var result = await DispatchAsync(method, parameters, protocol, options, context.RequestAborted).ConfigureAwait(false);
            if (result.ErrorCode is int errorCode)
            {
                await WriteErrorAsync(context, idNode, errorCode, result.ErrorMessage ?? "MCP request failed.", result.ErrorData).ConfigureAwait(false);
                return;
            }

            await WriteResultAsync(context, idNode, result.Result, protocol, method, options).ConfigureAwait(false);
        }
        catch (JsonException exception)
        {
            logger.LogWarning(exception, "LocalGPT MCP rejected malformed JSON; request content was omitted from logs.");
            if (!context.Response.HasStarted)
                await WriteErrorAsync(context, null, -32700, "Parse error").ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            logger.LogDebug("LocalGPT MCP request ended because the client disconnected or cancelled the request.");
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "LocalGPT MCP request failed; request parameters and returned data were omitted from logs.");
            if (!context.Response.HasStarted)
                await WriteErrorAsync(context, null, -32603, "Internal error. Review LocalGPT logs.").ConfigureAwait(false);
        }
    }

    /// <summary>Handles GET on a stateless MCP endpoint. LocalGPT deliberately does not open a server-initiated SSE channel.</summary>
    /// <param name="context">Context value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    public Task HandleGetAsync(HttpContext context)
    {
        try
        {
            var options = optionMonitor.CurrentValue;
            if (!TryAuthorize(context, options, out var denial))
            {
                context.Response.StatusCode = denial;
                return Task.CompletedTask;
            }

            context.Response.StatusCode = StatusCodes.Status405MethodNotAllowed;
            context.Response.Headers.Allow = "POST";
            return Task.CompletedTask;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LocalGptMcpEndpoint.HandleGetAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Rejects DELETE because the LocalGPT MCP gateway is stateless and owns no transport sessions.</summary>
    /// <param name="context">Context value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    public Task HandleDeleteAsync(HttpContext context)
    {
        try
        {
            var options = optionMonitor.CurrentValue;
            if (!TryAuthorize(context, options, out var denial))
            {
                context.Response.StatusCode = denial;
                return Task.CompletedTask;
            }

            context.Response.StatusCode = StatusCodes.Status405MethodNotAllowed;
            context.Response.Headers.Allow = "POST";
            return Task.CompletedTask;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LocalGptMcpEndpoint.HandleDeleteAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Resolves protocol for <see cref="LocalGptMcpEndpoint"/>, keeping the operation consistent with the state and invariants of the surrounding local GPT mcp endpoint workflow.
    /// </summary>
    /// <param name="context">Context value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <param name="method">Method value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <param name="parameters">Parameters value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <param name="options">Options containing the caller-supplied values that control this operation.</param>
    /// <returns>The mcp protocol context produced by the operation.</returns>
    private McpProtocolContext ResolveProtocol(HttpContext context, string method, JsonElement parameters, McpGatewayOptions options)
    {
        try
        {
            if (method.Equals("initialize", StringComparison.Ordinal))
            {
                if (!options.EnableLegacyProtocol)
                    return ProtocolError(-32022, "Legacy MCP initialize compatibility is disabled.", options);
                return new McpProtocolContext(false, NormalizeLegacyProtocolVersion(options.LegacyProtocolVersion), null, null, null);
            }

            var modernVersion = GetModernMetaString(parameters, "io.modelcontextprotocol/protocolVersion");
            var headerVersion = context.Request.Headers["MCP-Protocol-Version"].ToString().Trim();
            var wantsModern = method.Equals("server/discover", StringComparison.Ordinal) ||
                              string.Equals(modernVersion, NormalizeModernProtocolVersion(options.ProtocolVersion), StringComparison.Ordinal) ||
                              string.Equals(headerVersion, NormalizeModernProtocolVersion(options.ProtocolVersion), StringComparison.Ordinal);

            if (!wantsModern)
            {
                if (options.EnableLegacyProtocol)
                    return new McpProtocolContext(false, NormalizeLegacyProtocolVersion(options.LegacyProtocolVersion), null, null, null);
                if (!options.EnableModernProtocol)
                    return ProtocolError(-32022, "No MCP protocol mode is enabled.", options);
                wantsModern = true;
            }

            if (!options.EnableModernProtocol)
                return ProtocolError(-32022, "Modern MCP is disabled by LocalGPT gateway policy.", options);

            var configuredModern = NormalizeModernProtocolVersion(options.ProtocolVersion);
            if (parameters.ValueKind != JsonValueKind.Object ||
                !parameters.TryGetProperty("_meta", out var metadata) || metadata.ValueKind != JsonValueKind.Object)
                return ProtocolError(-32602, "Modern MCP requests require params._meta protocol metadata.", options);

            if (!metadata.TryGetProperty("io.modelcontextprotocol/protocolVersion", out var metadataProtocol) ||
                metadataProtocol.ValueKind != JsonValueKind.String ||
                !string.Equals(metadataProtocol.GetString(), configuredModern, StringComparison.Ordinal))
                return ProtocolError(-32022, $"Modern MCP requires protocol version {configuredModern}.", options);

            if (!metadata.TryGetProperty("io.modelcontextprotocol/clientCapabilities", out var clientCapabilities) ||
                clientCapabilities.ValueKind != JsonValueKind.Object)
                return ProtocolError(-32602, "Modern MCP requests require params._meta io.modelcontextprotocol/clientCapabilities.", options);

            if (options.RequireModernRoutingHeaders)
            {
                if (!string.Equals(headerVersion, configuredModern, StringComparison.Ordinal))
                    return ProtocolError(-32020, $"MCP-Protocol-Version must be {configuredModern}.", options);

                var methodHeader = context.Request.Headers["Mcp-Method"].ToString();
                if (!string.Equals(methodHeader, method, StringComparison.Ordinal))
                    return ProtocolError(-32020, "Mcp-Method must match the JSON-RPC method.", options);

                var subject = GetRoutingSubject(method, parameters);
                if (!string.IsNullOrWhiteSpace(subject))
                {
                    var nameHeader = context.Request.Headers["Mcp-Name"].ToString();
                    if (!string.Equals(nameHeader, subject, StringComparison.Ordinal))
                        return ProtocolError(-32020, "Mcp-Name must match the addressed MCP tool, prompt, or resource.", options);
                }
            }

            var clientInfo = metadata.TryGetProperty("io.modelcontextprotocol/clientInfo", out var suppliedClientInfo) && suppliedClientInfo.ValueKind == JsonValueKind.Object
                ? suppliedClientInfo.GetRawText()
                : null;
            return new McpProtocolContext(true, configuredModern, clientCapabilities.GetRawText(), clientInfo, null);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "LocalGPT MCP protocol negotiation failed; request metadata was omitted from logs.");
            return ProtocolError(-32602, "LocalGPT could not validate the MCP request protocol metadata.", options);
        }
    }

    /// <summary>
    /// Performs dispatch for <see cref="LocalGptMcpEndpoint"/>, keeping the operation consistent with the state and invariants of the surrounding local GPT mcp endpoint workflow.
    /// </summary>
    /// <param name="method">Method value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <param name="parameters">Parameters value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <param name="protocol">Protocol value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <param name="options">Options containing the caller-supplied values that control this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The mcp dispatch result produced by the operation.</returns>
    private async Task<McpDispatchResult> DispatchAsync(
        string method,
        JsonElement parameters,
        McpProtocolContext protocol,
        McpGatewayOptions options,
        CancellationToken cancellationToken)
    {
        try
        {
            if (protocol.IsModern && method.Equals("initialize", StringComparison.Ordinal))
                return Error(-32601, "Modern MCP does not use initialize; call server/discover.");
            if (!protocol.IsModern && method.Equals("server/discover", StringComparison.Ordinal))
                return Error(-32601, "server/discover requires modern MCP request metadata.");

            if (options.SpecialistOnly && method is not ("server/discover" or "initialize" or "ping" or "tools/list" or "tools/call"))
                return Error(-32601, "This gateway serves a model specialist only.");
            return method switch
            {
                "server/discover" when protocol.IsModern => Discover(options),
                "initialize" when !protocol.IsModern => Initialize(parameters, options),
                "ping" when !protocol.IsModern => Success(new JsonObject()),
                "tools/list" => options.ExposeTools ? ListTools(parameters, options) : MethodDisabled("tools"),
                "tools/call" => options.ExposeTools ? await CallToolAsync(parameters, protocol, options, cancellationToken).ConfigureAwait(false) : MethodDisabled("tools"),
                "resources/list" => options.ExposeResources ? ListResources(options) : MethodDisabled("resources"),
                "resources/templates/list" => options.ExposeResources ? ListResourceTemplates(options) : MethodDisabled("resources"),
                "resources/read" => options.ExposeResources ? await ReadResourceAsync(parameters, options, cancellationToken).ConfigureAwait(false) : MethodDisabled("resources"),
                "prompts/list" => options.ExposePrompts ? ListPrompts() : MethodDisabled("prompts"),
                "prompts/get" => options.ExposePrompts ? GetPrompt(parameters) : MethodDisabled("prompts"),
                _ => Error(-32601, "Method not found")
            };
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "LocalGPT MCP dispatch failed for method {Method}; request data was omitted from logs.", method);
            return Error(-32603, "LocalGPT MCP dispatch failed. Review LocalGPT logs.");
        }
    }

    /// <summary>
    /// Performs discover for <see cref="LocalGptMcpEndpoint"/>, keeping the operation consistent with the state and invariants of the surrounding local GPT mcp endpoint workflow.
    /// </summary>
    /// <param name="options">Options containing the caller-supplied values that control this operation.</param>
    /// <returns>The mcp dispatch result produced by the operation.</returns>
    private McpDispatchResult Discover(McpGatewayOptions options)
    {
        try
        {
            return Success(new JsonObject
            {
                ["supportedVersions"] = BuildSupportedVersions(options, includeLegacy: false),
                ["capabilities"] = BuildCapabilities(options),
                ["instructions"] = BuildServerInstructions(true)
            });
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Building the LocalGPT modern MCP discovery response failed.");
            return Error(-32603, "LocalGPT could not build MCP discovery metadata.");
        }
    }

    /// <summary>
    /// Performs initialize for <see cref="LocalGptMcpEndpoint"/>, keeping the operation consistent with the state and invariants of the surrounding local GPT mcp endpoint workflow.
    /// </summary>
    /// <param name="parameters">Parameters value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <param name="options">Options containing the caller-supplied values that control this operation.</param>
    /// <returns>The mcp dispatch result produced by the operation.</returns>
    private McpDispatchResult Initialize(JsonElement parameters, McpGatewayOptions options)
    {
        try
        {
            var requested = parameters.ValueKind == JsonValueKind.Object && parameters.TryGetProperty("protocolVersion", out var requestedVersion)
                ? requestedVersion.GetString()
                : null;
            if (string.IsNullOrWhiteSpace(requested))
                return Error(-32602, "initialize requires protocolVersion.");
            var protocolVersion = NormalizeLegacyProtocolVersion(options.LegacyProtocolVersion);

            return Success(new JsonObject
            {
                ["protocolVersion"] = protocolVersion,
                ["capabilities"] = BuildCapabilities(options),
                ["serverInfo"] = BuildServerInfo(),
                ["instructions"] = BuildServerInstructions(false)
            });
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Building the LocalGPT legacy MCP initialize response failed.");
            return Error(-32603, "LocalGPT could not initialize the legacy MCP compatibility boundary.");
        }
    }

    /// <summary>
    /// Builds capabilities for <see cref="LocalGptMcpEndpoint"/>, keeping the operation consistent with the state and invariants of the surrounding local GPT mcp endpoint workflow.
    /// </summary>
    /// <param name="options">Options containing the caller-supplied values that control this operation.</param>
    /// <returns>The JSON object produced by the operation.</returns>
    private JsonObject BuildCapabilities(McpGatewayOptions options)
    {
        try
        {
            var capabilities = new JsonObject();
            if (options.ExposeTools)
                capabilities["tools"] = new JsonObject { ["listChanged"] = false };
            if (!options.SpecialistOnly && options.ExposeResources)
                capabilities["resources"] = new JsonObject { ["subscribe"] = false, ["listChanged"] = false };
            if (!options.SpecialistOnly && options.ExposePrompts)
                capabilities["prompts"] = new JsonObject { ["listChanged"] = false };
            return capabilities;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LocalGptMcpEndpoint.BuildCapabilities failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Builds server info for <see cref="LocalGptMcpEndpoint"/>, keeping the operation consistent with the state and invariants of the surrounding local GPT mcp endpoint workflow.
    /// </summary>
    /// <returns>The JSON object produced by the operation.</returns>
    private JsonObject BuildServerInfo()
    {
        try
        {
            return new()
    {
        ["name"] = "LocalGPT",
        ["version"] = typeof(Program).Assembly.GetName().Version?.ToString(3) ?? "0.0.0"
    };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LocalGptMcpEndpoint.BuildServerInfo failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Builds server instructions for <see cref="LocalGptMcpEndpoint"/>, keeping the operation consistent with the state and invariants of the surrounding local GPT mcp endpoint workflow.
    /// </summary>
    /// <param name="modern">Value indicating whether modern should apply to this operation.</param>
    /// <returns>The string produced by the operation.</returns>
    private string BuildServerInstructions(bool modern)
    {
        try
        {
            var approval = modern
                ? "Consequential tools remain governed by LocalGPT Human Collaboration. A modern client that advertises elicitation may receive resultType=input_required; client input never authorizes the operation by itself."
                : "Consequential tools remain governed by LocalGPT Human Collaboration. If a tool returns _meta.localgptOperationId, approve the pending operation in LocalGPT and retry tools/call with the same operation id.";
            return $"LocalGPT exposes only the projects, knowledge, regex, toolchains, artifacts, prompts and DX functions enabled in Install → MCP gateway. {approval}";
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LocalGptMcpEndpoint.BuildServerInstructions failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Lists tools for <see cref="LocalGptMcpEndpoint"/>, keeping the operation consistent with the state and invariants of the surrounding local GPT mcp endpoint workflow.
    /// </summary>
    /// <param name="parameters">Parameters value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <param name="options">Options containing the caller-supplied values that control this operation.</param>
    /// <returns>The mcp dispatch result produced by the operation.</returns>
    private McpDispatchResult ListTools(JsonElement parameters, McpGatewayOptions options)
    {
        try
        {
            var all = accessor.FilterFunctions(functions.GetFunctions());
            if (options.SpecialistOnly && all.Any(tool => tool.Name != Services.McpSpecialistFunction.ToolName))
                return Error(-32601, "Gateway settings changed. Inspect the tools again.");
            var offset = ParseCursor(parameters);
            if (offset < 0 || offset > all.Count)
                return Error(-32602, "tools/list cursor is invalid.");

            var pageSize = Math.Clamp(options.MaxListItems, Parameters.MinimumListItems, Parameters.MaximumListItems);
            var page = all.Skip(offset).Take(pageSize).ToArray();
            var tools = new JsonArray();
            foreach (var function in page)
            {
                JsonNode inputSchema;
                try
                {
                    inputSchema = JsonNode.Parse(function.ParameterSchemaJson) ?? new JsonObject { ["type"] = "object" };
                }
                catch (JsonException)
                {
                    inputSchema = new JsonObject { ["type"] = "object" };
                }

                tools.Add(new JsonObject
                {
                    ["name"] = function.Name,
                    ["title"] = function.Name,
                    ["description"] = BuildToolDescription(function),
                    ["inputSchema"] = inputSchema,
                    ["annotations"] = new JsonObject
                    {
                        ["readOnlyHint"] = function.IsReadOnly,
                        ["destructiveHint"] = !function.IsReadOnly,
                        ["idempotentHint"] = function.IsReadOnly,
                        ["openWorldHint"] = !function.IsReadOnly
                    }
                });
            }

            var result = new JsonObject { ["tools"] = tools };
            if (offset + page.Length < all.Count)
                result["nextCursor"] = (offset + page.Length).ToString(System.Globalization.CultureInfo.InvariantCulture);
            return Success(result);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Listing LocalGPT MCP tools failed.");
            return Error(-32603, "LocalGPT could not list MCP tools.");
        }
    }

    /// <summary>
    /// Performs call tool for <see cref="LocalGptMcpEndpoint"/>, keeping the operation consistent with the state and invariants of the surrounding local GPT mcp endpoint workflow.
    /// </summary>
    /// <param name="parameters">Parameters value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <param name="protocol">Protocol value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <param name="options">Options containing the caller-supplied values that control this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The mcp dispatch result produced by the operation.</returns>
    private async Task<McpDispatchResult> CallToolAsync(
        JsonElement parameters,
        McpProtocolContext protocol,
        McpGatewayOptions options,
        CancellationToken cancellationToken)
    {
        try
        {
            if (parameters.ValueKind != JsonValueKind.Object || !parameters.TryGetProperty("name", out var nameElement) || string.IsNullOrWhiteSpace(nameElement.GetString()))
                return Error(-32602, "tools/call requires a tool name.");

            var name = nameElement.GetString()!;
            if (options.SpecialistOnly != name.Equals(Services.McpSpecialistFunction.ToolName, StringComparison.OrdinalIgnoreCase))
                return Error(-32602, "The requested tool is not exposed by this gateway.");
            var descriptor = accessor.FilterFunctions(functions.GetFunctions()).FirstOrDefault(item => item.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (descriptor is null)
                return Error(-32602, "The requested tool is not exposed by the LocalGPT MCP gateway policy.");

            JsonElement arguments;
            if (parameters.TryGetProperty("arguments", out var suppliedArguments) && suppliedArguments.ValueKind == JsonValueKind.Object)
                arguments = suppliedArguments.Clone();
            else
            {
                using var empty = JsonDocument.Parse("{}");
                arguments = empty.RootElement.Clone();
            }

            if (!accessor.IsFunctionInvocationAllowed(descriptor, arguments, out var policyDenial))
                return Error(-32602, policyDenial);

            Guid? protectedOperationId = null;
            if (protocol.IsModern && parameters.TryGetProperty("requestState", out var requestStateElement) && requestStateElement.ValueKind == JsonValueKind.String)
            {
                var stateResult = TryReadApprovalRequestState(requestStateElement.GetString(), descriptor.Name, out var approvalState);
                if (!stateResult)
                    return Error(-32602, "The MCP approval requestState is invalid, expired, or belongs to another LocalGPT tool.");
                protectedOperationId = approvalState!.OperationId;
            }

            var operationIdText = GetMetaString(parameters, "localgptOperationId", "localgpt.operationId", "localgpt/operationId");
            if (!TryParseOptionalGuid(operationIdText, out var operationId))
                return Error(-32602, "The MCP _meta LocalGPT operation id is not a valid GUID.");
            if (protectedOperationId is Guid protectedId && operationId is Guid suppliedOperationId && protectedId != suppliedOperationId)
                return Error(-32602, "The MCP requestState and _meta LocalGPT operation ids do not match.");
            operationId ??= protectedOperationId;

            var conversationIdText = GetMetaString(parameters, "localgptConversationId", "localgpt.conversationId", "localgpt/conversationId");
            if (!TryParseOptionalGuid(conversationIdText, out var conversationId))
                return Error(-32602, "The MCP _meta LocalGPT conversation id is not a valid GUID.");
            var projectIdText = GetArgumentString(arguments, "projectId", "project_id", "localGptProjectId");
            if (!TryParseOptionalGuid(projectIdText, out var projectId))
                return Error(-32602, "The LocalGPT projectId tool argument is not a valid GUID.");
            var projectVersionIdText = GetArgumentString(arguments, "projectVersionId", "project_version_id");
            if (!TryParseOptionalGuid(projectVersionIdText, out var projectVersionId))
                return Error(-32602, "The LocalGPT projectVersionId tool argument is not a valid GUID.");

            var invocation = new DxAiFunctionInvocationRequest
            {
                Parameters = arguments,
                UserConfirmed = false,
                AutomaticInvocation = options.AllowAutomaticFunctionInvocation && descriptor.SupportsAutomaticInvocation,
                RequestedBy = "MCP client",
                AuthenticatedSpecialist = options.SpecialistOnly && descriptor.Name == Services.McpSpecialistFunction.ToolName,
                ApplicationVersion = typeof(Program).Assembly.GetName().Version?.ToString(3) ?? string.Empty,
                OperationId = operationId,
                ConversationId = conversationId,
                ProjectId = projectId,
                ProjectVersionId = projectVersionId
            };
            var result = await functions.InvokeAsync(descriptor.Name, invocation, cancellationToken).ConfigureAwait(false);

            if (protocol.IsModern && options.EnableApprovalMultiRoundTrip &&
                result.Status.Equals("HumanApprovalPending", StringComparison.OrdinalIgnoreCase) &&
                SupportsElicitation(protocol))
                return Success(CreateApprovalInputRequired(descriptor.Name, result.OperationId));

            var text = accessor.SerializeInvocationResult(result, descriptor);
            JsonNode? structured = null;
            try
            {
                structured = JsonNode.Parse(text);
            }
            catch (JsonException exception)
            {
                logger.LogDebug(exception, "LocalGPT MCP invocation result for {ToolName} was not structured JSON.", descriptor.Name);
            }

            var approvalPending = result.Status.Equals("HumanApprovalPending", StringComparison.OrdinalIgnoreCase);
            return Success(new JsonObject
            {
                ["content"] = CreateTextContent(text),
                ["structuredContent"] = structured,
                ["isError"] = !result.Succeeded && !approvalPending,
                ["_meta"] = new JsonObject
                {
                    ["localgptOperationId"] = result.OperationId.ToString("D"),
                    ["localgptStatus"] = result.Status,
                    ["localgptApprovalRetry"] = approvalPending,
                    ["localgptApprovalInstruction"] = approvalPending
                        ? "Approve this pending operation in LocalGPT Human Collaboration and retry tools/call with this same localgptOperationId. MCP client input does not grant approval."
                        : "No approval retry is pending for this result."
                }
            });
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Invoking a LocalGPT MCP tool failed; tool arguments were omitted from logs.");
            return Error(-32603, "LocalGPT MCP tool invocation failed. Review LocalGPT logs.");
        }
    }

    /// <summary>
    /// Creates approval input required for <see cref="LocalGptMcpEndpoint"/>, keeping the operation consistent with the state and invariants of the surrounding local GPT mcp endpoint workflow.
    /// </summary>
    /// <param name="functionName">Function name value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <param name="operationId">Identifier of the operation to use for this operation.</param>
    /// <returns>The JSON object produced by the operation.</returns>
    private JsonObject CreateApprovalInputRequired(string functionName, Guid operationId)
    {
        try
        {
            var state = new ApprovalRetryState
            {
                FunctionName = functionName,
                OperationId = operationId,
                IssuedAtUtc = DateTimeOffset.UtcNow
            };
            var requestState = ApprovalStateProtector.Protect(JsonSerializer.Serialize(state, JsonOptions));
            return new JsonObject
            {
                ["resultType"] = "input_required",
                ["inputRequests"] = new JsonObject
                {
                    ["localgptApproval"] = new JsonObject
                    {
                        ["method"] = "elicitation/create",
                        ["params"] = new JsonObject
                        {
                            ["mode"] = "form",
                            ["message"] = $"LocalGPT queued {functionName} as operation {operationId:D}. Approve or decline that exact operation in LocalGPT Human Collaboration, then confirm here so the client can retry. This form does not authorize the operation by itself.",
                            ["requestedSchema"] = new JsonObject
                            {
                                ["type"] = "object",
                                ["properties"] = new JsonObject
                                {
                                    ["decisionRecordedInLocalGpt"] = new JsonObject
                                    {
                                        ["type"] = "boolean",
                                        ["title"] = "I recorded my decision in LocalGPT"
                                    }
                                },
                                ["required"] = RequiredArray("decisionRecordedInLocalGpt")
                            }
                        }
                    }
                },
                ["requestState"] = requestState,
                ["_meta"] = new JsonObject
                {
                    ["localgptOperationId"] = operationId.ToString("D"),
                    ["localgptApprovalAuthority"] = "LocalGPT Human Collaboration"
                }
            };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LocalGptMcpEndpoint.CreateApprovalInputRequired failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Attempts to read approval request state for <see cref="LocalGptMcpEndpoint"/>, keeping the operation consistent with the state and invariants of the surrounding local GPT mcp endpoint workflow.
    /// </summary>
    /// <param name="protectedState">Protected state value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <param name="functionName">Function name value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <param name="state">State value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    private bool TryReadApprovalRequestState(string? protectedState, string functionName, out ApprovalRetryState? state)
    {
        state = null;
        if (string.IsNullOrWhiteSpace(protectedState))
            return false;

        try
        {
            var json = ApprovalStateProtector.Unprotect(protectedState);
            state = JsonSerializer.Deserialize<ApprovalRetryState>(json, JsonOptions);
            return state is not null && state.OperationId != Guid.Empty &&
                   state.FunctionName.Equals(functionName, StringComparison.OrdinalIgnoreCase);
        }
        catch (CryptographicException exception)
        {
            logger.LogWarning(exception, "LocalGPT MCP rejected an invalid approval requestState; protected contents were omitted from logs.");
            return false;
        }
        catch (JsonException exception)
        {
            logger.LogWarning(exception, "LocalGPT MCP rejected malformed protected approval state.");
            return false;
        }
    }

    /// <summary>
    /// Performs supports elicitation for <see cref="LocalGptMcpEndpoint"/>, keeping the operation consistent with the state and invariants of the surrounding local GPT mcp endpoint workflow.
    /// </summary>
    /// <param name="protocol">Protocol value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    private bool SupportsElicitation(McpProtocolContext protocol)
    {
        if (!protocol.IsModern || string.IsNullOrWhiteSpace(protocol.ClientCapabilitiesJson))
            return false;
        try
        {
            using var document = JsonDocument.Parse(protocol.ClientCapabilitiesJson);
            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (!property.Name.Equals("elicitation", StringComparison.OrdinalIgnoreCase) &&
                    !property.Name.Equals("io.modelcontextprotocol/elicitation", StringComparison.OrdinalIgnoreCase))
                    continue;
                return property.Value.ValueKind != JsonValueKind.False && property.Value.ValueKind != JsonValueKind.Null;
            }
            return false;
        }
        catch (JsonException exception)
        {
            logger.LogDebug(exception, "LocalGPT MCP client capability metadata could not be inspected for elicitation support.");
            return false;
        }
    }

    /// <summary>
    /// Lists resources for <see cref="LocalGptMcpEndpoint"/>, keeping the operation consistent with the state and invariants of the surrounding local GPT mcp endpoint workflow.
    /// </summary>
    /// <param name="options">Options containing the caller-supplied values that control this operation.</param>
    /// <returns>The mcp dispatch result produced by the operation.</returns>
    private McpDispatchResult ListResources(McpGatewayOptions options)
    {
        try
        {
            var resources = new JsonArray
            {
                Resource("localgpt://gateway/status", "LocalGPT MCP gateway policy", "Effective non-secret gateway exposure policy.")
            };
            if (options.ExposeProjects) resources.Add(Resource("localgpt://projects", "LocalGPT projects", "Database-backed project metadata allowed by the MCP project allow-list."));
            if (options.ExposeKnowledge) resources.Add(Resource("localgpt://knowledge", "LocalGPT knowledge", "Council knowledge metadata/content according to gateway policy."));
            if (options.ExposeRegex) resources.Add(Resource("localgpt://regex", "LocalGPT regex knowledge", "Reusable regex records used by LocalGPT project and knowledge recognition."));
            if (options.ExposeToolchains) resources.Add(Resource("localgpt://toolchains", "LocalGPT toolchains", "Configured compiler/runtime/toolchain inventory with path/environment redaction policy."));
            return Success(new JsonObject { ["resources"] = resources });
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Listing LocalGPT MCP resources failed.");
            return Error(-32603, "LocalGPT could not list MCP resources.");
        }
    }

    /// <summary>
    /// Lists resource templates for <see cref="LocalGptMcpEndpoint"/>, keeping the operation consistent with the state and invariants of the surrounding local GPT mcp endpoint workflow.
    /// </summary>
    /// <param name="options">Options containing the caller-supplied values that control this operation.</param>
    /// <returns>The mcp dispatch result produced by the operation.</returns>
    private McpDispatchResult ListResourceTemplates(McpGatewayOptions options)
    {
        try
        {
            var templates = new JsonArray();
            if (options.ExposeProjects)
            {
                templates.Add(ResourceTemplate("localgpt://projects/{projectId}", "LocalGPT project", "One database-backed project and structural counts."));
                templates.Add(ResourceTemplate("localgpt://projects/{projectId}/revisions", "Project revisions", "Persisted project revisions and structure metadata."));
                if (options.ExposeArtifacts)
                    templates.Add(ResourceTemplate("localgpt://projects/{projectId}/artifacts", "Project artifacts", "Project artifact metadata/content according to exposure policy."));
            }
            if (options.ExposeKnowledge)
                templates.Add(ResourceTemplate("localgpt://knowledge/{knowledgeId}", "Knowledge entry", "One Council knowledge record."));
            return Success(new JsonObject { ["resourceTemplates"] = templates });
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Listing LocalGPT MCP resource templates failed.");
            return Error(-32603, "LocalGPT could not list MCP resource templates.");
        }
    }

    /// <summary>
    /// Reads resource for <see cref="LocalGptMcpEndpoint"/>, keeping the operation consistent with the state and invariants of the surrounding local GPT mcp endpoint workflow.
    /// </summary>
    /// <param name="parameters">Parameters value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <param name="options">Options containing the caller-supplied values that control this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The mcp dispatch result produced by the operation.</returns>
    private async Task<McpDispatchResult> ReadResourceAsync(JsonElement parameters, McpGatewayOptions options, CancellationToken cancellationToken)
    {
        try
        {
            if (parameters.ValueKind != JsonValueKind.Object || !parameters.TryGetProperty("uri", out var uriElement) || string.IsNullOrWhiteSpace(uriElement.GetString()))
                return Error(-32602, "resources/read requires a URI.");
            var raw = uriElement.GetString()!;
            if (!Uri.TryCreate(raw, UriKind.Absolute, out var uri) || !uri.Scheme.Equals("localgpt", StringComparison.OrdinalIgnoreCase))
                return Error(-32602, "Only localgpt:// resources are supported.");

            string content;
            if (uri.Host.Equals("gateway", StringComparison.OrdinalIgnoreCase) && uri.AbsolutePath.Equals("/status", StringComparison.OrdinalIgnoreCase))
                content = accessor.GetGatewayStatus();
            else if (uri.Host.Equals("projects", StringComparison.OrdinalIgnoreCase))
                content = await ReadProjectResourceAsync(uri, cancellationToken).ConfigureAwait(false);
            else if (uri.Host.Equals("knowledge", StringComparison.OrdinalIgnoreCase))
                content = await ReadKnowledgeResourceAsync(uri, cancellationToken).ConfigureAwait(false);
            else if (uri.Host.Equals("regex", StringComparison.OrdinalIgnoreCase))
                content = await accessor.ListRegexAsync(GetQueryValue(uri, "q"), cancellationToken).ConfigureAwait(false);
            else if (uri.Host.Equals("toolchains", StringComparison.OrdinalIgnoreCase))
                content = await accessor.ListToolchainsAsync(GetQueryValue(uri, "language"), cancellationToken).ConfigureAwait(false);
            else
                return Error(-32602, "The requested LocalGPT resource is not exposed.");

            return Success(new JsonObject
            {
                ["contents"] = new JsonArray(new JsonObject
                {
                    ["uri"] = raw,
                    ["mimeType"] = "application/json",
                    ["text"] = content
                })
            });
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Reading a LocalGPT MCP resource failed; resource URI was omitted from logs.");
            return Error(-32603, "LocalGPT could not read the requested MCP resource.");
        }
    }

    /// <summary>
    /// Reads project resource for <see cref="LocalGptMcpEndpoint"/>, keeping the operation consistent with the state and invariants of the surrounding local GPT mcp endpoint workflow.
    /// </summary>
    /// <param name="uri">Uri value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The string produced by the operation.</returns>
    private async Task<string> ReadProjectResourceAsync(Uri uri, CancellationToken cancellationToken)
    {
        try
        {
            var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (segments.Length == 0)
                return await accessor.ListProjectsAsync(GetQueryValue(uri, "q"), cancellationToken).ConfigureAwait(false);
            if (!Guid.TryParse(segments[0], out var projectId))
                return "{\"error\":\"invalid_project_id\"}";
            if (segments.Length == 1)
                return await accessor.GetProjectAsync(projectId, cancellationToken).ConfigureAwait(false);
            if (segments[1].Equals("revisions", StringComparison.OrdinalIgnoreCase))
                return await accessor.ListProjectRevisionsAsync(projectId, cancellationToken).ConfigureAwait(false);
            if (segments[1].Equals("artifacts", StringComparison.OrdinalIgnoreCase))
                return await accessor.ListProjectArtifactsAsync(projectId, cancellationToken).ConfigureAwait(false);
            return "{\"error\":\"project_resource_not_found\"}";
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Reading a LocalGPT MCP project resource failed; URI data was omitted from logs.");
            return "{\"error\":\"project_resource_failed\"}";
        }
    }

    /// <summary>
    /// Reads knowledge resource for <see cref="LocalGptMcpEndpoint"/>, keeping the operation consistent with the state and invariants of the surrounding local GPT mcp endpoint workflow.
    /// </summary>
    /// <param name="uri">Uri value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The string produced by the operation.</returns>
    private async Task<string> ReadKnowledgeResourceAsync(Uri uri, CancellationToken cancellationToken)
    {
        try
        {
            var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (segments.Length == 0)
                return await accessor.SearchKnowledgeAsync(GetQueryValue(uri, "q"), cancellationToken).ConfigureAwait(false);
            return Guid.TryParse(segments[0], out var knowledgeId)
                ? await accessor.GetKnowledgeAsync(knowledgeId, cancellationToken).ConfigureAwait(false)
                : "{\"error\":\"invalid_knowledge_id\"}";
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Reading a LocalGPT MCP knowledge resource failed; URI data was omitted from logs.");
            return "{\"error\":\"knowledge_resource_failed\"}";
        }
    }

    /// <summary>
    /// Lists prompts for <see cref="LocalGptMcpEndpoint"/>, keeping the operation consistent with the state and invariants of the surrounding local GPT mcp endpoint workflow.
    /// </summary>
    /// <returns>The mcp dispatch result produced by the operation.</returns>
    private McpDispatchResult ListPrompts()
    {
        try
        {
            var prompts = new JsonArray
            {
                PromptDescriptor("project-review", "Review a LocalGPT project using its persisted structure, revisions, knowledge and toolchains.", [("projectId", true), ("focus", false)]),
                PromptDescriptor("project-implement", "Implement a requested change through LocalGPT project/workspace tools and return artifact/download plus fallback local path when policy permits.", [("projectId", true), ("request", true)]),
                PromptDescriptor("knowledge-research", "Research an engineering question against LocalGPT Council knowledge and project data.", [("question", true)]),
                PromptDescriptor("speech-setup", "Prepare LocalGPT speech-to-text prerequisites and choose an installed SpeechRecognition provider without bypassing install or approval policy.", [])
            };
            return Success(new JsonObject { ["prompts"] = prompts });
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Listing LocalGPT MCP prompts failed.");
            return Error(-32603, "LocalGPT could not list MCP prompts.");
        }
    }

    /// <summary>
    /// Retrieves prompt for <see cref="LocalGptMcpEndpoint"/>, keeping the operation consistent with the state and invariants of the surrounding local GPT mcp endpoint workflow.
    /// </summary>
    /// <param name="parameters">Parameters value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <returns>The mcp dispatch result produced by the operation.</returns>
    private McpDispatchResult GetPrompt(JsonElement parameters)
    {
        try
        {
            if (parameters.ValueKind != JsonValueKind.Object || !parameters.TryGetProperty("name", out var nameElement) || string.IsNullOrWhiteSpace(nameElement.GetString()))
                return Error(-32602, "prompts/get requires a prompt name.");
            var name = nameElement.GetString()!;
            var args = parameters.TryGetProperty("arguments", out var supplied) && supplied.ValueKind == JsonValueKind.Object ? supplied : default;
            string text = name switch
            {
                "project-review" => $"Review LocalGPT project {Argument(args, "projectId", "<projectId>")}. Read the project, revision, knowledge and toolchain resources first. Focus: {Argument(args, "focus", "correctness, regressions and maintainability")}. Do not mutate files unless the user explicitly asks for changes.",
                "project-implement" => $"Implement this request for LocalGPT project {Argument(args, "projectId", "<projectId>")}: {Argument(args, "request", "<request>")}. Use the project's database identity, workspace/toolchain and structure knowledge. Keep human approvals authoritative. Produce real workspace/project files and, when LocalGPT exposes them, return a directly usable download URL plus the local system path as fallback.",
                "knowledge-research" => $"Research this question using LocalGPT MCP knowledge/project resources before answering: {Argument(args, "question", "<question>")}. Distinguish persisted evidence from inference.",
                "speech-setup" => "Inspect LocalGPT Local AI status and the installed-model inventory for SpeechRecognition. Prefer an already usable managed Python/OpenAI Whisper model, but accept compatible Hugging Face/Transformers ASR or future SpeechRecognition adapters. Only guide Python environment, PyTorch, Whisper or FFmpeg setup when the selected provider actually needs them. Never claim speech-to-text is ready until the installed-model inventory exposes SpeechRecognition.",
                _ => string.Empty
            };
            if (string.IsNullOrWhiteSpace(text))
                return Error(-32602, "Unknown LocalGPT prompt.");
            return Success(new JsonObject
            {
                ["description"] = name,
                ["messages"] = new JsonArray(new JsonObject
                {
                    ["role"] = "user",
                    ["content"] = new JsonObject { ["type"] = "text", ["text"] = text }
                })
            });
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Reading a LocalGPT MCP prompt failed; prompt arguments were omitted from logs.");
            return Error(-32603, "LocalGPT could not render the requested MCP prompt.");
        }
    }

    /// <summary>
    /// Handles notification for <see cref="LocalGptMcpEndpoint"/>, keeping the operation consistent with the state and invariants of the surrounding local GPT mcp endpoint workflow.
    /// </summary>
    /// <param name="method">Method value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <param name="parameters">Parameters value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <param name="protocol">Protocol value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private Task HandleNotificationAsync(string method, JsonElement parameters, McpProtocolContext protocol, CancellationToken cancellationToken)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!method.Equals("notifications/initialized", StringComparison.Ordinal) &&
                !method.Equals("notifications/cancelled", StringComparison.Ordinal) &&
                !method.StartsWith("notifications/", StringComparison.Ordinal))
                logger.LogDebug("LocalGPT MCP ignored JSON-RPC notification {Method} for protocol {ProtocolVersion}.", method, protocol.ProtocolVersion);
            return Task.CompletedTask;
        }
        catch
        {
            logger.LogError("LocalGptMcpEndpoint.HandleNotificationAsync failed.");

            throw;
        }
    }

    /// <summary>
    /// Attempts to authorize for <see cref="LocalGptMcpEndpoint"/>, keeping the operation consistent with the state and invariants of the surrounding local GPT mcp endpoint workflow.
    /// </summary>
    /// <param name="context">Context value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <param name="options">Options containing the caller-supplied values that control this operation.</param>
    /// <param name="denialStatus">Denial status value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    private bool TryAuthorize(HttpContext context, McpGatewayOptions options, out int denialStatus)
    {
        try
        {
            denialStatus = StatusCodes.Status403Forbidden;
            if (!Program.McpEnabled || !IsAllowedEndpoint(context))
            {
                denialStatus = StatusCodes.Status404NotFound;
                return false;
            }

            if (options.SpecialistOnly && (!context.Request.IsHttps || !options.Enabled || !options.AllowAutomaticFunctionInvocation))
                return false;
            var remote = context.Connection.RemoteIpAddress;
            if (!options.AllowRemoteClients && remote is not null && !IPAddress.IsLoopback(remote))
                return false;

            var host = context.Request.Host.Host;
            var allowedHostPolicy = string.IsNullOrWhiteSpace(options.AllowedHosts) ? Parameters.DefaultAllowedHosts : options.AllowedHosts;
            var allowedHosts = Split(allowedHostPolicy);
            if (allowedHosts.Count > 0 && !allowedHosts.Contains("*") && !allowedHosts.Contains(host, StringComparer.OrdinalIgnoreCase))
                return false;

            if (context.Request.Headers.TryGetValue("Origin", out var originValues) && !string.IsNullOrWhiteSpace(originValues.ToString()))
            {
                var allowedOrigins = Split(options.AllowedOrigins);
                if (allowedOrigins.Count == 0 || !allowedOrigins.Contains("*") && !allowedOrigins.Contains(originValues.ToString(), StringComparer.OrdinalIgnoreCase))
                    return false;
            }

            var requireApiKey = options.SpecialistOnly || options.RequireApiKey || options.AllowRemoteClients;
            if (!requireApiKey)
                return true;
            var configuredKey = Environment.GetEnvironmentVariable("LOCALGPT_MCP_API_KEY");
            if (string.IsNullOrWhiteSpace(configuredKey))
                configuredKey = options.ApiKey;
            if (string.IsNullOrWhiteSpace(configuredKey))
                return false;

            var supplied = string.Empty;
            if (!string.IsNullOrWhiteSpace(options.ApiKeyHeader) && context.Request.Headers.TryGetValue(options.ApiKeyHeader, out var header))
                supplied = header.ToString();
            if (string.IsNullOrWhiteSpace(supplied) && options.AcceptBearerToken && context.Request.Headers.TryGetValue("Authorization", out var authorization))
            {
                const string prefix = "Bearer ";
                var value = authorization.ToString();
                if (value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    supplied = value[prefix.Length..].Trim();
            }
            if (string.IsNullOrWhiteSpace(supplied))
            {
                denialStatus = StatusCodes.Status401Unauthorized;
                return false;
            }
            var left = Encoding.UTF8.GetBytes(configuredKey);
            var right = Encoding.UTF8.GetBytes(supplied);
            if (left.Length != right.Length || !CryptographicOperations.FixedTimeEquals(left, right))
            {
                denialStatus = StatusCodes.Status401Unauthorized;
                return false;
            }
            return true;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "LocalGPT MCP admission policy evaluation failed; credentials and request values were omitted from logs.");
            denialStatus = StatusCodes.Status403Forbidden;
            return false;
        }
    }

    /// <summary>
    /// Determines whether allowed endpoint for <see cref="LocalGptMcpEndpoint"/>, keeping the operation consistent with the state and invariants of the surrounding local GPT mcp endpoint workflow.
    /// </summary>
    /// <param name="context">Context value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    private bool IsAllowedEndpoint(HttpContext context)
    {
        try
        {
            var isDedicated = Program.McpDedicatedListenerEnabled && Program.McpPort > 0 && context.Connection.LocalPort == Program.McpPort;
            var isPrimary = Program.McpExposeOnPrimaryEndpoint && context.Connection.LocalPort == Program.Port;
            return isDedicated || isPrimary;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "LocalGPT MCP endpoint ownership validation failed.");
            return false;
        }
    }

    /// <summary>
    /// Performs resource for <see cref="LocalGptMcpEndpoint"/>, keeping the operation consistent with the state and invariants of the surrounding local GPT mcp endpoint workflow.
    /// </summary>
    /// <param name="uri">Uri value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <param name="name">Name value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <param name="description">Description value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <returns>The JSON object produced by the operation.</returns>
    private JsonObject Resource(string uri, string name, string description)
    {
        try
        {
            return new()
    {
        ["uri"] = uri,
        ["name"] = name,
        ["description"] = description,
        ["mimeType"] = "application/json"
    };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LocalGptMcpEndpoint.Resource failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Performs resource template for <see cref="LocalGptMcpEndpoint"/>, keeping the operation consistent with the state and invariants of the surrounding local GPT mcp endpoint workflow.
    /// </summary>
    /// <param name="uriTemplate">Uri template value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <param name="name">Name value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <param name="description">Description value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <returns>The JSON object produced by the operation.</returns>
    private JsonObject ResourceTemplate(string uriTemplate, string name, string description)
    {
        try
        {
            return new()
    {
        ["uriTemplate"] = uriTemplate,
        ["name"] = name,
        ["description"] = description,
        ["mimeType"] = "application/json"
    };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LocalGptMcpEndpoint.ResourceTemplate failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Performs prompt descriptor for <see cref="LocalGptMcpEndpoint"/>, keeping the operation consistent with the state and invariants of the surrounding local GPT mcp endpoint workflow.
    /// </summary>
    /// <param name="name">Name value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <param name="description">Description value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <param name="arguments">Required) dependency used by the local GPT mcp endpoint workflow to provide the corresponding application capability.</param>
    /// <returns>The JSON object produced by the operation.</returns>
    private JsonObject PromptDescriptor(string name, string description, IEnumerable<(string Name, bool Required)> arguments)
    {
        try
        {
            var values = new JsonArray();
            foreach (var argument in arguments)
                values.Add(new JsonObject { ["name"] = argument.Name, ["required"] = argument.Required });
            return new JsonObject { ["name"] = name, ["description"] = description, ["arguments"] = values };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LocalGptMcpEndpoint.PromptDescriptor failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Builds tool description for <see cref="LocalGptMcpEndpoint"/>, keeping the operation consistent with the state and invariants of the surrounding local GPT mcp endpoint workflow.
    /// </summary>
    /// <param name="function">Function value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string BuildToolDescription(DxaichatFunctionInfo function)
    {
        try
        {
            var confirmation = function.RequiresHumanConfirmation || !function.IsReadOnly ? " LocalGPT human approval policy may gate execution." : string.Empty;
            return $"{function.Purpose}{confirmation} Safety: {function.SafetyNotes}".Trim();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LocalGptMcpEndpoint.BuildToolDescription failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Performs argument for <see cref="LocalGptMcpEndpoint"/>, keeping the operation consistent with the state and invariants of the surrounding local GPT mcp endpoint workflow.
    /// </summary>
    /// <param name="arguments">Arguments value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <param name="name">Name value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <param name="fallback">Fallback value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string Argument(JsonElement arguments, string name, string fallback)
    {
        try
        {
            return arguments.ValueKind == JsonValueKind.Object && arguments.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString()!
            : fallback;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LocalGptMcpEndpoint.Argument failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Retrieves meta string for <see cref="LocalGptMcpEndpoint"/>, keeping the operation consistent with the state and invariants of the surrounding local GPT mcp endpoint workflow.
    /// </summary>
    /// <param name="parameters">Parameters value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <param name="names">Names value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string? GetMetaString(JsonElement parameters, params string[] names)
    {
        try
        {
            if (parameters.ValueKind != JsonValueKind.Object || !parameters.TryGetProperty("_meta", out var metadata) || metadata.ValueKind != JsonValueKind.Object)
                return null;
            return GetArgumentString(metadata, names);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LocalGptMcpEndpoint.GetMetaString failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Retrieves modern meta string for <see cref="LocalGptMcpEndpoint"/>, keeping the operation consistent with the state and invariants of the surrounding local GPT mcp endpoint workflow.
    /// </summary>
    /// <param name="parameters">Parameters value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <param name="name">Name value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string? GetModernMetaString(JsonElement parameters, string name)
    {
        try
        {
            if (parameters.ValueKind != JsonValueKind.Object || !parameters.TryGetProperty("_meta", out var metadata) || metadata.ValueKind != JsonValueKind.Object)
                return null;
            return metadata.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LocalGptMcpEndpoint.GetModernMetaString failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Retrieves argument string for <see cref="LocalGptMcpEndpoint"/>, keeping the operation consistent with the state and invariants of the surrounding local GPT mcp endpoint workflow.
    /// </summary>
    /// <param name="arguments">Arguments value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <param name="names">Names value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string? GetArgumentString(JsonElement arguments, params string[] names)
    {
        try
        {
            if (arguments.ValueKind != JsonValueKind.Object)
                return null;
            foreach (var property in arguments.EnumerateObject())
            {
                if (!names.Any(name => property.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
                    continue;
                return property.Value.ValueKind == JsonValueKind.String ? property.Value.GetString() : property.Value.GetRawText().Trim('"');
            }
            return null;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LocalGptMcpEndpoint.GetArgumentString failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Attempts to parse optional GUID for <see cref="LocalGptMcpEndpoint"/>, keeping the operation consistent with the state and invariants of the surrounding local GPT mcp endpoint workflow.
    /// </summary>
    /// <param name="value">Value value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <param name="parsed">Parsed value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    private bool TryParseOptionalGuid(string? value, out Guid? parsed)
    {
        try
        {
            parsed = null;
            if (string.IsNullOrWhiteSpace(value))
                return true;
            if (!Guid.TryParse(value, out var guid))
                return false;
            parsed = guid;
            return true;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LocalGptMcpEndpoint.TryParseOptionalGuid failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Retrieves query value for <see cref="LocalGptMcpEndpoint"/>, keeping the operation consistent with the state and invariants of the surrounding local GPT mcp endpoint workflow.
    /// </summary>
    /// <param name="uri">Uri value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <param name="key">Key value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string? GetQueryValue(Uri uri, string key)
    {
        try
        {
            var query = uri.Query.TrimStart('?');
            foreach (var pair in query.Split('&', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var separator = pair.IndexOf('=');
                var name = separator < 0 ? pair : pair[..separator];
                if (!Uri.UnescapeDataString(name).Equals(key, StringComparison.OrdinalIgnoreCase))
                    continue;
                return separator < 0 ? string.Empty : Uri.UnescapeDataString(pair[(separator + 1)..].Replace('+', ' '));
            }
            return null;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LocalGptMcpEndpoint.GetQueryValue failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Retrieves routing subject for <see cref="LocalGptMcpEndpoint"/>, keeping the operation consistent with the state and invariants of the surrounding local GPT mcp endpoint workflow.
    /// </summary>
    /// <param name="method">Method value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <param name="parameters">Parameters value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string? GetRoutingSubject(string method, JsonElement parameters)
    {
        try
        {
            if (parameters.ValueKind != JsonValueKind.Object)
                return null;
            if (method.Equals("tools/call", StringComparison.Ordinal) || method.Equals("prompts/get", StringComparison.Ordinal))
                return parameters.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String ? name.GetString() : null;
            if (method.Equals("resources/read", StringComparison.Ordinal))
                return parameters.TryGetProperty("uri", out var uri) && uri.ValueKind == JsonValueKind.String ? uri.GetString() : null;
            return null;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LocalGptMcpEndpoint.GetRoutingSubject failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Parses cursor for <see cref="LocalGptMcpEndpoint"/>, keeping the operation consistent with the state and invariants of the surrounding local GPT mcp endpoint workflow.
    /// </summary>
    /// <param name="parameters">Parameters value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <returns>The int produced by the operation.</returns>
    private int ParseCursor(JsonElement parameters)
    {
        try
        {
            if (parameters.ValueKind != JsonValueKind.Object || !parameters.TryGetProperty("cursor", out var cursor) || cursor.ValueKind == JsonValueKind.Null)
                return 0;
            var text = cursor.ValueKind == JsonValueKind.String ? cursor.GetString() : cursor.GetRawText();
            return int.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var offset) && offset >= 0 ? offset : -1;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LocalGptMcpEndpoint.ParseCursor failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Normalizes modern protocol version for <see cref="LocalGptMcpEndpoint"/>, keeping the operation consistent with the state and invariants of the surrounding local GPT mcp endpoint workflow.
    /// </summary>
    /// <param name="value">Value value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string NormalizeModernProtocolVersion(string? value)
    {
        try
        {
            return Parameters.ModernProtocolVersion;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LocalGptMcpEndpoint.NormalizeModernProtocolVersion failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
    /// <summary>
    /// Normalizes legacy protocol version for <see cref="LocalGptMcpEndpoint"/>, keeping the operation consistent with the state and invariants of the surrounding local GPT mcp endpoint workflow.
    /// </summary>
    /// <param name="value">Value value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string NormalizeLegacyProtocolVersion(string? value)
    {
        try
        {
            return Parameters.LegacyProtocolVersion;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LocalGptMcpEndpoint.NormalizeLegacyProtocolVersion failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Performs split for <see cref="LocalGptMcpEndpoint"/>, keeping the operation consistent with the state and invariants of the surrounding local GPT mcp endpoint workflow.
    /// </summary>
    /// <param name="value">Value value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <returns>The collection produced by the operation.</returns>
    private List<string> Split(string? value)
    {
        try
        {
            return string.IsNullOrWhiteSpace(value)
        ? []
        : value.Split([';', ',', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LocalGptMcpEndpoint.Split failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Builds supported versions for <see cref="LocalGptMcpEndpoint"/>, keeping the operation consistent with the state and invariants of the surrounding local GPT mcp endpoint workflow.
    /// </summary>
    /// <param name="options">Options containing the caller-supplied values that control this operation.</param>
    /// <param name="includeLegacy">Value indicating whether include legacy should apply to this operation.</param>
    /// <returns>The JSON array produced by the operation.</returns>
    private JsonArray BuildSupportedVersions(McpGatewayOptions options, bool includeLegacy = true)
    {
        try
        {
            var versions = new JsonArray();
            if (options.EnableModernProtocol)
                versions.Add(NormalizeModernProtocolVersion(options.ProtocolVersion));
            if (includeLegacy && options.EnableLegacyProtocol)
                versions.Add(NormalizeLegacyProtocolVersion(options.LegacyProtocolVersion));
            return versions;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LocalGptMcpEndpoint.BuildSupportedVersions failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Performs required array for <see cref="LocalGptMcpEndpoint"/>, keeping the operation consistent with the state and invariants of the surrounding local GPT mcp endpoint workflow.
    /// </summary>
    /// <param name="name">Name value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <returns>The JSON array produced by the operation.</returns>
    private JsonArray RequiredArray(string name)
    {
        try
        {
            var values = new JsonArray();
            values.Add(name);
            return values;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LocalGptMcpEndpoint.RequiredArray failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Creates text content for <see cref="LocalGptMcpEndpoint"/>, keeping the operation consistent with the state and invariants of the surrounding local GPT mcp endpoint workflow.
    /// </summary>
    /// <param name="text">Text value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <returns>The JSON array produced by the operation.</returns>
    private JsonArray CreateTextContent(string text)
    {
        try
        {
            return new JsonArray
            {
                new JsonObject { ["type"] = "text", ["text"] = text }
            };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LocalGptMcpEndpoint.CreateTextContent failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Performs protocol error for <see cref="LocalGptMcpEndpoint"/>, keeping the operation consistent with the state and invariants of the surrounding local GPT mcp endpoint workflow.
    /// </summary>
    /// <param name="code">Code value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <param name="message">Message value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <param name="options">Options containing the caller-supplied values that control this operation.</param>
    /// <returns>The mcp protocol context produced by the operation.</returns>
    private McpProtocolContext ProtocolError(int code, string message, McpGatewayOptions options)
    {
        try
        {
            return new(false, string.Empty, null, null, new McpDispatchResult(null, code, message, new JsonObject
        {
            ["supportedVersions"] = BuildSupportedVersions(options)
        }));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LocalGptMcpEndpoint.ProtocolError failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Sets protocol response header for <see cref="LocalGptMcpEndpoint"/>, keeping the operation consistent with the state and invariants of the surrounding local GPT mcp endpoint workflow.
    /// </summary>
    /// <param name="context">Context value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <param name="protocolVersion">Protocol version value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    private void SetProtocolResponseHeader(HttpContext context, string protocolVersion)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(protocolVersion))
                context.Response.Headers["MCP-Protocol-Version"] = protocolVersion;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LocalGptMcpEndpoint.SetProtocolResponseHeader failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Writes result for <see cref="LocalGptMcpEndpoint"/>, keeping the operation consistent with the state and invariants of the surrounding local GPT mcp endpoint workflow.
    /// </summary>
    /// <param name="context">Context value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <param name="id">Identifier of the resource to use for this operation.</param>
    /// <param name="result">Result value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <param name="protocol">Protocol value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <param name="method">Method value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <param name="options">Options containing the caller-supplied values that control this operation.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task WriteResultAsync(
        HttpContext context,
        JsonNode? id,
        JsonNode? result,
        McpProtocolContext protocol,
        string method,
        McpGatewayOptions options)
    {
        try
        {
            context.Response.StatusCode = StatusCodes.Status200OK;
            context.Response.ContentType = "application/json";
            var preparedResult = result ?? new JsonObject();
            if (protocol.IsModern && preparedResult is JsonObject modernResult)
            {
                if (!modernResult.ContainsKey("resultType"))
                    modernResult["resultType"] = "complete";

                JsonObject metadata;
                if (modernResult["_meta"] is JsonObject existingMetadata)
                    metadata = existingMetadata;
                else
                {
                    metadata = new JsonObject();
                    modernResult["_meta"] = metadata;
                }
                metadata["io.modelcontextprotocol/serverInfo"] = BuildServerInfo();

                if (IsCacheHintMethod(method))
                {
                    modernResult["ttlMs"] = Math.Clamp(options.CacheTtlMs, Parameters.MinimumCacheTtlMilliseconds, Parameters.MaximumCacheTtlMilliseconds);
                    modernResult["cacheScope"] = NormalizeCacheScope(options.CacheScope);
                }
            }

            var envelope = new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = preparedResult };
            await context.Response.WriteAsync(envelope.ToJsonString(JsonOptions), context.RequestAborted).ConfigureAwait(false);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LocalGptMcpEndpoint.WriteResultAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Writes error for <see cref="LocalGptMcpEndpoint"/>, keeping the operation consistent with the state and invariants of the surrounding local GPT mcp endpoint workflow.
    /// </summary>
    /// <param name="context">Context value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <param name="id">Identifier of the resource to use for this operation.</param>
    /// <param name="code">Code value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <param name="message">Message value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <param name="data">Data value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <param name="httpStatusCode">Http status code value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task WriteErrorAsync(
        HttpContext context,
        JsonNode? id,
        int code,
        string message,
        JsonNode? data = null,
        int httpStatusCode = StatusCodes.Status200OK)
    {
        try
        {
            context.Response.StatusCode = httpStatusCode;
            context.Response.ContentType = "application/json";
            var error = new JsonObject { ["code"] = code, ["message"] = message };
            if (data is not null) error["data"] = data;
            var envelope = new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["error"] = error };
            await context.Response.WriteAsync(envelope.ToJsonString(JsonOptions), context.RequestAborted).ConfigureAwait(false);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LocalGptMcpEndpoint.WriteErrorAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Determines whether cache hint method for <see cref="LocalGptMcpEndpoint"/>, keeping the operation consistent with the state and invariants of the surrounding local GPT mcp endpoint workflow.
    /// </summary>
    /// <param name="method">Method value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    private bool IsCacheHintMethod(string method)
    {
        try
        {
            return method is
        "server/discover" or
        "tools/list" or
        "prompts/list" or
        "resources/list" or
        "resources/templates/list" or
        "resources/read";
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LocalGptMcpEndpoint.IsCacheHintMethod failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Normalizes cache scope for <see cref="LocalGptMcpEndpoint"/>, keeping the operation consistent with the state and invariants of the surrounding local GPT mcp endpoint workflow.
    /// </summary>
    /// <param name="value">Value value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string NormalizeCacheScope(string? value)
    {
        try
        {
            return value?.Trim().Equals("public", StringComparison.OrdinalIgnoreCase) == true ? "public" : "private";
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LocalGptMcpEndpoint.NormalizeCacheScope failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Performs success for <see cref="LocalGptMcpEndpoint"/>, keeping the operation consistent with the state and invariants of the surrounding local GPT mcp endpoint workflow.
    /// </summary>
    /// <param name="result">Result value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <returns>The mcp dispatch result produced by the operation.</returns>
    private McpDispatchResult Success(JsonNode? result)
    {
        try
        {
            return new(result, null, null, null);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LocalGptMcpEndpoint.Success failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
    /// <summary>
    /// Performs error for <see cref="LocalGptMcpEndpoint"/>, keeping the operation consistent with the state and invariants of the surrounding local GPT mcp endpoint workflow.
    /// </summary>
    /// <param name="code">Code value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <param name="message">Message value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <param name="data">Data value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <returns>The mcp dispatch result produced by the operation.</returns>
    private McpDispatchResult Error(int code, string message, JsonNode? data = null)
    {
        try
        {
            return new(null, code, message, data);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LocalGptMcpEndpoint.Error failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
    /// <summary>
    /// Performs method disabled for <see cref="LocalGptMcpEndpoint"/>, keeping the operation consistent with the state and invariants of the surrounding local GPT mcp endpoint workflow.
    /// </summary>
    /// <param name="domain">Domain value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <returns>The mcp dispatch result produced by the operation.</returns>
    private McpDispatchResult MethodDisabled(string domain)
    {
        try
        {
            return Error(-32601, $"The LocalGPT MCP {domain} domain is disabled by gateway policy.");
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LocalGptMcpEndpoint.MethodDisabled failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Represents the outcome of mcp dispatch, carrying the data and status produced by the corresponding application operation.
    /// </summary>
    /// <param name="Result">Result value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <param name="ErrorCode">Error code value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <param name="ErrorMessage">Error message value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <param name="ErrorData">Error data value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    private sealed record McpDispatchResult(JsonNode? Result, int? ErrorCode, string? ErrorMessage, JsonNode? ErrorData);
    /// <summary>
    /// Represents a mcp protocol context helper type nested within <see cref="LocalGptMcpEndpoint"/>, grouping the state or behavior used only by that containing workflow.
    /// </summary>
    /// <param name="IsModern">Value indicating whether modern should apply to this operation.</param>
    /// <param name="ProtocolVersion">Protocol version value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <param name="ClientCapabilitiesJson">Client capabilities json value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <param name="ClientInfoJson">Client info json value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    /// <param name="ProtocolError">Protocol error value supplied to the local GPT mcp endpoint operation and used when producing its result.</param>
    private sealed record McpProtocolContext(bool IsModern, string ProtocolVersion, string? ClientCapabilitiesJson, string? ClientInfoJson, McpDispatchResult? ProtocolError)
    {
        /// <summary>
        /// Gets the error code value that forms part of the mcp protocol context state consumed or produced by the surrounding workflow.
        /// </summary>
        /// <value>The error code value exposed by <see cref="McpProtocolContext"/>.</value>
        public int? ErrorCode => ProtocolError?.ErrorCode;
        /// <summary>
        /// Gets the error message value that forms part of the mcp protocol context state consumed or produced by the surrounding workflow.
        /// </summary>
        /// <value>The error message value exposed by <see cref="McpProtocolContext"/>.</value>
        public string? ErrorMessage => ProtocolError?.ErrorMessage;
        /// <summary>
        /// Gets the error data value that forms part of the mcp protocol context state consumed or produced by the surrounding workflow.
        /// </summary>
        /// <value>The error data value exposed by <see cref="McpProtocolContext"/>.</value>
        public JsonNode? ErrorData => ProtocolError?.ErrorData;
    }
    /// <summary>
    /// Represents approval retry state exchanged or persisted by the surrounding application workflow, with each member describing one part of that state.
    /// </summary>
    private sealed class ApprovalRetryState
    {
        /// <summary>
        /// Gets or sets the function name value that forms part of the approval retry state consumed or produced by the surrounding workflow.
        /// </summary>
        /// <value>The function name value exposed by <see cref="ApprovalRetryState"/>.</value>
        public string FunctionName { get; set; } = string.Empty;
        /// <summary>
        /// Gets or sets the stable operation identifier used to identify or correlate this approval retry instance with related application state.
        /// </summary>
        /// <value>The operation identifier value exposed by <see cref="ApprovalRetryState"/>.</value>
        public Guid OperationId { get; set; }
        /// <summary>
        /// Gets or sets the issued at UTC associated with this approval retry state, using the time semantics implied by the member name.
        /// </summary>
        /// <value>The issued at UTC value exposed by <see cref="ApprovalRetryState"/>.</value>
        public DateTimeOffset IssuedAtUtc { get; set; }
    }
}
