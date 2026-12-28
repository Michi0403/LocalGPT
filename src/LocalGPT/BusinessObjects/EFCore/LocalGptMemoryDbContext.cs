using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.GameEngine;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace LocalGPT.BusinessObjects.EFCore
{
    /// <summary>
    /// Represents a LocalGPT memory database context application type, grouping the state and behavior that belong to that domain concept.
    /// </summary>
    /// <param name="options">Options containing the caller-supplied values that control this operation.</param>
    public class LocalGptMemoryDbContext(DbContextOptions<LocalGptMemoryDbContext> options) : DbContext(options)
    {
        /// <summary>
        /// Gets the conversations value that forms part of the LocalGPT memory database context state consumed or produced by the surrounding workflow.
        /// </summary>
        /// <value>The conversations value exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<ChatMemoryConversation> Conversations => Set<ChatMemoryConversation>();
        /// <summary>
        /// Gets the messages value that forms part of the LocalGPT memory database context state consumed or produced by the surrounding workflow.
        /// </summary>
        /// <value>The messages value exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<ChatMemoryMessage> Messages => Set<ChatMemoryMessage>();
        /// <summary>
        /// Gets the application logs value that forms part of the LocalGPT memory database context state consumed or produced by the surrounding workflow.
        /// </summary>
        /// <value>The application logs value exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<ApplicationLogEntry> ApplicationLogs => Set<ApplicationLogEntry>();
        /// <summary>
        /// Gets the council knowledge entries value that forms part of the LocalGPT memory database context state consumed or produced by the surrounding workflow.
        /// </summary>
        /// <value>The council knowledge entries value exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<CouncilKnowledgeEntry> CouncilKnowledgeEntries => Set<CouncilKnowledgeEntry>();

        // Shared by public search, global briefings and learning rounds. Project access uses explicit consent.
        internal IQueryable<CouncilKnowledgeEntry> KnowledgeWithPublicPassages(DateTime now, string? approvedStatus = null) =>
            CouncilKnowledgeEntries.Where(x => x.Scope != CouncilKnowledgeEntry.PassageScope ||
                (x.Source.StartsWith("https://") && !x.ProjectTopicLinks.Any() &&
                 x.IsUserApproved && x.ReviewStatus == "Current" &&
                 (x.VerificationStatus == "UserVerified" || (approvedStatus != null && x.VerificationStatus == "SourceBacked" &&
                    x.LastVerifiedAtUtc != null && x.SourceHash.Length == 64 &&
                    HumanCollaborationRequests.Any(g => g.Status == approvedStatus && g.Source == "LearnBasePassageService" &&
                        g.OperationKey == "knowledge.github.reference." + g.ParameterFingerprint && g.ParameterFingerprint.Length == 64 &&
                        g.CorrelationId == x.Source && g.DecisionVersion > 0 && g.DecidedAtUtc != null &&
                        g.ApprovalReuseScope == HumanApprovalReuseScope.PersistentUntilChanged && !g.ConsumeApproval &&
                        g.ConsumedAtUtc == null && x.HelpfulSources.EndsWith("\n" + g.OperationKey)))) &&
                 !x.IsArchived && x.SupersededByKnowledgeId == null && x.StalenessDetectedAtUtc == null &&
                 x.StalenessReason.Trim() == "" && x.Content.Trim() != "" && (x.ExpiresAtUtc == null || x.ExpiresAtUtc > now)));

        public DbSet<CouncilLearningEvidence> CouncilLearningEvidence => Set<CouncilLearningEvidence>();
        public DbSet<CouncilLearningDecision> CouncilLearningDecisions => Set<CouncilLearningDecision>();
        /// <summary>
        /// Gets the native command logs value that forms part of the LocalGPT memory database context state consumed or produced by the surrounding workflow.
        /// </summary>
        /// <value>The native command logs value exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<NativeCommandLogEntry> NativeCommandLogs => Set<NativeCommandLogEntry>();
        /// <summary>
        /// Gets or sets the regex patterns value that forms part of the LocalGPT memory database context state consumed or produced by the surrounding workflow.
        /// </summary>
        /// <value>The regex patterns value exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<RegexPattern> RegexPatterns { get; set; }
        /// <summary>
        /// Gets or sets the prompts value that forms part of the LocalGPT memory database context state consumed or produced by the surrounding workflow.
        /// </summary>
        /// <value>The prompts value exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<PromptConfig> Prompts { get; set; }
        /// <summary>
        /// Gets or sets the system variables value that forms part of the LocalGPT memory database context state consumed or produced by the surrounding workflow.
        /// </summary>
        /// <value>The system variables value exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<SystemVariable> SystemVariables { get; set; }
        /// <summary>
        /// Gets the LocalGPT projects value that forms part of the LocalGPT memory database context state consumed or produced by the surrounding workflow.
        /// </summary>
        /// <value>The LocalGPT projects value exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<LocalGptProject> LocalGptProjects => Set<LocalGptProject>();
        /// <summary>
        /// Gets the LocalGPT project topics value that forms part of the LocalGPT memory database context state consumed or produced by the surrounding workflow.
        /// </summary>
        /// <value>The LocalGPT project topics value exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<LocalGptProjectTopic> LocalGptProjectTopics => Set<LocalGptProjectTopic>();
        /// <summary>
        /// Gets the LocalGPT project versions value that forms part of the LocalGPT memory database context state consumed or produced by the surrounding workflow.
        /// </summary>
        /// <value>The LocalGPT project versions value exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<LocalGptProjectVersion> LocalGptProjectVersions => Set<LocalGptProjectVersion>();
        /// <summary>
        /// Gets the LocalGPT project topic knowledge links value that forms part of the LocalGPT memory database context state consumed or produced by the surrounding workflow.
        /// </summary>
        /// <value>The LocalGPT project topic knowledge links value exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<LocalGptProjectTopicKnowledgeLink> LocalGptProjectTopicKnowledgeLinks => Set<LocalGptProjectTopicKnowledgeLink>();
        /// <summary>
        /// Gets the Council knowledge regex relationships that connect persisted knowledge semantics with reusable recognition patterns.
        /// </summary>
        /// <value>The Council knowledge regex relationships exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<CouncilKnowledgeRegexPatternLink> CouncilKnowledgeRegexPatternLinks => Set<CouncilKnowledgeRegexPatternLink>();
        /// <summary>
        /// Gets the code generation change reviews value that forms part of the LocalGPT memory database context state consumed or produced by the surrounding workflow.
        /// </summary>
        /// <value>The code generation change reviews value exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<CodeGenerationChangeReview> CodeGenerationChangeReviews => Set<CodeGenerationChangeReview>();
        /// <summary>
        /// Gets the human collaboration requests value that forms part of the LocalGPT memory database context state consumed or produced by the surrounding workflow.
        /// </summary>
        /// <value>The human collaboration requests value exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<HumanCollaborationRequest> HumanCollaborationRequests => Set<HumanCollaborationRequest>();
        /// <summary>
        /// Gets the human council participant profiles value that forms part of the LocalGPT memory database context state consumed or produced by the surrounding workflow.
        /// </summary>
        /// <value>The human council participant profiles value exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<HumanCouncilParticipantProfile> HumanCouncilParticipantProfiles => Set<HumanCouncilParticipantProfile>();
        /// <summary>
        /// Gets the human council contributions value that forms part of the LocalGPT memory database context state consumed or produced by the surrounding workflow.
        /// </summary>
        /// <value>The human council contributions value exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<HumanCouncilContribution> HumanCouncilContributions => Set<HumanCouncilContribution>();
        /// <summary>
        /// Gets the deferred DevExpress AI invocations value that forms part of the LocalGPT memory database context state consumed or produced by the surrounding workflow.
        /// </summary>
        /// <value>The deferred DevExpress AI invocations value exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<DeferredDxAiInvocation> DeferredDxAiInvocations => Set<DeferredDxAiInvocation>();
        /// <summary>
        /// Gets the LocalGPT project revisions value that forms part of the LocalGPT memory database context state consumed or produced by the surrounding workflow.
        /// </summary>
        /// <value>The LocalGPT project revisions value exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<LocalGptProjectRevision> LocalGptProjectRevisions => Set<LocalGptProjectRevision>();
        /// <summary>
        /// Gets the LocalGPT project requirements value that forms part of the LocalGPT memory database context state consumed or produced by the surrounding workflow.
        /// </summary>
        /// <value>The LocalGPT project requirements value exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<LocalGptProjectRequirement> LocalGptProjectRequirements => Set<LocalGptProjectRequirement>();
        /// <summary>
        /// Gets the LocalGPT project requirement links value that forms part of the LocalGPT memory database context state consumed or produced by the surrounding workflow.
        /// </summary>
        /// <value>The LocalGPT project requirement links value exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<LocalGptProjectRequirementLink> LocalGptProjectRequirementLinks => Set<LocalGptProjectRequirementLink>();
        /// <summary>
        /// Gets the LocalGPT project artifacts value that forms part of the LocalGPT memory database context state consumed or produced by the surrounding workflow.
        /// </summary>
        /// <value>The LocalGPT project artifacts value exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<LocalGptProjectArtifact> LocalGptProjectArtifacts => Set<LocalGptProjectArtifact>();
        /// <summary>
        /// Gets the persisted Game-project authoring profiles owned by the LocalGPT Project system.
        /// </summary>
        /// <value>The project-owned game authoring profiles exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<LocalGptGameProjectProfile> LocalGptGameProjectProfiles => Set<LocalGptGameProjectProfile>();
        /// <summary>
        /// Gets the declarative stats of game project profiles (declarative game rules, 7.0.0 game engine).
        /// </summary>
        /// <value>The declarative stats exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<GameProjectStat> GameProjectStats => Set<GameProjectStat>();
        /// <summary>
        /// Gets the actor archetypes of game project profiles (declarative game rules, 7.0.0 game engine).
        /// </summary>
        /// <value>The actor archetypes exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<GameProjectArchetype> GameProjectArchetypes => Set<GameProjectArchetype>();
        /// <summary>
        /// Gets the player actions of game project profiles (declarative game rules, 7.0.0 game engine).
        /// </summary>
        /// <value>The player actions exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<GameProjectAction> GameProjectActions => Set<GameProjectAction>();
        /// <summary>
        /// Gets the rules of game project profiles (declarative game rules, 7.0.0 game engine).
        /// </summary>
        /// <value>The rules exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<GameProjectRule> GameProjectRules => Set<GameProjectRule>();
        /// <summary>
        /// Gets the campaign levels of game project profiles (declarative game rules, 7.0.0 game engine).
        /// </summary>
        /// <value>The campaign levels exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<GameProjectLevel> GameProjectLevels => Set<GameProjectLevel>();
        /// <summary>
        /// Gets the texts of game project profiles (declarative game rules, 7.0.0 game engine).
        /// </summary>
        /// <value>The texts exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<GameProjectText> GameProjectTexts => Set<GameProjectText>();
        /// <summary>
        /// Gets the game and action aliases of game project profiles (declarative game rules, 7.0.0 game engine).
        /// </summary>
        /// <value>The game and action aliases exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<GameProjectAlias> GameProjectAliases => Set<GameProjectAlias>();
        /// <summary>
        /// Gets the project document imports value that forms part of the LocalGPT memory database context state consumed or produced by the surrounding workflow.
        /// </summary>
        /// <value>The project document imports value exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<ProjectDocumentImport> ProjectDocumentImports => Set<ProjectDocumentImport>();
        /// <summary>
        /// Gets the council model presets value that forms part of the LocalGPT memory database context state consumed or produced by the surrounding workflow.
        /// </summary>
        /// <value>The council model presets value exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<CouncilModelPreset> CouncilModelPresets => Set<CouncilModelPreset>();
        /// <summary>
        /// Gets the reusable hardware-spooler performance profiles created manually or from provider benchmarks.
        /// </summary>
        /// <value>The hardware performance preset set exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<HardwarePerformancePreset> HardwarePerformancePresets => Set<HardwarePerformancePreset>();
        /// <summary>Gets the durable hardware profiles owned by configured physical AI hosts.</summary>
        /// <value>The configured-host hardware profile set exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<ConfiguredAiHostHardwareProfile> ConfiguredAiHostHardwareProfiles => Set<ConfiguredAiHostHardwareProfile>();
        /// <summary>
        /// Gets the sqlite editor field overrides value that forms part of the LocalGPT memory database context state consumed or produced by the surrounding workflow.
        /// </summary>
        /// <value>The sqlite editor field overrides value exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<SqliteEditorFieldOverride> SqliteEditorFieldOverrides => Set<SqliteEditorFieldOverride>();
        /// <summary>
        /// Gets the council knowledge user ratings value that forms part of the LocalGPT memory database context state consumed or produced by the surrounding workflow.
        /// </summary>
        /// <value>The council knowledge user ratings value exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<CouncilKnowledgeUserRating> CouncilKnowledgeUserRatings => Set<CouncilKnowledgeUserRating>();
        /// <summary>
        /// Gets the organic skills value that forms part of the LocalGPT memory database context state consumed or produced by the surrounding workflow.
        /// </summary>
        /// <value>The organic skills value exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<OrganicSkillDefinition> OrganicSkills => Set<OrganicSkillDefinition>();
        /// <summary>
        /// Gets the project organic skill links value that forms part of the LocalGPT memory database context state consumed or produced by the surrounding workflow.
        /// </summary>
        /// <value>The project organic skill links value exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<ProjectOrganicSkillLink> ProjectOrganicSkillLinks => Set<ProjectOrganicSkillLink>();
        /// <summary>
        /// Gets the council member organic skill links value that forms part of the LocalGPT memory database context state consumed or produced by the surrounding workflow.
        /// </summary>
        /// <value>The council member organic skill links value exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<CouncilMemberOrganicSkillLink> CouncilMemberOrganicSkillLinks => Set<CouncilMemberOrganicSkillLink>();
        /// <summary>
        /// Gets the council team configurations value that forms part of the LocalGPT memory database context state consumed or produced by the surrounding workflow.
        /// </summary>
        /// <value>The council team configurations value exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<CouncilTeamConfiguration> CouncilTeamConfigurations => Set<CouncilTeamConfiguration>();
        public DbSet<CompanionExplanation> CompanionExplanations => Set<CompanionExplanation>();
        public DbSet<ScheduledReportSource> ScheduledReportSources => Set<ScheduledReportSource>();
        public DbSet<ScheduledCouncilActivity> ScheduledCouncilActivities => Set<ScheduledCouncilActivity>();

        public DbSet<ChatMcpAccess> ChatMcpAccessRules => Set<ChatMcpAccess>();
        public DbSet<CouncilRoleIndex> CouncilRoleIndexes => Set<CouncilRoleIndex>();
        public DbSet<CouncilRoleModelBinding> CouncilRoleModelBindings => Set<CouncilRoleModelBinding>();
        public DbSet<ModelAdapterRevision> ModelAdapterRevisions => Set<ModelAdapterRevision>();
        public DbSet<NutsNeuralRecord> NutsNeuralRecords => Set<NutsNeuralRecord>();
        /// <summary>
        /// Gets the council runtime class configurations value that forms part of the LocalGPT memory database context state consumed or produced by the surrounding workflow.
        /// </summary>
        /// <value>The council runtime class configurations value exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<CouncilRuntimeClassConfiguration> CouncilRuntimeClassConfigurations => Set<CouncilRuntimeClassConfiguration>();
        /// <summary>
        /// Gets the project workspace roots value that forms part of the LocalGPT memory database context state consumed or produced by the surrounding workflow.
        /// </summary>
        /// <value>The project workspace roots value exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<ProjectWorkspaceRoot> ProjectWorkspaceRoots => Set<ProjectWorkspaceRoot>();
        /// <summary>
        /// Gets the project compiler installations value that forms part of the LocalGPT memory database context state consumed or produced by the surrounding workflow.
        /// </summary>
        /// <value>The project compiler installations value exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<ProjectCompilerInstallation> ProjectCompilerInstallations => Set<ProjectCompilerInstallation>();
        /// <summary>
        /// Gets the LocalGPT project tracked files value that forms part of the LocalGPT memory database context state consumed or produced by the surrounding workflow.
        /// </summary>
        /// <value>The LocalGPT project tracked files value exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<LocalGptProjectTrackedFile> LocalGptProjectTrackedFiles => Set<LocalGptProjectTrackedFile>();
        /// <summary>
        /// Gets the project build verifications value that forms part of the LocalGPT memory database context state consumed or produced by the surrounding workflow.
        /// </summary>
        /// <value>The project build verifications value exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<ProjectBuildVerification> ProjectBuildVerifications => Set<ProjectBuildVerification>();
        /// <summary>
        /// Gets the council prompt starter configurations value that forms part of the LocalGPT memory database context state consumed or produced by the surrounding workflow.
        /// </summary>
        /// <value>The council prompt starter configurations value exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<CouncilPromptStarterConfiguration> CouncilPromptStarterConfigurations => Set<CouncilPromptStarterConfiguration>();
        /// <summary>
        /// Gets the localization catalog registrations value that forms part of the LocalGPT memory database context state consumed or produced by the surrounding workflow.
        /// </summary>
        /// <value>The localization catalog registrations value exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<LocalizationCatalogRegistration> LocalizationCatalogRegistrations => Set<LocalizationCatalogRegistration>();
        /// <summary>
        /// Gets the documentation build records value that forms part of the LocalGPT memory database context state consumed or produced by the surrounding workflow.
        /// </summary>
        /// <value>The documentation build records value exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<DocumentationBuildRecord> DocumentationBuildRecords => Set<DocumentationBuildRecord>();
        /// <summary>
        /// Gets the embedded firmware plan records value that forms part of the LocalGPT memory database context state consumed or produced by the surrounding workflow.
        /// </summary>
        /// <value>The embedded firmware plan records value exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<EmbeddedFirmwarePlanRecord> EmbeddedFirmwarePlanRecords => Set<EmbeddedFirmwarePlanRecord>();
        /// <summary>
        /// Gets the council game session records value that forms part of the LocalGPT memory database context state consumed or produced by the surrounding workflow.
        /// </summary>
        /// <value>The council game session records value exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<CouncilGameSessionRecord> CouncilGameSessionRecords => Set<CouncilGameSessionRecord>();

        /// <summary>
        /// Gets the remote control connector definitions value that forms part of the local GPT memory database context state consumed or produced by the surrounding workflow.
        /// </summary>
        /// <value>The remote control connector definitions value exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<RemoteControlConnectorDefinition> RemoteControlConnectorDefinitions => Set<RemoteControlConnectorDefinition>();

        /// <summary>
        /// Gets the remote control pipeline definitions value that forms part of the local GPT memory database context state consumed or produced by the surrounding workflow.
        /// </summary>
        /// <value>The remote control pipeline definitions value exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<RemoteControlPipelineDefinition> RemoteControlPipelineDefinitions => Set<RemoteControlPipelineDefinition>();

        /// <summary>
        /// Gets the remote control execution records value that forms part of the local GPT memory database context state consumed or produced by the surrounding workflow.
        /// </summary>
        /// <value>The remote control execution records value exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<RemoteControlExecutionRecord> RemoteControlExecutionRecords => Set<RemoteControlExecutionRecord>();

        /// <summary>Gets persisted user-owned DXFunction definitions backed by Remote Control pipelines.</summary>
        /// <value>The user DevExpress AI function definitions value exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<UserDxAiFunctionDefinition> UserDxAiFunctionDefinitions => Set<UserDxAiFunctionDefinition>();

        /// <summary>Gets the database set containing persisted runtime-extension definitions and executable payload metadata.</summary>
        /// <value>The runtime plugin definitions exposed by <see cref="LocalGptMemoryDbContext"/>.</value>
        public DbSet<RuntimePluginDefinition> RuntimePluginDefinitions => Set<RuntimePluginDefinition>();

        /// <summary>
        /// Handles the model creating lifecycle or event notification for <see cref="LocalGptMemoryDbContext"/>, updating the state required by the surrounding workflow.
        /// </summary>
        /// <param name="modelBuilder">Model builder value supplied to the LocalGPT memory database context operation and used when producing its result.</param>
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            // Configure unique indexes and properties
            modelBuilder.Entity<RegexPattern>(e =>
            {
                e.HasKey(p => p.Id);
                e.Property(p => p.Name).IsRequired().HasMaxLength(128);
                e.Property(p => p.Pattern).IsRequired();
                e.Property(p => p.Flags).HasMaxLength(32);
                e.Property(p => p.CreatedOn).IsRequired();
                e.Property(p => p.UpdatedOn).IsRequired();
                e.HasIndex(p => p.Name).IsUnique();
            });

            modelBuilder.Entity<CouncilKnowledgeRegexPatternLink>(entity =>
            {
                entity.ToTable("CouncilKnowledgeRegexPatternLinks");
                entity.HasKey(link => new { link.KnowledgeEntryId, link.RegexPatternId });
                entity.Property(link => link.LinkPurpose).HasMaxLength(96).IsRequired();
                entity.Property(link => link.Meaning).HasMaxLength(1000).IsRequired();
                entity.HasIndex(link => link.RegexPatternId);
                entity.HasIndex(link => new { link.IsEnabled, link.LinkPurpose });
                entity.HasIndex(link => link.LinkedAtUtc);
                entity.HasOne(link => link.KnowledgeEntry)
                    .WithMany(entry => entry.RegexPatternLinks)
                    .HasForeignKey(link => link.KnowledgeEntryId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(link => link.RegexPattern)
                    .WithMany(pattern => pattern.KnowledgeLinks)
                    .HasForeignKey(link => link.RegexPatternId)
                    .OnDelete(DeleteBehavior.Restrict);
            });


            modelBuilder.Entity<PromptConfig>(e =>
            {
                e.HasKey(p => p.Id);
                e.Property(p => p.Key).IsRequired().HasMaxLength(128);
                e.Property(p => p.Language).HasMaxLength(10);
                e.Property(p => p.Text).IsRequired();
                e.Property(p => p.LastUpdated).IsRequired();
                e.HasIndex(pc => new { pc.Key, pc.Language }).IsUnique();
            });

            modelBuilder.Entity<SystemVariable>(e =>
            {
                e.HasKey(sv => sv.Id);
                e.Property(sv => sv.Name).IsRequired().HasMaxLength(128);
                e.Property(sv => sv.ValueString).IsRequired();
                e.Property(sv => sv.DataType).HasMaxLength(32);
                e.Property(sv => sv.LastUpdated).IsRequired();
                e.HasIndex(sv => sv.Name).IsUnique();
            });

            modelBuilder.Entity<ChatMemoryConversation>(entity =>
            {
                entity.ToTable("ChatMemoryConversations");
                entity.HasKey(conversation => conversation.Id);
                entity.Property(conversation => conversation.Title).HasMaxLength(240).IsRequired();
                entity.Property(conversation => conversation.ProviderName).HasMaxLength(160).IsRequired();
                entity.Property(conversation => conversation.ApplicationVersion).HasMaxLength(120).IsRequired();
                entity.HasIndex(conversation => conversation.UpdatedAtUtc);
                entity.HasIndex(conversation => new { conversation.ProjectId, conversation.ProjectVersionId, conversation.UpdatedAtUtc });
                entity.HasMany(conversation => conversation.Messages)
                    .WithOne(message => message.Conversation)
                    .HasForeignKey(message => message.ConversationId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<ChatMemoryMessage>(entity =>
            {
                entity.ToTable("ChatMemoryMessages");
                entity.HasKey(message => message.Id);
                entity.Property(message => message.Role).HasMaxLength(40).IsRequired();
                entity.Property(message => message.Content).IsRequired();
                entity.Property(message => message.FeedbackComment).HasMaxLength(4000).IsRequired();
                entity.HasIndex(message => new { message.ConversationId, message.SortOrder }).IsUnique();
                entity.HasIndex(message => new { message.IsPositiveFeedback, message.FeedbackUpdatedAtUtc });
                entity.HasIndex(message => message.CreatedAtUtc);
            });

            modelBuilder.Entity<ApplicationLogEntry>(entity =>
            {
                entity.ToTable("ApplicationLogs");
                entity.HasKey(log => log.Id);
                entity.Property(log => log.Level).HasMaxLength(32).IsRequired();
                entity.Property(log => log.Category).HasMaxLength(300).IsRequired();
                entity.Property(log => log.EventName).HasMaxLength(200);
                entity.Property(log => log.Message).IsRequired();
                entity.Property(log => log.MachineName).HasMaxLength(120).IsRequired();
                entity.HasIndex(log => log.TimestampUtc);
                entity.HasIndex(log => log.LogLevelValue);
                entity.HasIndex(log => new { log.LogLevelValue, log.TimestampUtc });
            });

            modelBuilder.Entity<CouncilKnowledgeEntry>(entity =>
            {
                entity.ToTable("CouncilKnowledgeEntries");
                entity.HasKey(entry => entry.Id);
                entity.Property(entry => entry.Topic).HasMaxLength(240).IsRequired();
                entity.Property(entry => entry.Scope).HasMaxLength(120).IsRequired();
                entity.Property(entry => entry.Content).IsRequired() ;
                entity.Property(entry => entry.Source).HasMaxLength(240).IsRequired();
                entity.Property(entry => entry.HelpfulSources).IsRequired();
                entity.Property(entry => entry.Tags).HasMaxLength(400).IsRequired();
                entity.Property(entry => entry.VerificationStatus).HasMaxLength(80).IsRequired();
                entity.Property(entry => entry.ReviewStatus).HasMaxLength(80).IsRequired();
                entity.Property(entry => entry.StalenessReason).HasMaxLength(500).IsRequired();
                entity.Property(entry => entry.StalenessDetectedBy).HasMaxLength(160).IsRequired();
                entity.Property(entry => entry.SourceHash).HasMaxLength(128).IsRequired();
                entity.HasIndex(entry => entry.UpdatedAtUtc);
                entity.HasIndex(entry => new { entry.IsUserApproved, entry.UpdatedAtUtc });
                entity.HasIndex(entry => new { entry.IsPinned, entry.UpdatedAtUtc });
                entity.HasIndex(entry => entry.VerificationStatus);
                entity.HasIndex(entry => entry.ReviewStatus);
                entity.HasIndex(entry => entry.ExpiresAtUtc);
                entity.HasIndex(entry => entry.LastVerifiedAtUtc);
                entity.HasIndex(entry => entry.LastUsedAtUtc);
                entity.HasIndex(entry => entry.SupersededByKnowledgeId);
                entity.HasIndex(entry => entry.Scope);
            });


            modelBuilder.Entity<LocalGptProject>(entity =>
            {
                entity.ToTable("LocalGptProjects");
                entity.HasKey(project => project.Id);
                entity.Property(project => project.Name).HasMaxLength(200).IsRequired();
                entity.Property(project => project.Purpose).IsRequired();
                entity.Property(project => project.RootPath).HasMaxLength(2048).IsRequired();
                entity.Property(project => project.ProjectType).HasMaxLength(120).IsRequired();
                entity.Property(project => project.SolutionPath).HasMaxLength(2048).IsRequired();
                entity.Property(project => project.SolutionSearchPattern).IsRequired();
                entity.Property(project => project.FileIncludePattern).IsRequired();
                entity.Property(project => project.FileExcludePattern).IsRequired();
                entity.Property(project => project.CurrentVersion).HasMaxLength(120).IsRequired();
                entity.Property(project => project.Status).HasMaxLength(80).IsRequired();
                entity.HasIndex(project => project.Name);
                entity.HasIndex(project => new { project.IsArchived, project.UpdatedAtUtc });
            });

            modelBuilder.Entity<LocalGptProjectTopic>(entity =>
            {
                entity.ToTable("LocalGptProjectTopics");
                entity.HasKey(topic => topic.Id);
                entity.Property(topic => topic.Name).HasMaxLength(240).IsRequired();
                entity.Property(topic => topic.Description).IsRequired();
                entity.Property(topic => topic.Status).HasMaxLength(80).IsRequired();
                entity.HasIndex(topic => new { topic.ProjectId, topic.Name }).IsUnique();
                entity.HasIndex(topic => new { topic.ProjectId, topic.Status });
                entity.HasOne(topic => topic.Project)
                    .WithMany(project => project.Topics)
                    .HasForeignKey(topic => topic.ProjectId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<LocalGptProjectVersion>(entity =>
            {
                entity.ToTable("LocalGptProjectVersions");
                entity.HasKey(version => version.Id);
                entity.Property(version => version.Version).HasMaxLength(120).IsRequired();
                entity.Property(version => version.Notes).IsRequired();
                entity.Property(version => version.PathSnapshot).HasMaxLength(1024).IsRequired();
                entity.HasIndex(version => new { version.ProjectId, version.Version }).IsUnique();
                entity.HasIndex(version => new { version.ProjectId, version.IsCurrent });
                entity.HasOne(version => version.Project)
                    .WithMany(project => project.Versions)
                    .HasForeignKey(version => version.ProjectId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<LocalGptProjectTopicKnowledgeLink>(entity =>
            {
                entity.ToTable("LocalGptProjectTopicKnowledgeLinks");
                entity.HasKey(link => new { link.ProjectTopicId, link.KnowledgeEntryId });
                entity.Property(link => link.LinkReason).HasMaxLength(500).IsRequired();
                entity.HasIndex(link => link.KnowledgeEntryId);
                entity.HasIndex(link => link.LinkedAtUtc);
                entity.HasOne(link => link.ProjectTopic)
                    .WithMany(topic => topic.KnowledgeLinks)
                    .HasForeignKey(link => link.ProjectTopicId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(link => link.KnowledgeEntry)
                    .WithMany(entry => entry.ProjectTopicLinks)
                    .HasForeignKey(link => link.KnowledgeEntryId)
                    .OnDelete(DeleteBehavior.Restrict);
            });


            modelBuilder.Entity<LocalGptProjectRevision>(entity =>
            {
                entity.ToTable("LocalGptProjectRevisions");
                entity.HasKey(item => item.Id);
                entity.Property(item => item.BranchName).HasMaxLength(160).IsRequired();
                entity.Property(item => item.RevisionName).HasMaxLength(160).IsRequired();
                entity.Property(item => item.Summary).IsRequired();
                entity.Property(item => item.ProjectStructureJson).IsRequired();
                entity.Property(item => item.CreatedBy).HasMaxLength(120).IsRequired();
                entity.Property(item => item.SourceSnapshotHash).HasMaxLength(128).IsRequired();
                entity.Property(item => item.SnapshotArchivePath).HasMaxLength(2048).IsRequired();
                entity.Property(item => item.SourceRootPath).HasMaxLength(2048).IsRequired();
                entity.Property(item => item.SolutionPath).HasMaxLength(2048).IsRequired();
                entity.HasIndex(item => new { item.ProjectId, item.BranchName, item.RevisionName }).IsUnique();
                entity.HasIndex(item => new { item.ProjectId, item.IsCurrent, item.UpdatedAtUtc });
                entity.HasOne(item => item.Project).WithMany(project => project.Revisions)
                    .HasForeignKey(item => item.ProjectId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(item => item.ParentRevision).WithMany(item => item.ChildRevisions)
                    .HasForeignKey(item => item.ParentRevisionId).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<LocalGptProjectRequirement>(entity =>
            {
                entity.ToTable("LocalGptProjectRequirements");
                entity.HasKey(item => item.Id);
                entity.Property(item => item.Name).HasMaxLength(240).IsRequired();
                entity.Property(item => item.Description).IsRequired();
                entity.Property(item => item.RequirementType).HasMaxLength(80).IsRequired();
                entity.Property(item => item.Status).HasMaxLength(80).IsRequired();
                entity.Property(item => item.Priority).HasMaxLength(40).IsRequired();
                entity.Property(item => item.RequiredCapability).HasMaxLength(240).IsRequired();
                entity.Property(item => item.SourceKind).HasMaxLength(160).IsRequired();
                entity.HasIndex(item => new { item.ProjectId, item.Status, item.Priority });
                entity.HasIndex(item => new { item.ProjectId, item.Name }).IsUnique();
                entity.HasOne(item => item.Project).WithMany(project => project.Requirements)
                    .HasForeignKey(item => item.ProjectId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(item => item.Revision).WithMany(revision => revision.Requirements)
                    .HasForeignKey(item => item.RevisionId).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<LocalGptProjectRequirementLink>(entity =>
            {
                entity.ToTable("LocalGptProjectRequirementLinks");
                entity.HasKey(item => item.Id);
                entity.Property(item => item.TargetKind).HasMaxLength(80).IsRequired();
                entity.Property(item => item.TargetName).HasMaxLength(240).IsRequired();
                entity.Property(item => item.TargetId).HasMaxLength(160).IsRequired();
                entity.Property(item => item.TargetTable).HasMaxLength(160).IsRequired();
                entity.Property(item => item.LinkPurpose).HasMaxLength(1000).IsRequired();
                entity.Property(item => item.CouncilReviewStatus).HasMaxLength(80).IsRequired();
                entity.HasIndex(item => new { item.RequirementId, item.TargetKind, item.TargetName }).IsUnique();
                entity.HasOne(item => item.Requirement).WithMany(requirement => requirement.Links)
                    .HasForeignKey(item => item.RequirementId).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<LocalGptGameProjectProfile>(entity =>
            {
                entity.ToTable("LocalGptGameProjectProfiles");
                entity.HasKey(item => item.Id);
                entity.Property(item => item.GameKey).HasMaxLength(160).IsRequired();
                entity.Property(item => item.DisplayName).HasMaxLength(240).IsRequired();
                entity.Property(item => item.DefaultTeamKey).HasMaxLength(160).IsRequired();
                entity.Property(item => item.GameDirectorModelName).HasMaxLength(240).IsRequired();
                entity.Property(item => item.ScenarioPrompt).HasMaxLength(240).IsRequired();
                entity.Property(item => item.ViewKey).HasMaxLength(80).IsRequired();
                entity.Property(item => item.ViewParametersJson).IsRequired();
                entity.Property(item => item.TurnModelKey).HasMaxLength(40).IsRequired();
                entity.Property(item => item.MapGeneratorKey).HasMaxLength(80).IsRequired();
                entity.Property(item => item.MapParametersJson).IsRequired();
                entity.Property(item => item.AutoplayKey).HasMaxLength(80).IsRequired();
                entity.Property(item => item.AutoplayParametersJson).IsRequired();
                entity.Property(item => item.PlayerArchetypeKey).HasMaxLength(80).IsRequired();
                entity.Property(item => item.RulesetTemplateKey).HasMaxLength(160).IsRequired();
                entity.HasIndex(item => item.GameKey);
                entity.HasIndex(item => item.ProjectId).IsUnique();
                entity.HasIndex(item => item.UpdatedAtUtc);
                entity.HasOne(item => item.Project).WithOne(project => project.GameProfile)
                    .HasForeignKey<LocalGptGameProjectProfile>(item => item.ProjectId).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<GameProjectStat>(entity =>
            {
                entity.ToTable("GameProjectStats");
                entity.HasKey(item => item.Id);
                entity.Property(item => item.StatKey).HasMaxLength(80).IsRequired();
                entity.Property(item => item.DisplayName).HasMaxLength(160).IsRequired();
                entity.HasIndex(item => new { item.ProfileId, item.StatKey }).IsUnique();
                entity.HasOne<LocalGptGameProjectProfile>().WithMany()
                    .HasForeignKey(item => item.ProfileId).OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<GameProjectArchetype>(entity =>
            {
                entity.ToTable("GameProjectArchetypes");
                entity.HasKey(item => item.Id);
                entity.Property(item => item.ArchetypeKey).HasMaxLength(80).IsRequired();
                entity.Property(item => item.DisplayName).HasMaxLength(160).IsRequired();
                entity.Property(item => item.Role).HasMaxLength(40).IsRequired();
                entity.Property(item => item.Glyph).HasMaxLength(8).IsRequired();
                entity.Property(item => item.BehaviourKey).HasMaxLength(80).IsRequired();
                entity.Property(item => item.ParametersJson).IsRequired();
                entity.HasIndex(item => new { item.ProfileId, item.ArchetypeKey }).IsUnique();
                entity.HasOne<LocalGptGameProjectProfile>().WithMany()
                    .HasForeignKey(item => item.ProfileId).OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<GameProjectAction>(entity =>
            {
                entity.ToTable("GameProjectActions");
                entity.HasKey(item => item.Id);
                entity.Property(item => item.ActionKey).HasMaxLength(80).IsRequired();
                entity.Property(item => item.DisplayName).HasMaxLength(160).IsRequired();
                entity.Property(item => item.KeyboardKey).HasMaxLength(80).IsRequired();
                entity.Property(item => item.GamepadButton).HasMaxLength(80).IsRequired();
                entity.Property(item => item.PrimitiveKey).HasMaxLength(80).IsRequired();
                entity.Property(item => item.ParametersJson).IsRequired();
                entity.HasIndex(item => new { item.ProfileId, item.ActionKey }).IsUnique();
                entity.HasOne<LocalGptGameProjectProfile>().WithMany()
                    .HasForeignKey(item => item.ProfileId).OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<GameProjectRule>(entity =>
            {
                entity.ToTable("GameProjectRules");
                entity.HasKey(item => item.Id);
                entity.Property(item => item.RuleKey).HasMaxLength(80).IsRequired();
                entity.Property(item => item.Trigger).HasMaxLength(40).IsRequired();
                entity.Property(item => item.PrimitiveKey).HasMaxLength(80).IsRequired();
                entity.Property(item => item.ParametersJson).IsRequired();
                entity.HasIndex(item => new { item.ProfileId, item.RuleKey }).IsUnique();
                entity.HasOne<LocalGptGameProjectProfile>().WithMany()
                    .HasForeignKey(item => item.ProfileId).OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<GameProjectLevel>(entity =>
            {
                entity.ToTable("GameProjectLevels");
                entity.HasKey(item => item.Id);
                entity.Property(item => item.Name).HasMaxLength(160).IsRequired();
                entity.Property(item => item.ParametersJson).IsRequired();
                entity.HasIndex(item => new { item.ProfileId, item.LevelIndex }).IsUnique();
                entity.HasOne<LocalGptGameProjectProfile>().WithMany()
                    .HasForeignKey(item => item.ProfileId).OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<GameProjectText>(entity =>
            {
                entity.ToTable("GameProjectTexts");
                entity.HasKey(item => item.Id);
                entity.Property(item => item.TextKey).HasMaxLength(120).IsRequired();
                entity.Property(item => item.Text).IsRequired();
                entity.HasIndex(item => new { item.ProfileId, item.TextKey }).IsUnique();
                entity.HasOne<LocalGptGameProjectProfile>().WithMany()
                    .HasForeignKey(item => item.ProfileId).OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<GameProjectAlias>(entity =>
            {
                entity.ToTable("GameProjectAliases");
                entity.HasKey(item => item.Id);
                entity.Property(item => item.AliasKind).HasMaxLength(20).IsRequired();
                entity.Property(item => item.Alias).HasMaxLength(120).IsRequired();
                entity.Property(item => item.Target).HasMaxLength(160).IsRequired();
                entity.HasIndex(item => new { item.ProfileId, item.AliasKind, item.Alias }).IsUnique();
                entity.HasOne<LocalGptGameProjectProfile>().WithMany()
                    .HasForeignKey(item => item.ProfileId).OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<LocalGptProjectArtifact>(entity =>
            {
                entity.ToTable("LocalGptProjectArtifacts");
                entity.HasKey(item => item.Id);
                entity.Property(item => item.ArtifactKind).HasMaxLength(80).IsRequired();
                entity.Property(item => item.Name).HasMaxLength(240).IsRequired();
                entity.Property(item => item.Value).IsRequired();
                entity.Property(item => item.DataType).HasMaxLength(120).IsRequired();
                entity.Property(item => item.Flags).HasMaxLength(160).IsRequired();
                entity.Property(item => item.Description).HasMaxLength(2000).IsRequired();
                entity.Property(item => item.CouncilReviewStatus).HasMaxLength(80).IsRequired();
                entity.HasIndex(item => new { item.ProjectId, item.ArtifactKind, item.Name }).IsUnique();
                entity.HasIndex(item => new { item.ProjectId, item.IsUserApproved, item.UpdatedAtUtc });
                entity.HasOne(item => item.Project).WithMany(project => project.Artifacts)
                    .HasForeignKey(item => item.ProjectId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(item => item.Revision).WithMany(revision => revision.Artifacts)
                    .HasForeignKey(item => item.RevisionId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(item => item.Requirement).WithMany(requirement => requirement.Artifacts)
                    .HasForeignKey(item => item.RequirementId).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<ProjectDocumentImport>(entity =>
            {
                entity.ToTable("ProjectDocumentImports");
                entity.HasKey(item => item.Id);
                entity.Property(item => item.SourceName).HasMaxLength(260).IsRequired();
                entity.Property(item => item.SourceUri).HasMaxLength(2048).IsRequired();
                entity.Property(item => item.ContentHash).HasMaxLength(128).IsRequired();
                entity.Property(item => item.ContentType).HasMaxLength(120).IsRequired();
                entity.Property(item => item.EncodingName).HasMaxLength(80).IsRequired();
                entity.Property(item => item.ExtractedText).IsRequired();
                entity.Property(item => item.Status).HasMaxLength(80).IsRequired();
                entity.Property(item => item.SafetyNotes).HasMaxLength(2000).IsRequired();
                entity.HasIndex(item => new { item.ProjectId, item.ContentHash }).IsUnique();
                entity.HasOne(item => item.Project).WithMany(project => project.DocumentImports)
                    .HasForeignKey(item => item.ProjectId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(item => item.Revision).WithMany(revision => revision.DocumentImports)
                    .HasForeignKey(item => item.RevisionId).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<CouncilModelPreset>(entity =>
            {
                entity.ToTable("CouncilModelPresets");
                entity.HasKey(item => item.Id);
                entity.Property(item => item.Name).HasMaxLength(160).IsRequired();
                entity.Property(item => item.Description).HasMaxLength(1000).IsRequired();
                entity.Property(item => item.ModelNamesJson).IsRequired();
                entity.Property(item => item.ModelRoutesJson).IsRequired();
                entity.HasIndex(item => item.Name).IsUnique();
                entity.HasIndex(item => new { item.IsArchived, item.IsDefault, item.UpdatedAtUtc });
            });

            modelBuilder.Entity<HardwarePerformancePreset>(entity =>
            {
                entity.ToTable("HardwarePerformancePresets");
                entity.Property(item => item.ThinkingSettingsJson).HasColumnType("TEXT");
                entity.HasKey(item => item.Id);
                entity.Property(item => item.Name).HasMaxLength(160).IsRequired();
                entity.Property(item => item.Description).HasMaxLength(1000).IsRequired();
                entity.Property(item => item.ModelRoutesJson).IsRequired();
                entity.Property(item => item.SourceKind).HasMaxLength(80).IsRequired();
                entity.HasIndex(item => item.Name).IsUnique();
                entity.HasIndex(item => item.SourceRunId);
                entity.HasIndex(item => new { item.IsArchived, item.IsDefault, item.UpdatedAtUtc });
            });

            modelBuilder.Entity<ConfiguredAiHostHardwareProfile>(entity =>
            {
                entity.ToTable("ConfiguredAiHostHardwareProfiles");
                entity.HasKey(item => item.Id);
                entity.Property(item => item.HostKey).HasMaxLength(300).IsRequired();
                entity.Property(item => item.HostName).HasMaxLength(240).IsRequired();
                entity.Property(item => item.OperatingSystem).HasMaxLength(500).IsRequired();
                entity.Property(item => item.Architecture).HasMaxLength(80).IsRequired();
                entity.Property(item => item.CpuName).HasMaxLength(500).IsRequired();
                entity.Property(item => item.GpusJson).IsRequired();
                entity.Property(item => item.ProviderEndpointsJson).IsRequired();
                entity.Property(item => item.SourceKind).HasMaxLength(80).IsRequired();
                entity.Property(item => item.Confidence).HasMaxLength(80).IsRequired();
                entity.HasIndex(item => item.HostKey).IsUnique();
                entity.HasIndex(item => item.UpdatedAtUtc);
                entity.Ignore(item => item.Gpus);
            });

            modelBuilder.Entity<OrganicSkillDefinition>(entity =>
            {
                entity.ToTable("OrganicSkills");
                entity.HasKey(item => item.Id);
                entity.Property(item => item.Key).HasMaxLength(200).IsRequired();
                entity.Property(item => item.DisplayName).HasMaxLength(240).IsRequired();
                entity.Property(item => item.Description).HasMaxLength(2000).IsRequired();
                entity.Property(item => item.SourcePeerId).HasMaxLength(240).IsRequired();
                entity.Property(item => item.OrgansJson).IsRequired();
                entity.Property(item => item.CapabilityKeysJson).IsRequired();
                entity.Property(item => item.UiActivationKeysJson).IsRequired();
                entity.HasIndex(item => item.Key).IsUnique();
                entity.HasIndex(item => new { item.IsEnabled, item.IsOnline, item.UpdatedAtUtc });
            });

            modelBuilder.Entity<ProjectOrganicSkillLink>(entity =>
            {
                entity.ToTable("ProjectOrganicSkillLinks");
                entity.HasKey(item => item.Id);
                entity.Property(item => item.Notes).HasMaxLength(2000).IsRequired();
                entity.HasIndex(item => new { item.ProjectId, item.SkillId }).IsUnique();
                entity.HasIndex(item => new { item.ProjectId, item.IsEnabled, item.IsRequired });
                entity.HasOne(item => item.Project).WithMany(project => project.OrganicSkillLinks)
                    .HasForeignKey(item => item.ProjectId).OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(item => item.Skill).WithMany(skill => skill.ProjectLinks)
                    .HasForeignKey(item => item.SkillId).OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<CouncilMemberOrganicSkillLink>(entity =>
            {
                entity.ToTable("CouncilMemberOrganicSkillLinks");
                entity.HasKey(item => item.Id);
                entity.Property(item => item.MemberKey).HasMaxLength(240).IsRequired();
                entity.Property(item => item.Evidence).HasMaxLength(4000).IsRequired();
                entity.Property(item => item.DxFunctionsJson).IsRequired();
                entity.Property(item => item.ControllerMethodsJson).IsRequired();
                entity.Property(item => item.OrganicCapabilitiesJson).IsRequired();
                entity.HasIndex(item => new { item.MemberKey, item.SkillId }).IsUnique();
                entity.HasIndex(item => new { item.MemberKey, item.IsEnabled, item.Proficiency });
                entity.HasOne(item => item.Skill).WithMany(skill => skill.MemberLinks)
                    .HasForeignKey(item => item.SkillId).OnDelete(DeleteBehavior.Cascade);
            });


            modelBuilder.Entity<CouncilRoleIndex>(entity =>
            {
                entity.ToTable("CouncilRoleIndexes");
                entity.HasKey(item => new { item.TeamKey, item.RoleName });
                entity.Property(item => item.TeamKey).HasMaxLength(160).IsRequired();
                entity.Property(item => item.RoleName).HasMaxLength(256).IsRequired();
                entity.Property(item => item.Responsibility).IsRequired();
                entity.HasIndex(item => item.RoleName);
            });
            modelBuilder.Entity<CouncilRoleModelBinding>(entity =>
            {
                entity.ToTable("CouncilRoleModelBindings");
                entity.HasKey(item => new { item.TeamKey, item.RoleName, item.ModelKey });
                entity.Property(item => item.TeamKey).HasMaxLength(160).IsRequired();
                entity.Property(item => item.RoleName).HasMaxLength(256).IsRequired();
                entity.Property(item => item.ModelKey).HasMaxLength(1024).IsRequired();
                entity.HasIndex(item => item.ModelKey);
                entity.HasOne<CouncilRoleIndex>().WithMany()
                    .HasForeignKey(item => new { item.TeamKey, item.RoleName })
                    .OnDelete(DeleteBehavior.Cascade);
            });
            modelBuilder.Entity<CouncilLearningEvidence>().HasIndex(item => item.CandidateId);
            modelBuilder.Entity<CouncilLearningEvidence>().HasIndex(item => item.RunId);
            modelBuilder.Entity<CouncilLearningDecision>().HasIndex(item => item.CandidateId);
            modelBuilder.Entity<NutsNeuralRecord>(entity =>
            {
                entity.ToTable("NutsNeuralRecords");
                entity.HasKey(x => x.Sequence);
                entity.HasIndex(x => x.Key).IsUnique();
                entity.HasIndex(x => new { x.Scope, x.Kind, x.Sequence });
            });

            modelBuilder.Entity<ModelAdapterRevision>(entity =>
            {
                entity.ToTable("ModelAdapterRevisions");
                entity.HasKey(item => item.Id);
                entity.HasIndex(item => item.AdapterModelKey);
            });
            modelBuilder.Entity<ScheduledReportSource>(entity =>
            {
                entity.ToTable("ScheduledReportSources");
                entity.HasKey(item => item.Scope);
            });
            modelBuilder.Entity<ScheduledCouncilActivity>(entity =>
            {
                entity.ToTable("ScheduledCouncilActivities");
                entity.HasKey(item => item.Id);
                entity.Property(item => item.Version).IsConcurrencyToken();
                entity.HasIndex(item => new { item.Phase, item.DueUtc });
                entity.HasIndex(item => new { item.SeriesId, item.Position }).IsUnique();
            });

            modelBuilder.Entity<CompanionExplanation>(entity =>
            {
                entity.ToTable("CompanionExplanations");
                entity.HasKey(e => new { e.Component, e.Reaction });
            });

            modelBuilder.Entity<ChatMcpAccess>(entity =>
            {
                entity.ToTable("ChatMcpAccessRules");
                entity.HasKey(item => new { item.ConversationId, item.TeamKey });
                entity.Property(item => item.SelectionJson).IsRequired();
            });

            modelBuilder.Entity<CouncilTeamConfiguration>(entity =>
            {
                entity.ToTable("CouncilTeamConfigurations");
                entity.HasKey(item => item.Id);
                entity.Property(item => item.Key).HasMaxLength(160).IsRequired();
                entity.Property(item => item.DisplayName).HasMaxLength(240).IsRequired();
                entity.Property(item => item.Purpose).HasMaxLength(4000).IsRequired();
                entity.Property(item => item.RolesJson).IsRequired();
                entity.Property(item => item.PreferredCapabilitiesJson).IsRequired();
                entity.Property(item => item.AllowedAutomaticFunctionsJson).IsRequired();
                entity.Property(item => item.McpAccessJson).IsRequired();
                entity.Property(item => item.RequiredCompletedFunctionsJson).IsRequired();
                entity.Property(item => item.CompletionRecoveryJson).IsRequired();
                entity.Property(item => item.FollowOnPolicyJson).IsRequired();
                entity.Property(item => item.CompletionNoticeTemplate).IsRequired();
                entity.Property(item => item.ArchitectureContractsJson).IsRequired();
                entity.Property(item => item.WorkflowStepsJson).IsRequired();
                entity.Property(item => item.ExpertPreparationPromptTemplate).IsRequired();
                entity.Property(item => item.LeaderSynthesisPromptTemplate).IsRequired();
                entity.Property(item => item.MainRoundInstructionTemplate).IsRequired();
                entity.Property(item => item.AllMembersReadinessPreflightPromptTemplate).IsRequired();
                entity.HasIndex(item => item.Key).IsUnique();
                entity.HasIndex(item => new { item.IsEnabled, item.UpdatedAtUtc });
            });

            modelBuilder.Entity<SqliteEditorFieldOverride>(entity =>
            {
                entity.ToTable("SqliteEditorFieldOverrides");
                entity.HasKey(item => item.Id);
                entity.Property(item => item.TableName).HasMaxLength(160).IsRequired();
                entity.Property(item => item.ColumnName).HasMaxLength(160).IsRequired();
                entity.Property(item => item.EditorKind).HasMaxLength(40).IsRequired();
                entity.Property(item => item.InputMask).HasMaxLength(240).IsRequired();
                entity.Property(item => item.FormatString).HasMaxLength(160).IsRequired();
                entity.Property(item => item.NullText).HasMaxLength(120).IsRequired();
                entity.HasIndex(item => new { item.TableName, item.ColumnName }).IsUnique();
            });

            modelBuilder.Entity<CouncilKnowledgeUserRating>(entity =>
            {
                entity.ToTable("CouncilKnowledgeUserRatings");
                entity.HasKey(item => item.Id);
                entity.Property(item => item.AccuracyStatus).HasMaxLength(80).IsRequired();
                entity.Property(item => item.Notes).HasMaxLength(4000).IsRequired();
                entity.Property(item => item.RatedBy).HasMaxLength(120).IsRequired();
                entity.HasIndex(item => new { item.KnowledgeEntryId, item.UpdatedAtUtc });
                entity.HasOne(item => item.KnowledgeEntry).WithMany(entry => entry.UserRatings)
                    .HasForeignKey(item => item.KnowledgeEntryId).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<CodeGenerationChangeReview>(entity =>
            {
                entity.ToTable("CodeGenerationChangeReviews");
                entity.HasKey(review => review.Id);
                entity.Property(review => review.Title).HasMaxLength(240).IsRequired();
                entity.Property(review => review.Goal).IsRequired();
                entity.Property(review => review.CurrentProjectState).IsRequired();
                entity.Property(review => review.CouncilSummary).IsRequired();
                entity.Property(review => review.ChangeSummary).IsRequired();
                entity.Property(review => review.SafetySummary).IsRequired();
                entity.Property(review => review.PayloadJson).IsRequired();
                entity.Property(review => review.ReviewHash).HasMaxLength(128).IsRequired();
                entity.Property(review => review.Status).HasMaxLength(80).IsRequired();
                entity.Property(review => review.DecisionNote).HasMaxLength(2000).IsRequired();
                entity.Property(review => review.WorkspaceName).HasMaxLength(260).IsRequired();
                entity.Property(review => review.ZipFileName).HasMaxLength(260).IsRequired();
                entity.Property(review => review.BuildStatus).HasMaxLength(1000).IsRequired();
                entity.HasIndex(review => review.UpdatedAtUtc);
                entity.HasIndex(review => new { review.ProjectId, review.Status, review.UpdatedAtUtc });
                entity.HasIndex(review => review.CouncilRunId);
                entity.HasIndex(review => review.ProjectRevisionId);
                entity.HasIndex(review => review.ReviewHash);
            });

            modelBuilder.Entity<HumanCollaborationRequest>(entity =>
            {
                entity.ToTable("HumanCollaborationRequests");
                entity.HasKey(item => item.Id);
                entity.Property(item => item.CorrelationId).HasMaxLength(180).IsRequired();
                entity.Property(item => item.OperationKey).HasMaxLength(180).IsRequired();
                entity.Property(item => item.ParameterFingerprint).HasMaxLength(128).IsRequired();
                entity.Property(item => item.RequestKind).HasMaxLength(40).IsRequired();
                entity.Property(item => item.Title).HasMaxLength(240).IsRequired();
                entity.Property(item => item.Description).HasMaxLength(2000).IsRequired();
                entity.Property(item => item.RiskLevel).HasMaxLength(40).IsRequired();
                entity.Property(item => item.Status).HasMaxLength(40).IsRequired();
                entity.Property(item => item.Source).HasMaxLength(160).IsRequired();
                entity.Property(item => item.RequestedBy).HasMaxLength(160).IsRequired();
                entity.Property(item => item.RequestedRole).HasMaxLength(160).IsRequired();
                entity.Property(item => item.QuestionScope).HasMaxLength(40).IsRequired();
                entity.Property(item => item.GateMode).HasMaxLength(40).IsRequired();
                entity.Property(item => item.TargetMembersText).HasMaxLength(1600).IsRequired();
                entity.Property(item => item.RequestedCouncilPhase).HasMaxLength(120).IsRequired();
                entity.Property(item => item.SuggestedResponsesText).HasMaxLength(1600).IsRequired();
                entity.Property(item => item.ResponsePrompt).HasMaxLength(500).IsRequired();
                entity.Property(item => item.PrefillText).HasMaxLength(2000).IsRequired();
                entity.Property(item => item.UserResponse).HasMaxLength(4000).IsRequired();
                entity.Property(item => item.DecisionReason).HasMaxLength(2000).IsRequired();
                entity.Property(item => item.DecisionBy).HasMaxLength(120).IsRequired();
                entity.Property(item => item.ApprovalReuseScope).HasConversion<int>();
                entity.HasIndex(item => new { item.CorrelationId, item.OperationKey, item.RequestedAtUtc });
                entity.HasIndex(item => new { item.OperationKey, item.ParameterFingerprint, item.Status, item.UpdatedAtUtc });
                entity.HasIndex(item => new { item.Status, item.UpdatedAtUtc });
                entity.HasIndex(item => new { item.CouncilRunId, item.Status });
                entity.HasIndex(item => new { item.CouncilRunId, item.Status, item.GateMode });
            });

            modelBuilder.Entity<HumanCouncilParticipantProfile>(entity =>
            {
                entity.ToTable("HumanCouncilParticipantProfiles");
                entity.HasKey(item => item.Id);
                entity.Property(item => item.DisplayName).HasMaxLength(120).IsRequired();
                entity.Property(item => item.RoleName).HasMaxLength(180).IsRequired();
                entity.Property(item => item.Expertise).HasMaxLength(2000).IsRequired();
                entity.Property(item => item.WorkingStyle).HasMaxLength(1200).IsRequired();
                entity.Property(item => item.UpdatedBy).HasMaxLength(120).IsRequired();
            });

            modelBuilder.Entity<HumanCouncilContribution>(entity =>
            {
                entity.ToTable("HumanCouncilContributions");
                entity.HasKey(item => item.Id);
                entity.Property(item => item.HumanDisplayName).HasMaxLength(120).IsRequired();
                entity.Property(item => item.HumanRole).HasMaxLength(180).IsRequired();
                entity.Property(item => item.Content).HasMaxLength(4000).IsRequired();
                entity.Property(item => item.Status).HasMaxLength(40).IsRequired();
                entity.Property(item => item.Evaluation).HasMaxLength(4000).IsRequired();
                entity.Property(item => item.EvaluationVerdict).HasMaxLength(40).IsRequired();
                entity.HasIndex(item => new { item.CouncilRunId, item.Status, item.EarliestCouncilRound });
            });

            modelBuilder.Entity<DeferredDxAiInvocation>(entity =>
            {
                entity.ToTable("DeferredDxAiInvocations");
                entity.HasKey(item => item.Id);
                entity.Property(item => item.CorrelationId).HasMaxLength(180).IsRequired();
                entity.Property(item => item.FunctionName).HasMaxLength(180).IsRequired();
                entity.Property(item => item.ParametersJson).HasMaxLength(64000).IsRequired();
                entity.Property(item => item.ConfirmationSummaryHash).HasMaxLength(180).IsRequired();
                entity.Property(item => item.RequestedBy).HasMaxLength(160).IsRequired();
                entity.Property(item => item.ApplicationVersion).HasMaxLength(80).IsRequired();
                entity.Property(item => item.Status).HasMaxLength(40).IsRequired();
                entity.Property(item => item.ResultStatus).HasMaxLength(80).IsRequired();
                entity.Property(item => item.ResultSummary).HasMaxLength(8000).IsRequired();
                entity.HasIndex(item => item.ApprovalRequestId).IsUnique();
                entity.HasIndex(item => new { item.CouncilRunId, item.Status, item.CreatedAtUtc });
            });

            modelBuilder.Entity<CouncilRuntimeClassConfiguration>(entity =>
            {
                entity.ToTable("CouncilRuntimeClassConfigurations");
                entity.HasKey(item => item.Id);
                entity.Property(item => item.Key).HasMaxLength(240).IsRequired();
                entity.Property(item => item.Namespace).HasMaxLength(240).IsRequired();
                entity.Property(item => item.DisplayName).HasMaxLength(240).IsRequired();
                entity.Property(item => item.Kind).HasMaxLength(80).IsRequired();
                entity.Property(item => item.Description).IsRequired();
                entity.Property(item => item.FieldsJson).IsRequired();
                entity.Property(item => item.InputBindingsJson).IsRequired();
                entity.Property(item => item.RecommendedDxFunctionsJson).IsRequired();
                entity.Property(item => item.SourceReferencesJson).IsRequired();
                entity.HasIndex(item => item.Key).IsUnique();
                entity.HasIndex(item => new { item.Namespace, item.Kind, item.IsEnabled });
            });

            modelBuilder.Entity<ProjectWorkspaceRoot>(entity =>
            {
                entity.ToTable("ProjectWorkspaceRoots");
                entity.HasKey(item => item.Id);
                entity.Property(item => item.Name).HasMaxLength(200).IsRequired();
                entity.Property(item => item.RootPath).HasMaxLength(2048).IsRequired();
                entity.Property(item => item.ScopeKind).HasMaxLength(40).IsRequired();
                entity.Property(item => item.ProjectTypePattern).HasMaxLength(240).IsRequired();
                entity.Property(item => item.SolutionPattern).HasMaxLength(1000).IsRequired();
                entity.Property(item => item.EnvironmentKind).HasMaxLength(80).IsRequired();
                entity.Property(item => item.EnvironmentRootPath).HasMaxLength(2048).IsRequired();
                entity.Property(item => item.BuildArguments).IsRequired();
                entity.Property(item => item.EnvironmentVariablesJson).IsRequired();
                entity.Property(item => item.DefaultSubdirectoriesJson).IsRequired();
                entity.Property(item => item.AccessPolicyJson).IsRequired();
                entity.Property(item => item.ExpectedStructureRegex).IsRequired();
                entity.Property(item => item.LastPermissionStatus).HasMaxLength(80).IsRequired();
                entity.Property(item => item.LastPermissionSummary).HasMaxLength(4000).IsRequired();
                entity.Property(item => item.LastResolutionStatus).HasMaxLength(80).IsRequired();
                entity.HasIndex(item => new { item.ScopeKind, item.ProjectId, item.Priority });
                entity.HasIndex(item => item.RootPath);
                entity.HasOne(item => item.Project).WithMany(project => project.WorkspaceRoots).HasForeignKey(item => item.ProjectId).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<ProjectCompilerInstallation>(entity =>
            {
                entity.ToTable("ProjectCompilerInstallations");
                entity.HasKey(item => item.Id);
                entity.Property(item => item.Name).HasMaxLength(200).IsRequired();
                entity.Property(item => item.Language).HasMaxLength(80).IsRequired();
                entity.Property(item => item.ExecutablePath).HasMaxLength(2048).IsRequired();
                entity.Property(item => item.CompilerHomePath).HasMaxLength(2048).IsRequired();
                entity.Property(item => item.Version).HasMaxLength(160).IsRequired();
                entity.Property(item => item.Architecture).HasMaxLength(80).IsRequired();
                entity.Property(item => item.DiscoverySource).HasMaxLength(80).IsRequired();
                entity.Property(item => item.ToolchainKind).HasMaxLength(40).IsRequired();
                entity.Property(item => item.DetectedPlatform).HasMaxLength(40).IsRequired();
                entity.Property(item => item.ValidationArguments).HasMaxLength(500).IsRequired();
                entity.Property(item => item.EnvironmentVariablesJson).IsRequired();
                entity.Property(item => item.KnowledgeProfileKey).HasMaxLength(96).IsRequired();
                entity.Property(item => item.LastValidationMessage).HasMaxLength(4000).IsRequired();
                entity.HasIndex(item => item.ExecutablePath).IsUnique();
                entity.HasIndex(item => new { item.Language, item.IsDefaultForLanguage, item.IsEnabled });
                entity.HasIndex(item => new { item.KnowledgeProfileKey, item.Version });
            });

            modelBuilder.Entity<LocalGptProjectTrackedFile>(entity =>
            {
                entity.ToTable("LocalGptProjectTrackedFiles");
                entity.HasKey(item => item.Id);
                entity.Property(item => item.StableFileKey).HasMaxLength(128).IsRequired();
                entity.Property(item => item.AbsolutePath).HasMaxLength(2048).IsRequired();
                entity.Property(item => item.ProjectRelativePath).HasMaxLength(2048).IsRequired();
                entity.Property(item => item.WorkspaceRelativePath).HasMaxLength(2048).IsRequired();
                entity.Property(item => item.SolutionPath).HasMaxLength(2048).IsRequired();
                entity.Property(item => item.ProjectFilePath).HasMaxLength(2048).IsRequired();
                entity.Property(item => item.FileName).HasMaxLength(260).IsRequired();
                entity.Property(item => item.Extension).HasMaxLength(40).IsRequired();
                entity.Property(item => item.ContentType).HasMaxLength(120).IsRequired();
                entity.Property(item => item.EncodingName).HasMaxLength(80).IsRequired();
                entity.Property(item => item.FileRole).HasMaxLength(120).IsRequired();
                entity.Property(item => item.StructureRegex).IsRequired();
                entity.Property(item => item.ContentFormatRegex).IsRequired();
                entity.Property(item => item.ContentHash).HasMaxLength(128).IsRequired();
                entity.Property(item => item.LearningStatus).HasMaxLength(32).IsRequired();
                entity.Property(item => item.LearningReviewedHash).HasMaxLength(128).IsRequired();
                entity.Property(item => item.LearningEvidence).IsRequired();
                entity.Property(item => item.LearningBlockReason).IsRequired();
                entity.HasIndex(item => new { item.ProjectId, item.RevisionId, item.ProjectRelativePath }).IsUnique();
                entity.HasIndex(item => new { item.ProjectId, item.RevisionId, item.Exists });
                entity.HasIndex(item => new { item.ProjectId, item.RevisionId, item.LearningStatus });
                entity.HasOne(item => item.Project).WithMany(project => project.TrackedFiles).HasForeignKey(item => item.ProjectId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(item => item.Revision).WithMany(revision => revision.TrackedFiles).HasForeignKey(item => item.RevisionId).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<ProjectBuildVerification>(entity =>
            {
                entity.ToTable("ProjectBuildVerifications");
                entity.HasKey(item => item.Id);
                entity.Property(item => item.Configuration).HasMaxLength(80).IsRequired();
                entity.Property(item => item.TargetFramework).HasMaxLength(160).IsRequired();
                entity.Property(item => item.RuntimeIdentifier).HasMaxLength(80).IsRequired();
                entity.Property(item => item.ExecutablePath).HasMaxLength(2048).IsRequired();
                entity.Property(item => item.Arguments).IsRequired();
                entity.Property(item => item.WorkingDirectory).HasMaxLength(2048).IsRequired();
                entity.Property(item => item.OutputLogPath).HasMaxLength(2048).IsRequired();
                entity.Property(item => item.EvidenceManifestPath).HasMaxLength(2048).IsRequired();
                entity.Property(item => item.OutputHash).HasMaxLength(128).IsRequired();
                entity.Property(item => item.SourceSnapshotHash).HasMaxLength(128).IsRequired();
                entity.Property(item => item.SnapshotArchivePath).HasMaxLength(2048).IsRequired();
                entity.Property(item => item.CouncilReviewSummary).IsRequired();
                entity.Property(item => item.Summary).IsRequired();
                entity.HasIndex(item => new { item.ProjectId, item.RevisionId, item.CompletedAtUtc });
                entity.HasOne(item => item.Project).WithMany(project => project.BuildVerifications).HasForeignKey(item => item.ProjectId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(item => item.Revision).WithMany(revision => revision.BuildVerifications).HasForeignKey(item => item.RevisionId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(item => item.CompilerInstallation).WithMany(installation => installation.BuildVerifications).HasForeignKey(item => item.CompilerInstallationId).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<CouncilPromptStarterConfiguration>(entity =>
            {
                entity.ToTable("CouncilPromptStarterConfigurations");
                entity.HasKey(item => item.Id);
                entity.Property(item => item.Key).HasMaxLength(160).IsRequired();
                entity.Property(item => item.Title).HasMaxLength(240).IsRequired();
                entity.Property(item => item.Summary).HasMaxLength(1000).IsRequired();
                entity.Property(item => item.PromptMessage).IsRequired();
                entity.Property(item => item.TeamKeysJson).IsRequired();
                entity.HasIndex(item => item.Key).IsUnique();
                entity.HasIndex(item => new { item.IsEnabled, item.Title });
            });

            modelBuilder.Entity<LocalizationCatalogRegistration>(entity =>
            {
                entity.ToTable("LocalizationCatalogRegistrations");
                entity.HasKey(item => item.Id);
                entity.Property(item => item.CultureName).HasMaxLength(40).IsRequired();
                entity.Property(item => item.DisplayName).HasMaxLength(240).IsRequired();
                entity.Property(item => item.CatalogPath).HasMaxLength(2048).IsRequired();
                entity.HasIndex(item => item.CultureName).IsUnique();
                entity.HasIndex(item => new { item.IsEnabled, item.DisplayName });
            });

            modelBuilder.Entity<DocumentationBuildRecord>(entity =>
            {
                entity.ToTable("DocumentationBuildRecords");
                entity.HasKey(item => item.Id);
                entity.Property(item => item.Version).HasMaxLength(80).IsRequired();
                entity.Property(item => item.DocumentationMode).HasMaxLength(120).IsRequired();
                entity.Property(item => item.PdfMode).HasMaxLength(120).IsRequired();
                entity.Property(item => item.ToolSource).HasMaxLength(240).IsRequired();
                entity.Property(item => item.OutputRoot).HasMaxLength(2048).IsRequired();
                entity.Property(item => item.Warning).HasMaxLength(4000).IsRequired();
                entity.HasIndex(item => new { item.Version, item.GeneratedAtUtc });
            });

            modelBuilder.Entity<EmbeddedFirmwarePlanRecord>(entity =>
            {
                entity.ToTable("EmbeddedFirmwarePlanRecords");
                entity.HasKey(item => item.Id);
                entity.Property(item => item.PlanKey).HasMaxLength(160).IsRequired();
                entity.Property(item => item.DeviceName).HasMaxLength(240).IsRequired();
                entity.Property(item => item.BoardProfileKey).HasMaxLength(160).IsRequired();
                entity.Property(item => item.Status).HasMaxLength(80).IsRequired();
                entity.Property(item => item.PlanJson).IsRequired();
                entity.HasIndex(item => item.PlanKey).IsUnique();
                entity.HasIndex(item => new { item.ProjectId, item.UpdatedAtUtc });
                entity.HasOne(item => item.Project).WithMany(project => project.EmbeddedFirmwarePlans).HasForeignKey(item => item.ProjectId).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<CouncilGameSessionRecord>(entity =>
            {
                entity.ToTable("CouncilGameSessionRecords");
                entity.HasKey(item => item.Id);
                entity.Property(item => item.SessionKey).HasMaxLength(160).IsRequired();
                entity.Property(item => item.GameKey).HasMaxLength(160).IsRequired();
                entity.Property(item => item.TeamKey).HasMaxLength(160).IsRequired();
                entity.Property(item => item.Status).HasMaxLength(80).IsRequired();
                entity.Property(item => item.SnapshotJson).IsRequired();
                entity.HasIndex(item => item.SessionKey).IsUnique();
                entity.HasIndex(item => new { item.GameKey, item.Status, item.UpdatedAtUtc });
                entity.HasOne(item => item.Conversation).WithMany(conversation => conversation.CouncilGameSessions).HasForeignKey(item => item.ConversationId).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<RemoteControlConnectorDefinition>(entity =>
            {
                entity.ToTable("RemoteControlConnectorDefinitions");
                entity.HasKey(item => item.Id);
                entity.Property(item => item.Key).HasMaxLength(96).IsRequired();
                entity.Property(item => item.DisplayName).HasMaxLength(160).IsRequired();
                entity.Property(item => item.Description).HasMaxLength(2000).IsRequired();
                entity.Property(item => item.UrlTemplate).HasMaxLength(4096).IsRequired();
                entity.Property(item => item.HeadersJson).IsRequired();
                entity.Property(item => item.RequestBodyTemplate).IsRequired();
                entity.Property(item => item.RequestContentType).HasMaxLength(160).IsRequired();
                entity.Property(item => item.ResponseSelector).HasMaxLength(1024).IsRequired();
                entity.Property(item => item.AllowedHostsJson).IsRequired();
                entity.Property(item => item.WebhookToken).HasMaxLength(256).IsRequired();
                entity.Property(item => item.LastStatus).HasMaxLength(256).IsRequired();
                entity.Property(item => item.LastContentType).HasMaxLength(256).IsRequired();
                entity.Property(item => item.LastPayloadPreview).HasMaxLength(2000).IsRequired();
                entity.Property(item => item.LastError).HasMaxLength(1024).IsRequired();
                entity.HasIndex(item => item.Key).IsUnique();
                entity.HasIndex(item => new { item.IsEnabled, item.NetworkEnabled, item.Transport, item.PollIntervalSeconds });
            });

            modelBuilder.Entity<RemoteControlPipelineDefinition>(entity =>
            {
                entity.ToTable("RemoteControlPipelineDefinitions");
                entity.HasKey(item => item.Id);
                entity.Property(item => item.Key).HasMaxLength(96).IsRequired();
                entity.Property(item => item.DisplayName).HasMaxLength(160).IsRequired();
                entity.Property(item => item.Description).HasMaxLength(2000).IsRequired();
                entity.Property(item => item.ConnectorKey).HasMaxLength(96).IsRequired();
                entity.Property(item => item.StepsJson).IsRequired();
                entity.Property(item => item.LastStatus).HasMaxLength(256).IsRequired();
                entity.Property(item => item.LastError).HasMaxLength(1024).IsRequired();
                entity.HasIndex(item => item.Key).IsUnique();
                entity.HasIndex(item => new { item.ConnectorKey, item.IsEnabled, item.Triggers });
            });

            modelBuilder.Entity<RemoteControlExecutionRecord>(entity =>
            {
                entity.ToTable("RemoteControlExecutionRecords");
                entity.HasKey(item => item.Id);
                entity.Property(item => item.ConnectorKey).HasMaxLength(96).IsRequired();
                entity.Property(item => item.PipelineKey).HasMaxLength(96).IsRequired();
                entity.Property(item => item.Summary).HasMaxLength(512).IsRequired();
                entity.Property(item => item.Error).HasMaxLength(1024).IsRequired();
                entity.HasIndex(item => item.StartedAtUtc);
                entity.HasIndex(item => new { item.ConnectorKey, item.StartedAtUtc });
                entity.HasIndex(item => new { item.PipelineKey, item.StartedAtUtc });
            });

            modelBuilder.Entity<UserDxAiFunctionDefinition>(entity =>
            {
                entity.ToTable("UserDxAiFunctionDefinitions");
                entity.HasKey(item => item.Id);
                entity.Property(item => item.FunctionName).HasMaxLength(128).IsRequired();
                entity.Property(item => item.DisplayName).HasMaxLength(200).IsRequired();
                entity.Property(item => item.Purpose).HasMaxLength(2000).IsRequired();
                entity.Property(item => item.SafetyNotes).HasMaxLength(2000).IsRequired();
                entity.Property(item => item.ParameterSchemaJson).IsRequired();
                entity.Property(item => item.PipelineKey).HasMaxLength(96).IsRequired();
                entity.HasIndex(item => item.FunctionName).IsUnique();
                entity.HasIndex(item => new { item.PipelineKey, item.IsEnabled });
            });

            modelBuilder.Entity<RuntimePluginDefinition>(entity =>
            {
                entity.ToTable("RuntimePluginDefinitions");
                entity.HasKey(item => item.Id);
                entity.Property(item => item.Name).HasMaxLength(200).IsRequired();
                entity.Property(item => item.FunctionName).HasMaxLength(120).IsRequired();
                entity.Property(item => item.Purpose).HasMaxLength(2000).IsRequired();
                entity.Property(item => item.SafetyNotes).HasMaxLength(2000).IsRequired();
                entity.Property(item => item.ParameterSchemaJson).IsRequired();
                entity.Property(item => item.SourceCode).IsRequired();
                entity.Property(item => item.PackagePayloadBase64).IsRequired();
                entity.Property(item => item.PackageSignature).HasMaxLength(1024).IsRequired();
                entity.Property(item => item.PackageTrust).HasMaxLength(1024).IsRequired();
                entity.Property(item => item.EntryAssemblyName).HasMaxLength(260).IsRequired();
                entity.Property(item => item.EntryTypeName).HasMaxLength(500).IsRequired();
                entity.Property(item => item.ContentHash).HasMaxLength(128).IsRequired();
                entity.Property(item => item.LastBuildStatus).HasMaxLength(80).IsRequired();
                entity.Property(item => item.LastBuildMessage).HasMaxLength(4000).IsRequired();
                entity.HasIndex(item => item.FunctionName).IsUnique();
                entity.HasIndex(item => new { item.IsEnabled, item.AvailableToAi, item.UpdatedAtUtc });
            });

            modelBuilder.Entity<NativeCommandLogEntry>(entity =>
            {
                entity.ToTable("NativeCommandLogs");
                entity.HasKey(entry => entry.Id);
                entity.Property(entry => entry.FeatureName).HasMaxLength(120).IsRequired();
                entity.Property(entry => entry.RequestedBy).HasMaxLength(120).IsRequired();
                entity.Property(entry => entry.CommandProfile).HasMaxLength(120).IsRequired();
                entity.Property(entry => entry.Executable).HasMaxLength(260).IsRequired();
                entity.Property(entry => entry.Arguments).IsRequired();
                entity.Property(entry => entry.WorkingDirectory).HasMaxLength(1024).IsRequired();
                entity.Property(entry => entry.StdoutPath).HasMaxLength(1024).IsRequired();
                entity.Property(entry => entry.StderrPath).HasMaxLength(1024).IsRequired();
                entity.Property(entry => entry.PolicyDecision).HasMaxLength(80).IsRequired();
                entity.Property(entry => entry.PolicyReason).HasMaxLength(500).IsRequired();
                entity.HasIndex(entry => entry.StartedAtUtc);
                entity.HasIndex(entry => entry.Executable);
                entity.HasIndex(entry => entry.PolicyDecision);
            });
        }
    }
}
