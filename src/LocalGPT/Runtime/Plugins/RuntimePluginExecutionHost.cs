using LocalGPT.BusinessObjects;
using LocalGPT.PluginContracts;
using LocalGPT.Interfaces;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace LocalGPT.Runtime.Plugins;

/// <summary>Materializes, builds, loads, unloads, and invokes executable runtime-extension payloads.</summary>
/// <param name="definitionSupport">Validation and bounded-text helpers shared with the persistence service.</param>
/// <param name="pythonJobs">Python job orchestration service dependency used by the runtime plugin execution host workflow to provide the corresponding application capability.</param>
/// <param name="scopeFactory">Creates an owned DI scope for each active managed plugin.</param>
/// <param name="logger">Records lifecycle diagnostics without capturing plugin source or parameters.</param>
public sealed class RuntimePluginExecutionHost(RuntimePluginDefinitionSupport definitionSupport, IPythonJobOrchestrationService pythonJobs,
    IServiceScopeFactory scopeFactory, ILogger<RuntimePluginExecutionHost> logger)
{
    /// <summary>
    /// Stores the in-memory loaded plugins collection maintained internally by <see cref="RuntimePluginExecutionHost"/> for its current workflow state.
    /// </summary>
    private readonly ConcurrentDictionary<Guid, LoadedRuntimePlugin> loadedPlugins = new();

    /// <summary>Builds a persisted C# script through the selected configured .NET toolchain and loads its generated assembly.</summary>
    /// <param name="definition">Definition value supplied to the runtime plugin execution host operation and used when producing its result.</param>
    /// <param name="compiler">Compiler value supplied to the runtime plugin execution host operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The runtime plugin build result produced by the operation.</returns>
    public async Task<RuntimePluginBuildResult> BuildCSharpAsync(RuntimePluginDefinition definition, ProjectCompilerInstallation compiler, CancellationToken cancellationToken)
    {
        try
        {
        var source = $$"""
using LocalGPT.PluginContracts;
using System.Text.Json;

public sealed class LocalGptUserRuntimePlugin : ILocalGptRuntimePlugin
{
    public async Task<string> ExecuteAsync(JsonElement parameters, CancellationToken cancellationToken = default)
    {
{{Indent(definition.SourceCode, 8)}}
    }
}
""";
        await UnloadAsync(definition.Id, cancellationToken).ConfigureAwait(false);
        var (assemblyPath, message) = await CompileCSharpAsync(definition.Id, source, compiler, cancellationToken).ConfigureAwait(false);
        if (assemblyPath is null)
            return Failure(definition.Id, "BuildFailed", message);
        await LoadAssemblyAsync(definition, assemblyPath, "LocalGptUserRuntimePlugin", cancellationToken).ConfigureAwait(false);
        return Success(definition.Id, "Loaded", "C# runtime extension compiled and loaded.");
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("RuntimePluginExecutionHost.BuildCSharpAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal async Task<(RuntimePluginBuildResult Result, string? Payload)> BuildCSharpPackageAsync(
        RuntimePluginDefinition definition, ProjectCompilerInstallation compiler, CancellationToken cancellationToken)
    {
        try
        {
            var (assemblyPath, message) = await CompileCSharpAsync(definition.Id, definition.SourceCode, compiler, cancellationToken).ConfigureAwait(false);
            if (assemblyPath is null)
                return (Failure(definition.Id, "BuildFailed", message), null);
            using var buffer = new MemoryStream();
            using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
            {
                foreach (var file in Directory.EnumerateFiles(Path.GetDirectoryName(assemblyPath)!).Order(StringComparer.Ordinal))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    archive.CreateEntryFromFile(file, Path.GetFileName(file));
                }
            }
            if (buffer.Length > RuntimePluginDefinitionSupport.MaximumManagedPackageBytes)
                return (Failure(definition.Id, "BuildFailed", "The generated package exceeds 16 MiB."), null);
            return (Success(definition.Id, "Built", "Plugin package built. Self-sign it before loading."),
                Convert.ToBase64String(buffer.GetBuffer(), 0, (int)buffer.Length));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("RuntimePluginExecutionHost.BuildCSharpPackageAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<(string? AssemblyPath, string Message)> CompileCSharpAsync(Guid id, string source,
        ProjectCompilerInstallation compiler, CancellationToken cancellationToken)
    {
        try
        {
        var root = PrepareRoot(id);
        var projectPath = Path.Combine(root, "RuntimePlugin.csproj");
        var sourcePath = Path.Combine(root, "RuntimePlugin.cs");
        var contractPath = typeof(ILocalGptRuntimePlugin).Assembly.Location;
        var project = $$"""
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <EnableDynamicLoading>true</EnableDynamicLoading>
    <AssemblyName>LocalGptUserRuntimePlugin</AssemblyName>
  </PropertyGroup>
  <ItemGroup>
    <FrameworkReference Include="Microsoft.AspNetCore.App" />
    <Reference Include="LocalGPT.PluginContracts">
      <HintPath>{{System.Security.SecurityElement.Escape(contractPath)}}</HintPath>
      <Private>false</Private>
    </Reference>
  </ItemGroup>
</Project>
""";
        await File.WriteAllTextAsync(sourcePath, source, new UTF8Encoding(false), cancellationToken).ConfigureAwait(false);
        await File.WriteAllTextAsync(projectPath, project, new UTF8Encoding(false), cancellationToken).ConfigureAwait(false);
        var run = await RunProcessAsync(compiler, root, ["build", projectPath, "--configuration", "Release", "--nologo"], string.Empty, cancellationToken).ConfigureAwait(false);
        if (run.ExitCode != 0)
            return (null, definitionSupport.Bound(string.IsNullOrWhiteSpace(run.StandardError) ? run.StandardOutput : run.StandardError, 4000));
        var assemblyPath = Path.Combine(root, "bin", "Release", "net10.0", RuntimePluginDefinitionSupport.GeneratedAssemblyName);
        return File.Exists(assemblyPath)
            ? (assemblyPath, string.Empty)
            : (null, "The configured .NET toolchain completed without producing the expected runtime plugin assembly.");
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("RuntimePluginExecutionHost.CompileCSharpAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Materializes and loads a user-supplied compiled plugin ZIP into an isolated collectible load context.</summary>
    /// <param name="definition">Definition value supplied to the runtime plugin execution host operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The runtime plugin build result produced by the operation.</returns>
    public async Task<RuntimePluginBuildResult> LoadCompiledPackageAsync(RuntimePluginDefinition definition, CancellationToken cancellationToken)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(definition.PackagePayloadBase64))
                return Failure(definition.Id, "PackageMissing", "Compiled plugins require a persisted base64 ZIP payload.");
            if (string.IsNullOrWhiteSpace(definition.EntryAssemblyName) || string.IsNullOrWhiteSpace(definition.EntryTypeName))
                return Failure(definition.Id, "EntryPointMissing", "Compiled plugins require both entry assembly and entry type names.");
            await UnloadAsync(definition.Id, cancellationToken).ConfigureAwait(false);
            var root = PrepareRoot(definition.Id);
            var bytes = Convert.FromBase64String(definition.PackagePayloadBase64);
            var memory = new MemoryStream(bytes, writable: false);
            await using (memory.ConfigureAwait(false))
            {
                using var archive = new ZipArchive(memory, ZipArchiveMode.Read, leaveOpen: false);
                if (archive.Entries.Count > 4096)
                    throw new InvalidDataException("Plugin package contains too many archive entries.");
                long totalBytes = 0;
                var destinations = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var prefix = root + Path.DirectorySeparatorChar;
                var buffer = new byte[81920];
                foreach (var entry in archive.Entries)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var name = entry.FullName.TrimEnd('/');
                    if ((entry.ExternalAttributes >> 16 & 0xF000) == 0xA000 ||
                        (entry.ExternalAttributes & (int)FileAttributes.ReparsePoint) != 0 ||
                        name.IndexOfAny(['\\', ':', '\0']) >= 0 ||
                        name.Split('/').Any(part => part.Length == 0 || part.EndsWith('.') || part.EndsWith(' ')))
                        throw new InvalidDataException("Plugin package contains an invalid path or link.");
                    var target = Path.GetFullPath(Path.Combine(root, name));
                    if (!target.StartsWith(prefix, StringComparison.Ordinal) || !destinations.Add(target))
                        throw new InvalidDataException("Plugin package contains an unsafe or duplicate archive path.");
                    if (entry.FullName.EndsWith('/'))
                        continue;
                    if (entry.Length > 128L * 1024 * 1024 - totalBytes)
                        throw new InvalidDataException("Plugin package exceeds the extracted size limit.");
                    totalBytes += entry.Length;
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    var source = entry.Open();
                    await using (source.ConfigureAwait(false))
                    {
                        var destination = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true);
                        await using (destination.ConfigureAwait(false))
                        {
                            var remaining = entry.Length;
                            while (remaining > 0)
                            {
                                var chunk = buffer.AsMemory(0, (int)Math.Min(remaining, buffer.Length));
                                await source.ReadExactlyAsync(chunk, cancellationToken).ConfigureAwait(false);
                                await destination.WriteAsync(chunk, cancellationToken).ConfigureAwait(false);
                                remaining -= chunk.Length;
                            }
                            if (await source.ReadAsync(buffer.AsMemory(0, 1), cancellationToken).ConfigureAwait(false) != 0)
                                throw new InvalidDataException("Plugin archive entry exceeds its declared size.");
                        }
                    }
                }
            }
            var assemblies = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
                .Where(file => string.Equals(Path.GetFileName(file), definition.EntryAssemblyName, StringComparison.OrdinalIgnoreCase))
                .Take(2).ToArray();
            if (assemblies.Length != 1)
                throw new InvalidDataException("The package must contain exactly one entry assembly matching the definition.");
            await LoadAssemblyAsync(definition, assemblies[0], definition.EntryTypeName, cancellationToken).ConfigureAwait(false);
            return Success(definition.Id, "Loaded", "Verified .NET plugin loaded. Its hosted service has started if the entry type implements IHostedService.");
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("RuntimePluginExecutionHost.LoadCompiledPackageAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Validates that the configured JavaScript runtime can start before the script is exposed for invocation.</summary>
    /// <param name="definition">Definition value supplied to the runtime plugin execution host operation and used when producing its result.</param>
    /// <param name="compiler">Compiler value supplied to the runtime plugin execution host operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The runtime plugin build result produced by the operation.</returns>
    public async Task<RuntimePluginBuildResult> ValidateJavaScriptRuntimeAsync(RuntimePluginDefinition definition, ProjectCompilerInstallation compiler, CancellationToken cancellationToken)
    {
        try
        {
            var root = PrepareRoot(definition.Id);
            await File.WriteAllTextAsync(Path.Combine(root, "plugin.js"), definition.SourceCode, new UTF8Encoding(false), cancellationToken).ConfigureAwait(false);
            var args = SplitArguments(string.IsNullOrWhiteSpace(compiler.ValidationArguments) ? "--version" : compiler.ValidationArguments);
            var run = await RunProcessAsync(compiler, root, args, string.Empty, cancellationToken).ConfigureAwait(false);
            return run.ExitCode == 0
                ? Success(definition.Id, "Ready", $"JavaScript runtime validated: {definitionSupport.Bound(run.StandardOutput.Trim(), 500)}")
                : Failure(definition.Id, "RuntimeValidationFailed", definitionSupport.Bound(run.StandardError, 4000));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("RuntimePluginExecutionHost.ValidateJavaScriptRuntimeAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Validates approved Python source without running it; subsequent execution is isolated and monitored.</summary>
    /// <param name="definition">Definition value supplied to the runtime plugin execution host operation and used when producing its result.</param>
    /// <param name="compiler">Compiler value supplied to the runtime plugin execution host operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The runtime plugin build result produced by the operation.</returns>
    public async Task<RuntimePluginBuildResult> ValidatePythonRuntimeAsync(RuntimePluginDefinition definition, ProjectCompilerInstallation compiler, CancellationToken cancellationToken)
    {
        try
        {
            var root = PrepareRoot(definition.Id);
            var script = Path.Combine(root, "plugin.py");
            await File.WriteAllTextAsync(script, definition.SourceCode, new UTF8Encoding(false), cancellationToken).ConfigureAwait(false);
            var run = await RunProcessAsync(compiler, root, ["-m", "py_compile", script], string.Empty, cancellationToken).ConfigureAwait(false);
            return run.ExitCode == 0
                ? Success(definition.Id, "Ready", "Python source syntax checked through the selected validated toolchain. Execution still requires normal DXFunction approval.")
                : Failure(definition.Id, "SyntaxInvalid", definitionSupport.Bound(run.StandardError, 4000));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("RuntimePluginExecutionHost.ValidatePythonRuntimeAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Runs only the saved, explicitly approved Python plugin through the shared supervised process lane.</summary>
    /// <param name="definition">Definition value supplied to the runtime plugin execution host operation and used when producing its result.</param>
    /// <param name="compiler">Compiler value supplied to the runtime plugin execution host operation and used when producing its result.</param>
    /// <param name="parameters">Parameters value supplied to the runtime plugin execution host operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The string produced by the operation.</returns>
    public async Task<string> InvokePythonAsync(RuntimePluginDefinition definition, ProjectCompilerInstallation compiler, JsonElement parameters, CancellationToken cancellationToken)
    {
        try
        {
            var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LocalGPT", "RuntimePlugins", definition.Id.ToString("N"));
            var script = Path.Combine(root, "plugin.py");
            if (!File.Exists(script) || definition.ContentHash != definitionSupport.HashContent(definition)
                || !string.Equals(File.ReadAllText(script), definition.SourceCode, StringComparison.Ordinal))
                throw new InvalidOperationException("This Python plugin has changed since validation. Build/load and approve the current revision before invocation.");
            var run = await pythonJobs.RunApprovedPythonPluginAsync(compiler, script, parameters, cancellationToken).ConfigureAwait(false);
            if (run.ExitCode != 0)
                throw new InvalidOperationException("The approved Python process exited unsuccessfully. Review the Python tasks workbench for its status.");
            return run.Output.Trim();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("RuntimePluginExecutionHost.InvokePythonAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Invokes a loaded .NET runtime extension.</summary>
    /// <param name="definition">Definition value supplied to the runtime plugin execution host operation and used when producing its result.</param>
    /// <param name="parameters">Parameters value supplied to the runtime plugin execution host operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The string produced by the operation.</returns>
    public async Task<string> InvokeLoadedAsync(RuntimePluginDefinition definition, JsonElement parameters, CancellationToken cancellationToken)
    {
        try
        {
            if (!loadedPlugins.TryGetValue(definition.Id, out var loaded))
                throw new InvalidOperationException("The runtime extension is not loaded. Use Setup → Toolchains → Runtime extensions → Build / load first.");
            await loaded.InvocationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (!loadedPlugins.TryGetValue(definition.Id, out var current) || !ReferenceEquals(loaded, current) ||
                    !string.Equals(loaded.ContentHash, definition.ContentHash, StringComparison.Ordinal))
                    throw new InvalidOperationException("The runtime extension was unloaded before execution started.");
                return await loaded.Instance.ExecuteAsync(parameters, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                loaded.InvocationGate.Release();
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("RuntimePluginExecutionHost.InvokeLoadedAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Invokes a persisted JavaScript extension through its selected configured runtime.</summary>
    /// <param name="definition">Definition value supplied to the runtime plugin execution host operation and used when producing its result.</param>
    /// <param name="compiler">Compiler value supplied to the runtime plugin execution host operation and used when producing its result.</param>
    /// <param name="parameters">Parameters value supplied to the runtime plugin execution host operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The string produced by the operation.</returns>
    public async Task<string> InvokeJavaScriptAsync(RuntimePluginDefinition definition, ProjectCompilerInstallation compiler, JsonElement parameters, CancellationToken cancellationToken)
    {
        try
        {
            var root = PrepareRoot(definition.Id);
            var script = Path.Combine(root, "plugin.js");
            if (!File.Exists(script))
                await File.WriteAllTextAsync(script, definition.SourceCode, new UTF8Encoding(false), cancellationToken).ConfigureAwait(false);
            var run = await RunProcessAsync(compiler, root, [script], parameters.GetRawText(), cancellationToken).ConfigureAwait(false);
            if (run.ExitCode != 0)
                throw new InvalidOperationException(definitionSupport.Bound(run.StandardError, 4000));
            return run.StandardOutput.Trim();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("RuntimePluginExecutionHost.InvokeJavaScriptAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal bool IsLoaded(Guid id)
    {
        try
        {
            return loadedPlugins.ContainsKey(id);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("RuntimePluginExecutionHost.IsLoaded failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal async Task UnloadAsync(Guid id, CancellationToken cancellationToken)
    {
        try
        {
            if (!loadedPlugins.TryGetValue(id, out var loaded))
                return;
            await loaded.InvocationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (!loadedPlugins.TryRemove(new KeyValuePair<Guid, LoadedRuntimePlugin>(id, loaded)))
                    return;
                await ReleaseAsync(loaded, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                loaded.InvocationGate.Release();
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("RuntimePluginExecutionHost.UnloadAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal async Task StopAllAsync(CancellationToken cancellationToken)
    {
        try
        {
            foreach (var id in loadedPlugins.Keys)
            {
                try { await UnloadAsync(id, cancellationToken).ConfigureAwait(false); }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    logger.LogError("A hosted runtime plugin could not stop cleanly. Plugin ID {PluginId}.", id);
                }
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("RuntimePluginExecutionHost.StopAllAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Loads assembly for <see cref="RuntimePluginExecutionHost"/>, keeping the operation consistent with the state and invariants of the surrounding runtime plugin execution host workflow.
    /// </summary>
    /// <param name="definition">Definition value supplied to the runtime plugin execution host operation and used when producing its result.</param>
    /// <param name="assemblyPath">Assembly path value supplied to the runtime plugin execution host operation and used when producing its result.</param>
    /// <param name="typeName">Type name value supplied to the runtime plugin execution host operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancels startup before the plugin is made available.</param>
    private async Task LoadAssemblyAsync(RuntimePluginDefinition definition, string assemblyPath, string typeName, CancellationToken cancellationToken)
    {
        await UnloadAsync(definition.Id, cancellationToken).ConfigureAwait(false);
        var context = new RuntimePluginLoadContext(logger, assemblyPath);
        var scope = scopeFactory.CreateAsyncScope();
        LoadedRuntimePlugin? loaded = null;
        try
        {
            using var assemblyStream = File.OpenRead(assemblyPath);
            var assembly = context.LoadFromStream(assemblyStream);
            var type = assembly.GetType(typeName, throwOnError: true, ignoreCase: false)
                ?? throw new InvalidOperationException($"Plugin entry type '{typeName}' was not found.");
            if (!typeof(ILocalGptRuntimePlugin).IsAssignableFrom(type))
                throw new InvalidOperationException($"Plugin entry type '{typeName}' does not implement {nameof(ILocalGptRuntimePlugin)}.");
            var instance = (ILocalGptRuntimePlugin)ActivatorUtilities.CreateInstance(scope.ServiceProvider, type);
            loaded = new LoadedRuntimePlugin(context, scope, instance, definitionSupport.HashContent(definition));
            if (instance is IHostedService hosted)
                await hosted.StartAsync(cancellationToken).ConfigureAwait(false);
            loadedPlugins[definition.Id] = loaded;
        }
        catch
        {
            if (loaded is null)
            {
                try { await scope.DisposeAsync().ConfigureAwait(false); }
                finally { context.Unload(); }
            }
            else
            {
                try { await ReleaseAsync(loaded, CancellationToken.None).ConfigureAwait(false); }
                catch { logger.LogError("Hosted runtime plugin cleanup after a failed start did not complete. Plugin ID {PluginId}.", definition.Id); }
            }
            throw;
        }
    }

    private async Task ReleaseAsync(LoadedRuntimePlugin loaded, CancellationToken cancellationToken)
    {
        try
        {
            try
            {
                if (loaded.Instance is IHostedService hosted)
                    await hosted.StopAsync(cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                try
                {
                    if (loaded.Instance is IAsyncDisposable asyncDisposable)
                        await asyncDisposable.DisposeAsync().ConfigureAwait(false);
                    else if (loaded.Instance is IDisposable disposable)
                        disposable.Dispose();
                }
                finally
                {
                    try { await loaded.Scope.DisposeAsync().ConfigureAwait(false); }
                    finally { loaded.Context.Unload(); }
                }
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("RuntimePluginExecutionHost.ReleaseAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Performs prepare root for <see cref="RuntimePluginExecutionHost"/>, keeping the operation consistent with the state and invariants of the surrounding runtime plugin execution host workflow.
    /// </summary>
    /// <param name="id">Identifier of the resource to use for this operation.</param>
    /// <returns>The string produced by the operation.</returns>
    private string PrepareRoot(Guid id)
    {
        try
        {
            var pluginsRoot = Directory.CreateDirectory(LocalGptApplicationDataPaths.ResolveUserPath("RuntimePlugins"));
            if (pluginsRoot.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new IOException("The runtime plugin directory cannot be a symbolic link.");
            var root = Path.Combine(pluginsRoot.FullName, id.ToString("N"));
            if (Directory.Exists(root))
            {
                if (File.GetAttributes(root).HasFlag(FileAttributes.ReparsePoint))
                    throw new IOException("The runtime plugin workspace cannot be a symbolic link.");
                Directory.Delete(root, recursive: true);
            }
            Directory.CreateDirectory(root);
            return root;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("RuntimePluginExecutionHost.PrepareRoot failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Performs run process for <see cref="RuntimePluginExecutionHost"/>, keeping the operation consistent with the state and invariants of the surrounding runtime plugin execution host workflow.
    /// </summary>
    /// <param name="compiler">Compiler value supplied to the runtime plugin execution host operation and used when producing its result.</param>
    /// <param name="workingDirectory">Working directory value supplied to the runtime plugin execution host operation and used when producing its result.</param>
    /// <param name="arguments">String dependency used by the runtime plugin execution host workflow to provide the corresponding application capability.</param>
    /// <param name="standardInput">Standard input value supplied to the runtime plugin execution host operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The process result produced by the operation.</returns>
    private async Task<ProcessResult> RunProcessAsync(ProjectCompilerInstallation compiler, string workingDirectory, IReadOnlyList<string> arguments, string standardInput, CancellationToken cancellationToken)
    {
        try
        {
            if (!File.Exists(compiler.ExecutablePath))
                throw new FileNotFoundException("Configured toolchain executable does not exist.", compiler.ExecutablePath);
            var start = new ProcessStartInfo
            {
                FileName = compiler.ExecutablePath,
                WorkingDirectory = string.IsNullOrWhiteSpace(workingDirectory) ? Path.GetDirectoryName(compiler.ExecutablePath)! : workingDirectory,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            foreach (var argument in arguments)
                start.ArgumentList.Add(argument);
            ApplyEnvironment(start, compiler.EnvironmentVariablesJson);
            using var process = new Process { StartInfo = start };
            if (!process.Start())
                throw new InvalidOperationException("Configured toolchain process could not be started.");
            if (!string.IsNullOrEmpty(standardInput))
                await process.StandardInput.WriteAsync(standardInput.AsMemory(), cancellationToken).ConfigureAwait(false);
            process.StandardInput.Close();
            var outputTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var errorTask = process.StandardError.ReadToEndAsync(cancellationToken);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromMinutes(5));
            try
            {
                await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                try { process.Kill(entireProcessTree: true); } catch { }
                throw new TimeoutException("Runtime extension toolchain process exceeded five minutes.");
            }
            return new ProcessResult(process.ExitCode, definitionSupport.Bound(await outputTask.ConfigureAwait(false), 16000), definitionSupport.Bound(await errorTask.ConfigureAwait(false), 16000));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("RuntimePluginExecutionHost.RunProcessAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Applies environment for <see cref="RuntimePluginExecutionHost"/>, keeping the operation consistent with the state and invariants of the surrounding runtime plugin execution host workflow.
    /// </summary>
    /// <param name="start">Start value supplied to the runtime plugin execution host operation and used when producing its result.</param>
    /// <param name="json">Json value supplied to the runtime plugin execution host operation and used when producing its result.</param>
    private void ApplyEnvironment(ProcessStartInfo start, string json)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(json))
                return;
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                return;
            foreach (var property in document.RootElement.EnumerateObject())
                start.Environment[property.Name] = property.Value.GetString() ?? string.Empty;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("RuntimePluginExecutionHost.ApplyEnvironment failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Performs split arguments for <see cref="RuntimePluginExecutionHost"/>, keeping the operation consistent with the state and invariants of the surrounding runtime plugin execution host workflow.
    /// </summary>
    /// <param name="text">Text value supplied to the runtime plugin execution host operation and used when producing its result.</param>
    /// <returns>The collection produced by the operation.</returns>
    private IReadOnlyList<string> SplitArguments(string text)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(text))
                return [];
            var result = new List<string>();
            var current = new StringBuilder();
            var quoted = false;
            foreach (var ch in text)
            {
                if (ch == '"') { quoted = !quoted; continue; }
                if (char.IsWhiteSpace(ch) && !quoted)
                {
                    if (current.Length > 0) { result.Add(current.ToString()); current.Clear(); }
                    continue;
                }
                current.Append(ch);
            }
            if (current.Length > 0)
                result.Add(current.ToString());
            return result;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("RuntimePluginExecutionHost.SplitArguments failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Performs indent for <see cref="RuntimePluginExecutionHost"/>, keeping the operation consistent with the state and invariants of the surrounding runtime plugin execution host workflow.
    /// </summary>
    /// <param name="source">Source value supplied to the runtime plugin execution host operation and used when producing its result.</param>
    /// <param name="spaces">Spaces value supplied to the runtime plugin execution host operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string Indent(string source, int spaces)
    {
        try
        {
            var prefix = new string(' ', spaces);
            return string.Join(Environment.NewLine, (source ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n').Select(line => prefix + line));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("RuntimePluginExecutionHost.Indent failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Performs success for <see cref="RuntimePluginExecutionHost"/>, keeping the operation consistent with the state and invariants of the surrounding runtime plugin execution host workflow.
    /// </summary>
    /// <param name="id">Identifier of the resource to use for this operation.</param>
    /// <param name="status">Status value supplied to the runtime plugin execution host operation and used when producing its result.</param>
    /// <param name="message">Message value supplied to the runtime plugin execution host operation and used when producing its result.</param>
    /// <returns>The runtime plugin build result produced by the operation.</returns>
    private RuntimePluginBuildResult Success(Guid id, string status, string message)
    {
        try
        {
            return new() { PluginId = id, Succeeded = true, Status = status, Message = message };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("RuntimePluginExecutionHost.Success failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
    /// <summary>
    /// Performs failure for <see cref="RuntimePluginExecutionHost"/>, keeping the operation consistent with the state and invariants of the surrounding runtime plugin execution host workflow.
    /// </summary>
    /// <param name="id">Identifier of the resource to use for this operation.</param>
    /// <param name="status">Status value supplied to the runtime plugin execution host operation and used when producing its result.</param>
    /// <param name="message">Message value supplied to the runtime plugin execution host operation and used when producing its result.</param>
    /// <returns>The runtime plugin build result produced by the operation.</returns>
    private RuntimePluginBuildResult Failure(Guid id, string status, string message)
    {
        try
        {
            return new() { PluginId = id, Status = status, Message = message };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("RuntimePluginExecutionHost.Failure failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
    /// <summary>
    /// Represents a loaded runtime plugin helper type nested within <see cref="RuntimePluginExecutionHost"/>, grouping the state or behavior used only by that containing workflow.
    /// </summary>
    /// <param name="Context">Context value supplied to the runtime plugin execution host operation and used when producing its result.</param>
    /// <param name="Scope">Owns the scoped host services for this plugin instance.</param>
    /// <param name="Instance">Local gpt runtime plugin dependency used by the runtime plugin execution host workflow to provide the corresponding application capability.</param>
    /// <param name="ContentHash">Materialized executable content hash.</param>
    private sealed record LoadedRuntimePlugin(RuntimePluginLoadContext Context, AsyncServiceScope Scope, ILocalGptRuntimePlugin Instance, string ContentHash)
    {
        internal SemaphoreSlim InvocationGate { get; } = new(1, 1);
    }
    /// <summary>
    /// Represents the outcome of process, carrying the data and status produced by the corresponding application operation.
    /// </summary>
    /// <param name="ExitCode">Exit code value supplied to the runtime plugin execution host operation and used when producing its result.</param>
    /// <param name="StandardOutput">Standard output value supplied to the runtime plugin execution host operation and used when producing its result.</param>
    /// <param name="StandardError">Standard error value supplied to the runtime plugin execution host operation and used when producing its result.</param>
    private sealed record ProcessResult(int ExitCode, string StandardOutput, string StandardError);
}
