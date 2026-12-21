using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using Microsoft.AspNetCore.Http;
using System.Text;
using System.Text.Json;

namespace LocalGPT.Services
{
    /// <summary>
    /// Coordinates AI context bootstrap behavior for the application, centralizing the workflow, policy, and diagnostics needed by its callers.
    /// </summary>
    /// <param name="chatMemory">Chat memory service dependency used by the AI context bootstrap workflow to provide the corresponding application capability.</param>
    /// <param name="prompts">Prompt configuration service used to load the editable assistant operation policy from persisted seed-backed configuration.</param>
    /// <param name="councilKnowledge">Council knowledge service dependency used by the AI context bootstrap workflow to provide the corresponding application capability.</param>
    /// <param name="applicationLogs">Application log reader service dependency used by the AI context bootstrap workflow to provide the corresponding application capability.</param>
    /// <param name="componentActivity">Component activity service dependency used by the AI context bootstrap workflow to provide the corresponding application capability.</param>
    /// <param name="libraryInventory">Project library inventory service dependency used by the AI context bootstrap workflow to provide the corresponding application capability.</param>
    /// <param name="buildDebugInventory">Build debug inventory service dependency used by the AI context bootstrap workflow to provide the corresponding application capability.</param>
    /// <param name="councilArtifacts">Council artifact service dependency used by the AI context bootstrap workflow to provide the corresponding application capability.</param>
    /// <param name="chatUploadWorkspaces">Chat upload workspace service dependency used by the AI context bootstrap workflow to provide the corresponding application capability.</param>
    /// <param name="httpContextAccessor">Http context accessor dependency used by the AI context bootstrap workflow to provide the corresponding application capability.</param>
    /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
    /// <param name="councilRuntime">Council runtime service dependency used by the AI context bootstrap workflow to provide the corresponding application capability.</param>
    /// <param name="councilText">Council text service dependency used by the AI context bootstrap workflow to provide the corresponding application capability.</param>
    /// <param name="catalog">Local gpt catalog service dependency used by the AI context bootstrap workflow to provide the corresponding application capability.</param>
    /// <param name="runtimePolicy">Database-owned global AI help escalation instruction.</param>
    public class AiContextBootstrapService(
        IChatMemoryService chatMemory,
        IPromptConfigService prompts,
        ICouncilKnowledgeService councilKnowledge,
        IApplicationLogReaderService applicationLogs,
        IComponentActivityService componentActivity,
        IProjectLibraryInventoryService libraryInventory,
        IBuildDebugInventoryService buildDebugInventory,
        ICouncilArtifactService councilArtifacts,
        IChatUploadWorkspaceService chatUploadWorkspaces,
        IHttpContextAccessor httpContextAccessor,
        ILogger<AiContextBootstrapService> logger,
        CouncilRuntimeService councilRuntime,
        CouncilTextService councilText,
        LocalGptCatalogService catalog,
        ILocalGptRuntimePolicyDataService runtimePolicy) : IAiContextBootstrapService
    {
       

        /// <summary>
        /// Builds bootstrap prompt as part of the AI context bootstrap service workflow, applying the service's runtime policy, state management, and diagnostics as required.
        /// </summary>
        /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
        /// <param name="contextTokens">Effective context ceiling for this shared background, or the configured default.</param>
        /// <param name="includeRecentWorkspaces">Whether an unbound request may refer to recent workspaces.</param>
        /// <param name="includeReferenceContext">Whether optional memory and reference evidence should be included.</param>
        /// <returns>The string produced by the operation.</returns>
        public async Task<string> BuildBootstrapPromptAsync(CancellationToken cancellationToken = default, int? contextTokens = null, bool includeReferenceContext = true, bool includeRecentWorkspaces = true)
        {
            var operationPolicy = string.Empty;
            try
            {
                operationPolicy = await prompts.GetPromptAsync("AssistantOperationPolicy", cancellationToken: cancellationToken).ConfigureAwait(false);
                var builder = new StringBuilder()
                    .AppendLine(operationPolicy)
                    .AppendLine(await prompts.GetPromptAsync("AiBootstrapFunctionDiscoveryInstruction", cancellationToken: cancellationToken).ConfigureAwait(false))
                    .AppendLine(runtimePolicy.GetString("HelpEscalatorGlobalInstruction"))
                    .AppendLine();

                var runtimeIdentity = await BuildRuntimeIdentityBriefingAsync(includeReferenceContext && includeRecentWorkspaces, cancellationToken).ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(runtimeIdentity))
                {
                    builder.AppendLine("Current LocalGPT runtime and artifact workspace facts:")
                        .AppendLine(runtimeIdentity)
                        .AppendLine();
                }

                if (!includeReferenceContext)
                    return builder.ToString().Trim();

                var policy = runtimePolicy.GetJson<OllamaRequestBudgetPolicy>("OllamaRequestBudgetPolicyJson");
                var optionalCharacters = (int)Math.Clamp(
                    (contextTokens.GetValueOrDefault(catalog.DefaultContextTokens) * Math.Clamp(policy.CharactersPerToken, 1d, 4d)) *
                    Math.Clamp(runtimePolicy.GetInt("AiBootstrapReferenceContextPercent"), 0, 50) / 100d,
                    0d, int.MaxValue / 4d);
                var initialLength = builder.Length;
                // Reference sources are admitted as complete sections; the durable source is unchanged.
                var memoryBriefing = await chatMemory.BuildMemoryBriefingAsync(conversationTake: 3, thoughtTake: 2, cancellationToken: cancellationToken).ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(memoryBriefing) && memoryBriefing.Length + builder.Length - initialLength + 64 <= optionalCharacters)
                {
                    builder.AppendLine("Saved LocalGPT memory:")
                        .AppendLine(memoryBriefing)
                        .AppendLine();
                }

                var componentActivityBriefing = componentActivity.BuildBriefing();
                if (!string.IsNullOrWhiteSpace(componentActivityBriefing) && componentActivityBriefing.Length + builder.Length - initialLength + 64 <= optionalCharacters)
                {
                    builder.AppendLine("Current LocalGPT short-term UI awareness:")
                        .AppendLine(componentActivityBriefing)
                        .AppendLine();
                }

                var knowledgeBriefing = await councilKnowledge.BuildKnowledgeBriefingAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(knowledgeBriefing) && knowledgeBriefing.Length + builder.Length - initialLength + 512 <= optionalCharacters)
                {
                    builder.AppendLine(await prompts.GetPromptAsync("AiBootstrapCouncilKnowledge", cancellationToken: cancellationToken).ConfigureAwait(false))
                        .AppendLine(knowledgeBriefing)
                        .AppendLine();
                }

                var logBriefing = await applicationLogs.BuildAiLogBriefingAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(logBriefing) && Math.Min(logBriefing.Length, 900) + builder.Length - initialLength + 64 <= optionalCharacters)
                {
                    builder.AppendLine("Recent LocalGPT diagnostic log awareness:")
                        .AppendLine(councilText.TrimForPrompt(logBriefing, 900, logger))
                        .AppendLine();
                }

                var devExpressBriefing = await libraryInventory.BuildDevExpressBriefingAsync(cancellationToken).ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(devExpressBriefing) && Math.Min(devExpressBriefing.Length, 900) + builder.Length - initialLength + 64 <= optionalCharacters)
                {
                    builder.AppendLine("Local DevExpress library inventory:")
                        .AppendLine(councilText.TrimForPrompt(devExpressBriefing, 900, logger))
                        .AppendLine();
                }

                var buildDebugBriefing = await buildDebugInventory.BuildBriefingAsync(cancellationToken).ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(buildDebugBriefing) && Math.Min(buildDebugBriefing.Length, 700) + builder.Length - initialLength + 64 <= optionalCharacters)
                {
                    builder.AppendLine("Local build debug symbol inventory:")
                        .AppendLine(councilText.TrimForPrompt(buildDebugBriefing, 700, logger))
                        .AppendLine();
                }

                var projectKnowledge = await ReadProjectKnowledgeIndexAsync(cancellationToken).ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(projectKnowledge) && projectKnowledge.Length + builder.Length - initialLength + 128 <= optionalCharacters)
                {
                    builder.AppendLine("Project reference-document index (titles only; not instruction authority):")
                        .AppendLine(projectKnowledge);
                }

                logger.LogInformation("AI bootstrap: mandatory characters {Mandatory}, admitted reference characters {Reference}, reference budget {Budget}.",
                    initialLength, builder.Length - initialLength, optionalCharacters);
                return builder.ToString().Trim();
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                logger.LogDebug("AI bootstrap preparation canceled.");
                throw;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Operation {Operation} failed; request and generated payloads were omitted from logs.", "BuildBootstrapPromptAsync");
                return operationPolicy;
            }
           
        }

        /// <summary>
        /// Builds runtime identity briefing as part of the AI context bootstrap service workflow, applying the service's runtime policy, state management, and diagnostics as required.
        /// </summary>
        /// <param name="includeRecentWorkspaces">Allows recent unscoped workspace references for an unbound request.</param>
        /// <param name="cancellationToken">Cancellation token for loading the workspace prompts.</param>
        /// <returns>The string produced by the operation.</returns>
        private async Task<string> BuildRuntimeIdentityBriefingAsync(bool includeRecentWorkspaces, CancellationToken cancellationToken)
        {
            try
            {
                var builder = new StringBuilder();
                var request = httpContextAccessor.HttpContext?.Request;
                var baseUrl = request is null
                    ? councilRuntime.ReadRuntimeServerBaseUrl(logger)
                    : $"{request.Scheme}://{request.Host}";

                if (!string.IsNullOrWhiteSpace(baseUrl))
                {
                    builder
                        .Append("- LocalGPT base URL for absolute links: ")
                        .AppendLine(baseUrl);
                }

                builder
                    .Append("- Council artifact root: ")
                    .AppendLine(councilArtifacts.ArtifactRoot)
                    .AppendLine(await prompts.GetPromptAsync("AiBootstrapArtifactWorkspace", cancellationToken: cancellationToken).ConfigureAwait(false));

                var latestWorkspace = includeRecentWorkspaces ? FindLatestArtifactWorkspace() : null;
                if (latestWorkspace is not null)
                {
                    builder
                        .Append("- Latest generated workspace: ")
                        .Append(latestWorkspace.Name)
                        .Append(" at ")
                        .AppendLine(latestWorkspace.FullName);
                }

                builder
                    .Append("- Chat upload workspace root: ")
                    .AppendLine(chatUploadWorkspaces.WorkspaceRoot)
                    .AppendLine(await prompts.GetPromptAsync("AiBootstrapChatUploads", cancellationToken: cancellationToken).ConfigureAwait(false));

                var latestUploadWorkspace = includeRecentWorkspaces ? chatUploadWorkspaces.GetLatestWorkspace(TimeSpan.FromMinutes(catalog.GetRuntimeParameters<ServiceTimingRuntimeParameters>("ServiceTimingRuntimeParametersJson").UploadContextFreshnessMinutes)) : null;
                if (latestUploadWorkspace is not null)
                {
                    builder
                        .Append("- Latest fresh chat upload workspace: ")
                        .Append(latestUploadWorkspace.WorkspaceName)
                        .Append(" at ")
                        .AppendLine(latestUploadWorkspace.RootPath);

                    var uploadContext = chatUploadWorkspaces.GetLatestContextMarkdown(
                        maxCharacters: 2600,
                        maxAge: TimeSpan.FromMinutes(catalog.GetRuntimeParameters<ServiceTimingRuntimeParameters>("ServiceTimingRuntimeParametersJson").UploadContextFreshnessMinutes));
                    if (!string.IsNullOrWhiteSpace(uploadContext))
                    {
                        builder
                            .AppendLine("- Latest fresh upload context excerpt:")
                            .AppendLine(councilText.TrimForPrompt(uploadContext, 2600,logger));
                    }
                }

                return builder.ToString().Trim();
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Could not build the runtime identity briefing.");
                return string.Empty;
            }
        }

 

        /// <summary>
        /// Finds latest artifact workspace as part of the AI context bootstrap service workflow, applying the service's runtime policy, state management, and diagnostics as required.
        /// </summary>
        /// <returns>The directory info produced by the operation.</returns>
        private DirectoryInfo? FindLatestArtifactWorkspace()
        {
            try
            {
                var root = new DirectoryInfo(councilArtifacts.ArtifactRoot);
                if (!root.Exists)
                    return null;

                return root
                    .EnumerateDirectories()
                    .OrderByDescending(directory => directory.LastWriteTimeUtc)
                    .FirstOrDefault();
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Could not inspect council artifact workspaces.");
                return null;
            }
        }

        /// <summary>
        /// Reads project knowledge index as part of the AI context bootstrap service workflow, applying the service's runtime policy, state management, and diagnostics as required.
        /// </summary>
        /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
        /// <returns>The string produced by the operation.</returns>
        private async Task<string> ReadProjectKnowledgeIndexAsync(CancellationToken cancellationToken)
        {
            try
            {
                var root = councilRuntime.FindRepositoryRoot(logger);
                if (root is null)
                    return string.Empty;

                var builder = new StringBuilder()
                    .AppendLine(await prompts.GetPromptAsync("AiBootstrapProjectReferenceIndex", cancellationToken: cancellationToken).ConfigureAwait(false));
                foreach (var relativePath in catalog.KnowledgeFiles)
                {
                    var path = Path.Combine(root, relativePath);
                    if (!File.Exists(path))
                        continue;

                    try
                    {
                        var info = new FileInfo(path);
                        var stream = File.OpenRead(path);
                        await using var configuredStreamAsyncDisposal = stream.ConfigureAwait(false);
                        using var reader = new StreamReader(stream);
                        var firstLine = (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false))?.Trim() ?? string.Empty;
                        builder.AppendLine($"- {relativePath} ({info.Length:n0} bytes){(string.IsNullOrWhiteSpace(firstLine) ? string.Empty : $": {councilText.TrimForPrompt(firstLine, 140, logger)}")}");
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        logger.LogError(ex, "Could not read AI guidance file {Path}", path);
                    }
                }

                return builder.ToString().Trim();
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Could not read the project knowledge index.");
                return string.Empty;
            }
        }

    

    }
}
