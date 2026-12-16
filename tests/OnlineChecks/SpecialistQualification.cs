using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;

internal sealed class SpecialistQualification : HttpMessageHandler, IOptionsMonitor<McpGatewayOptions>
{
    private const string Address = "https://192.168.10.11:51142/mcp";
    private const string Question = "What is six times nine?";
    private readonly Clock clock = new();
    private readonly Model model = new();
    private McpSpecialistFunction specialist = null!;
    private int requests, calls;
    private bool offline, tamper, disconnect, interrupted;
    public McpGatewayOptions CurrentValue { get; } = new()
    {
        Enabled = true, SpecialistOnly = true, AllowAutomaticFunctionInvocation = true,
        SpecialistModel = "trained:1", SpecialistDigest = new string('a',64), SpecialistTopic = "Arithmetic"
    };
    public McpGatewayOptions Get(string? name) => CurrentValue;
    public IDisposable? OnChange(Action<McpGatewayOptions,string?> listener) => null;

    internal async Task RunAsync(OnlineSources store, IDataProtectionProvider protection)
    {
        using var runtime = new McpSpecialistRuntime(model);
        specialist = new(this, runtime);
        using var source = new SourceHttp(this);
        var health = new McpPeerAvailability(clock);
        var client = new McpClientService(source, store, protection, health);
        var handler = new McpClientCall(client);
        var token = CancellationToken.None;
        var direct = await specialist.InvokeAsync(new() { Parameters = JsonSerializer.SerializeToElement(new
            { question = Question, revision = CurrentValue.SpecialistDigest }), AutomaticInvocation = true }, token);
        Require(!direct.Succeeded && model.Generations == 0);
        foreach (var bad in new[] { "https://127.0.0.1/mcp", "http://192.168.1.8/mcp", "https://169.254.169.254/mcp",
            "https://192.168.1.8/mcp?token=bad", "https://docs.example/mcp", "https://10.2.3.4/user/../mcp",
            "https://user@192.168.0.1/mcp", "https://172.32.0.1/mcp", "https://8.8.8.8/mcp" })
            await Reject(() => client.InspectAsync("lab", bad, Fixture.Fake, token, true));
        await Reject(() => client.InspectAsync("lab", Address, Fixture.Fake, token));
        await Reject(() => client.InspectAsync("lab", Address, "", token, true));
        Require(requests == 0);
        var review = await client.InspectAsync("lab", Address, Fixture.Fake, token, true);
        client.Pair(review, new HashSet<string> { McpSpecialistFunction.ToolName });
        var pair = client.Pairs().Single();
        JsonElement Args(object arguments) => JsonSerializer.SerializeToElement(new
            { server = "lab", revision = pair.Revision, tool = McpSpecialistFunction.ToolName, arguments });
        var input = Args(new { question = Question });
        Require(pair.LocalGptPeer && client.Prepare(Args(new { question = Question, model = "other" })) == null);
        Require(client.Prepare(Args(new { question = new string('a',2001) })) == null);
        var plan = client.Prepare(input)!;
        var result = await client.ExecuteAsync(plan, token);
        Require(JsonSerializer.Deserialize<McpSpecialistRuntime.Answer>(result)?.Text == "54" && model.Generations == 1);
        tamper = true;
        await Reject(() => client.ExecuteAsync(plan, token));
        tamper = false;
        CurrentValue.SpecialistTopic = "Different expertise";
        await Reject(() => client.ExecuteAsync(plan, token));
        CurrentValue.SpecialistTopic = "Arithmetic";
        Require(model.Generations == 2);
        offline = true;
        var operation = handler.PrepareRemote(input)!;
        Require((await operation.Dispatch(token)).Status == "PeerUnavailable");
        var seen = requests;
        offline = false;
        client = new McpClientService(source, store, protection, health);
        Require(client.IsPaused(pair) && (await operation.Dispatch(token)).Status == "PeerUnavailable" && requests == seen);
        clock.Advance();
        Require(!client.IsPaused(pair) && (await operation.Dispatch(token)).Succeeded && model.Generations == 3);
        disconnect = true;
        var previous = calls;
        Require((await operation.Dispatch(token)).Status == "PeerUnavailable" && calls == previous + 1);
        Require((await operation.Dispatch(token)).Status == "PeerUnavailable" && calls == previous + 1);
        disconnect = false;
        clock.Advance();
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        try { await operation.Dispatch(cancel.Token); throw new Exception("Cancellation not observed."); }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
        Require(!client.IsPaused(pair));
        interrupted = true;
        Require((await operation.Dispatch(token)).Status == "PeerUnavailable");
        interrupted = false;
        clock.Advance();
        model.ChangeAfterGeneration = true;
        Require((await operation.Dispatch(token)).Status == "PeerUnavailable" && model.Generations == 4);
        clock.Advance();
        Require((await operation.Dispatch(token)).Status == "PeerUnavailable" && model.Generations == 4);
        client.Remove(pair.Revision);
        Console.WriteLine("Passed trained MCP peer allowlist, isolated inference, hashes, offline cooldown, recovery, cancellation, no replay and revision drift.");
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        ++requests;
        Require(request.RequestUri!.AbsoluteUri == Address && request.Headers.Authorization?.Parameter == Fixture.Fake);
        if (offline) throw new HttpRequestException();
        if (interrupted) throw new OperationCanceledException();
        var body = await request.Content!.ReadFromJsonAsync<JsonElement>(token);
        var method = body.GetProperty("method").GetString();
        if (method == "notifications/initialized") return new(HttpStatusCode.Accepted);
        object result;
        if (method == "initialize") result = new { protocolVersion = "2025-11-25", capabilities = new { tools = new { } } };
        else if (method == "tools/list") result = new { tools = new[] { new { name = specialist.Descriptor.Name,
            inputSchema = JsonSerializer.Deserialize<JsonElement>(specialist.Descriptor.ParameterSchemaJson) } } };
        else
        {
            Require(method == "tools/call");
            ++calls;
            if (disconnect) throw new HttpRequestException();
            var response = await specialist.InvokeAsync(new()
            {
                AuthenticatedSpecialist = true, AutomaticInvocation = true,
                Parameters = body.GetProperty("params").GetProperty("arguments")
            }, token);
            if (tamper && response.Value is McpSpecialistRuntime.Answer answer)
                response.Value = answer with { Text = "55" };
            result = new { isError = !response.Succeeded, structuredContent = response };
        }
        return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { jsonrpc="2.0", id=body.GetProperty("id"), result }) };
    }

    private sealed class Model : HttpMessageHandler
    {
        internal int Generations;
        internal bool ChangeAfterGeneration;
        private string digest = new('a',64);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Require(request.RequestUri!.Host == "127.0.0.1" && request.Headers.Authorization == null);
            if (request.RequestUri.AbsolutePath == "/api/tags")
                return new(HttpStatusCode.OK) { Content=JsonContent.Create(new { models=new[] { new { name="trained:1",digest } } }) };
            Require(request.RequestUri.AbsolutePath == "/api/generate");
            var arg = await request.Content!.ReadFromJsonAsync<JsonElement>(token);
            Require(arg.GetProperty("prompt").GetString() == Question && arg.GetProperty("model").GetString()=="trained:1" &&
                arg.EnumerateObject().Count()==4 && arg.GetProperty("options").GetProperty("num_predict").GetInt32()==384);
            Generations++;
            if (ChangeAfterGeneration) digest = new('b',64);
            return new(HttpStatusCode.OK) { Content=JsonContent.Create(new { model="trained:1",response="54",done=true,eval_count=1 }) };
        }
    }

    private sealed class Clock : TimeProvider
    {
        private long now;
        public override long GetTimestamp() => now;
        internal void Advance() => now += TimestampFrequency * 31;
    }

    private static void Require(bool value, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!value) throw new Exception($"Specialist qualification failed at line {line}.");
    }

    private static async Task Reject(Func<Task> action)
    {
        try { await action(); }
        catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException) { return; }
        throw new Exception("Expected a denied specialist action.");
    }
}
