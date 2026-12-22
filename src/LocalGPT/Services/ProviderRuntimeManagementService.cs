using System.Net.Http.Json;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using LocalGptConfigurationRoot = LocalGPT.BusinessObjects.ConfigurationRoot;
using Microsoft.Extensions.Options;

namespace LocalGPT.Services;

/// <summary>Coordinates documented Ollama and LM Studio model lifecycle, storage, token, and local-network controls for the provider-management UI.</summary>
/// <param name="httpClientFactory">Factory used for provider-local HTTP lifecycle calls.</param>
/// <param name="console">Shared bounded command service used for documented LM Studio CLI operations.</param>
/// <param name="ollamaPlatform">Platform boundary used to resolve Ollama's default model store.</param>
/// <param name="ollamaProcesses">Inspects the selected listener and reads durable Ollama launch settings.</param>
/// <param name="lmStudioPlatform">Platform boundary used to resolve the LM Studio CLI executable.</param>
/// <param name="optionsRoot">Current LocalGPT configuration.</param>
/// <param name="platform">Host filesystem semantics supplied through the cross-platform runtime boundary.</param>
/// <param name="configurationWriter">Durable LocalGPT user-configuration writer.</param>
/// <param name="providerRegistry">Provider configuration registry used to create detached safe drafts.</param>
/// <param name="variables">Database-backed LocalGPT system-variable store.</param>
/// <param name="systemVariables">Strongly typed system-variable definitions.</param>
/// <param name="logger">Logger used for bounded diagnostics that omit model identifiers and paths where appropriate.</param>
public sealed class ProviderRuntimeManagementService(
    IHttpClientFactory httpClientFactory,
    IConsoleCommandService console,
    IOllamaPlatformService ollamaPlatform,
    IOllamaProcessService ollamaProcesses,
    ILmStudioPlatformService lmStudioPlatform,
    IOptionsMonitor<LocalGptConfigurationRoot> optionsRoot,
    IPlatformRuntimeService platform,
    IConfigurationWriter configurationWriter,
    IAiProviderConfigurationRegistryService providerRegistry,
    IVariableStoreService variables,
    ISystemVariableDefinitionService systemVariables,
    ILogger<ProviderRuntimeManagementService> logger) : IProviderRuntimeManagementService
{
    /// <summary>Ollama generation route used for unload requests that set <c>keep_alive</c> to zero.</summary>
    private const string OllamaGenerateRoute = "/api/generate";
    /// <summary>Ollama model deletion route used only after explicit destructive-action confirmation.</summary>
    private const string OllamaDeleteRoute = "/api/delete";
    /// <summary>Filesystem path comparer supplied by the host platform boundary.</summary>
    /// <value>The path comparer value exposed by <see cref="ProviderRuntimeManagementService"/>.</value>
    private StringComparer PathComparer => platform.PathComparer;
    /// <summary>Filesystem path comparison supplied by the host platform boundary.</summary>
    /// <value>The path comparison value exposed by <see cref="ProviderRuntimeManagementService"/>.</value>
    private StringComparison PathComparison => platform.PathComparison;
    /// <summary>Maximum retained manifests inspected before direct blob cleanup is deliberately disabled.</summary>
    private const int MaximumManifestReferenceScan = 4096;

    /// <summary>
    /// Retrieves snapshot as part of the provider runtime management service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <inheritdoc />
    public async Task<ProviderRuntimeManagementSnapshot> GetSnapshotAsync(AiProviderBootstrapProfile profile, CancellationToken cancellationToken = default)
    {
        try
        {
            ArgumentNullException.ThrowIfNull(profile);
            var isOllama = IsOllama(profile);
            var isLmStudio = IsLmStudio(profile);
            var current = optionsRoot.CurrentValue.AICore ?? new AICoreOptions();
            var snapshot = new ProviderRuntimeManagementSnapshot
            {
                ProfileKey = profile.Key,
                ProviderName = profile.DisplayName,
                Endpoint = NormalizeProviderEndpoint(profile.Endpoint),
                IsLocalHost = Uri.TryCreate(profile.Endpoint, UriKind.Absolute, out var providerUri) && providerUri.IsLoopback,
                IsOllama = isOllama,
                IsLmStudio = isLmStudio,
                Ollama = Clone(isOllama && providerUri?.IsLoopback == true ? ollamaProcesses.ReadRuntimeOptions() : current.OllamaRuntime),
                LmStudio = Clone(current.LmStudioRuntime),
                DefaultMaxOutputTokens = await variables.GetAsync<int>(systemVariables.DefaultMaxOutputTokens.Name, cancellationToken).ConfigureAwait(false),
                DefaultContextTokens = await variables.GetAsync<int>(systemVariables.DefaultContextTokens.Name, cancellationToken).ConfigureAwait(false)
            };

            if (isOllama)
                await PopulateOllamaAsync(profile, snapshot, cancellationToken).ConfigureAwait(false);
            else if (isLmStudio)
                await PopulateLmStudioAsync(snapshot, cancellationToken).ConfigureAwait(false);
            else
                snapshot.Status = "This provider is OpenAI-compatible, but LocalGPT has no provider-specific local disk lifecycle API for it.";

            snapshot.InstalledModelBytes = snapshot.Models.Where(item => item.SizeBytes.HasValue).Sum(item => item.SizeBytes!.Value);
            if (snapshot.IsLocalHost)
                PopulateDiskCapacity(snapshot);
            return snapshot;
        }
        catch (OperationCanceledException exception)
        {
            logger.LogDebug(exception, "Refreshing provider runtime management was cancelled.");
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Refreshing provider runtime management failed; provider paths and model identifiers were omitted.");
            throw;
        }
    }

    /// <summary>
    /// Persists local GPT token defaults as part of the provider runtime management service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <inheritdoc />
    public async Task SaveLocalGptTokenDefaultsAsync(int maxOutputTokens, int contextTokens, CancellationToken cancellationToken = default)
    {
        try
        {
            var minOutput = await variables.GetAsync<int>(systemVariables.MinOutputTokens.Name, cancellationToken).ConfigureAwait(false);
            var maxOutput = await variables.GetAsync<int>(systemVariables.MaxOutputTokens.Name, cancellationToken).ConfigureAwait(false);
            var minContext = await variables.GetAsync<int>(systemVariables.MinContextTokens.Name, cancellationToken).ConfigureAwait(false);
            var maxContext = await variables.GetAsync<int>(systemVariables.MaxContextTokens.Name, cancellationToken).ConfigureAwait(false);
            if (maxOutputTokens < minOutput || maxOutputTokens > maxOutput)
                throw new ArgumentOutOfRangeException(nameof(maxOutputTokens), $"Output tokens must be between {minOutput} and {maxOutput}.");
            if (contextTokens < minContext || contextTokens > maxContext)
                throw new ArgumentOutOfRangeException(nameof(contextTokens), $"Context tokens must be between {minContext} and {maxContext}.");
            await variables.SetAsync(systemVariables.DefaultMaxOutputTokens.Name, maxOutputTokens, cancellationToken).ConfigureAwait(false);
            await variables.SetAsync(systemVariables.DefaultContextTokens.Name, contextTokens, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException exception)
        {
            logger.LogDebug(exception, "Saving LocalGPT token defaults was cancelled.");
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Saving LocalGPT token defaults failed.");
            throw;
        }
    }

    /// <summary>
    /// Persists Ollama runtime options as part of the provider runtime management service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <inheritdoc />
    public async Task SaveOllamaRuntimeOptionsAsync(OllamaRuntimeManagementOptions options, CancellationToken cancellationToken = default)
    {
        try
        {
            ArgumentNullException.ThrowIfNull(options);
            ValidatePort(options.Port);
            ValidateNonNegative(options.ContextLengthTokens, nameof(options.ContextLengthTokens));
            ValidateNonNegative(options.MaxLoadedModels, nameof(options.MaxLoadedModels));
            ValidateNonNegative(options.ParallelRequests, nameof(options.ParallelRequests));
            ValidateNonNegative(options.MaxQueue, nameof(options.MaxQueue));
            if (!string.IsNullOrWhiteSpace(options.ModelDirectory))
            {
                var fullPath = ollamaProcesses.NormalizeStore(options.ModelDirectory);
                ollamaProcesses.VerifyWritableStore(fullPath, create: true);
                options.ModelDirectory = fullPath;
            }
            options.BindAddress = NormalizeBindAddress(options.BindAddress);
            options.KeepAlive = options.KeepAlive.Trim();
            await SaveAiCoreAsync(draft =>
            {
                var previousPort = ollamaProcesses.GetLocalEndpoint(ollamaProcesses.ReadRuntimeOptions()).Port;
                draft.OllamaRuntime = Clone(options);
                SynchronizeLocalOllamaEndpoints(draft, previousPort, options);
            }, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException exception)
        {
            logger.LogDebug(exception, "Saving Ollama runtime options was cancelled.");
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Saving Ollama runtime options failed; model directory was omitted.");
            throw;
        }
    }

    /// <summary>
    /// Persists lm studio runtime options as part of the provider runtime management service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <inheritdoc />
    public async Task SaveLmStudioRuntimeOptionsAsync(LmStudioRuntimeManagementOptions options, CancellationToken cancellationToken = default)
    {
        try
        {
            ArgumentNullException.ThrowIfNull(options);
            ValidatePort(options.Port);
            ValidateNonNegative(options.ContextLengthTokens, nameof(options.ContextLengthTokens));
            ValidateNonNegative(options.TtlSeconds, nameof(options.TtlSeconds));
            options.BindAddress = NormalizeBindAddress(options.BindAddress);
            options.GpuOffload = NormalizeGpuOffload(options.GpuOffload);
            await SaveAiCoreAsync(draft =>
            {
                var previousPort = draft.LmStudioRuntime?.Port is > 0 and <= 65535 ? draft.LmStudioRuntime.Port : 1234;
                draft.LmStudioRuntime = Clone(options);
                SynchronizeLocalLmStudioEndpoints(draft, previousPort, options);
            }, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException exception)
        {
            logger.LogDebug(exception, "Saving LM Studio runtime options was cancelled.");
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Saving LM Studio runtime options failed.");
            throw;
        }
    }

    /// <summary>
    /// Performs unload model as part of the provider runtime management service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <inheritdoc />
    public async Task<ProviderModelManagementResult> UnloadModelAsync(AiProviderBootstrapProfile profile, string modelId, bool userConfirmed, CancellationToken cancellationToken = default)
    {
        try
        {
            RequireConfirmation(userConfirmed);
            ValidateModelId(modelId);
            if (IsOllama(profile))
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, BuildProviderUri(profile, OllamaGenerateRoute))
                {
                    Content = JsonContent.Create(new { model = modelId.Trim(), keep_alive = 0 })
                };
                using var response = await SendProviderRequestAsync(request, cancellationToken).ConfigureAwait(false);
                return FromResponse(response, "Ollama model unloaded from memory.");
            }
            if (IsLmStudio(profile))
                return await ExecuteLmStudioAsync("Unload LM Studio model", ["unload", modelId.Trim()], isReadOnly: false, userConfirmed: true, cancellationToken).ConfigureAwait(false);
            throw new NotSupportedException("The selected provider does not expose a documented LocalGPT unload bridge.");
        }
        catch (OperationCanceledException exception)
        {
            logger.LogDebug(exception, "Unloading provider model was cancelled.");
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Unloading provider model failed; model identifier was omitted.");
            throw;
        }
    }

    /// <summary>
    /// Deletes model as part of the provider runtime management service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <inheritdoc />
    public async Task<ProviderModelManagementResult> DeleteModelAsync(AiProviderBootstrapProfile profile, string modelId, bool userConfirmed, CancellationToken cancellationToken = default)
    {
        try
        {
            RequireConfirmation(userConfirmed);
            ValidateModelId(modelId);
            if (!IsOllama(profile))
                throw new NotSupportedException("Permanent model deletion is exposed here only for Ollama because LM Studio does not document a downloaded-model delete CLI/API. Use LM Studio My Models for permanent LM Studio removal.");

            var deleteEndpoint = BuildProviderUri(profile, OllamaDeleteRoute);
            if (deleteEndpoint.IsLoopback)
            {
                var listener = await ollamaProcesses.GetEndpointStatusAsync(new Uri(profile.Endpoint), cancellationToken).ConfigureAwait(false);
                if (!listener.ListenerInspectionSucceeded || listener.IsRunning && !listener.IsResponsive)
                    return new ProviderModelManagementResult { Succeeded = false, Message = listener.Message };
                if (!listener.IsRunning)
                {
                    var saved = ollamaProcesses.ReadRuntimeOptions();
                    if (deleteEndpoint.Port != saved.Port || string.IsNullOrWhiteSpace(saved.ModelDirectory))
                        return new ProviderModelManagementResult { Succeeded = false, Message = "To remove files while Ollama is offline, first save the exact model folder and port in Install." };
                    return DeleteOllamaModelFromLocalStore(modelId, saved.ModelDirectory);
                }
            }
            using var request = new HttpRequestMessage(HttpMethod.Delete, deleteEndpoint)
            {
                Content = JsonContent.Create(new { model = modelId.Trim() })
            };
            using var response = await SendProviderRequestAsync(request, cancellationToken).ConfigureAwait(false);
            return FromResponse(response, "Ollama model permanently removed from the selected model store.");
        }
        catch (OperationCanceledException exception)
        {
            logger.LogDebug(exception, "Deleting provider model was cancelled.");
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Deleting provider model failed; model identifier was omitted.");
            throw;
        }
    }

    /// <summary>
    /// Performs estimate lm studio model as part of the provider runtime management service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <inheritdoc />
    public async Task<ProviderModelManagementResult> EstimateLmStudioModelAsync(AiProviderBootstrapProfile profile, string modelId, LmStudioRuntimeManagementOptions options, CancellationToken cancellationToken = default)
    {
        try
        {
            RequireLmStudio(profile);
            ArgumentNullException.ThrowIfNull(options);
            ValidateModelId(modelId);
            var args = BuildLmStudioLoadArguments(modelId, options, estimateOnly: true);
            return await ExecuteLmStudioAsync("Estimate LM Studio model resources", args, isReadOnly: true, userConfirmed: false, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException exception)
        {
            logger.LogDebug(exception, "Estimating LM Studio model resources was cancelled.");
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Estimating LM Studio model resources failed; model identifier was omitted.");
            throw;
        }
    }

    /// <summary>
    /// Loads lm studio model as part of the provider runtime management service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <inheritdoc />
    public async Task<ProviderModelManagementResult> LoadLmStudioModelAsync(AiProviderBootstrapProfile profile, string modelId, LmStudioRuntimeManagementOptions options, bool userConfirmed, CancellationToken cancellationToken = default)
    {
        try
        {
            RequireConfirmation(userConfirmed);
            RequireLmStudio(profile);
            ArgumentNullException.ThrowIfNull(options);
            ValidateModelId(modelId);
            var args = BuildLmStudioLoadArguments(modelId, options, estimateOnly: false);
            return await ExecuteLmStudioAsync("Load LM Studio model", args, isReadOnly: false, userConfirmed: true, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException exception)
        {
            logger.LogDebug(exception, "Loading LM Studio model was cancelled.");
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Loading LM Studio model failed; model identifier was omitted.");
            throw;
        }
    }

    /// <summary>
    /// Performs restart lm studio server as part of the provider runtime management service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <inheritdoc />
    public async Task<ProviderModelManagementResult> RestartLmStudioServerAsync(AiProviderBootstrapProfile profile, LmStudioRuntimeManagementOptions options, bool userConfirmed, CancellationToken cancellationToken = default)
    {
        try
        {
            RequireConfirmation(userConfirmed);
            RequireLmStudio(profile);
            ArgumentNullException.ThrowIfNull(options);
            ValidatePort(options.Port);
            var bind = NormalizeBindAddress(options.BindAddress);
            var before = await ReadLmStudioServerStatusAsync(cancellationToken).ConfigureAwait(false);
            if (before is null)
                return new() { Message = "The LM Studio CLI could not verify which local server it controls. Refresh or update the LM Studio CLI before restarting." };
            if (before.Value.Running)
            {
                var stopped = await ExecuteLmStudioAsync("Stop LM Studio server", ["server", "stop"], isReadOnly: false, userConfirmed: true, cancellationToken).ConfigureAwait(false);
                if (!stopped.Succeeded)
                    return stopped;
            }
            var args = new List<string> { "server", "start", "--bind", bind, "--port", options.Port.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            if (options.EnableCors)
                args.Add("--cors");
            var started = await ExecuteLmStudioAsync("Start LM Studio server", args, isReadOnly: false, userConfirmed: true, cancellationToken).ConfigureAwait(false);
            if (!started.Succeeded)
                return started;
            var after = await ReadLmStudioServerStatusAsync(cancellationToken).ConfigureAwait(false);
            return after is { Running: true } && after.Value.Port == options.Port
                ? started
                : new() { Message = $"LM Studio did not verify a running server on port {options.Port}. Check the port and Developer tab." };
        }
        catch (OperationCanceledException exception)
        {
            logger.LogDebug(exception, "Restarting LM Studio server was cancelled.");
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Restarting LM Studio server failed.");
            throw;
        }
    }

    /// <inheritdoc />
    public async Task<LocalConsoleCommandResult> DownloadLmStudioModelAsync(
        AiProviderBootstrapProfile profile, string modelId, bool userConfirmed, CancellationToken cancellationToken = default)
    {
        try
        {
            RequireConfirmation(userConfirmed);
            RequireLmStudio(profile);
            var requested = modelId.Split('@', 2);
            var repository = requested[0];
            if (repository.Split('/') is not [var owner, var name] || owner.Length == 0 || name.Length == 0 || owner.StartsWith('-'))
                return new() { Status = "Enter a full publisher/model identifier from LM Studio's model catalog. Append @quantization to choose a specific variant." };

            var before = await ExecuteLmStudioRawAsync("Verify LM Studio model inventory", ["ls", "--json", "--detailed"], true, false, cancellationToken).ConfigureAwait(false);
            if (!before.Succeeded)
                return before;
            var download = await ExecuteLmStudioRawAsync("Download LM Studio model", ["get", "--yes", modelId], false, true, cancellationToken).ConfigureAwait(false);
            if (!download.Succeeded)
                return download;

            var after = await ExecuteLmStudioRawAsync("Verify LM Studio model inventory", ["ls", "--json", "--detailed"], true, false, cancellationToken).ConfigureAwait(false);
            if (!after.Succeeded)
                return after;

            var inventory = ReadLmStudioDownloadedModels(after.StandardOutput);
            var matching = inventory.Where(item => item.ModelId.Equals(modelId, StringComparison.OrdinalIgnoreCase)
                || item.ProviderPath.Replace('\\', '/').StartsWith($"{repository}/", StringComparison.OrdinalIgnoreCase)
                    && (requested.Length == 1 || item.Quantization.Equals(requested[1], StringComparison.OrdinalIgnoreCase))).ToArray();
            if (matching.Length != 1)
                return new() { Status = "The download finished, but LocalGPT could not identify the exact model in My Models. Refresh the inventory and select the model there." };

            var verified = matching[0];
            var load = await ExecuteLmStudioRawAsync("Load verified LM Studio model", ["load", verified.ModelId], false, true, cancellationToken).ConfigureAwait(false);
            return new()
            {
                OperationId = load.OperationId,
                Shell = load.Shell,
                Succeeded = load.Succeeded,
                ExitCode = load.ExitCode,
                Status = load.Succeeded ? $"Verified {verified.ModelId} in the active LM Studio inventory and loaded it."
                    : $"Verified {verified.ModelId} in the active LM Studio inventory. Loading failed. Review the provider output.",
                StandardOutput = load.StandardOutput,
                StandardError = load.StandardError
            };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ProviderRuntimeManagementService.DownloadLmStudioModelAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<(bool Running, int? Port)?> ReadLmStudioServerStatusAsync(CancellationToken cancellationToken)
    {
        try
        {
            var result = await ExecuteLmStudioRawAsync("Check LM Studio server", ["server", "status", "--json", "--quiet"], true, false, cancellationToken).ConfigureAwait(false);
            if (!result.Succeeded)
                return null;
            try
            {
                using var status = JsonDocument.Parse(result.StandardOutput);
                if (status.RootElement.ValueKind != JsonValueKind.Object
                    || !status.RootElement.TryGetProperty("running", out var running)
                    || running.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                    return null;
                return (running.GetBoolean(), GetInt32(status.RootElement, "port"));
            }
            catch (JsonException)
            {
                return null;
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ProviderRuntimeManagementService.ReadLmStudioServerStatusAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Populates Ollama downloaded and running model inventory through documented local HTTP endpoints.</summary>
    /// <param name="profile">Profile value supplied to the provider runtime management operation and used when producing its result.</param>
    /// <param name="snapshot">Snapshot value supplied to the provider runtime management operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task PopulateOllamaAsync(AiProviderBootstrapProfile profile, ProviderRuntimeManagementSnapshot snapshot, CancellationToken cancellationToken)
    {
        try
        {
            snapshot.ModelDirectoryEditable = snapshot.IsLocalHost;
            if (snapshot.IsLocalHost)
            {
                snapshot.ProviderDefaultModelDirectory = NormalizeModelDirectoryEvidence(ollamaPlatform.ResolveDefaultModelDirectory());
                snapshot.InheritedModelDirectory = NormalizeModelDirectoryEvidence(Environment.GetEnvironmentVariable("OLLAMA_MODELS"));
                snapshot.MountedStorageRoots = ollamaPlatform.ResolveMountedStorageRoots()
                    .Where(path => !string.IsNullOrWhiteSpace(path))
                    .Distinct(PathComparer)
                    .ToList();
                snapshot.DetectedModelDirectories = ollamaPlatform.DiscoverModelDirectories()
                    .Where(path => !string.IsNullOrWhiteSpace(path))
                    .Distinct(PathComparer)
                    .ToList();
                var listener = await ollamaProcesses.GetEndpointStatusAsync(new Uri(profile.Endpoint), cancellationToken).ConfigureAwait(false);
                snapshot.EffectiveModelDirectory = listener.VerifiedModelDirectory ?? string.Empty;
                snapshot.EffectiveModelDirectorySource = listener.VerifiedModelDirectory is null ? "Unknown for the live listener" : "Verified against the live listener";
                snapshot.ModelDirectory = snapshot.Ollama.ModelDirectory;
                snapshot.ModelDirectoryGuidance = "Save & restart applies the selected directory to the LocalGPT-started server. Existing model files stay in their original directory. Detected folders are listed separately from the verified live store.";
                PopulateOllamaStorageEvidence(snapshot);
                if (!listener.IsResponsive)
                {
                    snapshot.Status = string.IsNullOrWhiteSpace(listener.ProcessSummary)
                        ? listener.Message : $"{listener.Message} {listener.ProcessSummary}";
                    return;
                }
                foreach (var localModel in ReadOllamaFilesystemModels(snapshot.EffectiveModelDirectory))
                    snapshot.Models.Add(localModel);
            }
            else
            {
                snapshot.ModelDirectory = "Remote provider host";
                snapshot.ModelDirectoryGuidance = "Open Install on the Ollama host to inspect its active listeners, verify its model directory and change its storage settings.";
            }

            try
            {
                if (!Uri.TryCreate(profile.Endpoint, UriKind.Absolute, out var endpoint) || endpoint.Scheme is not ("http" or "https"))
                {
                    snapshot.Status = "Ollama inventory requires an HTTP or HTTPS endpoint.";
                    return;
                }
                using var inventoryTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                inventoryTimeout.CancelAfter(TimeSpan.FromSeconds(6));
                using var tagsRequest = new HttpRequestMessage(HttpMethod.Get, new Uri(endpoint, "/api/tags"));
                using var tagsResponse = await SendProviderRequestAsync(tagsRequest, inventoryTimeout.Token).ConfigureAwait(false);
                if (!tagsResponse.IsSuccessStatusCode)
                {
                    snapshot.Status = snapshot.Models.Count > 0
                        ? $"Ollama inventory returned HTTP {(int)tagsResponse.StatusCode}; showing {snapshot.Models.Count} model(s) recovered from the effective local manifest store."
                        : $"Ollama inventory returned HTTP {(int)tagsResponse.StatusCode}.";
                    return;
                }

                using var tagsDoc = JsonDocument.Parse(await tagsResponse.Content.ReadAsStringAsync(inventoryTimeout.Token).ConfigureAwait(false));
                if (tagsDoc.RootElement.ValueKind != JsonValueKind.Object ||
                    !tagsDoc.RootElement.TryGetProperty("models", out var models) || models.ValueKind != JsonValueKind.Array)
                {
                    snapshot.Status = "The endpoint replied, but it did not return an Ollama model inventory.";
                    return;
                }
                var loaded = snapshot.IsLocalHost
                    ? await ReadOllamaLoadedModelsAsync(profile, cancellationToken).ConfigureAwait(false)
                    : new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var localById = snapshot.Models.ToDictionary(item => item.ModelId, StringComparer.OrdinalIgnoreCase);
                var merged = new List<ProviderManagedModelInfo>();
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var item in models.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object)
                        continue;
                    var id = GetString(item, "name", "model");
                    if (string.IsNullOrWhiteSpace(id) || !seen.Add(id))
                        continue;
                    var details = item.TryGetProperty("details", out var detailsElement) ? detailsElement : default;
                    localById.Remove(id, out var local);
                    var isLoaded = loaded.Contains(id);
                    merged.Add(new ProviderManagedModelInfo
                    {
                        ModelId = id,
                        DisplayName = id,
                        SizeBytes = GetInt64(item, "size") ?? local?.SizeBytes,
                        ParameterSize = details.ValueKind == JsonValueKind.Object ? GetString(details, "parameter_size") : local?.ParameterSize ?? string.Empty,
                        Architecture = details.ValueKind == JsonValueKind.Object ? GetString(details, "family", "families") : local?.Architecture ?? string.Empty,
                        IsLoaded = isLoaded,
                        CanUnload = isLoaded,
                        CanDelete = snapshot.IsLocalHost,
                        ProviderPath = local?.ProviderPath ?? string.Empty,
                        StorageRoot = local?.StorageRoot ?? string.Empty,
                        StorageDrive = local?.StorageDrive ?? string.Empty,
                        InventorySource = local is null ? "Ollama API" : "Ollama API + local manifest"
                    });
                }
                foreach (var local in localById.Values.OrderBy(item => item.ModelId, StringComparer.OrdinalIgnoreCase))
                    merged.Add(local);
                snapshot.Models = merged;
                snapshot.OllamaInventoryAvailable = true;
                snapshot.Status = snapshot.IsLocalHost
                    ? $"Loaded {snapshot.Models.Count} Ollama model(s); {snapshot.Models.Count(item => item.IsLoaded)} currently in memory. {snapshot.EffectiveModelDirectorySource}."
                    : snapshot.Models.Count == 0
                        ? "Remote Ollama answered and reported an empty model inventory. On its host, verify the active listener and model directory before downloading anything."
                        : $"Remote Ollama answered and reported {snapshot.Models.Count} installed model(s). Verify the live model directory on its host.";
            }
            catch (JsonException)
            {
                snapshot.Status = "The endpoint replied with invalid Ollama inventory data.";
            }
            catch (HttpRequestException) when (!snapshot.IsLocalHost)
            {
                snapshot.Status = "Could not connect to remote Ollama. Check its current network address and listening port on the provider host.";
            }
            catch (HttpRequestException)
            {
                snapshot.Status = snapshot.Models.Count > 0
                    ? $"Ollama is not reachable; showing {snapshot.Models.Count} model(s) from the effective local manifest store. Confirmed deletion remains available for exact local manifests."
                    : "Ollama is not reachable; saved runtime/storage settings remain editable and will apply to a LocalGPT-started Ollama process.";
            }
            catch (OperationCanceledException) when (!snapshot.IsLocalHost && !cancellationToken.IsCancellationRequested)
            {
                snapshot.Status = "Remote Ollama did not answer before the inventory timeout. Its model inventory and storage could not be checked.";
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                snapshot.Status = snapshot.Models.Count > 0
                    ? $"Ollama timed out; showing {snapshot.Models.Count} model(s) from the effective local manifest store."
                    : "Ollama did not answer before the local provider timeout; saved runtime/storage settings remain editable and will apply to a LocalGPT-started Ollama process.";
            }
        }
        catch (Exception exception)
        {
            logger.LogDebug(exception, "Provider/runtime helper ProviderRuntimeManagementService.PopulateOllamaAsync failed; caller-controlled path/model values were omitted.");
            throw;
        }
    }

    /// <summary>Reads local Ollama manifests from one explicit store without probing unrelated stores for model identity.</summary>
    /// <param name="storeRoot">Store root value supplied to the provider runtime management operation and used when producing its result.</param>
    /// <returns>The collection produced by the operation.</returns>
    private List<ProviderManagedModelInfo> ReadOllamaFilesystemModels(string storeRoot)
    {
        var result = new List<ProviderManagedModelInfo>();
        try
        {
            if (string.IsNullOrWhiteSpace(storeRoot))
                return result;
            var physicalStoreRoot = ResolvePhysicalDirectoryPath(storeRoot);
            if (string.IsNullOrWhiteSpace(physicalStoreRoot))
                return result;
            var manifestsRoot = Path.Combine(physicalStoreRoot, "manifests");
            if (!Directory.Exists(manifestsRoot))
                return result;
            var driveRoot = ResolveStorageRoot(physicalStoreRoot);
            foreach (var manifestPath in Directory.EnumerateFiles(manifestsRoot, "*", SearchOption.AllDirectories).Take(MaximumManifestReferenceScan))
            {
                var id = BuildOllamaModelId(manifestsRoot, manifestPath);
                if (string.IsNullOrWhiteSpace(id))
                    continue;
                if (!TryReadManifestDigests(manifestPath, out var digests))
                    continue;
                long logicalBytes = 0;
                foreach (var digest in digests)
                {
                    var blobPath = GetOllamaBlobPath(physicalStoreRoot, digest);
                    try { if (File.Exists(blobPath)) logicalBytes += new FileInfo(blobPath).Length; } catch { }
                }
                result.Add(new ProviderManagedModelInfo
                {
                    ModelId = id,
                    DisplayName = id,
                    SizeBytes = logicalBytes > 0 ? logicalBytes : null,
                    CanDelete = true,
                    ProviderPath = manifestPath,
                    StorageRoot = physicalStoreRoot,
                    StorageDrive = driveRoot,
                    InventorySource = "Local manifest"
                });
            }
            return result
                .GroupBy(item => item.ModelId, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First())
                .OrderBy(item => item.ModelId, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch (Exception exception)
        {
            logger.LogDebug(exception, "Reading local Ollama filesystem inventory failed; model paths were omitted.");
            return result;
        }
    }

    /// <summary>Builds a provider model identifier from one Ollama manifest path.</summary>
    /// <param name="manifestsRoot">Manifests root value supplied to the provider runtime management operation and used when producing its result.</param>
    /// <param name="manifestPath">Manifest path value supplied to the provider runtime management operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string BuildOllamaModelId(string manifestsRoot, string manifestPath)
    {
        try
        {
            var relative = Path.GetRelativePath(manifestsRoot, manifestPath);
            var parts = relative.Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 4)
                return string.Empty;
            var owner = parts[1];
            var tag = parts[^1];
            var model = string.Join("/", parts.Skip(2).Take(parts.Length - 3));
            if (string.IsNullOrWhiteSpace(model) || string.IsNullOrWhiteSpace(tag))
                return string.Empty;
            return owner.Equals("library", StringComparison.OrdinalIgnoreCase)
                ? $"{model}:{tag}"
                : $"{owner}/{model}:{tag}";
        }
        catch (Exception exception)
        {
            logger.LogDebug(exception, "Building an Ollama model identifier from a local manifest failed; manifest paths were omitted.");
            return string.Empty;
        }
    }

    /// <summary>
    /// Attempts to read manifest digests as part of the provider runtime management service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="manifestPath">Manifest path value supplied to the provider runtime management operation and used when producing its result.</param>
    /// <param name="digests">Digests value supplied to the provider runtime management operation and used when producing its result.</param>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    private bool TryReadManifestDigests(string manifestPath, out HashSet<string> digests)
    {
        var collectedDigests = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(manifestPath));
            Read(document.RootElement);
            digests = collectedDigests;
            return true;
        }
        catch (Exception exception)
        {
            logger.LogDebug(exception, "Reading digest references from an Ollama manifest failed; manifest paths were omitted.");
            digests = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            return false;
        }

        void Read(JsonElement element)
        {
            if (element.ValueKind == JsonValueKind.Object)
            {
                foreach (var property in element.EnumerateObject())
                {
                    if (property.NameEquals("digest") && property.Value.ValueKind == JsonValueKind.String)
                    {
                        var value = property.Value.GetString();
                        if (!string.IsNullOrWhiteSpace(value) && value.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
                            collectedDigests.Add(value);
                    }
                    Read(property.Value);
                }
            }
            else if (element.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in element.EnumerateArray())
                    Read(item);
            }
        }
    }

    /// <summary>Maps an Ollama digest to its provider blob filename.</summary>
    /// <param name="storeRoot">Store root value supplied to the provider runtime management operation and used when producing its result.</param>
    /// <param name="digest">Digest value supplied to the provider runtime management operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string GetOllamaBlobPath(string storeRoot, string digest)
    {
        try
        {
            return Path.Combine(storeRoot, "blobs", digest.Replace(":", "-", StringComparison.Ordinal));
        }
        catch (Exception exception)
        {
            logger.LogDebug(exception, "Mapping an Ollama digest to its local blob path failed; path values were omitted.");
            throw;
        }
    }

    /// <summary>Collects per-store physical usage and per-volume capacity without conflating multiple drives.</summary>
    /// <param name="snapshot">Snapshot value supplied to the provider runtime management operation and used when producing its result.</param>
    private void PopulateOllamaStorageEvidence(ProviderRuntimeManagementSnapshot snapshot)
    {
        try
        {
            var stores = new HashSet<string>(PathComparer);
            void AddStore(string? path)
            {
                var normalized = ResolvePhysicalDirectoryPath(path ?? string.Empty);
                if (!string.IsNullOrWhiteSpace(normalized))
                    stores.Add(normalized);
            }
            AddStore(snapshot.EffectiveModelDirectory);
            foreach (var path in snapshot.DetectedModelDirectories) AddStore(path);
            if (!string.IsNullOrWhiteSpace(snapshot.ProviderDefaultModelDirectory)
                && Directory.Exists(Path.Combine(snapshot.ProviderDefaultModelDirectory, "manifests")))
                AddStore(snapshot.ProviderDefaultModelDirectory);

            var effectivePhysicalStore = ResolvePhysicalDirectoryPath(snapshot.EffectiveModelDirectory);
            snapshot.ModelStores.Clear();
            foreach (var store in stores.OrderBy(path => path, PathComparer))
            {
                var manifestRoot = Path.Combine(store, "manifests");
                var blobRoot = Path.Combine(store, "blobs");
                var manifestCount = 0;
                long physicalBytes = 0;
                try
                {
                    if (Directory.Exists(manifestRoot))
                        manifestCount = Directory.EnumerateFiles(manifestRoot, "*", SearchOption.AllDirectories).Take(MaximumManifestReferenceScan + 1).Count();
                }
                catch (Exception exception)
                {
                    logger.LogDebug(exception, "Counting manifests in a detected Ollama store failed; store paths were omitted.");
                }
                try
                {
                    if (Directory.Exists(blobRoot))
                    {
                        foreach (var file in Directory.EnumerateFiles(blobRoot, "*", SearchOption.TopDirectoryOnly))
                        {
                            try { physicalBytes += new FileInfo(file).Length; }
                            catch (Exception exception) { logger.LogDebug(exception, "Reading one Ollama blob size failed; blob paths were omitted."); }
                        }
                    }
                }
                catch (Exception exception)
                {
                    logger.LogDebug(exception, "Reading physical Ollama store usage failed; store paths were omitted.");
                }
                snapshot.ModelStores.Add(new ProviderModelStoreInfo
                {
                    Path = store,
                    DriveRoot = ResolveStorageRoot(store),
                    IsEffective = PathsEqual(store, effectivePhysicalStore),
                    ModelCount = Math.Min(manifestCount, MaximumManifestReferenceScan),
                    PhysicalBytes = physicalBytes
                });
            }

            var volumeRoots = new HashSet<string>(PathComparer);
            foreach (var root in snapshot.MountedStorageRoots)
            {
                var normalized = NormalizeModelDirectoryEvidence(root);
                if (!string.IsNullOrWhiteSpace(normalized)) volumeRoots.Add(normalized);
            }
            foreach (var store in snapshot.ModelStores)
                if (!string.IsNullOrWhiteSpace(store.DriveRoot)) volumeRoots.Add(store.DriveRoot);

            snapshot.StorageVolumes.Clear();
            foreach (var root in volumeRoots.OrderBy(path => path, PathComparer))
            {
                var volume = new ProviderStorageVolumeInfo { RootPath = root };
                try
                {
                    var drive = DriveInfo.GetDrives().FirstOrDefault(item => item.IsReady && PathsEqual(item.RootDirectory.FullName, root));
                    if (drive is not null)
                    {
                        volume.VolumeLabel = drive.VolumeLabel;
                        volume.DriveType = drive.DriveType.ToString();
                        volume.TotalBytes = drive.TotalSize;
                        volume.FreeBytes = drive.AvailableFreeSpace;
                    }
                }
                catch (Exception exception)
                {
                    logger.LogDebug(exception, "Reading storage-volume capacity failed; mount paths were omitted.");
                }
                var matchingStores = snapshot.ModelStores.Where(store => PathsEqual(store.DriveRoot, root)).ToList();
                volume.ModelStoreCount = matchingStores.Count;
                volume.ModelStoreBytes = matchingStores.Sum(store => store.PhysicalBytes);
                volume.IsEffectiveModelVolume = matchingStores.Any(store => store.IsEffective);
                snapshot.StorageVolumes.Add(volume);
            }
        }
        catch (Exception exception)
        {
            logger.LogDebug(exception, "Collecting Ollama store and storage-volume evidence failed; filesystem paths were omitted.");
            throw;
        }
    }

    /// <summary>Resolves a store directory to its physical final link target when the store itself is a symbolic link.</summary>
    /// <param name="path">Path value supplied to the provider runtime management operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string ResolvePhysicalDirectoryPath(string path)
    {
        try
        {
            var normalized = NormalizeModelDirectoryEvidence(path);
            if (string.IsNullOrWhiteSpace(normalized))
                return string.Empty;
            var linked = ResolveDirectoryLinkTarget(normalized);
            return string.IsNullOrWhiteSpace(linked) ? normalized : NormalizeModelDirectoryEvidence(linked);
        }
        catch (Exception exception)
        {
            logger.LogDebug(exception, "Resolving the physical target of an Ollama store failed; path values were omitted.");
            throw;
        }
    }

    /// <summary>Resolves the ready drive or mount with the longest root prefix for one path.</summary>
    /// <param name="path">Path value supplied to the provider runtime management operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string ResolveStorageRoot(string path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path)) return string.Empty;
            var full = Path.GetFullPath(path);
            return DriveInfo.GetDrives()
                .Where(item => item.IsReady)
                .Select(item => Path.GetFullPath(item.RootDirectory.FullName))
                .Where(root => full.StartsWith(root, PathComparison))
                .OrderByDescending(root => root.Length)
                .FirstOrDefault() ?? Path.GetPathRoot(full) ?? string.Empty;
        }
        catch (Exception exception)
        {
            logger.LogDebug(exception, "Resolving the drive or mount for an Ollama store failed; path values were omitted.");
            return string.Empty;
        }
    }

    /// <summary>Compares normalized filesystem roots using the current host path semantics.</summary>
    /// <param name="left">Left value supplied to the provider runtime management operation and used when producing its result.</param>
    /// <param name="right">Right value supplied to the provider runtime management operation and used when producing its result.</param>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    private bool PathsEqual(string? left, string? right)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right)) return false;
            return Path.GetFullPath(left).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                .Equals(Path.GetFullPath(right).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), PathComparison);
        }
        catch (Exception exception)
        {
            logger.LogDebug(exception, "Comparing filesystem roots failed; path values were omitted.");
            return false;
        }
    }

    /// <summary>Deletes an exact local Ollama manifest and only blobs proven unreferenced by every retained readable manifest.</summary>
    /// <param name="modelId">Identifier of the model to use for this operation.</param>
    /// <param name="savedDirectory">The exact directory explicitly saved for the offline endpoint.</param>
    /// <returns>The provider model management result produced by the operation.</returns>
    private ProviderModelManagementResult DeleteOllamaModelFromLocalStore(string modelId, string savedDirectory)
    {
        try
        {
            var storeRoot = ResolvePhysicalDirectoryPath(savedDirectory);
            if (string.IsNullOrWhiteSpace(storeRoot))
                return new ProviderModelManagementResult { Succeeded = false, Message = "Ollama is offline and LocalGPT could not resolve one authoritative local model store, so no files were changed." };
            var manifestsRoot = Path.Combine(storeRoot, "manifests");
            if (!Directory.Exists(manifestsRoot))
                return new ProviderModelManagementResult { Succeeded = false, Message = "Ollama is offline and the effective local model store contains no readable manifest catalog, so no files were changed." };

            var manifests = Directory.EnumerateFiles(manifestsRoot, "*", SearchOption.AllDirectories).Take(MaximumManifestReferenceScan + 2).ToList();
            if (manifests.Count > MaximumManifestReferenceScan)
                return new ProviderModelManagementResult { Succeeded = false, Message = "The local Ollama manifest catalog is larger than the bounded safety scan. Start Ollama and use its delete API instead; no files were changed." };
            var target = manifests.Where(path => OllamaIdsEqual(BuildOllamaModelId(manifestsRoot, path), modelId)).ToList();
            if (target.Count == 0)
                return new ProviderModelManagementResult { Succeeded = false, Message = "The requested model was not found as an exact manifest in the effective local Ollama store; no files were changed." };
            if (target.Count > 1)
                return new ProviderModelManagementResult { Succeeded = false, Message = "More than one local manifest matches this model identifier. Start Ollama and use its delete API to avoid deleting an ambiguous registry entry; no files were changed." };
            if (!TryReadManifestDigests(target[0], out var targetDigests))
                return new ProviderModelManagementResult { Succeeded = false, Message = "The target Ollama manifest could not be read safely; no files were changed." };

            var retainedDigests = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var retainedReadable = true;
            foreach (var manifest in manifests.Where(path => !PathsEqual(path, target[0])))
            {
                if (!TryReadManifestDigests(manifest, out var digests))
                {
                    retainedReadable = false;
                    break;
                }
                retainedDigests.UnionWith(digests);
            }

            File.Delete(target[0]);
            var deletedBlobs = 0;
            if (retainedReadable)
            {
                foreach (var digest in targetDigests.Where(digest => !retainedDigests.Contains(digest)))
                {
                    var blob = GetOllamaBlobPath(storeRoot, digest);
                    if (!File.Exists(blob)) continue;
                    try { File.Delete(blob); deletedBlobs++; } catch (Exception exception) { logger.LogWarning(exception, "An unreferenced Ollama blob could not be removed after its manifest was deleted; path omitted."); }
                }
            }
            PruneEmptyManifestDirectories(Path.GetDirectoryName(target[0]), manifestsRoot);
            return new ProviderModelManagementResult
            {
                Succeeded = true,
                Message = retainedReadable
                    ? $"Removed the local Ollama manifest and {deletedBlobs} unreferenced blob file(s) from the effective model store."
                    : "Removed the local Ollama manifest. Blob cleanup was skipped because at least one retained manifest could not be read safely."
            };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ProviderRuntimeManagementService.DeleteOllamaModelFromLocalStore failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Compares Ollama identifiers while treating an omitted tag as the provider's conventional latest tag.</summary>
    /// <param name="left">Left value supplied to the provider runtime management operation and used when producing its result.</param>
    /// <param name="right">Right value supplied to the provider runtime management operation and used when producing its result.</param>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    private bool OllamaIdsEqual(string left, string right)
    {
        try
        {
            string Normalize(string value)
            {
                var trimmed = value.Trim();
                var lastSlash = trimmed.LastIndexOf('/');
                var lastColon = trimmed.LastIndexOf(':');
                return lastColon <= lastSlash ? trimmed + ":latest" : trimmed;
            }
            return Normalize(left).Equals(Normalize(right), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception exception)
        {
            logger.LogDebug(exception, "Comparing Ollama model identifiers failed.");
            throw;
        }
    }

    /// <summary>Prunes empty manifest directories without walking above the model store's manifest root.</summary>
    /// <param name="directory">Directory value supplied to the provider runtime management operation and used when producing its result.</param>
    /// <param name="manifestsRoot">Manifests root value supplied to the provider runtime management operation and used when producing its result.</param>
    private void PruneEmptyManifestDirectories(string? directory, string manifestsRoot)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(directory)) return;
            var root = Path.GetFullPath(manifestsRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var current = new DirectoryInfo(directory);
            while (current.Exists && !PathsEqual(current.FullName, root) && current.FullName.StartsWith(root, PathComparison))
            {
                try
                {
                    if (current.EnumerateFileSystemInfos().Any()) break;
                    var parent = current.Parent;
                    current.Delete();
                    if (parent is null) break;
                    current = parent;
                }
                catch (Exception exception)
                {
                    logger.LogDebug(exception, "Pruning an empty Ollama manifest directory stopped safely; directory paths were omitted.");
                    break;
                }
            }
        }
        catch (Exception exception)
        {
            logger.LogDebug(exception, "Pruning empty Ollama manifest directories failed; directory paths were omitted.");
            throw;
        }
    }

    /// <summary>Normalizes provider endpoint text for display without changing provider routing behavior.</summary>
    /// <param name="endpoint">Endpoint value supplied to the provider runtime management operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string NormalizeProviderEndpoint(string? endpoint)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(endpoint)) return string.Empty;
            return Uri.TryCreate(endpoint.Trim(), UriKind.Absolute, out var uri)
                ? uri.ToString().TrimEnd('/')
                : endpoint.Trim();
        }
        catch (Exception exception)
        {
            logger.LogDebug(exception, "Normalizing a provider endpoint for display failed; endpoint values were omitted.");
            throw;
        }
    }

    /// <summary>Populates LM Studio inventory through the documented machine-readable CLI without assuming its on-disk directory layout.</summary>
    /// <param name="snapshot">Snapshot value supplied to the provider runtime management operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task PopulateLmStudioAsync(ProviderRuntimeManagementSnapshot snapshot, CancellationToken cancellationToken)
    {
    try
    {
                snapshot.ModelDirectoryEditable = false;
                snapshot.ModelDirectory = "LM Studio → My Models";
                snapshot.ModelDirectoryGuidance = "Choose the model directory in LM Studio My Models, then refresh here. Guided downloads use that provider's active directory. An absolute file path is shown when the CLI reports one.";
                if (!snapshot.IsLocalHost)
                {
                    snapshot.Status = "Manage model storage in LM Studio on the selected server's host.";
                    return;
                }
                var executable = lmStudioPlatform.ResolveExecutable();
                if (string.IsNullOrWhiteSpace(executable))
                {
                    snapshot.Status = "LM Studio CLI (lms) was not found. Install/enable the LM Studio CLI to use model inventory and lifecycle controls.";
                    return;
                }

                var list = await ExecuteLmStudioRawAsync("List LM Studio downloaded models", ["ls", "--json", "--detailed"], isReadOnly: true, userConfirmed: false, cancellationToken).ConfigureAwait(false);
                if (!list.Succeeded)
                {
                    snapshot.Status = "LM Studio downloaded-model inventory failed; review the shared ASCII console.";
                    return;
                }
                var loadedResult = await ExecuteLmStudioRawAsync("List loaded LM Studio models", ["ps", "--json"], isReadOnly: true, userConfirmed: false, cancellationToken).ConfigureAwait(false);
                var loadedKeys = loadedResult.Succeeded ? ReadLmStudioIdentifiers(loadedResult.StandardOutput) : new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var item in ReadLmStudioDownloadedModels(list.StandardOutput))
                {
                    item.IsLoaded = loadedKeys.Contains(item.ModelId) || (!string.IsNullOrWhiteSpace(item.ProviderPath) && loadedKeys.Contains(item.ProviderPath));
                    item.CanUnload = item.IsLoaded;
                    item.CanDelete = false;
                    snapshot.Models.Add(item);
                }
                var server = await ReadLmStudioServerStatusAsync(cancellationToken).ConfigureAwait(false);
                var selectedPort = new Uri(snapshot.Endpoint).Port;
                var serverSummary = server switch
                {
                    { Running: true, Port: int port } when port == selectedPort => $"LM Studio server verified on port {port}.",
                    { Running: true, Port: int port } => $"LM Studio is listening on port {port}. This profile points to port {selectedPort}. Use the running port or restart with the selected port.",
                    { Running: false } => "The LM Studio HTTP server is stopped. Start it in Developer or restart it here.",
                    _ => "The LM Studio CLI could not verify the HTTP server and port."
                };
                snapshot.Status = $"{serverSummary} {snapshot.Models.Count} downloaded model(s), {snapshot.Models.Count(item => item.IsLoaded)} loaded.";
    }
    catch (Exception exception)
    {
        logger.LogDebug(exception, "Provider/runtime helper ProviderRuntimeManagementService.PopulateLmStudioAsync failed; caller-controlled path/model values were omitted.");
        throw;
    }
}

    /// <summary>Reads the currently loaded Ollama model names from the documented <c>/api/ps</c> endpoint.</summary>
    /// <param name="profile">Profile value supplied to the provider runtime management operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The hash set string produced by the operation.</returns>
    private async Task<HashSet<string>> ReadOllamaLoadedModelsAsync(AiProviderBootstrapProfile profile, CancellationToken cancellationToken)
    {
    try
    {
                var values = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                using var request = new HttpRequestMessage(HttpMethod.Get, BuildProviderUri(profile, "/api/ps"));
                using var response = await SendProviderRequestAsync(request, cancellationToken).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                    return values;
                using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
                if (!document.RootElement.TryGetProperty("models", out var models) || models.ValueKind != JsonValueKind.Array)
                    return values;
                foreach (var item in models.EnumerateArray())
                {
                    var id = GetString(item, "name", "model");
                    if (!string.IsNullOrWhiteSpace(id))
                        values.Add(id);
                }
                return values;
    }
    catch (Exception exception)
    {
        logger.LogDebug(exception, "Provider/runtime helper ProviderRuntimeManagementService.ReadOllamaLoadedModelsAsync failed; caller-controlled path/model values were omitted.");
        throw;
    }
}

    /// <summary>Returns model entries from LM Studio JSON in either array or object-wrapped shapes.</summary>
    /// <param name="json">Json value supplied to the provider runtime management operation and used when producing its result.</param>
    /// <returns>The collection produced by the operation.</returns>
    private List<ProviderManagedModelInfo> ReadLmStudioDownloadedModels(string json)
    {
    try
    {
                var values = new List<ProviderManagedModelInfo>();
                if (string.IsNullOrWhiteSpace(json))
                    return values;
                using var document = JsonDocument.Parse(json);
                foreach (var item in EnumerateModelObjects(document.RootElement))
                {
                    var id = GetString(item, "modelKey", "model_key", "identifier", "key");
                    if (string.IsNullOrWhiteSpace(id))
                        continue;
                    var reportedPath = GetString(item, "path");
                    values.Add(new ProviderManagedModelInfo
                    {
                        ModelId = id,
                        DisplayName = GetString(item, "displayName", "display_name") is { Length: > 0 } name ? name : id,
                        ProviderPath = reportedPath,
                        StorageRoot = Path.IsPathFullyQualified(reportedPath) && File.Exists(reportedPath)
                            ? Path.GetDirectoryName(reportedPath) ?? string.Empty : string.Empty,
                        SizeBytes = GetInt64(item, "sizeBytes", "size_bytes", "size"),
                        ParameterSize = GetString(item, "paramsString", "params_string", "params"),
                        Quantization = GetString(item, "quantization", "quantizationName", "quantName"),
                        Architecture = GetString(item, "architecture"),
                        MaxContextLengthTokens = GetInt32(item, "maxContextLength", "max_context_length"),
                        CanDelete = false
                    });
                }
                return values
                    .GroupBy(item => item.ModelId, StringComparer.OrdinalIgnoreCase)
                    .Select(group => group.First())
                    .OrderByDescending(item => item.SizeBytes ?? 0)
                    .ThenBy(item => item.DisplayName, StringComparer.OrdinalIgnoreCase)
                    .ToList();
    }
    catch (Exception exception)
    {
        logger.LogDebug(exception, "Provider/runtime helper ProviderRuntimeManagementService.ReadLmStudioDownloadedModels failed; caller-controlled path/model values were omitted.");
        throw;
    }
}

    /// <summary>Returns loaded LM Studio identifiers/path keys from machine-readable process output.</summary>
    /// <param name="json">Json value supplied to the provider runtime management operation and used when producing its result.</param>
    /// <returns>The hash set string produced by the operation.</returns>
    private HashSet<string> ReadLmStudioIdentifiers(string json)
    {
    try
    {
                var values = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (string.IsNullOrWhiteSpace(json))
                    return values;
                using var document = JsonDocument.Parse(json);
                foreach (var item in EnumerateModelObjects(document.RootElement))
                {
                    foreach (var property in new[] { "identifier", "modelKey", "model_key", "path", "key" })
                    {
                        var value = GetString(item, property);
                        if (!string.IsNullOrWhiteSpace(value))
                            values.Add(value);
                    }
                }
                return values;
    }
    catch (Exception exception)
    {
        logger.LogDebug(exception, "Provider/runtime helper ProviderRuntimeManagementService.ReadLmStudioIdentifiers failed; caller-controlled path/model values were omitted.");
        throw;
    }
}

    /// <summary>Collects model-shaped objects from direct arrays or common object wrappers without binding to an undocumented LM Studio JSON wrapper.</summary>
    /// <param name="root">Root JSON value whose direct or wrapped arrays may contain model objects.</param>
    /// <returns>A materialized list of model objects that remains valid for the lifetime of the owning JSON document.</returns>
    private IReadOnlyList<JsonElement> EnumerateModelObjects(JsonElement root)
    {
        try
        {
            var items = new List<JsonElement>();
            if (root.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in root.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.Object)
                        items.Add(item);
                }
                return items;
            }

            if (root.ValueKind != JsonValueKind.Object)
                return items;

            foreach (var property in root.EnumerateObject())
            {
                if (property.Value.ValueKind != JsonValueKind.Array)
                    continue;
                foreach (var item in property.Value.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.Object)
                        items.Add(item);
                }
            }
            return items;
        }
        catch (Exception exception)
        {
            logger.LogDebug(exception, "Provider/runtime helper ProviderRuntimeManagementService.EnumerateModelObjects failed while reading provider model inventory JSON.");
            throw;
        }
    }

    /// <summary>Builds the documented LM Studio load command without shell string interpolation.</summary>
    /// <param name="modelId">Identifier of the model to use for this operation.</param>
    /// <param name="options">Options containing the caller-supplied values that control this operation.</param>
    /// <param name="estimateOnly">Value indicating whether estimate only should apply to this operation.</param>
    /// <returns>The collection produced by the operation.</returns>
    private List<string> BuildLmStudioLoadArguments(string modelId, LmStudioRuntimeManagementOptions options, bool estimateOnly)
    {
    try
    {
                var args = new List<string> { "load", modelId.Trim() };
                if (estimateOnly)
                    args.Add("--estimate-only");
                if (options.ContextLengthTokens > 0)
                {
                    args.Add("--context-length");
                    args.Add(options.ContextLengthTokens.ToString(System.Globalization.CultureInfo.InvariantCulture));
                }
                var gpu = NormalizeGpuOffload(options.GpuOffload);
                if (!gpu.Equals("auto", StringComparison.OrdinalIgnoreCase))
                {
                    args.Add("--gpu");
                    args.Add(gpu);
                }
                if (options.TtlSeconds > 0 && !estimateOnly)
                {
                    args.Add("--ttl");
                    args.Add(options.TtlSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture));
                }
                return args;
    }
    catch (Exception exception)
    {
        logger.LogDebug(exception, "Provider/runtime helper ProviderRuntimeManagementService.BuildLmStudioLoadArguments failed; caller-controlled path/model values were omitted.");
        throw;
    }
}

    /// <summary>Executes one direct LM Studio CLI operation and converts it to a bounded UI result.</summary>
    /// <param name="displayName">Display name value supplied to the provider runtime management operation and used when producing its result.</param>
    /// <param name="arguments">Arguments value supplied to the provider runtime management operation and used when producing its result.</param>
    /// <param name="isReadOnly">Value indicating whether is read only should apply to this operation.</param>
    /// <param name="userConfirmed">Value indicating whether user confirmed should apply to this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The provider model management result produced by the operation.</returns>
    private async Task<ProviderModelManagementResult> ExecuteLmStudioAsync(string displayName, List<string> arguments, bool isReadOnly, bool userConfirmed, CancellationToken cancellationToken)
    {
    try
    {
                var result = await ExecuteLmStudioRawAsync(displayName, arguments, isReadOnly, userConfirmed, cancellationToken).ConfigureAwait(false);
                var output = string.IsNullOrWhiteSpace(result.StandardOutput) ? result.StandardError : result.StandardOutput;
                return new ProviderModelManagementResult
                {
                    Succeeded = result.Succeeded,
                    Message = string.IsNullOrWhiteSpace(output) ? result.Status : output.Trim()
                };
    }
    catch (Exception exception)
    {
        logger.LogDebug(exception, "Provider/runtime helper ProviderRuntimeManagementService.ExecuteLmStudioAsync failed; caller-controlled path/model values were omitted.");
        throw;
    }
}

    /// <summary>Executes one LM Studio CLI operation through the direct executable mode so model identifiers never become shell syntax.</summary>
    /// <param name="displayName">Display name value supplied to the provider runtime management operation and used when producing its result.</param>
    /// <param name="arguments">Arguments value supplied to the provider runtime management operation and used when producing its result.</param>
    /// <param name="isReadOnly">Value indicating whether is read only should apply to this operation.</param>
    /// <param name="userConfirmed">Value indicating whether user confirmed should apply to this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The local console command result produced by the operation.</returns>
    private async Task<LocalConsoleCommandResult> ExecuteLmStudioRawAsync(string displayName, List<string> arguments, bool isReadOnly, bool userConfirmed, CancellationToken cancellationToken)
    {
    try
    {
                var executable = lmStudioPlatform.ResolveExecutable() ?? throw new FileNotFoundException("LM Studio CLI (lms) was not found in a supported location or PATH.");
                return await console.ExecuteAsync(new LocalConsoleCommandRequest
                {
                    DisplayName = displayName,
                    Shell = LocalConsoleShellKind.Direct,
                    Executable = executable,
                    Arguments = arguments,
                    IsReadOnly = isReadOnly,
                    UserConfirmed = userConfirmed,
                    TimeoutSeconds = isReadOnly ? 60 : 1800
                }, cancellationToken).ConfigureAwait(false);
    }
    catch (Exception exception)
    {
        logger.LogDebug(exception, "Provider/runtime helper ProviderRuntimeManagementService.ExecuteLmStudioRawAsync failed; caller-controlled path/model values were omitted.");
        throw;
    }
}

    /// <summary>Sends one bounded local-provider HTTP request without following a provider-supplied redirect to another host.</summary>
    /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The HTTP response message produced by the operation.</returns>
    private async Task<HttpResponseMessage> SendProviderRequestAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
    try
    {
                var client = httpClientFactory.CreateClient("LocalGPTProviderRuntime");
                return await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
    }
    catch (Exception exception)
    {
        logger.LogDebug(exception, "Provider/runtime helper ProviderRuntimeManagementService.SendProviderRequestAsync failed; caller-controlled path/model values were omitted.");
        throw;
    }
}

    /// <summary>Builds one provider-local API URI from a reviewed absolute profile endpoint.</summary>
    /// <param name="profile">Profile value supplied to the provider runtime management operation and used when producing its result.</param>
    /// <param name="relativePath">Relative path value supplied to the provider runtime management operation and used when producing its result.</param>
    /// <returns>The URI produced by the operation.</returns>
    private Uri BuildProviderUri(AiProviderBootstrapProfile profile, string relativePath)
    {
    try
    {
                if (!Uri.TryCreate(profile.Endpoint, UriKind.Absolute, out var baseUri))
                    throw new InvalidOperationException("The selected provider endpoint is not an absolute URI.");
                if (!baseUri.IsLoopback)
                    throw new InvalidOperationException("Provider model lifecycle management is limited to loopback provider profiles. Configure remote hosts separately.");
                return new Uri(baseUri, relativePath);
    }
    catch (Exception exception)
    {
        logger.LogDebug(exception, "Provider/runtime helper ProviderRuntimeManagementService.BuildProviderUri failed; caller-controlled path/model values were omitted.");
        throw;
    }
}

    /// <summary>
    /// Performs from response as part of the provider runtime management service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="response">Response value supplied to the provider runtime management operation and used when producing its result.</param>
    /// <param name="successMessage">Success message value supplied to the provider runtime management operation and used when producing its result.</param>
    /// <returns>The provider model management result produced by the operation.</returns>
    private ProviderModelManagementResult FromResponse(HttpResponseMessage response, string successMessage) {
    try
    {
        return new()
    {
        Succeeded = response.IsSuccessStatusCode,
        Message = response.IsSuccessStatusCode ? successMessage : $"Provider returned HTTP {(int)response.StatusCode} ({response.ReasonPhrase})."
    };
    }
    catch (Exception exception)
    {
        logger.LogDebug(exception, "Provider/runtime helper ProviderRuntimeManagementService.FromResponse failed; caller-controlled path/model values were omitted.");
        throw;
    }
}

    /// <summary>Persists one detached AICore mutation without replacing unrelated top-level configuration sections.</summary>
    /// <param name="mutate">Mutate value supplied to the provider runtime management operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task SaveAiCoreAsync(Action<AICoreOptions> mutate, CancellationToken cancellationToken)
    {
    try
    {
                var current = optionsRoot.CurrentValue;
                var draft = providerRegistry.CreateDetachedDraft(current.AICore);
                mutate(draft);
                await configurationWriter.SaveAsync(new LocalGptConfigurationRoot
                {
                    LoggingCore = current.LoggingCore,
                    PythonCore = current.PythonCore,
                    ConnectionStringsCore = current.ConnectionStringsCore,
                    AICore = draft,
                    LocalGPT = current.LocalGPT
                }, cancellationToken).ConfigureAwait(false);
    }
    catch (Exception exception)
    {
        logger.LogDebug(exception, "Provider/runtime helper ProviderRuntimeManagementService.SaveAiCoreAsync failed; caller-controlled path/model values were omitted.");
        throw;
    }
}

    /// <summary>Normalizes optional provider-storage evidence without creating directories or treating an inaccessible path as a management failure.</summary>
    /// <param name="value">Optional provider/default/environment path.</param>
    /// <returns>An absolute normalized path when it can be resolved, otherwise an empty string.</returns>
    private string NormalizeModelDirectoryEvidence(string? value)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(value))
                return string.Empty;
            var expanded = Environment.ExpandEnvironmentVariables(value.Trim());
            if (expanded.Equals("~", StringComparison.Ordinal) || expanded.StartsWith("~/", StringComparison.Ordinal) || expanded.StartsWith("~\\", StringComparison.Ordinal))
            {
                var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                if (!string.IsNullOrWhiteSpace(home))
                    expanded = expanded.Length == 1 ? home : Path.Combine(home, expanded[2..]);
            }
            return Path.GetFullPath(expanded);
        }
        catch (Exception exception)
        {
            logger.LogDebug(exception, "Normalizing optional provider model-directory evidence failed; path value was omitted.");
            return string.Empty;
        }
    }

    /// <summary>Resolves a documented default model directory through a filesystem symbolic-link chain when the host exposes one.</summary>
    /// <param name="path">Normalized documented default path.</param>
    /// <returns>The final linked directory target, or an empty string when the path is not a resolvable link.</returns>
    private string ResolveDirectoryLinkTarget(string path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path))
                return string.Empty;
            var info = new DirectoryInfo(path);
            if (!info.Exists || string.IsNullOrWhiteSpace(info.LinkTarget))
                return string.Empty;
            return info.ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? string.Empty;
        }
        catch (Exception exception)
        {
            logger.LogDebug(exception, "Resolving the optional provider model-directory link target failed; path value was omitted.");
            return string.Empty;
        }
    }

    /// <summary>Populates disk capacity using the longest mounted-drive path that contains the configured Ollama model directory.</summary>
    /// <param name="snapshot">Snapshot value supplied to the provider runtime management operation and used when producing its result.</param>
    private void PopulateDiskCapacity(ProviderRuntimeManagementSnapshot snapshot)
    {
        try
        {
            var effectiveVolume = snapshot.StorageVolumes.FirstOrDefault(item => item.IsEffectiveModelVolume);
            if (effectiveVolume is not null)
            {
                snapshot.DiskFreeBytes = effectiveVolume.FreeBytes;
                snapshot.DiskTotalBytes = effectiveVolume.TotalBytes;
                return;
            }
            if (!snapshot.ModelDirectoryEditable || string.IsNullOrWhiteSpace(snapshot.ModelDirectory))
                return;
            var root = ResolveStorageRoot(snapshot.ModelDirectory);
            if (string.IsNullOrWhiteSpace(root)) return;
            var drive = DriveInfo.GetDrives().FirstOrDefault(item => item.IsReady && PathsEqual(item.RootDirectory.FullName, root));
            if (drive is null) return;
            snapshot.DiskFreeBytes = drive.AvailableFreeSpace;
            snapshot.DiskTotalBytes = drive.TotalSize;
        }
        catch (Exception exception)
        {
            logger.LogDebug(exception, "Provider/runtime helper ProviderRuntimeManagementService.PopulateDiskCapacity failed; caller-controlled path/model values were omitted.");
        }
    }

    /// <summary>Normalizes one Ollama model directory without moving or deleting provider-owned files.</summary>
    /// <param name="value">Value value supplied to the provider runtime management operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string NormalizeModelDirectory(string value)
    {
    try
    {
                var trimmed = value.Trim();
                if (string.IsNullOrWhiteSpace(trimmed))
                    return string.Empty;
                var expanded = Environment.ExpandEnvironmentVariables(trimmed);
                if (expanded.Equals("~", StringComparison.Ordinal) || expanded.StartsWith("~/", StringComparison.Ordinal) || expanded.StartsWith("~\\", StringComparison.Ordinal))
                {
                    var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                    if (string.IsNullOrWhiteSpace(home))
                        throw new InvalidOperationException("The current user's home directory could not be resolved for the Ollama model store.");
                    expanded = expanded.Length == 1 ? home : Path.Combine(home, expanded[2..]);
                }
                var fullPath = Path.GetFullPath(expanded);
                if (fullPath == Path.GetPathRoot(fullPath))
                    throw new InvalidOperationException("The filesystem root cannot be used as an Ollama model store through LocalGPT.");
                return fullPath;
    }
    catch (Exception exception)
    {
        logger.LogDebug(exception, "Provider/runtime helper ProviderRuntimeManagementService.NormalizeModelDirectory failed; caller-controlled path/model values were omitted.");
        throw;
    }
}

    /// <summary>Synchronizes local Ollama provider bindings when LocalGPT changes the port of the LocalGPT-managed runtime.</summary>
    /// <param name="draft">Detached AI-core draft being persisted.</param>
    /// <param name="previousPort">Previously configured LocalGPT-managed Ollama port.</param>
    /// <param name="options">New reviewed Ollama runtime settings.</param>
    private void SynchronizeLocalOllamaEndpoints(AICoreOptions draft, int previousPort, OllamaRuntimeManagementOptions options)
    {
    try
    {
                var endpoint = BuildLocalClientEndpoint(options.BindAddress, options.Port, openAiCompatible: false);
                if (IsManagedLoopbackEndpoint(draft.OllamaCore?.Uri, previousPort, openAiCompatible: false))
                    draft.OllamaCore!.Uri = endpoint;
                foreach (var item in draft.OllamaCores ?? [])
                    if (IsManagedLoopbackEndpoint(item.Uri, previousPort, openAiCompatible: false))
                        item.Uri = endpoint;
    }
    catch (Exception exception)
    {
        logger.LogDebug(exception, "Provider/runtime helper ProviderRuntimeManagementService.SynchronizeLocalOllamaEndpoints failed; caller-controlled path/model values were omitted.");
        throw;
    }
}

    /// <summary>Synchronizes LM Studio-tagged local OpenAI-compatible bindings when its LocalGPT-managed server port changes.</summary>
    /// <param name="draft">Detached AI-core draft being persisted.</param>
    /// <param name="previousPort">Previously configured LocalGPT-managed LM Studio port.</param>
    /// <param name="options">New reviewed LM Studio runtime settings.</param>
    private void SynchronizeLocalLmStudioEndpoints(AICoreOptions draft, int previousPort, LmStudioRuntimeManagementOptions options)
    {
    try
    {
                var endpoint = BuildLocalClientEndpoint(options.BindAddress, options.Port, openAiCompatible: true);
                bool IsLmStudioBinding(ChatGPTLocalCoreOptions item, int oldPort) =>
                    string.Equals(item.ApiKey, "lm-studio", StringComparison.OrdinalIgnoreCase)
                    || IsManagedLoopbackEndpoint(item.Endpoint, oldPort, openAiCompatible: true);

                if (draft.ChatGPTLocalCore is not null && IsLmStudioBinding(draft.ChatGPTLocalCore, previousPort))
                    draft.ChatGPTLocalCore.Endpoint = endpoint;
                foreach (var item in draft.ChatGPTLocalCores ?? [])
                    if (IsLmStudioBinding(item, previousPort))
                        item.Endpoint = endpoint;
    }
    catch (Exception exception)
    {
        logger.LogDebug(exception, "Provider/runtime helper ProviderRuntimeManagementService.SynchronizeLocalLmStudioEndpoints failed; caller-controlled path/model values were omitted.");
        throw;
    }
}

    /// <summary>Builds the client endpoint LocalGPT should use for a locally managed provider after a bind/port change.</summary>
    /// <param name="bindAddress">Reviewed provider bind address.</param>
    /// <param name="port">Reviewed provider port.</param>
    /// <param name="openAiCompatible">Whether the endpoint requires the OpenAI-compatible <c>/v1</c> suffix.</param>
    /// <returns>The absolute local provider endpoint.</returns>
    private string BuildLocalClientEndpoint(string bindAddress, int port, bool openAiCompatible)
    {
    try
    {
                var host = bindAddress.Equals("0.0.0.0", StringComparison.OrdinalIgnoreCase) ? "127.0.0.1" : bindAddress;
                return $"http://{host}:{port}{(openAiCompatible ? "/v1" : string.Empty)}";
    }
    catch (Exception exception)
    {
        logger.LogDebug(exception, "Provider/runtime helper ProviderRuntimeManagementService.BuildLocalClientEndpoint failed; caller-controlled path/model values were omitted.");
        throw;
    }
}

    /// <summary>Determines whether a configured provider endpoint is the local binding owned by the previous runtime port.</summary>
    /// <param name="value">Configured provider endpoint.</param>
    /// <param name="port">Previously configured runtime port.</param>
    /// <param name="openAiCompatible">Whether an OpenAI-compatible <c>/v1</c> endpoint is expected.</param>
    /// <returns><see langword="true"/> when the endpoint is loopback and matches the previous managed port.</returns>
    private bool IsManagedLoopbackEndpoint(string? value, int port, bool openAiCompatible)
    {
    try
    {
                if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || !uri.IsLoopback || uri.Port != port)
                    return false;
                if (!openAiCompatible)
                    return true;
                return uri.AbsolutePath.TrimEnd('/').Equals("/v1", StringComparison.OrdinalIgnoreCase) || uri.AbsolutePath is "" or "/";
    }
    catch (Exception exception)
    {
        logger.LogDebug(exception, "Provider/runtime helper ProviderRuntimeManagementService.IsManagedLoopbackEndpoint failed; caller-controlled path/model values were omitted.");
        throw;
    }
}

    /// <summary>Normalizes a bind address while rejecting URI/path syntax.</summary>
    /// <param name="value">Value value supplied to the provider runtime management operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string NormalizeBindAddress(string value)
    {
    try
    {
                var trimmed = string.IsNullOrWhiteSpace(value) ? "127.0.0.1" : value.Trim();
                if (trimmed.Equals("localhost", StringComparison.OrdinalIgnoreCase))
                    return "127.0.0.1";
                if (trimmed is "127.0.0.1" or "0.0.0.0")
                    return trimmed;
                throw new InvalidOperationException("LocalGPT-managed provider servers may bind to 127.0.0.1 (this Mac/PC only) or 0.0.0.0 (LAN/all IPv4 interfaces). Configure arbitrary remote hosts as separate provider endpoints instead.");
    }
    catch (Exception exception)
    {
        logger.LogDebug(exception, "Provider/runtime helper ProviderRuntimeManagementService.NormalizeBindAddress failed; caller-controlled path/model values were omitted.");
        throw;
    }
}

    /// <summary>Normalizes an LM Studio GPU-offload setting to the documented value family.</summary>
    /// <param name="value">Value value supplied to the provider runtime management operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string NormalizeGpuOffload(string value)
    {
    try
    {
                var trimmed = string.IsNullOrWhiteSpace(value) ? "auto" : value.Trim().ToLowerInvariant();
                if (trimmed is "auto" or "off" or "max")
                    return trimmed;
                if (double.TryParse(trimmed, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var fraction)
                    && fraction is >= 0 and <= 1)
                    return fraction.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
                throw new InvalidOperationException("LM Studio GPU offload must be auto, off, max, or a value from 0 through 1.");
    }
    catch (Exception exception)
    {
        logger.LogDebug(exception, "Provider/runtime helper ProviderRuntimeManagementService.NormalizeGpuOffload failed; caller-controlled path/model values were omitted.");
        throw;
    }
}

    /// <summary>Validates a provider model key as one non-control argument rather than shell content.</summary>
    /// <param name="modelId">Identifier of the model to use for this operation.</param>
    private void ValidateModelId(string modelId)
    {
    try
    {
                ArgumentException.ThrowIfNullOrWhiteSpace(modelId);
                if (modelId.Length > 512 || modelId.Any(char.IsControl))
                    throw new InvalidDataException("The provider model identifier is not a valid direct-process argument.");
    }
    catch (Exception exception)
    {
        logger.LogDebug(exception, "Provider/runtime helper ProviderRuntimeManagementService.ValidateModelId failed; caller-controlled path/model values were omitted.");
        throw;
    }
}

    /// <summary>Requires explicit human confirmation for consequential lifecycle actions.</summary>
    /// <param name="userConfirmed">Value indicating whether user confirmed should apply to this operation.</param>
    private void RequireConfirmation(bool userConfirmed)
    {
    try
    {
                if (!userConfirmed)
                    throw new InvalidOperationException("This provider lifecycle action requires explicit user confirmation.");
    }
    catch (Exception exception)
    {
        logger.LogDebug(exception, "Provider/runtime helper ProviderRuntimeManagementService.RequireConfirmation failed; caller-controlled path/model values were omitted.");
        throw;
    }
}

    /// <summary>Requires an LM Studio provider profile.</summary>
    /// <param name="profile">Profile value supplied to the provider runtime management operation and used when producing its result.</param>
    private void RequireLmStudio(AiProviderBootstrapProfile profile)
    {
    try
    {
                if (!IsLmStudio(profile) || !Uri.TryCreate(profile.Endpoint, UriKind.Absolute, out var endpoint) || !endpoint.IsLoopback)
                    throw new NotSupportedException("This operation requires a local LM Studio profile. Manage remote LM Studio models on their host.");
    }
    catch (Exception exception)
    {
        logger.LogDebug(exception, "Provider/runtime helper ProviderRuntimeManagementService.RequireLmStudio failed; caller-controlled path/model values were omitted.");
        throw;
    }
}

    /// <summary>
    /// Validates port as part of the provider runtime management service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="port">Port value supplied to the provider runtime management operation and used when producing its result.</param>
    private void ValidatePort(int port)
    {
    try
    {
                if (port is <= 0 or > 65535)
                    throw new ArgumentOutOfRangeException(nameof(port), "Port must be between 1 and 65535.");
    }
    catch (Exception exception)
    {
        logger.LogDebug(exception, "Provider/runtime helper ProviderRuntimeManagementService.ValidatePort failed; caller-controlled path/model values were omitted.");
        throw;
    }
}

    /// <summary>
    /// Validates non negative as part of the provider runtime management service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="value">Value value supplied to the provider runtime management operation and used when producing its result.</param>
    /// <param name="parameterName">Parameter name value supplied to the provider runtime management operation and used when producing its result.</param>
    private void ValidateNonNegative(int value, string parameterName)
    {
    try
    {
                if (value < 0)
                    throw new ArgumentOutOfRangeException(parameterName, "Value cannot be negative.");
    }
    catch (Exception exception)
    {
        logger.LogDebug(exception, "Provider/runtime helper ProviderRuntimeManagementService.ValidateNonNegative failed; caller-controlled path/model values were omitted.");
        throw;
    }
}

    /// <summary>Returns whether one bootstrap profile describes Ollama.</summary>
    /// <param name="profile">Profile value supplied to the provider runtime management operation and used when producing its result.</param>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    private bool IsOllama(AiProviderBootstrapProfile profile) {
    try
    {
        return profile.ProviderKind.Equals(ProviderModelKinds.Ollama, StringComparison.OrdinalIgnoreCase)
        || profile.ProviderKind.Equals("Ollama", StringComparison.OrdinalIgnoreCase)
        || profile.Key.StartsWith("ollama-", StringComparison.OrdinalIgnoreCase);
    }
    catch (Exception exception)
    {
        logger.LogDebug(exception, "Provider/runtime helper ProviderRuntimeManagementService.IsOllama failed; caller-controlled path/model values were omitted.");
        throw;
    }
}

    /// <summary>Returns whether one bootstrap profile describes LM Studio rather than another OpenAI-compatible host.</summary>
    /// <param name="profile">Profile value supplied to the provider runtime management operation and used when producing its result.</param>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    private bool IsLmStudio(AiProviderBootstrapProfile profile) {
    try
    {
        return profile.Key.StartsWith("lmstudio-", StringComparison.OrdinalIgnoreCase);
    }
    catch (Exception exception)
    {
        logger.LogDebug(exception, "Provider/runtime helper ProviderRuntimeManagementService.IsLmStudio failed; caller-controlled path/model values were omitted.");
        throw;
    }
}

    /// <summary>Clones Ollama runtime settings for UI editing.</summary>
    /// <param name="source">Source value supplied to the provider runtime management operation and used when producing its result.</param>
    /// <returns>The Ollama runtime management options produced by the operation.</returns>
    private OllamaRuntimeManagementOptions Clone(OllamaRuntimeManagementOptions? source) {
    try
    {
        return new()
    {
        ModelDirectory = source?.ModelDirectory ?? string.Empty,
        BindAddress = source?.BindAddress ?? "127.0.0.1",
        Port = source?.Port ?? 11434,
        ContextLengthTokens = source?.ContextLengthTokens ?? 0,
        KeepAlive = source?.KeepAlive ?? string.Empty,
        MaxLoadedModels = source?.MaxLoadedModels ?? 0,
        ParallelRequests = source?.ParallelRequests ?? 0,
        MaxQueue = source?.MaxQueue ?? 0,
        DisableCloud = source?.DisableCloud ?? false
    };
    }
    catch (Exception exception)
    {
        logger.LogDebug(exception, "Provider/runtime helper ProviderRuntimeManagementService.Clone failed; caller-controlled path/model values were omitted.");
        throw;
    }
}

    /// <summary>Clones LM Studio runtime settings for UI editing.</summary>
    /// <param name="source">Source value supplied to the provider runtime management operation and used when producing its result.</param>
    /// <returns>The lm studio runtime management options produced by the operation.</returns>
    private LmStudioRuntimeManagementOptions Clone(LmStudioRuntimeManagementOptions? source) {
    try
    {
        return new()
    {
        BindAddress = source?.BindAddress ?? "127.0.0.1",
        Port = source?.Port ?? 1234,
        EnableCors = source?.EnableCors ?? false,
        ContextLengthTokens = source?.ContextLengthTokens ?? 0,
        GpuOffload = source?.GpuOffload ?? "auto",
        TtlSeconds = source?.TtlSeconds ?? 0
    };
    }
    catch (Exception exception)
    {
        logger.LogDebug(exception, "Provider/runtime helper ProviderRuntimeManagementService.Clone failed; caller-controlled path/model values were omitted.");
        throw;
    }
}

    /// <summary>Gets the first string-valued property matching one of the requested JSON names.</summary>
    /// <param name="element">Element value supplied to the provider runtime management operation and used when producing its result.</param>
    /// <param name="names">Names value supplied to the provider runtime management operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string GetString(JsonElement element, params string[] names)
    {
    try
    {
                if (element.ValueKind != JsonValueKind.Object)
                    return string.Empty;
                foreach (var name in names)
                {
                    if (!element.TryGetProperty(name, out var value))
                        continue;
                    if (value.ValueKind == JsonValueKind.String)
                        return value.GetString() ?? string.Empty;
                    if (value.ValueKind is JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False)
                        return value.ToString();
                }
                return string.Empty;
    }
    catch (Exception exception)
    {
        logger.LogDebug(exception, "Provider/runtime helper ProviderRuntimeManagementService.GetString failed; caller-controlled path/model values were omitted.");
        throw;
    }
}

    /// <summary>Gets the first 32-bit integral JSON property matching one of the requested names.</summary>
    /// <param name="element">JSON object containing provider inventory metadata.</param>
    /// <param name="names">Candidate property names ordered by preference.</param>
    /// <returns>The first integral value that fits in a 32-bit integer, or <see langword="null"/> when none is present.</returns>
    private int? GetInt32(JsonElement element, params string[] names)
    {
        try
        {
            if (element.ValueKind != JsonValueKind.Object)
                return null;
            foreach (var name in names)
            {
                if (!element.TryGetProperty(name, out var value))
                    continue;
                if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number))
                    return number;
            }
            return null;
        }
        catch (Exception exception)
        {
            logger.LogDebug(exception, "Provider/runtime helper ProviderRuntimeManagementService.GetInt32 failed; caller-controlled path/model values were omitted.");
            throw;
        }
    }

    /// <summary>Gets the first integral JSON property matching one of the requested names.</summary>
    /// <param name="element">Element value supplied to the provider runtime management operation and used when producing its result.</param>
    /// <param name="names">Names value supplied to the provider runtime management operation and used when producing its result.</param>
    /// <returns>The long produced by the operation.</returns>
    private long? GetInt64(JsonElement element, params string[] names)
    {
    try
    {
                if (element.ValueKind != JsonValueKind.Object)
                    return null;
                foreach (var name in names)
                {
                    if (!element.TryGetProperty(name, out var value))
                        continue;
                    if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number))
                        return number;
                }
                return null;
    }
    catch (Exception exception)
    {
        logger.LogDebug(exception, "Provider/runtime helper ProviderRuntimeManagementService.GetInt64 failed; caller-controlled path/model values were omitted.");
        throw;
    }
}
}
