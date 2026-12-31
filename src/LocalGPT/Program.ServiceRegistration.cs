using Azure;
using Azure.AI.OpenAI;
using DevExpress.AIIntegration.Blazor.Chat;
using DevExpress.AIIntegration.Chat;
using DevExpress.CodeParser;
using DevExpress.DataProcessing.InMemoryDataProcessor;
using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Components;
using LocalGPT.Diagnostics;
using LocalGPT.Helper;
using LocalGPT.Hubs;
using LocalGPT.Interfaces;
using LocalGPT.Services;
using LocalGPT.Services.Formatting;
using LocalGPT.Services.Persistence;
using LocalGPT.Services.OneWire;
using Microsoft.AspNetCore.Components.Server;
using Microsoft.AspNetCore.Components.Server.Circuits;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting.StaticWebAssets;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Localization;
using Microsoft.Extensions.Options;
using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.ServiceModel.Channels;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using LocalGPT.Services.Helpers;

namespace LocalGPT
{
    /// <summary>
    /// Represents a program application type, grouping the state and behavior that belong to that domain concept.
    /// </summary>
    public static partial class Program
    {
    /// <summary>
        /// Performs configure options and services for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
        /// </summary>
        /// <param name="builder">Builder value supplied to the program operation and used when producing its result.</param>
        /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
        private static void ConfigureOptionsAndServices(WebApplicationBuilder builder, ILogger logger)
        {
            try
            {
                builder.Services
               .AddOptions<LocalGPT.BusinessObjects.ConfigurationRoot>()
               .Bind(builder.Configuration);
                builder.Services.Configure<NativeCommandOptions>(
                    builder.Configuration.GetSection(NativeCommandOptions.SectionName));
                builder.Services.Configure<RemoteWebEndpointOptions>(
                    builder.Configuration.GetSection(RemoteWebEndpointOptions.SectionName));
                builder.Services.Configure<McpGatewayOptions>(
                    builder.Configuration.GetSection(McpGatewayOptions.SectionName));
                builder.Services.AddDataProtection();
                builder.Services.AddSingleton<OptionalChatProviders>();
                builder.Services.AddHostedService(sp => sp.GetRequiredService<OptionalChatProviders>());
                builder.Services.AddHttpClient("OptionalChatProviders", options =>
                {
                    options.Timeout = Timeout.InfiniteTimeSpan;
                    options.MaxResponseContentBufferSize = 8 * 1024 * 1024;
                }).RemoveAllLoggers().ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
                {
                    AllowAutoRedirect = false,
                    UseCookies = false
                });
                builder.Services.AddSingleton<LocalGPT.Mcp.LocalGptMcpConfigurationPolicy>();
                builder.Services.AddScoped<LocalGPT.Mcp.LocalGptMcpGatewayAccessor>();
                builder.Services.AddScoped<LocalGPT.Mcp.LocalGptMcpEndpoint>();
                builder.Services.AddHostedService<LocalGPT.Mcp.LocalGptMcpListenerHostedService>();

                // PublisherStudio-style application boundaries: runtime helpers are injected services,
                // not mutable process-wide utility classes.
                var applicationVersion = typeof(Program).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";
                builder.Services.AddSingleton<ICustomVersion>(new CustomVersion(applicationVersion));
                builder.Services.AddSingleton<LocalGptCatalogService>();
                builder.Services.AddSingleton<ILocalGptRequestFactoryService, LocalGptRequestFactoryService>();
                builder.Services.AddSingleton<ICouncilTextPatternDataService, CouncilTextPatternDataService>();
                builder.Services.AddScoped<ICouncilDxFunctionPolicyDataService, CouncilDxFunctionPolicyDataService>();
                builder.Services.AddSingleton<CouncilTextService>();
                builder.Services.AddSingleton<AsciiChatTextService>();
                builder.Services.AddSingleton<CouncilRuntimeService>();
                builder.Services.AddSingleton<SqliteUtilityService>();
                builder.Services.AddSingleton<CouncilKnowledgeContentService>();
                builder.Services.AddScoped<DevExpressChatService>();
                builder.Services.AddSingleton<AiDiscoveryService>();
                builder.Services.AddSingleton<SqliteGridPresentationService>();
                builder.Services.AddSingleton<NavigationUrlService>();
                builder.Services.AddSingleton<ComponentActivityService>();
                builder.Services.AddSingleton<IComponentActivityService>(services =>
                    services.GetRequiredService<ComponentActivityService>());
                builder.Services.AddSingleton<IServiceActivityService>(services =>
                    services.GetRequiredService<ComponentActivityService>());
                builder.Services.AddSingleton<IJsonTextService, JsonTextService>();
                builder.Services.AddSingleton<IConfigurationWriter, ConfigurationWriter>();
                builder.Services.AddSingleton<IAiProviderConfigurationRegistryService, AiProviderConfigurationRegistryService>();
                builder.Services.AddSingleton<INetworkCertificateService, NetworkCertificateService>();
                builder.Services.AddSingleton<IAiConnectivityProbe, AiConnectivityProbe>();
                if (OperatingSystem.IsWindows())
                {
                    builder.Services.AddSingleton<IPlatformRuntimeService, WindowsPlatformRuntimeService>();
                    builder.Services.AddSingleton<ILocalConsolePlatformService, WindowsLocalConsolePlatformService>();
                    builder.Services.AddSingleton<IHardwarePlatformProbeService, WindowsHardwarePlatformProbeService>();
                    builder.Services.AddSingleton<IRuntimeSecretFileProtectionService, WindowsRuntimeSecretFileProtectionService>();
                }
                else
                {
                    builder.Services.AddSingleton<IPlatformRuntimeService, UnixPlatformRuntimeService>();
                    builder.Services.AddSingleton<ILocalConsolePlatformService, UnixLocalConsolePlatformService>();
                    builder.Services.AddSingleton<IHardwarePlatformProbeService, UnixHardwarePlatformProbeService>();
                    builder.Services.AddSingleton<IRuntimeSecretFileProtectionService, UnixRuntimeSecretFileProtectionService>();
                }
                builder.Services.AddSingleton<ILocalGptApplicationPathService, LocalGptApplicationPathService>();
                builder.Services.AddSingleton<ILocalGptUiLayoutService, LocalGptUiLayoutService>();
                builder.Services.AddScoped<AssistantToolLayoutService>();

                if (OperatingSystem.IsWindows())
                {
                    builder.Services.AddSingleton<IOllamaPlatformService, WindowsOllamaPlatformService>();
                    builder.Services.AddSingleton<ILmStudioPlatformService, WindowsLmStudioPlatformService>();
                }
                else if (OperatingSystem.IsMacOS())
                {
                    builder.Services.AddSingleton<IOllamaPlatformService, MacOsOllamaPlatformService>();
                    builder.Services.AddSingleton<ILmStudioPlatformService, MacOsLmStudioPlatformService>();
                }
                else if (OperatingSystem.IsLinux())
                {
                    builder.Services.AddSingleton<IOllamaPlatformService, LinuxOllamaPlatformService>();
                    builder.Services.AddSingleton<ILmStudioPlatformService, LinuxLmStudioPlatformService>();
                }
                else
                {
                    builder.Services.AddSingleton<IOllamaPlatformService, GenericOllamaPlatformService>();
                    builder.Services.AddSingleton<ILmStudioPlatformService, GenericLmStudioPlatformService>();
                }
                builder.Services.AddSingleton<OllamaListenerInspector>();
                builder.Services.AddSingleton<IOllamaProcessService, OllamaProcessService>();
                builder.Services.AddSingleton<IAiFeatureReportService, AiFeatureReportService>();
                builder.Services.AddSingleton<ProjectBuildArgumentTemplate>();
                builder.Services.AddSingleton<IArtifactBuildExecutor, ArtifactBuildExecutor>();
                builder.Services.AddSingleton<IBuildDiagnosticSummaryService, BuildDiagnosticSummaryService>();
                builder.Services.AddSingleton<ICouncilArtifactService, CouncilArtifactService>();
                builder.Services.AddSingleton<IChatUploadWorkspaceService, ChatUploadWorkspaceService>();
                builder.Services.AddSingleton<PythonNetRuntimeCoordinator>();
                builder.Services.AddSingleton<PythonTaskOrchestrationService>();
                builder.Services.AddSingleton<IPythonNetRuntimeCoordinator>(provider => provider.GetRequiredService<PythonTaskOrchestrationService>());
                builder.Services.AddSingleton<IPythonJobOrchestrationService>(provider => provider.GetRequiredService<PythonTaskOrchestrationService>());
                builder.Services.AddSingleton<ILocalAiArtifactService, LocalAiArtifactService>();
                builder.Services.AddSingleton<LocalGPT.Services.OneWire.PublisherMediaDeliveryService>();
                builder.Services.AddScoped<ILocalAiRuntimeService, LocalAiRuntimeService>();
                builder.Services.AddSingleton<GraftImageLoraDeploymentStore>();
                builder.Services.AddSingleton<LearningExchange>();
                builder.Services.AddSingleton<SourceHttp>();
                builder.Services.AddSingleton<OnlineSources>();
                builder.Services.AddScoped<TrainingDownloads>();
                builder.Services.AddSingleton<McpPeerAvailability>();
                builder.Services.AddSingleton<McpSpecialistRuntime>();
                builder.Services.AddScoped<McpClientService>();
                builder.Services.AddScoped<McpAccessService>();
                builder.Services.AddScoped<LocalAdvisorPreset>();
                builder.Services.AddScoped<ICompanionService, CompanionService>();
                builder.Services.AddSingleton<TacoSpeechService>();
                builder.Services.AddScoped<ICompanionNotifier, CompanionNotifier>();
                builder.Services.AddScoped<MlxExchangeTrial>();
                builder.Services.AddScoped<TextExchangeTrial>(services => services.GetRequiredService<MlxExchangeTrial>());
                builder.Services.AddSingleton<GraftWhisperLoraTestDeploymentStore>();
                builder.Services.AddSingleton<GraftVideoLoraDeploymentStore>();
                builder.Services.AddScoped<IModelTrainingService, ModelTrainingService>();
                builder.Services.AddScoped<ILocalAiAcquisitionService, LocalAiAcquisitionService>();
                builder.Services.AddScoped<IHuggingFaceModelCatalogService, HuggingFaceModelCatalogService>();
                builder.Services.AddScoped<IWebSearchProvider, DuckDuckGoWebSearchProvider>();
                builder.Services.AddScoped<IWebSearchService, WebSearchService>();
                builder.Services.AddSingleton<IProjectLibraryInventoryService, ProjectLibraryInventoryService>();
                builder.Services.AddSingleton<IBuildDebugInventoryService, BuildDebugInventoryService>();
                builder.Services.AddSingleton<IHardwareInventoryService, HardwareInventoryService>();
                builder.Services.AddScoped<IConfiguredAiHostHardwareService, ConfiguredAiHostHardwareService>();
                builder.Services.AddSingleton<MinecraftDatapackService>();
                builder.Services.AddSingleton<MinecraftProjectService>();
                builder.Services.AddSingleton<IMinecraftModWorkspaceService, MinecraftModWorkspaceService>();
                builder.Services.AddScoped<INativeCommandRunner, NativeCommandRunner>();
                builder.Services.AddSingleton<IRegexEngineService, RegexEngineService>();
                builder.Services.AddSingleton<IRegexCompilationService, RegexCompilationService>();
                builder.Services.AddSingleton<IRegexPatternService, RegexPatternService>();
                builder.Services.AddSingleton<IRegexCuratorService, RegexCuratorService>();
                builder.Services.AddSingleton<IProjectEvidenceClassifierService, ProjectEvidenceClassifierService>();
                builder.Services.AddSingleton<IArchivePackageService, ArchivePackageService>();
                builder.Services.AddScoped<IProjectIngestionService, ProjectIngestionService>();
                builder.Services.AddScoped<IUploadFileProcessingCapabilityService, UploadFileProcessingCapabilityService>();
                builder.Services.AddScoped<IUploadProcessingRecommendationService, UploadProcessingRecommendationService>();
                builder.Services.AddScoped<IProjectBlobReconstructionService, ProjectBlobReconstructionService>();
                builder.Services.AddScoped<IOneWireCouncilHostEnrollmentService, OneWireCouncilHostEnrollmentService>();
                builder.Services.AddSingleton<IAsciiSemanticActionService, AsciiSemanticActionService>();
                builder.Services.AddSingleton<IKnowledgeRegexLinkService, KnowledgeRegexLinkService>();
                // The singleton vision/OCR service consumes this; prompt operations obtain their own DbContext.
                builder.Services.AddSingleton<IPromptConfigService, PromptConfigService>();
                builder.Services.AddScoped<IChatAsciiExperienceState, ChatAsciiExperienceState>();
                builder.Services.AddScoped<IVariableStoreService, VariableStoreService>();
                builder.Services.AddScoped<IFirstRunOnboardingService, FirstRunOnboardingService>();
                builder.Services.AddSingleton<IConsoleCommandService, ConsoleCommandService>();
                builder.Services.AddSingleton<IOperationalActivityFeedService, OperationalActivityFeedService>();
                builder.Services.AddSingleton<IConsoleOperatorService, ConsoleOperatorService>();
                builder.Services.AddScoped<ICanIRunHardwareRecommendationService, CanIRunHardwareRecommendationService>();
                builder.Services.AddScoped<IAiProviderBootstrapService, AiProviderBootstrapService>();
                builder.Services.AddScoped<IProviderRuntimeManagementService, ProviderRuntimeManagementService>();
                builder.Services.AddScoped<IInitialSetupAssistantService, InitialSetupAssistantService>();
                builder.Services.AddHttpClient("LocalGPTCanIRun")
                    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
                builder.Services.AddHttpClient("LocalGPTProviderCatalog", client =>
                    client.Timeout = TimeSpan.FromSeconds(10))
                    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = true });
                builder.Services.AddHttpClient("LocalGPTHuggingFace", client =>
                    client.Timeout = TimeSpan.FromSeconds(30))
                    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = true });
                builder.Services.AddHttpClient("LocalGPTWebSearch", client =>
                    client.Timeout = TimeSpan.FromSeconds(20))
                    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = true });
                builder.Services.AddHttpClient("LocalGPTLocalAiSources", client =>
                    client.Timeout = TimeSpan.FromHours(12))
                    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = true });
                builder.Services.AddHttpClient("LocalGPTToolchainAcquisition", client =>
                    client.Timeout = TimeSpan.FromHours(4))
                    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = true });
                builder.Services.AddHttpClient("LocalGPTProviderRuntime", client =>
                    client.Timeout = TimeSpan.FromSeconds(30))
                    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
                builder.Services.AddHttpClient("LocalGPTOllamaLoopback", client =>
                    client.Timeout = Timeout.InfiniteTimeSpan)
                    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false });
                builder.Services.AddHttpClient("LocalGPTOllamaPull", client =>
                    client.Timeout = Timeout.InfiniteTimeSpan)
                    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });

                var configuredDatabasePath = builder.Configuration[$"{LocalGptDatabaseOptions.SectionName}:Path"];
                var memoryDbPath = string.IsNullOrWhiteSpace(configuredDatabasePath)
                    ? LocalGptApplicationDataPaths.ResolveUserPath("localgpt-memory.db")
                    : Path.IsPathRooted(configuredDatabasePath)
                        ? configuredDatabasePath
                        : Path.GetFullPath(Path.Combine(builder.Environment.ContentRootPath, configuredDatabasePath));
                var databaseOptions = new LocalGptDatabaseOptions(
                    memoryDbPath,
                    Math.Clamp(
                        builder.Configuration.GetValue<int?>($"{LocalGptDatabaseOptions.SectionName}:ProbeCommandTimeoutSeconds") ?? 5,
                        1,
                        60));

                builder.Services.AddSingleton(databaseOptions);
                builder.Services.AddSingleton<IDatabaseFileHealthService, DatabaseFileHealthService>();
                builder.Services.AddDbContextFactory<LocalGptMemoryDbContext>(options =>
                    options.UseSqlite($"Data Source={databaseOptions.DatabasePath}"));

                builder.Services.AddSingleton<ISystemVariableDefinitionService, SystemVariableDefinitionService>();
                builder.Services.AddSingleton<IInitialDataFeedService, InitialDataFeedService>();
                builder.Services.AddSingleton<IInitialDataCatalog, InitialDataCatalog>();
                builder.Services.AddSingleton<IDatabaseInitializationService, DatabaseInitializationService>();
                builder.Services.AddHostedService<DatabaseInitializationHostedService>();
                builder.Services.AddSingleton<LocalGPT.Services.Council.ActivityCalendar>();
                builder.Services.AddScoped<LocalGPT.Services.Council.ScheduledReports>();
                builder.Services.AddScoped<IScheduledActivityRunner, LocalGPT.Services.Council.ScheduledActivityRunner>();
                builder.Services.AddSingleton<LocalGPT.Services.Council.ScheduledAnswerReview>();
                builder.Services.AddSingleton<LocalGPT.Services.Council.ScheduledDeliveryCheck>();
                builder.Services.AddSingleton<LocalGPT.Services.Council.CouncilActivityScheduler>();
                builder.Services.AddSingleton<ICouncilActivityScheduler>(provider => provider.GetRequiredService<LocalGPT.Services.Council.CouncilActivityScheduler>());
                builder.Services.AddHostedService(provider => provider.GetRequiredService<LocalGPT.Services.Council.CouncilActivityScheduler>());
                builder.Services.AddSingleton<TrainingAttemptMonitor>();
                builder.Services.AddSingleton<IDxAiFunctionJsonService, DxAiFunctionJsonService>();
                builder.Services.AddScoped<IDxAiFunctionCallRecoveryService, DxAiFunctionCallRecoveryService>();
                builder.Services.AddSingleton<ILocalPathExplorerService, LocalPathExplorerService>();
                builder.Services.AddScoped<UserStorageService>();
                builder.Services.AddScoped<Microsoft.AspNetCore.Components.Server.Circuits.CircuitHandler>(provider => provider.GetRequiredService<UserStorageService>());
                builder.Services.AddSingleton<IRegexFunctionParameterService, RegexFunctionParameterService>();
                builder.Services.AddSingleton<IChatProtocolTextService, ChatProtocolTextService>();
                builder.Services.AddSingleton<IChatProtocolProfile, HarmonyChatProtocolProfile>();
                builder.Services.AddSingleton<IChatProtocolProfile, DeepSeekChatProtocolProfile>();
                builder.Services.AddSingleton<IChatProtocolProfile, GemmaChatProtocolProfile>();
                builder.Services.AddSingleton<IChatProtocolProfile, AppleChatProtocolProfile>();
                builder.Services.AddSingleton<IChatProtocolProfile, ThinkTagsChatProtocolProfile>();
                builder.Services.AddSingleton<IChatProtocolProfile, PlainTextChatProtocolProfile>();
                builder.Services.AddSingleton<IChatProtocolProfileCatalog, ChatProtocolProfileCatalog>();
                builder.Services.AddSingleton<IChatResponseFormatterFactory, ChatResponseFormatterFactory>();
                builder.Services.AddSingleton<IStructuredTextTranslationService, StructuredTextTranslationService>();
                builder.Services.AddSingleton<IChatContentRenderer, ChatContentRenderer>();
                builder.Services.AddSingleton<IChatProtocolResolver, ChatProtocolResolver>();

                builder.Services.AddSingleton<IOrganicCouncilBlueprintSeedDataService, OrganicCouncilBlueprintSeedDataService>();
                builder.Services.AddSingleton<IAiHelpEscalatorService, AiHelpEscalatorService>();
                builder.Services.AddScoped<IAiHelpCuratorService, AiHelpCuratorService>();
                builder.Services.AddSingleton<ICouncilXRoundService, CouncilXRoundService>();
                builder.Services.AddSingleton<ICouncilLiveSessionService, CouncilLiveSessionService>();
                builder.Services.AddSingleton<LocalGPT.Hyperlight.HyperlightHost>();
                builder.Services.AddSingleton(provider => new LocalGPT.Hyperlight.HyperlightRuntimeBundle(
                    AppContext.BaseDirectory, LocalGptApplicationDataPaths.ResolveUserPath("hyperlight-packages"),
                    provider.GetRequiredService<IPlatformRuntimeService>().GetNativeExecutableName("hluk")));
                builder.Services.AddHttpClient("LocalGPTHyperlight").RemoveAllLoggers();
                // Session-owned Hyperlight execution. No host execution fallback or browser-owned task.
                builder.Services.AddSingleton<ISessionSandboxExecutionProvider, HyperlightUnikraftSessionSandboxProvider>();
                builder.Services.AddSingleton<SessionSandboxExecutionService>();
                builder.Services.AddSingleton<ISessionSandboxExecutionService>(provider => provider.GetRequiredService<SessionSandboxExecutionService>());
                builder.Services.AddHostedService(provider => provider.GetRequiredService<SessionSandboxExecutionService>());
                ConfigureGameEngine(builder.Services, logger);
                builder.Services.AddSingleton<CouncilGameDxParameterReader>();
                builder.Services.AddScoped<IChatMemoryService, EfChatMemoryService>();
                builder.Services.AddScoped<IApplicationLogReaderService, ApplicationLogReaderService>();
                builder.Services.AddScoped<ICouncilKnowledgeService, CouncilKnowledgeService>();
                builder.Services.AddSingleton<CouncilLearningCandidateService>();
                builder.Services.AddScoped<ILearningProjectWorkspaceSyncService, LearningProjectWorkspaceSyncService>();
                builder.Services.AddScoped<IProjectRepositoryLearningService, ProjectRepositoryLearningService>();
                builder.Services.AddScoped<ILearningRoundService, LearningRoundService>();
                builder.Services.AddScoped<ILocalGptProjectService, LocalGptProjectService>();
                builder.Services.AddScoped<IGameProjectService, GameProjectService>();
                builder.Services.AddSingleton<GameSceneEngine>();
                builder.Services.AddScoped<IGameStudioService, GameStudioService>();
                builder.Services.AddScoped<IGameGodotWorkspaceService, GameGodotWorkspaceService>();
                builder.Services.AddScoped<IProjectArchitectureService, ProjectArchitectureService>();
                builder.Services.AddScoped<IToolchainKnowledgeService, ToolchainKnowledgeService>();
                builder.Services.AddScoped<IToolchainDiscoveryService, ToolchainDiscoveryService>();
                builder.Services.AddSingleton<IToolchainEnvironmentService, ToolchainEnvironmentService>();
                builder.Services.AddHostedService<ToolchainEnvironmentInitializationHostedService>();
                builder.Services.AddScoped<IToolchainExecutionProfileService, ToolchainExecutionProfileService>();
                builder.Services.AddScoped<IToolchainAcquisitionService, ToolchainAcquisitionService>();
                builder.Services.AddScoped<IProjectMaintenanceService, ProjectMaintenanceService>();
                builder.Services.AddScoped<IProjectSourceNavigationService, ProjectSourceNavigationService>();
                builder.Services.AddScoped<IFeaturePersistenceService, FeaturePersistenceService>();
                builder.Services.AddSingleton<IEmbeddedHardwareCatalogService, EmbeddedHardwareCatalogService>();
                builder.Services.AddSingleton<IEmbeddedWiringService, EmbeddedWiringService>();
                builder.Services.AddScoped<FirmwareProjectionService>();
                builder.Services.AddSingleton<IEmbeddedTelemetryBridgeService, EmbeddedTelemetryBridgeService>();
                builder.Services.AddSingleton<IEmbeddedTelemetryIngressService, EmbeddedTelemetryIngressService>();
                builder.Services.AddScoped<IEmbeddedFirmwarePlanningService, EmbeddedFirmwarePlanningService>();
                builder.Services.AddScoped<IModelPresetService, ModelPresetService>();
                builder.Services.AddScoped<IHardwarePerformancePresetService, HardwarePerformancePresetService>();
                builder.Services.AddScoped<ISqliteEditorPreferenceService, SqliteEditorPreferenceService>();
                builder.Services.AddScoped<ISafeTextDocumentService, SafeTextDocumentService>();
                builder.Services.AddScoped<IKnowledgeRatingService, KnowledgeRatingService>();
                builder.Services.AddScoped<ISqliteTableEditorService, SqliteTableEditorService>();
                builder.Services.AddScoped<IDataManagementCatalogService, DataManagementCatalogService>();
                builder.Services.AddScoped<LearnBasePassageService>();
                builder.Services.AddScoped<ILearnBaseKnowledgeImporterService, LearnBaseKnowledgeImporterService>();
                builder.Services.AddSingleton<IDocumentationTranslationAdapter, DocumentationTranslationAdapter>();
                builder.Services.AddSingleton<IDocumentationCatalogService, DocumentationCatalogService>();
                builder.Services.AddScoped<IDocumentationViewerService, DocumentationViewerService>();
                builder.Services.AddScoped<IRemoteKnowledgeImportService, RemoteKnowledgeImportService>();
                builder.Services.AddScoped<IKnowledgeFreshnessReviewService, KnowledgeFreshnessReviewService>();
                builder.Services.AddScoped<IRemoteControlTemplateService, RemoteControlTemplateService>();
                builder.Services.AddScoped<IRemoteControlTransportService, RemoteControlTransportService>();
                builder.Services.AddScoped<IRemoteControlExecutionStoreService, RemoteControlExecutionStoreService>();
                builder.Services.AddScoped<IRemoteControlPipelineService, RemoteControlPipelineService>();
                builder.Services.AddSingleton<SshFilePolicy>();
                builder.Services.AddScoped<IManagedSshService, ManagedSshService>();
                builder.Services.AddScoped<ISshTransport, SshNetTransport>();
                builder.Services.AddScoped<IRemoteControlConnectorService, RemoteControlConnectorService>();
                builder.Services.AddHttpClient("LocalGPTRemoteControl")
                    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
                builder.Services.AddHostedService<RemoteControlPollingHostedService>();
                builder.Services.AddSingleton<RemoteImportDxParameterReader>();
                builder.Services.AddScoped<IEngineeringBenchmarkService, EngineeringBenchmarkService>();
                builder.Services.AddScoped<IAiContextBootstrapService, AiContextBootstrapService>();
                builder.Services.AddSingleton<ICodeDomSourceService, CodeDomSourceService>();
                builder.Services.AddScoped<ICouncilDevelopmentWorkspaceService, CouncilDevelopmentWorkspaceService>();
                builder.Services.AddScoped<ICodeGenerationWorkflowService, CodeGenerationWorkflowService>();
                builder.Services.AddScoped<IGuidUtilityService, GuidUtilityService>();
                builder.Services.AddScoped<ICouncilCodeGenerationPlanService, CouncilCodeGenerationPlanService>();
                builder.Services.AddSingleton<ICouncilSpoolerService, LocalGPT.Services.Council.CouncilSpoolerService>();
                builder.Services.AddScoped<IRuntimeCapabilityDirectoryService, LocalGPT.Services.Council.RuntimeCapabilityDirectoryService>();
                builder.Services.AddHostedService<LocalGPT.Services.Council.RuntimeCapabilityDirectoryHostedService>();
                builder.Services.AddScoped<ICouncilPreflightService, LocalGPT.Services.Council.CouncilPreflightService>();
                builder.Services.AddScoped<IDebugArtifactInspectionService, DebugArtifactInspectionService>();
                builder.Services.AddSingleton<IUserDxAiFunctionService, UserDxAiFunctionService>();
                builder.Services.AddSingleton<LocalGPT.Runtime.Plugins.RuntimePluginDefinitionSupport>();
                builder.Services.AddSingleton<LocalGPT.Runtime.Plugins.RuntimePluginExecutionHost>();
                builder.Services.AddSingleton<LocalGPT.Runtime.Plugins.RuntimePluginPackageSigner>();
                builder.Services.AddSingleton<LocalGPT.Runtime.Plugins.HyperlightWebAssemblyPluginHost>();
                builder.Services.AddSingleton<IRuntimePluginService, RuntimePluginService>();
                builder.Services.AddHostedService<RuntimePluginInitializationHostedService>();
                builder.Services.AddSingleton<DxAiFunctionHandlerMapService>();
                // Handler resolution stays lazy so resolving IChatClientFactory does not construct the complete
                // DXFunction graph. The resolver is scoped to the same request/circuit as the registry and never
                // creates a child scope; IDxAiFunctionRegistry itself remains a normal scoped DI registration.
                builder.Services.AddScoped<DxAiFunctionHandlerResolver>();
                builder.Services.AddScoped<IDxAiFunctionRegistry, DxAiFunctionRegistry>();
                builder.Services.AddScoped<HardwarePerformancePresetDxAiSupport>();
                builder.Services.AddSingleton<DxAiFunctionCatalogSynchronizationGate>();
                builder.Services.AddScoped<IDxAiFunctionCatalogService, DxAiFunctionCatalogService>();
                builder.Services.AddScoped<IDxAiFunctionInvocationAuditService, DxAiFunctionInvocationAuditService>();
                builder.Services.AddScoped<DxAiFunctionWorkbenchService>();
                builder.Services.AddScoped<IDxAiFunctionWorkbenchService>(services => services.GetRequiredService<DxAiFunctionWorkbenchService>());
                builder.Services.AddScoped<ICouncilDxFunctionOrchestrator, CouncilDxFunctionOrchestrator>();
                builder.Services.AddScoped<IPublicServiceMethodInvoker, PublicServiceMethodInvoker>();
                builder.Services.AddScoped<IPublicServiceMethodDirectoryService, PublicServiceMethodDirectoryService>();
                builder.Services.AddHostedService<DxAiFunctionCatalogHostedService>();
                builder.Services.AddSingleton<BrowserSubcouncilRuns>();
                builder.Services.AddScoped<IChatSessionContext, ChatSessionContext>();
                builder.Services.AddScoped<IDxAiFunctionServiceClient, DxAiFunctionServiceClient>();

                var dxAiHandlerTypes = typeof(Program).Assembly.DefinedTypes
                    .Where(type => type is { IsAbstract: false, IsInterface: false } &&
                        typeof(IDxAiFunctionHandler).IsAssignableFrom(type.AsType()))
                    .Select(type => type.AsType())
                    .OrderBy(type => type.FullName, StringComparer.Ordinal)
                    .ToList();
                foreach (var handlerType in dxAiHandlerTypes)
                    builder.Services.AddScoped(typeof(IDxAiFunctionHandler), handlerType);
                logger.LogInformation("Registered {DxAiFunctionHandlerCount} DI-backed DXAIFunction handler(s).", dxAiHandlerTypes.Count);
                builder.Services.AddScoped<IProjectOrganicContextService, ProjectOrganicContextService>();
                builder.Services.AddScoped<CouncilRoleAssignmentIndexService>();
                builder.Services.AddScoped<ICouncilTeamConfigurationService, CouncilTeamConfigurationService>();
                builder.Services.AddSingleton<ICouncilTeamStaffingEstimator, LocalGPT.Services.Council.CouncilTeamStaffingEstimator>();
                // Configuration steward: read-only checks, compare-and-set applier and the approval-gated steward.
                builder.Services.AddScoped<IConfigurationHealthCheck, LocalGPT.Services.ConfigurationSteward.CouncilLoadDefaultHealthCheck>();
                builder.Services.AddScoped<IConfigurationHealthCheck, LocalGPT.Services.ConfigurationSteward.RuntimeValueIntegrityHealthCheck>();
                builder.Services.AddScoped<IConfigurationHealthCheck, LocalGPT.Services.ConfigurationSteward.CouncilTeamStaffingHealthCheck>();
                builder.Services.AddScoped<IConfigurationHealthCheck, LocalGPT.Services.ConfigurationSteward.NativeToolModeHealthCheck>();
                builder.Services.AddScoped<IConfigurationHealthCheck, LocalGPT.Services.ConfigurationSteward.ProjectReleasePreferenceCheck>();
                builder.Services.AddScoped<IConfigurationRepairApplier, LocalGPT.Services.ConfigurationSteward.ConfigurationRepairApplier>();
                builder.Services.AddScoped<IConfigurationStewardService, LocalGPT.Services.ConfigurationSteward.ConfigurationStewardService>();
                builder.Services.AddScoped<ICouncilRoleAssignmentService, CouncilRoleAssignmentService>();
                builder.Services.AddScoped<CouncilGameWorkflowBootstrapService>();
                builder.Services.AddScoped<ICouncilAutomaticFunctionPolicyService, CouncilAutomaticFunctionPolicyService>();
                builder.Services.AddScoped<ICouncilRuntimeClassService, CouncilRuntimeClassService>();
                builder.Services.AddScoped<IOrganicCouncilBlueprintService, OrganicCouncilBlueprintService>();
                builder.Services.Configure<OneWireOptions>(builder.Configuration.GetSection(OneWireOptions.SectionName));
                builder.Services.AddSingleton<IOneWireEnvelopeCodec, OneWireEnvelopeCodec>();
                builder.Services.AddSingleton<IOneWireTrafficPayloadFormatter, OneWireTrafficPayloadFormatter>();
                builder.Services.AddSingleton<IOneWireTrafficJournal, OneWireTrafficJournal>();
                builder.Services.AddSingleton<IOneWireTransportSecurityPolicy, OneWireTransportSecurityPolicy>();
                builder.Services.AddSingleton<IOneWireDispatchContextFactory, OneWireDispatchContextFactory>();
                builder.Services.AddSingleton<IOneWireListenAddressResolver, OneWireListenAddressResolver>();
                builder.Services.AddSingleton<IOneWireTargetApprovalPolicy, OneWireTargetApprovalPolicy>();
                builder.Services.AddSingleton<IOrganicDxFunctionSupport, OrganicDxFunctionSupport>();
                builder.Services.AddSingleton<IPublisherInteractionDxSupport, PublisherInteractionDxSupport>();
                builder.Services.AddSingleton<OneWireRuntimeSecurityService>();
                builder.Services.AddSingleton<OneWireComputerCheckService>();
                builder.Services.AddSingleton<ComputerReviewService>();
                builder.Services.AddScoped<ComputerBuildService>();
                builder.Services.AddScoped<MaintenanceParticipantService>();
                builder.Services.AddScoped<MaintenanceMeetingService>();
                builder.Services.AddSingleton<MaintenancePlanner>();
                builder.Services.AddSingleton<IOneWireRuntimeSecurityService>(provider => provider.GetRequiredService<OneWireRuntimeSecurityService>());
                builder.Services.AddSingleton<LocalGPT.Services.CompanionSessions>();
                builder.Services.AddHostedService(provider => provider.GetRequiredService<LocalGPT.Services.CompanionSessions>());
                builder.Services.AddScoped<LocalGPT.Services.MobileCompanionService>();
                builder.Services.AddSingleton<ILocalVisionOcrService, LocalVisionOcrService>();
                builder.Services.AddSingleton<LocalTextTranslationService>();
                builder.Services.AddHttpClient(LocalTextTranslationService.HttpClientName, client =>
                    client.Timeout = Timeout.InfiniteTimeSpan)
                    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false });
                builder.Services.AddSingleton<IWorkspaceVisionOcrService, WorkspaceVisionOcrService>();
                builder.Services.AddSingleton<IOneWirePeerRegistry, OneWirePeerRegistry>();
                builder.Services.AddSingleton<PublisherStoryDeliveryStore>();
                builder.Services.AddSingleton(provider => new AcornWorkbookPolicy(provider.GetRequiredService<ILogger<AcornWorkbookPolicy>>()));
                builder.Services.AddSingleton<ZergWorkbookDelivery>();
                builder.Services.AddSingleton<WorkbookGoalReconciliationService>();
                builder.Services.AddHostedService(provider => provider.GetRequiredService<WorkbookGoalReconciliationService>());
                builder.Services.AddSingleton<PublisherDocumentDeliveryStore>();
                builder.Services.AddSingleton<IOneWireConnectionRegistry, OneWireConnectionRegistry>();
                builder.Services.AddSingleton<IOneWireReplayPolicyDataService, OneWireReplayPolicyDataService>();
                builder.Services.AddSingleton<ILocalGptRuntimePolicySeedDataService, LocalGptRuntimePolicySeedDataService>();
                builder.Services.AddSingleton<ILocalGptRuntimePolicyStoreService, LocalGptRuntimePolicyStoreService>();
                builder.Services.AddSingleton<ILocalGptRuntimePolicyDataService, LocalGptRuntimePolicyDataService>();
                builder.Services.AddSingleton<ILocalGptVocabularyService, LocalGptVocabularyService>();
                builder.Services.AddSingleton<IOneWireReplayGuard, OneWireReplayGuard>();
                builder.Services.AddSingleton<IOneWireWorkSpooler, OneWireWorkSpooler>();
                builder.Services.AddSingleton<IOneWirePendingCouncilStore, OneWirePendingCouncilStore>();
                builder.Services.AddSingleton<IOneWireCapabilityCatalog, OneWireCapabilityCatalog>();
                builder.Services.AddSingleton<IOneWireCapabilityProvider>(provider =>
                    provider.GetRequiredService<IOneWireCapabilityCatalog>());
                builder.Services.AddSingleton<IOneWireOperationExecutor, OneWireOperationExecutor>();
                builder.Services.AddSingleton<IOneWireMessageDispatcher, OneWireMessageDispatcher>();
                builder.Services.AddHostedService<OneWireTcpHostedService>();
                builder.Services.AddHostedService<OneWireDiscoveryHostedService>();
                builder.Services.AddHostedService<OneWireCouncilApprovalProcessorHostedService>();
                builder.Services.AddHostedService<OneWireWorkProcessorHostedService>();
                builder.Services.AddHostedService<LocalGPT.Services.OneWire.PublisherFileTransferHostedService>();
                builder.Services.AddSingleton<IOrganicAddonManifestService, OrganicAddonManifestService>();
                builder.Services.AddScoped<IOrganicSkillRegistryService, OrganicSkillRegistryService>();
                builder.Services.AddScoped<IModelCapabilitySelfAssessmentService, LocalGPT.Services.Council.Skills.ModelCapabilitySelfAssessmentService>();
                builder.Services.AddSingleton<ICouncilHardwareRoadConfigurationService, LocalGPT.Services.Council.Scheduling.CouncilHardwareRoadConfigurationService>();
                builder.Services.AddSingleton<ICouncilHardwareRoadPlanner, LocalGPT.Services.Council.Scheduling.CouncilHardwareRoadPlanner>();
                builder.Services.AddSingleton<ICouncilRunConfigurationService, CouncilRunConfigurationService>();
                builder.Services.AddScoped<IProviderModelRuntimeService, ProviderModelRuntimeService>();
                builder.Services.AddSingleton<IProviderModelReviewerPolicyService, ProviderModelReviewerPolicyService>();
                builder.Services.AddScoped<IProviderModelBenchmarkService, ProviderModelBenchmarkService>();
                builder.Services.AddScoped<NutsBenchmarkAssessment>();
                builder.Services.AddScoped<Services.Benchmarking.BenchmarkReviewService>();
                builder.Services.AddScoped<Services.Benchmarking.ConversationPractice>();
                builder.Services.AddScoped<Services.Benchmarking.EfCoreFilterExercise>();
                builder.Services.AddScoped<Services.Benchmarking.MediaTrainingPlanner>();
                builder.Services.AddScoped<Services.Benchmarking.MediaRunService>();
                builder.Services.AddScoped<Services.Benchmarking.GalleryPublicationService>();
                builder.Services.AddScoped<Services.Benchmarking.GalleryProgress>();
                builder.Services.AddScoped<Services.Benchmarking.GalleryCouncil>();
                builder.Services.AddHttpClient("LocalGPTCouncilResults", client =>
                {
                    client.Timeout = TimeSpan.FromSeconds(15);
                    client.MaxResponseContentBufferSize = LocalGPT.PublicSite.CouncilSnapshot.Limit;
                }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
                builder.Services.AddScoped<Services.Benchmarking.ModelReadinessService>();
                builder.Services.AddSingleton<Services.Benchmarking.ExpertReplyPolicy>();
                builder.Services.AddScoped<Services.Benchmarking.ExpertCouncilService>();
                builder.Services.AddSingleton<LocalGPT.Learning.Exchange.CouncilExchange>();
                builder.Services.AddScoped<TacoToolService>();
                builder.Services.AddScoped<TacoReviewService>();
                builder.Services.AddScoped<NativeNutsAssessmentService>();
                builder.Services.AddScoped<ModelAdapterRevisionService>();
                builder.Services.AddSingleton<NutsNeuralRanker>();
                builder.Services.AddSingleton<NutsTransferEvaluation>();
                builder.Services.AddSingleton<NutsNeuralPolicyService>();
                builder.Services.AddScoped<ICouncilBenchmarkCalibrationService, CouncilBenchmarkCalibrationService>();
                builder.Services.AddScoped<IGoalRecoveryHelperService, LocalGPT.Services.GoalExecution.GoalRecoveryHelperService>();
                builder.Services.AddScoped<IMultiModelCouncilService, MultiModelCouncilService>();
                builder.Services.AddScoped<GuestRevisionService>();
                builder.Services.AddScoped<ChatDeliveryService>();
                builder.Services.AddScoped<IGoalExecutionService, GoalExecutionService>();
                builder.Services.AddSingleton<IGoalExecutionLedgerService, GoalExecutionLedgerService>();
                builder.Services.AddScoped<IChatClientFactory, ChatClientFactory>();
                builder.Services.AddScoped<IChatClient>(sp =>
                    sp.GetRequiredService<IChatClientFactory>().Build());
                builder.Services.AddScoped<IChatResponseProvider>(sp =>
                    sp.GetRequiredService<IChatClient>().AsIChatResponseProvider());

                builder.Services.AddDevExpressAI();
                builder.Services.AddScoped<INotificationService, NotificationService>();
                builder.Services.Configure<CircuitOptions>(options =>
                    options.DisconnectedCircuitRetentionPeriod = TimeSpan.FromMinutes(10));
                builder.Services.AddOptions();
                builder.Services.Configure<Microsoft.AspNetCore.Http.Features.FormOptions>(options =>
                {
                    // LocalGPT is an offline loopback application. Keep framework limits out of the way and
                    // let available disk/memory plus the selected local model determine the practical ceiling.
                    options.MultipartBodyLengthLimit = long.MaxValue;
                    options.ValueLengthLimit = int.MaxValue;
                    options.KeyLengthLimit = int.MaxValue;
                    options.MultipartHeadersLengthLimit = int.MaxValue;
                    options.MultipartHeadersCountLimit = int.MaxValue;
                    options.MemoryBufferThreshold = int.MaxValue;
                    options.BufferBody = true;
                    options.BufferBodyLengthLimit = long.MaxValue;
                });
                builder.Services.AddHttpContextAccessor();

            }
            catch (Exception ex)
            {
                logger.LogError(ex, "LocalGPT service registration failed during startup.");
                throw;
            }
        }

        /// <summary>
        /// Performs configure signal r for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
        /// </summary>
        /// <param name="services">Service collection dependency used by the program workflow to provide the corresponding application capability.</param>
        /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
        private static void ConfigureSignalR(IServiceCollection services, ILogger logger)
        {
            services.AddSignalR(options =>
                {
                    // Unlimited on the trusted local loopback transport. This permits large offline media and
                    // document attachments without an arbitrary cloud-style message ceiling.
                    options.MaximumReceiveMessageSize = null;
                    options.EnableDetailedErrors = true;
                    // A large local Council can temporarily keep the browser main thread busy while
                    // rendering provider output. Give transient stalls more room before SignalR
                    // declares the client dead; a genuinely lost browser can still rejoin through
                    // the server-owned Council live-session snapshot.
                    options.ClientTimeoutInterval = TimeSpan.FromMinutes(2);
                    options.KeepAliveInterval = TimeSpan.FromSeconds(15);
                    options.HandshakeTimeout = TimeSpan.FromSeconds(30);
                })
                .AddMessagePackProtocol(options =>
                {
                    options.SerializerOptions = MessagePack.MessagePackSerializerOptions.Standard
                        .WithResolver(MessagePack.Resolvers.ContractlessStandardResolver.Instance)
                        .WithSecurity(MessagePack.MessagePackSecurity.UntrustedData);
                })
                .AddJsonProtocol(options =>
                {
                    ConfigureSharedJsonSerializerOptions(options.PayloadSerializerOptions, logger);
                    options.PayloadSerializerOptions.ReferenceHandler = ReferenceHandler.Preserve;
                });
        }

    }

    /// <summary>
    /// Resolves LocalGPT application-data roots without leaking operating-system policy into application services.
    /// Per-user writable storage is always the default; portable and system-wide roots are discovery-only candidates.
    /// </summary>
    internal static class LocalGptApplicationDataPaths
    {
        /// <summary>
        /// Defines the product name constant used by <see cref="LocalGptApplicationDataPaths"/> so callers and internal logic share the same stable value.
        /// </summary>
        public const string ProductName = "LocalGPT";

        /// <summary>Locate the native Mac launcher's log only for the installed app bundle.</summary>
        internal static string? MacLauncherLog => RuntimeInformation.IsOSPlatform(OSPlatform.OSX) &&
            Environment.ProcessPath?.EndsWith(".app/Contents/Resources/app/LocalGPT", StringComparison.Ordinal) == true
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    "Library", "Logs", ProductName, "launcher.log") : null;
    
        /// <summary>Resolves the host's per-user local application-data base with durable fallbacks.</summary>
        /// <returns>The string produced by the operation.</returns>
        public static string ResolveUserDataBase()
        {
            var userProfile = Environment.GetFolderPath(
                Environment.SpecialFolder.UserProfile,
                Environment.SpecialFolderOption.DoNotVerify);
    
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                var windowsLocal = Environment.GetFolderPath(
                    Environment.SpecialFolder.LocalApplicationData,
                    Environment.SpecialFolderOption.DoNotVerify);
                if (!string.IsNullOrWhiteSpace(windowsLocal))
                    return Path.GetFullPath(windowsLocal);
                if (!string.IsNullOrWhiteSpace(userProfile))
                    return Path.GetFullPath(Path.Combine(userProfile, "AppData", "Local"));
            }
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            {
                var macLocal = Environment.GetFolderPath(
                    Environment.SpecialFolder.LocalApplicationData,
                    Environment.SpecialFolderOption.DoNotVerify);
                if (!string.IsNullOrWhiteSpace(macLocal))
                    return Path.GetFullPath(macLocal);
                if (!string.IsNullOrWhiteSpace(userProfile))
                    return Path.GetFullPath(Path.Combine(userProfile, "Library", "Application Support"));
            }
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
            {
                return LocalGPTUserFolders.ResolveLocalApplicationData();
            }
    
            var configured = Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData,
                Environment.SpecialFolderOption.DoNotVerify);
            if (!string.IsNullOrWhiteSpace(configured))
                return Path.GetFullPath(configured);
    
            var applicationData = Environment.GetFolderPath(
                Environment.SpecialFolder.ApplicationData,
                Environment.SpecialFolderOption.DoNotVerify);
            if (!string.IsNullOrWhiteSpace(applicationData))
                return Path.GetFullPath(applicationData);
            if (!string.IsNullOrWhiteSpace(userProfile))
                return Path.GetFullPath(Path.Combine(userProfile, ".local", "share"));
    
            throw new InvalidOperationException("LocalGPT could not resolve a durable per-user application-data directory.");
        }
    
        /// <summary>
        /// Resolves user root for <see cref="LocalGptApplicationDataPaths"/>, keeping the operation consistent with the state and invariants of the surrounding local GPT application data paths workflow.
        /// </summary>
        /// <returns>The string produced by the operation.</returns>
        public static string ResolveUserRoot() => Path.Combine(ResolveUserDataBase(), ProductName);
    
        /// <summary>Gets a child path under the canonical per-user LocalGPT root.</summary>
        /// <param name="segments">Segments value supplied to the local GPT application data paths operation and used when producing its result.</param>
        /// <returns>The string produced by the operation.</returns>
        public static string ResolveUserPath(params string[] segments)
        {
            var parts = new string[segments.Length + 1];
            parts[0] = ResolveUserRoot();
            Array.Copy(segments, 0, parts, 1, segments.Length);
            return Path.Combine(parts);
        }

        /// <summary>Returns an existing durable working directory for child processes without depending on the launcher's current directory.</summary>
        /// <returns>The canonical per-user LocalGPT runtime directory, or a per-user temporary fallback when the durable path cannot be created.</returns>
        public static string ResolveProcessWorkingDirectory()
        {
            try
            {
                var runtimeDirectory = ResolveUserPath("runtime");
                Directory.CreateDirectory(runtimeDirectory);
                return runtimeDirectory;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                var fallback = Path.Combine(Path.GetTempPath(), ProductName, "runtime");
                Directory.CreateDirectory(fallback);
                return fallback;
            }
        }

        /// <summary>Returns the current directory when it is still valid, otherwise a durable per-user runtime directory.</summary>
        /// <returns>A directory that exists and can safely be used for runtime path discovery.</returns>
        public static string ResolveSafeCurrentDirectory()
        {
            try
            {
                var current = Directory.GetCurrentDirectory();
                if (!string.IsNullOrWhiteSpace(current) && Directory.Exists(current))
                    return current;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Fall through to the durable runtime directory.
            }
            return ResolveProcessWorkingDirectory();
        }

        /// <summary>Repairs an invalid inherited current directory without changing normal source/development launches.</summary>
        /// <returns><see langword="true"/> when the process current directory had to be repaired; otherwise <see langword="false"/>.</returns>
        public static bool RepairInvalidCurrentDirectory()
        {
            try
            {
                _ = Directory.GetCurrentDirectory();
                return false;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Directory.SetCurrentDirectory(ResolveProcessWorkingDirectory());
                return true;
            }
        }
    
        /// <summary>Returns read/discovery-only system-wide LocalGPT roots for the current host.</summary>
        /// <returns>The collection produced by the operation.</returns>
        public static IReadOnlyList<string> EnumerateSystemWideRoots()
        {
            var candidates = new List<string>();
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                AddFolderCandidate(candidates, Environment.SpecialFolder.CommonApplicationData);
                AddFolderCandidate(candidates, Environment.SpecialFolder.ProgramFiles);
                AddFolderCandidate(candidates, Environment.SpecialFolder.ProgramFilesX86);
            }
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            {
                candidates.Add("/Library/Application Support/LocalGPT");
                candidates.Add("/Applications/LocalGPT.app/Contents/Resources");
            }
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
            {
                candidates.Add("/var/lib/LocalGPT");
                candidates.Add("/usr/local/share/LocalGPT");
                candidates.Add("/usr/share/LocalGPT");
                candidates.Add("/opt/LocalGPT");
            }
    
            return candidates
                .Select(Path.GetFullPath)
                .Distinct(RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal)
                .ToArray();
        }
    
        /// <summary>Gets the application directory as a portable/read-only discovery root, not a mutable-data default.</summary>
        /// <returns>The string produced by the operation.</returns>
        public static string ResolvePortableRoot() => Path.GetFullPath(AppContext.BaseDirectory);
    
        /// <summary>
        /// Adds folder candidate for <see cref="LocalGptApplicationDataPaths"/>, keeping the operation consistent with the state and invariants of the surrounding local GPT application data paths workflow.
        /// </summary>
        /// <param name="candidates">String dependency used by the local GPT application data paths workflow to provide the corresponding application capability.</param>
        /// <param name="folder">Folder value supplied to the local GPT application data paths operation and used when producing its result.</param>
        private static void AddFolderCandidate(ICollection<string> candidates, Environment.SpecialFolder folder)
        {
            var value = Environment.GetFolderPath(folder, Environment.SpecialFolderOption.DoNotVerify);
            if (!string.IsNullOrWhiteSpace(value))
                candidates.Add(Path.Combine(value, ProductName));
        }
    }

}
