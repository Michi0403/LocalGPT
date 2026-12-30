using System.Diagnostics;
using LocalGPT.Hyperlight;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;

namespace LocalGPT.Services;

/// <summary>
/// Hyperlight Unikraft (`hluk`) provider. The guest has no network or host mounts by default.
/// The CLI receives only one temporary source file; it never launches Python, dotnet, or a shell on the host.
/// </summary>
public sealed class HyperlightUnikraftSessionSandboxProvider(ILogger<HyperlightUnikraftSessionSandboxProvider> diagnosticLogger, IPlatformRuntimeService platformRuntime,
    HyperlightRuntimeBundle? runtimeBundle = null, HyperlightHost? hypervisor = null) : ISessionSandboxExecutionProvider
{
    private readonly HyperlightRuntimeBundle bundle = runtimeBundle ?? new(AppContext.BaseDirectory,
        LocalGptApplicationDataPaths.ResolveUserPath("hyperlight-packages"), platformRuntime.GetNativeExecutableName("hluk"));
    private readonly HyperlightHost host = hypervisor ?? new();

    internal IEnumerable<SessionSandboxRuntimeReadiness> GetRuntimeReadiness()
    {
        try
        {
            var blocker = bundle.Supported ? host.GetBlocker() : bundle.UnsupportedMessage;
            var configuredPath = Environment.GetEnvironmentVariable("LOCALGPT_HLUK_PATH");
            var customLauncher = !string.IsNullOrWhiteSpace(configuredPath);
            if (blocker is null && customLauncher && (!Path.IsPathFullyQualified(configuredPath!) || !File.Exists(configuredPath)))
                blocker = "LOCALGPT_HLUK_PATH must point to an existing absolute hluk executable path.";
            foreach (var language in Languages)
            {
                var reason = blocker;
                if (reason is null && !bundle.IsPresent(language.Runtime, customLauncher))
                    reason = "Open Install → Toolchains to download or repair the optional Hyperlight guests.";
                yield return new(language.DisplayName, language.Runtime, reason is null,
                    reason ?? "Files present and hypervisor available. SHA-256 is checked before each run.");
            }
        }
        finally
        {
            diagnosticLogger.LogTrace("HyperlightUnikraftSessionSandboxProvider.GetRuntimeReadiness enumeration ended.");
        }
    }

    /// <summary>Stable Hyperlight Unikraft provider ID.</summary>
    public string Id => "hyperlight-unikraft";

    /// <summary>Guest runtimes supported without any host-side execution fallback.</summary>
    public IReadOnlyList<SessionSandboxLanguage> Languages { get; } =
    [
        new("hyperlight-python", "hyperlight-unikraft", "Python · Hyperlight micro-VM", "python", ".py"),
        new("hyperlight-csharp", "hyperlight-unikraft", "C# · Hyperlight .NET JIT micro-VM", "dotnet-jit", ".cs"),
        new("hyperlight-powershell", "hyperlight-unikraft", "PowerShell · Hyperlight micro-VM", "powershell", ".ps1"),
        new("hyperlight-node", "hyperlight-unikraft", "JavaScript · Node.js 22 Hyperlight micro-VM", "node", ".js"),
        new("hyperlight-quickjs", "hyperlight-unikraft", "JavaScript · QuickJS Hyperlight micro-VM (fast start)", "quickjs", ".mjs"),
        new("hyperlight-php", "hyperlight-unikraft", "PHP 8.5 · Hyperlight micro-VM", "php", ".php"),
        new("hyperlight-java", "hyperlight-unikraft", "Java 25 · JShell Hyperlight micro-VM", "java", ".java"),
        new("hyperlight-bash", "hyperlight-unikraft", "Shell (BusyBox) · Hyperlight micro-VM", "bash", ".sh")
    ];

    /// <summary>Constructs a fail-closed argument-list invocation of hluk.</summary>
    public ProcessStartInfo PrepareLaunch(SessionSandboxLanguage language, string submittedSourcePath, string workingDirectory)
    {
        try
        {
            return PrepareIdentifiedLaunch(language, submittedSourcePath, workingDirectory).StartInfo;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("HyperlightUnikraftSessionSandboxProvider.PrepareLaunch failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Identifies the verified inputs supplied to the exact launch command.</summary>
    public (ProcessStartInfo StartInfo, SessionSandboxRuntimeIdentity? RuntimeIdentity) PrepareIdentifiedLaunch(
        SessionSandboxLanguage language, string submittedSourcePath, string workingDirectory)
    {
        try
        {
            if (!Languages.Contains(language))
                throw new InvalidOperationException("The selected language is not supplied by this isolated execution provider.");

            if (!bundle.Supported)
                throw new InvalidOperationException(bundle.UnsupportedMessage);
            if (host.GetBlocker() is { } blocker)
                throw new InvalidOperationException(blocker);
            var configuredPath = Environment.GetEnvironmentVariable("LOCALGPT_HLUK_PATH");
            if (!string.IsNullOrWhiteSpace(configuredPath) && (!Path.IsPathFullyQualified(configuredPath) || !File.Exists(configuredPath)))
                throw new InvalidOperationException("LOCALGPT_HLUK_PATH must point to an existing absolute hluk executable path.");
            var (executable, guestImage, imageHash, launcherHash) = bundle.ResolveGuest(language.Runtime,
                string.IsNullOrWhiteSpace(configuredPath) ? null : configuredPath);
            var start = new ProcessStartInfo
            {
                FileName = executable,
                // CreateProcessW reserves space for a trailing separator and NUL in its MAX_PATH
                // current directory. The guest image and staged source can still use long absolute paths.
                WorkingDirectory = platformRuntime.ToolchainPlatform == ToolchainPlatformKind.Windows && workingDirectory.Length >= 259
                    ? Environment.SystemDirectory : workingDirectory,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            // No --net, --net-allow, --mount, --port or exposed host functions.
            // The CLI imports the submitted source into the guest; no project files are passed.
            start.ArgumentList.Add("run");
            start.ArgumentList.Add("--initrd");
            start.ArgumentList.Add(guestImage);
            start.ArgumentList.Add("--scratch-mb");
            start.ArgumentList.Add(language.Runtime switch
            {
                "dotnet-jit" => "768",
                "powershell" => "1024",
                "java" => "1024",
                "node" => "512",
                _ => "256"
            });
            start.ArgumentList.Add(language.Runtime == "powershell"
                ? StagePowerShellBootstrap(submittedSourcePath, workingDirectory)
                : submittedSourcePath);

            // Avoid forwarding LocalGPT secrets/API tokens through the environment to a subprocess.
            // These variables are required to locate the trusted executable and per-user runtime image cache.
            start.Environment.Clear();
            foreach (var key in new[]
            {
                "PATH", "HOME", "USERPROFILE", "LOCALAPPDATA", "APPDATA", "XDG_CACHE_HOME",
                "XDG_DATA_HOME", "XDG_CONFIG_HOME", "TEMP", "TMP", "TMPDIR", "SYSTEMROOT",
                "WINDIR", "LANG", "LC_ALL", "HLUK_CACHE_DIR"
            })
            {
                var value = Environment.GetEnvironmentVariable(key);
                if (!string.IsNullOrWhiteSpace(value))
                    start.Environment[key] = value;
            }
            return (start, new(HyperlightRuntimeBundle.ProtocolVersion, imageHash, launcherHash));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("HyperlightUnikraftSessionSandboxProvider.PrepareIdentifiedLaunch failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private string StagePowerShellBootstrap(string sourcePath, string workingDirectory)
    {
        try
        {
            using var resource = typeof(HyperlightUnikraftSessionSandboxProvider).Assembly
                .GetManifestResourceStream("LocalGPT.HyperlightPowerShellBootstrap.ps1")
                ?? throw new InvalidOperationException("The PowerShell guest bootstrap is missing.");
            using var reader = new StreamReader(resource);
            var sourcePayload = Convert.ToBase64String(File.ReadAllBytes(sourcePath));
            var bootstrap = reader.ReadToEnd().Replace("__LOCALGPT_SCRIPT__", sourcePayload, StringComparison.Ordinal);
            var bootstrapPath = Path.Combine(workingDirectory, "hyperlight-powershell.ps1");
            File.WriteAllText(bootstrapPath, bootstrap);
            return bootstrapPath;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("HyperlightUnikraftSessionSandboxProvider.StagePowerShellBootstrap failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
