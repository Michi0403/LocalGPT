using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;

namespace LocalGPT.Services;

internal sealed record McpTool(string Name, string Schema);
internal sealed record McpPair(string Alias, string Endpoint, string? ProtectedToken, string Revision, McpTool[] Tools);
internal sealed record McpInvocation(McpPair Pair, McpTool Tool, JsonElement Arguments);

internal sealed class McpProtocol
{
    internal JsonSerializerOptions Strict { get; } = new() { AllowDuplicateProperties = false, MaxDepth = 28 };
    internal bool ValidName(string? name) => name is { Length: > 0 and <= 128 }
        && name.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.');
}

internal sealed class McpClientService(SourceHttp http, OnlineSources sources, IDataProtectionProvider protection)
{
    private readonly McpProtocol rules = new();
    internal const string DevExpress = "https://api.devexpress.com/mcp/docs";
    // Bind queued decisions to the saved endpoint, token, tool selection and schemas as well as the pairing nonce.
    private string Revision(McpPair item) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(item)));
    internal McpPair[] Pairs() => sources.Read().Servers.Select(p => p with { Revision = Revision(p) }).ToArray();

    private IDataProtector Protector(string endpoint) => protection.CreateProtector("LocalGPT.McpClients.1", endpoint);

    internal async Task<McpPair> InspectAsync(string alias, string url, string bearer, CancellationToken token)
    {
        if (!rules.ValidName(alias) || alias.Length > 48 || bearer.Length > 4096 || bearer.Any(c => c <= 32 || c >= 127))
            throw new InvalidDataException();
        var uri = http.Endpoint(url.Trim(), true);
        if (uri.Scheme != "https" && bearer.Length > 0) throw new InvalidDataException();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(25));
        var session = new McpSession(http, uri, bearer, rules);
        var tools = await session.DiscoverAsync(limit.Token);
        return new(alias, uri.AbsoluteUri, bearer.Length == 0 ? null : Protector(uri.AbsoluteUri).Protect(bearer),
            Convert.ToHexString(RandomNumberGenerator.GetBytes(32)), tools);
    }

    internal void Pair(McpPair review, IReadOnlySet<string> allowed)
    {
        var tools = review.Tools.Where(t => allowed.Contains(t.Name)).ToArray();
        if (tools.Length == 0 || tools.Length != allowed.Count) throw new InvalidDataException();
        sources.Update(s =>
        {
            if (s.Servers.Any(p => string.Equals(p.Alias, review.Alias, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("Remove the old pairing first.");
            return s with { Servers = [..s.Servers, review with { Tools = tools }] };
        });
    }

    internal void Remove(string revision) =>
        sources.Update(s => s with { Servers = s.Servers.Where(p => Revision(p) != revision).ToArray() });

    internal McpInvocation? Prepare(JsonElement args)
    {
        if (args.ValueKind != JsonValueKind.Object || args.EnumerateObject().Count() != 4 ||
            !args.TryGetProperty("arguments", out var input) || input.ValueKind != JsonValueKind.Object ||
            new[] { "server", "revision", "tool" }.Any(n => !args.TryGetProperty(n, out var item) || item.ValueKind != JsonValueKind.String))
            return null;
        try
        {
            var pair = Pairs().SingleOrDefault(p => p.Alias == args.GetProperty("server").GetString() &&
                p.Revision == args.GetProperty("revision").GetString());
            var tool = pair?.Tools.SingleOrDefault(t => t.Name == args.GetProperty("tool").GetString());
            if (pair is null || tool is null) return null;
            var arguments = JsonSerializer.Deserialize<JsonElement>(input.GetRawText(), rules.Strict);
            return new(pair, tool, arguments);
        }
        catch (JsonException) { return null; }
    }

    internal async Task<string> ExecuteAsync(McpInvocation plan, CancellationToken token,
        Func<CancellationToken, Task<bool>>? allowed = null)
    {
        bool Current() => Pairs().Any(p => p.Alias == plan.Pair.Alias && p.Endpoint == plan.Pair.Endpoint &&
            p.ProtectedToken == plan.Pair.ProtectedToken && p.Revision == plan.Pair.Revision && p.Tools.Contains(plan.Tool));
        if (!Current() || (allowed != null && !await allowed(token))) throw new InvalidOperationException();
        var uri = http.Endpoint(plan.Pair.Endpoint, true);
        var bearer = plan.Pair.ProtectedToken == null ? "" : Protector(uri.AbsoluteUri).Unprotect(plan.Pair.ProtectedToken);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(60));
        var session = new McpSession(http, uri, bearer, rules);
        var tools = await session.DiscoverAsync(limit.Token);
        if (!tools.Contains(plan.Tool) || (allowed != null && !await allowed(limit.Token)) || !Current())
            throw new InvalidOperationException("Review the pairing and MCP permissions again.");
        return await session.CallAsync(plan.Tool.Name, plan.Arguments, limit.Token);
    }
}

// One Streamable HTTP session per discovery or approved call. Never replay a tools/call request.
internal sealed class McpSession(SourceHttp http, Uri endpoint, string bearer, McpProtocol rules)
{
    private const int MaxBytes = 512 * 1024;
    private string protocol = "2025-11-25";
    private string? session;
    private int sequence;

    internal async Task<McpTool[]> DiscoverAsync(CancellationToken token)
    {
        var hello = await SendAsync("initialize", new { protocolVersion = protocol, capabilities = new { },
            clientInfo = new { name = "LocalGPT", version = typeof(McpSession).Assembly.GetName().Version!.ToString() } }, token);
        if (hello.GetProperty("protocolVersion").GetString() is not ("2025-11-25" or "2025-06-18" or "2025-03-26") ||
            hello.GetProperty("capabilities").GetProperty("tools").ValueKind != JsonValueKind.Object)
            throw new InvalidDataException();
        protocol = hello.GetProperty("protocolVersion").GetString()!;
        await SendAsync("notifications/initialized", new { }, token);
        var tools = new Dictionary<string, McpTool>(StringComparer.Ordinal);
        string? cursor = null;
        var size = 0;
        for (var page = 0; page < 8; page++)
        {
            var result = await SendAsync("tools/list", cursor is null ? new { } : new { cursor }, token);
            foreach (var item in result.GetProperty("tools").EnumerateArray())
            {
                var name = item.GetProperty("name").GetString()!;
                var schema = item.GetProperty("inputSchema");
                var json = JsonSerializer.Serialize(schema);
                if (!rules.ValidName(name) || schema.GetProperty("type").GetString() != "object" ||
                    json.Length > 32768 || (size += json.Length) > 256 * 1024 || tools.Count >= 128 ||
                    !tools.TryAdd(name, new(name, json))) throw new InvalidDataException();
            }
            if (!result.TryGetProperty("nextCursor", out var next) || string.IsNullOrEmpty(cursor = next.GetString()))
                return tools.Values.OrderBy(t => t.Name, StringComparer.Ordinal).ToArray();
            if (cursor.Length > 1024) throw new InvalidDataException();
        }
        throw new InvalidDataException();
    }

    internal async Task<string> CallAsync(string name, JsonElement arguments, CancellationToken token)
    {
        var result = await SendAsync("tools/call", new { name, arguments }, token);
        if (result.TryGetProperty("isError", out var error) && error.GetBoolean()) throw new InvalidDataException();
        var text = string.Join("\n", result.GetProperty("content").EnumerateArray()
            .Where(item => item.GetProperty("type").GetString() == "text").Select(item => item.GetProperty("text").GetString()));
        if (text.Length == 0 && result.TryGetProperty("structuredContent", out var data)) text = data.GetRawText();
        if (string.IsNullOrWhiteSpace(text)) throw new InvalidDataException();
        return text.Length <= 24000 ? text : text[..24000] + " [truncated]";
    }

    private async Task<JsonElement> SendAsync(string method, object parameters, CancellationToken token)
    {
        var notify = method == "notifications/initialized";
        var id = ++sequence;
        var payload = notify
            ? JsonSerializer.Serialize(new { jsonrpc = "2.0", method, @params = parameters })
            : JsonSerializer.Serialize(new { jsonrpc = "2.0", id, method, @params = parameters });
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json")
        };
        request.Headers.Accept.ParseAdd("application/json, text/event-stream");
        if (bearer.Length > 0) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        if (session != null) request.Headers.Add("Mcp-Session-Id", session);
        if (method != "initialize") request.Headers.Add("MCP-Protocol-Version", protocol);
        using var response = await http.SendAsync(request, token);
        if (notify && response.StatusCode == HttpStatusCode.Accepted) return default;
        if (response.StatusCode != HttpStatusCode.OK || notify) throw new InvalidDataException();
        if (method == "initialize" && response.Headers.TryGetValues("Mcp-Session-Id", out var header))
        {
            session = header.Single();
            if (session.Length is < 1 or > 512 || session.Any(c => c < 33 || c > 126)) throw new InvalidDataException();
        }
        var media = response.Content.Headers.ContentType?.MediaType;
        if (media == "application/json")
        {
            await response.Content.LoadIntoBufferAsync(MaxBytes, token);
            return Result(await response.Content.ReadAsStringAsync(token), id) ?? throw new InvalidDataException();
        }
        if (media != "text/event-stream") throw new InvalidDataException();

        // Stop at the matching event even if the server keeps its stream open.
        await using var stream = await response.Content.ReadAsStreamAsync(token);
        var buffer = new byte[8192];
        var line = new List<byte>();
        var data = new StringBuilder();
        var total = 0;
        int read;
        while ((read = await stream.ReadAsync(buffer, token)) > 0)
        {
            if ((total += read) > MaxBytes) throw new InvalidDataException();
            for (var i = 0; i < read; i++)
            {
                if (buffer[i] != '\n') { line.Add(buffer[i]); continue; }
                var value = Encoding.UTF8.GetString(line.ToArray()).TrimEnd('\r');
                line.Clear();
                if (value.StartsWith("data:", StringComparison.Ordinal)) data.AppendLine(value[5..].TrimStart(' '));
                if (value.Length != 0 || data.Length == 0) continue;
                if (Result(data.ToString(), id) is { } result) return result;
                data.Clear();
            }
        }
        throw new InvalidDataException();
    }

    private JsonElement? Result(string body, int id)
    {
        var message = JsonSerializer.Deserialize<JsonElement>(body, rules.Strict);
        if (message.GetProperty("jsonrpc").GetString() != "2.0") throw new InvalidDataException();
        if (!message.TryGetProperty("id", out var actual) && message.TryGetProperty("method", out _)) return null;
        if (actual.GetInt32() != id || message.TryGetProperty("method", out _) || message.TryGetProperty("error", out _))
            throw new InvalidDataException();
        return message.GetProperty("result");
    }
}
