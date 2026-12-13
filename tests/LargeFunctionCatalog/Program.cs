using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Interfaces;
using LocalGPT.Services;
using LocalGPT.Services.OneWire;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

await LargeFunctionCatalog.RunAsync();

internal static class LargeFunctionCatalog
{
    internal static async Task RunAsync()
    {
        const string prefix = "user.codex.f20.";
        const string target = prefix + "049";
        const string pipelineKey = "codex-fixture-pipeline";
        var dbPath = Path.Combine(Path.GetTempPath(), $"codex-testing-f20-{Guid.NewGuid():N}.sqlite");
        var factory = new DatabaseFactory(dbPath);
        var init = FixtureProxy.Create<IDatabaseInitializationService>((name, _) => name == "InitializeAsync" ? Task.CompletedTask : throw new UnexpectedMethodException(name));
        var settings = FixtureProxy.Create<ILocalGptRuntimePolicyDataService>((name, args) => (name, args?[0]) switch
        {
            ("GetPattern", "runtime.user-dx-function.name") => new Regex(@"^user\.[a-z0-9._-]+$"),
            ("GetPattern", "runtime.remote-control.key") => new Regex(@"^[a-z0-9._-]+$"),
            ("GetPattern", "runtime.remote-control.template-expression") => new Regex(@"\{\{([^{}]+)\}\}"),
            ("GetJson", "OllamaRequestBudgetPolicyJson") => new OllamaRequestBudgetPolicy(),
            ("GetInt", _) => 10,
            ("GetString", _) => ".context_length",
            ("GetPattern", "builtin.whitespace-pattern") => new Regex(@"\s+"),
            _ => throw new UnexpectedMethodException(name)
        });
        var words = new LocalGptVocabularySnapshot { CatalogDxFunction = "DxFunction", CatalogPublicServiceMethod = "PublicServiceMethod" };
        var vocabulary = FixtureProxy.Create<ILocalGptVocabularyService>((name, _) => name == "Get" ? words : throw new UnexpectedMethodException(name));
        var context = new AmbientLocalGptContextSnapshot("F20", "Test", "Codex testing");
        var ambient = FixtureProxy.Create<IAmbientLocalGptContext>((name, _) => name == "get_Current" ? context : throw new UnexpectedMethodException(name));
        var plugins = FixtureProxy.Create<IRuntimePluginService>((name, _) => name switch
        {
            "GetDescriptors" => Array.Empty<DxaichatFunctionInfo>(), "TryGetDescriptor" => false, _ => throw new UnexpectedMethodException(name)
        });
        var read = new ReadFixture();
        var services = new ServiceCollection().AddLogging();
        services.AddSingleton<IDbContextFactory<LocalGptMemoryDbContext>>(factory);
        services.AddSingleton(init);
        services.AddSingleton(settings);
        services.AddSingleton(vocabulary);
        services.AddSingleton(ambient);
        services.AddSingleton(plugins);
        services.AddSingleton<IUserDxAiFunctionService, UserDxAiFunctionService>();
        services.AddSingleton<CouncilLearningCandidateService>();
        services.AddSingleton<IDxAiFunctionInvocationAuditService, DxAiFunctionInvocationAuditService>();
        services.AddSingleton<DxAiFunctionHandlerMapService>();
        services.AddSingleton<DxAiFunctionHandlerResolver>();
        services.AddSingleton<IDxAiFunctionHandler>(read);
        services.AddSingleton<IDxAiFunctionHandler, DiscoverDxAiFunctionsFunction>();
        services.AddSingleton<IDxAiFunctionHandler, PreviewDxAiFunctionFunction>();
        services.AddSingleton<IDxAiFunctionHandler, InvokeDiscoveredDxAiFunction>();
        var jsonType = typeof(DxAiFunctionRegistry).Assembly.GetTypes().Single(type => type.Name == "DxAiFunctionJsonService");
        services.AddSingleton(typeof(IDxAiFunctionJsonService), jsonType);
        services.AddSingleton<IRemoteControlExecutionStoreService, RemoteControlExecutionStoreService>();
        services.AddSingleton<IRemoteControlTemplateService>(sp => new RemoteControlTemplateService(settings, null!, null!, sp.GetRequiredService<ILogger<RemoteControlTemplateService>>()));
        services.AddSingleton<IRemoteControlPipelineService, RemoteControlPipelineService>();
        services.AddSingleton<DxAiFunctionCatalogSynchronizationGate>();
        services.AddSingleton<IDxAiFunctionCatalogService>(sp => new DxAiFunctionCatalogService(vocabulary, sp.GetRequiredService<DxAiFunctionCatalogSynchronizationGate>(), init, factory,
            sp.GetRequiredService<IDxAiFunctionRegistry>(), null!, sp.GetRequiredService<IUserDxAiFunctionService>(), settings, sp.GetRequiredService<ILogger<DxAiFunctionCatalogService>>()));
        services.AddSingleton<IDxAiFunctionRegistry>(sp =>
        {
            var media = (PublisherMediaDeliveryService)typeof(PublisherMediaDeliveryService).GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic)
                .Single(c => c.GetParameters().Length == 7).Invoke([null, null, sp.GetRequiredService<IServiceScopeFactory>(), vocabulary,
                    new EphemeralDataProtectionProvider(), NullLogger<PublisherMediaDeliveryService>.Instance, dbPath + ".media"]);
            return new DxAiFunctionRegistry(null!, null!, ambient, null!, vocabulary,
                sp.GetRequiredService<DxAiFunctionHandlerMapService>(), sp.GetRequiredService<DxAiFunctionHandlerResolver>(),
                sp.GetRequiredService<IUserDxAiFunctionService>(), plugins, null!, init, factory,
                sp.GetRequiredService<IDxAiFunctionInvocationAuditService>(), sp.GetRequiredService<ILogger<DxAiFunctionRegistry>>(), media);
        });
        try
        {
            using var provider = services.BuildServiceProvider();
            await VerifySandboxOutputApprovalAsync(provider.GetRequiredService<IDxAiFunctionJsonService>());
            var owned = provider.GetRequiredService<IUserDxAiFunctionService>();
            var catalog = provider.GetRequiredService<IDxAiFunctionCatalogService>();
            var registry = provider.GetRequiredService<IDxAiFunctionRegistry>();
            await using (var seed = factory.CreateDbContext())
            {
                await seed.Database.EnsureCreatedAsync();
                seed.Add(new RemoteControlPipelineDefinition { Key = pipelineKey, DisplayName = "Codex testing read-only fixture", IsEnabled = true,
                    StepsJson = JsonSerializer.Serialize(new[] { new RemoteControlPipelineStepDefinition
                    { Key = "read", FunctionName = read.Descriptor.Name, ArgumentsTemplateJson = "{}" } }, JsonSerializerOptions.Web) });
                await seed.SaveChangesAsync();
            }
            // Exercise the product's local-save boundary for the target; enabled descriptors alone do not grant catalog exposure.
            foreach (var number in Enumerable.Range(1, 68))
                await owned.SaveAsync(new SaveUserDxAiFunctionRequest { FunctionName = prefix + number.ToString("D3"),
                    DisplayName = $"Codex testing {number:D3}", Purpose = "Read fixture value", PipelineKey = pipelineKey,
                    IsEnabled = number != 68, AvailableToAi = true, IsReadOnly = true, SupportsAutomaticInvocation = true, UserConfirmed = true });
            await using (var db = factory.CreateDbContext())
            {
                var descriptors = registry.GetFunctions();
                foreach (var descriptor in descriptors)
                {
                    var name = descriptor.Name;
                    var row = new DxAiFunctionCatalogEntry { CatalogKey = "dx:" + name, Kind = words.CatalogDxFunction, FunctionName = name,
                        DisplayName = name, Source = name.StartsWith(prefix) ? "UserDxFunction" : "DIHandler", ParameterSchemaJson = descriptor.ParameterSchemaJson,
                        IsAvailable = !name.EndsWith(".067"), IsEnabled = !name.EndsWith(".066"), ExposeToAiChat = !name.EndsWith(".065") && name != target,
                        IsReadOnly = true, RequiresFrontendConfirmation = false, DescriptorHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(descriptor.ParameterSchemaJson))) };
                    db.Add(new SystemVariable { Name = "F20." + name, DataType = nameof(DxAiFunctionCatalogEntry), ValueString = JsonSerializer.Serialize(row, JsonSerializerOptions.Web) });
                }
                await db.SaveChangesAsync();
            }
            Task<DxAiFunctionInvocationResult> Call(string name, object parameters) => registry.InvokeAsync(name, new DxAiFunctionInvocationRequest
            {
                Parameters = JsonSerializer.SerializeToElement(parameters), AutomaticInvocation = true, UserConfirmed = false, RequestedBy = "Codex testing"
            });
            async Task<DxAiFunctionDiscoveryResult> Discover(string query, int skip, int take, bool schemas)
            {
                var invoked = await Call("dxai.tools.discover", new { query, skip, take, includeSchemas = schemas });
                Check(invoked.Succeeded && invoked.HandlerDispatched == true, "discovery broker dispatch");
                return (DxAiFunctionDiscoveryResult)invoked.Value!;
            }
            Check((await Discover(target, 0, 5, true)).Total == 0, "opt-in target initially hidden");
            await catalog.SavePolicyAsync(new DxAiFunctionCatalogSaveRequest { CatalogKey = "dx:" + target,
                IsEnabled = true, ExposeToAiChat = true, RequiresFrontendConfirmation = false, UpdatedBy = "Codex testing" });
            await InspectWireAsync(registry, catalog, settings, read);
            await GoalCatalogVisibility.RunAsync(registry, catalog);
            var first = await Discover(prefix, 0, 50, false);
            var second = await Discover(prefix, 50, 50, false);
            var names = first.Functions.Concat(second.Functions).Select(item => item.FunctionName).ToArray();
            Check(first.Total == 64 && second.Total == 64 && first.Functions.Count == 50 && second.Functions.Count == 14 &&
                names.SequenceEqual(Enumerable.Range(1, 64).Select(i => prefix + i.ToString("D3"))) && names[48] == target,
                "all eligible routes across pages in exact order");
            Check(first.Functions.All(item => string.IsNullOrEmpty(item.ParameterSchemaJson)) &&
                (await Discover(target, 0, 2, true)).Functions.Single().ParameterSchemaJson.Length > 0, "exact schema detail on demand");
            foreach (var value in new[] { "065", "066", "067", "068" })
            {
                var blocked = await Call(prefix + value, new { });
                Check(!blocked.Succeeded && blocked.HandlerDispatched == false && blocked.Status is "DisabledByUserPolicy" or "NotFound", "hidden/disabled/stale rejected");
            }
            var previewCall = await Call("dxai.tools.preview", new { functionName = target, parameters = new { } });
            var preview = (DxAiFunctionInvocationPreview)((DxAiFunctionInvocationResult)previewCall.Value!).Value!;
            Check(preview.CanInvoke && !preview.RequiresHumanApproval && read.Calls == 1, "preview executes no fixture action");
            async Task<DxAiFunctionInvocationResult> InvokeTarget(object arguments)
            {
                var outer = await Call("dxai.tools.invoke", new { functionName = target, parameters = arguments, previewFingerprint = preview.PreviewFingerprint });
                Check(outer.Succeeded && outer.HandlerDispatched == true, "invoke broker dispatch");
                return (DxAiFunctionInvocationResult)outer.Value!.GetType().GetProperty("Result")!.GetValue(outer.Value)!;
            }
            var mismatch = await InvokeTarget(new { changed = true });
            Check(!mismatch.Succeeded && mismatch.HandlerDispatched == false && mismatch.Status == "StalePreview" && read.Calls == 1, "stale preview cannot dispatch");
            var actual = await InvokeTarget(new { });
            var receipt = actual.Value as RemoteControlPipelineExecutionResult;
            Check(actual.Succeeded && actual.FunctionName == target && actual.HandlerDispatched == true && actual.OperationId != Guid.Empty &&
                receipt != null && receipt.Steps.Single().Succeeded && receipt.Steps.Single().FunctionName == read.Descriptor.Name &&
                Equals(receipt.Steps.Single().Value, ReadFixture.ExpectedValue) && read.Calls == 2, "approved target reached exactly one fixture operation");
            var audit = await provider.GetRequiredService<IDxAiFunctionInvocationAuditService>().GetOperationAsync(actual.OperationId);
            Check(audit != null && audit.FunctionName == target && audit.HandlerDispatched == true, "persisted registry dispatch audit");
            Console.WriteLine($"Passed F20: 68 saved local definitions, 64 eligible, pages 50+14; #49 {target}, exact schema/preview/dispatch, successful read pipeline receipt and persisted operation {actual.OperationId:D}; hidden, disabled, stale and altered preview blocked.");
        }
        finally { File.Delete(dbPath); }
    }

    private static async Task InspectWireAsync(IDxAiFunctionRegistry registry, IDxAiFunctionCatalogService catalog, ILocalGptRuntimePolicyDataService settings, ReadFixture read)
    {
        var captures = new List<string[]>();
        var prompts = new List<string>();
        var observedModes = new List<bool>();
        var budgets = new List<(int Context, int Output)>();
        var rejectionsRemaining = 1;
        string? proposeCall = null;
        const string answer = "Codex testing fixture complete.";
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        await using var server = builder.Build();
        server.MapPost("/api/show", () => Results.Json(new { capabilities = new[] { "completion", "tools" } }));
        server.MapPost("/api/chat", async (HttpContext http) =>
        {
            using var json = await JsonDocument.ParseAsync(http.Request.Body);
            var options = json.RootElement.GetProperty("options");
            budgets.Add((options.GetProperty("num_ctx").GetInt32(), options.GetProperty("num_predict").GetInt32()));
            var names = json.RootElement.TryGetProperty("tools", out var toolArray) && toolArray.ValueKind == JsonValueKind.Array ? toolArray.EnumerateArray().Select(tool =>
                tool.GetProperty("function").GetProperty("name").GetString()!).ToArray() : [];
            prompts.Add(string.Join("\n", json.RootElement.GetProperty("messages").EnumerateArray().Select(item => item.GetProperty("content").GetString())));
            captures.Add(names);
            observedModes.Add(names.Length > 0);
            if (names.Length > 0 && rejectionsRemaining-- > 0)
                return Results.Json(new { error = "too many function schemas" }, statusCode: 400);
            if (proposeCall is string function)
            {
                proposeCall = null;
                return Results.Json(new { done = true, message = new { role = "assistant", content = "",
                    tool_calls = new[] { new { function = new { name = function, arguments = new { } } } } } });
            }
            return Results.Json(new { done = true, message = new { role = "assistant", content = answer } });
        });
        await server.StartAsync();
        var formatter = new PassThrough();
        var promptConfig = FixtureProxy.Create<IPromptConfigService>((_, _) => Task.FromResult(string.Empty));
        OllamaThinkingChatClient Client(IReadOnlyCollection<string>? allow = null, int context = 131072, bool fitContext = false)
        {
            var runtime = new CouncilRuntimeService(null!, new LocalGptCatalogService(settings, NullLogger<LocalGptCatalogService>.Instance),
                settings, null!, null!, NullLogger<CouncilRuntimeService>.Instance);
            return new(new OllamaCoreOptions { Uri = server.Urls.Single(), ModelName = "codex-fixture" },
                NullLogger.Instance, runtime, contextLength: context, formatterFactory: formatter, protocolResolver: formatter,
                promptConfigService: promptConfig, functionRegistry: registry, functionCatalog: catalog, automaticFunctionAllowList: allow, throwOnFailure: true, fitContextToRequest: fitContext);
        }
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        async Task Send(OllamaThinkingChatClient client, string prompt = "Codex testing", int output = 128)
        {
            var response = await client.GetResponseAsync([new ChatMessage(ChatRole.User, prompt)],
                new ChatOptions { MaxOutputTokens = output }, timeout.Token);
            Check(response.Text.Contains(answer), "provider accepted compact/textual fallback");
        }
        using var chat = Client();
        await Send(chat);
        var brokers = new[] { "dxai_tools_discover", "dxai_tools_invoke", "dxai_tools_preview" };
        var allowed = Enumerable.Range(1, 64).Select(i => $"user_codex_f20_{i:D3}").Concat(brokers).Append("codex_fixture_read");
        Check(captures.Count == 2 && captures[0].Order().SequenceEqual(allowed.Order()), "native schema list matches the entire approved directory");
        Check(captures[1].Order().SequenceEqual(brokers), "compact retry preserves all three approved brokers");
        using var strict = Client(["user.codex.f20.049", "user.codex.f20.065", "user.codex.f20.066", "user.codex.f20.067"]);
        rejectionsRemaining = int.MaxValue;
        await Send(strict);
        // A provider can separately retry the thinking flag before removing the tool schemas.
        Check(captures.Count >= 4 && captures.Skip(2).SkipLast(1).All(names => names.SequenceEqual(["user_codex_f20_049"])) && captures[^1].Length == 0 &&
            prompts[^1].Contains("- user.codex.f20.049:") && new[] { "065", "066", "067", "068" }.All(id => !prompts[^1].Contains("user.codex.f20." + id)),
            "strict tool and textual recovery directories enforce both request and catalog policies");
        using var withBroker = Client(["dxai.tools.discover", "dxai.tools.preview", "dxai.tools.invoke"]);
        foreach (var missingBroker in new[] { "dxai.tools.discover", "dxai.tools.preview", "dxai.tools.invoke" })
        {
            async Task SetExposure(bool exposed) => await catalog.SavePolicyAsync(new DxAiFunctionCatalogSaveRequest
            {
                CatalogKey = "dx:" + missingBroker, IsEnabled = true, ExposeToAiChat = exposed, RequiresFrontendConfirmation = false, UpdatedBy = "Codex testing"
            });
            await SetExposure(false);
            using var partial = Client();
            var start = captures.Count;
            rejectionsRemaining = int.MaxValue;
            await Send(partial);
            Check(captures.Count >= start + 2 && observedModes[start] && !observedModes[^1] &&
                captures.Skip(start).SkipLast(1).All(names => names.Order().SequenceEqual(allowed.Where(item => item != missingBroker.Replace('.', '_')).Order())) &&
                !prompts[^1].Contains("- " + missingBroker + ":") &&
                Enumerable.Range(1, 64).All(number => prompts[^1].Contains($"- user.codex.f20.{number:D3}:")),
                "without each broker, the textual directory retains all eligible functions and omits the disabled schema");
            await SetExposure(true);
        }
        rejectionsRemaining = 0;
        proposeCall = "user_codex_f20_064";
        await Send(withBroker);
        Check(read.Calls == 1, "model-proposed eligible route 64 dispatches under the normal broker policy");
        proposeCall = "user_codex_f20_065";
        await Send(withBroker);
        Check(read.Calls == 1, "model-proposed hidden route is denied by normal broker policy");
        proposeCall = "user_codex_f20_064";
        await Send(strict);
        Check(read.Calls == 1 && prompts[^1].Contains("user.codex.f20.049") && new[] { "065", "066", "067" }.All(id => !prompts[^1].Contains("user.codex.f20." + id)), "strict denial returns only eligible correction hints");
        var oversizedPrompt = new string('x', 50000);
        using var fit = Client([], context: 12000, fitContext: true);
        await Send(fit, oversizedPrompt, 3008);
        Check(budgets[^1] == (12000, 1024), "approximate overflow preserves the configured visible floor");
        await Send(fit, oversizedPrompt, 256);
        Check(budgets[^1] == (12000, 256), "the configured floor respects smaller caller output budgets");
        using var exact = Client([], context: 12000);
        await Send(exact, oversizedPrompt, 3008);
        Check(budgets[^1] == (12000, 3008 + 2048), "exact requests preserve context, visible output and the default thinking reserve");
        Console.WriteLine($"Passed F20 transport: {captures[0].Length} approved schemas, {captures[1].Length} compact brokers, strict native/textual fallback, scoped resolution, all three individually hidden broker controls.");
    }

    private static async Task VerifySandboxOutputApprovalAsync(IDxAiFunctionJsonService json)
    {
        var requests = new List<SessionSandboxRunRequest>();
        var python = new SessionSandboxLanguage("python", "hyperlight", "Python", "python", ".py");
        var backend = FixtureProxy.Create<ISessionSandboxExecutionService>((name, args) =>
        {
            if (name == "get_Languages")
                return new[] { python };
            if (name != "Start")
                throw new UnexpectedMethodException(name);
            var request = (SessionSandboxRunRequest)args![0]!;
            requests.Add(request);
            return new SessionSandboxRunSnapshot
            {
                RunId = Guid.NewGuid(), SessionId = request.SessionId, ProviderId = python.ProviderId,
                LanguageKey = python.Key, Runtime = python.Runtime, Status = "Queued", StartedUtc = DateTimeOffset.UtcNow
            };
        });
        var function = new RunSessionSandboxFunction(backend, json, NullLogger<RunSessionSandboxFunction>.Instance);
        using var schema = JsonDocument.Parse(function.Descriptor.ParameterSchemaJson);
        Check(schema.RootElement.GetProperty("properties").TryGetProperty("expectedStandardOutput", out _) &&
            schema.RootElement.GetProperty("properties").GetProperty("repairOfRunId").GetProperty("format").GetString() == "uuid" &&
            function.Descriptor.RequiresHumanConfirmation && !function.Descriptor.SupportsAutomaticInvocation,
            "The reviewed sandbox function advertises gated stdout checks and repairs.");
        var supplied = JsonSerializer.SerializeToElement(new { languageKey = "python", source = "print(10)", expectedStandardOutput = "10" });
        var denied = await function.InvokeAsync(new DxAiFunctionInvocationRequest { Parameters = supplied });
        Check(denied.Status == "HumanApprovalRequired" && requests.Count == 0,
            "Supplying stdout does not grant authorization to run the guest.");
        foreach (var parameters in new[]
        {
            supplied,
            JsonSerializer.SerializeToElement(new { languageKey = "python", source = "pass", expectedStandardOutput = "" }),
            JsonSerializer.SerializeToElement(new { languageKey = "python", source = "pass" })
        })
        {
            var queued = await function.InvokeAsync(new DxAiFunctionInvocationRequest { Parameters = parameters, UserConfirmed = true });
            Check(queued.Succeeded, "The reviewed DX function submits the source to the sandbox backend.");
        }
        Check(requests.Select(item => item.ExpectedStandardOutput).SequenceEqual(new string?[] { "10", "", null }),
            "The requested check, an empty-output check, and absence of verification stay distinct.");
        var original = Guid.NewGuid();
        var session = Guid.NewGuid();
        var repair = JsonSerializer.SerializeToElement(new
        {
            languageKey = "python", source = "print(2 * 5)", sessionId = session, repairOfRunId = original
        });
        var blocked = await function.InvokeAsync(new DxAiFunctionInvocationRequest { Parameters = repair });
        Check(blocked.Status == "HumanApprovalRequired" && requests.Count == 3,
            "A parent run ID cannot authorize a revised submission.");
        var approved = await function.InvokeAsync(new DxAiFunctionInvocationRequest { Parameters = repair, UserConfirmed = true });
        Check(approved.Succeeded && requests.Count == 4 && requests[^1].RepairOfRunId == original &&
            requests[^1].SessionId == session && requests[^1].ExpectedStandardOutput is null,
            "The reviewed repair lost its parent or supplied a replacement check.");
        Console.WriteLine("Passed separate DX approval for a source revision using the original check.");
        Console.WriteLine("Passed Hyperlight DX stdout contract: approval, exact comparison, blank comparison, and unchanged unchecked invocation.");
    }

    private static void Check(bool success, string label)
    {
        if (!success) throw new InvalidOperationException(label);
    }

    private sealed class PassThrough : IChatResponseFormatter, IChatResponseFormatterFactory, IChatProtocolResolver
    {
        public ChatResponseProtocol Resolve(OllamaCoreOptions options) => default;
        public IChatResponseFormatter Create(ChatResponseProtocol protocol, string? missingNotice = null) => this;
        public IEnumerable<string> AppendThinking(string text) => [text];
        public IEnumerable<string> AppendContent(string text) => [text];
        public IEnumerable<string> Complete() => [];
    }

    private sealed class DatabaseFactory(string path) : IDbContextFactory<LocalGptMemoryDbContext>
    {
        public LocalGptMemoryDbContext CreateDbContext() => new(new DbContextOptionsBuilder<LocalGptMemoryDbContext>()
            .UseSqlite($"Data Source={path};Pooling=False").Options);
    }

    private sealed class ReadFixture : IDxAiFunctionHandler
    {
        internal const string ExpectedValue = "Codex testing local fixture";
        internal int Calls { get; private set; }
        public DxaichatFunctionInfo Descriptor { get; } = new("codex.fixture.read", "GET", "/fixture", "Read a fixed fixture value", "{}", "Read-only fixture.",
            SupportsDirectInvocation: true, SupportsAutomaticInvocation: true);
        public Task<DxAiFunctionInvocationResult> InvokeAsync(DxAiFunctionInvocationRequest request, CancellationToken cancellationToken = default)
        {
            ++Calls;
            return Task.FromResult(new DxAiFunctionInvocationResult { Succeeded = true, Status = "Completed", Value = ExpectedValue });
        }
    }
}

public class FixtureProxy : DispatchProxy
{
    private Func<string, object?[]?, object?> handler = null!;

    public static T Create<T>(Func<string, object?[]?, object?> handler) where T : class
    {
        var proxy = Create<T, FixtureProxy>();
        ((FixtureProxy)(object)proxy).handler = handler;
        return proxy;
    }

    protected override object? Invoke(MethodInfo? method, object?[]? args) => handler(method!.Name, args);
}

internal sealed class UnexpectedMethodException(string name) : Exception(name);
