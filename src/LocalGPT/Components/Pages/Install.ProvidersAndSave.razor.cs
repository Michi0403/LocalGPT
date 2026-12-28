using System.Net.Http;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.Web.Virtualization;
using Microsoft.JSInterop;
using static Microsoft.AspNetCore.Components.Web.RenderMode;
using LocalGPT;
using LocalGPT.Components;
using LocalGPT.Components.Layout;
using LocalGPT.BusinessObjects;
using LocalGPT.Services;
using DevExpress.Blazor;
using DevExpress.Blazor.Office;
using DevExpress.Blazor.RichEdit;
using DevExpress.Blazor.PivotTable;
using LocalGPT.Interfaces;
using Microsoft.Extensions.Options;
using DevExpress.AIIntegration.Blazor.Chat;
using Microsoft.Extensions.AI;
using Markdig;
using System.Dynamic;
using System.Globalization;
using LocalGPT.Components.Shared;
using Microsoft.AspNetCore.Components;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using LocalGPT.BusinessObjects.Enums;

namespace LocalGPT.Components.Pages
{
    /// <summary>
    /// Renders the install Razor component and coordinates the component-local state, commands, and presentation behavior used by the surrounding LocalGPT interface.
    /// </summary>
    public partial class Install
    {
    /// <summary>
    /// Refreshes Ollama process status for <see cref="Install"/>, keeping the operation consistent with the state and invariants of the surrounding install workflow.
    /// </summary>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task RefreshOllamaProcessStatusAsync()
    {
        try
        {
            IsOllamaProcessBusy = true;
            pendingOllamaStop = null;
            OllamaProcessStatus = await OllamaProcesses.GetStatusAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Could not refresh Ollama process status; executable paths were omitted from logs.");
            OllamaProcessStatus = OllamaProcessStatus with { Message = $"Ollama process status failed: {ex.Message}" };
        }
        finally
        {
            IsOllamaProcessBusy = false;
            await InvokeAsync(StateHasChanged).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Starts Ollama for <see cref="Install"/>, keeping the operation consistent with the state and invariants of the surrounding install workflow.
    /// </summary>
    /// <returns>A task that completes when the operation has finished.</returns>
    private Task StartOllamaAsync()
    {
        try
        {
            return RunOllamaProcessActionAsync(
        cancellationToken => OllamaProcesses.StartAsync(cancellationToken),
        "Start Ollama");
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method Install.ProvidersAndSave.StartOllamaAsync failed.");
            throw;
        }
    }

    /// <summary>
    /// Stops Ollama for <see cref="Install"/>, keeping the operation consistent with the state and invariants of the surrounding install workflow.
    /// </summary>
    /// <returns>A task that completes when the operation has finished.</returns>
    private Task StopOllamaAsync()
    {
        try
        {
            return RunOllamaProcessActionAsync(
        cancellationToken => OllamaProcesses.StopAsync(cancellationToken),
        "Stop Ollama");
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method Install.ProvidersAndSave.StopOllamaAsync failed.");
            throw;
        }
    }

    /// <summary>
    /// Performs restart Ollama for <see cref="Install"/>, keeping the operation consistent with the state and invariants of the surrounding install workflow.
    /// </summary>
    /// <returns>A task that completes when the operation has finished.</returns>
    private Task RestartOllamaAsync()
    {
        try
        {
            return RunOllamaProcessActionAsync(
        cancellationToken => OllamaProcesses.RestartAsync(cancellationToken),
        "Restart Ollama");
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method Install.ProvidersAndSave.RestartOllamaAsync failed.");
            throw;
        }
    }

    private OllamaProcessInfo? pendingOllamaStop;

    private Task ConfirmOllamaListenerStopAsync(OllamaProcessInfo listener)
    {
        try
        {
            if (pendingOllamaStop != listener)
                return Task.CompletedTask;
            pendingOllamaStop = null;
            return RunOllamaProcessActionAsync(
                cancellationToken => OllamaProcesses.StopListenerAsync(listener, cancellationToken),
                $"Stop Ollama PID {listener.ProcessId}");
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("Install.ConfirmOllamaListenerStopAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Runs an Ollama action and refreshes the visible process and provider status.</summary>
    /// <param name="action">The selected Ollama process operation.</param>
    /// <param name="operation">The operation label shown in the activity log and notifications.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task RunOllamaProcessActionAsync(
        Func<CancellationToken, Task<OllamaProcessStatus>> action,
        string operation)
    {
        try
        {
            IsOllamaProcessBusy = true;
            await InvokeAsync(StateHasChanged).ConfigureAwait(false);
            OllamaProcessStatus = await action(default).ConfigureAwait(false);
            await Append($"{operation}: {OllamaProcessStatus.Message}").ConfigureAwait(false);

            if (OllamaProcessStatus.OperationSucceeded)
                Notifier.ShowSuccess(toastName, OllamaProcessStatus.Message, operation);
            else
                Notifier.ShowWarning(toastName, OllamaProcessStatus.Message, operation);

            if (ApplicationPathLayout?.Platform == "linux")
                await RefreshOllamaProcessStatusAsync().ConfigureAwait(false);
            await RefreshConnectivityStatusAsync(showToast: false).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Ollama process operation {Operation} failed; executable paths were omitted from logs.", operation);
            Notifier.ShowError(toastName, "The Ollama process operation failed. Review LocalGPT logs.", operation);
        }
        finally
        {
            IsOllamaProcessBusy = false;
            await InvokeAsync(StateHasChanged).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Discovers local AI hosts for <see cref="Install"/>, keeping the operation consistent with the state and invariants of the surrounding install workflow.
    /// </summary>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task DiscoverLocalAiHosts()
    {
        try
        {
            IsDiscovering = true;
            await Append("Scanning configured providers plus standard localhost discovery endpoints...").ConfigureAwait(false);

            DiscoveredHosts = await Probe.DiscoverLocalHostsAsync(default).ConfigureAwait(false);

            var reachable = DiscoveredHosts.Count(h => h.IsReachable);
            var models = DiscoveredHosts.Sum(h => h.Models.Count);

            await Append($"Discovery found {reachable} reachable host(s) and {models} model(s).").ConfigureAwait(false);
            LastConnectivityCheck = DateTimeOffset.Now;
            ConnectivityStatus = BuildConnectivityStatus(reachable, models);

            if (reachable > 0)
                Notifier.ShowSuccess(toastName, $"Found {reachable} reachable AI host(s).", "Discovery Complete");
            else
                Notifier.ShowWarning(toastName, "No configured or standard local AI hosts responded.", "Discovery Complete");
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "DiscoverLocalAiHosts failed: {Message}", ex.Message);
            Notifier.ShowError(toastName, "The operation failed. See local application logs for technical details.", "Operation failed");
            await Append("(Discovery) " + ex.Message).ConfigureAwait(false);
        }
        finally
        {
            IsDiscovering = false;
        }
    }

    /// <summary>
    /// Refreshes connectivity status from button for <see cref="Install"/>, keeping the operation consistent with the state and invariants of the surrounding install workflow.
    /// </summary>
    /// <returns>A task that completes when the operation has finished.</returns>
    private Task RefreshConnectivityStatusFromButton()
    {
        try
        {
            return RefreshConnectivityStatusAsync(showToast: true);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "DiscoverLocalAiHosts failed: {Message}", ex.Message);
            Notifier.ShowError(toastName, "The operation failed. See local application logs for technical details.", "Operation failed");
            return Task.CompletedTask;
        }
    }

    /// <summary>
    /// Refreshes connectivity status for <see cref="Install"/>, keeping the operation consistent with the state and invariants of the surrounding install workflow.
    /// </summary>
    /// <param name="showToast">Value indicating whether show toast should apply to this operation.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task RefreshConnectivityStatusAsync(bool showToast)
    {
        try
        {
            IsConnectivityChecking = true;
            await InvokeAsync(StateHasChanged).ConfigureAwait(false);
            DiscoveredHosts = await Probe.DiscoverLocalHostsAsync(default).ConfigureAwait(false);

            var reachable = DiscoveredHosts.Count(host => host.IsReachable);
            var models = DiscoveredHosts.Sum(host => host.Models.Count);
            LastConnectivityCheck = DateTimeOffset.Now;
            ConnectivityStatus = BuildConnectivityStatus(reachable, models);
            await Append($"Connectivity refresh: {ConnectivityStatus}").ConfigureAwait(false);

            if (!showToast)
                return;

            if (reachable > 0)
                Notifier.ShowSuccess(toastName, ConnectivityStatus, "Connectivity OK");
            else
                Notifier.ShowWarning(toastName, ConnectivityStatus, "Connectivity Warning");
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "RefreshConnectivityStatusAsync failed: {Message}", ex.Message);
            LastConnectivityCheck = DateTimeOffset.Now;
            ConnectivityStatus = "Connectivity check failed: " + ex.Message;
            if (showToast)
                Notifier.ShowError(toastName, "The operation failed. See local application logs for technical details.", "Operation failed");
            await Append("(Connectivity) " + ex.Message).ConfigureAwait(false);
        }
        finally
        {
            IsConnectivityChecking = false;
            await InvokeAsync(StateHasChanged).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Builds connectivity status for <see cref="Install"/>, keeping the operation consistent with the state and invariants of the surrounding install workflow.
    /// </summary>
    /// <param name="reachable">Reachable value supplied to the install operation and used when producing its result.</param>
    /// <param name="models">Models value supplied to the install operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string BuildConnectivityStatus(int reachable, int models)
    {
        try
        {
            if (reachable <= 0)
                return "No configured or standard local Ollama / OpenAI-compatible host is reachable. Verify the endpoint, provider bind address and firewall, then refresh.";

            var hostSummaries = DiscoveredHosts
                .Where(host => host.IsReachable)
                .Select(host => $"{host.Provider} at {host.Endpoint} ({host.Models.Count} model(s))");
            return $"Reachable: {CouncilText.FormatJoinedList(hostSummaries, "; ")}. Total detected models: {models}.";
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "UI operation failed; user and model content were omitted from logs.");
            Notifier.ShowError(toastName, "The operation failed. See local application logs for technical details.", "Operation failed");
            return string.Empty;
        }
    }

    /// <summary>
    /// Performs to provider model for <see cref="Install"/>, keeping the operation consistent with the state and invariants of the surrounding install workflow.
    /// </summary>
    /// <param name="host">Host value supplied to the install operation and used when producing its result.</param>
    /// <param name="model">Model value supplied to the install operation and used when producing its result.</param>
    /// <returns>The provider model reference produced by the operation.</returns>
    private ProviderModelReference ToProviderModel(LocalAiHostDiscoveryResult host, LocalAiModelInfo model)
    {
        try
        {
        var isOllama = host.Provider.Equals("Ollama", StringComparison.OrdinalIgnoreCase);
        var identity = new ProviderModelIdentity();
        var endpoint = isOllama
            ? identity.NormalizeEndpoint(host.Endpoint)
            : identity.NormalizeOpenAiCompatibleEndpoint(host.Endpoint);
        return new ProviderModelReference
        {
            ProviderKind = isOllama ? ProviderModelKinds.Ollama : ProviderModelKinds.OpenAICompatible,
            ProviderName = host.Provider,
            Endpoint = endpoint,
            ModelName = model.Name,
            IsLocal = Uri.TryCreate(endpoint, UriKind.Absolute, out var endpointUri) &&
                (endpointUri.IsLoopback || endpointUri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase)),
            IsReachable = host.IsReachable,
            IsConfigured = isOllama
                ? IsOllamaModelConfigured(endpoint, model.Name)
                : IsOpenAiCompatibleModelConfigured(endpoint, model.Name),
            IsLoaded = model.IsLoaded,
            SupportsBenchmark = host.IsReachable,
            Details = host.Status
        };
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method Install.ProvidersAndSave.ToProviderModel failed.");
            throw;
        }
    }

    /// <summary>
    /// Handles the install benchmark applied async lifecycle or event notification for <see cref="Install"/>, updating the state required by the surrounding workflow.
    /// </summary>
    /// <param name="applied">Applied value supplied to the install operation and used when producing its result.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private Task OnInstallBenchmarkAppliedAsync(ProviderModelBenchmarkAppliedEvent applied)
    {
        try
        {
        ConnectivityStatus = $"Benchmark recommendation applied for {applied.Model.SelectionKey} as preset {applied.Preset.Name}. Save provider settings separately only when you changed the active setup model.";
        Notifier.ShowSuccess(toastName, ConnectivityStatus, "Benchmark settings applied");
        return InvokeAsync(StateHasChanged);
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method Install.ProvidersAndSave.OnInstallBenchmarkAppliedAsync failed.");
            throw;
        }
    }

    /// <summary>
    /// Applies discovered model for <see cref="Install"/>, keeping the operation consistent with the state and invariants of the surrounding install workflow.
    /// </summary>
    /// <param name="host">Host value supplied to the install operation and used when producing its result.</param>
    /// <param name="model">Model value supplied to the install operation and used when producing its result.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task ApplyDiscoveredModel(LocalAiHostDiscoveryResult host, LocalAiModelInfo model)
    {
        try
        {
            if (string.Equals(host.Provider, "Ollama", StringComparison.OrdinalIgnoreCase))
            {
                var binding = UpsertOllamaHostBinding(host.Endpoint, model.Name);
                await Append($"Selected Ollama model {model.Name} at {host.Endpoint} as {(binding.IsPrimary ? "the primary" : "an additional")} endpoint-qualified host binding.").ConfigureAwait(false);
            }
            else
            {
                var binding = UpsertOpenAiCompatibleHostBinding(host.Provider, host.Endpoint, model.Name);
                await Append($"Selected {host.Provider} model {model.Name} at {host.Endpoint} as {(binding.IsPrimary ? "the primary" : "an additional")} endpoint-qualified host binding.").ConfigureAwait(false);
            }

            Notifier.ShowSuccess(toastName, $"{host.Provider}: {model.Name}", "Model Selected");
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "ApplyDiscoveredModel failed: {Message}", ex.Message);
            Notifier.ShowError(toastName, "The operation failed. See local application logs for technical details.", "Operation failed");
            await Append("(Selection) " + ex.Message).ConfigureAwait(false);
        }
    }

    /// <summary>Adds this computer's canonical loopback Ollama endpoint without replacing independently configured remote hosts.</summary>
    /// <returns>A task that completes after the additive host binding is persisted.</returns>
    private async Task RegisterLocalOllamaHostAsync()
    {
        try
        {
            var binding = UpsertOllamaHostBinding("http://127.0.0.1:11434", string.Empty);
            await Save().ConfigureAwait(false);
            await Append($"Saved this computer's Ollama endpoint as {(binding.IsPrimary ? "the primary" : "an additional")} host binding without replacing other configured hosts.").ConfigureAwait(false);
            Notifier.ShowSuccess(toastName, "http://127.0.0.1:11434", "Local Ollama host saved");
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Could not save the local loopback Ollama host binding.");
            Notifier.ShowError(toastName, "The local Ollama host could not be saved. See local application logs for details.", "Save provider failed");
        }
    }

    /// <summary>
    /// Adds open AI compatible host for <see cref="Install"/>, keeping the operation consistent with the state and invariants of the surrounding install workflow.
    /// </summary>
    private void AddOpenAiCompatibleHost()
    {
        try
        {
        Model.ChatGPTLocalCores ??= new List<ChatGPTLocalCoreOptions>();
        Model.ChatGPTLocalCores.Add(new ChatGPTLocalCoreOptions
        {
            Endpoint = "http://127.0.0.1:1234/v1",
            ApiKey = "local-no-key",
            ModelName = string.Empty,
            AutoStartServer = false
        });
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method Install.ProvidersAndSave.AddOpenAiCompatibleHost failed.");
            throw;
        }
    }

    /// <summary>
    /// Performs upsert Ollama host binding for <see cref="Install"/>, keeping the operation consistent with the state and invariants of the surrounding install workflow.
    /// </summary>
    /// <param name="endpoint">Endpoint value supplied to the install operation and used when producing its result.</param>
    /// <param name="modelName">Model name value supplied to the install operation and used when producing its result.</param>
    /// <returns>The bool is primary Ollama core options binding produced by the operation.</returns>
    private (bool IsPrimary, OllamaCoreOptions Binding) UpsertOllamaHostBinding(string endpoint, string modelName)
    {
        try
        {
            var identity = new ProviderModelIdentity();
            var normalizedEndpoint = identity.NormalizeEndpoint(endpoint);
            RemovedOllamaEndpoints.Remove(normalizedEndpoint);
            Model.OllamaCores ??= new List<OllamaCoreOptions>();

            if (string.IsNullOrWhiteSpace(Model.OllamaCore?.Uri)
                || identity.NormalizeEndpoint(Model.OllamaCore.Uri).Equals(normalizedEndpoint, StringComparison.OrdinalIgnoreCase))
            {
                Model.OllamaCore ??= new OllamaCoreOptions();
                Model.OllamaCore.Uri = normalizedEndpoint;
                Model.OllamaCore.ModelName = modelName.Trim();
                return (true, Model.OllamaCore);
            }

            var existing = Model.OllamaCores.FirstOrDefault(item =>
                !string.IsNullOrWhiteSpace(item.Uri)
                && identity.NormalizeEndpoint(item.Uri).Equals(normalizedEndpoint, StringComparison.OrdinalIgnoreCase));
            if (existing is null)
            {
                existing = new OllamaCoreOptions
                {
                    Uri = normalizedEndpoint,
                    ModelName = modelName.Trim(),
                    ResponseProtocol = ChatResponseProtocol.Auto
                };
                Model.OllamaCores.Add(existing);
            }
            else
            {
                existing.Uri = normalizedEndpoint;
                existing.ModelName = modelName.Trim();
            }

            return (false, existing);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Could not upsert the endpoint-qualified Ollama host binding for {EndpointHost}.", GetEndpointHostLabel(endpoint));
            throw;
        }
    }

    /// <summary>
    /// Performs upsert open AI compatible host binding for <see cref="Install"/>, keeping the operation consistent with the state and invariants of the surrounding install workflow.
    /// </summary>
    /// <param name="providerName">Provider name value supplied to the install operation and used when producing its result.</param>
    /// <param name="endpoint">Endpoint value supplied to the install operation and used when producing its result.</param>
    /// <param name="modelName">Model name value supplied to the install operation and used when producing its result.</param>
    /// <returns>The bool is primary chat GPT local core options binding produced by the operation.</returns>
    private (bool IsPrimary, ChatGPTLocalCoreOptions Binding) UpsertOpenAiCompatibleHostBinding(string providerName, string endpoint, string modelName)
    {
        try
        {
            var identity = new ProviderModelIdentity();
            var normalizedEndpoint = identity.NormalizeOpenAiCompatibleEndpoint(endpoint);
            Model.ChatGPTLocalCores ??= new List<ChatGPTLocalCoreOptions>();

            if (string.IsNullOrWhiteSpace(Model.ChatGPTLocalCore?.Endpoint)
                || identity.NormalizeOpenAiCompatibleEndpoint(Model.ChatGPTLocalCore.Endpoint).Equals(normalizedEndpoint, StringComparison.OrdinalIgnoreCase))
            {
                Model.ChatGPTLocalCore ??= new ChatGPTLocalCoreOptions();
                Model.ChatGPTLocalCore.Endpoint = normalizedEndpoint;
                Model.ChatGPTLocalCore.ApiKey = string.IsNullOrWhiteSpace(Model.ChatGPTLocalCore.ApiKey)
                    ? (string.Equals(providerName, "LM Studio", StringComparison.OrdinalIgnoreCase) ? "lm-studio" : "local-key")
                    : Model.ChatGPTLocalCore.ApiKey;
                Model.ChatGPTLocalCore.ModelName = modelName.Trim();
                return (true, Model.ChatGPTLocalCore);
            }

            var existing = Model.ChatGPTLocalCores.FirstOrDefault(item =>
                !string.IsNullOrWhiteSpace(item.Endpoint)
                && identity.NormalizeOpenAiCompatibleEndpoint(item.Endpoint).Equals(normalizedEndpoint, StringComparison.OrdinalIgnoreCase));
            if (existing is null)
            {
                existing = new ChatGPTLocalCoreOptions
                {
                    Endpoint = normalizedEndpoint,
                    ApiKey = string.Equals(providerName, "LM Studio", StringComparison.OrdinalIgnoreCase) ? "lm-studio" : "local-key",
                    ModelName = modelName.Trim(),
                    AutoStartServer = false
                };
                Model.ChatGPTLocalCores.Add(existing);
            }
            else
            {
                existing.Endpoint = normalizedEndpoint;
                existing.ApiKey = string.IsNullOrWhiteSpace(existing.ApiKey)
                    ? (string.Equals(providerName, "LM Studio", StringComparison.OrdinalIgnoreCase) ? "lm-studio" : "local-key")
                    : existing.ApiKey;
                existing.ModelName = modelName.Trim();
            }

            return (false, existing);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Could not upsert the endpoint-qualified OpenAI-compatible host binding for {EndpointHost}.", GetEndpointHostLabel(endpoint));
            throw;
        }
    }

    /// <summary>
    /// Determines whether Ollama model configured for <see cref="Install"/>, keeping the operation consistent with the state and invariants of the surrounding install workflow.
    /// </summary>
    /// <param name="normalizedEndpoint">Normalized endpoint value supplied to the install operation and used when producing its result.</param>
    /// <param name="modelName">Model name value supplied to the install operation and used when producing its result.</param>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    private bool IsOllamaModelConfigured(string normalizedEndpoint, string modelName)
    {
        try
        {
            var identity = new ProviderModelIdentity();
            bool Matches(OllamaCoreOptions? option) => option is not null
                && !string.IsNullOrWhiteSpace(option.Uri)
                && !string.IsNullOrWhiteSpace(option.ModelName)
                && identity.NormalizeEndpoint(option.Uri).Equals(normalizedEndpoint, StringComparison.OrdinalIgnoreCase)
                && option.ModelName.Equals(modelName, StringComparison.OrdinalIgnoreCase);
            return Matches(Model.OllamaCore) || (Model.OllamaCores?.Any(Matches) ?? false);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Could not evaluate the configured Ollama model identity.");
            return false;
        }
    }

    /// <summary>
    /// Determines whether open AI compatible model configured for <see cref="Install"/>, keeping the operation consistent with the state and invariants of the surrounding install workflow.
    /// </summary>
    /// <param name="normalizedEndpoint">Normalized endpoint value supplied to the install operation and used when producing its result.</param>
    /// <param name="modelName">Model name value supplied to the install operation and used when producing its result.</param>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    private bool IsOpenAiCompatibleModelConfigured(string normalizedEndpoint, string modelName)
    {
        try
        {
            var identity = new ProviderModelIdentity();
            bool Matches(ChatGPTLocalCoreOptions? option) => option is not null
                && !string.IsNullOrWhiteSpace(option.Endpoint)
                && !string.IsNullOrWhiteSpace(option.ModelName)
                && identity.NormalizeOpenAiCompatibleEndpoint(option.Endpoint).Equals(normalizedEndpoint, StringComparison.OrdinalIgnoreCase)
                && option.ModelName.Equals(modelName, StringComparison.OrdinalIgnoreCase);
            return Matches(Model.ChatGPTLocalCore) || (Model.ChatGPTLocalCores?.Any(Matches) ?? false);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Could not evaluate the configured OpenAI-compatible model identity.");
            return false;
        }
    }

    /// <summary>
    /// Performs make configured provider primary for <see cref="Install"/>, keeping the operation consistent with the state and invariants of the surrounding install workflow.
    /// </summary>
    /// <param name="configured">Configured value supplied to the install operation and used when producing its result.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task MakeConfiguredProviderPrimaryAsync(ConfiguredProviderHostView configured)
    {
        try
        {
            ArgumentNullException.ThrowIfNull(configured);
            if (configured.IsPrimary)
                return;

            if (configured.OllamaHost is not null)
            {
                var selected = configured.OllamaHost;
                ExplicitOllamaPrimaryEndpoint = new ProviderModelIdentity().NormalizeEndpoint(selected.Uri);
                if (!string.IsNullOrWhiteSpace(ExplicitOllamaPrimaryEndpoint))
                    RemovedOllamaEndpoints.Remove(ExplicitOllamaPrimaryEndpoint);
                var previousPrimary = Model.OllamaCore;
                Model.OllamaCores.Remove(selected);
                Model.OllamaCore = selected;
                if (previousPrimary is not null && !string.IsNullOrWhiteSpace(previousPrimary.Uri))
                    AddDistinctOllamaAdditionalBinding(previousPrimary);
            }
            else if (configured.OpenAiHost is not null)
            {
                var selected = configured.OpenAiHost;
                var previousPrimary = Model.ChatGPTLocalCore;
                Model.ChatGPTLocalCores.Remove(selected);
                Model.ChatGPTLocalCore = selected;
                if (previousPrimary is not null && !string.IsNullOrWhiteSpace(previousPrimary.Endpoint))
                    AddDistinctOpenAiAdditionalBinding(previousPrimary);
            }
            else
            {
                throw new InvalidOperationException("Only local Ollama and OpenAI-compatible host bindings can be promoted to primary.");
            }

            await Save().ConfigureAwait(false);
            Notifier.ShowSuccess(toastName, configured.Endpoint, "Primary provider updated");
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Could not promote configured provider {ProviderKey} to primary.", configured.Key);
            Notifier.ShowError(toastName, "The provider could not be promoted. See local application logs for details.", "Primary provider failed");
        }
    }

    /// <summary>
    /// Adds distinct Ollama additional binding for <see cref="Install"/>, keeping the operation consistent with the state and invariants of the surrounding install workflow.
    /// </summary>
    /// <param name="option">Option value supplied to the install operation and used when producing its result.</param>
    private void AddDistinctOllamaAdditionalBinding(OllamaCoreOptions option)
    {
        try
        {
            var identity = new ProviderModelIdentity();
            var endpoint = identity.NormalizeEndpoint(option.Uri);
            Model.OllamaCores ??= new List<OllamaCoreOptions>();
            if (Model.OllamaCores.Any(item =>
                identity.NormalizeEndpoint(item.Uri).Equals(endpoint, StringComparison.OrdinalIgnoreCase)
                && item.ModelName.Equals(option.ModelName, StringComparison.OrdinalIgnoreCase)))
                return;
            Model.OllamaCores.Add(option);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Could not preserve the previous primary Ollama binding as an additional endpoint-qualified host.");
            throw;
        }
    }

    /// <summary>
    /// Adds distinct open AI additional binding for <see cref="Install"/>, keeping the operation consistent with the state and invariants of the surrounding install workflow.
    /// </summary>
    /// <param name="option">Option value supplied to the install operation and used when producing its result.</param>
    private void AddDistinctOpenAiAdditionalBinding(ChatGPTLocalCoreOptions option)
    {
        try
        {
            var identity = new ProviderModelIdentity();
            var endpoint = identity.NormalizeOpenAiCompatibleEndpoint(option.Endpoint);
            Model.ChatGPTLocalCores ??= new List<ChatGPTLocalCoreOptions>();
            if (Model.ChatGPTLocalCores.Any(item =>
                identity.NormalizeOpenAiCompatibleEndpoint(item.Endpoint).Equals(endpoint, StringComparison.OrdinalIgnoreCase)
                && item.ModelName.Equals(option.ModelName, StringComparison.OrdinalIgnoreCase)))
                return;
            Model.ChatGPTLocalCores.Add(option);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Could not preserve the previous primary OpenAI-compatible binding as an additional endpoint-qualified host.");
            throw;
        }
    }

    /// <summary>
    /// Retrieves endpoint host label for <see cref="Install"/>, keeping the operation consistent with the state and invariants of the surrounding install workflow.
    /// </summary>
    /// <param name="endpoint">Endpoint value supplied to the install operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string GetEndpointHostLabel(string? endpoint)
    {
        try
        {
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri))
            return string.IsNullOrWhiteSpace(endpoint) ? "unknown" : "invalid-endpoint";
        return $"{uri.Host}:{uri.Port}";
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method Install.ProvidersAndSave.GetEndpointHostLabel failed.");
            throw;
        }
    }

    /// <summary>
    /// Removes configured provider host for <see cref="Install"/>, keeping the operation consistent with the state and invariants of the surrounding install workflow.
    /// </summary>
    /// <param name="configured">Configured value supplied to the install operation and used when producing its result.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task RemoveConfiguredProviderHostAsync(ConfiguredProviderHostView configured)
    {
        try
        {
            ArgumentNullException.ThrowIfNull(configured);

            if (string.Equals(configured.Key, "openai-cloud", StringComparison.OrdinalIgnoreCase))
            {
                Model.OpenAICore = new OpenAICompatOptions
                {
                    Endpoint = string.Empty,
                    ApiKey = string.Empty,
                    ModelName = string.Empty
                };
            }
            else if (string.Equals(configured.Key, "azure-openai", StringComparison.OrdinalIgnoreCase))
            {
                Model.OpenAIServiceCore = new OpenAIServiceCoreOptions
                {
                    Endpoint = string.Empty,
                    Key = string.Empty,
                    DeploymentName = string.Empty
                };
            }
            else if (configured.OpenAiHost is not null)
            {
                if (configured.IsPrimary)
                {
                    Model.ChatGPTLocalCore = new ChatGPTLocalCoreOptions
                    {
                        Endpoint = string.Empty,
                        ApiKey = string.Empty,
                        ModelName = string.Empty,
                        AutoStartServer = false
                    };
                }
                else
                {
                    Model.ChatGPTLocalCores.Remove(configured.OpenAiHost);
                }
            }
            else if (configured.OllamaHost is not null)
            {
                var removedEndpoint = new ProviderModelIdentity().NormalizeEndpoint(configured.OllamaHost.Uri);
                if (!string.IsNullOrWhiteSpace(removedEndpoint))
                    RemovedOllamaEndpoints.Add(removedEndpoint);
                if (string.Equals(ExplicitOllamaPrimaryEndpoint, removedEndpoint, StringComparison.OrdinalIgnoreCase))
                    ExplicitOllamaPrimaryEndpoint = null;

                if (configured.IsPrimary)
                {
                    Model.OllamaCore = new OllamaCoreOptions
                    {
                        Uri = string.Empty,
                        ModelName = string.Empty
                    };
                }
                else
                {
                    Model.OllamaCores.Remove(configured.OllamaHost);
                }
            }
            else
            {
                throw new InvalidOperationException("The selected configured provider has no removable configuration binding.");
            }

            await Save().ConfigureAwait(false);
            Notifier.ShowSuccess(toastName, configured.Provider, "Saved provider removed");
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "RemoveConfiguredProviderHostAsync failed for configured provider {ProviderKey}.", configured.Key);
            Notifier.ShowError(toastName, "The provider could not be removed. See local application logs for details.", "Remove provider failed");
        }
    }

    /// <summary>
    /// Removes open AI compatible host for <see cref="Install"/>, keeping the operation consistent with the state and invariants of the surrounding install workflow.
    /// </summary>
    /// <param name="host">Host value supplied to the install operation and used when producing its result.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task RemoveOpenAiCompatibleHostAsync(ChatGPTLocalCoreOptions host)
    {
        try
        {
        Model.ChatGPTLocalCores?.Remove(host);
        await Save().ConfigureAwait(false);
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method Install.ProvidersAndSave.RemoveOpenAiCompatibleHostAsync failed.");
            throw;
        }
    }

    /// <summary>
    /// Adds Ollama model for <see cref="Install"/>, keeping the operation consistent with the state and invariants of the surrounding install workflow.
    /// </summary>
    private void AddOllamaModel()
    {
        try
        {
            Model.OllamaCores.Add(new OllamaCoreOptions
            {
                Uri = string.Empty,
                ModelName = string.Empty
            });
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "AddOllamaModel failed: {Message}", ex.Message);
            Notifier.ShowError(toastName, "The operation failed. See local application logs for technical details.", "Operation failed");
        }
    }

    /// <summary>
    /// Removes Ollama model for <see cref="Install"/>, keeping the operation consistent with the state and invariants of the surrounding install workflow.
    /// </summary>
    /// <param name="ollama">Ollama value supplied to the install operation and used when producing its result.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task RemoveOllamaModelAsync(OllamaCoreOptions ollama)
    {
        try
        {
            var identity = new ProviderModelIdentity();
            var removedEndpoint = identity.NormalizeEndpoint(ollama.Uri);
            var primaryEndpoint = identity.NormalizeEndpoint(Model.OllamaCore?.Uri);
            if (!string.IsNullOrWhiteSpace(removedEndpoint)
                && !removedEndpoint.Equals(primaryEndpoint, StringComparison.OrdinalIgnoreCase))
                RemovedOllamaEndpoints.Add(removedEndpoint);
            Model.OllamaCores.Remove(ollama);
            await Save().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "RemoveOllamaModelAsync failed: {Message}", ex.Message);
            Notifier.ShowError(toastName, "The operation failed. See local application logs for technical details.", "Operation failed");
        }
    }

    /// <summary>
    /// Performs test open AI compatible host for <see cref="Install"/>, keeping the operation consistent with the state and invariants of the surrounding install workflow.
    /// </summary>
    /// <param name="host">Host value supplied to the install operation and used when producing its result.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task TestOpenAiCompatibleHostAsync(ChatGPTLocalCoreOptions host)
    {
        try
        {
            var (ok, msg) = await Probe.TestLocalOpenAICompatAsync(host, default).ConfigureAwait(false);
            await RecordHostTestResultAsync(host.Endpoint, ok, msg).ConfigureAwait(false);
            await Append((ok ? "OK" : "FAIL") + $" OpenAI-compatible {host.Endpoint}: " + msg).ConfigureAwait(false);
            if (ok) Notifier.ShowSuccess(toastName, host.Endpoint, "Provider reachable");
            else Notifier.ShowWarning(toastName, msg, "Provider test failed");
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "TestOpenAiCompatibleHostAsync failed for provider endpoint host.");
            Notifier.ShowError(toastName, "The operation failed. See local application logs for technical details.", "Operation failed");
        }
    }

    /// <summary>
    /// Performs test Ollama host for <see cref="Install"/>, keeping the operation consistent with the state and invariants of the surrounding install workflow.
    /// </summary>
    /// <param name="host">Host value supplied to the install operation and used when producing its result.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task TestOllamaHostAsync(OllamaCoreOptions host)
    {
        try
        {
            var (ok, msg) = await Probe.TestOllamaAsync(host, default).ConfigureAwait(false);
            await RecordHostTestResultAsync(host.Uri, ok, msg).ConfigureAwait(false);
            await Append((ok ? "OK" : "FAIL") + $" Ollama {host.Uri}: " + msg).ConfigureAwait(false);
            if (ok) Notifier.ShowSuccess(toastName, host.Uri, "Provider reachable");
            else Notifier.ShowWarning(toastName, msg, "Provider test failed");
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "TestOllamaHostAsync failed for provider endpoint host.");
            Notifier.ShowError(toastName, "The operation failed. See local application logs for technical details.", "Operation failed");
        }
    }

    /// <summary>
    /// Determines whether configured host for <see cref="Install"/>, keeping the operation consistent with the state and invariants of the surrounding install workflow.
    /// </summary>
    /// <param name="host">Host value supplied to the install operation and used when producing its result.</param>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    private bool IsConfiguredHost(LocalAiHostDiscoveryResult host)
    {
        try
        {
            var identity = new ProviderModelIdentity();
            if (string.Equals(host.Provider, "Ollama", StringComparison.OrdinalIgnoreCase))
            {
                var endpoint = identity.NormalizeEndpoint(host.Endpoint);
                return string.Equals(identity.NormalizeEndpoint(Model.OllamaCore?.Uri), endpoint, StringComparison.OrdinalIgnoreCase)
                    || Model.OllamaCores.Any(item => string.Equals(identity.NormalizeEndpoint(item.Uri), endpoint, StringComparison.OrdinalIgnoreCase));
            }

            var openAiEndpoint = identity.NormalizeOpenAiCompatibleEndpoint(host.Endpoint);
            return string.Equals(identity.NormalizeOpenAiCompatibleEndpoint(Model.ChatGPTLocalCore?.Endpoint), openAiEndpoint, StringComparison.OrdinalIgnoreCase)
                || Model.ChatGPTLocalCores.Any(item => string.Equals(identity.NormalizeOpenAiCompatibleEndpoint(item.Endpoint), openAiEndpoint, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Could not compare discovered provider host {EndpointHost} with the configured endpoint registry.", GetEndpointHostLabel(host.Endpoint));
            return false;
        }
    }

    /// <summary>
    /// Removes configured host for <see cref="Install"/>, keeping the operation consistent with the state and invariants of the surrounding install workflow.
    /// </summary>
    /// <param name="host">Host value supplied to the install operation and used when producing its result.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task RemoveConfiguredHostAsync(LocalAiHostDiscoveryResult host)
    {
        try
        {
            var identity = new ProviderModelIdentity();
            if (string.Equals(host.Provider, "Ollama", StringComparison.OrdinalIgnoreCase))
            {
                var endpoint = identity.NormalizeEndpoint(host.Endpoint);
                if (!string.IsNullOrWhiteSpace(endpoint))
                    RemovedOllamaEndpoints.Add(endpoint);
                if (string.Equals(ExplicitOllamaPrimaryEndpoint, endpoint, StringComparison.OrdinalIgnoreCase))
                    ExplicitOllamaPrimaryEndpoint = null;
                if (string.Equals(identity.NormalizeEndpoint(Model.OllamaCore?.Uri), endpoint, StringComparison.OrdinalIgnoreCase))
                    Model.OllamaCore = new OllamaCoreOptions { Uri = string.Empty, ModelName = string.Empty };
                Model.OllamaCores.RemoveAll(item => string.Equals(identity.NormalizeEndpoint(item.Uri), endpoint, StringComparison.OrdinalIgnoreCase));
            }
            else
            {
                var endpoint = identity.NormalizeOpenAiCompatibleEndpoint(host.Endpoint);
                if (string.Equals(identity.NormalizeOpenAiCompatibleEndpoint(Model.ChatGPTLocalCore?.Endpoint), endpoint, StringComparison.OrdinalIgnoreCase))
                    Model.ChatGPTLocalCore = new ChatGPTLocalCoreOptions { Endpoint = string.Empty, ApiKey = string.Empty, ModelName = string.Empty, AutoStartServer = false };
                Model.ChatGPTLocalCores.RemoveAll(item => string.Equals(identity.NormalizeOpenAiCompatibleEndpoint(item.Endpoint), endpoint, StringComparison.OrdinalIgnoreCase));
            }

            await Save().ConfigureAwait(false);
            Notifier.ShowSuccess(toastName, host.Endpoint, "Saved provider removed");
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "RemoveConfiguredHostAsync failed for provider endpoint host.");
            Notifier.ShowError(toastName, "The provider could not be removed. See local application logs for details.", "Remove provider failed");
        }
    }

    /// <summary>
    /// Normalizes provider endpoint for <see cref="Install"/>, keeping the operation consistent with the state and invariants of the surrounding install workflow.
    /// </summary>
    /// <param name="endpoint">Endpoint value supplied to the install operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string NormalizeProviderEndpoint(string? endpoint)
    {
        try
        {
            return string.IsNullOrWhiteSpace(endpoint)
            ? string.Empty
            : new ProviderModelIdentity().NormalizeEndpoint(endpoint);
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method Install.ProvidersAndSave.NormalizeProviderEndpoint failed.");
            throw;
        }
    }

    /// <summary>
    /// Performs test open AI for <see cref="Install"/>, keeping the operation consistent with the state and invariants of the surrounding install workflow.
    /// </summary>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task TestOpenAI()
    {
        try
        {
            var (ok, msg) = await Probe.TestOpenAIAsync(Model.OpenAICore!, default).ConfigureAwait(false);
            await Append((ok ? "OK" : "FAIL") + " OpenAI: " + msg).ConfigureAwait(false);
            if (ok) Notifier.ShowSuccess(toastName, "OpenAI reachable.", "OpenAI Test OK");
            else    Notifier.ShowWarning(toastName, msg, "OpenAI Test Failed");
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "TestOpenAI failed: {Message}", ex.Message);
            Notifier.ShowError(toastName, "The operation failed. See local application logs for technical details.", "Operation failed");
            await Append("(OpenAI Test) " + ex.Message).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Performs test azure for <see cref="Install"/>, keeping the operation consistent with the state and invariants of the surrounding install workflow.
    /// </summary>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task TestAzure()
    {
        try
        {
            var (ok, msg) = await Probe.TestAzureAsync(Model.OpenAIServiceCore!, default).ConfigureAwait(false);
            await Append((ok ? "OK" : "FAIL") + " Azure: " + msg).ConfigureAwait(false);
            if (ok) Notifier.ShowSuccess(toastName, "Azure endpoint reachable.", "Azure Test OK");
            else    Notifier.ShowWarning(toastName, msg, "Azure Test Failed");
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "TestAzure failed: {Message}", ex.Message);
            Notifier.ShowError(toastName, "The operation failed. See local application logs for technical details.", "Operation failed");
            await Append("(Azure Test) " + ex.Message).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Performs save for <see cref="Install"/>, keeping the operation consistent with the state and invariants of the surrounding install workflow.
    /// </summary>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task Save()
    {
        var persistedSuccessfully = false;
        try
        {
            IsSaving = true;
            NormalizeLocalEndpoint();

            var root = Opts.CurrentValue;
            ApplyModelsToConfiguration(root);
            await Writer.SaveAsync(root).ConfigureAwait(false);

            // Refresh connectivity for status only. Discovery must never rewrite provider
            // configuration; selecting a discovered model remains an explicit user action.
            await RefreshConnectivityStatusAsync(showToast: false).ConfigureAwait(false);
            NormalizeLocalEndpoint();
            ApplyModelsToConfiguration(root);
            await Writer.SaveAsync(root).ConfigureAwait(false);
            persistedSuccessfully = true;

            await Append("Saved durable provider, network endpoint and MCP gateway settings. Changed listener bindings become active after restart.").ConfigureAwait(false);
            Notifier.ShowSuccess(toastName, "Provider/network/MCP settings saved. Restart LocalGPT to apply listener changes.", "Saved");
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Save failed: {Message}", ex.Message);
            Notifier.ShowError(toastName, "The operation failed. See local application logs for technical details.", "Operation failed");
            await Append("(Save) " + ex.Message).ConfigureAwait(false);
        }
        finally
        {
            if (persistedSuccessfully)
            {
                RemovedOllamaEndpoints.Clear();
                ExplicitOllamaPrimaryEndpoint = null;
            }
            IsSaving = false;
            await InvokeAsync(StateHasChanged).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Applies models to configuration for <see cref="Install"/>, keeping the operation consistent with the state and invariants of the surrounding install workflow.
    /// </summary>
    /// <param name="root">Root value supplied to the install operation and used when producing its result.</param>
    private void ApplyModelsToConfiguration(LocalGPT.BusinessObjects.ConfigurationRoot root)
    {
        try
        {
        root.AICore ??= new AICoreOptions();
        ProviderConfigurationRegistry.ApplyDetachedDraft(
            root.AICore,
            Model,
            RemovedOllamaEndpoints,
            ExplicitOllamaPrimaryEndpoint);
        Model = ProviderConfigurationRegistry.CreateDetachedDraft(root.AICore);
        root.LoggingCore = LoggingModel;
        root.LoggingCore.DatabaseCore = DatabaseLoggerModel;
        root.LocalGPT ??= new LocalGptHostOptions();
        root.LocalGPT.RemoteEndpoint = new RemoteWebEndpointOptions
        {
            Enabled = NetworkModel.Enabled,
            Address = string.IsNullOrWhiteSpace(NetworkModel.Address) ? "0.0.0.0" : NetworkModel.Address.Trim(),
            LanName = NetworkModel.LanName,
            Port = NetworkModel.Port,
            CertificatePath = NetworkModel.CertificatePath?.Trim() ?? string.Empty,
            CertificatePassword = NetworkModel.CertificatePassword ?? string.Empty
        };
        McpGatewayModel = NormalizeMcpGatewayDraft(McpGatewayModel);
        root.LocalGPT.McpGateway = CloneMcpGatewayOptions(McpGatewayModel);
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method Install.ProvidersAndSave.ApplyModelsToConfiguration failed.");
            throw;
        }
    }

    private IReadOnlyList<string> lanAddresses = [];
    private string? lanAddress;
    private string lanName = "";
    private bool lanConsent;
    private string lanStatus = "";
    private NetworkTrustFile? lanTrust;

    /// <summary>Offer private addresses for the local setup and recover only a verified public trust file after restart.</summary>
    private void CheckLanSetup()
    {
        try
        {
            if (IsCertificateBusy || !new Uri(Nav.Uri).IsLoopback) return;
            lanConsent = false;
            lanAddresses = NetworkCertificates.GetLanAddresses();
            lanName = NetworkModel.LanName?.Name ?? "";
            lanAddress = lanAddresses.Contains(NetworkModel.Address) ? NetworkModel.Address
                : lanAddresses.Count == 1 ? lanAddresses[0] : null;
            lanTrust ??= NetworkCertificates.ReadLanTrust(PhoneListener);
            lanStatus = lanAddresses.Count == 0 ? T("Install.Lan.NoInterface", "Connect this computer to a private LAN or VPN and check again.") : "";
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Logger.LogWarning("LAN setup could not inspect local interfaces ({Type}).", ex.GetType().Name);
            lanStatus = T("Install.Lan.CheckFailed", "Check network settings and try again.");
        }
    }

    /// <summary>Stage a DNS identity already covered by the active PFX without issuing a new certificate.</summary>
    /// <returns>Completion of the private address check and unsaved draft update.</returns>
    private async Task UseLanNameAsync()
    {
        try
        {
            if (IsCertificateBusy || IsSaving || lanAddress is not { } address || !new Uri(Nav.Uri).IsLoopback) return;
            IsCertificateBusy = true;
            lanConsent = false;
            var binding = await NetworkCertificates.CheckLanNameAsync(address, lanName);
            if (!PhoneListener.DnsNames.Contains(binding.Name, StringComparer.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(NetworkModel.CertificatePath) ||
                NetworkModel.CertificatePath != Opts.CurrentValue.LocalGPT?.RemoteEndpoint?.CertificatePath)
            {
                lanStatus = T("Install.Lan.MissingName", "The active certificate must list that exact DNS name. Keep the existing address or create a certificate for this name.");
                return;
            }
            NetworkModel.Address = address;
            NetworkModel.LanName = binding;
            lanStatus = T("Install.Lan.Reuse", "Name verified. Review the remote endpoint, save and restart to follow this name with the current certificate.");
        }
        catch (ArgumentException)
        {
            Logger.LogWarning("The selected stable name did not match the private interface.");
            lanStatus = T("Install.Lan.NoMatch", "Use a name that resolves to the selected private address on this computer.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Logger.LogError("Could not stage a stable LAN name ({Type}).", ex.GetType().Name);
            lanStatus = T("Install.Lan.Unavailable", "Could not check this name. Reconnect and check the address again.");
        }
        finally { IsCertificateBusy = false; }
    }

    /// <summary>Release the DNS binding in the draft while retaining the original IP address and certificate.</summary>
    private void UseFixedLanAddress()
    {
        try
        {
            if (!new Uri(Nav.Uri).IsLoopback || IsSaving || IsCertificateBusy) return;
            NetworkModel.LanName = null;
            lanName = "";
            lanConsent = false;
            lanStatus = T("Install.Lan.FixedDraft", "Fixed address selected. Review the address and certificate before saving.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Logger.LogError("Could not clear the staged LAN name ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Issue a host-specific identity after a local selection. Only the unsaved endpoint draft is updated.</summary>
    /// <returns>Completion of certificate creation and the draft update.</returns>
    private async Task CreateLanCertificateAsync()
    {
        if (IsCertificateBusy || IsSaving || !lanConsent || lanAddress == null || !lanAddresses.Contains(lanAddress)) return;
        try
        {
            if (!new Uri(Nav.Uri).IsLoopback) return;
            IsCertificateBusy = true;
            lanConsent = false;
            var selected = lanAddress;
            var binding = string.IsNullOrWhiteSpace(lanName) ? null : await NetworkCertificates.CheckLanNameAsync(selected, lanName);
            var draft = NetworkCertificates.PrepareLanRequest(selected, binding);
            lanStatus = T("Install.Lan.Creating", "Creating and verifying the certificate pair…");
            var result = await NetworkCertificates.CreateAsync(draft);
            lanTrust = result.PublicTrust ?? throw new InvalidOperationException("The LAN issuer verification did not complete.");
            NetworkModel.Address = selected;
            NetworkModel.LanName = binding;
            NetworkModel.Port = NetworkModel.Port > 0 ? NetworkModel.Port : 5443;
            NetworkModel.CertificatePath = result.PfxPath;
            NetworkModel.CertificatePassword = draft.Password;
            NetworkModel.Enabled = true;
            lanStatus = T("Install.Lan.Staged", "Ready to review. Download the public certificate, review the remote endpoint, save settings and restart LocalGPT.");
        }
        catch (ArgumentException)
        {
            Logger.LogWarning("A LAN setup selection is no longer valid.");
            lanStatus = T("Install.Lan.CheckNameAgain", "Check the selected private address. For a stable name, use a DNS name that resolves to just that address in its IP family. Leave it empty for a fixed address.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Logger.LogError("LAN setup failed ({Type}).", ex.GetType().Name);
            lanStatus = T("Install.Lan.Failed", "Could not create and verify the host certificate. Check external certificate overrides, storage and the certificate log.");
        }
        finally { IsCertificateBusy = false; }
    }

    /// <summary>Updates the staged network endpoint after the isolated certificate editor successfully issued a certificate.</summary>
    /// <param name="result">Issued certificate metadata, never the private key.</param>
    /// <returns>The completion task for the install-side notification and draft update.</returns>
    private async Task OnNetworkCertificateCreatedAsync(NetworkCertificateCreateResult result)
    {
        try
        {
            if (CertificateRequest.RequireServerAuthentication)
            {
                lanTrust = null;
                NetworkModel.LanName = null;
                NetworkModel.CertificatePath = result.PfxPath;
                NetworkModel.CertificatePassword = CertificateRequest.Password ?? string.Empty;
                if (NetworkModel.Port <= 0) NetworkModel.Port = 5443;
                NetworkModel.Enabled = true;
            }
            // Make freshly issued server-auth certificates available in the unsaved MCP draft.
            if (CertificateRequest.RequireServerAuthentication && string.IsNullOrWhiteSpace(McpGatewayModel.CertificatePath))
            {
                McpGatewayModel.CertificatePath = result.PfxPath;
                McpGatewayModel.CertificatePassword = CertificateRequest.Password ?? string.Empty;
            }
            await Append($"Created certificate {result.Thumbprint} at {result.PfxPath}.").ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            Logger.LogError(exception, "Updating the installation draft after certificate generation failed.");
            Notifier.ShowError(toastName, "The certificate was created but setup settings could not be updated.", "Certificate setup failed");
            throw;
        }
    }

    /// <summary>Propagates ongoing certificate generation to the install-page activity indicator.</summary>
    /// <param name="busy">True while the certificate creation operation is in progress.</param>
    /// <returns>A task when the parent's UI state has been updated.</returns>
    private async Task OnCertificateBusyChangedAsync(bool busy)
    {
        try
        {
            IsCertificateBusy = busy;
            await InvokeAsync(StateHasChanged).ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            Logger.LogError(exception, "Updating certificate generation activity failed.");
            throw;
        }
    }

    /// <summary>
    /// Performs go chat for <see cref="Install"/>, keeping the operation consistent with the state and invariants of the surrounding install workflow.
    /// </summary>
    /// <returns>A task that completes after navigation or reporting a navigation failure.</returns>
    private async Task GoChat()
    {
        try
        {
            Nav.NavigateTo("/Chat", forceLoad: false);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Navigation to /Chat failed: {Message}", ex.Message);
            Notifier.ShowError(toastName, "The operation failed. See local application logs for technical details.", "Operation failed");
            await Append("(Nav) " + ex.Message).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Last per-host test outcome keyed by the endpoint text shown in the host row, so the result stays visible
    /// on that row after the toast disappears.
    /// </summary>
    private readonly Dictionary<string, (bool Ok, string Message, DateTimeOffset CheckedAt)> hostTestResults = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Stores the outcome of a per-host connection test and re-renders the page.</summary>
    /// <param name="endpoint">Endpoint text of the tested host row.</param>
    /// <param name="ok">Whether the host answered.</param>
    /// <param name="message">Provider message returned by the probe.</param>
    /// <returns>A task that completes after the result is stored and the page is updated.</returns>
    private async Task RecordHostTestResultAsync(string? endpoint, bool ok, string? message)
    {
        try
        {
            await InvokeAsync(() =>
            {
                hostTestResults[endpoint?.Trim() ?? string.Empty] = (ok, message ?? string.Empty, DateTimeOffset.Now);
                StateHasChanged();
            }).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Could not record the provider host test result.");
        }
    }

    /// <summary>Returns the visible status line for a host row, or an empty string when the host was not tested yet.</summary>
    /// <param name="endpoint">Endpoint text of the host row.</param>
    /// <returns>Status text for the host row.</returns>
    private string HostTestStatus(string? endpoint)
    {
        try
        {
            if (!hostTestResults.TryGetValue(endpoint?.Trim() ?? string.Empty, out var result))
                return string.Empty;
            var verdict = result.Ok
                ? T("Install.HostTest.Reachable", "Reachable")
                : T("Install.HostTest.Unreachable", "Not reachable");
            return $"{verdict} · {result.CheckedAt:HH:mm:ss}" + (result.Ok || string.IsNullOrWhiteSpace(result.Message) ? string.Empty : " · " + result.Message);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("Install.HostTestStatus failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Returns whether the last test of a host row succeeded; null when it was not tested yet.</summary>
    /// <param name="endpoint">Endpoint text of the host row.</param>
    /// <returns>The last outcome or null.</returns>
    private bool? HostTestOk(string? endpoint)
    {
        try
        {
            return hostTestResults.TryGetValue(endpoint?.Trim() ?? string.Empty, out var result) ? result.Ok : null;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("Install.HostTestOk failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Caption of an additional provider host group: the endpoint, or a placeholder for a new empty row.</summary>
    /// <param name="endpoint">Endpoint text of the host row.</param>
    /// <returns>The group caption.</returns>
    private string HostGroupCaption(string? endpoint)
    {
        try
        {
            return string.IsNullOrWhiteSpace(endpoint) ? T("Install.HostGroup.New", "New host") : endpoint.Trim();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("Install.HostGroupCaption failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
    }
}
