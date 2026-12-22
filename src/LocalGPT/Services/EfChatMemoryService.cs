using DevExpress.AIIntegration.Blazor.Chat;
using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.VisualBasic;
using System.Data;
using System.Net;
using System.ServiceModel.Channels;
using System.Text;
using System.Text.RegularExpressions;

namespace LocalGPT.Services
{
    /// <summary>
    /// Coordinates Entity Framework chat memory behavior for the application, centralizing the workflow, policy, and diagnostics needed by its callers.
    /// </summary>
    /// <param name="dbContextFactory">Local gpt memory database context dependency used by the Entity Framework chat memory workflow to provide the corresponding application capability.</param>
    /// <param name="databaseInitializer">Database initialization service dependency used by the Entity Framework chat memory workflow to provide the corresponding application capability.</param>
    /// <param name="databaseOptions">Database options value supplied to the Entity Framework chat memory operation and used when producing its result.</param>
    /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
    /// <param name="councilText">Council text service dependency used by the Entity Framework chat memory workflow to provide the corresponding application capability.</param>
    /// <param name="messageMapper">Chat memory message mapper dependency used by the Entity Framework chat memory workflow to provide the corresponding application capability.</param>
    /// <param name="sessionContext">Chat session context dependency used by the Entity Framework chat memory workflow to provide the corresponding application capability.</param>
    /// <param name="runtimePolicy">Database-backed runtime-policy service that supplies configurable operational parameters for this component.</param>
    public partial class EfChatMemoryService(
        IDbContextFactory<LocalGptMemoryDbContext> dbContextFactory,
        IDatabaseInitializationService databaseInitializer,
        LocalGptDatabaseOptions databaseOptions,
        ILogger<EfChatMemoryService> logger,
        CouncilTextService councilText,
        IChatMemoryMessageMapper messageMapper,
        IChatSessionContext sessionContext,
        ILocalGptRuntimePolicyDataService runtimePolicy) : IChatMemoryService
    {
        /// <summary>
        /// Stores the synchronization primitive that protects concurrent access to save gate state owned by <see cref="EfChatMemoryService"/>.
        /// </summary>
        private readonly SemaphoreSlim saveGate = new(1, 1);

        /// <summary>
        /// Gets the database path used by this Entity Framework chat memory instance to locate the associated file-system resource.
        /// </summary>
        /// <value>The database path value exposed by <see cref="EfChatMemoryService"/>.</value>
        public string DatabasePath => databaseOptions.DatabasePath;

        /// <summary>
        /// Retrieves conversations as part of the Entity Framework chat memory service workflow, applying the service's runtime policy, state management, and diagnostics as required.
        /// </summary>
        /// <param name="take">Take value supplied to the Entity Framework chat memory operation and used when producing its result.</param>
        /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
        /// <returns>The collection produced by the operation.</returns>
        public async Task<IReadOnlyList<ChatMemoryConversationSummary>> GetConversationsAsync(int take = 50, CancellationToken cancellationToken = default)
        {
            try
            {
                var db = await CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
                await using var configuredDbAsyncDisposal = db.ConfigureAwait(false);
                ArgumentNullException.ThrowIfNull(db);
                return await db.Conversations
                    .AsNoTracking()
                    .OrderByDescending(conversation => conversation.UpdatedAtUtc)
                    .Take(Math.Clamp(take, 1, runtimePolicy.GetJson<ServiceQueryRuntimeParameters>("ServiceQueryRuntimeParametersJson").ConversationListMaximum))
                    .Select(conversation => new ChatMemoryConversationSummary(
                        conversation.Id,
                        conversation.Title,
                        conversation.ProviderName,
                        conversation.CreatedAtUtc,
                        conversation.UpdatedAtUtc,
                        conversation.Messages.Count)
                    {
                        ProjectId = conversation.ProjectId,
                        ProjectVersionId = conversation.ProjectVersionId,
                        ApplicationVersion = conversation.ApplicationVersion
                    })
                    .ToListAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, $"Error in GetConversationsAsync take {take}");
                return new List<ChatMemoryConversationSummary>();
            }
        }

        public async Task<Guid?> FindCouncilConversationIdAsync(string marker, string preferredProvider, CancellationToken cancellationToken = default)
        {
            try
            {
                ArgumentException.ThrowIfNullOrWhiteSpace(marker);
                var db = await CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
                await using var configuredDbAsyncDisposal = db.ConfigureAwait(false);
                return await db.Conversations
                    .Where(conversation => conversation.Messages.Any(message =>
                        message.Role == ChatRole.Assistant.Value && message.Content.Contains(marker)))
                    .OrderByDescending(conversation => conversation.ProviderName == preferredProvider)
                    .ThenByDescending(conversation => conversation.UpdatedAtUtc)
                    .ThenBy(conversation => conversation.Id)
                    .Select(conversation => (Guid?)conversation.Id)
                    .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
            {
                logger.LogError("EfChatMemoryService.FindCouncilConversationIdAsync failed ({FailureType}).", operationFailure.GetType().Name);
                throw;
            }
        }

        /// <summary>
        /// Loads conversation as part of the Entity Framework chat memory service workflow, applying the service's runtime policy, state management, and diagnostics as required.
        /// </summary>
        /// <param name="conversationId">Identifier of the conversation to use for this operation.</param>
        /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
        /// <returns>The chat memory conversation snapshot produced by the operation.</returns>
        public async Task<ChatMemoryConversationSnapshot?> LoadConversationAsync(Guid conversationId, CancellationToken cancellationToken = default)
        {
            try
            {
                var db = await CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
                await using var configuredDbAsyncDisposal = db.ConfigureAwait(false);
                var conversation = await db.Conversations
                    .AsNoTracking()
                    .Include(item => item.Messages)
                    .SingleOrDefaultAsync(item => item.Id == conversationId, cancellationToken).ConfigureAwait(false);

                if (conversation is null)
                    return null;

                var messages = conversation.Messages
                    .OrderBy(message => message.SortOrder)
                    .Select(filter => messageMapper.ToBlazorChatMessage(filter))
                    .ToList();
                ArgumentNullException.ThrowIfNull(messages);
                messages = messageMapper.EnsureVisibleCouncilPrompt(conversation, messages) ?? new List<BlazorChatMessage>();
                ArgumentNullException.ThrowIfNull(messages);
                return new ChatMemoryConversationSnapshot(
                    conversation.Id,
                    conversation.Title,
                    conversation.ProviderName,
                    conversation.CreatedAtUtc,
                    conversation.UpdatedAtUtc,
                    messages)
                {
                    ProjectId = conversation.ProjectId,
                    ProjectVersionId = conversation.ProjectVersionId,
                    ApplicationVersion = conversation.ApplicationVersion
                };
            }
            catch (Exception ex)
            {
                logger.LogError(ex, $"Error in LoadConversationAsync conversationId {conversationId}");
                return null;
            }
        }

        /// <summary>
        /// Persists conversation as part of the Entity Framework chat memory service workflow, applying the service's runtime policy, state management, and diagnostics as required.
        /// </summary>
        /// <param name="providerName">Provider name value supplied to the Entity Framework chat memory operation and used when producing its result.</param>
        /// <param name="messages">Blazor chat message dependency used by the Entity Framework chat memory workflow to provide the corresponding application capability.</param>
        /// <param name="conversationId">Identifier of the conversation to use for this operation.</param>
        /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
        /// <returns>The GUID produced by the operation.</returns>
        public async Task<Guid?> SaveConversationAsync(
            string providerName,
            IReadOnlyList<BlazorChatMessage> messages,
            Guid? conversationId = null,
            CancellationToken cancellationToken = default)
        {
            try
            {
                return await SaveCoreAsync(providerName, messages, conversationId, null, cancellationToken);
            }
            catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
            {
                logger.LogError("EfChatMemoryService.SaveConversationAsync failed ({FailureType}).", operationFailure.GetType().Name);
                throw;
            }
        }

        public Task<Guid?> SaveContinuationAsync(string providerName, IReadOnlyList<BlazorChatMessage> messages,
            ChatMemoryConversationSnapshot source, CancellationToken cancellationToken)
        {
            try
            {
                return SaveCoreAsync(providerName, messages, source.Id, source.UpdatedAtUtc, cancellationToken);
            }
            catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
            {
                logger.LogError("EfChatMemoryService.SaveContinuationAsync failed ({FailureType}).", operationFailure.GetType().Name);
                throw;
            }
        }

        private async Task<Guid?> SaveCoreAsync(string providerName, IReadOnlyList<BlazorChatMessage> messages,
            Guid? conversationId, DateTime? expectedUpdate, CancellationToken cancellationToken)
        {
            await saveGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var completeMessages = messages
                .Where(message => !message.Typing && !string.IsNullOrWhiteSpace(message.Text))
                .ToList();

                if (completeMessages.Count == 0)
                    return conversationId;

                var db = await CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
                await using var configuredDbAsyncDisposal = db.ConfigureAwait(false);
                ArgumentNullException.ThrowIfNull(db);
                var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
                await using var configuredTransactionAsyncDisposal = transaction.ConfigureAwait(false);
                var now = DateTime.UtcNow;
                ChatMemoryConversation conversation;

                var isNewConversation = false;
                if (conversationId is Guid id)
                {
                    conversation = await db.Conversations
                        .SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
                        .ConfigureAwait(false)
                        ?? new ChatMemoryConversation { Id = id, CreatedAtUtc = now };
                    isNewConversation = db.Entry(conversation).State == EntityState.Detached;
                    if (expectedUpdate.HasValue && (isNewConversation || conversation.UpdatedAtUtc != expectedUpdate))
                        return null;
                }
                else
                {
                    conversation = new ChatMemoryConversation { CreatedAtUtc = now };
                    isNewConversation = true;
                }

                conversation.Title = messageMapper.BuildTitle(completeMessages);
                conversation.ProviderName = string.IsNullOrWhiteSpace(providerName) ? "Unknown" : providerName.Trim();
                conversation.ProjectId = sessionContext.ProjectId;
                conversation.ProjectVersionId = sessionContext.ProjectVersionId;
                conversation.ApplicationVersion = sessionContext.ApplicationVersion;
                conversation.UpdatedAtUtc = now;

                // Do not clear a tracked required child collection. With DeleteBehavior.Restrict that severs
                // required relationships before EF can mark the old rows for deletion and causes conceptual-null
                // failures during long Council autosaves. Read feedback without tracking, delete the old rows in
                // one database operation, then insert the replacement snapshot with explicit foreign keys.
                var previousFeedback = await db.Messages
                    .AsNoTracking()
                    .Where(message => message.ConversationId == conversation.Id)
                    .ToDictionaryAsync(
                        message => (message.SortOrder, message.Role, message.Content),
                        message => new
                        {
                            message.IsPositiveFeedback,
                            message.FeedbackComment,
                            message.FeedbackUpdatedAtUtc
                        },
                        cancellationToken)
                    .ConfigureAwait(false);

                if (!isNewConversation)
                {
                    await db.Messages
                        .Where(message => message.ConversationId == conversation.Id)
                        .ExecuteDeleteAsync(cancellationToken)
                        .ConfigureAwait(false);
                }
                else
                {
                    db.Conversations.Add(conversation);
                }

                var index = 0;
                foreach (var message in completeMessages)
                {
                    var sortOrder = index++;
                    var role = messageMapper.ToRoleName(message.Role);
                    var persistedContent = messageMapper.BuildPersistedContent(message);
                    previousFeedback.TryGetValue((sortOrder, role, persistedContent), out var feedback);
                    db.Messages.Add(new ChatMemoryMessage
                    {
                        ConversationId = conversation.Id,
                        SortOrder = sortOrder,
                        Role = role,
                        Content = persistedContent,
                        Thinking = councilText.ExtractThinking(message.Text, logger),
                        IsPositiveFeedback = feedback?.IsPositiveFeedback,
                        FeedbackComment = feedback?.FeedbackComment ?? string.Empty,
                        FeedbackUpdatedAtUtc = feedback?.FeedbackUpdatedAtUtc,
                        CreatedAtUtc = now
                    });
                }

                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
                sessionContext.SetConversation(conversation.Id);
                logger.LogInformation("Saved chat memory conversation {ConversationId} with {MessageCount} messages.", conversation.Id, completeMessages.Count);
                return conversation.Id;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Could not save the conversation for provider {ProviderName}; conversation {ConversationId}.", providerName, conversationId);
                return null;
            }
            finally
            {
                saveGate.Release();
            }
        }


        /// <summary>
        /// Retrieves message feedback as part of the Entity Framework chat memory service workflow, applying the service's runtime policy, state management, and diagnostics as required.
        /// </summary>
        /// <param name="conversationId">Identifier of the conversation to use for this operation.</param>
        /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
        /// <returns>The collection produced by the operation.</returns>
        public async Task<IReadOnlyList<ChatMessageFeedbackSnapshot>> GetMessageFeedbackAsync(
            Guid conversationId,
            CancellationToken cancellationToken = default)
        {
            try
            {
                var db = await CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
                await using var configuredDbAsyncDisposal = db.ConfigureAwait(false);
                ArgumentNullException.ThrowIfNull(db);
                var values = await db.Messages
                    .AsNoTracking()
                    .Where(message => message.ConversationId == conversationId && message.Role == "assistant")
                    .OrderBy(message => message.SortOrder)
                    .Select(message => new
                    {
                        message.Id,
                        message.ConversationId,
                        message.SortOrder,
                        message.Role,
                        message.Content,
                        message.IsPositiveFeedback,
                        message.FeedbackComment,
                        message.FeedbackUpdatedAtUtc
                    })
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);

                return values.Select(message => new ChatMessageFeedbackSnapshot(
                    message.Id,
                    message.ConversationId,
                    message.SortOrder,
                    message.Role,
                    councilText.TrimForDisplay(message.Content, 180, logger),
                    message.IsPositiveFeedback,
                    message.FeedbackComment,
                    message.FeedbackUpdatedAtUtc)).ToList();
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Could not load feedback metadata for conversation {ConversationId}.", conversationId);
                return [];
            }
        }

        /// <summary>
        /// Performs record message feedback as part of the Entity Framework chat memory service workflow, applying the service's runtime policy, state management, and diagnostics as required.
        /// </summary>
        /// <param name="conversationId">Identifier of the conversation to use for this operation.</param>
        /// <param name="sortOrder">Sort order value supplied to the Entity Framework chat memory operation and used when producing its result.</param>
        /// <param name="isPositive">Is positive value supplied to the Entity Framework chat memory operation and used when producing its result.</param>
        /// <param name="comment">Comment value supplied to the Entity Framework chat memory operation and used when producing its result.</param>
        /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
        /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
        public async Task<bool> RecordMessageFeedbackAsync(
            Guid conversationId,
            int sortOrder,
            bool? isPositive,
            string? comment,
            CancellationToken cancellationToken = default)
        {
            try
            {
                var db = await CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
                await using var configuredDbAsyncDisposal = db.ConfigureAwait(false);
                ArgumentNullException.ThrowIfNull(db);
                var message = await db.Messages.SingleOrDefaultAsync(
                    item => item.ConversationId == conversationId && item.SortOrder == sortOrder,
                    cancellationToken).ConfigureAwait(false);
                if (message is null || !string.Equals(message.Role, "assistant", StringComparison.OrdinalIgnoreCase))
                    return false;

                message.IsPositiveFeedback = isPositive;
                message.FeedbackComment = string.IsNullOrWhiteSpace(comment)
                    ? string.Empty
                    : comment.Trim()[..Math.Min(comment.Trim().Length, 4000)];
                message.FeedbackUpdatedAtUtc = DateTime.UtcNow;
                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                logger.LogInformation(
                    "Recorded chat feedback for conversation {ConversationId}, message order {SortOrder}; positive={IsPositive}.",
                    conversationId,
                    sortOrder,
                    isPositive);
                return true;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Could not record feedback for conversation {ConversationId}, message order {SortOrder}.", conversationId, sortOrder);
                return false;
            }
        }

        /// <summary>
        /// Retrieves recent thoughts as part of the Entity Framework chat memory service workflow, applying the service's runtime policy, state management, and diagnostics as required.
        /// </summary>
        /// <param name="take">Take value supplied to the Entity Framework chat memory operation and used when producing its result.</param>
        /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
        /// <returns>The collection produced by the operation.</returns>
        public async Task<IReadOnlyList<ChatMemoryThought>> GetRecentThoughtsAsync(int take = 12, CancellationToken cancellationToken = default)
        {
            try
            {
                var db = await CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
                await using var configuredDbAsyncDisposal = db.ConfigureAwait(false);
                ArgumentNullException.ThrowIfNull(db);
                return await db.Messages
                    .AsNoTracking()
                    .Where(message => message.Thinking != null && message.Thinking != string.Empty)
                    .OrderByDescending(message => message.CreatedAtUtc)
                    .Take(Math.Clamp(take, 1, runtimePolicy.GetJson<ServiceQueryRuntimeParameters>("ServiceQueryRuntimeParametersJson").ConversationMessageMaximum))
                    .Select(message => new ChatMemoryThought(
                        message.ConversationId,
                        message.Conversation.Title,
                        message.CreatedAtUtc,
                        message.Thinking!))
                    .ToListAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, $"Error in GetRecentThoughtsAsync take {take}");
                return new List<ChatMemoryThought>();
            }
        }

        /// <summary>
        /// Builds memory briefing as part of the Entity Framework chat memory service workflow, applying the service's runtime policy, state management, and diagnostics as required.
        /// </summary>
        /// <param name="conversationTake">Conversation take value supplied to the Entity Framework chat memory operation and used when producing its result.</param>
        /// <param name="thoughtTake">Thought take value supplied to the Entity Framework chat memory operation and used when producing its result.</param>
        /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
        /// <returns>The string produced by the operation.</returns>
        public async Task<string> BuildMemoryBriefingAsync(int conversationTake = 5, int thoughtTake = 5, CancellationToken cancellationToken = default)
        {
            try
            {
                var conversations = await GetConversationsAsync(conversationTake, cancellationToken).ConfigureAwait(false);
                var thoughts = await GetRecentThoughtsAsync(thoughtTake, cancellationToken).ConfigureAwait(false);

                if (conversations.Count == 0 && thoughts.Count == 0)
                    return string.Empty;

                var builder = new StringBuilder();
                if (conversations.Count > 0)
                {
                    builder.AppendLine("Recent conversations:");
                    foreach (var conversation in conversations)
                    {
                        builder.AppendLine($"- {conversation.Title} ({conversation.ProviderName}, {conversation.MessageCount} messages, updated {conversation.UpdatedAtUtc:u})");
                    }
                }

                if (thoughts.Count > 0)
                {
                    builder.AppendLine("Former model thoughts:");
                    foreach (var thought in thoughts)
                    {
                        builder.AppendLine($"- {thought.ConversationTitle}: {councilText.TrimForPrompt(thought.Thinking, 500, logger)}");
                    }
                }

                return builder.ToString().Trim();
            }
            catch (Exception ex)
            {
                logger.LogError(ex,$"Error in BuildMemoryBriefingAsync conversationTake {conversationTake} thoughtTake {thoughtTake}");
                return string.Empty;
            }
            
        }
        //Todo get rid of it centralize
        /// <summary>
        /// Creates database context as part of the Entity Framework chat memory service workflow, applying the service's runtime policy, state management, and diagnostics as required.
        /// </summary>
        /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
        /// <returns>The LocalGPT memory database context produced by the operation.</returns>
        private async Task<LocalGptMemoryDbContext> CreateDbContextAsync(CancellationToken cancellationToken)
        {
            try
            {
                await databaseInitializer.InitializeAsync(cancellationToken).ConfigureAwait(false);
                return await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Could not create the LocalGPT database context.");
                throw new InvalidOperationException("LocalGPT could not initialize its database context.", ex);
            }
        }
    }
}
