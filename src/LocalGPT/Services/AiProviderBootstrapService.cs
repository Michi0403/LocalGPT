using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using Microsoft.EntityFrameworkCore;
using LocalGPT.Interfaces;
using Microsoft.Extensions.Options;

namespace LocalGPT.Services;

/// <summary>Loads user-maintainable provider bootstrap commands from LocalGPT knowledge and executes them only through the shared bounded console service.</summary>
/// <param name="databaseFactory">Queries all active provider reference entries without a summary-result cap.</param>
/// <param name="databaseInitializer">Ensures the database is ready before reading provider bootstrap profiles.</param>
/// <param name="regexPatterns">Parses profile blocks and validates provider model identifiers through database-backed regexes.</param>
/// <param name="console">Runs read-only and explicitly approved provider commands through the common console feed.</param>
/// <param name="jsonText">Applies the maintained LocalGPT JSON policy when reading provider profiles from Knowledge.</param>
/// <param name="platformRuntime">Platform runtime service used to select the operating-system-specific provider bootstrap token.</param>
/// <param name="ollamaPlatform">Platform-owned Ollama executable resolver used to keep Finder/desktop launches independent of shell PATH setup.</param>
/// <param name="ollamaProcesses">Existing Ollama process lifecycle service used instead of running a long-lived <c>ollama serve</c> command in the bounded foreground console.</param>
/// <param name="lmStudioPlatform">Platform-owned LM Studio/llmster executable resolver used to keep Finder/desktop launches independent of shell PATH setup.</param>
/// <param name="runtimeManagement">Verifies the downloaded-model inventory for guided LM Studio downloads.</param>
/// <param name="logger">Writes bounded provider-bootstrap diagnostics without logging command text.</param>
/// <param name="options">Options containing the caller-supplied values that control this operation.</param>
/// <param name="configurationWriter">Configuration writer dependency used by the AI provider bootstrap workflow to provide the corresponding application capability.</param>
/// <param name="providerRegistry">Ai provider configuration registry service dependency used by the AI provider bootstrap workflow to provide the corresponding application capability.</param>
public sealed class AiProviderBootstrapService(
    IDbContextFactory<LocalGptMemoryDbContext> databaseFactory,
    IDatabaseInitializationService databaseInitializer,
    IRegexPatternService regexPatterns,
    IConsoleCommandService console,
    IJsonTextService jsonText,
    IOptionsMonitor<global::LocalGPT.BusinessObjects.ConfigurationRoot> options,
    IConfigurationWriter configurationWriter,
    IAiProviderConfigurationRegistryService providerRegistry,
    IPlatformRuntimeService platformRuntime,
    IOllamaPlatformService ollamaPlatform,
    IOllamaProcessService ollamaProcesses,
    ILmStudioPlatformService lmStudioPlatform,
    IProviderRuntimeManagementService runtimeManagement,
    ILogger<AiProviderBootstrapService> logger) : IAiProviderBootstrapService
{
    /// <summary>Maintained offline Ollama alias baseline additively merged into older persisted bootstrap profiles; live provider search remains authoritative for newer/community models.</summary>
    private readonly IReadOnlyDictionary<string, string> MaintainedOllamaModelAliases =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
        // Public model-family tokens observed in Council presets from the supplied DB.
        // These are suggestions only: the live Ollama catalog determines availability.
        ["deepscaler-1.5b"] = "deepscaler:1.5b",
        ["deepseek-ocr-3b"] = "deepseek-ocr:3b",
        ["dolphin3-8b"] = "dolphin3:8b",
        ["openthinker-7b"] = "openthinker:7b",
        ["openthinker-32b"] = "openthinker:32b",
        ["gemma3-270m"] = "gemma3:270m",
        ["qwen2.5-coder-0.5b"] = "qwen2.5-coder:0.5b",
        ["qwen2.5-0.5b"] = "qwen2.5:0.5b",
        ["qwen3-0.6b"] = "qwen3:0.6b",
        ["qwen3.5-0.8b"] = "qwen3.5:0.8b",
        ["gemma3-1b"] = "gemma3:1b",
        ["llama3.2-1b"] = "llama3.2:1b",
        ["llama-guard3-1b"] = "llama-guard3:1b",
        ["tinyllama-1.1b"] = "tinyllama:1.1b",
        ["deepseek-r1-1.5b"] = "deepseek-r1:1.5b",
        ["qwen2.5-1.5b"] = "qwen2.5:1.5b",
        ["qwen2.5-coder-1.5b"] = "qwen2.5-coder:1.5b",
        ["qwen3-1.7b"] = "qwen3:1.7b",
        ["codegemma-2b"] = "codegemma:2b",
        ["gemma2-2b"] = "gemma2:2b",
        ["gemma3n-e2b"] = "gemma3n:e2b",
        ["gemma4-e2b"] = "gemma4:e2b",
        ["qwen3-vl-2b"] = "qwen3-vl:2b",
        ["qwen3.5-2b"] = "qwen3.5:2b",
        ["llama3.2-3b"] = "llama3.2:3b",
        ["qwen2.5-3b"] = "qwen2.5:3b",
        ["qwen2.5-coder-3b"] = "qwen2.5-coder:3b",
        ["phi3-3.8b"] = "phi3:3.8b",
        ["gemma3-4b"] = "gemma3:4b",
        ["gemma3n-e4b"] = "gemma3n:e4b",
        ["gemma4-e4b"] = "gemma4:e4b",
        ["qwen3-4b"] = "qwen3:4b",
        ["qwen3-vl-4b"] = "qwen3-vl:4b",
        ["qwen3.5-4b"] = "qwen3.5:4b",
        ["deepseek-coder-6.7b"] = "deepseek-coder:6.7b",
        ["codegemma-7b"] = "codegemma:7b",
        ["deepseek-r1-7b"] = "deepseek-r1:7b",
        ["llama2-7b"] = "llama2:7b",
        ["llama2-uncensored-7b"] = "llama2-uncensored:7b",
        ["mistral-7b"] = "mistral:7b",
        ["qwen2.5-7b"] = "qwen2.5:7b",
        ["qwen2.5-coder-7b"] = "qwen2.5-coder:7b",
        ["deepseek-r1-8b"] = "deepseek-r1:8b",
        ["llama3-8b"] = "llama3:8b",
        ["llama3.1-8b"] = "llama3.1:8b",
        ["llama-guard3-8b"] = "llama-guard3:8b",
        ["qwen3-8b"] = "qwen3:8b",
        ["qwen3-vl-8b"] = "qwen3-vl:8b",
        ["gemma2-9b"] = "gemma2:9b",
        ["qwen3.5-9b"] = "qwen3.5:9b",
        ["gemma3-12b"] = "gemma3:12b",
        ["gemma4-12b"] = "gemma4:12b",
        ["mistral-nemo-12b"] = "mistral-nemo:12b",
        ["llama2-13b"] = "llama2:13b",
        ["phi3-14b"] = "phi3:14b",
        ["phi-4-14b"] = "phi4:14b",
        ["qwen2.5-14b"] = "qwen2.5:14b",
        ["qwen2.5-coder-14b"] = "qwen2.5-coder:14b",
        ["qwen3-14b"] = "qwen3:14b",
        ["deepseek-r1-14b"] = "deepseek-r1:14b",
        ["deepseek-coder-v2-16b"] = "deepseek-coder-v2:16b",
        ["deepseek-v2-16b"] = "deepseek-v2:16b",
        ["gpt-oss-20b"] = "gpt-oss:20b",
        ["mistral-small-22b"] = "mistral-small:22b",
        ["mistral-small-24b"] = "mistral-small:24b",
        ["gemma4-26b"] = "gemma4:26b",
        ["gemma2-27b"] = "gemma2:27b",
        ["gemma3-27b"] = "gemma3:27b",
        ["qwen3.5-27b"] = "qwen3.5:27b",
        ["qwen3.6-27b"] = "qwen3.6:27b",
        ["qwen3-30b"] = "qwen3:30b",
        ["qwen3-vl-30b"] = "qwen3-vl:30b",
        ["qwen3-coder-30b"] = "qwen3-coder:30b",
        ["gemma4-31b"] = "gemma4:31b",
        ["deepseek-r1-32b"] = "deepseek-r1:32b",
        ["qwen2.5-32b"] = "qwen2.5:32b",
        ["qwen2.5-coder-32b"] = "qwen2.5-coder:32b",
        ["qwen3-32b"] = "qwen3:32b",
        ["qwen3-vl-32b"] = "qwen3-vl:32b",
        ["deepseek-coder-33b"] = "deepseek-coder:33b",
        ["command-r-35b"] = "command-r:35b",
        ["qwen3.5-35b"] = "qwen3.5:35b",
        ["qwen3.6-35b"] = "qwen3.6:35b",
        ["llama3.3-70b"] = "llama3.3:70b",
        ["deepseek-r1-70b"] = "deepseek-r1:70b",
        ["llama2-uncensored-70b"] = "llama2-uncensored:70b",
        ["qwen2.5-72b"] = "qwen2.5:72b",
        ["gpt-oss-120b"] = "gpt-oss:120b",
        ["qwen3.5-122b"] = "qwen3.5:122b",
        ["qwen3-vl-235b"] = "qwen3-vl:235b",
        ["qwen3-235b"] = "qwen3:235b",
        ["llama3.1-405b"] = "llama3.1:405b",
        ["llama3.2-11b-vision"] = "llama3.2-vision:11b",
        ["llama4-scout"] = "llama4:scout",
        ["llama4-maverick"] = "llama4:maverick",
        ["mixtral-8x7b"] = "mixtral:8x7b",
        ["mixtral-8x22b"] = "mixtral:8x22b",
        };


    /// <summary>Returns provider bootstrap profiles from local knowledge for the current operating-system family.</summary>
    /// <inheritdoc />
    public async Task<IReadOnlyList<AiProviderBootstrapProfile>> GetProfilesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var blockRegexV2 = await regexPatterns.GetRegexAsync("builtin.ai-provider-bootstrap-block-v2").ConfigureAwait(false);
            var blockRegexV1 = await regexPatterns.GetRegexAsync("builtin.ai-provider-bootstrap-block").ConfigureAwait(false);
            if (blockRegexV2 is null && blockRegexV1 is null)
                throw new InvalidOperationException("The AI-provider bootstrap profile regex is unavailable.");
            var platform = platformRuntime.ProviderBootstrapToken;
            // The general Knowledge service deliberately returns a bounded summary. Model
            // bootstrap records must not disappear as unrelated learning entries accumulate.
            // Read all active records from the same persisted SQLite source, preserving the
            // user's edited/approved profile precedence and existing regex validation.
            await databaseInitializer.InitializeAsync(cancellationToken).ConfigureAwait(false);
            await using var db = await databaseFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
            var now = DateTime.UtcNow;
            var entries = await db.CouncilKnowledgeEntries.AsNoTracking()
                .Where(entry => entry.Scope != CouncilKnowledgeEntry.PassageScope && !entry.IsArchived &&
                    entry.ReviewStatus != "Archived" &&
                    entry.ReviewStatus != "Deprecated" &&
                    entry.ReviewStatus != "Superseded" &&
                    entry.ReviewStatus != "Expired" &&
                    (entry.ExpiresAtUtc == null || entry.ExpiresAtUtc > now))
                .OrderByDescending(entry => entry.IsPinned)
                .ThenByDescending(entry => entry.IsUserApproved)
                .ThenBy(entry => entry.ReviewStatus)
                .ThenByDescending(entry => entry.UpdatedAtUtc)
                .ToListAsync(cancellationToken).ConfigureAwait(false);
            var profiles = new List<AiProviderBootstrapProfile>();
            foreach (var entry in entries.OrderByDescending(item => item.IsUserApproved).ThenByDescending(item => item.UpdatedAtUtc))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var content = entry.Content ?? string.Empty;
                var v2Matches = blockRegexV2?.Matches(content);
                var matches = v2Matches is { Count: > 0 } ? v2Matches : blockRegexV1?.Matches(content);
                if (matches is null)
                    continue;
                foreach (System.Text.RegularExpressions.Match match in matches)
                {
                    try
                    {
                        var profile = jsonText.Deserialize<AiProviderBootstrapProfile>(match.Groups["json"].Value);
                        if (profile is null || string.IsNullOrWhiteSpace(profile.Key) || !string.Equals(profile.Platform, platform, StringComparison.OrdinalIgnoreCase))
                            continue;
                        NormalizeProfile(profile);
                        profiles.Add(profile);
                    }
                    catch (JsonException exception)
                    {
                        logger.LogWarning(exception, "Ignored malformed AI-provider bootstrap profile in knowledge entry {KnowledgeEntryId}; profile content was omitted.", entry.Id);
                    }
                }
            }
            var result = profiles
                .GroupBy(item => item.Key, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First())
                .OrderBy(item => item.DisplayName, StringComparer.OrdinalIgnoreCase)
                .ToList();
            var localOllama = result.FirstOrDefault(profile => profile.Key is "ollama-windows" or "ollama-macos" or "ollama-linux");
            if (localOllama is not null && Uri.TryCreate(localOllama.Endpoint, UriKind.Absolute, out var endpoint)
                && endpoint.IsLoopback && endpoint.Port == 11434 && endpoint.AbsolutePath == "/")
            {
                localOllama.Endpoint = ollamaProcesses.GetLocalEndpoint(ollamaProcesses.ReadRuntimeOptions()).GetLeftPart(UriPartial.Authority);
            }
            logger.LogInformation("Loaded {ProfileCount} knowledge-backed AI-provider bootstrap profile(s) for platform {Platform}.", result.Count, platform);
            return result;
        }
        catch (OperationCanceledException exception)
        {
            logger.LogDebug(exception, "Loading AI-provider bootstrap profiles was cancelled.");
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Loading AI-provider bootstrap profiles failed.");
            throw;
        }
    }

    /// <summary>Runs the profile's read-only local detection command.</summary>
    /// <inheritdoc />
    public async Task<LocalConsoleCommandResult> DetectAsync(string profileKey, CancellationToken cancellationToken = default)
    {
        try
        {
            var profile = await RequireProfileAsync(profileKey, cancellationToken).ConfigureAwait(false);
            return await ExecuteProfileCommandAsync(profile, "Detect provider", profile.DetectCommand, isReadOnly: true, userConfirmed: false, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException exception) { logger.LogDebug(exception, "Provider detection was cancelled."); throw; }
        catch (Exception exception) { logger.LogError(exception, "Provider detection failed for profile {ProfileKey}; command text was omitted.", profileKey); throw; }
    }

    /// <summary>Runs the profile's read-only local model-listing command.</summary>
    /// <inheritdoc />
    public async Task<LocalConsoleCommandResult> ListModelsAsync(string profileKey, CancellationToken cancellationToken = default)
    {
        try
        {
            var profile = await RequireProfileAsync(profileKey, cancellationToken).ConfigureAwait(false);
            return await ExecuteProfileCommandAsync(profile, "List provider models", profile.ListModelsCommand, isReadOnly: true, userConfirmed: false, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException exception) { logger.LogDebug(exception, "Provider model listing was cancelled."); throw; }
        catch (Exception exception) { logger.LogError(exception, "Provider model listing failed for profile {ProfileKey}; command/output text was omitted.", profileKey); throw; }
    }

    /// <summary>Runs the profile's user-confirmed installation command.</summary>
    /// <inheritdoc />
    public async Task<LocalConsoleCommandResult> InstallAsync(string profileKey, bool userConfirmed, CancellationToken cancellationToken = default)
    {
        try
        {
            var profile = await RequireProfileAsync(profileKey, cancellationToken).ConfigureAwait(false);
            return await ExecuteProfileCommandAsync(profile, "Install provider", profile.InstallCommand, isReadOnly: false, userConfirmed, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException exception) { logger.LogDebug(exception, "Provider installation was cancelled."); throw; }
        catch (Exception exception) { logger.LogError(exception, "Provider installation failed for profile {ProfileKey}; command text was omitted.", profileKey); throw; }
    }

    /// <summary>Runs the profile's user-confirmed update command, falling back to the maintained install command for older customized profile records.</summary>
    /// <inheritdoc />
    public async Task<LocalConsoleCommandResult> UpdateAsync(string profileKey, bool userConfirmed, CancellationToken cancellationToken = default)
    {
        try
        {
            var profile = await RequireProfileAsync(profileKey, cancellationToken).ConfigureAwait(false);
            var command = string.IsNullOrWhiteSpace(profile.UpdateCommand) ? profile.InstallCommand : profile.UpdateCommand;
            return await ExecuteProfileCommandAsync(profile, "Update provider", command, isReadOnly: false, userConfirmed, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException exception) { logger.LogDebug(exception, "Provider update was cancelled."); throw; }
        catch (Exception exception) { logger.LogError(exception, "Provider update failed for profile {ProfileKey}; command text was omitted.", profileKey); throw; }
    }

    /// <summary>Starts the selected runtime after explicit confirmation, using the maintained Ollama lifecycle service when the profile represents Ollama.</summary>
    /// <inheritdoc />
    public async Task<LocalConsoleCommandResult> StartAsync(string profileKey, bool userConfirmed, CancellationToken cancellationToken = default)
    {
        try
        {
            var profile = await RequireProfileAsync(profileKey, cancellationToken).ConfigureAwait(false);
            if (IsOllamaProfile(profile))
            {
                if (!userConfirmed)
                    throw new InvalidOperationException("Starting Ollama requires explicit user confirmation.");
                if (!Uri.TryCreate(profile.Endpoint, UriKind.Absolute, out var endpoint) || !endpoint.IsLoopback)
                    throw new InvalidOperationException("Manage this Ollama server on its host. LocalGPT starts only its configured local listener.");
                if (endpoint.Port != ollamaProcesses.GetLocalEndpoint(ollamaProcesses.ReadRuntimeOptions()).Port || endpoint.Scheme != Uri.UriSchemeHttp)
                    throw new InvalidOperationException("This profile points to a different listener. Configure the Ollama port in Install or start that listener on its host.");
                var status = await ollamaProcesses.StartAsync(cancellationToken).ConfigureAwait(false);
                return CreateOllamaProcessResult(status);
            }
            return await ExecuteProfileCommandAsync(profile, "Start provider", profile.StartCommand, isReadOnly: false, userConfirmed, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException exception) { logger.LogDebug(exception, "Provider startup was cancelled."); throw; }
        catch (Exception exception) { logger.LogError(exception, "Provider startup failed for profile {ProfileKey}; command text was omitted.", profileKey); throw; }
    }

    /// <summary>Runs a user-confirmed provider model-install command after validating and alias-resolving the model identifier.</summary>
    /// <inheritdoc />
    public async Task<LocalConsoleCommandResult> InstallModelAsync(string profileKey, string modelId, bool userConfirmed, CancellationToken cancellationToken = default)
    {
        try
        {
            var profile = await RequireProfileAsync(profileKey, cancellationToken).ConfigureAwait(false);
            var resolved = await ResolveModelIdAsync(profileKey, modelId, cancellationToken).ConfigureAwait(false);
            if (IsOllamaProfile(profile))
            {
                if (!userConfirmed)
                    throw new InvalidOperationException("Pulling an Ollama model requires explicit user confirmation.");
                if (!Uri.TryCreate(profile.Endpoint, UriKind.Absolute, out var endpoint)
                    || endpoint.Scheme is not ("http" or "https") || endpoint.UserInfo.Length != 0)
                    throw new InvalidOperationException("Select a valid Ollama HTTP endpoint before pulling a model.");
                return await ollamaProcesses.PullAsync(endpoint, resolved, cancellationToken).ConfigureAwait(false);
            }
            if (profile.Key is "lmstudio-windows" or "lmstudio-macos" or "lmstudio-linux")
                return await runtimeManagement.DownloadLmStudioModelAsync(profile, resolved, userConfirmed, cancellationToken).ConfigureAwait(false);
            var command = profile.InstallModelCommandTemplate.Replace("{{model}}", resolved, StringComparison.Ordinal);
            return await ExecuteProfileCommandAsync(profile, $"Install model {resolved}", command, isReadOnly: false, userConfirmed, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException exception) { logger.LogDebug(exception, "Provider model installation was cancelled."); throw; }
        catch (Exception exception) { logger.LogError(exception, "Provider model installation failed for profile {ProfileKey}; model/command values were omitted.", profileKey); throw; }
    }

    /// <summary>Registers the profile endpoint in LocalGPT's existing provider configuration after explicit confirmation.</summary>
    /// <inheritdoc />
    public async Task<string> ConfigureEndpointAsync(string profileKey, bool userConfirmed, CancellationToken cancellationToken = default)
    {
        try
        {
            if (!userConfirmed)
                throw new InvalidOperationException("Registering an AI provider endpoint requires explicit user confirmation.");
            var profile = await RequireProfileAsync(profileKey, cancellationToken).ConfigureAwait(false);
            if (!Uri.TryCreate(profile.Endpoint, UriKind.Absolute, out var endpointUri) || !endpointUri.IsLoopback)
                throw new InvalidOperationException("Initial provider bootstrap may only register a loopback endpoint. Remote providers remain user-configured separately.");
            var current = options.CurrentValue;
            var draft = providerRegistry.CreateDetachedDraft(current.AICore);
            if (profile.ProviderKind.Equals(ProviderModelKinds.Ollama, StringComparison.OrdinalIgnoreCase)
                || profile.ProviderKind.Equals("Ollama", StringComparison.OrdinalIgnoreCase))
            {
                var exists = draft.OllamaCore.Uri.Equals(profile.Endpoint, StringComparison.OrdinalIgnoreCase)
                    || draft.OllamaCores.Any(item => item.Uri.Equals(profile.Endpoint, StringComparison.OrdinalIgnoreCase));
                if (!exists)
                {
                    if (string.IsNullOrWhiteSpace(draft.OllamaCore.Uri))
                        draft.OllamaCore = new OllamaCoreOptions { Uri = profile.Endpoint, ModelName = string.Empty };
                    else
                        draft.OllamaCores.Add(new OllamaCoreOptions { Uri = profile.Endpoint, ModelName = string.Empty });
                }
            }
            else if (profile.ProviderKind.Equals(ProviderModelKinds.OpenAICompatible, StringComparison.OrdinalIgnoreCase)
                || profile.ProviderKind.Equals("ChatGPTLocal", StringComparison.OrdinalIgnoreCase))
            {
                var exists = draft.ChatGPTLocalCore.Endpoint.Equals(profile.Endpoint, StringComparison.OrdinalIgnoreCase)
                    || draft.ChatGPTLocalCores.Any(item => item.Endpoint.Equals(profile.Endpoint, StringComparison.OrdinalIgnoreCase));
                if (!exists)
                {
                    if (string.IsNullOrWhiteSpace(draft.ChatGPTLocalCore.Endpoint))
                        draft.ChatGPTLocalCore = new ChatGPTLocalCoreOptions { Endpoint = profile.Endpoint, ApiKey = string.Empty, ModelName = string.Empty };
                    else
                        draft.ChatGPTLocalCores.Add(new ChatGPTLocalCoreOptions { Endpoint = profile.Endpoint, ApiKey = string.Empty, ModelName = string.Empty });
                }
            }
            else
            {
                throw new InvalidOperationException($"Provider kind '{profile.ProviderKind}' is not supported by the initial local-provider bootstrap configuration bridge.");
            }

            await configurationWriter.SaveAsync(new global::LocalGPT.BusinessObjects.ConfigurationRoot
            {
                LoggingCore = current.LoggingCore,
                PythonCore = current.PythonCore,
                ConnectionStringsCore = current.ConnectionStringsCore,
                AICore = draft,
                LocalGPT = current.LocalGPT
            }, cancellationToken).ConfigureAwait(false);
            logger.LogInformation("Registered loopback AI provider profile {ProfileKey} in LocalGPT user configuration.", profile.Key);
            return profile.Endpoint;
        }
        catch (OperationCanceledException exception) { logger.LogDebug(exception, "Registering provider endpoint was cancelled."); throw; }
        catch (Exception exception) { logger.LogError(exception, "Registering provider endpoint failed for profile {ProfileKey}; endpoint details omitted.", profileKey); throw; }
    }

    /// <summary>Maps a generic recommendation identifier to the provider's user-maintainable alias and validates it as a single command token.</summary>
    /// <inheritdoc />
    public async Task<string> ResolveModelIdAsync(string profileKey, string recommendationId, CancellationToken cancellationToken = default)
    {
        try
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(recommendationId);
            var profile = await RequireProfileAsync(profileKey, cancellationToken).ConfigureAwait(false);
            var candidate = profile.ModelAliases.TryGetValue(recommendationId.Trim(), out var alias) ? alias : recommendationId.Trim();
            var modelRegex = await regexPatterns.GetRegexAsync("builtin.provider-model-token-pattern").ConfigureAwait(false)
                ?? throw new InvalidOperationException("The provider model-token regex is unavailable.");
            if (!modelRegex.IsMatch(candidate))
                throw new InvalidDataException("The provider model identifier is not a safe single command token. Update the knowledge alias instead of embedding shell syntax.");
            return candidate;
        }
        catch (OperationCanceledException exception) { logger.LogDebug(exception, "Resolving provider model identifier was cancelled."); throw; }
        catch (Exception exception) { logger.LogError(exception, "Resolving provider model identifier failed; identifier text was omitted."); throw; }
    }

    /// <summary>
    /// Performs require profile as part of the AI provider bootstrap service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="profileKey">Profile key value supplied to the AI provider bootstrap operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The AI provider bootstrap profile produced by the operation.</returns>
    private async Task<AiProviderBootstrapProfile> RequireProfileAsync(string profileKey, CancellationToken cancellationToken)
    {
        try
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(profileKey);
            var profile = (await GetProfilesAsync(cancellationToken).ConfigureAwait(false))
                .FirstOrDefault(item => item.Key.Equals(profileKey.Trim(), StringComparison.OrdinalIgnoreCase));
            return profile ?? throw new KeyNotFoundException($"AI-provider bootstrap profile '{profileKey}' was not found for the current platform.");
        }
        catch (OperationCanceledException exception) { logger.LogDebug(exception, "Resolving provider bootstrap profile was cancelled."); throw; }
        catch (Exception exception) { logger.LogError(exception, "Resolving provider bootstrap profile {ProfileKey} failed.", profileKey); throw; }
    }

    /// <summary>
    /// Executes profile command as part of the AI provider bootstrap service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="profile">Profile value supplied to the AI provider bootstrap operation and used when producing its result.</param>
    /// <param name="displayName">Display name value supplied to the AI provider bootstrap operation and used when producing its result.</param>
    /// <param name="command">Command value supplied to the AI provider bootstrap operation and used when producing its result.</param>
    /// <param name="isReadOnly">Value indicating whether is read only should apply to this operation.</param>
    /// <param name="userConfirmed">Value indicating whether user confirmed should apply to this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The local console command result produced by the operation.</returns>
    private async Task<LocalConsoleCommandResult> ExecuteProfileCommandAsync(
        AiProviderBootstrapProfile profile,
        string displayName,
        string command,
        bool isReadOnly,
        bool userConfirmed,
        CancellationToken cancellationToken)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(command))
                throw new InvalidOperationException("The selected provider knowledge profile does not define this command for the current platform.");
            return await console.ExecuteAsync(new LocalConsoleCommandRequest
            {
                DisplayName = $"{displayName}: {profile.DisplayName}",
                Shell = profile.Shell,
                CommandText = command,
                Environment = BuildProviderCommandEnvironment(profile),
                IsReadOnly = isReadOnly,
                UserConfirmed = userConfirmed,
                TimeoutSeconds = isReadOnly ? 30 : 3600
            }, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException exception) { logger.LogDebug(exception, "Executing provider bootstrap command was cancelled."); throw; }
        catch (Exception exception) { logger.LogError(exception, "Executing provider bootstrap command failed; command text was omitted."); throw; }
    }


    /// <summary>Builds a bounded PATH override for a provider CLI discovered through the platform service.</summary>
    /// <param name="profile">Selected provider bootstrap profile.</param>
    /// <returns>Environment entries passed only to the reviewed provider command.</returns>
    private List<ToolchainEnvironmentVariableSetting> BuildProviderCommandEnvironment(AiProviderBootstrapProfile profile)
    {
        var environment = new List<ToolchainEnvironmentVariableSetting>();
        if (IsOllamaProfile(profile) && Uri.TryCreate(profile.Endpoint, UriKind.Absolute, out var endpoint)
            && endpoint.Scheme is "http" or "https" && endpoint.UserInfo.Length == 0)
            environment.Add(new() { Name = "OLLAMA_HOST", Value = endpoint.AbsoluteUri, Source = "Selected Ollama endpoint", IsEnabled = true });
        try
        {
            var executable = ResolveProviderExecutable(profile);
            if (string.IsNullOrWhiteSpace(executable))
                return environment;

            var directory = Path.GetDirectoryName(executable);
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
                return environment;

            var inheritedPath = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
            var pathEntries = inheritedPath
                .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(item => !string.Equals(item, directory, platformRuntime.PathComparison));
            var value = string.Join(Path.PathSeparator, new[] { directory }.Concat(pathEntries));
            environment.Add(new()
            {
                Name = "PATH",
                Value = value,
                Source = $"LocalGPT {profile.DisplayName} platform discovery",
                IsEnabled = true
            });
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Could not enrich provider command PATH for profile {ProfileKey}; inherited PATH will be used.", profile.Key);
        }
        return environment;
    }

    /// <summary>Resolves the CLI executable associated with a built-in local provider profile.</summary>
    /// <param name="profile">Selected provider profile.</param>
    /// <returns>Resolved executable path, or <see langword="null"/> when the provider is not installed yet.</returns>
    private string? ResolveProviderExecutable(AiProviderBootstrapProfile profile)
    {
        try
        {
            if (profile.ProviderKind.Equals("Ollama", StringComparison.OrdinalIgnoreCase)
                || profile.Key.StartsWith("ollama-", StringComparison.OrdinalIgnoreCase))
                return ollamaPlatform.ResolveExecutable();

            if (profile.Key.StartsWith("lmstudio-", StringComparison.OrdinalIgnoreCase)
                || profile.DisplayName.Contains("LM Studio", StringComparison.OrdinalIgnoreCase)
                || profile.DisplayName.Contains("llmster", StringComparison.OrdinalIgnoreCase))
                return lmStudioPlatform.ResolveExecutable();

            return null;
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Could not resolve provider executable for profile {ProfileKey}; inherited PATH will be used.", profile.Key);
            return null;
        }
    }

    /// <summary>Checks the provider kind and profile key against LocalGPT's Ollama bootstrap identifiers.</summary>
    /// <param name="profile">Provider bootstrap profile being classified.</param>
    /// <returns><see langword="true"/> when the profile represents Ollama; otherwise <see langword="false"/>.</returns>
    public bool IsOllamaProfile(AiProviderBootstrapProfile profile)
    {
        try
        {
            return profile.ProviderKind.Equals("Ollama", StringComparison.OrdinalIgnoreCase)
                || profile.Key.StartsWith("ollama-", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Determining whether a provider bootstrap profile is Ollama failed; command text was omitted.");
            throw;
        }
    }

    /// <summary>Adapts the existing Ollama process lifecycle status to the bootstrap action result contract used by HTTP/DXFunction callers.</summary>
    /// <param name="status">Ollama lifecycle status produced by the maintained process service.</param>
    /// <returns>A console-shaped result that preserves the bootstrap service's existing public action contract.</returns>
    private LocalConsoleCommandResult CreateOllamaProcessResult(OllamaProcessStatus status)
    {
        try
        {
            return new LocalConsoleCommandResult
            {
                OperationId = Guid.NewGuid(),
                Succeeded = status.OperationSucceeded,
                ExitCode = status.OperationSucceeded ? 0 : null,
                Shell = nameof(IOllamaProcessService),
                StandardOutput = status.Message,
                Status = status.Message
            };
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Adapting Ollama lifecycle status to the provider bootstrap result failed; executable and command values were omitted.");
            throw;
        }
    }


    /// <summary>
    /// Normalizes profile as part of the AI provider bootstrap service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="profile">Profile value supplied to the AI provider bootstrap operation and used when producing its result.</param>
    private void NormalizeProfile(AiProviderBootstrapProfile profile)
    {
        try
        {
            profile.Key = profile.Key.Trim().ToLowerInvariant();
            profile.DisplayName = string.IsNullOrWhiteSpace(profile.DisplayName) ? profile.Key : profile.DisplayName.Trim();
            profile.ProviderKind = profile.ProviderKind.Trim();
            profile.Platform = profile.Platform.Trim().ToLowerInvariant();
            profile.Endpoint = profile.Endpoint.Trim();
            profile.SourceUrl = profile.SourceUrl.Trim();
            profile.ModelCatalogUrl = profile.ModelCatalogUrl.Trim();
            profile.UpdateCommand = profile.UpdateCommand?.Trim() ?? string.Empty;
            profile.ModelAliases = new Dictionary<string, string>(profile.ModelAliases ?? new Dictionary<string, string>(), StringComparer.OrdinalIgnoreCase);
            if (profile.ProviderKind.Equals("Ollama", StringComparison.OrdinalIgnoreCase)
                || profile.Key.StartsWith("ollama-", StringComparison.OrdinalIgnoreCase))
            {
                foreach (var maintainedAlias in MaintainedOllamaModelAliases)
                {
                    if (!profile.ModelAliases.ContainsKey(maintainedAlias.Key))
                        profile.ModelAliases[maintainedAlias.Key] = maintainedAlias.Value;
                }
            }
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Normalizing provider bootstrap profile failed; command text was omitted.");
            throw;
        }
    }


}
