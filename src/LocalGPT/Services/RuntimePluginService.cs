using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Interfaces;
using LocalGPT.Runtime.Plugins;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace LocalGPT.Services;

/// <summary>Owns persisted runtime extensions and exposes them through the shared LocalGPT DXFunction policy surface.</summary>
/// <param name="dbContextFactory">Database context factory used to persist runtime extensions.</param>
/// <param name="databaseInitializer">Database initialization dependency.</param>
/// <param name="executionHost">Runtime host that materializes and invokes explicitly loaded executable payloads.</param>
/// <param name="webAssemblyHost">Isolated WASI compiler and execution host.</param>
/// <param name="definitionSupport">Validation and persistence-copy helpers for runtime extension definitions.</param>
/// <param name="packageSigner">Authenticates the exact managed package and invocation policy approved locally.</param>
/// <param name="scopeFactory">Creates a scope for installed local model inventory lookups.</param>
/// <param name="logger">Logger used for bounded operational diagnostics.</param>
public sealed class RuntimePluginService(
    IDbContextFactory<LocalGptMemoryDbContext> dbContextFactory,
    IDatabaseInitializationService databaseInitializer,
    RuntimePluginExecutionHost executionHost,
    HyperlightWebAssemblyPluginHost webAssemblyHost,
    RuntimePluginDefinitionSupport definitionSupport,
    RuntimePluginPackageSigner packageSigner,
    IServiceScopeFactory scopeFactory,
    ILogger<RuntimePluginService> logger) : IRuntimePluginService
{
    /// <summary>
    /// Stores the internal cache gate state used by <see cref="RuntimePluginService"/> while executing its surrounding workflow.
    /// </summary>
    private readonly object cacheGate = new();
    private readonly SemaphoreSlim mutations = new(1, 1);
    /// <summary>
    /// Stores the in-memory cached definitions collection maintained internally by <see cref="RuntimePluginService"/> for its current workflow state.
    /// </summary>
    private IReadOnlyDictionary<string, RuntimePluginDefinition> cachedDefinitions = new Dictionary<string, RuntimePluginDefinition>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Performs refresh as part of the runtime plugin service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <inheritdoc />
    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await databaseInitializer.InitializeAsync(cancellationToken).ConfigureAwait(false);
            await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
            var rows = await db.RuntimePluginDefinitions.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
            lock (cacheGate)
                cachedDefinitions = rows.ToDictionary(item => item.FunctionName, definitionSupport.Clone, StringComparer.OrdinalIgnoreCase);
            logger.LogInformation("Refreshed {PluginCount} persisted runtime extension definition(s).", rows.Count);
        }
        catch (OperationCanceledException exception)
        {
            logger.LogDebug(exception, "Refreshing runtime extensions was cancelled.");
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Refreshing runtime extensions failed.");
            throw;
        }
    }

    /// <summary>
    /// Performs list as part of the runtime plugin service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <inheritdoc />
    public async Task<IReadOnlyList<RuntimePluginDefinition>> ListAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await databaseInitializer.InitializeAsync(cancellationToken).ConfigureAwait(false);
            await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
            var rows = await db.RuntimePluginDefinitions.AsNoTracking().OrderBy(item => item.Name).ThenBy(item => item.FunctionName).ToListAsync(cancellationToken).ConfigureAwait(false);
            foreach (var row in rows.Where(row => row.LastBuildStatus == "Loaded" &&
                     row.Kind is RuntimePluginKind.CompiledAssembly or RuntimePluginKind.CSharpScript &&
                     !executionHost.IsLoaded(row.Id)))
            {
                row.LastBuildStatus = "Unloaded";
                row.LastBuildMessage = "The plugin is inactive in this LocalGPT process.";
                row.LastLoadedAtUtc = null;
            }
            return rows;
        }
        catch (OperationCanceledException exception)
        {
            logger.LogDebug(exception, "Listing runtime extensions was cancelled.");
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Listing runtime extensions failed.");
            throw;
        }
    }

    /// <summary>
    /// Performs save as part of the runtime plugin service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <inheritdoc />
    public async Task<RuntimePluginDefinition> SaveAsync(SaveRuntimePluginRequest request, CancellationToken cancellationToken = default)
    {
        await mutations.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ArgumentNullException.ThrowIfNull(request);
            if (!request.UserConfirmed)
                throw new InvalidOperationException("Saving executable runtime extension content requires explicit local confirmation.");
            var source = request.Plugin ?? throw new ArgumentException("Plugin definition is required.", nameof(request));
            definitionSupport.NormalizeAndValidate(source);
            if (definitionSupport.ReadModelInstallationId(source.ParameterSchemaJson) is { } installationId &&
                FindInstalledModel(installationId) is null)
                throw new ArgumentException("The selected model is missing. Install its snapshot in /install and select its current installation ID.");
            await databaseInitializer.InitializeAsync(cancellationToken).ConfigureAwait(false);
            await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
            if (await db.RuntimePluginDefinitions.AnyAsync(item => item.Id != source.Id && item.FunctionName == source.FunctionName, cancellationToken).ConfigureAwait(false))
                throw new InvalidOperationException($"Runtime extension function '{source.FunctionName}' already exists.");
            var row = await db.RuntimePluginDefinitions.SingleOrDefaultAsync(item => item.Id == source.Id, cancellationToken).ConfigureAwait(false);
            if (row is null)
            {
                row = new RuntimePluginDefinition { Id = source.Id == Guid.Empty ? Guid.NewGuid() : source.Id, CreatedAtUtc = DateTime.UtcNow };
                db.RuntimePluginDefinitions.Add(row);
            }
            var sourceChanged = !string.Equals(row.SourceCode, source.SourceCode, StringComparison.Ordinal);
            await executionHost.UnloadAsync(row.Id, cancellationToken).ConfigureAwait(false);
            definitionSupport.CopyEditable(source, row);
            if (row.Kind is RuntimePluginKind.HyperlightWebAssembly or RuntimePluginKind.CompiledAssembly &&
                sourceChanged && !string.IsNullOrWhiteSpace(row.SourceCode))
                row.PackagePayloadBase64 = string.Empty;
            if (row.Kind != RuntimePluginKind.CompiledAssembly || !packageSigner.IsTrusted(row))
            {
                row.PackageSignature = string.Empty;
                row.PackageTrust = string.Empty;
            }
            row.UpdatedAtUtc = DateTime.UtcNow;
            row.ContentHash = definitionSupport.HashContent(row);
            row.LastBuildStatus = "NotBuilt";
            row.LastBuildMessage = string.Empty;
            row.LastLoadedAtUtc = null;
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await RefreshAsync(CancellationToken.None).ConfigureAwait(false);
            logger.LogInformation("Saved runtime extension {PluginId} as function {FunctionName}; executable source and package content omitted from logs.", row.Id, row.FunctionName);
            return definitionSupport.Clone(row);
        }
        catch (OperationCanceledException exception)
        {
            logger.LogDebug(exception, "Saving a runtime extension was cancelled.");
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Saving a runtime extension failed; executable source and package content omitted from logs.");
            throw;
        }
        finally { mutations.Release(); }
    }

    /// <summary>
    /// Performs delete as part of the runtime plugin service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <inheritdoc />
    public async Task<bool> DeleteAsync(Guid id, bool userConfirmed, CancellationToken cancellationToken = default)
    {
        await mutations.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!userConfirmed)
                throw new InvalidOperationException("Deleting a runtime extension requires explicit local confirmation.");
            await databaseInitializer.InitializeAsync(cancellationToken).ConfigureAwait(false);
            await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
            var row = await db.RuntimePluginDefinitions.SingleOrDefaultAsync(item => item.Id == id, cancellationToken).ConfigureAwait(false);
            if (row is null)
                return false;
            await executionHost.UnloadAsync(id, cancellationToken).ConfigureAwait(false);
            db.RuntimePluginDefinitions.Remove(row);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await RefreshAsync(CancellationToken.None).ConfigureAwait(false);
            logger.LogInformation("Deleted runtime extension {PluginId}.", id);
            return true;
        }
        catch (OperationCanceledException exception)
        {
            logger.LogDebug(exception, "Deleting runtime extension {PluginId} was cancelled.", id);
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Deleting runtime extension {PluginId} failed.", id);
            throw;
        }
        finally { mutations.Release(); }
    }

    /// <summary>
    /// Builds and load as part of the runtime plugin service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <inheritdoc />
    public async Task<RuntimePluginBuildResult> BuildAndLoadAsync(Guid id, bool userConfirmed, CancellationToken cancellationToken = default)
    {
        await mutations.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!userConfirmed)
                return new RuntimePluginBuildResult { PluginId = id, Status = "HumanConfirmationRequired", Message = "Building or loading executable extension content requires explicit local confirmation." };
            await databaseInitializer.InitializeAsync(cancellationToken).ConfigureAwait(false);
            await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
            var row = await db.RuntimePluginDefinitions.SingleOrDefaultAsync(item => item.Id == id, cancellationToken).ConfigureAwait(false)
                ?? throw new KeyNotFoundException($"Runtime extension '{id}' was not found.");
            definitionSupport.NormalizeAndValidate(row);
            if (!row.IsEnabled)
                return PluginResult(id, "Disabled", "Enable the plugin before loading it.");
            if (row.Kind == RuntimePluginKind.CompiledAssembly && !packageSigner.IsTrusted(row))
                return PluginResult(id, "SignatureRequired", "Build or import the package, then self-sign the saved version before loading.");
            if (row.Kind == RuntimePluginKind.HyperlightWebAssembly)
                return await BuildWebAssemblyAsync(db, row, cancellationToken).ConfigureAwait(false);
            var result = row.Kind switch
            {
                RuntimePluginKind.CSharpScript => await executionHost.BuildCSharpAsync(row, await ResolveCompilerAsync(db, row, "DotNet", "dotnet-sdk", cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false),
                RuntimePluginKind.JavaScript => await executionHost.ValidateJavaScriptRuntimeAsync(row, await ResolveCompilerAsync(db, row, "JavaScript", "node", cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false),
                RuntimePluginKind.Python => await executionHost.ValidatePythonRuntimeAsync(row, await ResolveCompilerAsync(db, row, "Python", "python", cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false),
                RuntimePluginKind.CompiledAssembly => await executionHost.LoadCompiledPackageAsync(row, cancellationToken).ConfigureAwait(false),
                _ => throw new InvalidOperationException($"Unsupported runtime extension kind '{row.Kind}'.")
            };
            row.LastBuildStatus = result.Status;
            row.LastBuildMessage = definitionSupport.Bound(result.Message, 4000);
            row.LastLoadedAtUtc = result.Succeeded ? DateTime.UtcNow : null;
            row.ContentHash = definitionSupport.HashContent(row);
            row.UpdatedAtUtc = DateTime.UtcNow;
            try { await db.SaveChangesAsync(CancellationToken.None).ConfigureAwait(false); }
            catch
            {
                await executionHost.UnloadAsync(id, CancellationToken.None).ConfigureAwait(false);
                throw;
            }
            await RefreshAsync(CancellationToken.None).ConfigureAwait(false);
            logger.LogInformation("Runtime extension {PluginId} build/load finished with status {Status}.", id, result.Status);
            return result;
        }
        catch (OperationCanceledException exception)
        {
            logger.LogDebug(exception, "Building/loading runtime extension {PluginId} was cancelled.", id);
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError("Building/loading runtime extension {PluginId} failed ({ExceptionType}).", id, exception.GetType().Name);
            return PluginResult(id, "BuildFailed", exception is PluginToolchainException or KeyNotFoundException or ArgumentException or IOException
                ? definitionSupport.Bound(exception.Message, 4000) : "The build or plugin startup failed.");
        }
        finally { mutations.Release(); }
    }

    /// <inheritdoc />
    public Task<RuntimePluginBuildResult> BuildPackageAsync(Guid id, bool userConfirmed, CancellationToken cancellationToken = default)
    {
        try
        {
            return UpdatePluginAsync(id, userConfirmed, async (db, row, token) =>
        {
            if (row.Kind != RuntimePluginKind.CompiledAssembly || string.IsNullOrWhiteSpace(row.SourceCode))
                return PluginResult(id, "SourceRequired", "A .NET plugin with saved C# source is required.");
            var compiler = await ResolveCompilerAsync(db, row, "DotNet", "dotnet-sdk", token).ConfigureAwait(false);
            await executionHost.UnloadAsync(id, token).ConfigureAwait(false);
            var (result, payload) = await executionHost.BuildCSharpPackageAsync(row, compiler, token).ConfigureAwait(false);
            row.PackagePayloadBase64 = payload ?? string.Empty;
            row.EntryAssemblyName = RuntimePluginDefinitionSupport.GeneratedAssemblyName;
            row.PackageSignature = string.Empty;
            row.PackageTrust = string.Empty;
            row.ContentHash = definitionSupport.HashContent(row);
            row.LastBuildStatus = result.Status;
            row.LastBuildMessage = result.Message;
            row.LastLoadedAtUtc = null;
            return result;
        }, cancellationToken);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("RuntimePluginService.BuildPackageAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <inheritdoc />
    public Task<RuntimePluginBuildResult> SignPackageAsync(Guid id, DateTime reviewedAtUtc, bool userConfirmed, CancellationToken cancellationToken = default)
    {
        try
        {
            return UpdatePluginAsync(id, userConfirmed, (_, row, _) =>
        {
            if (row.UpdatedAtUtc != reviewedAtUtc)
                return Task.FromResult(PluginResult(id, "ReviewRequired", "The plugin changed. Reload the saved definition and review it again."));
            if (row.Kind != RuntimePluginKind.CompiledAssembly || string.IsNullOrEmpty(row.PackagePayloadBase64))
                return Task.FromResult(PluginResult(id, "PackageMissing", "Build or import the .NET package before signing."));
            var bytes = Convert.FromBase64String(row.PackagePayloadBase64);
            using var stream = new MemoryStream(bytes, writable: false);
            using var archive = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Read);
            if (bytes.Length > RuntimePluginDefinitionSupport.MaximumManagedPackageBytes ||
                archive.Entries.Count is 0 or > 4096 ||
                archive.Entries.Count(entry => string.Equals(entry.Name, row.EntryAssemblyName, StringComparison.OrdinalIgnoreCase)) != 1)
                return Task.FromResult(PluginResult(id, "InvalidPackage", "The ZIP must contain exactly one matching entry assembly."));
            packageSigner.Sign(row);
            if (!executionHost.IsLoaded(id))
                row.LastBuildStatus = "Signed";
            row.LastBuildMessage = "The exact package and its DXFunction policy were self-signed for this installation.";
            return Task.FromResult(PluginResult(id, "Signed", row.LastBuildMessage, succeeded: true));
        }, cancellationToken);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("RuntimePluginService.SignPackageAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <inheritdoc />
    public Task<RuntimePluginBuildResult> UnloadAsync(Guid id, bool userConfirmed, CancellationToken cancellationToken = default)
    {
        try
        {
            return UpdatePluginAsync(id, userConfirmed, async (_, row, token) =>
        {
            await executionHost.UnloadAsync(id, token).ConfigureAwait(false);
            row.LastBuildStatus = "Unloaded";
            row.LastBuildMessage = "Plugin unloaded.";
            row.LastLoadedAtUtc = null;
            return PluginResult(id, "Unloaded", row.LastBuildMessage, succeeded: true);
        }, cancellationToken);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("RuntimePluginService.UnloadAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<RuntimePluginBuildResult> UpdatePluginAsync(Guid id, bool userConfirmed,
        Func<LocalGptMemoryDbContext, RuntimePluginDefinition, CancellationToken, Task<RuntimePluginBuildResult>> action,
        CancellationToken cancellationToken)
    {
        if (!userConfirmed)
            return PluginResult(id, "HumanConfirmationRequired", "This plugin operation requires explicit local confirmation.");
        await mutations.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await databaseInitializer.InitializeAsync(cancellationToken).ConfigureAwait(false);
            await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
            var row = await db.RuntimePluginDefinitions.SingleOrDefaultAsync(item => item.Id == id, cancellationToken).ConfigureAwait(false);
            if (row is null)
                return PluginResult(id, "PluginMissing", "The saved plugin was not found.");
            var result = await action(db, row, cancellationToken).ConfigureAwait(false);
            if (db.ChangeTracker.HasChanges())
            {
                row.UpdatedAtUtc = DateTime.UtcNow;
                await db.SaveChangesAsync(CancellationToken.None).ConfigureAwait(false);
                await RefreshAsync(CancellationToken.None).ConfigureAwait(false);
            }
            return result;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError("Runtime plugin operation failed. Plugin {PluginId}, error {ExceptionType}.", id, exception.GetType().Name);
            var message = exception switch
            {
                PluginToolchainException toolchain => toolchain.Message,
                FormatException or InvalidDataException => "The package must contain a valid ZIP payload.",
                _ => "The plugin operation failed."
            };
            return PluginResult(id, "PluginOperationFailed", message);
        }
        finally { mutations.Release(); }
    }

    private RuntimePluginBuildResult PluginResult(Guid id, string status, string message, bool succeeded = false)
    {
        try
        {
            return new() { PluginId = id, Status = status, Message = message, Succeeded = succeeded };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("RuntimePluginService.PluginResult failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<RuntimePluginBuildResult> BuildWebAssemblyAsync(LocalGptMemoryDbContext db,
        RuntimePluginDefinition definition, CancellationToken cancellationToken)
    {
        try
        {
            var (result, payload) = await webAssemblyHost.BuildAsync(definition, cancellationToken).ConfigureAwait(false);
            var previousHash = definition.ContentHash;
            var previousUpdate = definition.UpdatedAtUtc;
            if (payload is not null)
                definition.PackagePayloadBase64 = payload;
            var hash = definitionSupport.HashContent(definition);
            var updated = DateTime.UtcNow;
            DateTime? loaded = result.Succeeded ? updated : null;
            var affected = await db.RuntimePluginDefinitions
                .Where(item => item.Id == definition.Id && item.UpdatedAtUtc == previousUpdate && item.ContentHash == previousHash)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(item => item.PackagePayloadBase64, definition.PackagePayloadBase64)
                    .SetProperty(item => item.ContentHash, hash)
                    .SetProperty(item => item.LastBuildStatus, result.Status)
                    .SetProperty(item => item.LastBuildMessage, result.Message)
                    .SetProperty(item => item.LastLoadedAtUtc, loaded)
                    .SetProperty(item => item.UpdatedAtUtc, updated), cancellationToken).ConfigureAwait(false);
            if (affected == 0)
                return new RuntimePluginBuildResult
                {
                    PluginId = definition.Id, Status = "DefinitionChanged",
                    Message = "The extension changed during compilation. Review the current definition and build again."
                };
            await RefreshAsync(cancellationToken).ConfigureAwait(false);
            return result;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("RuntimePluginService.BuildWebAssemblyAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool CanInvoke(RuntimePluginDefinition definition)
    {
        try
        {
            return definition.IsEnabled && (definition.Kind switch
    {
        RuntimePluginKind.CompiledAssembly or RuntimePluginKind.CSharpScript => executionHost.IsLoaded(definition.Id),
        RuntimePluginKind.HyperlightWebAssembly => definition.LastBuildStatus == "Loaded",
        _ => definition.LastBuildStatus != "Unloaded"
    });
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("RuntimePluginService.CanInvoke failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Retrieves descriptors as part of the runtime plugin service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <inheritdoc />
    public IReadOnlyList<DxaichatFunctionInfo> GetDescriptors()
    {
        try
        {
            lock (cacheGate)
                return cachedDefinitions.Values.Where(CanInvoke).Select(ToDescriptor).OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Reading runtime extension DXFunction descriptors failed.");
            throw;
        }
    }

    /// <summary>
    /// Attempts to retrieve descriptor as part of the runtime plugin service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <inheritdoc />
    public bool TryGetDescriptor(string functionName, out DxaichatFunctionInfo descriptor)
    {
        try
        {
            lock (cacheGate)
            {
                if (cachedDefinitions.TryGetValue(functionName, out var definition) && CanInvoke(definition))
                {
                    descriptor = ToDescriptor(definition);
                    return true;
                }
            }
            descriptor = null!;
            return false;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Resolving runtime extension descriptor for {FunctionName} failed.", functionName);
            throw;
        }
    }

    /// <summary>
    /// Performs invoke as part of the runtime plugin service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <inheritdoc />
    public async Task<DxAiFunctionInvocationResult> InvokeAsync(string functionName, DxAiFunctionInvocationRequest request, CancellationToken cancellationToken = default, string? approvedParameterSchema = null)
    {
        try
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(functionName);
            ArgumentNullException.ThrowIfNull(request);
            RuntimePluginDefinition definition;
            lock (cacheGate)
            {
                if (!cachedDefinitions.TryGetValue(functionName, out definition!) || !CanInvoke(definition))
                    return Failure(functionName, request, "NotFound", "No enabled runtime extension exists with this function name.");
                definition = definitionSupport.Clone(definition);
            }
            var parameters = ParseParameters(request.Parameters);
            if (definition.Kind == RuntimePluginKind.HyperlightWebAssembly)
            {
                if (!string.Equals(definitionSupport.GetInvocationSchema(definition), approvedParameterSchema, StringComparison.Ordinal))
                    return Failure(functionName, request, "WebAssemblyDefinitionChanged", "Review and approve a new call for this WebAssembly module.");
                if (parameters.ValueKind != JsonValueKind.Object)
                    return Failure(functionName, request, "InvalidParameters", "WebAssembly plugin parameters must be a JSON object.");
                var run = await webAssemblyHost.InvokeAsync(definition, parameters, request, cancellationToken).ConfigureAwait(false);
                var result = Success(functionName, request, new
                {
                    run.RunId, run.ProviderId, run.ExitCode, run.OutputTruncated,
                    Output = run.OutputTruncated ? run.StandardOutput : ParseValue(run.StandardOutput),
                    run.StandardError
                });
                result.Succeeded = run.Status == "Completed" && run.ExitCode == 0;
                result.Status = run.Status;
                if (!result.Succeeded)
                    result.Error = run.Diagnostic;
                return result;
            }
            if (definitionSupport.HasWebAssemblyContentBinding(approvedParameterSchema))
                return Failure(functionName, request, "WebAssemblyDefinitionChanged", "The approved WebAssembly extension is no longer available.");
            if ((definition.Kind == RuntimePluginKind.CompiledAssembly || definitionSupport.HasManagedContentBinding(approvedParameterSchema)) &&
                !string.Equals(definitionSupport.GetInvocationSchema(definition), approvedParameterSchema, StringComparison.Ordinal))
                return Failure(functionName, request, "PluginDefinitionChanged", "Review and approve a new call for this managed plugin.");
            var installationId = definitionSupport.ReadModelInstallationId(definition.ParameterSchemaJson);
            if (installationId is not null || definitionSupport.ReadModelInstallationId(approvedParameterSchema) is not null)
            {
                if (!string.Equals(definitionSupport.GetInvocationSchema(definition), approvedParameterSchema, StringComparison.Ordinal))
                    return Failure(functionName, request, "ModelBindingChanged", "The runtime extension's model selection changed. Review and approve a new call.");

                var model = installationId is not null ? FindInstalledModel(installationId) : null;
                if (model is null || !Directory.Exists(model.LocalPath))
                    return Failure(functionName, request, "ModelMissing", "The runtime extension's model files are missing. Restore or reselect the model in /install.");

                if (parameters.ValueKind != JsonValueKind.Object ||
                    parameters.EnumerateObject().Any(property => property.Name.Equals("localgptModel", StringComparison.OrdinalIgnoreCase)))
                    return Failure(functionName, request, "InvalidParameters", "The runtime extension takes object parameters and reserves localgptModel for the installed model.");

                var arguments = JsonNode.Parse(parameters.GetRawText())!.AsObject();
                arguments["localgptModel"] = JsonSerializer.SerializeToNode(new { modelId = model.ModelId, revision = model.Revision, localPath = model.LocalPath });
                parameters = JsonSerializer.SerializeToElement(arguments);
            }
            string value;
            if (definition.Kind == RuntimePluginKind.JavaScript)
            {
                await databaseInitializer.InitializeAsync(cancellationToken).ConfigureAwait(false);
                await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
                var compiler = await ResolveCompilerAsync(db, definition, "JavaScript", "node", cancellationToken).ConfigureAwait(false);
                value = await executionHost.InvokeJavaScriptAsync(definition, compiler, parameters, cancellationToken).ConfigureAwait(false);
            }
            else if (definition.Kind == RuntimePluginKind.Python)
            {
                await databaseInitializer.InitializeAsync(cancellationToken).ConfigureAwait(false);
                await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
                var compiler = await ResolveCompilerAsync(db, definition, "Python", "python", cancellationToken).ConfigureAwait(false);
                value = await executionHost.InvokePythonAsync(definition, compiler, parameters, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                value = await executionHost.InvokeLoadedAsync(definition, parameters, cancellationToken).ConfigureAwait(false);
            }
            logger.LogInformation("Runtime extension function {FunctionName} completed for operation {OperationId}; executable content and parameters omitted from logs.", functionName, request.OperationId);
            return Success(functionName, request, ParseValue(value));
        }
        catch (OperationCanceledException exception)
        {
            logger.LogDebug(exception, "Runtime extension function {FunctionName} was cancelled.", functionName);
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Runtime extension function {FunctionName} failed; executable content and parameters omitted from logs.", functionName);
            return Failure(functionName, request, "ExecutionFailed", definitionSupport.Bound(exception.Message, 4000));
        }
    }

    private LocalAiModelInstallation? FindInstalledModel(string installationId)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var runtime = scope.ServiceProvider.GetRequiredService<ILocalAiRuntimeService>();
            return runtime.GetInstalledModels().FirstOrDefault(model => model.InstallationId == installationId);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("RuntimePluginService.FindInstalledModel failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <inheritdoc/>
    public RuntimePluginDefinition CreateFileReviewDraft()
    {
        try
        {
        using var source = typeof(RuntimePluginService).Assembly.GetManifestResourceStream("LocalGPT.FileReviewPlugin.cs")
            ?? throw new InvalidOperationException("The bundled file review example is unavailable.");
        using var reader = new StreamReader(source);
        return new RuntimePluginDefinition
        {
            Name = "File review · one proposed edit",
            FunctionName = "plugin.file_review",
            Purpose = "Preview one unique text replacement in an approved excerpt. Returns the edit and UTF-8 text hashes. Never writes a file.",
            SafetyNotes = "Managed code runs inside LocalGPT. Review the source before loading. This example takes text only. Verify the current source and request separate approval for any write.",
            Kind = RuntimePluginKind.CompiledAssembly,
            EntryAssemblyName = RuntimePluginDefinitionSupport.GeneratedAssemblyName,
            EntryTypeName = "LocalGptUserRuntimePlugin",
            IsEnabled = false,
            AvailableToAi = false,
            SupportsAutomaticInvocation = false,
            RequiresHumanConfirmation = true,
            IsReadOnly = false,
            SourceCode = reader.ReadToEnd(),
            ParameterSchemaJson = """
                {
                  "type":"object",
                  "properties":{
                    "source":{"type":"string","minLength":1,"maxLength":32768},
                    "find":{"type":"string","minLength":1,"maxLength":2048},
                    "replacement":{"type":"string","maxLength":2048}
                  },
                  "required":["source","find","replacement"],
                  "additionalProperties":false
                }
                """
        };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("RuntimePluginService.CreateFileReviewDraft failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Retrieves template as part of the runtime plugin service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <inheritdoc />
    public string GetTemplate(RuntimePluginKind kind)
    {
        try
        {
            var template = kind switch
            {
                RuntimePluginKind.CSharpScript => "var name = parameters.TryGetProperty(\"name\", out var value) ? value.GetString() : \"world\";\nreturn $\"Hello {name} from a LocalGPT runtime extension.\";",
                RuntimePluginKind.Python => "import json\nimport sys\n\n# Input arrives from the approved DXFunction request.\nparameters = json.load(sys.stdin)\nprint(json.dumps({\"ok\": True, \"parameters\": parameters}))",
                RuntimePluginKind.JavaScript => "let input = '';\nprocess.stdin.setEncoding('utf8');\nprocess.stdin.on('data', chunk => input += chunk);\nprocess.stdin.on('end', () => {\n  const parameters = input ? JSON.parse(input) : {};\n  process.stdout.write(JSON.stringify({ ok: true, parameters }));\n});",
                RuntimePluginKind.CompiledAssembly => """
                    using LocalGPT.PluginContracts;
                    using Microsoft.Extensions.Hosting;
                    using System.Text.Json;

                    public sealed class LocalGptUserRuntimePlugin : ILocalGptRuntimePlugin, IHostedService
                    {
                        private bool started;

                        public Task StartAsync(CancellationToken cancellationToken)
                        {
                            started = true;
                            return Task.CompletedTask;
                        }

                        public Task StopAsync(CancellationToken cancellationToken)
                        {
                            started = false;
                            return Task.CompletedTask;
                        }

                        public Task<string> ExecuteAsync(JsonElement parameters, CancellationToken cancellationToken)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            if (!started)
                                throw new InvalidOperationException("The plugin service is stopped.");
                            var name = parameters.TryGetProperty("name", out var value) && value.ValueKind == JsonValueKind.String
                                ? value.GetString() : "world";
                            return Task.FromResult(JsonSerializer.Serialize(new { started, name }));
                        }
                    }
                    """,
                RuntimePluginKind.HyperlightWebAssembly => HyperlightWebAssemblyPluginHost.StarterSource,
                _ => string.Empty
            };
            logger.LogDebug("Returned runtime extension starter template for kind {PluginKind}.", kind);
            return template;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Creating runtime extension starter template for kind {PluginKind} failed.", kind);
            throw;
        }
    }

    /// <summary>
    /// Resolves compiler as part of the runtime plugin service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="db">Database value supplied to the runtime plugin operation and used when producing its result.</param>
    /// <param name="definition">Definition value supplied to the runtime plugin operation and used when producing its result.</param>
    /// <param name="language">Language value supplied to the runtime plugin operation and used when producing its result.</param>
    /// <param name="profileKey">Profile key value supplied to the runtime plugin operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The project compiler installation produced by the operation.</returns>
    private async Task<ProjectCompilerInstallation> ResolveCompilerAsync(LocalGptMemoryDbContext db, RuntimePluginDefinition definition, string language, string profileKey, CancellationToken cancellationToken)
    {
        try
        {
            ProjectCompilerInstallation? compiler = null;
            if (definition.CompilerInstallationId.HasValue)
            {
                compiler = await db.ProjectCompilerInstallations.AsNoTracking()
                    .SingleOrDefaultAsync(item => item.Id == definition.CompilerInstallationId && item.IsEnabled, cancellationToken)
                    .ConfigureAwait(false);
                if (compiler is not null
                    && !compiler.KnowledgeProfileKey.Equals(profileKey, StringComparison.OrdinalIgnoreCase)
                    && !compiler.Language.Equals(language, StringComparison.OrdinalIgnoreCase))
                {
                    throw new PluginToolchainException($"The selected toolchain is not compatible with this {language} runtime extension. Choose a matching validated compiler/runtime in Setup → Toolchains.");
                }
            }

            compiler ??= await db.ProjectCompilerInstallations.AsNoTracking()
                .Where(item => item.IsEnabled && item.KnowledgeProfileKey == profileKey)
                .OrderByDescending(item => item.LastValidationSucceeded)
                .ThenByDescending(item => item.IsDefaultForLanguage)
                .FirstOrDefaultAsync(cancellationToken)
                .ConfigureAwait(false);
            compiler ??= await db.ProjectCompilerInstallations.AsNoTracking()
                .Where(item => item.IsEnabled && item.IsDefaultForLanguage && item.Language == language)
                .OrderByDescending(item => item.LastValidationSucceeded)
                .FirstOrDefaultAsync(cancellationToken)
                .ConfigureAwait(false);
            if (compiler is null)
                throw new PluginToolchainException($"No default {language} toolchain is configured. Select a validated compiler or runtime for this plugin, or discover and validate one in Setup → Toolchains.");
            if (!compiler.LastValidationSucceeded)
                throw new PluginToolchainException($"The selected {language} toolchain has not passed validation. Rediscover/validate it in Setup → Toolchains before building this runtime extension.");
            logger.LogDebug("Resolved configured {Language} toolchain {CompilerId} for runtime extension {PluginId}; executable path omitted from logs.", language, compiler.Id, definition.Id);
            return compiler;
        }
        catch (OperationCanceledException exception)
        {
            logger.LogDebug(exception, "Resolving a configured {Language} toolchain for runtime extension {PluginId} was cancelled.", language, definition.Id);
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Resolving a configured {Language} toolchain for runtime extension {PluginId} failed; executable path omitted from logs.", language, definition.Id);
            throw;
        }
    }

    private sealed class PluginToolchainException(string message) : InvalidOperationException(message);

    /// <summary>
    /// Performs to descriptor as part of the runtime plugin service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="definition">Definition value supplied to the runtime plugin operation and used when producing its result.</param>
    /// <returns>The dxaichat function info produced by the operation.</returns>
    private DxaichatFunctionInfo ToDescriptor(RuntimePluginDefinition definition)
    {
        try
        {
            var descriptor = new DxaichatFunctionInfo(
                definition.FunctionName,
                "RUNTIME",
                $"runtime-plugin:{definition.Id:N}",
                definition.Purpose,
                "Parameters follow the persisted JSON schema for this user runtime extension.",
                definition.SafetyNotes,
                definition.IsReadOnly,
                definition.AvailableToAi,
                definition.RequiresHumanConfirmation,
                true,
                definition.SupportsAutomaticInvocation,
                "RuntimePlugin",
                definitionSupport.GetInvocationSchema(definition),
                false,
                definition.RequiresHumanConfirmation,
                definition.RequiresHumanConfirmation);
            logger.LogDebug("Created runtime extension descriptor for {FunctionName}.", definition.FunctionName);
            return descriptor;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Creating runtime extension descriptor for {FunctionName} failed.", definition.FunctionName);
            throw;
        }
    }

    /// <summary>
    /// Parses parameters as part of the runtime plugin service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="parameters">Parameters value supplied to the runtime plugin operation and used when producing its result.</param>
    /// <returns>The JSON element produced by the operation.</returns>
    private JsonElement ParseParameters(JsonElement parameters)
    {
        try
        {
            if (parameters.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
            {
                using var empty = JsonDocument.Parse("{}");
                logger.LogDebug("Normalized empty runtime extension parameters.");
                return empty.RootElement.Clone();
            }
            logger.LogDebug("Cloned runtime extension parameters without logging their content.");
            return parameters.Clone();
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Preparing runtime extension parameters failed; parameter content omitted from logs.");
            throw;
        }
    }

    /// <summary>
    /// Parses value as part of the runtime plugin service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="value">Value value supplied to the runtime plugin operation and used when producing its result.</param>
    /// <returns>The object produced by the operation.</returns>
    private object? ParseValue(string value)
    {
        try
        {
            var trimmed = value?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(trimmed))
                return string.Empty;
            try { return JsonSerializer.Deserialize<JsonElement>(trimmed); }
            catch (JsonException) { return trimmed; }
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Parsing runtime extension output failed; output content omitted from logs.");
            throw;
        }
    }

    /// <summary>
    /// Performs success as part of the runtime plugin service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="functionName">Function name value supplied to the runtime plugin operation and used when producing its result.</param>
    /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
    /// <param name="value">Value value supplied to the runtime plugin operation and used when producing its result.</param>
    /// <returns>The DevExpress AI function invocation result produced by the operation.</returns>
    private DxAiFunctionInvocationResult Success(string functionName, DxAiFunctionInvocationRequest request, object? value)
    {
        try
        {
            logger.LogDebug("Creating completed runtime extension result for {FunctionName}.", functionName);
            return new DxAiFunctionInvocationResult { FunctionName = functionName, OperationId = request.OperationId ?? Guid.NewGuid(), Succeeded = true, Status = "Completed", Value = value };
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Creating completed runtime extension result for {FunctionName} failed.", functionName);
            throw;
        }
    }

    /// <summary>
    /// Performs failure as part of the runtime plugin service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="functionName">Function name value supplied to the runtime plugin operation and used when producing its result.</param>
    /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
    /// <param name="status">Status value supplied to the runtime plugin operation and used when producing its result.</param>
    /// <param name="error">Error value supplied to the runtime plugin operation and used when producing its result.</param>
    /// <returns>The DevExpress AI function invocation result produced by the operation.</returns>
    private DxAiFunctionInvocationResult Failure(string functionName, DxAiFunctionInvocationRequest request, string status, string error)
    {
        try
        {
            logger.LogDebug("Creating runtime extension failure result for {FunctionName} with status {Status}.", functionName, status);
            return new DxAiFunctionInvocationResult { FunctionName = functionName, OperationId = request.OperationId ?? Guid.NewGuid(), Status = status, Error = error };
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Creating runtime extension failure result for {FunctionName} failed.", functionName);
            throw;
        }
    }
}
