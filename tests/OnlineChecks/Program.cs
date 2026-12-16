using System.Net;
using System.Text;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using LocalGPT.Learning;
using LocalGPT.Services;
using Microsoft.AspNetCore.DataProtection;

using var root = new TestProfile();
IPlatformRuntimeService platform = OperatingSystem.IsWindows()
    ? new WindowsPlatformRuntimeService() : new UnixPlatformRuntimeService();
if (args is ["--devexpress-discovery"])
{
    using var transport = new SourceHttp(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build());
    var discovery = new McpClientService(transport, new OnlineSources(root, platform), new EphemeralDataProtectionProvider());
    var result = await discovery.InspectAsync("docs", McpClientService.DevExpress, "", CancellationToken.None);
    Require(result.Tools.Length > 0 && discovery.Pairs().Length == 0);
    Console.WriteLine($"DevExpress advertised {result.Tools.Length} tools. Discovery only, no pairing or calls.");
    return;
}

using var fixture = new Fixture();
using var http = new SourceHttp(fixture);
var store = new OnlineSources(root, platform);
var exchange = new LearningExchange(root);
var downloads = new TrainingDownloads(store, http, exchange);
var token = CancellationToken.None;

foreach (var value in new[] { "https://127.0.0.1/mcp", "http://host.example/mcp", "https://a:b@host.example/mcp",
    "https://host.example/mcp?token=no", "https://host.example/mcp#fragment", "https://[::1]/" })
    await Reject(() => Task.FromResult(http.Endpoint(value, true)));
foreach (var value in new[] { "127.0.0.1", "::ffff:192.168.1.1", "169.254.169.254", "fc00::1", "10.1.2.3" })
    Require(!http.Public(IPAddress.Parse(value)));

const string source = "https://sample.example/packs/catalog.json";
downloads.Subscribe(source);
Require(new TrainingDownloads(new OnlineSources(root, platform), http, exchange).Sources().SequenceEqual([TrainingDownloads.Official, source]));
Require(fixture.Requests == 0);
var view = await downloads.ReadAsync(source, token);
var first = view.Catalog.Packs.First();
Require(first.Matches("test/base", "abc", "RTX 3060", first.Scenario, "1.0.0", "examples"));
Require(!first.Matches("", "", "", "other", "", ""));
var pinned = first with { Model = "test/base", Revision = "abc", Hardware = ["RX 7900 XTX"], Format = "mlx" };
Require(!pinned.Matches("test/base", "abc", "RTX 3060", "", "", ""));
Require(!pinned.Matches("test/base", "new", "", "", "", ""));
Require(!pinned.Matches("another", "", "", "", "", ""));
Require(!pinned.Matches("", "", "", "", "2.0.0", ""));
var invalid = first with { Id = "../bad" };
await Reject(() => Task.FromResult(TrainingCatalog.Parse(JsonSerializer.SerializeToUtf8Bytes(
    new TrainingCatalog(1, [invalid]), TrainingCatalog.Json))));
var model = new LocalAiModelInstallation { ModelId = "test/base", Revision = new string('a', 40),
    LocalPath = Directory.CreateDirectory(Path.Combine(root.Path, "test-model")).FullName };
File.WriteAllBytes(Path.Combine(model.LocalPath, "model.safetensors"), [1, 2, 3]);
foreach (var pack in view.Catalog.Packs.Where(p => p.Examples))
{
    var staged = await downloads.DownloadAsync(view, pack, token);
    var review = await exchange.PreviewAsync(model, staged.Folder, LearningExchange.Operation.Import, staged.Metadata, token);
    Require(review.Examples?.Rows == pack.Rows && review.Examples.Repeats == 0);
    await Reject(() => exchange.CommitAsync(model, review, true, false, token));
}
var count = exchange.Incoming().Count;
fixture.Tamper = true;
await Reject(() => downloads.DownloadAsync(view, first, token));
Require(exchange.Incoming().Count == count);
downloads.Remove(source);
await Reject(() => downloads.DownloadAsync(view, first, token));
Console.WriteLine("Passed catalog validation, persistence, matching, both real pack previews, consent and tamper checks.");

var protection = new EphemeralDataProtectionProvider();
var clients = new McpClientService(http, store, protection);
var reviewPair = await clients.InspectAsync("docs", "https://docs.example/mcp", Fixture.Fake, token);
Require(clients.Pairs().Length == 0 && reviewPair.Tools.Length == 2 && fixture.Calls == 0);
clients.Pair(reviewPair, new HashSet<string> { "lookup" });
var subscriptions = Path.Combine(root.Path, "online-sources.json");
Require(!File.ReadAllText(subscriptions).Contains(Fixture.Fake));
if (!OperatingSystem.IsWindows())
    Require(File.GetUnixFileMode(subscriptions) == (UnixFileMode.UserRead | UnixFileMode.UserWrite));
clients = new McpClientService(http, new OnlineSources(root, platform), protection);
var handler = new McpClientCall(clients);
var revision = clients.Pairs().Single().Revision;
JsonElement Proposed(string tool) => JsonSerializer.SerializeToElement(new
    { server = "docs", revision, tool, arguments = new { term = "sample" } });
Require(handler.PrepareRemote(Proposed("other")) == null && handler.GetPayloadSchema(Proposed("lookup")) != null);
Require(!handler.Descriptor.SupportsAutomaticInvocation && handler.Descriptor.RequiresHumanConfirmation);
var response = await handler.InvokeAsync(new() { Parameters = Proposed("lookup") }, token);
Require(response.Status == "ApprovalRequired" && fixture.Calls == 0);
var plan = clients.Prepare(Proposed("lookup"))!;
var selected = new McpServerSelection { Mode = McpAccessMode.Selected, Revisions = [revision] };
var empty = new McpServerSelection { Mode = McpAccessMode.Selected };
var all = new McpServerSelection();
var none = new McpServerSelection { Mode = McpAccessMode.None };
Require(all.Intersect(selected).Allows(revision) && selected.Intersect(all).Allows(revision));
Require(!empty.Intersect(all).Allows(revision) && !all.Intersect(none).Allows(revision));
Require(!selected.Intersect(none).Allows(revision) && !selected.Allows(reviewPair.Revision));
var beforeDenied = fixture.Requests;
await Reject(() => clients.ExecuteAsync(plan, token, _ => Task.FromResult(false)));
Require(fixture.Requests == beforeDenied && fixture.Calls == 0);
var checks = 0;
await Reject(() => clients.ExecuteAsync(plan, token, _ => Task.FromResult(++checks == 1)));
Require(checks == 2 && fixture.Calls == 0);
Console.WriteLine("Passed inherited, empty, none and selected MCP access, and revocation before transport or after discovery.");
Require(await clients.ExecuteAsync(plan, token) == "sample output" && fixture.Calls == 1);
fixture.Drift = true;
await Reject(() => clients.ExecuteAsync(plan, token));
store.Update(s => s with { Servers = [s.Servers.Single() with { Endpoint = "https://other.example/mcp" }] });
Require(clients.Prepare(Proposed("lookup")) == null);
clients.Remove(clients.Pairs().Single().Revision);
Require(clients.Pairs().Length == 0);
clients.Pair(await clients.InspectAsync("docs", "https://docs.example/mcp", Fixture.Fake, token), new HashSet<string> { "lookup" });
Require(!selected.Allows(clients.Pairs().Single().Revision));
clients.Remove(clients.Pairs().Single().Revision);
Require(handler.PrepareRemote(Proposed("lookup")) == null);
var before = fixture.Requests;
await Reject(() => clients.ExecuteAsync(plan, token));
Require(fixture.Calls == 1 && fixture.Requests == before);
Console.WriteLine("Passed simulated MCP JSON and SSE, session binding, protected token, selection, direct call refusal, changed schema and revocation.");

await new SpecialistQualification().RunAsync(store, protection);

static void Require(bool good)
{
    if (!good) throw new Exception("Unexpected online service behavior.");
}

static async Task Reject(Func<Task> action)
{
    try { await action(); }
    catch (Exception e) when (e is InvalidDataException or InvalidOperationException or JsonException) { return; }
    throw new Exception("A rejected operation was accepted.");
}

internal sealed class TestProfile : ILocalGptApplicationPathService, IDisposable
{
    internal string Path { get; } = Directory.CreateTempSubdirectory("localgpt-sources-").FullName;
    public LocalGptApplicationPathLayout GetLayout() => new() { UserDataRoot = Path };
    public LocalGptApplicationPathLayout EnsureAndDocumentLayout() => GetLayout();
    public string BuildKnowledgeSummary() => "";
    public void Dispose() => Directory.Delete(Path, true);
}

internal sealed class Fixture : HttpMessageHandler
{
    internal const string Fake = "synthetic-token-for-tests";
    internal bool Tamper, Drift;
    internal int Requests, Calls;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        Requests++;
        var uri = request.RequestUri!;
        if (uri.Host == "sample.example" && request.Method == HttpMethod.Get && uri.AbsolutePath.StartsWith("/packs/") &&
            uri.Query == "" && request.Headers.Authorization == null)
        {
            var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Training", uri.AbsolutePath[7..]));
            if (Tamper) bytes[0] ^= 1;
            return new(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
        }
        if (uri.AbsoluteUri != "https://docs.example/mcp" || request.Headers.Authorization?.Parameter != Fake ||
            request.Method != HttpMethod.Post) throw new Exception("Unapproved test request.");
        var msg = JsonSerializer.Deserialize<JsonElement>(await request.Content!.ReadAsStringAsync(token));
        var method = msg.GetProperty("method").GetString();
        if (method != "initialize" && (request.Headers.GetValues("Mcp-Session-Id").Single() != "fixture" ||
            request.Headers.GetValues("MCP-Protocol-Version").Single() != "2025-11-25")) throw new Exception();
        if (method == "notifications/initialized" && !msg.TryGetProperty("id", out _)) return new(HttpStatusCode.Accepted);
        object result;
        if (method == "initialize") result = new { protocolVersion = "2025-11-25", capabilities = new { tools = new { } } };
        else if (method == "tools/list")
            result = new { tools = new[] { "lookup", "other" }.Select(name => new { name,
                inputSchema = new { type = "object", properties = new { term = new { type = Drift ? "integer" : "string" } } } }) };
        else if (method == "tools/call" && msg.GetProperty("params").GetProperty("name").GetString() == "lookup")
        {
            Calls++;
            result = new { content = new[] { new { type = "text", text = "sample output" } } };
        }
        else throw new Exception("Unexpected MCP method.");
        var body = JsonSerializer.Serialize(new { jsonrpc = "2.0", id = msg.GetProperty("id").GetInt32(), result });
        var reply = new HttpResponseMessage(HttpStatusCode.OK);
        if (method == "initialize") reply.Headers.Add("Mcp-Session-Id", "fixture");
        reply.Content = method == "tools/call" ? new StringContent($": note\r\ndata: {body}\r\n\r\n", Encoding.UTF8, "text/event-stream")
            : new StringContent(body, Encoding.UTF8, "application/json");
        return reply;
    }
}
