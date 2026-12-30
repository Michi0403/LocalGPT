using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using LocalGPT.BusinessObjects;

namespace LocalGPT.Services;

/// <summary>Translates authenticated Responses and Messages events without executing model-supplied operations.</summary>
public sealed partial class OptionalChatProviders
{
    /// <summary>A completed native function call with a provider correlation ID.</summary>
    /// <param name="Id">Opaque ID for the subsequent tool result.</param>
    /// <param name="Call">Name and parsed argument object for LocalGPT's registry.</param>
    internal sealed record NativeCall(string Id, OllamaToolCall Call);

    /// <summary>One turn's wire history and completed requests. Only this invocation owns these lists.</summary>
    internal sealed class Turn
    {
        internal List<object> Input { get; } = [];
        internal List<NativeCall> Calls { get; } = [];
        internal string System { get; init; } = "";
        internal OllamaThinkingChoice? Effort { get; init; }
    }

    /// <summary>Streams one model turn. Tool calls are published only after the terminal success event.</summary>
    /// <param name="route">Exact enabled model and endpoint.</param>
    /// <param name="turn">Per-invocation history and completed requests.</param>
    /// <param name="tools">Only functions permitted by this session.</param>
    /// <param name="maximum">Optional output token limit.</param>
    /// <param name="consent">Council transport check performed before each request.</param>
    /// <param name="token">Per-request deadline and caller cancellation.</param>
    /// <returns>Assistant text deltas. Premature stream end raises an error.</returns>
    internal async IAsyncEnumerable<string> StreamAsync(ProviderModelReference route, Turn turn,
        IReadOnlyList<OllamaToolDefinition> tools, int? maximum, CouncilContextDelivery? consent,
        [EnumeratorCancellation] CancellationToken token)
    {
        var complete = false;
        try
        {
            var provider = catalog.All.Single(p => p.Kind == route.ProviderKind);
            var active = Enabled.SingleOrDefault(item => item.ProviderKind == route.ProviderKind &&
                item.Endpoint == route.Endpoint && item.ModelName == route.ModelName)
                ?? throw new InvalidOperationException("The selected cloud model is no longer enabled. Review Install.");
            var claude = provider.Kind == ProviderModelKinds.Claude;
            var payload = new Dictionary<string, object> { ["model"] = route.ModelName, ["stream"] = true };
            if (provider.Compatible)
            {
                var history = new List<object>();
                if (turn.System.Length > 0) history.Add(new { role = "system", content = turn.System });
                history.AddRange(turn.Input);
                payload["messages"] = history;
                if (maximum is > 0) payload["max_tokens"] = maximum.Value;
                if (tools.Count > 0) payload["tools"] = tools.Select(t => new { type = "function",
                    function = new { name = t.Function.Name, description = t.Function.Description, parameters = t.Function.Parameters } }).ToArray();
            }
            else if (claude)
            {
                payload["system"] = turn.System;
                payload["messages"] = turn.Input;
                payload["max_tokens"] = maximum ?? 2048;
                if (tools.Count > 0) payload["tools"] = tools.Select(t => new { name = t.Function.Name,
                    description = t.Function.Description, input_schema = t.Function.Parameters }).ToArray();
            }
            else
            {
                payload["input"] = turn.Input;
                payload["instructions"] = turn.System;
                payload["store"] = false;
                payload["include"] = new[] { "reasoning.encrypted_content" };
                if (maximum is > 0) payload["max_output_tokens"] = maximum.Value;
                if (tools.Count > 0) payload["tools"] = tools.Select(t => new { type = "function", name = t.Function.Name,
                    description = t.Function.Description, parameters = t.Function.Parameters, strict = false }).ToArray();
            }

            ApplyReasoning(active, turn.Effort, payload);
            var resource = provider.Compatible ? "/chat/completions" : claude ? "/messages" : "/responses";
            using var request = new HttpRequestMessage(HttpMethod.Post, provider.Endpoint + resource)
            {
                Content = JsonContent.Create(payload)
            };
            await AuthorizeAsync(request, provider, "", token).ConfigureAwait(false);
            using var client = clients.CreateClient("OptionalChatProviders");
            if (consent is not null) await consent.EnsureConsentAsync(token).ConfigureAwait(false);
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                throw new InvalidOperationException(provider.Plan && (int)response.StatusCode == 429
                    ? "Manage usage in ChatGPT settings. No API billing fallback."
                    : $"Provider returned HTTP {(int)response.StatusCode}. Check account permissions and model access.");
            await using var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
            var events = provider.Compatible ? ReadCompletionsAsync(stream, turn, token) : ReadEventsAsync(stream, claude, turn, token);
            await foreach (var text in events.ConfigureAwait(false))
                yield return text;
            complete = true;
        }
        finally
        {
            logger.LogDebug("Optional chat transport closed. Completed {Completed}.", complete);
        }
    }

    /// <summary>Apply a verified route's reasoning preference in the provider's own wire format.</summary>
    /// <param name="active">Current account registration, resolved from the protected store.</param>
    /// <param name="requested">Explicit session, benchmark or approved Council preference.</param>
    /// <param name="payload">This request only. Leave unrelated provider fields untouched.</param>
    internal void ApplyReasoning(ProviderModelReference active, OllamaThinkingChoice? requested, Dictionary<string, object> payload)
    {
        try
        {
            if (active.ProviderKind == "groq" && active.ModelName is "qwen/qwen3.8-27b" or "meta-models/muse-spark-open")
                payload["reasoning_format"] = "hidden";
            var effort = requested ?? DefaultFor(active);
            if (effort is null) return;
            if (!active.ThinkingChoices.Contains(effort))
                throw new ArgumentException("The selected reasoning setting is no longer available. Refresh model support.");
            switch (active.ProviderKind)
            {
                case "qwen" when effort.Enabled.HasValue:
                    payload["enable_thinking"] = effort.Enabled.Value;
                    break;
                case "deepseek" when effort.Level is not null:
                    payload["thinking"] = new { type = "enabled" };
                    payload["reasoning_effort"] = effort.Level;
                    break;
                case ProviderModelKinds.Claude when effort.Level is not null:
                    payload["output_config"] = new { effort = effort.Level };
                    break;
                case "groq" or "mistral" when effort.Level is not null:
                    payload["reasoning_effort"] = effort.Level;
                    break;
                case "openrouter" or ProviderModelKinds.ChatGptPlan when effort.Level is not null:
                    payload["reasoning"] = new { effort = effort.Level };
                    break;
                default:
                    throw new ArgumentException("This provider cannot apply that reasoning setting.");
            }
        }
        catch (ArgumentException)
        {
            logger.LogWarning("Unsupported reasoning selection rejected before dispatch.");
            throw;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError("Reasoning configuration failed ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Decodes streamed responses and preserves provider-native call IDs across tool turns.</summary>
    /// <param name="stream">Event stream owned by the caller.</param>
    /// <param name="claude">Whether Anthropic block events are expected.</param>
    /// <param name="turn">Receives continuation history only on successful completion.</param>
    /// <param name="token">Stops reading immediately.</param>
    /// <returns>Text in wire order, never partial function arguments.</returns>
    internal async IAsyncEnumerable<string> ReadEventsAsync(Stream stream, bool claude, Turn turn,
        [EnumeratorCancellation] CancellationToken token)
    {
        var complete = false;
        try
        {
            var calls = new List<NativeCall>();
            var blocks = new List<object>();
            var buffer = new StringBuilder();
            string? block = null, name = null, id = null, reason = null;
            var size = 0L;
            await foreach (var item in SseParser.Create(stream).EnumerateAsync(token).ConfigureAwait(false))
            {
                if ((size += item.Data.Length) > 16 * 1024 * 1024 || item.Data == "[DONE]") throw new InvalidDataException("Stream exceeded its limit or ended early.");
                using var document = JsonDocument.Parse(item.Data);
                var evt = document.RootElement;
                var type = evt.GetProperty("type").GetString();
                if (type is "error" or "response.failed" or "response.incomplete")
                    throw new InvalidOperationException(claude ? "Claude could not complete this reply." : "ChatGPT could not complete this reply. Check Manage usage and model access.");
                if (!claude)
                {
                    if (type is "response.output_text.delta" or "response.refusal.delta")
                        yield return evt.GetProperty("delta").GetString() ?? "";
                    if (type != "response.completed") continue;
                    var result = evt.GetProperty("response");
                    if (result.GetProperty("status").GetString() != "completed") throw new InvalidDataException();
                    foreach (var output in result.GetProperty("output").EnumerateArray())
                    {
                        var kind = output.GetProperty("type").GetString();
                        if (kind == "function_call")
                        {
                            using var args = JsonDocument.Parse(output.GetProperty("arguments").GetString()!);
                            calls.Add(ParseCall(output.GetProperty("call_id").GetString(), output.GetProperty("name").GetString(), args.RootElement));
                        }
                        if (kind is "message" or "function_call" or "reasoning") blocks.Add(output.Clone());
                    }
                    if (calls.Count > 0) turn.Input.AddRange(blocks);
                }
                else
                {
                    if (type == "content_block_start")
                    {
                        if (block is not null || evt.GetProperty("index").GetInt32() != blocks.Count) throw new InvalidDataException();
                        var part = evt.GetProperty("content_block");
                        block = part.GetProperty("type").GetString();
                        if (block is not ("text" or "tool_use")) throw new NotSupportedException("Unsupported Claude content block.");
                        buffer.Clear();
                        if (block == "tool_use")
                        {
                            name = part.GetProperty("name").GetString();
                            id = part.GetProperty("id").GetString();
                        }
                    }
                    if (type == "content_block_delta")
                    {
                        if (block is null || evt.GetProperty("index").GetInt32() != blocks.Count) throw new InvalidDataException();
                        var delta = evt.GetProperty("delta");
                        var fragment = delta.GetProperty(block == "text" ? "text" : "partial_json").GetString() ?? "";
                        buffer.Append(fragment);
                        if (block == "text") yield return fragment;
                    }
                    if (type == "content_block_stop")
                    {
                        if (block is null || evt.GetProperty("index").GetInt32() != blocks.Count) throw new InvalidDataException();
                        if (block == "text") blocks.Add(new { type = "text", text = buffer.ToString() });
                        else
                        {
                            using var args = JsonDocument.Parse(buffer.Length == 0 ? "{}" : buffer.ToString());
                            var call = ParseCall(id, name, args.RootElement);
                            calls.Add(call);
                            blocks.Add(new { type = "tool_use", id, name, input = call.Call.Function.Arguments });
                        }
                        block = null;
                    }
                    if (type == "message_delta") reason = evt.GetProperty("delta").GetProperty("stop_reason").GetString();
                    if (type != "message_stop") continue;
                    if (block is not null || (calls.Count > 0 ? reason != "tool_use" : reason is not ("end_turn" or "stop_sequence")))
                        throw new InvalidDataException("Claude did not finish the requested turn.");
                    if (calls.Count > 0) turn.Input.Add(new { role = "assistant", content = blocks });
                }

                if (calls.Select(call => call.Id).Distinct(StringComparer.Ordinal).Count() != calls.Count) throw new InvalidDataException("Duplicate tool request.");
                turn.Calls.AddRange(calls);
                complete = true;
                yield break;
            }
            throw new EndOfStreamException("Provider stream ended without a completed response.");
        }
        finally
        {
            logger.LogDebug("Provider event stream closed. Terminal success {Complete}.", complete);
        }
    }

    /// <summary>Rejects missing IDs and non-object arguments before any tool is called.</summary>
    /// <param name="id">Provider call ID.</param>
    /// <param name="name">Name returned by the provider.</param>
    /// <param name="args">Parsed provider arguments.</param>
    /// <returns>An immutable correlation plus owned argument data.</returns>
    private NativeCall ParseCall(string? id, string? name, JsonElement args)
    {
        try
        {
            if (id is not { Length: > 0 and <= 256 } || name is not { Length: > 0 and <= 128 } || args.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("Malformed tool request.");
            return new(id, new() { Function = new() { Name = name, Arguments = args.Clone() } });
        }
        catch (Exception exception)
        {
            logger.LogWarning("Rejected provider tool call ({Type}).", exception.GetType().Name);
            throw;
        }
    }
}
