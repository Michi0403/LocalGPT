
using LocalGPT.Helper;
using LocalGPT.Hyperlight;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ProjectConsoleIdentity.Extensions;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

/// <summary>
/// Represents a program application type, grouping the state and behavior that belong to that domain concept.
/// </summary>
internal static class Program
{
    /// <summary>
    /// Defines the LocalGPT ZIP name constant used by <see cref="Program"/> so callers and internal logic share the same stable value.
    /// </summary>
    private const string LocalGptZipName = "LocalGPTByMichi0403.zip";
    /// <summary>
    /// Defines the LocalGPT setup ZIP name constant used by <see cref="Program"/> so callers and internal logic share the same stable value.
    /// </summary>
    private const string LocalGptSetupZipName = "LocalGPTSetupByMichi0403.zip";
    /// <summary>
    /// Stores the shared read-only HTTP value used by <see cref="Program"/> across instances of the containing type.
    /// </summary>
    private static readonly HttpClient Http = CreateHttpClient();

    /// <summary>Resolves the durable LocalGPT setup transcript path beneath the current per-user installation root, with a temporary fallback when necessary.</summary>
    /// <returns>An absolute writable path for LocalGPT setup diagnostics.</returns>
    private static string ResolveSetupLogPath()
    {
        try
        {
            var localAppData = global::LocalGPT.LocalGPTUserFolders.ResolveLocalApplicationData();
            if (!string.IsNullOrWhiteSpace(localAppData))
            {
                var root = Path.Combine(localAppData, "LocalGPT");
                Directory.CreateDirectory(root);
                var candidate = Path.Combine(root, "LocalGPT.Setup.log");
                using (File.Open(candidate, FileMode.Append, FileAccess.Write, FileShare.ReadWrite)) { }
                return candidate;
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"LocalGPT setup could not prepare its normal log directory: {exception.Message}");
        }

        var fallbackRoot = Path.Combine(Path.GetTempPath(), "LocalGPT");
        Directory.CreateDirectory(fallbackRoot);
        return Path.Combine(fallbackRoot, "LocalGPT.Setup.log");
    }

    /// <summary>Identifies the detached setup process, following the PublisherStudio installer update workflow.</summary>
    private const string DetachedSetupEnvironmentVariable = "LOCALGPT_SETUP_DETACHED";

    /// <summary>Restarts an installed Windows setup from a temporary executable so its own installation can be updated.</summary>
    /// <param name="args">Original user-provided setup options.</param>
    /// <returns>True if a detached setup process was started.</returns>
    private static bool TryStartDetachedSetup(string[] args)
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ||
            string.Equals(Environment.GetEnvironmentVariable(DetachedSetupEnvironmentVariable), "1", StringComparison.Ordinal))
            return false;

        var processPath = Environment.ProcessPath;
        var localAppData = global::LocalGPT.LocalGPTUserFolders.ResolveLocalApplicationData();
        if (string.IsNullOrWhiteSpace(processPath) || !File.Exists(processPath) || string.IsNullOrWhiteSpace(localAppData))
            return false;

        var installRoot = Path.GetFullPath(Path.Combine(localAppData, "LocalGPT"))
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var executablePath = Path.GetFullPath(processPath);
        if (!executablePath.StartsWith(installRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            return false;

        var detachedDirectory = Path.Combine(Path.GetTempPath(), "LocalGPT", "setup", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(detachedDirectory);
        var detachedExecutable = Path.Combine(detachedDirectory, Path.GetFileName(executablePath));
        File.Copy(executablePath, detachedExecutable);
        var startInfo = new ProcessStartInfo
        {
            FileName = detachedExecutable,
            UseShellExecute = false,
            CreateNoWindow = false,
            WorkingDirectory = Environment.CurrentDirectory
        };
        foreach (var argument in args)
            startInfo.ArgumentList.Add(argument);
        startInfo.Environment[DetachedSetupEnvironmentVariable] = "1";
        _ = Process.Start(startInfo)
            ?? throw new InvalidOperationException("LocalGPT detached setup process could not be started.");
        Console.WriteLine("LocalGPT setup continued from a temporary copy to allow the installed setup executable to be replaced.");
        return true;
    }

    /// <summary>
    /// Stores the shared read-only slim models value used by <see cref="Program"/> across instances of the containing type.
    /// </summary>
    private static readonly string[] SlimModels =
    [
        "gpt-oss:20b",
        "gemma3:27b",
        "deepseek-r1:8b",
        "qwen3-coder:30b",
        "llama2-uncensored:7b"
    ];

    /// <summary>
    /// Stores the shared read-only rtx3060 models value used by <see cref="Program"/> across instances of the containing type.
    /// </summary>
    private static readonly string[] Rtx3060Models =
    [
        "qwen3.5:0.8b", "qwen3.5:2b", "qwen3.5:4b", "qwen3.5:9b",
        "gpt-oss:20b",
        "llama3.1:8b", "llama3.2:1b", "llama3.2:3b",
        "gemma3:4b", "gemma3:12b",
        "qwen3:1.7b", "qwen3:4b", "qwen3:8b", "qwen3:14b",
        "phi3:3.8b", "phi3:14b",
        "deepseek-coder:6.7b",
        "dolphin3:8b",
        "codegemma:2b", "codegemma:7b",
        "gemma4:e2b", "gemma4:e4b", "gemma4:12b",
        "llama3:8b", "llama3.2-vision:11b",
        "llama2:7b", "llama2:13b", "llama2-uncensored:7b",
        "llama-guard3:1b", "llama-guard3:8b",
        "deepseek-ocr:3b",
        "deepseek-r1:1.5b", "deepseek-r1:7b", "deepseek-r1:8b", "deepseek-r1:14b",
        "deepseek-coder-v2:16b", "deepseek-v2:16b",
        "deepscaler:1.5b",
        "openthinker:7b"
    ];

    /// <summary>
    /// Stores the shared read-only full models value used by <see cref="Program"/> across instances of the containing type.
    /// </summary>
    private static readonly string[] FullModels =
    [
        "qwen3.5:0.8b", "qwen3.5:2b", "qwen3.5:4b", "qwen3.5:9b", "qwen3.5:27b", "qwen3.5:35b",
        "gpt-oss:20b",
        "llama3.1:8b", "llama3.2:1b", "llama3.2:3b",
        "gemma3:4b", "gemma3:12b", "gemma3:27b",
        "qwen3:1.7b", "qwen3:4b", "qwen3:8b", "qwen3:14b", "qwen3:30b", "qwen3:32b",
        "phi3:3.8b", "phi3:14b",
        "deepseek-coder:6.7b", "deepseek-coder:33b",
        "dolphin3:8b",
        "codegemma:2b", "codegemma:7b",
        "laguna-xs.2:nvfp4", "laguna-xs.2:q4_K_M",
        "qwen3.6:27b", "qwen3.6:35b",
        "gemma4:e2b", "gemma4:e4b", "gemma4:12b", "gemma4:26b", "gemma4:31b",
        "llama3:8b", "llama3.2-vision:11b",
        "llama2:7b", "llama2:13b", "llama2-uncensored:7b",
        "llama-guard3:1b", "llama-guard3:8b",
        "deepseek-ocr:3b",
        "deepseek-r1:1.5b", "deepseek-r1:7b", "deepseek-r1:8b", "deepseek-r1:14b", "deepseek-r1:32b",
        "deepseek-coder-v2:16b", "deepseek-v2:16b",
        "deepscaler:1.5b",
        "openthinker:7b", "qwen3-coder:30b", "openthinker:32b"
    ];

    /// <summary>
    /// Stores the shared read-only recommended repos value used by <see cref="Program"/> across instances of the containing type.
    /// </summary>
    private static readonly string[] RecommendedRepos =
    [
        typeof(Program).Assembly.ToConsoleProductIdentity().RepositorySlug,
        "TelegramBots/Telegram.Bot",
        "Michi0403/TacosPortalOpen",
        "Michi0403/OpenMorph.NET",
        "Michi0403/AutomatedDiscordLogin",
        "Michi0403/3DOpenScad",
        "dotnet/docs",
        "MicrosoftDocs/windows-dev-docs",
        "MicrosoftDocs/microsoftgraph-docs-powershell",
        "Mojang/bedrock-samples",
        "Mojang/bedrock-protocol-docs",
        "Mojang/minecraft-editor",
        "Mojang/minecraft-debugger",
        "Mojang/minecraft-editor-extension-starter-kit",
        "Mojang/minecraft-editor-extension-samples",
        "Mojang/minecraft-scripting-libraries",
        "Mojang/minecraft-creator-tools",
        "Mojang/bedrock-schemas",
        "DevExpress/Blazor",
        "DevExpress/DevExtreme",
        "DevExpress/devextreme-documentation",
        "DevExpress-Examples/XAF_Security_E4908",
        "arduino/docs-content",
        "arduino/reference-en",
        "arduino/ArduinoCore-API",
        "arduino/arduino-cli",
        "espressif/arduino-esp32",
        "espressif/esp-idf",
        "platformio/platformio-core"
    ];

    /// <summary>
    /// Performs main for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
    /// </summary>
    /// <param name="args">Args value supplied to the program operation and used when producing its result.</param>
    /// <returns>The int produced by the operation.</returns>
    public static async Task<int> Main(string[] args)
    {
        // The standalone installer can show its notices before setup, elevation or any download.
        if (args is ["--licenses"])
        {
            try
            {
                using var notices = typeof(Program).Assembly.GetManifestResourceStream("LocalGPT.ThirdPartyNotices.txt")
                    ?? throw new InvalidDataException("Missing embedded notices.");
                using var reader = new StreamReader(notices);
                Console.WriteLine(await reader.ReadToEndAsync().ConfigureAwait(false));
                return 0;
            }
            catch (Exception failure)
            {
                Console.Error.WriteLine($"Unable to read third-party notices ({failure.GetType().Name}).");
                return 1;
            }
        }
        Console.WriteLine("Third-party licenses are in THIRD-PARTY-NOTICES.txt. Run Setup with --licenses to read them.");
        var launchedByDoubleClick = args.Length == 0 && Environment.UserInteractive;

        typeof(Program).Assembly.ToConsoleProductIdentity().WriteStartupHeader();
        if (TryStartDetachedSetup(args))
            return 0;
        Console.WriteLine($"Your args to string {ArgsToString(args)}");
        CliOptions options;
        try { options = CliOptions.Parse(args); }
        catch (ArgumentException error)
        {
            Console.Error.WriteLine(error.Message);
            return 1;
        }
        if(args.Length<=0)
        {
            Console.WriteLine($"args were initially empty !");
        }
        Console.WriteLine($"Parsed options:{Environment.NewLine}{options}");
        try
        {
            // your existing Main logic
            Console.WriteLine($"Starting RunAsync");
            return await RunAsync(args, options).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
        finally
        {
            if (launchedByDoubleClick | options.WaitOnExit)
            {
                Console.WriteLine($"Wait for Exit send me to Doomland.");
                Console.WriteLine();
                Console.WriteLine("Press any key to close...");
                Console.ReadKey(intercept: true);
            }
        }
        
    }
    /// <summary>
    /// Performs args to string for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
    /// </summary>
    /// <param name="args">Args value supplied to the program operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private static string ArgsToString(string[]? args)
    {
        if (args is null)
            return "args=null";

        if (args.Length == 0)
            return "args=[]";

        var builder = new StringBuilder();
        builder.AppendLine($"args.Length={args.Length}");

        for (var i = 0; i < args.Length; i++)
            builder.AppendLine($"args[{i}]=\"{args[i]}\"");

        return builder.ToString().TrimEnd();
    }
    /// <summary>
    /// Performs run for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
    /// </summary>
    /// <param name="args">Args value supplied to the program operation and used when producing its result.</param>
    /// <param name="options">Options containing the caller-supplied values that control this operation.</param>
    /// <returns>The int produced by the operation.</returns>
    private static async Task<int> RunAsync(string[] args, CliOptions options)
    {
        try
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;

            ColorConsoleLoggerConfiguration colorLoggerProviderOptions = new ColorConsoleLoggerConfiguration() { EventId = 0 };
            ColorConsoleLoggerProvider colorLoggerProvider = new ColorConsoleLoggerProvider(colorLoggerProviderOptions);
            global::LocalGPT.LocalGPTUserFolders.PrepareLinuxProfile();
            var setupLogPath = ResolveSetupLogPath();
            SetupFileLoggerProvider setupFileLoggerProvider = new SetupFileLoggerProvider(setupLogPath);

            using var loggerFactory = LoggerFactory.Create(configure =>
            {
                configure.ClearProviders();
                configure.AddProvider(colorLoggerProvider);
                configure.AddProvider(setupFileLoggerProvider);
            });
            var logger = loggerFactory.CreateLogger("Startup");
            logger.LogInformation("Configured app configuration.");
            logger.LogInformation("Persistent setup transcript: {SetupLogPath}", setupLogPath);
            SetupOperatorConsole.Start(logger);
            SetupOperatorConsole.ThrowIfCancellationRequested();

            if (options.ShowHelp)
            {
                CliOptions.PrintHelp(logger);
                return 0;
            }
            try
            {
                if (options.Uninstall)
                {
                    UninstallLocalGptWindows(options, logger);
                    return 0;
                }
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error in InstallOllama.");
            }

            try
            {
                SetupOperatorConsole.ThrowIfCancellationRequested();
                try
                {
                    if (options.InstallOllama && RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                    {
                        logger.LogInformation("InstallOllamaAsync.");
                        await InstallOllamaAsync(options, logger).ConfigureAwait(false);
                    }
                    else if (options.InstallOllama)
                    {
                        logger.LogInformation("Ollama installation is managed by the local macOS/Linux package manager; LocalGPT setup will not run a Windows installer.");
                    }

                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Error in InstallOllama.");
                }
               
                if (options.InstallOllama && !options.PullOllamaModels)
                    logger.LogInformation("Ollama setup does not download models. Choose and install models explicitly in LocalGPT /install (Ollama or LM Studio).");

                SetupOperatorConsole.ThrowIfCancellationRequested();
                try
                {
                    if (options.PullOllamaModels)
                    {
                        var ollamaExe = EnsureOllamaAvailable(options, logger);
                        StartOllamaServer(ollamaExe, logger);
                        await PullModelsAsync(ollamaExe, GetModelSet(options.Range), logger).ConfigureAwait(false);
                    }
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Error in PullOllamaModels.");
                }

                SetupOperatorConsole.ThrowIfCancellationRequested();
                try
                {
                    if (options.InstallLocalGptWin)
                        await InstallLocalGptAsync(options, logger).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Error in InstallLocalGptWin. Skipping shortcuts and application startup.");
                    return 1;
                }
                if (options.RepairHyperlight && !options.InstallLocalGptWin)
                {
                    var appDirectory = Path.Combine(global::LocalGPT.LocalGPTUserFolders.ResolveLocalApplicationData(),
                        "LocalGPT", GetReleaseRuntimeFolderName());
                    if (!File.Exists(Path.Combine(appDirectory, "hyperlight", "runtimes", "manifest.json")))
                    {
                        if (OperatingSystem.IsMacOS())
                            appDirectory = "/Applications/LocalGPT.app/Contents/Resources/app";
                        else if (OperatingSystem.IsLinux())
                            appDirectory = "/opt/localgpt";
                    }
                    await ConfigureHyperlightAsync(appDirectory, options, logger).ConfigureAwait(false);
                }
                if (options.EnableHyperlight)
                    await EnableWindowsHypervisorAsync(logger).ConfigureAwait(false);

                SetupOperatorConsole.ThrowIfCancellationRequested();
                try
                {
                    if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows) &&
                        (options.DesktopShortcuts || options.StartMenuShortcuts))
                        ProvisionWindowsShortcuts(options, logger);
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Error in ProvisionWindowsShortcuts.");
                }
                SetupOperatorConsole.ThrowIfCancellationRequested();
                try
                {
                    if (options.SetupLearningBase)
                    {
                        Directory.CreateDirectory(options.LearningBasePath);
                        var repos = options.ImportRecommended
                            ? RecommendedRepos.Concat(options.ExtraRepos).Distinct(StringComparer.OrdinalIgnoreCase).ToArray()
                            : options.ExtraRepos.Count > 0 ? options.ExtraRepos.ToArray() : [typeof(Program).Assembly.ToConsoleProductIdentity().RepositorySlug];

                        foreach (var repo in repos)
                        {
                            SetupOperatorConsole.ThrowIfCancellationRequested();
                            await ImportGitHubSourceToLearningBaseAsync(repo, options, logger).ConfigureAwait(false);
                        }
                        logger.LogInformation("Downloaded repositories include LocalGPT learning-source manifests. Run the LocalGPT learning-base importer to apply the manifest regexes and store compact documentation/source maps in the knowledge database.");
                    }
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Error in SetupLearningBase.");
                }

                SetupOperatorConsole.ThrowIfCancellationRequested();
                try
                {
                    if (options.StartLocalGpt)
                        StartLocalGpt(options, logger);
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Error in StartLocalGpt.");
                    return 1;
                }


                logger.LogDebug("Done.");
                return 0;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, $"Error in Setup: {ex.ToString()}");
                if (options.Verbose)
                    logger.LogWarning(ex.ToString());
                return 1;
            }
        }
        catch (OperationCanceledException ex)
        {
            Console.WriteLine($"Setup cancelled: {ex.Message}");
            return 130;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error in RunAsync {ex.ToString()}");
            return -1;
        }
        finally
        {
            SetupOperatorConsole.Stop();
        }
    }

    /// <summary>
    /// Performs install Ollama for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
    /// </summary>
    /// <param name="options">Options containing the caller-supplied values that control this operation.</param>
    /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private static async Task InstallOllamaAsync(CliOptions options, ILogger logger)
    {
        try
        {
            var existing = FindOllamaExecutable(options, logger);
            if (!string.IsNullOrWhiteSpace(existing) && File.Exists(existing))
            {
                logger.LogInformation($"Ollama already appears to be installed: {existing}");
                return;
            }

            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                throw new InvalidOperationException("The built-in Ollama EXE installer currently targets Windows only.");

            var installer = Path.Combine(Path.GetTempPath(), "OllamaSetup.exe");
            await DownloadFileAsync("https://ollama.com/download/OllamaSetup.exe", installer, logger, options).ConfigureAwait(false);

            logger.LogInformation($"Running official Ollama Windows EXE installer: {installer}");
            await RunProcessAsync(installer, string.Empty, logger).ConfigureAwait(false);

            existing = FindOllamaExecutable(options, logger);
            if (string.IsNullOrWhiteSpace(existing) || !File.Exists(existing))
                throw new FileNotFoundException(@"Ollama installer finished, but ollama.exe was not found. Check the installer output and %LOCALAPPDATA%\Ollama\server.log if needed.");

            AddDirectoryToUserPathIfMissing(Path.GetDirectoryName(existing)!, logger);
            logger.LogInformation($"Ollama installer finished. Resolved ollama.exe: {existing}");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, $"Error in InstallOllamaAsync. options {options.ToString()}");
            throw;
        }
    }

    /// <summary>
    /// Ensures Ollama available for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
    /// </summary>
    /// <param name="options">Options containing the caller-supplied values that control this operation.</param>
    /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
    /// <returns>The string produced by the operation.</returns>
    private static string EnsureOllamaAvailable(CliOptions options, ILogger logger)
    {
        try
        {
            var exe = FindOllamaExecutable(options, logger);
            if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe))
            {
                throw new FileNotFoundException(
                    @"Ollama was not found. Install it first or pass --ollama-exe. Expected Windows default: %LOCALAPPDATA%\Programs\Ollama\ollama.exe");
            }

            AddDirectoryToUserPathIfMissing(Path.GetDirectoryName(exe)!, logger);
            logger.LogInformation($"Using Ollama executable: {exe}");
            return exe;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, $"Error in EnsureOllamaAvailable. options {options.ToString()}");
            throw;
        }
    }

    /// <summary>
    /// Finds Ollama executable for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
    /// </summary>
    /// <param name="options">Options containing the caller-supplied values that control this operation.</param>
    /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
    /// <returns>The string produced by the operation.</returns>
    private static string? FindOllamaExecutable(CliOptions options, ILogger logger)
    {
        try
        {
            var exeName = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "ollama.exe" : "ollama";

            if (!string.IsNullOrWhiteSpace(options.OllamaExePath))
            {
                var explicitPath = Environment.ExpandEnvironmentVariables(options.OllamaExePath);
                if (File.Exists(explicitPath))
                    return Path.GetFullPath(explicitPath);
                logger.LogWarning($"--ollama-exe was provided but does not exist: {explicitPath}");
            }

            var fromPath = FindCommandOnPath("ollama", logger);
            if (!string.IsNullOrWhiteSpace(fromPath))
                return fromPath;

            var candidates = new List<string>();
            var localAppData = global::LocalGPT.LocalGPTUserFolders.ResolveLocalApplicationData();
            if (!string.IsNullOrWhiteSpace(localAppData))
                candidates.Add(Path.Combine(localAppData, "Programs", "Ollama", exeName));

            var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            if (!string.IsNullOrWhiteSpace(programFiles))
                candidates.Add(Path.Combine(programFiles, "Ollama", exeName));

            var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            if (!string.IsNullOrWhiteSpace(programFilesX86))
                candidates.Add(Path.Combine(programFilesX86, "Ollama", exeName));

            return candidates.FirstOrDefault(File.Exists);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, $"Error in FindOllamaExecutable. options {options.ToString()}");
            return null;
        }
    }

    /// <summary>
    /// Adds directory to user path if missing for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
    /// </summary>
    /// <param name="directory">Directory value supplied to the program operation and used when producing its result.</param>
    /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
    private static void AddDirectoryToUserPathIfMissing(string directory, ILogger logger)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
                return;

            var userPath = Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.User) ?? string.Empty;
            var parts = userPath.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);

            if (!parts.Any(p => string.Equals(p.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), directory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), StringComparison.OrdinalIgnoreCase)))
            {
                var newUserPath = string.IsNullOrWhiteSpace(userPath) ? directory : userPath + Path.PathSeparator + directory;
                Environment.SetEnvironmentVariable("PATH", newUserPath, EnvironmentVariableTarget.User);
                logger.LogInformation($"Added Ollama directory to user PATH: {directory}");
            }

            var processPath = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
            if (!processPath.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries).Any(p => string.Equals(p.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), directory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), StringComparison.OrdinalIgnoreCase)))
                Environment.SetEnvironmentVariable("PATH", processPath + Path.PathSeparator + directory);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, $"Error in AddDirectoryToUserPathIfMissing. directory {directory.ToString()}");
            throw;
        }

    }

    /// <summary>
    /// Starts Ollama server for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
    /// </summary>
    /// <param name="ollamaExe">Ollama exe value supplied to the program operation and used when producing its result.</param>
    /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
    private static void StartOllamaServer(string ollamaExe, ILogger logger)
    {
        try
        {
            logger.LogInformation("Starting Ollama server if it is not already running...");
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = ollamaExe,
                    ArgumentList = { "serve" },
                    UseShellExecute = false,
                    CreateNoWindow = true
                });
                Thread.Sleep(TimeSpan.FromSeconds(3));
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, $"Could not start 'ollama serve'. Continuing anyway: {ex.Message}");
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, $"Error in StartOllamaServer. ollamaExe {ollamaExe.ToString()}");
            throw;
        }
    }

    /// <summary>
    /// Performs pull models for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
    /// </summary>
    /// <param name="ollamaExe">Ollama exe value supplied to the program operation and used when producing its result.</param>
    /// <param name="models">Models value supplied to the program operation and used when producing its result.</param>
    /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private static async Task PullModelsAsync(string ollamaExe, string[] models, ILogger logger)
    {
        try
        {
            foreach (var model in models)
            {
                logger.LogInformation($"Pulling {model}");
                await RunProcessAsync(ollamaExe, $"pull {model}", logger).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, $"Error in PullModelsAsync. ollamaExe {ollamaExe.ToString()} models {string.Join(", ", models)}");
            throw;
        }

    }

    /// <summary>
    /// Performs install LocalGPT for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
    /// </summary>
    /// <param name="options">Options containing the caller-supplied values that control this operation.</param>
    /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private static async Task InstallLocalGptAsync(CliOptions options, ILogger logger)
    {
        // PublisherStudio-style flow: select exact platform assets, validate both, stop only
        // the owned installed runtime, overlay the canonical directories, verify installation.
        try
        {
            var runtimeRoot = GetReleaseRuntimeFolderName();
            var setupRoot = "setup" + runtimeRoot;
            var applicationAsset = runtimeRoot + ".zip";
            var setupAsset = setupRoot + ".zip";
            var zipPath = options.LocalGptZipPath ?? Path.Combine(Environment.CurrentDirectory, LocalGptZipName);
            var setupZipPath = options.LocalGptSetupZipPath ?? Path.Combine(Environment.CurrentDirectory, LocalGptSetupZipName);

            using var releases = new WindowsReleaseDownloads(logger, SetupOperatorConsole.CancellationToken);
            (zipPath, setupZipPath) = await releases.AcquireAsync(
                options.ReleaseSource, applicationAsset, setupAsset, zipPath, setupZipPath,
                options.LocalGptZipPath is not null, options.LocalGptSetupZipPath is not null,
                setup => EnsureLocalGptReleaseAssetAsync(
                    setup ? setupZipPath : zipPath,
                    setup ? options.LocalGptSetupZipPath : options.LocalGptZipPath,
                    setup ? setupAsset : applicationAsset, setup, options, logger)).ConfigureAwait(false);

            var applicationExecutable = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "LocalGPT.exe" : "LocalGPT";
            var setupExecutable = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "LocalGPTInstallerConsole.exe" : "LocalGPTInstallerConsole";
            var releaseVersion = ValidateLocalGptReleaseArchive(zipPath, runtimeRoot, applicationExecutable, logger);
            var setupReleaseVersion = ValidateLocalGptReleaseArchive(setupZipPath, setupRoot, setupExecutable, logger);
            if (!string.Equals(releaseVersion, setupReleaseVersion, StringComparison.Ordinal))
                throw new InvalidDataException($"LocalGPT application release {releaseVersion} does not match setup release {setupReleaseVersion}.");

            var setupBuildVersion = ReadSetupBuildVersion(setupZipPath, setupRoot);
            var localAppData = global::LocalGPT.LocalGPTUserFolders.ResolveLocalApplicationData();
            if (string.IsNullOrWhiteSpace(localAppData))
                throw new InvalidOperationException("LOCALAPPDATA could not be resolved.");
            var targetPath = Path.Combine(localAppData, "LocalGPT");
            releases.CheckInstalledVersion(targetPath, runtimeRoot);
            if (options.ForceDelete)
                DeleteIfExists(targetPath, logger);
            global::LocalGPT.LocalGPTUserFolders.PrepareLinuxProfile();
            Directory.CreateDirectory(targetPath);

            // PublisherStudio identifies the runtime by its exact installed executable, never a
            // global process name alone, so unrelated LocalGPT test copies are unaffected.
            StopInstalledLocalGptForUpdate(targetPath, runtimeRoot, logger);

            logger.LogInformation("Extracting LocalGPT application archive {Archive} into {InstallRoot}.", zipPath, targetPath);
            ExtractZipWithFallback(zipPath, targetPath, logger);
            logger.LogInformation("Extracting LocalGPT setup archive {Archive} into {InstallRoot}.", setupZipPath, targetPath);
            ExtractZipWithFallback(setupZipPath, targetPath, logger);

            var installedAppRoot = Path.Combine(targetPath, runtimeRoot);
            var installedSetupRoot = Path.Combine(targetPath, setupRoot);
            var installedExecutable = Path.Combine(installedAppRoot, applicationExecutable);
            var installedAssembly = Path.Combine(installedAppRoot, "LocalGPT.dll");
            var installedSetupExecutable = Path.Combine(installedSetupRoot, setupExecutable);
            if (!File.Exists(installedExecutable) || !File.Exists(installedAssembly) || !File.Exists(installedSetupExecutable))
                throw new InvalidDataException("LocalGPT installation is incomplete: the canonical application or setup executable/assembly is missing.");
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows) &&
                !File.Exists(Path.Combine(installedSetupRoot, "Start.cmd")))
                throw new InvalidDataException("LocalGPT installation is missing setup Start.cmd.");
            var installedRelease = File.ReadAllText(Path.Combine(installedAppRoot, "RELEASE-VERSION.txt")).Trim();
            var installedSetupRelease = File.ReadAllText(Path.Combine(installedSetupRoot, "RELEASE-VERSION.txt")).Trim();
            var installedSetupBuildVersion = File.ReadAllText(Path.Combine(installedSetupRoot, "SETUP-VERSION.txt")).Trim();
            var version = AssemblyName.GetAssemblyName(installedAssembly).Version;
            var installedAssemblyVersion = version is null ? "unknown" : $"{version.Major}.{version.Minor}.{version.Build}";
            if (installedRelease != releaseVersion || installedSetupRelease != releaseVersion ||
                installedAssemblyVersion != releaseVersion || installedSetupBuildVersion != setupBuildVersion)
                throw new InvalidDataException($"LocalGPT installed version mismatch: archive={releaseVersion}, application={installedRelease}, assembly={installedAssemblyVersion}, setupRelease={installedSetupRelease}, setupBuild={installedSetupBuildVersion}.");

            // On Windows, check the *binary* file version, not just a text marker. macOS/Linux
            // executables have no uniform Windows FileVersion resource and use the release markers.
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                var versionPath = Path.GetFullPath(installedSetupExecutable);
                // The native version-resource reader can return no version beyond MAX_PATH.
                if (!versionPath.StartsWith(@"\\?\", StringComparison.Ordinal) &&
                    !versionPath.StartsWith(@"\\.\", StringComparison.Ordinal))
                {
                    versionPath = versionPath.StartsWith(@"\\", StringComparison.Ordinal)
                        ? @"\\?\UNC\" + versionPath[2..]
                        : @"\\?\" + versionPath;
                }
                var setupFileVersion = FileVersionInfo.GetVersionInfo(versionPath).FileVersion;
                if (!Version.TryParse(setupFileVersion, out var parsedSetupFileVersion) ||
                    parsedSetupFileVersion.ToString(3) != setupBuildVersion)
                    throw new InvalidDataException($"Installed LocalGPT setup binary version '{setupFileVersion ?? "missing"}' does not match published setup {setupBuildVersion}.");
            }

            logger.LogInformation("Verified LocalGPT {Version} installed under {ApplicationDirectory}, setup {SetupVersion} under {SetupDirectory}.",
                releaseVersion, installedAppRoot, setupBuildVersion, installedSetupRoot);
            if (options.RepairHyperlight)
                await ConfigureHyperlightAsync(installedAppRoot, options, logger).ConfigureAwait(false);
            else
                logger.LogInformation("Hyperlight guests are optional. Open Install > Toolchains to download them.");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "LocalGPT installation/update failed; the updated installation was not verified.");
            throw;
        }
    }

    private static async Task ConfigureHyperlightAsync(string appDirectory, CliOptions options, ILogger logger)
    {
        var userData = global::LocalGPT.LocalGPTUserFolders.ResolveLocalApplicationData();
        if (string.IsNullOrWhiteSpace(userData))
            throw new InvalidOperationException("Setup could not resolve the Hyperlight per-user application data folder.");
        var bundle = new HyperlightRuntimeBundle(appDirectory, Path.Combine(userData, "LocalGPT", "hyperlight-packages"),
            OperatingSystem.IsWindows() ? "hluk.exe" : "hluk");
        if (!bundle.Supported)
            throw new PlatformNotSupportedException(bundle.UnsupportedMessage);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(SetupOperatorConsole.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(15));
        try
        {
            logger.LogInformation("Checking Hyperlight guest runtimes. See THIRD-PARTY-NOTICES.txt for upstream terms.");
            using var client = new HttpClient();
            await bundle.RestoreAsync(client, options.HyperlightPackagePath, logger, timeout.Token).ConfigureAwait(false);
            logger.LogInformation("Verified the Hyperlight launcher, all eight guest images and the WASI compiler.");
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            logger.LogWarning("Hyperlight setup did not finish ({FailureType}). Retry from Install > Toolchains.", failure.GetType().Name);
            throw;
        }

        if (new HyperlightHost().GetBlocker() is { } blocker)
            logger.LogWarning("{HyperlightStatus}", blocker);
        else
            logger.LogInformation("Hyperlight can reach the host hypervisor. Select Test Hyperlight in LocalGPT to verify a guest boot.");
    }

    private static async Task EnableWindowsHypervisorAsync(ILogger logger)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("--enable-hyperlight enables Windows Hypervisor Platform. Use the host prerequisites documented for Linux or macOS.");
        if (new HyperlightHost().GetBlocker() is null)
        {
            logger.LogInformation("Windows Hypervisor Platform is already available.");
            return;
        }

        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "dism.exe"))
        {
            UseShellExecute = true,
            Verb = "runas"
        };
        foreach (var argument in new[] { "/Online", "/Enable-Feature", "/FeatureName:HypervisorPlatform", "/All", "/NoRestart" })
            start.ArgumentList.Add(argument);
        logger.LogInformation("Requesting administrator approval to enable Windows Hypervisor Platform. Setup will leave restart to you.");
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start Windows feature setup.");
        await process.WaitForExitAsync(SetupOperatorConsole.CancellationToken).ConfigureAwait(false);
        if (process.ExitCode is not (0 or 3010))
            throw new InvalidOperationException($"Windows Hypervisor Platform could not be enabled (DISM exit {process.ExitCode}).");
        if (process.ExitCode == 3010 || new HyperlightHost().GetBlocker() is not null)
            logger.LogInformation("Restart Windows, then use Test Hyperlight in LocalGPT. Check CPU virtualization in UEFI if it remains unavailable.");
        else
            logger.LogInformation("Windows Hypervisor Platform is available. Use Test Hyperlight in LocalGPT.");
    }

    /// <summary>Obtains the exact platform-specific release asset, matching PublisherStudio's explicit-path/direct-download/API-fallback flow.</summary>
    /// <param name="destinationPath">Cached local archive destination.</param>
    /// <param name="explicitSourcePath">Optional user-supplied offline release archive.</param>
    /// <param name="expectedAssetName">Exact approved GitHub asset filename for the detected runtime.</param>
    /// <param name="setupAsset">Whether this is the setup/bootstrap archive.</param>
    /// <param name="options">The current setup options.</param>
    /// <param name="logger">Logger for release acquisition.</param>
    /// <returns>A task representing completed archive acquisition.</returns>
    private static async Task EnsureLocalGptReleaseAssetAsync(
        string destinationPath, string? explicitSourcePath, string expectedAssetName,
        bool setupAsset, CliOptions options, ILogger logger)
    {
        if (!string.IsNullOrWhiteSpace(explicitSourcePath))
        {
            var source = Path.GetFullPath(Environment.ExpandEnvironmentVariables(explicitSourcePath));
            if (!File.Exists(source))
                throw new FileNotFoundException($"Specified LocalGPT release archive not found: {source}", source);
            if (!string.Equals(source, Path.GetFullPath(destinationPath),
                    RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(destinationPath))!);
                File.Copy(source, destinationPath, overwrite: true);
            }
            logger.LogInformation("Using explicitly supplied LocalGPT release archive {Archive}.", destinationPath);
            return;
        }

        var repo = typeof(Program).Assembly.ToConsoleProductIdentity().RepositorySlug;
        var directUrl = $"https://github.com/{repo}/releases/latest/download/{Uri.EscapeDataString(expectedAssetName)}";
        try
        {
            logger.LogInformation("Downloading exact LocalGPT release asset {AssetName}.", expectedAssetName);
            await DownloadFileAsync(directUrl, destinationPath, logger, options).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Direct download for {AssetName} failed; falling back to latest-release API.", expectedAssetName);
            await DownloadLatestReleaseAssetAsync(repo, destinationPath, logger, options, setupAsset).ConfigureAwait(false);
        }
    }

    /// <summary>Returns the setup build version independently of the application release version.</summary>
    /// <param name="archivePath">Validated setup archive.</param>
    /// <param name="setupRoot">Stable setup folder inside the archive.</param>
    /// <returns>The setup build's semantic version.</returns>
    private static string ReadSetupBuildVersion(string archivePath, string setupRoot)
    {
        using var archive = ZipFile.OpenRead(archivePath);
        var entry = archive.GetEntry(setupRoot + "/SETUP-VERSION.txt")
            ?? throw new InvalidDataException("LocalGPT setup archive is missing SETUP-VERSION.txt.");
        using var reader = new StreamReader(entry.Open());
        var version = reader.ReadToEnd().Trim();
        if (!Version.TryParse(version, out var parsedVersion) || parsedVersion.Build < 0)
            throw new InvalidDataException($"Invalid LocalGPT setup build version: {version}");
        return version;
    }

    /// <summary>Stops only the installed LocalGPT runtime owned by this installation before replacing its files, following PublisherStudio.</summary>
    /// <param name="installRoot">Canonical LocalGPT per-user installation root.</param>
    /// <param name="runtimeFolderName">Stable runtime directory name.</param>
    /// <param name="logger">Logger for process inspection and shutdown.</param>
    private static void StopInstalledLocalGptForUpdate(string installRoot, string runtimeFolderName, ILogger logger)
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            return;

        var expectedExecutable = Path.GetFullPath(Path.Combine(installRoot, runtimeFolderName, "LocalGPT.exe"));
        var endpointPath = Path.Combine(installRoot, "runtime", "server.json");
        var ownedIds = new HashSet<int>();
        var endpointOwned = false;
        if (File.Exists(endpointPath))
        {
            try
            {
                using var endpoint = JsonDocument.Parse(File.ReadAllText(endpointPath));
                var json = endpoint.RootElement;
                var path = json.TryGetProperty("ExecutablePath", out var exe) ? exe.GetString() : null;
                endpointOwned = PathsEqual(path, expectedExecutable);
                if (endpointOwned && json.TryGetProperty("ProcessId", out var pid) && pid.TryGetInt32(out var id) && id > 0)
                    ownedIds.Add(id);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
            {
                logger.LogDebug(exception, "Could not read LocalGPT runtime endpoint before update.");
            }
        }
        foreach (var candidate in Process.GetProcessesByName("LocalGPT"))
        {
            using (candidate)
            {
                try
                {
                    if (PathsEqual(candidate.MainModule?.FileName, expectedExecutable))
                        ownedIds.Add(candidate.Id);
                }
                catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
                {
                    logger.LogDebug(exception, "Could not inspect LocalGPT process {ProcessId} before update.", candidate.Id);
                }
            }
        }
        foreach (var pid in ownedIds)
        {
            try
            {
                using var process = Process.GetProcessById(pid);
                if (process.HasExited)
                    continue;
                // Recheck a process-id discovered through the runtime endpoint so stale process
                // IDs cannot terminate another executable after pid reuse.
                if (!PathsEqual(process.MainModule?.FileName, expectedExecutable))
                    continue;
                logger.LogInformation("Stopping installed LocalGPT process {ProcessId} before updating its executable.", pid);
                process.Kill(entireProcessTree: true);
                if (!process.WaitForExit(15000))
                    throw new IOException($"LocalGPT process {pid} did not exit before the update timeout.");
            }
            catch (ArgumentException)
            {
                // Process exited between discovery and shutdown.
            }
        }
        if (endpointOwned && File.Exists(endpointPath))
        {
            File.Delete(endpointPath);
            logger.LogInformation("Removed the old installed LocalGPT runtime endpoint before update.");
        }
    }

    /// <summary>Compares Windows executable paths after normalizing their physical syntax.</summary>
    /// <param name="left">Candidate path from a runtime endpoint or process snapshot.</param>
    /// <param name="right">Expected canonical installed executable path.</param>
    /// <returns>True if the paths identify the same Windows executable.</returns>
    private static bool PathsEqual(string? left, string right)
    {
        if (string.IsNullOrWhiteSpace(left))
            return false;
        try
        {
            return string.Equals(Path.GetFullPath(left).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                Path.GetFullPath(right).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    /// <summary>Returns the stable release directory for the current platform and architecture.</summary>
    private static string GetReleaseRuntimeFolderName()
    {
        var platform = GetPlatformToken();
        var architecture = GetArchitectureToken();
        return (platform, architecture) switch
        {
            ("win", "x64") => "winx64",
            ("win", "x86") => "winx86",
            ("win", "arm64") => "winarm64",
            ("linux", "x64") => "linuxx64",
            ("linux", "arm64") => "linuxarm64",
            ("macosx", "x64") => "macosx64",
            ("macosx", "arm64") => "macosarm64",
            _ => throw new PlatformNotSupportedException($"No LocalGPT release asset exists for {platform}/{architecture}.")
        };
    }

    /// <summary>Checks a release ZIP before any files in the installed application are overwritten.</summary>
    private static string ValidateLocalGptReleaseArchive(string archivePath, string expectedRoot, string expectedExecutable, ILogger logger)
    {
        using var archive = ZipFile.OpenRead(archivePath);
        if (archive.Entries.Count == 0)
            throw new InvalidDataException($"LocalGPT release archive is empty: {archivePath}");

        var prefix = expectedRoot + "/";
        var normalizedEntries = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in archive.Entries)
        {
            var raw = entry.FullName;
            var parts = raw.Split('/');
            if (string.IsNullOrWhiteSpace(raw) || raw.IndexOf('\\') >= 0 || raw.StartsWith('/') ||
                parts.Any(part => part is ".." or "." or "") || raw.IndexOf(':') >= 0 ||
                !raw.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"LocalGPT archive contains an unsafe or unexpected entry: {raw}");

            // Do not allow archive entries to introduce symlinks inside the install root.
            if (((entry.ExternalAttributes >> 16) & 0xF000) == 0xA000)
                throw new InvalidDataException($"LocalGPT release archive contains a symbolic link: {raw}");
            if (!normalizedEntries.Add(raw))
                throw new InvalidDataException($"LocalGPT release archive contains a duplicate entry: {raw}");
        }

        var required = new List<string> { prefix + expectedExecutable, prefix + "RELEASE-VERSION.txt", prefix + "SOURCE-SHA256.txt" };
        if (expectedExecutable.StartsWith("LocalGPTInstallerConsole", StringComparison.Ordinal) && expectedRoot.StartsWith("setupwin", StringComparison.Ordinal))
            required.Add(prefix + "Start.cmd");
        if (expectedExecutable.StartsWith("LocalGPT", StringComparison.Ordinal) && !expectedExecutable.StartsWith("LocalGPTInstallerConsole", StringComparison.Ordinal))
            required.Add(prefix + "LocalGPT.dll");
        if (expectedExecutable.StartsWith("LocalGPTInstallerConsole", StringComparison.Ordinal))
            required.Add(prefix + "SETUP-VERSION.txt");
        foreach (var requiredEntry in required)
        {
            if (!normalizedEntries.Contains(requiredEntry))
                throw new InvalidDataException($"LocalGPT release archive is missing {requiredEntry}.");
        }
        var versionEntry = archive.Entries.First(entry =>
            string.Equals(entry.FullName, prefix + "RELEASE-VERSION.txt", StringComparison.OrdinalIgnoreCase));
        using var reader = new StreamReader(versionEntry.Open());
        var version = reader.ReadToEnd().Trim();
        if (!Version.TryParse(version, out var parsedVersion) || parsedVersion.Build < 0)
            throw new InvalidDataException($"LocalGPT release archive has an invalid version marker: {version}");
        logger.LogInformation("Validated {Root} release ZIP {ArchivePath} for LocalGPT {Version}.", expectedRoot, archivePath, version);
        return version;
    }

    /// <summary>
    /// Performs uninstall LocalGPT windows for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
    /// </summary>
    /// <param name="options">Options containing the caller-supplied values that control this operation.</param>
    /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
    private static void UninstallLocalGptWindows(CliOptions options, ILogger logger)
    {
        try
        {
            EnsureWindowsOnly(nameof(UninstallLocalGptWindows), logger);

            var targets = GetLocalGptUninstallTargets(options, logger);

            logger.LogWarning("LocalGPT uninstall preview:");
            logger.LogWarning("Ollama and Ollama models are not touched.");

            foreach (var target in targets)
            {
                var exists = File.Exists(target) || Directory.Exists(target);
                logger.LogInformation($"{(exists ? "[exists]" : "[missing]")} {target}");
            }

            if (!options.ForceDelete)
            {
                logger.LogWarning("Dry run only. Nothing was deleted.");
                logger.LogWarning("Run again with --uninstall --force-delete to delete the listed LocalGPT files.");
                return;
            }

            logger.LogWarning("--force-delete was used. Removing listed LocalGPT files.");

            foreach (var target in targets)
            {
                DeleteIfExists(target, logger);
            }

            logger.LogInformation("LocalGPT uninstall finished.");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, $"Error in UninstallLocalGptWindows. options {options.ToString()}");
        }
    }
    /// <summary>
    /// Retrieves LocalGPT uninstall targets for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
    /// </summary>
    /// <param name="options">Options containing the caller-supplied values that control this operation.</param>
    /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
    /// <returns>The collection produced by the operation.</returns>
    private static List<string> GetLocalGptUninstallTargets(CliOptions options, ILogger logger)
    {
        try
        {
            var targets = new List<string>();

            var localGptRoot = GetLocalGptInstallRoot( logger);
            targets.Add(localGptRoot);

            var startMenuFolder = GetStartMenuFolder(options,logger);
            targets.Add(startMenuFolder);

            var desktop = GetDesktopFolder(logger);

            var shortcutDefinitions = GetShortcutTargets(localGptRoot, logger);

            foreach (var shortcut in shortcutDefinitions)
            {
                var shortcutFileName = Path.ChangeExtension(shortcut.ShortcutName, ".url");
                targets.Add(Path.Combine(desktop, shortcutFileName));
            }

            // Since this is now explicit destructive uninstall, learning base can be included.
            targets.Add(options.LearningBasePath);

            return targets
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, $"Error in GetLocalGptUninstallTargets. options {options.ToString()}");
            return new List<string>();
        }
    }

    /// <summary>
    /// Performs provision windows shortcuts for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
    /// </summary>
    /// <param name="options">Options containing the caller-supplied values that control this operation.</param>
    /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
    private static void ProvisionWindowsShortcuts(CliOptions options, ILogger logger)
    {
        try
        {
            EnsureWindowsOnly(nameof(ProvisionWindowsShortcuts), logger);

            var localGptRoot = GetLocalGptInstallRoot(logger);

            if (string.IsNullOrWhiteSpace(localGptRoot) || !Directory.Exists(localGptRoot))
                throw new DirectoryNotFoundException($"LocalGPT directory was not found: {localGptRoot}");

            logger.LogInformation($"Provisioning Windows shortcuts from LocalGPT directory: {localGptRoot}");

            var shortcuts = GetShortcutTargets(localGptRoot, logger);

            if (shortcuts.Count == 0)
            {
                logger.LogWarning($"No shortcut targets found in LocalGPT directory: {localGptRoot}");
                return;
            }

            if (options.DesktopShortcuts)
            {
                var desktop = GetDesktopFolder(logger);
                logger.LogInformation($"Creating Desktop shortcuts in: {desktop}");
             
                CreateShortcutSet(shortcuts, desktop, logger);
            }

            if (options.StartMenuShortcuts)
            {
                var startMenuFolder = GetStartMenuFolder(options,logger);
                Directory.CreateDirectory(startMenuFolder);

                logger.LogInformation($"Creating Start Menu shortcuts in: {startMenuFolder}");
                CreateShortcutSet(shortcuts, startMenuFolder, logger);
            }

            logger.LogInformation("Windows shortcut provisioning finished.");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, $"Error in ProvisionWindowsShortcuts. options {options}");
            throw;
        }
    }
    /// <summary>
    /// Retrieves shortcut targets for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
    /// </summary>
    /// <param name="localGptRoot">Local gpt root value supplied to the program operation and used when producing its result.</param>
    /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
    /// <returns>The collection produced by the operation.</returns>
    private static List<ShortcutDefinition> GetShortcutTargets(string localGptRoot, ILogger logger)
    {
        try
        {
            var shortcuts = new List<ShortcutDefinition>();

            shortcuts.Add(new ShortcutDefinition(
                ShortcutName: "LocalGPT Folder.lnk",
                TargetPath: localGptRoot,
                Arguments: string.Empty,
                WorkingDirectory: localGptRoot));

            AddCmdShortcutIfExists(
                shortcuts,
                localGptRoot,
                "Start.cmd",
                "LocalGPT Start.url",
                logger);

            AddCmdShortcutIfExists(
                shortcuts,
                localGptRoot,
                "Install.cmd",
                "LocalGPT Install.url",
                logger);

            AddCmdShortcutIfExists(
                shortcuts,
                localGptRoot,
                "Update.cmd",
                "LocalGPT Update.url",
                logger);

            AddCmdShortcutIfExists(
                shortcuts,
                localGptRoot,
                "Pull-Models-Slim.cmd",
                "LocalGPT Pull Models Slim.url",
                logger);

            AddCmdShortcutIfExists(
                shortcuts,
                localGptRoot,
                "Pull-Models-RTX306012GSet.cmd",
                "LocalGPT Pull Models RTX3060 12G Set.url",
                logger);

            AddCmdShortcutIfExists(
                shortcuts,
                localGptRoot,
                "Pull-Models-RX7900XTXSet.cmd",
                "LocalGPT Pull Models RX7900XTX Set.url",
                logger);

            AddCmdShortcutIfExists(
                shortcuts,
                localGptRoot,
                "Force-Delete-Repull-LB-Slim-Model.cmd",
                "LocalGPT Force Delete Repull Learnbase Slim Model.url",
                logger);

            AddCmdShortcutIfExists(
                shortcuts,
                localGptRoot,
                "Install-Force-Delete-Start.cmd",
                "LocalGPT Install Force Delete Start.url",
                logger);

            AddCmdShortcutIfExists(
                shortcuts,
                localGptRoot,
                "LocalGPT-Install-Start.cmd",
                "LocalGPT Install Start.url",
                logger);

            AddCmdShortcutIfExists(
                shortcuts,
                localGptRoot,
                "Update-Default-Learnbase.cmd",
                "LocalGPT Update Default Learnbase.url",
                logger);

            return shortcuts;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, $"Error in GetShortcutTargets. localGptRoot {localGptRoot}");
            return new List<ShortcutDefinition>();
        }
    }
    /// <summary>
    /// Creates shortcut set for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
    /// </summary>
    /// <param name="shortcuts">Shortcuts value supplied to the program operation and used when producing its result.</param>
    /// <param name="targetDirectory">Target directory value supplied to the program operation and used when producing its result.</param>
    /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
    private static void CreateShortcutSet(
    List<ShortcutDefinition> shortcuts,
    string targetDirectory,
    ILogger logger)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(targetDirectory))
                throw new InvalidOperationException("Shortcut target directory is empty.");

            Directory.CreateDirectory(targetDirectory);

            var localGptRoot = GetLocalGptInstallRoot(logger);
            RemoveDuplicateLocalGptShortcuts(targetDirectory, shortcuts, localGptRoot, logger);
            var iconPath = FindLocalGptIcon(logger);

            foreach (var shortcut in shortcuts)
            {
                var shortcutPath = Path.Combine(
                    targetDirectory,
                    Path.ChangeExtension(shortcut.ShortcutName, ".url"));

                CreateWindowsUrlShortcut(
                    shortcutPath,
                    shortcut.TargetPath,
                    iconPath, logger);
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, $"Error in CreateShortcutSet. targetDirectory {targetDirectory}");
            throw;
        }
    }
    /// <summary>
    /// Removes duplicate or legacy LocalGPT desktop/start-menu shortcuts only when their resolved target is inside the active LocalGPT AppData installation.
    /// </summary>
    /// <param name="targetDirectory">Desktop or Start Menu directory being provisioned.</param>
    /// <param name="shortcuts">Canonical shortcut set about to be written.</param>
    /// <param name="localGptRoot">Active LocalGPT installation root.</param>
    /// <param name="logger">Installer diagnostics.</param>
    private static void RemoveDuplicateLocalGptShortcuts(
        string targetDirectory,
        IReadOnlyCollection<ShortcutDefinition> shortcuts,
        string localGptRoot,
        ILogger logger)
    {
        try
        {
            if (!Directory.Exists(targetDirectory) || string.IsNullOrWhiteSpace(localGptRoot))
                return;

            var canonical = shortcuts
                .Select(shortcut => Path.GetFullPath(Path.Combine(targetDirectory, Path.ChangeExtension(shortcut.ShortcutName, ".url"))))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var candidate in Directory.EnumerateFiles(targetDirectory, "LocalGPT*", SearchOption.TopDirectoryOnly))
            {
                var extension = Path.GetExtension(candidate);
                if (!extension.Equals(".url", StringComparison.OrdinalIgnoreCase)
                    && !extension.Equals(".lnk", StringComparison.OrdinalIgnoreCase))
                    continue;

                var fullCandidate = Path.GetFullPath(candidate);
                if (canonical.Contains(fullCandidate))
                    continue;
                if (!TryResolveShortcutTarget(fullCandidate, logger, out var resolvedTarget))
                    continue;
                if (!IsPathInside(localGptRoot, resolvedTarget))
                    continue;

                File.Delete(fullCandidate);
                logger.LogInformation("Removed duplicate LocalGPT shortcut {ShortcutPath} targeting {TargetPath}.", fullCandidate, resolvedTarget);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Duplicate LocalGPT shortcut cleanup could not complete in {TargetDirectory}.", targetDirectory);
        }
    }

    /// <summary>Resolves a Windows URL or shell-link shortcut target without trusting its display name.</summary>
    /// <param name="shortcutPath">Shortcut file path.</param>
    /// <param name="logger">Installer diagnostics.</param>
    /// <param name="targetPath">Resolved local target path.</param>
    /// <returns>True when a local target was resolved.</returns>
    private static bool TryResolveShortcutTarget(string shortcutPath, ILogger logger, out string targetPath)
    {
        targetPath = string.Empty;
        if (!OperatingSystem.IsWindows())
            return false;
        try
        {
            if (Path.GetExtension(shortcutPath).Equals(".url", StringComparison.OrdinalIgnoreCase))
            {
                var urlLine = File.ReadLines(shortcutPath)
                    .FirstOrDefault(line => line.StartsWith("URL=", StringComparison.OrdinalIgnoreCase));
                if (string.IsNullOrWhiteSpace(urlLine))
                    return false;
                var rawUrl = urlLine[4..].Trim();
                if (!Uri.TryCreate(rawUrl, UriKind.Absolute, out var uri) || !uri.IsFile)
                    return false;
                targetPath = Path.GetFullPath(uri.LocalPath);
                return true;
            }

            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType is null)
                return false;
            object? shell = null;
            object? shortcut = null;
            try
            {
                shell = Activator.CreateInstance(shellType);
                if (shell is null)
                    return false;
                shortcut = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, [shortcutPath]);
                if (shortcut is null)
                    return false;
                var resolved = shortcut.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty, null, shortcut, null) as string;
                if (string.IsNullOrWhiteSpace(resolved))
                    return false;
                targetPath = Path.GetFullPath(resolved);
                return true;
            }
            finally
            {
                if (shortcut is not null && Marshal.IsComObject(shortcut)) Marshal.FinalReleaseComObject(shortcut);
                if (shell is not null && Marshal.IsComObject(shell)) Marshal.FinalReleaseComObject(shell);
            }
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Could not resolve shortcut target for {ShortcutPath}.", shortcutPath);
            return false;
        }
    }

    /// <summary>Returns whether one path is equal to or contained by a configured root.</summary>
    /// <param name="root">Configured LocalGPT root.</param>
    /// <param name="candidate">Resolved shortcut target.</param>
    /// <returns>True when the candidate is inside the root.</returns>
    private static bool IsPathInside(string root, string candidate)
    {
        var normalizedRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var normalizedCandidate = Path.GetFullPath(candidate);
        return normalizedCandidate.Equals(normalizedRoot.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase)
            || normalizedCandidate.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Creates windows URL shortcut for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
    /// </summary>
    /// <param name="shortcutPath">Shortcut path value supplied to the program operation and used when producing its result.</param>
    /// <param name="targetPath">Target path value supplied to the program operation and used when producing its result.</param>
    /// <param name="iconPath">Icon path value supplied to the program operation and used when producing its result.</param>
    /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
    private static void CreateWindowsUrlShortcut(
    string shortcutPath,
    string targetPath,
      string? iconPath,
    ILogger logger)
    {
        try
        {
            EnsureWindowsOnly(nameof(CreateWindowsUrlShortcut), logger);

            if (string.IsNullOrWhiteSpace(shortcutPath))
                throw new ArgumentException("Shortcut path is empty.", nameof(shortcutPath));

            if (string.IsNullOrWhiteSpace(targetPath))
                throw new ArgumentException("Target path is empty.", nameof(targetPath));

            var fullTargetPath = Path.GetFullPath(targetPath);
            var targetUri = new Uri(fullTargetPath).AbsoluteUri;

            logger.LogInformation($"Creating URL shortcut: {shortcutPath}");
            logger.LogInformation($"URL shortcut target path: {fullTargetPath}");
            logger.LogInformation($"URL shortcut target uri: {targetUri}");
            logger.LogInformation($"adding shortcut to iconPath uri: {iconPath} if empty then not");
            var directory = Path.GetDirectoryName(Path.GetFullPath(shortcutPath));
            if (!string.IsNullOrWhiteSpace(directory))
                Directory.CreateDirectory(directory);
            var builder = new StringBuilder();
            builder.AppendLine("[InternetShortcut]");
            builder.AppendLine($"URL={targetUri}");
            if (!string.IsNullOrWhiteSpace(iconPath) && File.Exists(iconPath))
            {
                var fullIconPath = Path.GetFullPath(iconPath);

                logger.LogInformation($"URL shortcut icon: {fullIconPath}");

                builder.AppendLine($"IconFile={fullIconPath}");
                builder.AppendLine("IconIndex=0");
            }
            else
            {
                logger.LogWarning($"Shortcut icon not found, creating shortcut without custom icon: {iconPath}");
            }
            File.WriteAllText(shortcutPath, builder.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

            logger.LogInformation($"URL shortcut created: {shortcutPath}");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, $"Error in CreateWindowsUrlShortcut. shortcutPath {shortcutPath} targetPath {targetPath}");
            throw;
        }
    }
    /// <summary>
    /// Performs enumerate files safe for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
    /// </summary>
    /// <param name="root">Root value supplied to the program operation and used when producing its result.</param>
    /// <param name="searchPattern">Search pattern value supplied to the program operation and used when producing its result.</param>
    /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
    /// <returns>The collection produced by the operation.</returns>
    private static IEnumerable<string> EnumerateFilesSafe(
    string root,
    string searchPattern,
    ILogger logger)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
                return Enumerable.Empty<string>();

            return Directory.EnumerateFiles(
                root,
                searchPattern,
                new EnumerationOptions
                {
                    RecurseSubdirectories = true,
                    IgnoreInaccessible = true,
                    MatchCasing = MatchCasing.CaseInsensitive
                });
        }
        catch (Exception ex)
        {
            logger.LogError(ex, $"Error in EnumerateFilesSafe. root {root} searchPattern {searchPattern}");
            return Enumerable.Empty<string>();
        }
    }
    /// <summary>
    /// Finds LocalGPT icon for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
    /// </summary>
    /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
    /// <returns>The string produced by the operation.</returns>
    private static string? FindLocalGptIcon(ILogger logger)
    {
        try
        {
            var localGptRoot = GetLocalGptInstallRoot(logger);

            if (string.IsNullOrWhiteSpace(localGptRoot) || !Directory.Exists(localGptRoot))
            {
                logger.LogWarning($"LocalGPT root does not exist while resolving icon: {localGptRoot}");
                return null;
            }

            var knownCandidates = new[]
            {
            Path.Combine(localGptRoot, "favicon.ico"),
            Path.Combine(localGptRoot, "winx64", "favicon.ico")
        };

            foreach (var candidate in knownCandidates)
            {
                logger.LogInformation($"Checking LocalGPT icon candidate: {candidate}");

                if (File.Exists(candidate))
                {
                    logger.LogInformation($"Resolved LocalGPT icon from known path: {candidate}");
                    return candidate;
                }
            }

            logger.LogWarning($"Known favicon.ico paths failed. Searching recursively under: {localGptRoot}");

            var favicon = EnumerateFilesSafe(localGptRoot, "favicon.ico", logger)
                .OrderBy(path => GetRelativePathDepth(localGptRoot, path))
                .ThenBy(path => path.Length)
                .FirstOrDefault();

            if (!string.IsNullOrWhiteSpace(favicon) && File.Exists(favicon))
            {
                logger.LogInformation($"Resolved LocalGPT favicon recursively: {favicon}");
                return favicon;
            }

            logger.LogWarning($"favicon.ico not found. Falling back to any .ico under: {localGptRoot}");

            var anyIcon = EnumerateFilesSafe(localGptRoot, "*.ico", logger)
                .OrderBy(path => GetRelativePathDepth(localGptRoot, path))
                .ThenBy(path => path.Length)
                .FirstOrDefault();

            if (!string.IsNullOrWhiteSpace(anyIcon) && File.Exists(anyIcon))
            {
                logger.LogInformation($"Resolved LocalGPT icon recursively: {anyIcon}");
                return anyIcon;
            }

            logger.LogWarning($"No .ico file found under: {localGptRoot}");
            return null;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error in FindLocalGptIcon.");
            return null;
        }
    }
    /// <summary>
    /// Finds LocalGPT file for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
    /// </summary>
    /// <param name="localGptRoot">Local gpt root value supplied to the program operation and used when producing its result.</param>
    /// <param name="fileName">File name value supplied to the program operation and used when producing its result.</param>
    /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
    /// <returns>The string produced by the operation.</returns>
    private static string? FindLocalGptFile(
    string localGptRoot,
    string fileName,
    ILogger logger)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(localGptRoot) || !Directory.Exists(localGptRoot))
            {
                logger.LogWarning($"LocalGPT root does not exist while searching for file '{fileName}': {localGptRoot}");
                return null;
            }

            var directPath = Path.Combine(localGptRoot, fileName);

            logger.LogInformation($"Checking direct LocalGPT file candidate: {directPath}");

            if (File.Exists(directPath))
            {
                logger.LogInformation($"Resolved LocalGPT file from direct path: {directPath}");
                return directPath;
            }

            logger.LogWarning($"Direct LocalGPT file candidate not found. Searching recursively for '{fileName}' under: {localGptRoot}");

            var recursiveCandidate = EnumerateFilesSafe(localGptRoot, fileName, logger)
                .OrderBy(path => GetRelativePathDepth(localGptRoot, path))
                .ThenBy(path => path.Length)
                .FirstOrDefault();

            if (!string.IsNullOrWhiteSpace(recursiveCandidate) && File.Exists(recursiveCandidate))
            {
                logger.LogInformation($"Resolved LocalGPT file recursively: {recursiveCandidate}");
                return recursiveCandidate;
            }

            logger.LogWarning($"Could not find '{fileName}' under: {localGptRoot}");
            return null;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, $"Error in FindLocalGptFile. localGptRoot {localGptRoot} fileName {fileName}");
            return null;
        }
    }
    /// <summary>
    /// Finds LocalGPT executable for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
    /// </summary>
    /// <param name="options">Options containing the caller-supplied values that control this operation.</param>
    /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
    /// <returns>The string produced by the operation.</returns>
    private static string? FindLocalGptExecutable(CliOptions options, ILogger logger)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(options.LocalGptExePath))
            {
                var explicitPath = Environment.ExpandEnvironmentVariables(options.LocalGptExePath);

                logger.LogInformation($"Checking explicit LocalGPT executable path: {explicitPath}");

                if (File.Exists(explicitPath))
                    return Path.GetFullPath(explicitPath);

                logger.LogWarning($"--localgpt-exe was provided but does not exist: {explicitPath}");
            }

            var localGptRoot = GetLocalGptInstallRoot(logger);

            if (string.IsNullOrWhiteSpace(localGptRoot) || !Directory.Exists(localGptRoot))
            {
                logger.LogWarning($"LocalGPT root does not exist: {localGptRoot}");
                return null;
            }

            var executableName = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "LocalGPT.exe" : "LocalGPT";
            var knownCandidates = new[]
            {
                Path.Combine(localGptRoot, GetReleaseRuntimeFolderName(), executableName),
                Path.Combine(localGptRoot, executableName)
            };

            foreach (var candidate in knownCandidates)
            {
                logger.LogInformation($"Checking LocalGPT executable candidate: {candidate}");

                if (File.Exists(candidate))
                {
                    logger.LogInformation($"Resolved LocalGPT executable from known path: {candidate}");
                    return candidate;
                }
            }

            logger.LogWarning($"Known LocalGPT executable paths failed. Searching recursively under: {localGptRoot}");

            var recursiveCandidate = EnumerateFilesSafe(localGptRoot, executableName, logger)
                .OrderBy(path => GetRelativePathDepth(localGptRoot, path))
                .ThenBy(path => path.Length)
                .FirstOrDefault();

            if (!string.IsNullOrWhiteSpace(recursiveCandidate) && File.Exists(recursiveCandidate))
            {
                logger.LogInformation($"Resolved LocalGPT executable recursively: {recursiveCandidate}");
                return recursiveCandidate;
            }

            logger.LogWarning("Could not find {ExecutableName} under {InstallRoot}.", executableName, localGptRoot);
            return null;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, $"Error in FindLocalGptExecutable. options {options}");
            return null;
        }
    }
    /// <summary>
    /// Retrieves relative path depth for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
    /// </summary>
    /// <param name="root">Root value supplied to the program operation and used when producing its result.</param>
    /// <param name="path">Path value supplied to the program operation and used when producing its result.</param>
    /// <returns>The int produced by the operation.</returns>
    private static int GetRelativePathDepth(string root, string path)
    {
        try
        {
            var relative = Path.GetRelativePath(root, path);
            return relative.Count(c => c == Path.DirectorySeparatorChar || c == Path.AltDirectorySeparatorChar);
        }
        catch
        {
            return int.MaxValue;
        }
    }
    /// <summary>
    /// Adds cmd shortcut if exists for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
    /// </summary>
    /// <param name="shortcuts">Shortcuts value supplied to the program operation and used when producing its result.</param>
    /// <param name="localGptRoot">Local gpt root value supplied to the program operation and used when producing its result.</param>
    /// <param name="cmdFileName">Cmd file name value supplied to the program operation and used when producing its result.</param>
    /// <param name="shortcutName">Shortcut name value supplied to the program operation and used when producing its result.</param>
    /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
    private static void AddCmdShortcutIfExists(
    List<ShortcutDefinition> shortcuts,
    string localGptRoot,
    string cmdFileName,
    string shortcutName,
    ILogger logger)
    {
        try
        {
            var cmdPath = FindLocalGptFile(localGptRoot, cmdFileName, logger);

            if (string.IsNullOrWhiteSpace(cmdPath) || !File.Exists(cmdPath))
            {
                logger.LogWarning($"Shortcut target CMD not found, skipping: {cmdFileName}");
                return;
            }

            var workingDirectory = Path.GetDirectoryName(cmdPath);

            if (string.IsNullOrWhiteSpace(workingDirectory))
                workingDirectory = localGptRoot;

            shortcuts.Add(new ShortcutDefinition(
                ShortcutName: shortcutName,
                TargetPath: cmdPath,
                Arguments: string.Empty,
                WorkingDirectory: workingDirectory));

            logger.LogInformation($"Shortcut target found: {cmdPath}");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, $"Error in AddCmdShortcutIfExists. cmdFileName {cmdFileName}");
        }
    }
    /// <summary>
    /// Ensures windows only for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
    /// </summary>
    /// <param name="featureName">Feature name value supplied to the program operation and used when producing its result.</param>
    /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
    private static void EnsureWindowsOnly(string featureName, ILogger logger)
    {
        try
        {
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                throw new PlatformNotSupportedException($"{featureName} is Windows-only.");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, $"Error in EnsureWindowsOnly. featureName {featureName.ToString()}");
        }
    }

    /// <summary>
    /// Retrieves LocalGPT install root for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
    /// </summary>
    /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
    /// <returns>The string produced by the operation.</returns>
    private static string GetLocalGptInstallRoot( ILogger logger)
    {
        try
        {
            var localAppData = global::LocalGPT.LocalGPTUserFolders.ResolveLocalApplicationData();

            if (string.IsNullOrWhiteSpace(localAppData))
                throw new InvalidOperationException("LOCALAPPDATA could not be resolved.");

            return Path.Combine(localAppData, "LocalGPT");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, $"Error in GetLocalGptInstallRoot.  {ex.ToString()}");
            return string.Empty;
        }

    }

    /// <summary>
    /// Retrieves start menu folder for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
    /// </summary>
    /// <param name="options">Options containing the caller-supplied values that control this operation.</param>
    /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
    /// <returns>The string produced by the operation.</returns>
    private static string GetStartMenuFolder(CliOptions options, ILogger logger)
    {
        try
        {
            var startMenu = Environment.GetFolderPath(Environment.SpecialFolder.StartMenu);

            if (string.IsNullOrWhiteSpace(startMenu))
                throw new InvalidOperationException("Start Menu folder could not be resolved.");

            var groupName = SanitizeShortcutGroupName(options.ShortcutGroupName, logger);

            if (string.IsNullOrWhiteSpace(groupName))
                groupName = "LocalGPT by Michi0403";

            return Path.Combine(startMenu, "Programs", groupName);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, $"Error in GetStartMenuFolder. {ex}");
            return string.Empty;
        }
    }
    /// <summary>
    /// Performs sanitize shortcut group name for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
    /// </summary>
    /// <param name="value">Value value supplied to the program operation and used when producing its result.</param>
    /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
    /// <returns>The string produced by the operation.</returns>
    private static string SanitizeShortcutGroupName(string value, ILogger logger)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(value))
                return "LocalGPT by Michi0403";

            var invalid = Path.GetInvalidFileNameChars();

            foreach (var ch in invalid)
                value = value.Replace(ch, '_');

            return value.Trim();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, $"Error in SanitizeShortcutGroupName. value {value}");
            return "LocalGPT by Michi0403";
        }
    }
    /// <summary>
    /// Retrieves desktop folder for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
    /// </summary>
    /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
    /// <returns>The string produced by the operation.</returns>
    private static string GetDesktopFolder(ILogger logger)
    {
        try
        {
            var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);

            if (string.IsNullOrWhiteSpace(desktop))
                throw new InvalidOperationException("Desktop folder could not be resolved.");

            return desktop;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, $"Error in GetDesktopFolder. {ex.ToString()}");
            return string.Empty;
        }
    }
    /// <summary>
    /// Imports GitHub source to learning base for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
    /// </summary>
    /// <param name="repo">Repo value supplied to the program operation and used when producing its result.</param>
    /// <param name="options">Options containing the caller-supplied values that control this operation.</param>
    /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private static async Task ImportGitHubSourceToLearningBaseAsync(
        string repo,
        CliOptions options,
        ILogger logger)
    {
        try
        {
            ValidateRepo(repo, logger);

            var cleanName = SanitizeFileName(repo, logger);
            var targetPath = Path.Combine(options.LearningBasePath, cleanName);
            var zipPath = targetPath + ".zip";
            var manifestPath = targetPath + ".manifest.json";

            var remoteSha = await GetGitHubDefaultBranchCommitShaAsync(repo, logger)
                .ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(remoteSha))
            {
                remoteSha = "unknown";
                logger.LogWarning("GitHub did not return a commit SHA for {Repo}; the cache manifest records 'unknown'.", repo);
            }

            var manifest = ReadGitHubSourceCacheManifest(manifestPath, logger);

            var sameVersionAlreadyExtracted =
                manifest is not null
                && string.Equals(manifest.Repo, repo, StringComparison.OrdinalIgnoreCase)
                && string.Equals(manifest.CommitSha, remoteSha, StringComparison.OrdinalIgnoreCase)
                && DirectoryHasFiles(targetPath,logger);

            if (sameVersionAlreadyExtracted && !options.ForceDelete)
            {
                logger.LogInformation($"Skipping {repo}. Same commit already extracted: {remoteSha}");
                return;
            }

            var sameVersionZipAlreadyExists =
                manifest is not null
                && string.Equals(manifest.Repo, repo, StringComparison.OrdinalIgnoreCase)
                && string.Equals(manifest.CommitSha, remoteSha, StringComparison.OrdinalIgnoreCase)
                && File.Exists(zipPath)
                && new FileInfo(zipPath).Length > 0;

            if (!sameVersionZipAlreadyExists || options.ForceDelete)
            {
                logger.LogInformation($"Downloading GitHub source: {repo}");
                await DownloadGitHubSourceZipAsync(repo, zipPath, logger, options)
                    .ConfigureAwait(false);
            }
            else
            {
                logger.LogInformation($"Reusing cached ZIP for {repo}: {zipPath}");
            }

            if (!File.Exists(zipPath))
                throw new FileNotFoundException($"ZIP is missing, cannot extract: {zipPath}");

            if (new FileInfo(zipPath).Length == 0)
                throw new IOException($"ZIP is empty, cannot extract: {zipPath}");

            if (options.ForceDelete)
                DeleteIfExists(targetPath, logger);

            if (!DirectoryHasFiles(targetPath,logger))
            {
                Directory.CreateDirectory(targetPath);

                logger.LogInformation($"Extracting '{zipPath}' to '{targetPath}'");
                ExtractZipWithFallback(zipPath, targetPath, logger);
            }
            else
            {
                logger.LogInformation($"Target already contains files, not extracting again: {targetPath}");
            }

            WriteGitHubSourceCacheManifest(
                manifestPath,
                new GitHubSourceCacheManifest(
                    Repo: repo,
                    CommitSha: remoteSha,
                    ZipPath: zipPath,
                    TargetPath: targetPath,
                    CachedAtUtc: DateTimeOffset.UtcNow),
                logger);
            WriteLocalGptLearningSourceManifest(targetPath, repo, remoteSha, logger);

            logger.LogInformation($"Imported {repo} at commit {remoteSha}");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, $"Error importing repo {repo} {ex}");
            throw;
        }
    }

    /// <summary>
    /// Writes LocalGPT learning source manifest for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
    /// </summary>
    /// <param name="targetPath">Target path value supplied to the program operation and used when producing its result.</param>
    /// <param name="repo">Repo value supplied to the program operation and used when producing its result.</param>
    /// <param name="commitSha">Commit sha value supplied to the program operation and used when producing its result.</param>
    /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
    private static void WriteLocalGptLearningSourceManifest(string targetPath, string repo, string commitSha, ILogger logger)
    {
        try
        {
            var isEspressif = repo.StartsWith("espressif/", StringComparison.OrdinalIgnoreCase);
            var isArduino = repo.StartsWith("arduino/", StringComparison.OrdinalIgnoreCase);
            var isPlatformIo = repo.Equals("platformio/platformio-core", StringComparison.OrdinalIgnoreCase);
            if (!isEspressif && !isArduino && !isPlatformIo)
                return;

            var manifest = new
            {
                schemaVersion = 1,
                repository = repo,
                sourceUrl = $"https://github.com/{repo}",
                revision = commitSha,
                includeRegex = @"(?i)\.(md|mdx|rst|adoc|txt|ino|pde|c|h|cpp|hpp|cc|cxx|py|json|ya?ml|toml|ini|cfg|conf|cmake|kconfig|sdkconfig|csv|xml)$|(^|/)(CMakeLists\.txt|platformio\.ini|library\.properties|keywords\.txt)$",
                excludeRegex = @"(?i)(^|/)(\.git|\.github/workflows|bin|obj|build|dist|out|node_modules|\.pio|tools/sdk|components/esp_rom)(/|$)|\.(bin|elf|exe|dll|so|a|lib|obj|o|pdb|zip|7z|gz|png|jpe?g|gif|pdf)$",
                maximumFiles = 12000,
                maximumFileBytes = 2 * 1024 * 1024,
                topics = isEspressif
                    ? new[] { "ESP32", "Espressif", "GPIO", "firmware", "sensors", "embedded" }
                    : isPlatformIo
                        ? new[] { "PlatformIO", "compiler", "build", "firmware", "embedded" }
                        : new[] { "Arduino", "GPIO", "firmware", "sensors", "embedded" },
                roleKeys = new[] { "board-gpio-analyst", "sensor-wiring-reviewer", "firmware-protocol-implementer", "verification-learning-curator" },
                importMode = "CompactManifestCorpus"
            };
            var path = Path.Combine(targetPath, "localgpt-learning-source.json");
            File.WriteAllText(path, JsonSerializer.Serialize(manifest, new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true }), new UTF8Encoding(false));
            logger.LogInformation("Wrote LocalGPT learning-source manifest for {Repo}; target path omitted from logs.", repo);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not write LocalGPT learning-source manifest for {Repo}.", repo);
        }
    }

    /// <summary>
    /// Starts LocalGPT for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
    /// </summary>
    /// <param name="options">Options containing the caller-supplied values that control this operation.</param>
    /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
    private static void StartLocalGpt(CliOptions options, ILogger logger)
    {
        try
        {
            var exePath = FindLocalGptExecutable(options, logger);


            if (!File.Exists(exePath))
                throw new FileNotFoundException(
                    $"LocalGPT executable not found at '{exePath}'. Install it first or pass --localgpt-exe.");

            var port = options.LocalGptPort <= 0 ? 5000 : options.LocalGptPort;
            var requestedUrl = $"http://127.0.0.1:{port}";

            logger.LogInformation($"Starting LocalGPT: {exePath}");
            logger.LogInformation($"LocalGPT port: {port}");

            var launchStartedAtUtc = DateTimeOffset.UtcNow;
            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = exePath,
                ArgumentList = { port.ToString() },
                UseShellExecute = true,
                WorkingDirectory = Path.GetDirectoryName(exePath)
            }) ?? throw new InvalidOperationException("LocalGPT process could not be started.");

            if (options.OpenBrowser)
            {
                var url = WaitForLocalGptRuntimeUrl(process, requestedUrl, launchStartedAtUtc, logger);
                logger.LogInformation($"Opening browser: {url}");
                OpenDefaultBrowser(url, logger);
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "LocalGPT startup failed.");
            throw;
        }
    }
    /// <summary>
    /// Waits for the started LocalGPT process to publish its authoritative runtime URL. This keeps the installer/browser handoff
    /// aligned when Windows denies the requested loopback port and LocalGPT safely recovers to another local port.
    /// </summary>
    /// <param name="process">LocalGPT process started by the installer.</param>
    /// <param name="requestedUrl">Requested loopback URL used as a bounded fallback.</param>
    /// <param name="launchStartedAtUtc">UTC timestamp captured immediately before process launch.</param>
    /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
    /// <returns>The runtime URL owned by the started process when available; otherwise the originally requested URL.</returns>
    private static string WaitForLocalGptRuntimeUrl(Process process, string requestedUrl, DateTimeOffset launchStartedAtUtc, ILogger logger)
    {
        try
        {
            var installRoot = GetLocalGptInstallRoot(logger);
            if (string.IsNullOrWhiteSpace(installRoot))
                return requestedUrl;

            var runtimeFile = Path.Combine(installRoot, "runtime", "server.json");
            var deadline = DateTimeOffset.UtcNow.AddSeconds(12);
            while (DateTimeOffset.UtcNow < deadline)
            {
                if (process.HasExited)
                {
                    throw new InvalidOperationException("LocalGPT exited before publishing its runtime endpoint; startup failed.");
                }

                if (TryReadLocalGptRuntimeUrl(runtimeFile, process.Id, launchStartedAtUtc, out var runtimeUrl))
                    return runtimeUrl;

                Thread.Sleep(TimeSpan.FromMilliseconds(250));
            }

            logger.LogWarning("LocalGPT did not publish a matching runtime endpoint before the bounded installer wait expired; using requested URL {RequestedUrl}.", requestedUrl);
            return requestedUrl;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            logger.LogWarning(ex, "Could not resolve the started LocalGPT runtime endpoint; using requested URL {RequestedUrl}.", requestedUrl);
            return requestedUrl;
        }
    }

    /// <summary>
    /// Reads one LocalGPT runtime endpoint snapshot only when it belongs to the newly started process.
    /// </summary>
    /// <param name="runtimeFile">Runtime endpoint JSON path.</param>
    /// <param name="processId">Expected LocalGPT process identifier.</param>
    /// <param name="launchStartedAtUtc">Launch timestamp used to reject stale endpoint snapshots after process-id reuse.</param>
    /// <param name="runtimeUrl">Resolved loopback URL when the snapshot is current and valid.</param>
    /// <returns><see langword="true"/> when a current loopback runtime URL was read successfully.</returns>
    private static bool TryReadLocalGptRuntimeUrl(string runtimeFile, int processId, DateTimeOffset launchStartedAtUtc, out string runtimeUrl)
    {
        runtimeUrl = string.Empty;
        try
        {
            if (!File.Exists(runtimeFile))
                return false;

            using var stream = new FileStream(runtimeFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var document = JsonDocument.Parse(stream);
            var root = document.RootElement;
            if (!root.TryGetProperty("ProcessId", out var processElement) ||
                !processElement.TryGetInt32(out var ownerProcessId) ||
                ownerProcessId != processId)
            {
                return false;
            }

            if (!root.TryGetProperty("StartedAtUtc", out var startedElement) ||
                !DateTimeOffset.TryParse(startedElement.GetString(), out var startedAtUtc) ||
                startedAtUtc < launchStartedAtUtc.AddSeconds(-2))
            {
                return false;
            }

            if (!root.TryGetProperty("BaseUrl", out var baseUrlElement))
                return false;
            var baseUrl = baseUrlElement.GetString();
            if (string.IsNullOrWhiteSpace(baseUrl) ||
                !Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) ||
                !string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(uri.Host, "127.0.0.1", StringComparison.OrdinalIgnoreCase) ||
                uri.Port is <= 0 or > 65535)
            {
                return false;
            }

            runtimeUrl = uri.GetLeftPart(UriPartial.Authority);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or FormatException)
        {
            // The application writes this small file atomically enough for normal use, but the installer may
            // observe it between create/write operations. Treat that as transient during the bounded poll.
            return false;
        }
    }

    /// <summary>
    /// Opens default browser for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
    /// </summary>
    /// <param name="url">Url value supplied to the program operation and used when producing its result.</param>
    /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
    private static void OpenDefaultBrowser(string url, ILogger logger)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            logger.LogError(ex, $"Could not open default browser for URL: {url}");
            throw;
        }
    }

    /// <summary>
    /// Performs download latest release asset for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
    /// </summary>
    /// <param name="repo">Repo value supplied to the program operation and used when producing its result.</param>
    /// <param name="outFile">Out file value supplied to the program operation and used when producing its result.</param>
    /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
    /// <param name="options">Options containing the caller-supplied values that control this operation.</param>
    /// <param name="setupAsset">Value indicating whether setup asset should apply to this operation.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private static async Task DownloadLatestReleaseAssetAsync(
    string repo,
    string outFile,
    ILogger logger,
    CliOptions options,
    bool setupAsset)
    {
        try
        {
            ValidateRepo(repo, logger);
            var latestUrl = $"https://api.github.com/repos/{repo}/releases/latest";
            using var stream = await Http.GetStreamAsync(latestUrl, SetupOperatorConsole.CancellationToken).ConfigureAwait(false);
            using var json = await JsonDocument.ParseAsync(stream, cancellationToken: SetupOperatorConsole.CancellationToken).ConfigureAwait(false);

            var root = json.RootElement;
            var tagName = root.TryGetProperty("tag_name", out var tag) ? tag.GetString() : "unknown";
            logger.LogInformation($"Latest {repo} release: {tagName}");

            if (!root.TryGetProperty("assets", out var assets) || assets.GetArrayLength() == 0)
                throw new InvalidOperationException($"No downloadable release assets found for {repo}.");

            var expectedName = (setupAsset ? "setup" : string.Empty) + GetReleaseRuntimeFolderName() + ".zip";
            JsonElement? selected = null;
            foreach (var asset in assets.EnumerateArray())
            {
                var name = asset.GetProperty("name").GetString();
                if (string.Equals(name, expectedName, StringComparison.OrdinalIgnoreCase))
                {
                    selected = asset;
                    break;
                }
            }
            if (selected is null)
                throw new InvalidDataException($"LocalGPT release {tagName} does not contain the required archive {expectedName}; refusing a different-platform fallback.");

            var downloadUrl = selected.Value.GetProperty("browser_download_url").GetString();
            var assetName = selected.Value.GetProperty("name").GetString();

            if (string.IsNullOrWhiteSpace(downloadUrl))
                throw new InvalidOperationException($"Selected release asset for {repo} has no download URL.");

            logger.LogInformation($"Selected asset: {assetName}");
            logger.LogInformation($"Downloading {assetName} to {outFile}");

            await DownloadFileAsync(downloadUrl, outFile, logger, options).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, $"Error in DownloadLatestReleaseAssetAsync. repo {repo} outFile {outFile} setupAsset={setupAsset}");
            throw;
        }
    }

    /// <summary>
    /// Performs download GitHub source ZIP for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
    /// </summary>
    /// <param name="repo">Repo value supplied to the program operation and used when producing its result.</param>
    /// <param name="outFile">Out file value supplied to the program operation and used when producing its result.</param>
    /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
    /// <param name="options">Options containing the caller-supplied values that control this operation.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private static async Task DownloadGitHubSourceZipAsync(string repo, string outFile, ILogger logger, CliOptions options)
    {
        try
        {
            ValidateRepo(repo, logger);
            var url = $"https://api.github.com/repos/{repo}/zipball";
            await DownloadFileAsync(url, outFile, logger, options).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, $"Error in DownloadGitHubSourceZipAsync. repo {repo.ToString()} outFile {outFile.ToString()}");
        }
    }
    /// <summary>
    /// Retrieves GitHub default branch commit SHA for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
    /// </summary>
    /// <param name="repo">Repo value supplied to the program operation and used when producing its result.</param>
    /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
    /// <returns>The string produced by the operation.</returns>
    private static async Task<string?> GetGitHubDefaultBranchCommitShaAsync(
    string repo,
    ILogger logger)
    {
        try
        {
            ValidateRepo(repo, logger);

            var repoUrl = $"https://api.github.com/repos/{repo}";

            using var repoResponse = await Http.GetAsync(repoUrl, SetupOperatorConsole.CancellationToken).ConfigureAwait(false);
            repoResponse.EnsureSuccessStatusCode();

            using var repoStream = await repoResponse.Content.ReadAsStreamAsync(SetupOperatorConsole.CancellationToken).ConfigureAwait(false);
            using var repoJson = await JsonDocument.ParseAsync(repoStream, cancellationToken: SetupOperatorConsole.CancellationToken).ConfigureAwait(false);

            var defaultBranch = repoJson.RootElement.GetProperty("default_branch").GetString();

            if (string.IsNullOrWhiteSpace(defaultBranch))
                throw new InvalidOperationException($"Could not resolve default branch for {repo}.");

            var branchUrl = $"https://api.github.com/repos/{repo}/branches/{defaultBranch}";

            using var branchResponse = await Http.GetAsync(branchUrl, SetupOperatorConsole.CancellationToken).ConfigureAwait(false);
            branchResponse.EnsureSuccessStatusCode();

            using var branchStream = await branchResponse.Content.ReadAsStreamAsync(SetupOperatorConsole.CancellationToken).ConfigureAwait(false);
            using var branchJson = await JsonDocument.ParseAsync(branchStream, cancellationToken: SetupOperatorConsole.CancellationToken).ConfigureAwait(false);

            var sha = branchJson.RootElement
                .GetProperty("commit")
                .GetProperty("sha")
                .GetString();

            if (string.IsNullOrWhiteSpace(sha))
                throw new InvalidOperationException($"Could not resolve commit SHA for {repo} branch {defaultBranch}.");

            logger.LogInformation($"Resolved {repo}@{defaultBranch}: {sha}");
            return sha;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError($"Error in GetGitHubDefaultBranchCommitShaAsync repo {repo.ToString()} {ex.ToString()}");
            return null;
        }
       
    }
    /// <summary>
    /// Reads GitHub source cache manifest for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
    /// </summary>
    /// <param name="manifestPath">Manifest path value supplied to the program operation and used when producing its result.</param>
    /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
    /// <returns>The GitHub source cache manifest produced by the operation.</returns>
    private static GitHubSourceCacheManifest? ReadGitHubSourceCacheManifest(
    string manifestPath,
    ILogger logger)
    {
        try
        {
            if (!File.Exists(manifestPath))
                return null;

            var json = File.ReadAllText(manifestPath);
            return JsonSerializer.Deserialize<GitHubSourceCacheManifest>(json);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, $"Could not read cache manifest: {manifestPath}");
            return null;
        }
    }

    /// <summary>
    /// Writes GitHub source cache manifest for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
    /// </summary>
    /// <param name="manifestPath">Manifest path value supplied to the program operation and used when producing its result.</param>
    /// <param name="manifest">Manifest value supplied to the program operation and used when producing its result.</param>
    /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
    private static void WriteGitHubSourceCacheManifest(
        string manifestPath,
        GitHubSourceCacheManifest manifest,
        ILogger logger)
    {
        try
        {
            var directory = Path.GetDirectoryName(Path.GetFullPath(manifestPath));
            if (!string.IsNullOrWhiteSpace(directory))
                Directory.CreateDirectory(directory);

            var json = JsonSerializer.Serialize(
                manifest,
                new JsonSerializerOptions { WriteIndented = true });

            File.WriteAllText(manifestPath, json);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, $"Could not write cache manifest: {manifestPath}");
        }
    }

    /// <summary>
    /// Performs directory has files for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
    /// </summary>
    /// <param name="path">Path value supplied to the program operation and used when producing its result.</param>
    /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    private static bool DirectoryHasFiles(string path, ILogger logger)
    {
        try
        {
            return Directory.Exists(path)
           && Directory.EnumerateFileSystemEntries(path).Any();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, $"Error in DirectoryHasFiles path: {path}");
            return false;
        }
       
    }
    /// <summary>
    /// Performs download file for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
    /// </summary>
    /// <param name="url">Url value supplied to the program operation and used when producing its result.</param>
    /// <param name="outFile">Out file value supplied to the program operation and used when producing its result.</param>
    /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
    /// <param name="options">Options containing the caller-supplied values that control this operation.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private static async Task DownloadFileAsync(string url, string outFile, ILogger logger, CliOptions options)
    {
        try
        {
            const int maxAttempts = 3;
            var tempFile = outFile + ".part";

            for (var attempt = 1; attempt <= maxAttempts; attempt++)
            {
                try
                {
                    var directory = Path.GetDirectoryName(Path.GetFullPath(outFile));
                    if (!string.IsNullOrWhiteSpace(directory))
                        Directory.CreateDirectory(directory);

                    if (File.Exists(tempFile))
                        File.Delete(tempFile);

                    logger.LogInformation($"Downloading attempt {attempt}/{maxAttempts}: {url}");
                    logger.LogInformation($"Target: {outFile}");

                    using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(30));
                    using var cts = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, SetupOperatorConsole.CancellationToken);

                    using var request = new HttpRequestMessage(HttpMethod.Get, url);
                    request.Headers.UserAgent.ParseAdd("LocalGptSetupTool/1.0");
                    request.Headers.Accept.ParseAdd("*/*");

                    using var response = await Http.SendAsync(
                        request,
                        HttpCompletionOption.ResponseHeadersRead,
                        cts.Token).ConfigureAwait(false);

                    response.EnsureSuccessStatusCode();

                    var contentLength = response.Content.Headers.ContentLength;
                    logger.LogInformation(contentLength.HasValue
                        ? $"Remote size: {FormatBytes(contentLength.Value, logger)}"
                        : "Remote size: unknown");

                    long totalRead = 0;

                    await using (var input = await response.Content.ReadAsStreamAsync(cts.Token).ConfigureAwait(false))
                    await using (var output = new FileStream(
                        tempFile,
                        FileMode.Create,
                        FileAccess.Write,
                        FileShare.None,
                        bufferSize: 4 * 1024 * 1024,
                        useAsync: true))
                    {
                        var buffer = new byte[4* 1024 * 1024];
                        var lastLog = DateTimeOffset.UtcNow;

                        while (true)
                        {
                            var read = await input.ReadAsync(buffer.AsMemory(0, buffer.Length), cts.Token)
                                .ConfigureAwait(false);

                            if (read == 0)
                                break;

                            await output.WriteAsync(buffer.AsMemory(0, read), cts.Token)
                                .ConfigureAwait(false);

                            totalRead += read;

                            var now = DateTimeOffset.UtcNow;
                            if (now - lastLog >= TimeSpan.FromSeconds(5))
                            {
                                if (contentLength.HasValue && contentLength.Value > 0)
                                {
                                    var percent = totalRead * 100.0 / contentLength.Value;
                                    logger.LogInformation(
                                        $"Downloaded {FormatBytes(totalRead, logger)} / {FormatBytes(contentLength.Value, logger)} ({percent:F1}%)");
                                }
                                else
                                {
                                    logger.LogInformation($"Downloaded {FormatBytes(totalRead, logger)}");
                                }

                                lastLog = now;
                            }
                        }

                        await output.FlushAsync(cts.Token).ConfigureAwait(false);
                    }

                    // Streams are closed here. Now the file must exist.
                    if (!File.Exists(tempFile))
                        throw new FileNotFoundException($"Temporary download file does not exist after download: {tempFile}");

                    var actualSize = new FileInfo(tempFile).Length;

                    if (actualSize == 0)
                        throw new IOException("Downloaded file is empty.");

                    if (contentLength.HasValue && actualSize != contentLength.Value)
                    {
                        var missing = contentLength.Value - actualSize;
                        throw new IOException(
                            $"Incomplete download. Got {actualSize:N0} bytes, expected {contentLength.Value:N0} bytes. Missing {missing:N0} bytes.");
                    }

                    await MoveFileWithRetryAsync(tempFile, outFile, logger, options).ConfigureAwait(false);

                    logger.LogInformation($"Download complete: {outFile} ({FormatBytes(actualSize, logger)})");
                    return;
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, $"Download attempt {attempt}/{maxAttempts} failed.");

                    try
                    {
                        if (File.Exists(tempFile))
                            File.Delete(tempFile);
                    }
                    catch
                    {
                        // best effort cleanup
                    }

                    if (attempt == maxAttempts)
                    {
                        logger.LogError(ex, $"Download failed permanently. url {url} outFile {outFile}");
                        throw;
                    }

                    await Task.Delay(TimeSpan.FromSeconds(2 * attempt), SetupOperatorConsole.CancellationToken).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, $"Error in DownloadFileAsync. url {url} outFile {outFile}");
        }


    }
    /// <summary>
    /// Performs move file with retry for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
    /// </summary>
    /// <param name="source">Source value supplied to the program operation and used when producing its result.</param>
    /// <param name="destination">Destination value supplied to the program operation and used when producing its result.</param>
    /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
    /// <param name="options">Options containing the caller-supplied values that control this operation.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private static async Task MoveFileWithRetryAsync(string source, string destination, ILogger logger, CliOptions options)
    {
        try
        {
            for (var i = 1; i <= 10; i++)
            {
                try
                {
                    if (!File.Exists(source))
                        throw new FileNotFoundException($"Source file for move does not exist: {source}", source);

                    if (File.Exists(destination))
                        File.Delete(destination);
                    if (options.ForceDelete)
                    {
                        DeleteIfExists(destination, logger);
                        File.Move(source, destination, overwrite: true);
                    }
                    else
                    {
                        File.Move(source, destination, overwrite: false);
                    }
                    return;
                }
                catch (IOException ex) when (i < 10)
                {
                    logger.LogWarning(ex, $"Move failed because file is locked. Retry {i}/10...");
                    await Task.Delay(300, SetupOperatorConsole.CancellationToken).ConfigureAwait(false);
                }
            }

            if (File.Exists(destination))
                File.Delete(destination);
            if (options.ForceDelete)
            {
                DeleteIfExists(destination, logger);
                File.Move(source, destination, overwrite: true);
            }
            else
            {
                File.Move(source, destination, overwrite: false);
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, $"Error in MoveFileWithRetryAsync. source {source} destination {destination}");
        }

    }
    /// <summary>
    /// Performs format bytes for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
    /// </summary>
    /// <param name="bytes">Bytes value supplied to the program operation and used when producing its result.</param>
    /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
    /// <returns>The string produced by the operation.</returns>
    private static string FormatBytes(long bytes, ILogger logger)
    {
        try
        {
            string[] units = ["B", "KB", "MB", "GB", "TB"];
            double value = bytes;
            var unit = 0;

            while (value >= 1024 && unit < units.Length - 1)
            {
                value /= 1024;
                unit++;
            }

            return $"{value:F2} {units[unit]}";
        }
        catch (Exception ex)
        {
            logger.LogError(ex, $"Error in FormatBytes. bytes {bytes.ToString()}");
            throw;
        }
      
    }

    /// <summary>
    /// Deletes if exists for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
    /// </summary>
    /// <param name="path">Path value supplied to the program operation and used when producing its result.</param>
    /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
    private static void DeleteIfExists(string path, ILogger logger)
    {
        try
        {
            if (!File.Exists(path) && !Directory.Exists(path))
                return;

            logger.LogWarning($"Deleting existing path because --force-delete was used: {path}");

            var attrs = File.GetAttributes(path);
            if (attrs.HasFlag(FileAttributes.Directory))
                Directory.Delete(path, recursive: true);
            else
                File.Delete(path);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, $"Error in DeleteIfExists. path {path.ToString()}");
        }
    }
    /// <summary>
    /// Performs extract ZIP with fallback for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
    /// </summary>
    /// <param name="zipPath">Zip path value supplied to the program operation and used when producing its result.</param>
    /// <param name="targetPath">Target path value supplied to the program operation and used when producing its result.</param>
    /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
    private static void ExtractZipWithFallback(string zipPath, string targetPath, ILogger logger)
    {
        try
        {
            Directory.CreateDirectory(targetPath);
            try
            {
                ZipFile.ExtractToDirectory(zipPath, targetPath, overwriteFiles: true);
                return;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, $".NET ZIP extraction failed: {ex.Message}");
            }

            var sevenZip = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "7-Zip", "7z.exe");
            if (!File.Exists(sevenZip))
                throw new InvalidOperationException("ZIP extraction failed and 7-Zip was not found. Install 7-Zip or enable long paths.");

            RunProcessAsync(sevenZip, $"x \"{zipPath}\" -o\"{targetPath}\" -y", logger).GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, $"Error in ExtractZipWithFallback. zipPath {zipPath.ToString()} targetPath {targetPath.ToString()}");
            throw;
        }
    }

    /// <summary>
    /// Performs run process for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
    /// </summary>
    /// <param name="fileName">File name value supplied to the program operation and used when producing its result.</param>
    /// <param name="arguments">Arguments value supplied to the program operation and used when producing its result.</param>
    /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private static async Task RunProcessAsync(string fileName, string arguments, ILogger logger)
    {
        try
        {
            using var process = new Process();
            process.StartInfo = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            process.OutputDataReceived += (_, e) => { if (e.Data is not null) logger.LogInformation(e.Data); };
            process.ErrorDataReceived += (_, e) => { if (e.Data is not null) logger.LogWarning(e.Data); };

            if (!process.Start())
                throw new InvalidOperationException($"Could not start process: {fileName}");

            using var processRegistration = SetupOperatorConsole.TrackProcess(process, Path.GetFileName(fileName));
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            try
            {
                await process.WaitForExitAsync(SetupOperatorConsole.CancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                if (!process.HasExited)
                    process.Kill(entireProcessTree: true);
                throw;
            }

            if (process.ExitCode != 0)
                throw new InvalidOperationException($"Command failed with exit code {process.ExitCode}: {fileName} {arguments}");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, $"Error in RunProcessAsync. fileName {fileName.ToString()} arguments {arguments.ToString()}");
            throw;
        }

    }

    /// <summary>
    /// Finds command on path for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
    /// </summary>
    /// <param name="command">Command value supplied to the program operation and used when producing its result.</param>
    /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
    /// <returns>The string produced by the operation.</returns>
    private static string? FindCommandOnPath(string command, ILogger logger)
    {
        try
        {
            var paths = (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
            var extensions = RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
                ? (Environment.GetEnvironmentVariable("PATHEXT") ?? ".EXE;.BAT;.CMD").Split(';', StringSplitOptions.RemoveEmptyEntries)
                : [string.Empty];

            foreach (var path in paths)
            {
                foreach (var ext in extensions)
                {
                    var candidate = Path.Combine(path.Trim(), command + ext.ToLowerInvariant());
                    if (File.Exists(candidate))
                        return Path.GetFullPath(candidate);

                    candidate = Path.Combine(path.Trim(), command + ext.ToUpperInvariant());
                    if (File.Exists(candidate))
                        return Path.GetFullPath(candidate);
                }
            }

            return null;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, $"Error in FindCommandOnPath. command {command.ToString()}");
            return null;
        }
    }

    /// <summary>
    /// Retrieves model set for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
    /// </summary>
    /// <param name="range">Range value supplied to the program operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private static string[] GetModelSet(ModelRange range) => range switch
    {

        ModelRange.Slim => SlimModels,
        ModelRange.RTX3060 => Rtx3060Models,
        ModelRange.Full => FullModels,
        _ => SlimModels
    };

    /// <summary>
    /// Retrieves platform token for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
    /// </summary>
    /// <returns>The string produced by the operation.</returns>
    private static string GetPlatformToken()
    {

        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) return "win";
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux)) return "linux";
        if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX)) return "macosx";
        return "";
    }

    /// <summary>
    /// Retrieves architecture token for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
    /// </summary>
    /// <returns>The string produced by the operation.</returns>
    private static string GetArchitectureToken() => RuntimeInformation.OSArchitecture switch
    {
        Architecture.X64 => "x64",
        Architecture.X86 => "x86",
        Architecture.Arm => "arm",
        Architecture.Arm64 => "arm64",
        _ => ""
    };

    /// <summary>
    /// Performs sanitize file name for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
    /// </summary>
    /// <param name="value">Value value supplied to the program operation and used when producing its result.</param>
    /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
    /// <returns>The string produced by the operation.</returns>
    private static string SanitizeFileName(string value, ILogger logger)
    {
        try
        {
            var invalid = Path.GetInvalidFileNameChars().Concat(['/', '\\', ':', '*', '?', '"', '<', '>', '|']).Distinct().ToArray();
            foreach (var ch in invalid)
                value = value.Replace(ch, '_');
            return value;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, $"Error in SanitizeFileName. value {value.ToString()}");
            return string.Empty;
        }

    }

    /// <summary>
    /// Validates repo for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
    /// </summary>
    /// <param name="repo">Repo value supplied to the program operation and used when producing its result.</param>
    /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
    private static void ValidateRepo(string repo, ILogger logger)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(repo) || repo.Count(c => c == '/') != 1)
                throw new ArgumentException($"Invalid GitHub repo '{repo}'. Expected format: owner/repository");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, $"Error in ValidateRepo. repo {repo.ToString()}");
            throw;
        }

    }

    /// <summary>
    /// Creates HTTP client for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
    /// </summary>
    /// <returns>The HTTP client produced by the operation.</returns>
    private static HttpClient CreateHttpClient()
    {
        try
        {
            var client = new HttpClient();
            client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("LocalGptSetupTool", "1.0"));
            client.Timeout = TimeSpan.FromMinutes(20);
            return client;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Error in CreateHttpClient. {ex}");
            throw;
        }
    }
}


/// <summary>
/// Defines the supported model range values used to select or describe behavior in the surrounding workflow.
/// </summary>
internal enum ModelRange
{
    /// <summary>
    /// Selects the slim option for <see cref="ModelRange"/>, giving callers a named value for that supported mode or state.
    /// </summary>
    Slim,
    /// <summary>
    /// Selects the rtx3060 option for <see cref="ModelRange"/>, giving callers a named value for that supported mode or state.
    /// </summary>
    RTX3060,
    /// <summary>
    /// Selects the full option for <see cref="ModelRange"/>, giving callers a named value for that supported mode or state.
    /// </summary>
    Full
}
//To not download already downloaded again and again and again and again and get banned by githubs rate limit
/// <summary>
/// Represents a shortcut definition application type, grouping the state and behavior that belong to that domain concept.
/// </summary>
/// <param name="ShortcutName">Shortcut name value supplied to the shortcut definition operation and used when producing its result.</param>
/// <param name="TargetPath">Target path value supplied to the shortcut definition operation and used when producing its result.</param>
/// <param name="Arguments">Arguments value supplied to the shortcut definition operation and used when producing its result.</param>
/// <param name="WorkingDirectory">Working directory value supplied to the shortcut definition operation and used when producing its result.</param>
internal sealed record ShortcutDefinition(
    string ShortcutName,
    string TargetPath,
    string Arguments,
    string WorkingDirectory
);

/// <summary>
/// Represents a GitHub source cache manifest application type, grouping the state and behavior that belong to that domain concept.
/// </summary>
/// <param name="Repo">Repo value supplied to the GitHub source cache manifest operation and used when producing its result.</param>
/// <param name="CommitSha">Commit sha value supplied to the GitHub source cache manifest operation and used when producing its result.</param>
/// <param name="ZipPath">Zip path value supplied to the GitHub source cache manifest operation and used when producing its result.</param>
/// <param name="TargetPath">Target path value supplied to the GitHub source cache manifest operation and used when producing its result.</param>
/// <param name="CachedAtUtc">Cached at utc value supplied to the GitHub source cache manifest operation and used when producing its result.</param>
internal sealed record GitHubSourceCacheManifest(
    string Repo,
    string CommitSha,
    string ZipPath,
    string TargetPath,
    DateTimeOffset CachedAtUtc
);
/// <summary>
/// Carries the configurable CLI settings used to control the associated application behavior without hard-coding policy in consumers.
/// </summary>
internal sealed class CliOptions
{
    /// <summary>Source for Windows application and setup ZIPs. Explicit files take precedence.</summary>
    public ReleaseSource ReleaseSource { get; private set; } = ReleaseSource.Auto;

    /// <summary>
    /// Gets or sets a value indicating whether show help applies to the CLI state.
    /// </summary>
    /// <value>The show help value exposed by <see cref="CliOptions"/>.</value>
    public bool ShowHelp { get; private set; }
    /// <summary>
    /// Gets or sets a value indicating whether install Ollama applies to the CLI state.
    /// </summary>
    /// <value>The install Ollama value exposed by <see cref="CliOptions"/>.</value>
    public bool InstallOllama { get; private set; }
    /// <summary>
    /// Gets or sets a value indicating whether pull Ollama models applies to the CLI state.
    /// </summary>
    /// <value>The pull Ollama models value exposed by <see cref="CliOptions"/>.</value>
    public bool PullOllamaModels { get; private set; }
    /// <summary>
    /// Gets or sets a value indicating whether install LocalGPT win applies to the CLI state.
    /// </summary>
    /// <value>The install LocalGPT win value exposed by <see cref="CliOptions"/>.</value>
    public bool InstallLocalGptWin { get; private set; }
    public bool RepairHyperlight { get; private set; }
    public bool EnableHyperlight { get; private set; }
    public string? HyperlightPackagePath { get; private set; }
    /// <summary>
    /// Gets or sets a value indicating whether setup learning base applies to the CLI state.
    /// </summary>
    /// <value>The setup learning base value exposed by <see cref="CliOptions"/>.</value>
    public bool SetupLearningBase { get; private set; }
    /// <summary>
    /// Gets or sets a value indicating whether import recommended applies to the CLI state.
    /// </summary>
    /// <value>The import recommended value exposed by <see cref="CliOptions"/>.</value>
    public bool ImportRecommended { get; private set; }
    /// <summary>
    /// Gets or sets a value indicating whether start LocalGPT applies to the CLI state.
    /// </summary>
    /// <value>The start LocalGPT value exposed by <see cref="CliOptions"/>.</value>
    public bool StartLocalGpt { get; private set; }
    /// <summary>
    /// Gets or sets a value indicating whether force applies to the CLI state.
    /// </summary>
    /// <value>The force value exposed by <see cref="CliOptions"/>.</value>
    public bool Force { get; private set; }
    /// <summary>
    /// Gets or sets a value indicating whether verbose applies to the CLI state.
    /// </summary>
    /// <value>The verbose value exposed by <see cref="CliOptions"/>.</value>
    public bool Verbose { get; private set; }
    /// <summary>
    /// Gets or sets the range value that forms part of the CLI state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The range value exposed by <see cref="CliOptions"/>.</value>
    public ModelRange Range { get; private set; } = ModelRange.Slim;
    /// <summary>
    /// Gets or sets the learning base path used by this CLI instance to locate the associated file-system resource.
    /// </summary>
    /// <value>The learning base path value exposed by <see cref="CliOptions"/>.</value>
    public string LearningBasePath { get; private set; } = @"C:\learnbaseforlocalgpt";
    /// <summary>
    /// Gets or sets the LocalGPT ZIP path used by this CLI instance to locate the associated file-system resource.
    /// </summary>
    /// <value>The LocalGPT ZIP path value exposed by <see cref="CliOptions"/>.</value>
    public string? LocalGptZipPath { get; private set; }
    /// <summary>Optional local setup archive used for fully offline paired release installation.</summary>
    public string? LocalGptSetupZipPath { get; private set; }
    /// <summary>
    /// Gets or sets the LocalGPT exe path used by this CLI instance to locate the associated file-system resource.
    /// </summary>
    /// <value>The LocalGPT exe path value exposed by <see cref="CliOptions"/>.</value>
    public string? LocalGptExePath { get; private set; }
    /// <summary>
    /// Gets or sets the Ollama exe path used by this CLI instance to locate the associated file-system resource.
    /// </summary>
    /// <value>The Ollama exe path value exposed by <see cref="CliOptions"/>.</value>
    public string? OllamaExePath { get; private set; }
    /// <summary>
    /// Gets the extra repos collection maintained or exposed by this CLI instance for downstream processing.
    /// </summary>
    /// <value>The extra repos value exposed by <see cref="CliOptions"/>.</value>
    public List<string> ExtraRepos { get; } = [];
    /// <summary>
    /// Gets or sets the LocalGPT port value that forms part of the CLI state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The LocalGPT port value exposed by <see cref="CliOptions"/>.</value>
    public int LocalGptPort { get; private set; } = 5000;
    /// <summary>
    /// Gets or sets a value indicating whether open browser applies to the CLI state.
    /// </summary>
    /// <value>The open browser value exposed by <see cref="CliOptions"/>.</value>
    public bool OpenBrowser { get; private set; } = true;
    /// <summary>
    /// Gets or sets a value indicating whether force delete applies to the CLI state.
    /// </summary>
    /// <value>The force delete value exposed by <see cref="CliOptions"/>.</value>
    public bool ForceDelete { get; private set; }
    /// <summary>
    /// Gets or sets a value indicating whether wait on exit applies to the CLI state.
    /// </summary>
    /// <value>The wait on exit value exposed by <see cref="CliOptions"/>.</value>
    public bool WaitOnExit { get; private set; }
    /// <summary>
    /// Gets or sets a value indicating whether uninstall applies to the CLI state.
    /// </summary>
    /// <value>The uninstall value exposed by <see cref="CliOptions"/>.</value>
    public bool Uninstall { get; private set; }
    /// <summary>
    /// Gets or sets a value indicating whether desktop shortcuts applies to the CLI state.
    /// </summary>
    /// <value>The desktop shortcuts value exposed by <see cref="CliOptions"/>.</value>
    public bool DesktopShortcuts { get; private set; }
    /// <summary>
    /// Gets or sets a value indicating whether start menu shortcuts applies to the CLI state.
    /// </summary>
    /// <value>The start menu shortcuts value exposed by <see cref="CliOptions"/>.</value>
    public bool StartMenuShortcuts { get; private set; }
    /// <summary>
    /// Gets or sets the shortcut group name value that forms part of the CLI state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The shortcut group name value exposed by <see cref="CliOptions"/>.</value>
    public string ShortcutGroupName { get; private set; } = "LocalGPT by Michi0403";
    /// <summary>
    /// Performs parse for <see cref="CliOptions"/>, keeping the operation consistent with the state and invariants of the surrounding CLI workflow.
    /// </summary>
    /// <param name="args">Args value supplied to the CLI operation and used when producing its result.</param>
    /// <returns>The CLI options produced by the operation.</returns>
    public static CliOptions Parse(string[] args)
    {
        List<string> argsList = args.ToList();
        var options = new CliOptions();
        if (argsList.Count == 2 && argsList[0].Equals("--release-source", StringComparison.OrdinalIgnoreCase))
        {
            options.ReleaseSource = WindowsReleaseDownloads.Parse(argsList[1]);
            argsList.Clear();
        }
        if (argsList.Count == 0)
        {
            argsList.Add("--install-ollama");
            argsList.Add("--install-localgpt");
            argsList.Add("--start-localgpt");
            argsList.Add("--shortcuts");
        }
        for (var i = 0; i < argsList.Count; i++)
        {
            var arg = argsList[i];
            switch (arg.ToLowerInvariant().TrimStart())
            {
                case "-h":
                case "--help":
                case "/?":
                    options.ShowHelp = true;
                    break;
                case "--install-ollama":
                    options.InstallOllama = true;
                    break;
                case "--pull-models":
                    options.PullOllamaModels = true;
                    break;
                case "--install-localgpt":
                case "--update-localgpt":
                    options.InstallLocalGptWin = true;
                    break;
                case "--repair-hyperlight":
                    options.RepairHyperlight = true;
                    break;
                case "--hyperlight-package":
                    if (i + 1 >= argsList.Count || argsList[i + 1].StartsWith("--", StringComparison.Ordinal))
                        throw new ArgumentException("--hyperlight-package requires the path to the published .nupkg.");
                    options.HyperlightPackagePath = argsList[++i];
                    options.RepairHyperlight = true;
                    break;
                case "--enable-hyperlight":
                    options.EnableHyperlight = true;
                    break;
                case "--setup-learning-base":
                    options.SetupLearningBase = true;
                    break;
                case "--import-recommended":
                    options.ImportRecommended = true;
                    options.SetupLearningBase = true;
                    break;
                case "--start-localgpt":
                    options.StartLocalGpt = true;
                    break;
                case "--wait":
                case "--pause":
                    options.WaitOnExit = true;
                    break;
                case "--verbose":
                    options.Verbose = true;
                    break;
                case "--all":
                    options.InstallOllama = true;
                    options.InstallLocalGptWin = true;
                    options.SetupLearningBase = true;
                    options.ImportRecommended = true;
                    options.StartLocalGpt = true;
                    break;
                case "--range":
                    options.Range = ParseEnum<ModelRange>(NextValue(argsList, ref i, arg));
                    break;
                case "--learnbase":
                    options.LearningBasePath = NextValue(argsList, ref i, arg);
                    break;
                case "--repo":
                    options.ExtraRepos.Add(NextValue(argsList, ref i, arg));
                    options.SetupLearningBase = true;
                    break;
                case "--release-source":
                    options.ReleaseSource = WindowsReleaseDownloads.Parse(NextValue(argsList, ref i, arg));
                    break;
                case "--localgpt-zip":
                    options.LocalGptZipPath = NextValue(argsList, ref i, arg);
                    break;
                case "--localgpt-setup-zip":
                    options.LocalGptSetupZipPath = NextValue(argsList, ref i, arg);
                    break;
                case "--localgpt-exe":
                    options.LocalGptExePath = NextValue(argsList, ref i, arg);
                    break;
                case "--ollama-exe":
                    options.OllamaExePath = NextValue(argsList, ref i, arg);
                    break;
                case "--desktop-shortcuts":
                    options.DesktopShortcuts = true;
                    break;

                case "--startmenu-shortcuts":
                    options.StartMenuShortcuts = true;
                    break;
                case "--shortcut-group-name":
                case "--startmenu-name":
                    options.ShortcutGroupName = NextValue(argsList, ref i, arg);
                    break;
                case "--shortcuts":
                    options.DesktopShortcuts = true;
                    options.StartMenuShortcuts = true;
                    break;
                case "--port":
                    options.LocalGptPort = int.Parse(NextValue(argsList, ref i, arg));
                    if (options.LocalGptPort <= 0 || options.LocalGptPort > 65535)
                        throw new ArgumentOutOfRangeException(nameof(options.LocalGptPort), "Port must be between 1 and 65535.");
                    break;

                case "--no-browser":
                    options.OpenBrowser = false;
                    break;

                case "--force-delete":
                    options.ForceDelete = true;
                    break;

                case "--uninstall":
                    options.Uninstall = true;
                    break;
                default:
                    throw new ArgumentException($"Unknown argument: {arg}. Use --help.");
            }
        }

        if (argsList.Count == 0)
            options.ShowHelp = true;

        return options;
    }
    /// <summary>
    /// Performs to string for <see cref="CliOptions"/>, keeping the operation consistent with the state and invariants of the surrounding CLI workflow.
    /// </summary>
    /// <returns>The string produced by the operation.</returns>
    public override string ToString()
    {
        return string.Join(Environment.NewLine,
        [
            $"{nameof(ShowHelp)}={ShowHelp}",
        $"{nameof(InstallOllama)}={InstallOllama}",
        $"{nameof(PullOllamaModels)}={PullOllamaModels}",
        $"{nameof(InstallLocalGptWin)}={InstallLocalGptWin}",
        $"{nameof(SetupLearningBase)}={SetupLearningBase}",
        $"{nameof(ImportRecommended)}={ImportRecommended}",
        $"{nameof(StartLocalGpt)}={StartLocalGpt}",
        $"{nameof(ForceDelete)}={ForceDelete}",
        $"{nameof(Verbose)}={Verbose}",
        $"{nameof(Range)}={Range}",
        $"{nameof(LearningBasePath)}={LearningBasePath}",
        $"{nameof(LocalGptZipPath)}={LocalGptZipPath}",
        $"{nameof(LocalGptSetupZipPath)}={LocalGptSetupZipPath}",
        $"{nameof(LocalGptExePath)}={LocalGptExePath}",
        $"{nameof(OllamaExePath)}={OllamaExePath}",
        $"{nameof(LocalGptPort)}={LocalGptPort}",
        $"{nameof(OpenBrowser)}={OpenBrowser}",
        $"{nameof(WaitOnExit)}={WaitOnExit}",
        $"{nameof(Uninstall)}={Uninstall}",
        $"{nameof(DesktopShortcuts)}={DesktopShortcuts}",
        $"{nameof(StartMenuShortcuts)}={StartMenuShortcuts}",
        $"{nameof(ShortcutGroupName)}={ShortcutGroupName}",
        $"{nameof(ExtraRepos)}=[{string.Join(", ", ExtraRepos.Select(x => $"{x}"))}]"
        ]);
    }
    /// <summary>
    /// Performs print help for <see cref="CliOptions"/>, keeping the operation consistent with the state and invariants of the surrounding CLI workflow.
    /// </summary>
    /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
    public static void PrintHelp(ILogger logger)
    {
        var repositorySlug = typeof(Program).Assembly.ToConsoleProductIdentity().RepositorySlug;
        logger.LogInformation($"""
LocalGPT setup helper

Usage:
  localgpt-setup [options]

Common examples:
  localgpt-setup                        (default: install Ollama and LocalGPT; no model pulls)
  localgpt-setup --install-ollama
  localgpt-setup --pull-models --range RTX3060  (explicit legacy model pull only)
  localgpt-setup --install-localgpt --force-delete
  localgpt-setup --setup-learning-base --repo {repositorySlug} --force-delete
  localgpt-setup --setup-learning-base --repo id-Software/DOOM
  localgpt-setup --setup-learning-base --repo lotgd/lotgd
  localgpt-setup --setup-learning-base --repo php/doc-en
  localgpt-setup --setup-learning-base --repo llvm/llvm-project
  localgpt-setup --import-recommended --force-delete
  localgpt-setup --all --force-delete

Options:
  --install-ollama           Install Ollama by downloading and running the official Windows EXE installer.
  --pull-models              Explicitly pull Ollama models. Never part of default or --all setup.
  --range <Slim|RTX3060|Full> Model set for explicit --pull-models only. Default: Slim.
  --install-localgpt         Install/update the latest platform-matched LocalGPT application and setup release.
  --update-localgpt          Alias for --install-localgpt; preserves installed user data.
  --licenses                 Show third-party notices and exit without installing.
  --repair-hyperlight        Download verified optional guest images from ghcr.io.
  --hyperlight-package <path> Restore from the pinned public Hyperlight .nupkg without downloading it.
  --enable-hyperlight        Enable Windows Hypervisor Platform with administrator approval. No automatic reboot.
  --all                      Run the combined setup without downloading models; select models in /install.
  --setup-learning-base      Prepare/import repositories into the learning base path.
  --import-recommended       Import the hardcoded recommended repository list.
  --repo <owner/repo>         Import one user-selected GitHub repository. Can be repeated; nothing in these examples is pulled automatically.
  --learnbase <path>          Learning base target path. Default: C:\learnbaseforlocalgpt.
  --start-localgpt           Start LocalGPT.exe from %LOCALAPPDATA%\LocalGPT.
  --release-source <mode>   Windows ZIPs: auto (GitHub then website), github or website.
  --localgpt-zip <path>      Use the supplied LocalGPT application ZIP without downloading it.
  --localgpt-setup-zip <path> Use the supplied matching setup ZIP without downloading it.
  --localgpt-exe <path>      Override LocalGPT executable path.
  --ollama-exe <path>        Override Ollama executable path. Default Windows location is %LOCALAPPDATA%\Programs\Ollama\ollama.exe.
  --port <number>            Port for LocalGPT. Default: 5000.
  --wait                     An options beside of opening with mouse to keep it running
  --no-browser               Start LocalGPT without opening the browser.
  --force-delete             Delete existing install/import folders before extracting. Not used by default.
  --all                      Install Ollama, pull models, install LocalGPT, import recommended repos, start LocalGPT.
  --verbose                  Print full exception details on failure.
  --help                     Show this help.
  --desktop-shortcuts        Create Desktop shortcuts to selected LocalGPT command files.
  --startmenu-shortcuts      Create Start Menu shortcuts to selected LocalGPT command files.
  --shortcuts                Create both Desktop and Start Menu shortcuts.
  --uninstall                Preview LocalGPT uninstall. Shows what would be removed, deletes nothing. DOESN'T TOUCH OLLAMA OR IT'S MODELS
  --uninstall --force-delete Actually remove LocalGPT files, launchers, shortcuts, and learning base. DOESN'T TOUCH OLLAMA OR IT'S MODELS
""");
    }

    /// <summary>
    /// Performs next value for <see cref="CliOptions"/>, keeping the operation consistent with the state and invariants of the surrounding CLI workflow.
    /// </summary>
    /// <param name="args">Args value supplied to the CLI operation and used when producing its result.</param>
    /// <param name="index">Index value supplied to the CLI operation and used when producing its result.</param>
    /// <param name="optionName">Option name value supplied to the CLI operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private static string NextValue(List<string> args, ref int index, string optionName)
    {
        if (index + 1 >= args.Count)
            throw new ArgumentException($"Missing value for {optionName}.");
        return args[++index];
    }

    /// <summary>
    /// Parses enum for <see cref="CliOptions"/>, keeping the operation consistent with the state and invariants of the surrounding CLI workflow.
    /// </summary>
    /// <typeparam name="T">Type used for t values handled by <see cref="CliOptions"/>.</typeparam>
    /// <param name="value">Value value supplied to the CLI operation and used when producing its result.</param>
    /// <returns>The t produced by the operation.</returns>
    private static T ParseEnum<T>(string value) where T : struct
    {
        if (Enum.TryParse<T>(value, ignoreCase: true, out var result))
            return result;
        throw new ArgumentException($"Invalid value '{value}' for {typeof(T).Name}.");
    }
}

