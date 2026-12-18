using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Services;
using Microsoft.Extensions.Logging.Abstractions;

if (args is ["--reopen-native-fixture", var run, var digest])
{
    await NativeAssessmentRecovery.VerifyRecoveryAsync(Guid.ParseExact(run, "N"), digest);
    return;
}
if (args is ["--reopen-learnbase-fixture", var reviewId, var reviewDigest, "interrupt" or "approved" or "revoked" or "baseline" or "assisted"])
{
    await NativeDatabaseContext.VerifyReopenAsync(Guid.ParseExact(reviewId, "N"), reviewDigest, args[3]);
    return;
}

var now = new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);
var scope = new CouncilExecutionIdentity(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid())
    { AllowProjectKnowledge = true, ProjectTopicId = Guid.NewGuid() };
var local = new LocalGptProjectTopic { Id = scope.ProjectTopicId.Value, ProjectId = scope.ProjectId!.Value, IsUserApproved = true };
var transport = new CouncilContextDelivery("consent test");
var methods = BindingFlags.Instance | BindingFlags.NonPublic;
var references = NativeDatabaseContext.Prepared(transport);
var count = 0;

void Check(bool valid, string description)
{
    if (!valid) throw new InvalidOperationException(description);
    count++;
}

LocalGptProjectTopicKnowledgeLink Candidate(string content)
{
    var entry = new CouncilKnowledgeEntry { IsUserApproved = true, VerificationStatus = "SourceBacked",
        ReviewStatus = "Current", Source = "controlled source", Topic = "transport fixture", Content = content };
    var fingerprint = (string)typeof(CouncilKnowledgeEntry).GetMethod("CouncilConsentFingerprint", methods)!.Invoke(entry, null)!;
    return new LocalGptProjectTopicKnowledgeLink { ProjectTopic = local, ProjectTopicId = local.Id,
        KnowledgeEntry = entry, KnowledgeEntryId = entry.Id, LinkedByHuman = true,
        CouncilContextConsentJson = JsonSerializer.Serialize(new CouncilContextConsent(1, fingerprint, scope.ProjectRevisionId, "Judge")) };
}

void Consider(LocalGptProjectTopicKnowledgeLink link, CouncilExecutionIdentity? selected = null, string role = "Judge", int budget = 8192)
{
    typeof(CouncilContextDelivery).GetMethod("Consider", methods)!.Invoke(transport, [link, selected ?? scope, role, now, budget]);
}

void Excluded(string label, Action<LocalGptProjectTopicKnowledgeLink> mutate, string reason)
{
    var sample = Candidate($"forbidden-{label}");
    mutate(sample);
    Consider(sample);
    Check(!references.ContainsKey(sample.KnowledgeEntryId) && transport.Receipt.Decisions.Last().Reason == reason, label);
}

var positive = Candidate("approved local fixture");
Consider(positive);
Check(references.Count == 1 && references.ContainsKey(positive.KnowledgeEntryId), "positive consent");
var current = transport.Receipt.Decisions.Single();
var legacyJson = JsonSerializer.Serialize(new { current.TopicId, current.KnowledgeId, current.ContentSha256, current.Reason });
var legacy = JsonSerializer.Deserialize<CouncilContextDecision>(legacyJson);
Check(current.ConsentSha256 is { Length: 64 } && legacy == (current with { ConsentSha256 = null }) &&
    JsonSerializer.Serialize(legacy) == legacyJson, "legacy receipt keeps its shape without inventing consent");
Excluded("missing", link => link.CouncilContextConsentJson = null, "No valid Council consent");
Excluded("invalid JSON", link => link.CouncilContextConsentJson = "{", "No valid Council consent");
Excluded("automated link", link => link.LinkedByHuman = false, "No valid Council consent");
Excluded("superseded", link => link.KnowledgeEntry!.SupersededByKnowledgeId = Guid.NewGuid(), "No current approval");
Excluded("expired", link => link.KnowledgeEntry!.ExpiresAtUtc = now, "No current approval");
Excluded("stale", link => link.KnowledgeEntry!.StalenessReason = "changed", "No current approval");
Excluded("archived", link => link.KnowledgeEntry!.IsArchived = true, "No current approval");
Excluded("revoked", link => link.KnowledgeEntry!.IsUserApproved = false, "No current approval");
Excluded("unverified", link => link.KnowledgeEntry!.VerificationStatus = "Unverified", "No current approval");
Excluded("edited", link => link.KnowledgeEntry!.Content += "!", "Knowledge changed since consent");
var sample = Candidate("forbidden-scope");
Consider(sample, scope with { ProjectRevisionId = Guid.NewGuid() });
Check(transport.Receipt.Decisions.Last().Reason == "Different project revision", "revision scope");
Consider(sample, role: "Writer");
Check(transport.Receipt.Decisions.Last().Reason == "Different role", "role scope");
Consider(sample, budget: 4);
Check(transport.Receipt.Decisions.Last().Reason == "Reference budget exceeded", "budget control");
Check(transport.Receipt.Decisions.Skip(1).All(item => item.ConsentSha256 is null), "excluded references retain no grant hash");
var decisions = transport.Receipt.Decisions.Count;
Consider(sample, scope with { ProjectId = Guid.NewGuid() });
Consider(sample, scope with { ProjectTopicId = Guid.NewGuid() });
Consider(sample, scope with { AllowProjectKnowledge = false });
Check(transport.Receipt.Decisions.Count == decisions && references.Count == 1, "other scopes and disabled knowledge");

using var listener = new TcpListener(IPAddress.Loopback, 0);
listener.Start();
var endpoint = (IPEndPoint)listener.LocalEndpoint;
using var client = new HttpClient(new SocketsHttpHandler { UseProxy = false });

const string stockQuestion = NativeDatabaseContext.StockQuestion;
// Freeze one client-side answer key for both arms. Withholding the reference must not change the key.
var stockKey = NativeDatabaseContext.StockKey;
var assessment = new NutsBenchmarkAssessment(null!, null!, NullLogger<NutsBenchmarkAssessment>.Instance);
var scoreStock = typeof(NutsBenchmarkAssessment).GetMethod("AssessAnswer", methods)!
    .CreateDelegate<Func<string, IReadOnlyDictionary<string, JsonElement>, (bool FormatValid, bool Correct)>>(assessment);
Check(scoreStock("""{"sum":14}""", stockKey) == (true, false), "wrong total cannot pass");
Check(scoreStock("""{"sum":14,"sum":15}""", stockKey) == (false, false), "conflicting totals cannot pass");
Check(scoreStock("I cannot answer.", stockKey) == (false, false), "a refusal cannot supply the sum");

// Only the bytes that reached the loopback provider are available for this calculation.
static byte[] SimulateStockReply(JsonElement request)
{
    var messages = request.GetProperty("messages").EnumerateArray().ToArray();
    if (request.GetProperty("stream").GetBoolean() || request.GetProperty("options").GetProperty("num_ctx").GetInt32() != 4096 ||
        messages.Length is not (1 or 2) || messages.Any(message => message.GetProperty("role").GetString() != "user") ||
        messages[^1].GetProperty("content").GetString() != stockQuestion)
        throw new InvalidDataException("Unexpected stock question or context.");
    int? sum = null;
    if (messages.Length == 2)
    {
        var content = messages[0].GetProperty("content").GetString()!;
        using var excerpt = JsonDocument.Parse(content.Split('\n', 2)[1]);
        var values = excerpt.RootElement.GetProperty("Content").GetString()!;
        sum = values.Split(' ').Sum(int.Parse);
    }
    var answer = JsonSerializer.Serialize(new { sum });
    return JsonSerializer.SerializeToUtf8Bytes(new { message = new { role = "assistant", content = answer }, done = true });
}

async Task<byte[]> Receive(int status, CancellationToken token)
{
    using var peer = await listener.AcceptTcpClientAsync(token);
    await using var stream = peer.GetStream();
    using var header = new MemoryStream();
    var one = new byte[1];
    while (header.Length < 8192)
    {
        await stream.ReadExactlyAsync(one, token);
        header.WriteByte(one[0]);
        if (header.Length >= 4 && header.GetBuffer().AsSpan((int)header.Length - 4, 4).SequenceEqual("\r\n\r\n"u8)) break;
    }
    var length = Encoding.ASCII.GetString(header.ToArray()).Split("\r\n")
        .Single(line => line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase));
    var bytes = new byte[int.Parse(length.Split(':')[1])];
    await stream.ReadExactlyAsync(bytes, token);
    using var request = JsonDocument.Parse(bytes);
    var reply = request.RootElement.GetProperty("model").GetString() == "stock-fixture"
        ? SimulateStockReply(request.RootElement) : "{}"u8.ToArray();
    await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {status} Fixture\r\nContent-Length: {reply.Length}\r\nConnection: close\r\n\r\n"), token);
    await stream.WriteAsync(reply, token);
    return bytes;
}

async Task<CouncilContextTransmission> Send(string model, bool stream, string content, int budget,
    CouncilContextDelivery? source = null, int status = 200, bool? stockAuthorized = null)
{
    source ??= transport;
    IEnumerable<string> messages = model == "stock-fixture" ? NativeDatabaseContext.Prepared(source).Values.Append(content) : [content];
    using var time = new CancellationTokenSource(TimeSpan.FromSeconds(15));
    var received = Receive(status, time.Token);
    using var request = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{endpoint.Port}/api/chat")
    {
        Content = new StringContent(JsonSerializer.Serialize(new { model, stream, messages = messages.Select(text => new { role = "user", content = text }),
            options = new { num_ctx = budget } }), Encoding.UTF8, "application/json")
    };
    var task = (Task<HttpResponseMessage>)typeof(CouncilContextDelivery).GetMethod("SendOllamaAsync", methods)!
        .Invoke(source, [client, request, HttpCompletionOption.ResponseHeadersRead, time.Token])!;
    using var response = await task;
    var bytes = await received;
    if (model == "stock-fixture")
    {
        using var reply = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(time.Token));
        var message = reply.RootElement.GetProperty("message");
        Check(reply.RootElement.GetProperty("done").GetBoolean() && message.GetProperty("role").GetString() == "assistant",
            "completed stock answer");
        var text = message.GetProperty("content").GetString()!;
        Check(stockAuthorized.HasValue && scoreStock(text, stockKey) == (true, stockAuthorized.Value),
            "NUTS must credit only the reference-backed total against the frozen key");
        using var answer = JsonDocument.Parse(text);
        var sum = answer.RootElement.GetProperty("sum");
        Check(stockAuthorized is true ? sum.GetInt32() == 15 : stockAuthorized is false && sum.ValueKind == JsonValueKind.Null,
            "independent stock answer and withheld-reference control");
    }
    var receipt = source.Receipt.OllamaResponses.Last();
    Check(receipt.Status == status && receipt.RequestSha256 == Convert.ToHexString(SHA256.HashData(bytes)), "hash of independently received HTTP body");
    using var body = JsonDocument.Parse(bytes);
    var actual = body.RootElement.GetProperty("messages").EnumerateArray()
        .Select(message => message.GetProperty("content").GetString()!).ToArray();
    Check(actual.SequenceEqual(messages) && actual.All(text => !text.Contains("forbidden-")), "actual provider messages");
    return receipt;
}

var first = await Send("one", false, references.Values.Single(), 4096);
var reorderedRoute = await Send("two", true, references.Values.Single(), 4096);
var reduced = await Send("two", true, references.Values.Single(), 1024);
var omitted = await Send("one", false, "request without project reference", 4096);
Check(first.IncludedKnowledgeIds.SequenceEqual([positive.KnowledgeEntryId]) && omitted.IncludedKnowledgeIds.Length == 0,
    "transport differentiates preparation and actual receipt after omission");
Check(first.InputConditionsSha256?.Length == 64 && reorderedRoute.InputConditionsSha256 == first.InputConditionsSha256 &&
    reduced.InputConditionsSha256 != first.InputConditionsSha256 && omitted.InputConditionsSha256 != first.InputConditionsSha256,
    "same inputs across models and streams, changed settings or content");
var audit = JsonSerializer.Serialize(transport.Receipt);
Check(!audit.Contains("approved local fixture") && !audit.Contains("forbidden-"), "redacted durable receipt");
var stockRequests = new List<CouncilContextTransmission>();
await NativeDatabaseContext.RunAsync(async (persisted, authorized) =>
{
    Check(stockRequests.Count < 3 && authorized == (stockRequests.Count == 1) &&
        persisted.Receipt.OllamaResponses.Count == 0, "fresh baseline, intervention and revocation only");
    var prepared = NativeDatabaseContext.Prepared(persisted);
    var conditions = NativeDatabaseContext.Stock;
    var sent = await Send(conditions.Route.RouteKey, conditions.Stream, stockQuestion, conditions.ContextTokens, persisted, stockAuthorized: authorized);
    Check(sent.IncludedKnowledgeIds.Length == (authorized ? 1 : 0) && sent.IncludedKnowledgeIds.SequenceEqual(prepared.Keys),
        "only the current database-authorized reference reached the provider");
    Check(sent.InputConditionsSha256?.Length == 64, "stock request identity");
    Check(persisted.Receipt.OllamaResponses.Count == conditions.Attempts && conditions.Attempts == 1, "one request per stock condition");
    stockRequests.Add(sent);
});
Check(stockRequests is [var baseline, var assisted, var revoked] &&
    baseline.RequestSha256 == revoked.RequestSha256 && baseline.InputConditionsSha256 == revoked.InputConditionsSha256 &&
    baseline.InputConditionsSha256 != assisted.InputConditionsSha256, "revocation restores the exact no-context input");
var failure = typeof(CouncilContextDelivery).GetMethod("TransportFailure", methods)!;
var route = new NutsRouteRevision("fixture", "fixture-revision");
Check(failure.Invoke(transport, [route, true]) == null, "ambiguous request history cannot yield a planning failure");
foreach (var code in new[] { 503, 504 })
{
    var rejected = new CouncilContextDelivery("failure fixture");
    Check(failure.Invoke(rejected, [route, false]) == null, "skipped request cannot be measured");
    var receipt = await Send("fixture", false, "request without project reference", 4096, rejected, code);
    var outcome = JsonSerializer.SerializeToElement(failure.Invoke(rejected, [route, false]));
    Check(receipt.InputConditionsSha256 == omitted.InputConditionsSha256 &&
        outcome.GetProperty("InputSha256").GetString() == omitted.InputConditionsSha256 &&
        outcome.GetProperty("TimedOut").GetBoolean() == (code == 504) &&
        outcome.GetProperty("Route").Deserialize<NutsRouteRevision>() == route, "terminal response preserves input, route and failure type");
    Check(failure.Invoke(rejected, [route with { ModelRevision = "" }, false]) == null, "unidentified route cannot issue a failure");
}
Console.WriteLine($"Passed {count} Council context checks, including nine loopback HTTP requests.");

await NativeAssessmentRecovery.RunAsync();
