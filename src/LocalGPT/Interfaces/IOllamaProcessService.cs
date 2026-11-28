using LocalGPT.BusinessObjects;

namespace LocalGPT.Interfaces;

/// <summary>
/// Defines the contract for Ollama process behavior, allowing callers to depend on the capability without coupling to a concrete implementation.
/// </summary>
public interface IOllamaProcessService
{
    /// <summary>
    /// Retrieves status as part of the Ollama process service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The Ollama process status produced by the operation.</returns>
    Task<OllamaProcessStatus> GetStatusAsync(CancellationToken cancellationToken = default);
    /// <summary>
    /// Performs start as part of the Ollama process service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The Ollama process status produced by the operation.</returns>
    Task<OllamaProcessStatus> StartAsync(CancellationToken cancellationToken = default);
    /// <summary>
    /// Performs stop as part of the Ollama process service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The Ollama process status produced by the operation.</returns>
    Task<OllamaProcessStatus> StopAsync(CancellationToken cancellationToken = default);
    /// <summary>
    /// Performs restart as part of the Ollama process service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The Ollama process status produced by the operation.</returns>
    Task<OllamaProcessStatus> RestartAsync(CancellationToken cancellationToken = default);

    /// <summary>Restarts using the exact settings just saved by the runtime panel.</summary>
    Task<OllamaProcessStatus> RestartAsync(OllamaRuntimeManagementOptions savedOptions, CancellationToken cancellationToken = default);

    /// <summary>Reads the durable local settings without waiting for the configuration file watcher.</summary>
    OllamaRuntimeManagementOptions ReadRuntimeOptions();

    /// <summary>Returns the client endpoint that corresponds to the local launch settings.</summary>
    Uri GetLocalEndpoint(OllamaRuntimeManagementOptions options);

    /// <summary>Normalizes the selected absolute model directory.</summary>
    string NormalizeStore(string path);

    /// <summary>Verifies the selected model directory is available and writable.</summary>
    void VerifyWritableStore(string path, bool create);

    /// <summary>Inspects listening processes and verified storage for the selected local endpoint.</summary>
    Task<OllamaProcessStatus> GetEndpointStatusAsync(Uri endpoint, CancellationToken cancellationToken = default);

    /// <summary>Stops only the explicitly confirmed Ollama listener on the configured port.</summary>
    Task<OllamaProcessStatus> StopListenerAsync(OllamaProcessInfo reviewedListener, CancellationToken cancellationToken = default);

    /// <summary>Pulls one confirmed model using the selected endpoint and verifies the resulting inventory.</summary>
    Task<LocalConsoleCommandResult> PullAsync(Uri endpoint, string modelId, CancellationToken cancellationToken = default);
}
