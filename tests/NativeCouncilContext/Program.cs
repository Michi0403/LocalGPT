using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LocalGPT.BusinessObjects;

var now = new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);
var scope = new CouncilExecutionIdentity(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid())
    { AllowProjectKnowledge = true, ProjectTopicId = Guid.NewGuid() };
var local = new LocalGptProjectTopic { Id = scope.ProjectTopicId.Value, ProjectId = scope.ProjectId!.Value, IsUserApproved = true };
var transport = new CouncilContextDelivery("consent test");
var methods = BindingFlags.Instance | BindingFlags.NonPublic;
var references = (Dictionary<Guid, string>)typeof(CouncilContextDelivery).GetProperty("References", methods)!.GetValue(transport)!;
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
var decisions = transport.Receipt.Decisions.Count;
Consider(sample, scope with { ProjectId = Guid.NewGuid() });
Consider(sample, scope with { ProjectTopicId = Guid.NewGuid() });
Consider(sample, scope with { AllowProjectKnowledge = false });
Check(transport.Receipt.Decisions.Count == decisions && references.Count == 1, "other scopes and disabled knowledge");

using var listener = new TcpListener(IPAddress.Loopback, 0);
listener.Start();
var endpoint = (IPEndPoint)listener.LocalEndpoint;
using var client = new HttpClient(new SocketsHttpHandler { UseProxy = false });
using var time = new CancellationTokenSource(TimeSpan.FromSeconds(15));

async Task<byte[]> Receive(int status)
{
    using var peer = await listener.AcceptTcpClientAsync(time.Token);
    await using var stream = peer.GetStream();
    using var header = new MemoryStream();
    var one = new byte[1];
    while (header.Length < 8192)
    {
        await stream.ReadExactlyAsync(one, time.Token);
        header.WriteByte(one[0]);
        if (header.Length >= 4 && header.GetBuffer().AsSpan((int)header.Length - 4, 4).SequenceEqual("\r\n\r\n"u8)) break;
    }
    var length = Encoding.ASCII.GetString(header.ToArray()).Split("\r\n")
        .Single(line => line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase));
    var bytes = new byte[int.Parse(length.Split(':')[1])];
    await stream.ReadExactlyAsync(bytes, time.Token);
    await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {status} Fixture\r\nContent-Length: 2\r\nConnection: close\r\n\r\n{{}}"), time.Token);
    return bytes;
}

async Task<CouncilContextTransmission> Send(string model, bool stream, string content, int budget,
    CouncilContextDelivery? source = null, int status = 200)
{
    source ??= transport;
    var received = Receive(status);
    using var request = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{endpoint.Port}/api/chat")
    {
        Content = new StringContent(JsonSerializer.Serialize(new { model, stream, messages = new[] { new { role = "user", content } },
            options = new { num_ctx = budget } }), Encoding.UTF8, "application/json")
    };
    var task = (Task<HttpResponseMessage>)typeof(CouncilContextDelivery).GetMethod("SendOllamaAsync", methods)!
        .Invoke(source, [client, request, HttpCompletionOption.ResponseHeadersRead, time.Token])!;
    using var response = await task;
    var bytes = await received;
    var receipt = source.Receipt.OllamaResponses.Last();
    Check(receipt.Status == status && receipt.RequestSha256 == Convert.ToHexString(SHA256.HashData(bytes)), "hash of independently received HTTP body");
    using var body = JsonDocument.Parse(bytes);
    var actual = body.RootElement.GetProperty("messages")[0].GetProperty("content").GetString();
    Check(actual == content && !actual.Contains("forbidden-"), "actual provider message");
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
var persisted = await NativeDatabaseContext.RunAsync();
var prepared = (Dictionary<Guid, string>)typeof(CouncilContextDelivery).GetProperty("References", methods)!.GetValue(persisted)!;
var sent = await Send("fixture", false, prepared.Values.Single(), 4096, persisted);
Check(sent.IncludedKnowledgeIds.SequenceEqual(prepared.Keys), "exact database-authorized reference observed in independent HTTP body");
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
Console.WriteLine($"Passed {count} Council context checks, including seven loopback HTTP requests.");

await NativeAssessmentRecovery.RunAsync();
