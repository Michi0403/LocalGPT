using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using LocalGPT.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;

var failures = 0;
foreach (var (lane, stream) in new[] {
    ("compact", false), ("compact", true),
    ("native", false), ("bare", false), ("native", true), ("bare", true),
    ("tagged", true), ("thinking", true),
    ("legacy", false), ("legacy", true), ("rounds", false), ("rounds", true),
    ("batch", false), ("batch", true), ("unlimited", false), ("unlimited", true)
})
{
    foreach (var effort in new OllamaThinkingChoice?[] { null, new(false, null), new(true, null), new(null, "medium") })
    foreach (var enabled in new[] { false, true })
    {
        if (lane == "compact" && (effort is not null || !enabled)) continue;
        var policy = Stub.Create<ILocalGptRuntimePolicyDataService>((method, args) => method.Name switch
        {
            "GetInt" when args![0] is "OllamaMaximumAutomaticToolRounds" => lane switch
            {
                "legacy" => int.MaxValue, "rounds" => 1, "unlimited" => 0, _ => 10
            },
            "GetInt" when args![0] is "OllamaMaximumAutomaticToolCalls" => lane switch
            {
                "batch" => 2, "unlimited" => 0, _ => 32
            },
            "GetInt" => 10,
            "GetString" => ".context_length",
            "GetJson" => throw new KeyNotFoundException(),
            _ => throw new InvalidOperationException(method.Name)
        });
        var catalog = new LocalGptCatalogService(policy, NullLogger<LocalGptCatalogService>.Instance);
        var runtime = new CouncilRuntimeService(null!, catalog, policy, null!, null!,
            NullLogger<CouncilRuntimeService>.Instance);
        var prompts = Stub.Create<IPromptConfigService>((_, _) => Task.FromResult(string.Empty));
        var registry = new FixtureRegistry(lane == "compact");
        var directory = Stub.Create<IDxAiFunctionCatalogService>((method, _) => method.Name == "GetAiFunctionsAsync"
            ? Task.FromResult<IReadOnlyList<(DxaichatFunctionInfo, DxAiFunctionCatalogEntry)>>(
                registry.GetFunctions().Select(function => (function, new DxAiFunctionCatalogEntry { FunctionName = function.Name })).ToList())
            : throw new InvalidOperationException(method.Name));
        var recovery = new FixtureRecovery();
        var formatter = new PassThrough();
        var endpoint = new Uri("http://127.0.0.1:19099");
        using var provider = new FixtureTransport(lane);
        using var client = new OllamaThinkingChatClient(
            new OllamaCoreOptions { ModelName = "qa-fixture:latest", Uri = endpoint.ToString() },
            NullLogger.Instance, runtime, contextLength: lane == "compact" ? 131072 : 4096,
            formatterFactory: formatter, protocolResolver: formatter, promptConfigService: prompts,
            functionRegistry: registry, functionCallRecovery: recovery, functionCatalog: directory,
            enableAutomaticTools: enabled, throwOnFailure: true);
        // Keep all provider traffic in-process and leave the installed endpoint untouched.
        var httpField = typeof(OllamaThinkingChatClient).GetField("http", BindingFlags.Instance | BindingFlags.NonPublic)!;
        ((HttpClient)httpField.GetValue(client)!).Dispose();
        httpField.SetValue(client, new HttpClient(provider) { BaseAddress = endpoint });

        ChatMessage[] messages = [new(ChatRole.User, "Give the synthetic status.")];
        var options = new ChatOptions { MaxOutputTokens = 128 };
        if (effort is not null)
        {
            options.AdditionalProperties = new AdditionalPropertiesDictionary { ["LocalGPT.OllamaThinkingChoice"] = effort };
            provider.ExpectedEffort = effort;
        }
        var presented = new StringBuilder();
        if (stream)
        {
            await foreach (var update in client.GetStreamingResponseAsync(messages, options))
                presented.Append(update.Text);
        }
        else
        {
            presented.Append((await client.GetResponseAsync(messages, options)).Text);
        }

        if (lane == "compact")
        {
            // First call rejects the thinking flag even with a reduced catalog. Turn two should
            // keep the successful shape but must rebuild its functions under current permissions.
            registry.IncludeWorkspace = false;
            messages = [.. messages, new(ChatRole.Assistant, presented.ToString()), new(ChatRole.User, "Repeat the status.")];
            if (stream)
                await foreach (var update in client.GetStreamingResponseAsync(messages, options))
                    presented.Append(update.Text);
            else
                presented.Append((await client.GetResponseAsync(messages, options)).Text);
            var valid = provider.ToolCounts is [> 48, 4, 4, 3] && registry.Invocations == 0 &&
                presented.ToString().Contains(FixtureTransport.FollowUp, StringComparison.Ordinal);
            Console.WriteLine($"{(valid ? "PASS" : "FAIL")} compact stream={stream} advertised={string.Join(",", provider.ToolCounts)}");
            if (!valid) failures++;
            continue;
        }

        var expectedText = !enabled ? provider.InitialText : lane switch
        {
            "rounds" or "legacy" => "automatic tool round limit",
            "batch" => "automatic tool call limit",
            _ => FixtureTransport.FollowUp
        };
        var count = !enabled ? 0 : lane switch { "legacy" => 8, "unlimited" => 34, _ => 1 };
        var passed = provider.CorrectThinking && provider.ChatRequests == count + 1
            && registry.Invocations == count
            && provider.FirstRequestAdvertisedTools == enabled
            && (enabled || recovery.Calls == 0)
            && presented.ToString().Contains(expectedText, StringComparison.Ordinal);
        Console.WriteLine($"{(passed ? "PASS" : "FAIL")} {lane,-8} stream={stream,-5} enabled={enabled,-5} effort={effort?.Label ?? "default"} "
            + $"requests={provider.ChatRequests} dispatches={registry.Invocations} recoveries={recovery.Calls} visible={presented.ToString().Contains(expectedText, StringComparison.Ordinal)}");
        if (!passed)
            failures++;
    }
}
return failures == 0 ? 0 : 1;

public class Stub : DispatchProxy
{
    private Func<MethodInfo, object?[]?, object?> implementation = null!;

    public static T Create<T>(Func<MethodInfo, object?[]?, object?> implementation) where T : class
    {
        var proxy = DispatchProxy.Create<T, Stub>();
        ((Stub)(object)proxy).implementation = implementation;
        return proxy;
    }

    protected override object? Invoke(MethodInfo? method, object?[]? args) => implementation(method!, args);
}

sealed class PassThrough : IChatResponseFormatter, IChatResponseFormatterFactory, IChatProtocolResolver
{
    public ChatResponseProtocol Resolve(OllamaCoreOptions options) => default;
    public IChatResponseFormatter Create(ChatResponseProtocol protocol, string? missingNotice = null) => this;
    public IEnumerable<string> AppendThinking(string text) => [text];
    public IEnumerable<string> AppendContent(string text) => [text];
    public IEnumerable<string> Complete() => [];
}

sealed class FixtureRegistry(bool large) : IDxAiFunctionRegistry
{
    public const string Function = "qa.fixture.status";
    public const string Alias = "qa_fixture_status";
    public int Invocations { get; private set; }

    public bool IncludeWorkspace { get; set; } = true;
    public IReadOnlyList<DxaichatFunctionInfo> GetFunctions()
    {
        var names = new List<string> { Function };
        if (large)
        {
            names.AddRange(["dxai.tools.discover", "dxai.tools.preview", "dxai.tools.invoke"]);
            if (IncludeWorkspace) names.Add("chat.upload_workspace_read");
            names.AddRange(Enumerable.Range(1, 50).Select(n => $"qa.fixture.status{n}"));
        }
        return names.Select(name => new DxaichatFunctionInfo(name, "GET", "/qa-fixture", "Synthetic status", "None", "Read only",
            SupportsDirectInvocation: true, SupportsAutomaticInvocation: true)).ToList();
    }

    public Task<DxAiFunctionInvocationResult> InvokeAsync(
        string name, DxAiFunctionInvocationRequest request, CancellationToken token)
    {
        if (name != Function || !request.AutomaticInvocation ||
            request.Parameters.ValueKind != JsonValueKind.Object)
            throw new InvalidOperationException("The fake registry received an unexpected invocation.");
        Invocations++;
        return Task.FromResult(new DxAiFunctionInvocationResult
        {
            FunctionName = name, HandlerDispatched = true, Succeeded = true, Status = "Completed"
        });
    }
}

sealed class FixtureRecovery : IDxAiFunctionCallRecoveryService
{
    public int Calls { get; private set; }

    public bool LooksLikeStructuredFunctionCall(string text)
    {
        Calls++;
        return text.StartsWith('{');
    }

    public DxAiFunctionTextRecoveryResult Recover(string content, bool automaticInvocation = true) => Check(content);
    public DxAiFunctionTextRecoveryResult RecoverTagged(string content, bool automaticInvocation = true) => Check(content);

    private DxAiFunctionTextRecoveryResult Check(string text)
    {
        Calls++;
        if (!text.Contains(FixtureTransport.Proposal, StringComparison.Ordinal))
            return new() { VisibleContent = text };
        return new()
        {
            Recognized = true,
            Calls = [new() {
                FunctionName = FixtureRegistry.Function, TransportName = FixtureRegistry.Alias,
                Arguments = JsonSerializer.SerializeToElement(new { })
            }]
        };
    }
}

sealed class FixtureTransport(string lane) : HttpMessageHandler
{
    public const string Proposal = """{"functionName":"qa.fixture.status","arguments":{}}""";
    public const string FollowUp = "Synthetic status complete.";
    public List<int> ToolCounts { get; } = [];
    public int ChatRequests { get; private set; }
    public bool FirstRequestAdvertisedTools { get; private set; }
    public string InitialText => lane switch
    {
        "native" or "rounds" or "batch" or "legacy" or "unlimited" => "Provider proposed a synthetic status tool.",
        "bare" => Proposal,
        "tagged" => "Status proposal follows. " + Tagged,
        "thinking" => Tagged,
        _ => throw new InvalidOperationException(lane)
    };
    public OllamaThinkingChoice? ExpectedEffort { get; set; }
    public bool CorrectThinking { get; private set; } = true;
    private static string Tagged => "<localgpt-dx-call>" + Proposal + "</localgpt-dx-call>";

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        var path = request.RequestUri!.AbsolutePath;
        if (path == "/api/show")
            return Json("""{"capabilities":["completion","tools","thinking"],"thinking":{"values":[false,true,"medium"]}}""");
        if (path != "/api/chat")
            throw new InvalidOperationException("Unexpected fake provider route.");
        ChatRequests++;
        using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
        if (lane == "compact")
        {
            ToolCounts.Add(body.RootElement.TryGetProperty("tools", out var list) ? list.GetArrayLength() : 0);
            if (body.RootElement.TryGetProperty("think", out var flag) && flag.ValueKind == JsonValueKind.True)
                return new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StringContent("thinking unavailable") };
            return Json(JsonSerializer.Serialize(new { message = new { role = "assistant", content = FollowUp }, done = true }) + "\n");
        }
        if (ExpectedEffort is { } expected)
        {
            var literal = expected.Level is { } level ? JsonSerializer.Serialize(level) : JsonSerializer.Serialize(expected.Enabled);
            CorrectThinking &= body.RootElement.TryGetProperty("think", out var think) && think.GetRawText() == literal;
        }
        if (ChatRequests == 1)
            FirstRequestAdvertisedTools = body.RootElement.TryGetProperty("tools", out var advertised) &&
                advertised.ValueKind == JsonValueKind.Array && advertised.GetArrayLength() > 0;
        var message = new Dictionary<string, object?> { ["role"] = "assistant" };
        var more = ChatRequests <= (lane switch
        {
            "legacy" => 9, "unlimited" => 34, "rounds" or "batch" => 2, _ => 1
        });
        if (!more)
            message["content"] = FollowUp;
        else if (lane == "thinking")
            message["thinking"] = InitialText;
        else
            message["content"] = InitialText;
        if (more && lane is "native" or "rounds" or "batch" or "legacy" or "unlimited")
            message["tool_calls"] = Enumerable.Range(0, lane == "batch" && ChatRequests == 2 ? 2 : 1)
                .Select(index => new { function = new { name = FixtureRegistry.Alias, arguments = new { index } } });
        return Json(JsonSerializer.Serialize(new { message, done = true, done_reason = "stop" }) + "\n");
    }

    private static HttpResponseMessage Json(string text) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(text, Encoding.UTF8, "application/json")
    };
}
