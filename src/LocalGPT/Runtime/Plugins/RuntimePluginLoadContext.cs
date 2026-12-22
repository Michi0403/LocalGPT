using LocalGPT.PluginContracts;
using System.Reflection;
using System.Runtime.Loader;

namespace LocalGPT.Runtime.Plugins;

/// <summary>Isolated load context for one trusted compiled runtime plugin.</summary>
internal sealed class RuntimePluginLoadContext : AssemblyLoadContext
{
    /// <summary>Reports failures without recording request or document contents.</summary>
    private readonly ILogger diagnosticLogger;
    /// <summary>
    /// Stores the assembly dependency resolver dependency used by <see cref="RuntimePluginLoadContext"/> to delegate that application responsibility to its owning collaborator.
    /// </summary>
    private readonly AssemblyDependencyResolver resolver;
    /// <summary>
    /// Stores the internal contract assembly name state used by <see cref="RuntimePluginLoadContext"/> while executing its surrounding workflow.
    /// </summary>
    private readonly string ContractAssemblyName = typeof(ILocalGptRuntimePlugin).Assembly.GetName().Name ?? "LocalGPT.PluginContracts";

    /// <summary>Creates a collectible plugin load context for the supplied entry assembly.</summary>
    /// <param name="pluginPath">Absolute plugin entry assembly path.</param>
    /// <param name="diagnosticLogger">Logger supplied by the owning scope.</param>
    public RuntimePluginLoadContext(ILogger diagnosticLogger, string pluginPath) : base(isCollectible: true)
    {
        this.diagnosticLogger = diagnosticLogger;
        resolver = new AssemblyDependencyResolver(pluginPath);
    }

    /// <summary>Resolves managed plugin dependencies while keeping the shared contract in the host context.</summary>
    /// <param name="assemblyName">Assembly requested by the plugin.</param>
    /// <returns>The resolved assembly, or <see langword="null"/> to fall back to the default load context.</returns>
    protected override Assembly? Load(AssemblyName assemblyName)
    {
        try
        {
            if (string.Equals(assemblyName.Name, ContractAssemblyName, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(assemblyName.Name, typeof(IHostedService).Assembly.GetName().Name, StringComparison.OrdinalIgnoreCase))
                return null;
            var path = resolver.ResolveAssemblyToPath(assemblyName);
            if (string.IsNullOrWhiteSpace(path))
                return null;
            using var stream = File.OpenRead(path);
            return LoadFromStream(stream);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("RuntimePluginLoadContext.Load failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Loads unmanaged dll for <see cref="RuntimePluginLoadContext"/>, keeping the operation consistent with the state and invariants of the surrounding runtime plugin load context workflow.
    /// </summary>
    /// <param name="unmanagedDllName">Native library name requested by the plugin.</param>
    /// <returns>A native library handle, or zero when the default resolver should continue.</returns>
    protected override nint LoadUnmanagedDll(string unmanagedDllName)
    {
        try
        {
            var path = resolver.ResolveUnmanagedDllToPath(unmanagedDllName);
            return string.IsNullOrWhiteSpace(path) ? nint.Zero : LoadUnmanagedDllFromPath(path);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("RuntimePluginLoadContext.LoadUnmanagedDll failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
