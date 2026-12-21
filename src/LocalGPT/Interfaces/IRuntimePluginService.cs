using LocalGPT.BusinessObjects;

namespace LocalGPT.Interfaces;

/// <summary>Persists, materializes, loads, and invokes user-owned runtime extensions.</summary>
public interface IRuntimePluginService
{
    /// <summary>Refreshes the runtime descriptor cache from persistence.</summary>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    Task RefreshAsync(CancellationToken cancellationToken = default);
    /// <summary>Lists persisted runtime extensions.</summary>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The collection produced by the operation.</returns>
    Task<IReadOnlyList<RuntimePluginDefinition>> ListAsync(CancellationToken cancellationToken = default);
    /// <summary>
    /// Performs save as part of the runtime plugin service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The runtime plugin definition produced by the operation.</returns>
    Task<RuntimePluginDefinition> SaveAsync(SaveRuntimePluginRequest request, CancellationToken cancellationToken = default);
    /// <summary>
    /// Performs delete as part of the runtime plugin service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="id">Identifier of the resource to use for this operation.</param>
    /// <param name="userConfirmed">Value indicating whether user confirmed should apply to this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    Task<bool> DeleteAsync(Guid id, bool userConfirmed, CancellationToken cancellationToken = default);
    /// <summary>Builds/materializes and activates an extension.</summary>
    /// <param name="id">Identifier of the resource to use for this operation.</param>
    /// <param name="userConfirmed">Value indicating whether user confirmed should apply to this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The runtime plugin build result produced by the operation.</returns>
    Task<RuntimePluginBuildResult> BuildAndLoadAsync(Guid id, bool userConfirmed, CancellationToken cancellationToken = default);
    /// <summary>Compiles owned C# source into a package without activating the plugin.</summary>
    /// <param name="id">Saved plugin identifier.</param>
    /// <param name="userConfirmed">Whether the local operator confirmed the build.</param>
    /// <param name="cancellationToken">Token used to cancel compilation.</param>
    /// <returns>The packaging result.</returns>
    Task<RuntimePluginBuildResult> BuildPackageAsync(Guid id, bool userConfirmed, CancellationToken cancellationToken = default);
    /// <summary>Self-signs the exact stored managed package for this installation.</summary>
    /// <param name="id">Saved plugin identifier.</param>
    /// <param name="reviewedAtUtc">Saved revision shown to the operator.</param>
    /// <param name="userConfirmed">Whether the local operator confirmed signing.</param>
    /// <param name="cancellationToken">Token used to cancel signing.</param>
    /// <returns>The signing result.</returns>
    Task<RuntimePluginBuildResult> SignPackageAsync(Guid id, DateTime reviewedAtUtc, bool userConfirmed, CancellationToken cancellationToken = default);
    /// <summary>Withdraws an active extension and stops its hosted service.</summary>
    /// <param name="id">Saved plugin identifier.</param>
    /// <param name="userConfirmed">Whether the local operator confirmed unloading.</param>
    /// <param name="cancellationToken">Token used to cancel unloading.</param>
    /// <returns>The unloading result.</returns>
    Task<RuntimePluginBuildResult> UnloadAsync(Guid id, bool userConfirmed, CancellationToken cancellationToken = default);
    /// <summary>
    /// Retrieves descriptors as part of the runtime plugin service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <returns>The collection produced by the operation.</returns>
    IReadOnlyList<DxaichatFunctionInfo> GetDescriptors();
    /// <summary>Tries to resolve one enabled dynamic descriptor without database I/O.</summary>
    /// <param name="functionName">Function name value supplied to the runtime plugin operation and used when producing its result.</param>
    /// <param name="descriptor">Descriptor value supplied to the runtime plugin operation and used when producing its result.</param>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    bool TryGetDescriptor(string functionName, out DxaichatFunctionInfo descriptor);
    /// <summary>Invokes one runtime extension after the central registry security policy has run.</summary>
    /// <param name="functionName">Function name value supplied to the runtime plugin operation and used when producing its result.</param>
    /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <param name="approvedParameterSchema">Parameter schema reviewed by the central registry, including any selected model binding.</param>
    /// <returns>The DevExpress AI function invocation result produced by the operation.</returns>
    Task<DxAiFunctionInvocationResult> InvokeAsync(string functionName, DxAiFunctionInvocationRequest request, CancellationToken cancellationToken = default, string? approvedParameterSchema = null);
    /// <summary>Returns a starter source template for the requested extension kind.</summary>
    /// <param name="kind">Kind value supplied to the runtime plugin operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    string GetTemplate(RuntimePluginKind kind);

    /// <summary>Creates a disabled, unsaved example of a compiled Council function.</summary>
    RuntimePluginDefinition CreateFileReviewDraft();
}
