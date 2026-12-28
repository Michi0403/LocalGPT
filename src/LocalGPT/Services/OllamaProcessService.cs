using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using Microsoft.Extensions.Options;
using LocalGptConfigurationRoot = LocalGPT.BusinessObjects.ConfigurationRoot;

namespace LocalGPT.Services;

/// <summary>Manages the local Ollama listener and verifies the destination of guided model pulls.</summary>
internal sealed class OllamaProcessService(
    IOllamaPlatformService platform,
    IPlatformRuntimeService runtimePlatform,
    OllamaListenerInspector listenerInspector,
    IOptionsMonitor<LocalGptConfigurationRoot> optionsRoot,
    IHttpClientFactory httpClientFactory,
    ILogger<OllamaProcessService> logger) : IOllamaProcessService
{
    private readonly SemaphoreSlim processGate = new(1, 1);
    private ManagedServer? managed;

    private sealed record ManagedServer(int ProcessId, DateTime StartedAt, int Port, string Store);
    private readonly JsonSerializerOptions persistedSettings = new() { PropertyNameCaseInsensitive = true };
    private StringComparison PathComparison => runtimePlatform.ProviderBootstrapToken == "windows"
        ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    public Task<OllamaProcessStatus> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return GetEndpointStatusAsync(GetLocalEndpoint(ReadRuntimeOptions()), cancellationToken);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("OllamaProcessService.GetStatusAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    public async Task<OllamaProcessStatus> GetEndpointStatusAsync(Uri endpoint, CancellationToken cancellationToken = default)
    {
        try
        {
            var status = await InspectAsync(endpoint, inspectStore: true, cancellationToken);
            return status with { ListenerInspectionSucceeded = endpoint.IsLoopback };
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException
            or System.ComponentModel.Win32Exception or TimeoutException)
        {
            logger.LogWarning("Ollama listener inspection did not complete ({ExceptionType}).", exception.GetType().Name);
            return State([], "LocalGPT could not inspect the listening addresses. Refresh the status, or review Ollama Desktop or the system service.");
        }
    }

    public Task<OllamaProcessStatus> StartAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return WithProcessGateAsync(() => StartCoreAsync(ReadRuntimeOptions(), cancellationToken), cancellationToken);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("OllamaProcessService.StartAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    public Task<OllamaProcessStatus> StopAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return WithProcessGateAsync(async () =>
        {
            var endpoint = GetLocalEndpoint(ReadRuntimeOptions());
            return await StopCoreAsync(endpoint, reviewedListener: null, cancellationToken);
        }, cancellationToken);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("OllamaProcessService.StopAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    public Task<OllamaProcessStatus> StopListenerAsync(OllamaProcessInfo reviewedListener, CancellationToken cancellationToken = default)
    {
        try
        {
            return WithProcessGateAsync(async () =>
        {
            var endpoint = GetLocalEndpoint(ReadRuntimeOptions());
            return await StopCoreAsync(endpoint, reviewedListener, cancellationToken);
        }, cancellationToken);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("OllamaProcessService.StopListenerAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    public Task<OllamaProcessStatus> RestartAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return WithProcessGateAsync(() => RestartCoreAsync(ReadRuntimeOptions(), cancellationToken), cancellationToken);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("OllamaProcessService.RestartAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    public Task<OllamaProcessStatus> RestartAsync(OllamaRuntimeManagementOptions savedOptions, CancellationToken cancellationToken = default)
    {
        try
        {
            return WithProcessGateAsync(() => RestartCoreAsync(savedOptions, cancellationToken), cancellationToken);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("OllamaProcessService.RestartAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    public OllamaRuntimeManagementOptions ReadRuntimeOptions()
    {
        try
        {
            var file = LocalGptApplicationDataPaths.ResolveUserPath("appsettings.user.json");
            if (File.Exists(file))
            {
                using var stream = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var document = JsonDocument.Parse(stream, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
                var aiCore = FindProperty(document.RootElement, "AICore");
                var runtime = FindProperty(aiCore, "OllamaRuntime");
                if (runtime.ValueKind == JsonValueKind.Object)
                    return runtime.Deserialize<OllamaRuntimeManagementOptions>(persistedSettings) ?? new();
            }

            return optionsRoot.CurrentValue.AICore?.OllamaRuntime ?? new();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("OllamaProcessService.ReadRuntimeOptions failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private JsonElement FindProperty(JsonElement element, string name)
    {
        try
        {
            if (element.ValueKind == JsonValueKind.Object)
                foreach (var property in element.EnumerateObject())
                    if (property.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                        return property.Value;
            return default;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("OllamaProcessService.FindProperty failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<OllamaProcessStatus> RestartCoreAsync(OllamaRuntimeManagementOptions runtime, CancellationToken cancellationToken)
    {
        try
        {
            var endpoint = GetLocalEndpoint(runtime);
            if (ResolveCli() is null)
                return State([], "Ollama's command-line executable could not be located.");
            await PrepareStoreAsync(runtime, cancellationToken);

            // A changed bind or port must retire the old LocalGPT child before opening the new endpoint.
            var previous = managed;
            var current = await InspectAsync(endpoint, inspectStore: false, cancellationToken);
            if (current.IsRunning && (current.Processes.Count != 1 ||
                !IsManaged(current.Processes[0].ProcessId, endpoint.Port)))
                return RestartBlocked(current);

            if (previous is not null && IsManaged(previous.ProcessId, previous.Port))
            {
                var previousEndpoint = new UriBuilder(Uri.UriSchemeHttp, "127.0.0.1", previous.Port).Uri;
                var stopped = await StopCoreAsync(previousEndpoint, reviewedListener: null, cancellationToken);
                if (!stopped.OperationSucceeded)
                    return stopped;
            }

            return await StartCoreAsync(runtime, cancellationToken);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("OllamaProcessService.RestartCoreAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<OllamaProcessStatus> StartCoreAsync(OllamaRuntimeManagementOptions runtime, CancellationToken cancellationToken)
    {
        try
        {
            var endpoint = GetLocalEndpoint(runtime);
            var current = await InspectAsync(endpoint, inspectStore: true, cancellationToken);
            if (current.IsRunning)
            {
                if (!current.IsResponsive)
                    return RestartBlocked(current);
                var selectedStore = string.IsNullOrWhiteSpace(runtime.ModelDirectory) ? null : NormalizeStore(runtime.ModelDirectory);
                return selectedStore is null || SameStore(selectedStore, current.VerifiedModelDirectory)
                    ? current with { OperationSucceeded = true }
                    : current with { Message = "The listening Ollama server uses another or unverified model directory. Stop the identified listener or quit its desktop/service manager before starting with the selected directory." };
            }

            var executable = ResolveCli();
            if (executable is null)
                return current with { Message = "Ollama's command-line executable could not be located." };

            var store = await PrepareStoreAsync(runtime, cancellationToken);
            var bind = string.IsNullOrWhiteSpace(runtime.BindAddress) ? "127.0.0.1" : runtime.BindAddress.Trim().Trim('[', ']');
            if (bind.Equals("localhost", StringComparison.OrdinalIgnoreCase))
                bind = "127.0.0.1";
            var startInfo = new ProcessStartInfo(executable)
            {
                WorkingDirectory = Path.GetDirectoryName(executable) ?? LocalGptApplicationDataPaths.ResolveProcessWorkingDirectory(),
                UseShellExecute = false,
                CreateNoWindow = true
            };
            startInfo.ArgumentList.Add("serve");
            startInfo.Environment["OLLAMA_MODELS"] = store;
            startInfo.Environment["OLLAMA_HOST"] = new UriBuilder(Uri.UriSchemeHttp, bind, endpoint.Port).Uri.Authority;
            if (runtime.ContextLengthTokens > 0)
                startInfo.Environment["OLLAMA_CONTEXT_LENGTH"] = runtime.ContextLengthTokens.ToString(CultureInfo.InvariantCulture);
            if (!string.IsNullOrWhiteSpace(runtime.KeepAlive))
                startInfo.Environment["OLLAMA_KEEP_ALIVE"] = runtime.KeepAlive.Trim();
            if (runtime.MaxLoadedModels > 0)
                startInfo.Environment["OLLAMA_MAX_LOADED_MODELS"] = runtime.MaxLoadedModels.ToString(CultureInfo.InvariantCulture);
            if (runtime.ParallelRequests > 0)
                startInfo.Environment["OLLAMA_NUM_PARALLEL"] = runtime.ParallelRequests.ToString(CultureInfo.InvariantCulture);
            if (runtime.MaxQueue > 0)
                startInfo.Environment["OLLAMA_MAX_QUEUE"] = runtime.MaxQueue.ToString(CultureInfo.InvariantCulture);
            if (runtime.DisableCloud)
                startInfo.Environment["OLLAMA_NO_CLOUD"] = "1";

            using var server = Process.Start(startInfo) ?? throw new InvalidOperationException("Ollama did not start.");
            managed = new(server.Id, server.StartTime, endpoint.Port, store);
            for (var attempt = 0; attempt < 40 && !server.HasExited; attempt++)
            {
                current = await InspectAsync(endpoint, inspectStore: false, cancellationToken);
                if (current.IsResponsive && current.Processes.Count == 1 && current.Processes[0].ProcessId == server.Id)
                    return current with { OperationSucceeded = true, VerifiedModelDirectory = store, Message = "Ollama started and its listener and model directory were verified." };
                if (current.IsRunning && current.Processes.All(process => process.ProcessId != server.Id))
                    return RestartBlocked(current);
                await Task.Delay(250, cancellationToken);
            }
            var last = await InspectAsync(endpoint, inspectStore: false, cancellationToken);
            return last with { Message = "Ollama did not open the intended endpoint as the expected process. Review the listener status and try again." };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("OllamaProcessService.StartCoreAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<OllamaProcessStatus> StopCoreAsync(Uri endpoint, OllamaProcessInfo? reviewedListener, CancellationToken cancellationToken)
    {
        try
        {
            var listeners = await listenerInspector.FindAsync(endpoint.Port, cancellationToken);
            if (listeners.Count == 0)
                return State([], "No Ollama server is listening on the configured port.") with { OperationSucceeded = true };

            var target = reviewedListener?.ProcessId ?? managed?.ProcessId;
            if (target is not int pid || !listeners.Any(listener => listener.ProcessId == pid) ||
                (reviewedListener is null && !IsManaged(pid, endpoint.Port)) ||
                !TryGetOllamaProcess(pid, out var process))
                return RestartBlocked(State(listeners, "The listening Ollama instance needs review."));
            using (process)
            {
                if (reviewedListener is not null && process.StartTime.ToUniversalTime() != reviewedListener.StartedAtUtc)
                    return State(listeners, "This Ollama process changed since review. Refresh and confirm the current listener.");
                if (runtimePlatform.ProviderBootstrapToken == "windows")
                    process.Kill();
                else
                    await listenerInspector.RunAsync("/bin/kill", ["-TERM", pid.ToString(CultureInfo.InvariantCulture)], cancellationToken);
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(8));
                try
                {
                    await process.WaitForExitAsync(timeout.Token);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    return State(listeners, $"Ollama PID {pid} did not exit. Stop it through Ollama Desktop or its service manager.");
                }
            }

            if (managed?.ProcessId == pid)
                managed = null;

            // Allow wrappers to publish a replacement before treating the port as clear.
            await Task.Delay(650, cancellationToken);
            var remaining = await InspectAsync(endpoint, inspectStore: false, cancellationToken);
            return remaining.IsRunning
                ? remaining with { Message = $"Ollama PID {pid} exited, but a listener remains or respawned. Review the listed endpoints and their owning application or service." }
                : remaining with { OperationSucceeded = true, Message = $"Stopped the Ollama listener (PID {pid})." };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("OllamaProcessService.StopCoreAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private OllamaProcessStatus RestartBlocked(OllamaProcessStatus status)
    {
        try
        {
            return status with
    {
        Message = $"{status.Message} Review the listeners below. Quit Ollama Desktop or stop its service if it is supervising a server. An individually confirmed Ollama listener can also be stopped here."
    };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("OllamaProcessService.RestartBlocked failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<OllamaProcessStatus> InspectAsync(Uri endpoint, bool inspectStore, CancellationToken cancellationToken, bool verifyPull = false)
    {
        if (!endpoint.IsLoopback)
            return State([], "Listener inspection is available only on this computer.");
        var listeners = await listenerInspector.FindAsync(endpoint.Port, cancellationToken);
        var pids = listeners.Select(listener => listener.ProcessId).Distinct().ToArray();
        if (pids.Length == 0)
            return State(listeners, "No Ollama server is listening on the configured port.");
        if (pids.Length > 1)
            return State(listeners, "Multiple or unidentified TCP listener owners share the Ollama port. Resolve the conflict before using this endpoint.");
        // Steam and sandboxed desktop launches can see a listening socket but not its owner's descriptors.
        // An inventory proves reachability only. Never infer a PID or writable store from its response.
        if (pids[0] is null && runtimePlatform.ProviderBootstrapToken == "linux")
        {
            using var probeDeadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            probeDeadline.CancelAfter(TimeSpan.FromSeconds(2));
            try
            {
                using var probe = httpClientFactory.CreateClient("LocalGPTOllamaLoopback");
                probe.MaxResponseContentBufferSize = 4 * 1024 * 1024;
                var inventory = await ReadInventoryAsync(probe, endpoint, probeDeadline.Token);
                // SteamOS restricts /proc/<pid>/fd even for user services. A pull can be tied to a
                // single same-UID socket plus an existing local manifest. Never grant process rights.
                if (verifyPull && inspectStore && listeners is [{ UserSocket: { } socket }] &&
                    endpoint.Host == "127.0.0.1" && endpoint.Scheme == "http" && endpoint.AbsolutePath == "/" &&
                    endpoint.Query.Length == 0 && endpoint.UserInfo.Length == 0 &&
                    platform.ResolveDefaultModelDirectory() is { } homeStore &&
                    await ReadReportedStoreAsync(probe, endpoint, inventory, probeDeadline.Token).ConfigureAwait(false) is { } reported &&
                    SameStore(homeStore, reported))
                {
                    foreach (var model in inventory.Take(4))
                    {
                        if (await IsModelOnDiskAsync(probe, endpoint, model, homeStore, probeDeadline.Token).ConfigureAwait(false))
                            return State(listeners, "Verified same-user Ollama socket and local model files for download only.")
                                with { IsResponsive = true, VerifiedModelDirectory = homeStore, VerifiedPullSocket = socket };
                    }
                }
                return State(listeners, $"Ollama API reachable ({inventory.Count} models). Linux hides the process owner. Downloads require one same-user socket and verified model files in the default folder. Manage the service externally.")
                    with { IsResponsive = true };
            }
            catch (Exception error) when (error is HttpRequestException or JsonException or InvalidOperationException ||
                error is OperationCanceledException && !cancellationToken.IsCancellationRequested)
            {
                logger.LogDebug("The unidentified Linux listener did not provide an Ollama inventory ({FailureType}).", error.GetType().Name);
            }
        }
        if (pids[0] is not int pid || !TryGetOllamaProcess(pid, out var process))
            return State(listeners, "The configured Ollama port is occupied by an unidentified or non-Ollama process.");
        process.Dispose();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(2));
        try
        {
            using var client = httpClientFactory.CreateClient("LocalGPTOllamaLoopback");
            var models = await ReadInventoryAsync(client, endpoint, timeout.Token);
            var managedStore = IsManaged(pid, endpoint.Port) ? managed?.Store : null;
            var verifiedStore = managedStore is null && inspectStore
                ? await ReadReportedStoreAsync(client, endpoint, models, timeout.Token)
                : managedStore;
            return State(listeners, verifiedStore is null
                ? "Ollama answered at this endpoint. Its live model directory is unverified."
                : "Ollama answered at this endpoint and reported a verifiable model directory.")
                with { IsResponsive = true, VerifiedModelDirectory = verifiedStore };
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException ||
            exception is OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            logger.LogDebug("Ollama listener did not return a valid, timely inventory.");
            return State(listeners, "An Ollama listener exists, but the configured endpoint did not return a valid inventory.");
        }
    }

    public async Task<LocalConsoleCommandResult> PullAsync(Uri endpoint, string modelId, CancellationToken cancellationToken = default)
    {
        if (endpoint.IsLoopback)
            await processGate.WaitAsync(cancellationToken);
        try
        {
            return await PullCoreAsync(endpoint, modelId, cancellationToken);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return PullResult(false, "Ollama did not finish the pull or verification in time.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or TimeoutException or HttpRequestException or JsonException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            logger.LogDebug("An Ollama pull or storage check failed with {FailureType}.", exception.GetType().Name);
            return PullResult(false, "Ollama could not complete the pull or verify local storage. Check the listener and model folder in Install and retry.");
        }
        finally
        {
            if (endpoint.IsLoopback)
                processGate.Release();
        }
    }

    private async Task<LocalConsoleCommandResult> PullCoreAsync(Uri endpoint, string modelId, CancellationToken cancellationToken)
    {
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(TimeSpan.FromHours(4));
            var token = deadline.Token;
            using var client = httpClientFactory.CreateClient(endpoint.IsLoopback ? "LocalGPTOllamaLoopback" : "LocalGPTOllamaPull");
            OllamaProcessStatus? before = null;
            string? verifiedStore = null;
            if (endpoint.IsLoopback)
            {
                var configured = ReadRuntimeOptions();
                before = await InspectAsync(endpoint, inspectStore: true, token, verifyPull: true);
                if (!before.IsResponsive || (before.Processes.Count != 1 && before.VerifiedPullSocket is null))
                    return PullResult(false, before.Message);
                verifiedStore = before.VerifiedModelDirectory;
                if (!string.IsNullOrWhiteSpace(configured.ModelDirectory) && endpoint.Port == configured.Port)
                {
                    var selected = NormalizeStore(configured.ModelDirectory);
                    if (!SameStore(selected, verifiedStore))
                        return PullResult(false, "The selected Ollama directory could not be verified on this listener. Start Ollama from Install with the selected directory or verify the directory in the provider before pulling.");
                }
                if (verifiedStore is null)
                    return PullResult(false, "The live Ollama model directory is unknown. Start Ollama from Install or verify the store using an existing model before pulling.");
                VerifyWritableStore(verifiedStore, create: false);
            }

            var beforeInventory = await ReadInventoryAsync(client, endpoint, token);
            if (beforeInventory.Any(model => SameModel(model, modelId)) &&
                (verifiedStore is null || await IsModelOnDiskAsync(client, endpoint, modelId, verifiedStore, token)))
                return PullResult(true, "The model already appears in this Ollama inventory and was reused.");

            using var response = await client.PostAsJsonAsync(Route(endpoint, "api/pull"), new { model = modelId, stream = false }, token);
            if (!response.IsSuccessStatusCode)
            {
                if (response.StatusCode == System.Net.HttpStatusCode.PreconditionFailed)
                    return PullResult(false, "This model requires a newer version of Ollama. Update Ollama from Install, then retry the pull.");
                return PullResult(false, $"Ollama returned HTTP {(int)response.StatusCode} during the pull.");
            }
            using var completion = await response.Content.ReadFromJsonAsync<JsonDocument>(cancellationToken: token);
            if (completion is null || !completion.RootElement.TryGetProperty("status", out var status) || status.GetString() != "success")
                return PullResult(false, "Ollama did not report a completed model pull.");

            if (before is not null)
            {
                var after = await InspectAsync(endpoint, inspectStore: true, token, verifyPull: true);
                if (!after.IsResponsive || before.VerifiedPullSocket != after.VerifiedPullSocket ||
                    !before.Processes.Select(process => (process.ProcessId, process.StartedAtUtc, process.ListeningAddresses))
                        .SequenceEqual(after.Processes.Select(process => (process.ProcessId, process.StartedAtUtc, process.ListeningAddresses))) ||
                    !SameStore(verifiedStore!, after.VerifiedModelDirectory))
                    return PullResult(false, "The Ollama listener or its model directory changed during the pull.");
            }
            var inventory = await ReadInventoryAsync(client, endpoint, token);
            if (!inventory.Any(model => SameModel(model, modelId)) ||
                verifiedStore is not null && !await IsModelOnDiskAsync(client, endpoint, modelId, verifiedStore, token))
                return PullResult(false, "Ollama reported success, but the model could not be verified in the selected inventory and store.");
            return PullResult(true, verifiedStore is null ? "Model verified in the selected Ollama inventory."
                : $"Model verified on disk in {verifiedStore} and in the selected Ollama inventory.");
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("OllamaProcessService.PullCoreAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<List<string>> ReadInventoryAsync(HttpClient client, Uri endpoint, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await client.GetAsync(Route(endpoint, "api/tags"), cancellationToken);
            response.EnsureSuccessStatusCode();
            using var document = await response.Content.ReadFromJsonAsync<JsonDocument>(cancellationToken: cancellationToken);
            if (document is null || !document.RootElement.TryGetProperty("models", out var models) || models.ValueKind != JsonValueKind.Array)
                throw new JsonException("Ollama inventory must contain a models array.");
            return models.EnumerateArray().Select(item => FindProperty(item, "name"))
                .Where(name => name.ValueKind == JsonValueKind.String).Select(name => name.GetString()!).ToList();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("OllamaProcessService.ReadInventoryAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<string?> ReadReportedStoreAsync(HttpClient client, Uri endpoint, List<string> inventory, CancellationToken cancellationToken)
    {
        try
        {
            foreach (var model in inventory.Take(4))
            {
                var blob = await ReadReportedBlobAsync(client, endpoint, model, cancellationToken);
                if (blob is not null && File.Exists(blob))
                    return Path.GetDirectoryName(Path.GetDirectoryName(blob));
            }
            return null;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("OllamaProcessService.ReadReportedStoreAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<string?> ReadReportedBlobAsync(HttpClient client, Uri endpoint, string modelId, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await client.PostAsJsonAsync(Route(endpoint, "api/show"), new { model = modelId }, cancellationToken);
            if (!response.IsSuccessStatusCode)
                return null;
            using var document = await response.Content.ReadFromJsonAsync<JsonDocument>(cancellationToken: cancellationToken);
            var modelfile = document is null ? default : FindProperty(document.RootElement, "modelfile");
            if (modelfile.ValueKind != JsonValueKind.String)
                return null;
            var from = modelfile.GetString()?.Split('\n').FirstOrDefault(line => line.StartsWith("FROM ", StringComparison.Ordinal));
            if (from is null)
                return null;
            var blob = from[5..].Trim().Trim('"');
            if (!Path.IsPathFullyQualified(blob) || !Path.GetFileName(blob).StartsWith("sha256-", StringComparison.Ordinal)
                || !string.Equals(Path.GetFileName(Path.GetDirectoryName(blob)), "blobs", PathComparison))
                return null;
            return blob;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("OllamaProcessService.ReadReportedBlobAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<bool> IsModelOnDiskAsync(HttpClient client, Uri endpoint, string modelId, string store, CancellationToken cancellationToken)
    {
        try
        {
            var blob = await ReadReportedBlobAsync(client, endpoint, modelId, cancellationToken);
            if (blob is null || !File.Exists(blob) || !SameStore(store, Path.GetDirectoryName(Path.GetDirectoryName(blob))))
                return false;
            var id = modelId.Trim();
            var slash = id.LastIndexOf('/');
            var colon = id.LastIndexOf(':');
            var model = colon > slash ? id[..colon] : id;
            var tag = colon > slash ? id[(colon + 1)..] : "latest";
            var parts = model.Split('/');
            if (parts.Length is < 1 or > 3 || parts.Any(part => part is "" or "." or ".." || part.Contains('\\'))
                || tag is "" or "." or ".." || tag.Contains('\\'))
                return false;
            var registry = parts.Length == 3 ? parts[0] : "registry.ollama.ai";
            var modelNamespace = parts.Length > 1 ? parts[^2] : "library";
            var manifestPath = Path.Combine(store, "manifests", registry, modelNamespace, parts[^1], tag);
            if (!File.Exists(manifestPath))
                return false;

            await using var manifestFile = File.OpenRead(manifestPath);
            using var manifest = await JsonDocument.ParseAsync(manifestFile, cancellationToken: cancellationToken);
            var config = FindProperty(manifest.RootElement, "config");
            var layers = FindProperty(manifest.RootElement, "layers");
            if (config.ValueKind != JsonValueKind.Object || layers.ValueKind != JsonValueKind.Array)
                return false;
            return layers.EnumerateArray().Prepend(config).All(entry =>
            {
                var digest = FindProperty(entry, "digest");
                var size = FindProperty(entry, "size");
                if (digest.ValueKind != JsonValueKind.String || size.ValueKind != JsonValueKind.Number || !size.TryGetInt64(out var bytes))
                    return false;
                var hash = digest.GetString()!;
                if (hash.Length != 71 || !hash.StartsWith("sha256:", StringComparison.Ordinal) || hash[7..].Any(character => !Uri.IsHexDigit(character)))
                    return false;
                var file = new FileInfo(Path.Combine(store, "blobs", $"sha256-{hash[7..]}"));
                return file.Exists && file.Length == bytes;
            });
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("OllamaProcessService.IsModelOnDiskAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<string> PrepareStoreAsync(OllamaRuntimeManagementOptions runtime, CancellationToken cancellationToken)
    {
        try
        {
            var path = runtime.ModelDirectory;
            if (string.IsNullOrWhiteSpace(path) && runtimePlatform.ProviderBootstrapToken == "windows")
                path = Environment.GetEnvironmentVariable("OLLAMA_MODELS", EnvironmentVariableTarget.User);
            if (string.IsNullOrWhiteSpace(path) && runtimePlatform.ProviderBootstrapToken == "macos")
            {
                try
                {
                    var (_, output) = await listenerInspector.RunAsync("/bin/launchctl", ["getenv", "OLLAMA_MODELS"], cancellationToken, emptyExitIsSuccess: true);
                    path = output.TrimEnd('\r', '\n');
                }
                catch (InvalidOperationException)
                {
                    logger.LogDebug("Ollama desktop model-directory configuration could not be read from launchctl.");
                }
            }
            if (string.IsNullOrWhiteSpace(path))
                path = Environment.GetEnvironmentVariable("OLLAMA_MODELS");
            if (string.IsNullOrWhiteSpace(path))
                path = platform.ResolveDefaultModelDirectory();
            var store = NormalizeStore(path ?? throw new InvalidOperationException("Ollama's model directory could not be resolved."));
            VerifyWritableStore(store, create: true);
            return store;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("OllamaProcessService.PrepareStoreAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    public string NormalizeStore(string value)
    {
        try
        {
            var path = Environment.ExpandEnvironmentVariables(value.Trim());
            if (path == "~" || path.StartsWith("~/", StringComparison.Ordinal) || path.StartsWith("~\\", StringComparison.Ordinal))
            {
                var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                path = path.Length == 1 ? home : Path.Combine(home, path[2..]);
            }
            if (!Path.IsPathFullyQualified(path))
                throw new InvalidOperationException("Choose an absolute Ollama model-directory path.");
            path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
            if (path == Path.GetPathRoot(path))
                throw new InvalidOperationException("Choose a model directory below a drive or volume root.");
            return path;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("OllamaProcessService.NormalizeStore failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    public void VerifyWritableStore(string path, bool create)
    {
        try
        {
            if (runtimePlatform.ProviderBootstrapToken == "macos" && path.StartsWith("/Volumes/", StringComparison.Ordinal))
            {
                var volume = $"/Volumes/{path[9..].Split('/')[0]}";
                if (!DriveInfo.GetDrives().Any(drive => SameStore(volume, drive.Name) && drive.IsReady))
                    throw new IOException("The selected Ollama volume is not mounted. Reconnect it before applying settings or downloading.");
            }
            if (!Directory.Exists(path))
            {
                var parent = Path.GetDirectoryName(path);
                if (!create || parent is null || !Directory.Exists(parent))
                {
                    // Ollama's standard first-run folder can be initialized under the existing user profile.
                    var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                    if (!create || !SameStore(path, Path.Combine(home, ".ollama", "models")) || !Directory.Exists(home))
                        throw new DirectoryNotFoundException("The selected Ollama directory or its parent is unavailable. Reconnect the drive or create the parent directory.");
                }
                Directory.CreateDirectory(path);
            }
            using var probe = new FileStream(Path.Combine(path, $".localgpt-write-{Guid.NewGuid():N}"),
                FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
            probe.WriteByte(1);
            probe.Flush(flushToDisk: true);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("OllamaProcessService.VerifyWritableStore failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool SameStore(string left, string? right)
    {
        try
        {
            return right is not null &&
        string.Equals(PhysicalPath(left), PhysicalPath(right), PathComparison);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("OllamaProcessService.SameStore failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private string PhysicalPath(string path)
    {
        try
        {
            var directory = new DirectoryInfo(path);
            if (directory.Exists && directory.ResolveLinkTarget(returnFinalTarget: true) is { } target)
                return Path.TrimEndingDirectorySeparator(target.FullName);
            return directory.Parent is { } parent
                ? Path.Combine(PhysicalPath(parent.FullName), directory.Name)
                : Path.TrimEndingDirectorySeparator(directory.FullName);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("OllamaProcessService.PhysicalPath failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool SameModel(string left, string right)
    {
        try
        {
            string Canonical(string id)
            {
                if (id.StartsWith("registry.ollama.ai/", StringComparison.OrdinalIgnoreCase))
                    id = id["registry.ollama.ai/".Length..];
                if (id.StartsWith("library/", StringComparison.OrdinalIgnoreCase))
                    id = id["library/".Length..];
                return id.LastIndexOf(':') > id.LastIndexOf('/') ? id : $"{id}:latest";
            }
            return Canonical(left).Equals(Canonical(right), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("OllamaProcessService.SameModel failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    public Uri GetLocalEndpoint(OllamaRuntimeManagementOptions runtime)
    {
        try
        {
            var bind = runtime.BindAddress?.Trim().Trim('[', ']');
            var host = bind == "::" || bind == "::1" ? "::1" : "127.0.0.1";
            var port = runtime.Port is > 0 and <= 65535 ? runtime.Port : 11434;
            return new UriBuilder(Uri.UriSchemeHttp, host, port).Uri;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("OllamaProcessService.GetLocalEndpoint failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private Uri Route(Uri endpoint, string route)
    {
        try
        {
            return new UriBuilder(endpoint)
    {
        Path = $"{endpoint.AbsolutePath.TrimEnd('/')}/{route}",
        Query = string.Empty,
        Fragment = string.Empty
    }.Uri;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("OllamaProcessService.Route failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private LocalConsoleCommandResult PullResult(bool okay, string message)
    {
        try
        {
            return new()
    {
        OperationId = Guid.NewGuid(),
        Succeeded = okay,
        ExitCode = okay ? 0 : null,
        Shell = "Ollama API",
        Status = message,
        StandardOutput = okay ? message : string.Empty,
        StandardError = okay ? string.Empty : message
    };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("OllamaProcessService.PullResult failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool IsManaged(int pid, int port)
    {
        try
        {
            var expected = managed;
            if (expected?.ProcessId != pid || expected.Port != port || !TryGetOllamaProcess(pid, out var process))
                return false;
            using (process)
                return !process.HasExited && process.StartTime == expected.StartedAt;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("OllamaProcessService.IsManaged failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool TryGetOllamaProcess(int pid, out Process process)
    {
        try
        {
            process = null!;
            try
            {
                var candidate = Process.GetProcessById(pid);
                if (!candidate.HasExited && candidate.ProcessName.Equals("ollama", StringComparison.OrdinalIgnoreCase))
                {
                    process = candidate;
                    return true;
                }
                candidate.Dispose();
            }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
            return false;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("OllamaProcessService.TryGetOllamaProcess failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private string? ResolveCli()
    {
        try
        {
            return platform.ResolveExecutable() is { } path && !platform.IsGuiExecutable(path) ? path : null;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("OllamaProcessService.ResolveCli failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private OllamaProcessStatus State(IReadOnlyList<OllamaLocalListener> listeners, string message)
    {
        try
        {
            var executable = ResolveCli();
            var processes = new List<OllamaProcessInfo>();
            foreach (var pid in listeners.Where(listener => listener.ProcessId.HasValue).Select(listener => listener.ProcessId!.Value).Distinct())
                if (TryGetOllamaProcess(pid, out var process))
                {
                    using (process)
                        processes.Add(new(pid, process.ProcessName, null)
                        {
                            StartedAtUtc = process.StartTime.ToUniversalTime(),
                            ListeningAddresses = string.Join(", ", listeners.Where(listener => listener.ProcessId == pid).Select(listener => listener.Address)),
                            IsManaged = managed?.ProcessId == pid && managed.StartedAt == process.StartTime
                        });
                }
            return new(executable is not null, listeners.Count > 0, executable, processes,
                string.Join(", ", listeners.OrderBy(listener => listener.Address, StringComparer.Ordinal)), message);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("OllamaProcessService.State failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<OllamaProcessStatus> WithProcessGateAsync(Func<Task<OllamaProcessStatus>> action, CancellationToken cancellationToken)
    {
        await processGate.WaitAsync(cancellationToken);
        try
        {
            return await action();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning("The Ollama lifecycle operation could not complete ({ExceptionType}).", exception.GetType().Name);
            return State([], exception.Message);
        }
        finally
        {
            processGate.Release();
        }
    }
}
