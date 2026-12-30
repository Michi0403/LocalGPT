using LocalGPT.BusinessObjects;
using Microsoft.Extensions.AI;
using System.Runtime.CompilerServices;
using System.Text;

namespace LocalGPT.Services;

/// <summary>Shares the existing DX function policy, tool budgets and registry with non-Ollama transports.</summary>
public sealed partial class OllamaThinkingChatClient
{
    /// <summary>A separate Microsoft.Extensions.AI client. The enclosing instance supplies only the existing LocalGPT tool workflow.</summary>
    /// <param name="providers">Authenticated, fixed-endpoint provider transport.</param>
    /// <param name="route">Exact user-enabled model.</param>
    /// <param name="policy">LocalGPT chat and Council policy owner.</param>
    /// <param name="diagnosticLogger">Owning session logger.</param>
    internal sealed class OptionalClient(OptionalChatProviders providers, ProviderModelReference route,
        OllamaThinkingChatClient policy, ILogger diagnosticLogger) : IChatClient
    {
        /// <inheritdoc />
        public object? GetService(Type serviceType, object? serviceKey = null)
        {
            try
            {
                return serviceKey is null && serviceType.IsInstanceOfType(this) ? this : null;
            }
            catch (Exception exception)
            {
                diagnosticLogger.LogWarning("Optional client service lookup failed ({Type}).", exception.GetType().Name);
                throw;
            }
        }

        /// <inheritdoc />
        public void Dispose()
        {
            try { policy.http.Dispose(); }
            catch (Exception exception)
            {
                diagnosticLogger.LogWarning("Optional client cleanup failed ({Type}).", exception.GetType().Name);
                throw;
            }
        }

        /// <inheritdoc />
        public async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            try
            {
                var response = new StringBuilder();
                await foreach (var update in GetStreamingResponseAsync(messages, options, cancellationToken).ConfigureAwait(false))
                    response.Append(update.Text);
                return new ChatResponse(new ChatMessage(ChatRole.Assistant, response.ToString()));
            }
            catch (OperationCanceledException) { diagnosticLogger.LogDebug("Optional chat cancelled."); throw; }
            catch (Exception exception)
            {
                diagnosticLogger.LogWarning("Optional chat failed ({Type}).", exception.GetType().Name);
                throw;
            }
        }

        /// <inheritdoc />
        public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages,
            ChatOptions? options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            var completed = false;
            try
            {
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                deadline.CancelAfter(policy.http.Timeout);
                var token = deadline.Token;
                var session = policy.sessionContext?.Snapshot();
                var (roundLimit, callLimit) = await policy.ReadToolLimitsAsync(session?.ConversationId, token).ConfigureAwait(false);
                var history = messages.ToArray();
                if (history.Any(m => m.Contents.Any(c => c is not TextContent)))
                    throw new NotSupportedException("Choose a text-only conversation for this provider.");
                var turn = new OptionalChatProviders.Turn
                {
                    Effort = options?.AdditionalProperties?.TryGetValue(OllamaThinkingChoice.Option, out var selection) == true
                        ? selection as OllamaThinkingChoice : null,
                    System = string.Join("\n", history.Where(m => m.Role == ChatRole.System).Select(m => m.Text))
                };
                foreach (var message in history.Where(m => m.Role != ChatRole.System))
                {
                    if (message.Role != ChatRole.User && message.Role != ChatRole.Assistant)
                        throw new NotSupportedException("Unpaired provider tool history.");
                    if (!string.IsNullOrWhiteSpace(message.Text))
                        turn.Input.Add(new { role = message.Role.Value, content = message.Text });
                }
                var claude = route.ProviderKind == ProviderModelKinds.Claude;
                var seen = new HashSet<string>(StringComparer.Ordinal);
                long calls = 0;
                for (long round = 0; ; round++)
                {
                    token.ThrowIfCancellationRequested();
                    var tools = await policy.BuildAutomaticToolsAsync(token).ConfigureAwait(false) ?? [];
                    if (tools.Count > 64)
                        tools = policy.GetDiscoveryBrokerTools(tools) ?? tools.Take(64).ToList();
                    turn.Calls.Clear();
                    await foreach (var text in providers.StreamAsync(route, turn, tools, options?.MaxOutputTokens,
                        policy.contextDelivery, token).ConfigureAwait(false))
                        yield return new ChatResponseUpdate(ChatRole.Assistant, text);
                    if (turn.Calls.Count == 0) { completed = true; yield break; }

                    if (turn.Calls.Any(item => !seen.Add(item.Id) || !tools.Any(t => t.Function.Name == item.Call.Function.Name)))
                        throw new InvalidOperationException("The provider requested a repeated or unavailable function.");
                    if (policy.CheckToolBudget(round, calls, turn.Calls.Count, roundLimit, callLimit) is { } stop)
                        throw new InvalidOperationException(stop);
                    calls += turn.Calls.Count;
                    var requests = turn.Calls.Select(item => item.Call).ToList();
                    foreach (var call in requests)
                        yield return new ChatResponseUpdate(ChatRole.Assistant, policy.BuildOllamaFunctionCallTrace(call));
                    var results = new List<OllamaChatMessage>();
                    var traces = await policy.AppendAutomaticToolResultsAsync(results, requests, session, token, route.ProviderName).ConfigureAwait(false);
                    if (results.Count != requests.Count) throw new InvalidDataException("Missing registry response.");
                    var content = new List<object>();
                    for (var i = 0; i < results.Count; i++)
                    {
                        var id = turn.Calls[i].Id;
                        if (claude) content.Add(new { type = "tool_result", tool_use_id = id, content = results[i].Content });
                        else if (route.ProviderKind != ProviderModelKinds.ChatGptPlan)
                            turn.Input.Add(new { role = "tool", tool_call_id = id, content = results[i].Content });
                        else turn.Input.Add(new { type = "function_call_output", call_id = id, output = results[i].Content });
                    }
                    if (claude) turn.Input.Add(new { role = "user", content });
                    foreach (var trace in traces) yield return new ChatResponseUpdate(ChatRole.Assistant, trace);
                }
            }
            finally
            {
                diagnosticLogger.LogDebug("Optional chat session ended. Completed {Completed}.", completed);
            }
        }
    }
}
