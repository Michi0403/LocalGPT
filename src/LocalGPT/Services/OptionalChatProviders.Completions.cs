using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;

namespace LocalGPT.Services;

/// <summary>Reads a single Chat Completions choice before handing any calls to the existing policy engine.</summary>
public sealed partial class OptionalChatProviders
{
    /// <summary>Private per-stream buffers for interleaved calls.</summary>
    private sealed class CallParts
    {
        internal string? Id;
        internal string? Name;
        internal readonly StringBuilder Arguments = new();
    }

    /// <summary>Keep protocol continuation data inside this turn. Never render reasoning or partial tool arguments.</summary>
    /// <param name="stream">Bounded lifetime stream from the registered provider.</param>
    /// <param name="turn">Conversation to extend after terminal validation.</param>
    /// <param name="token">Cancels reading and discards pending calls.</param>
    /// <returns>Visible assistant text in arrival order.</returns>
    internal async IAsyncEnumerable<string> ReadCompletionsAsync(Stream stream, Turn turn,
        [EnumeratorCancellation] CancellationToken token)
    {
        var complete = false;
        try
        {
            var pending = new SortedDictionary<int, CallParts>();
            var text = new StringBuilder();
            var continuation = new StringBuilder();
            string? finish = null;
            long length = 0;
            await foreach (var item in SseParser.Create(stream).EnumerateAsync(token).ConfigureAwait(false))
            {
                if ((length += item.Data.Length) > 16 * 1024 * 1024) throw new InvalidDataException("Response limit exceeded.");
                if (item.Data == "[DONE]")
                {
                    token.ThrowIfCancellationRequested();
                    if (finish != (pending.Count == 0 ? "stop" : "tool_calls"))
                        throw new InvalidDataException("Incomplete provider turn. Check the output limit.");
                    if (pending.Count > 0)
                    {
                        var calls = new List<NativeCall>();
                        var history = new List<object>();
                        var ids = new HashSet<string>(StringComparer.Ordinal);
                        foreach (var (index, call) in pending)
                        {
                            var arguments = call.Arguments.ToString();
                            using var args = JsonDocument.Parse(arguments);
                            var request = ParseCall(call.Id, call.Name, args.RootElement);
                            if (index != calls.Count || !ids.Add(request.Id)) throw new InvalidDataException("Inconsistent tool sequence.");
                            calls.Add(request);
                            history.Add(new { id = request.Id, type = "function", function = new { name = call.Name, arguments } });
                        }
                        var message = new Dictionary<string, object> { ["role"] = "assistant", ["tool_calls"] = history,
                            ["content"] = text.ToString() };
                        if (continuation.Length > 0) message["reasoning_content"] = continuation.ToString();
                        turn.Input.Add(message);
                        turn.Calls.AddRange(calls);
                    }
                    complete = true;
                    yield break;
                }
                using var doc = JsonDocument.Parse(item.Data);
                if (doc.RootElement.TryGetProperty("error", out _)) throw new InvalidDataException("Provider stream failed.");
                var choices = doc.RootElement.GetProperty("choices");
                if (choices.GetArrayLength() == 0) continue;
                if (finish is not null || choices.GetArrayLength() != 1 || choices[0].GetProperty("index").GetInt32() != 0)
                    throw new InvalidDataException("Unexpected response choice.");
                var choice = choices[0];
                if (choice.TryGetProperty("finish_reason", out var ending)) finish = ending.GetString();
                if (!choice.TryGetProperty("delta", out var delta) || delta.ValueKind == JsonValueKind.Null) continue;
                if (delta.TryGetProperty("reasoning_content", out var reasoning)) continuation.Append(reasoning.GetString());
                if (delta.TryGetProperty("content", out var content) && content.ValueKind != JsonValueKind.Null)
                {
                    if (content.ValueKind == JsonValueKind.Array)
                    {
                        // Mistral streams mixed blocks. Only explicit text blocks belong in chat and tool history.
                        foreach (var block in content.EnumerateArray())
                        {
                            if (!block.GetProperty("type").ValueEquals("text")) continue;
                            if (block.GetProperty("text").GetString() is not { Length: > 0 } visible) continue;
                            text.Append(visible);
                            yield return visible;
                        }
                    }
                    else if (content.GetString() is { Length: > 0 } fragment)
                    {
                        text.Append(fragment);
                        yield return fragment;
                    }
                }
                if (!delta.TryGetProperty("tool_calls", out var parts) || parts.ValueKind == JsonValueKind.Null) continue;
                foreach (var part in parts.EnumerateArray())
                {
                    var index = part.GetProperty("index").GetInt32();
                    if (index is < 0 or >= 64) throw new InvalidDataException("Invalid tool index.");
                    if (!pending.TryGetValue(index, out var call)) pending[index] = call = new();
                    if (part.TryGetProperty("id", out var id) && id.GetString() is { Length: > 0 } key)
                    {
                        if (call.Id is not null && call.Id != key) throw new InvalidDataException("Changed tool identity.");
                        call.Id = key;
                    }
                    var function = part.GetProperty("function");
                    if (function.TryGetProperty("name", out var name) && name.GetString() is { Length: > 0 } value)
                    {
                        if (call.Name is not null && call.Name != value) throw new InvalidDataException("Changed tool name.");
                        call.Name = value;
                    }
                    if (function.TryGetProperty("arguments", out var arguments)) call.Arguments.Append(arguments.GetString());
                }
            }
            throw new EndOfStreamException("Provider stream ended without confirmation.");
        }
        finally
        {
            logger.LogDebug("Chat Completions stream closed. Terminal success {Complete}.", complete);
        }
    }
}
