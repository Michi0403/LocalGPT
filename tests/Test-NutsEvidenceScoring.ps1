[CmdletBinding()]
param(
    [string]$HistoricalReport,
    [string]$PublisherAssembly,
    [string]$LocalGptAssembly,
    [string]$LegacyEvidenceRoot
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repository = Split-Path -Parent $PSScriptRoot
$scorer = Join-Path $repository 'src/LocalGPT/Services/ProviderBenchmarkAnswerChecks.cs'
$stage = Join-Path ([IO.Path]::GetTempPath()) ('localgpt-nuts-evidence-' + [Guid]::NewGuid().ToString('N'))
$dotnet = (Get-Command dotnet -CommandType Application).Source
try {
    New-Item -ItemType Directory -Path $stage | Out-Null
    Copy-Item -LiteralPath $scorer -Destination $stage
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'OneWireInteraction/TypedWorksheetFixture.cs') -Destination $stage
    @'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
  </PropertyGroup>
  <ItemGroup>
    <FrameworkReference Include="Microsoft.AspNetCore.App" />
  </ItemGroup>
</Project>
'@ | Set-Content -LiteralPath (Join-Path $stage 'EvidenceChecks.csproj') -Encoding UTF8

    @'
using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text.Json;
using System.Linq.Expressions;
using LocalGPT.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

var checks = new ProviderBenchmarkAnswerChecks();
const BenchmarkAnswerCheck loop = BenchmarkAnswerCheck.CSharpLoopBound;
const BenchmarkAnswerCheck settings = BenchmarkAnswerCheck.StructuredSettings;
const string valid = """{"contextTokens":4096,"outputTokens":256,"parallelModels":1,"reason":"Conservative"}""";

Require(checks.Check(loop, "Off-by-one: replace for (int i = 1; i < 5; i++) with for (int i = 1; i <= 5; i++).") == true,
    "A quoted bug followed by the inclusive repair must pass.");
Require(checks.Check(loop, checks.ToSemanticText("for (var j = 1; j &lt; 6; ++j)", true)) == true,
    "The HTML-encoded exclusive 6 repair must pass.");
Require(checks.Check(loop, "C# for loop sum bug 1 2 3 4 5 inclusive <= 5. Use for (var i = 1; i < 5; i++).") == false,
    "Correct keywords cannot override the proposed wrong loop bound.");
Require(checks.Check(loop, "for (var i = 1; i <= 5; other++)") == false, "The increment must change the loop variable.");
Require(checks.Check(loop, "for (var i = 1; i <= 5; i+ +)") == false, "A split increment token must fail.");
Require(checks.Check(loop, "for (var i = 1; i <= 5; i++) then for (var i = 1; i < 5;") == false,
    "A later incomplete proposed header must fail.");
Require(SumWrongControl() == 10 && SumInclusiveControl() == 15 && SumExclusiveControl() == 15,
    "The independently compiled wrong and corrected control loops must return 10, 15 and 15.");

Require(checks.Check(settings, valid) == true, "Valid settings must pass.");
var fence = new string((char)96, 3);
Require(checks.Check(settings, fence + "json\r\n" + valid + "\r\n" + fence) == true, "A fenced CRLF object must pass.");
Require(checks.Check(settings, valid[..^1]) == false, "Truncated settings must fail.");
Require(checks.Check(settings, valid.Replace("4096", "\"4096\"")) == false, "String token counts must fail.");
Require(checks.Check(settings, valid.Replace("256", "4097")) == false, "Output cannot exceed context.");
Require(checks.Check(settings, valid.Replace("\"parallelModels\":1", "\"parallelModels\":1,\"parallelModels\":1")) == false,
    "Duplicate keys must fail.");
Require(checks.Check(settings, valid.Replace("Conservative", "  ")) == false, "An empty reason must fail.");
Console.WriteLine("PASS: deterministic corrected and wrong loop bounds, compiled C# controls, strict JSON and malformed controls.");

if (args.Length > 0 && args[0] != "-")
{
    var reportPath = Path.GetFullPath(args[0]);
    var evidenceRoot = Directory.GetParent(Path.GetDirectoryName(reportPath)!)!.FullName;
    using var archive = JsonDocument.Parse(File.ReadAllText(reportPath));
    var tasks = archive.RootElement.GetProperty("report").GetProperty("targets").EnumerateArray()
        .SelectMany(target => target.GetProperty("profiles").EnumerateArray())
        .SelectMany(profile => profile.GetProperty("tasks").EnumerateArray())
        .Where(task => task.GetProperty("taskName").GetString() == "C# correctness")
        .ToList();
    var previouslyAccepted = tasks.Where(task => task.GetProperty("succeeded").GetBoolean()).ToList();
    var acceptedNow = 0;
    var rejectedNow = 0;
    foreach (var task in previouslyAccepted)
    {
        var artifactId = task.GetProperty("evidenceArtifactId").GetString()!;
        var segments = artifactId.Split('/');
        Require(segments.Length == 2 && Guid.TryParseExact(segments[0], "N", out _) &&
            segments[1].StartsWith("task-", StringComparison.Ordinal) && Path.GetFileName(segments[1]) == segments[1],
            "Expected a task archive ID relative to the evidence root.");
        using var payload = JsonDocument.Parse(File.ReadAllText(Path.Combine(evidenceRoot, segments[0], segments[1])));
        var result = checks.Check(loop, checks.ToSemanticText(
            payload.RootElement.GetProperty("responseText").GetString()!, true));
        if (result == true)
            acceptedNow++;
        else
            rejectedNow++;
    }
    Require(tasks.Count == 40 && previouslyAccepted.Count == 35 && acceptedNow == 15 && rejectedNow == 20,
        $"Unexpected historical replay totals: {tasks.Count} recorded, {previouslyAccepted.Count} accepted historically, {acceptedNow} pass and {rejectedNow} fail now.");
    Console.WriteLine("PASS: 40 historical C# cases, 35 previously accepted, 15 correct retained and 20 previously accepted wrong answers rejected.");
}

var applicationDirectories = args.Skip(1).Where(argument => argument != "-")
    .Select(argument => Path.GetDirectoryName(Path.GetFullPath(argument))!).Distinct(StringComparer.Ordinal).ToList();
AssemblyLoadContext.Default.Resolving += (context, assemblyName) =>
{
    var path = applicationDirectories.Select(directory => Path.Combine(directory, assemblyName.Name + ".dll"))
        .FirstOrDefault(File.Exists);
    return path is null ? null : context.LoadFromAssemblyPath(path);
};

var documentRequestId = Guid.NewGuid();
var documentCorrelation = Guid.NewGuid();
var documentSession = Guid.Empty;
JsonElement? pairedDocumentReceipt = null;

if (args.Length > 1 && args[1] != "-")
{
    var publisherPath = Path.GetFullPath(args[1]);
    var publisher = AssemblyLoadContext.Default.LoadFromAssemblyPath(publisherPath);
    var serviceType = publisher.GetType("PublisherStudio.Services.PublicationEditorTextService", throwOnError: true)!;
    var service = Activator.CreateInstance(serviceType, CreateLogger(serviceType))!;
    var parse = serviceType.GetMethod("ParsePreferredAiModels")!;
    var factoryType = publisher.GetType("PublisherStudio.Services.OrganicPlugins.OrganicWireEnvelopeFactory", true)!;
    var routeCodec = Activator.CreateInstance(publisher.GetType("PublisherStudio.Services.OrganicPlugins.OrganicPluginProtocolCodec", true)!)!;
    var routeFactory = Activator.CreateInstance(factoryType, routeCodec, CreateLogger(factoryType))!;
    var prepare = factoryType.GetMethod("CreateCouncilEnvelope")!;
    var requestType = prepare.GetParameters()[0].ParameterType;
    var routeOptions = (JsonSerializerOptions)routeCodec.GetType().GetProperty("JsonOptions")!.GetValue(routeCodec)!;
    foreach (var count in new[] { 20, 172 })
    {
        var routes = Enumerable.Range(1, count)
            .Select(number => $"Ollama — same-model @ http://test-{number}.invalid:11434")
            .ToArray();
        var input = string.Join("\r\n", routes.Concat(new[] { routes[0].ToUpperInvariant(), "" }));
        var actual = (List<string>)parse.Invoke(service, new object?[] { input })!;
        Require(actual.SequenceEqual(routes), $"Publisher must preserve all {count} distinct provider-qualified routes in order.");
        var council = Activator.CreateInstance(requestType)!;
        requestType.GetProperty("Prompt")!.SetValue(council, "Codex testing");
        var models = requestType.GetProperty("ModelNames")!;
        models.SetValue(council, actual);
        object BuildEnvelope() => prepare.Invoke(routeFactory, [council, "test-publisher", "test-localgpt"])!;
        var outbound = BuildEnvelope();
        var properties = (Dictionary<string, JsonElement>)outbound.GetType().GetProperty("Properties")!.GetValue(outbound)!;
        var roundTrip = properties["CouncilRequest"].Deserialize(requestType, routeOptions)!;
        Require(((List<string>)models.GetValue(roundTrip)!).SequenceEqual(routes), "The wire envelope changed the route order.");

        // The editor retains invalid selections so dispatch can reject the entire request instead of silently narrowing it.
        var invalid = new string('x', 257);
        var rejected = (List<string>)parse.Invoke(service, [input + ";" + invalid])!;
        Require(rejected.SequenceEqual(routes.Append(invalid)), "The editor silently dropped an invalid route.");
        models.SetValue(council, rejected);
        try { BuildEnvelope(); throw new InvalidOperationException("The sender forwarded an invalid route."); }
        catch (TargetInvocationException error) when (error.InnerException is ArgumentException { ParamName: "request" }) { }
    }
    Console.WriteLine("PASS: PublisherStudio serialized 20 and 172 routes in order and refused both invalid selections.");

    await TestPublisherMediaAsync(publisher);

    var storeType = publisher.GetType("PublisherStudio.Services.OrganicPlugins.OrganicStoryProposalStore", throwOnError: true)!;
    var recordProposal = storeType.GetMethod("Record")!;
    var getProposalReceipt = storeType.GetMethod("Get")!;
    var updateProposal = storeType.GetMethod("TryTransition")!;
    var proposalArgumentTypes = recordProposal.GetParameters().Select(parameter => parameter.ParameterType).ToArray();
    var proposalStatusType = updateProposal.GetParameters()[2].ParameterType;
    var receiptProperty = recordProposal.ReturnType.GetProperty("Status")!;
    var receiptFixtureRoot = Path.Combine(AppContext.BaseDirectory, "publisher-receipt-fixture");
    object OpenProposalStore()
    {
        var keys = new DirectoryInfo(Path.Combine(receiptFixtureRoot, "fixture-keys"));
        return Activator.CreateInstance(storeType, BindingFlags.Instance | BindingFlags.NonPublic,
            binder: null, args: [DataProtectionProvider.Create(keys), CreateLogger(storeType),
                Path.Combine(receiptFixtureRoot, "receipts")], culture: null)!;
    }

    var store = OpenProposalStore();
    var story = Guid.NewGuid();
    var wrongStory = Guid.NewGuid();
    var requestId = Guid.NewGuid();
    var correlation = Guid.NewGuid();
    const string peer = "receipt-fixture-origin";
    var storyTarget = $"StoryEditor:{story}:fixture";

    object Record(Guid request, string origin, Guid correlationId, string destination, string text)
    {
        var envelope = Activator.CreateInstance(proposalArgumentTypes[0])!;
        var envelopeType = envelope.GetType();
        envelopeType.GetProperty("MessageId")!.SetValue(envelope, request);
        envelopeType.GetProperty("CorrelationId")!.SetValue(envelope, correlationId);
        envelopeType.GetProperty("SourcePeerId")!.SetValue(envelope, origin);
        var proposal = Activator.CreateInstance(proposalArgumentTypes[1])!;
        proposal.GetType().GetProperty("Target")!.SetValue(proposal, destination);
        proposal.GetType().GetProperty("Text")!.SetValue(proposal, text);
        return recordProposal.Invoke(store, [envelope, proposal])!;
    }

    object? Read(Guid request, string origin = peer, Guid? correlationId = null, string? destination = null)
        => getProposalReceipt.Invoke(store, [origin, request, correlationId ?? correlation, destination ?? storyTarget]);

    string? Status(object? receipt) => receipt is null ? null : receiptProperty.GetValue(receipt)?.ToString();

    bool? Transition(Guid request, Guid owningStory, string from, string to, bool recovering = false)
        => (bool?)updateProposal.Invoke(store, [request, owningStory, Enum.Parse(proposalStatusType, from),
            Enum.Parse(proposalStatusType, to), recovering]);

    int Count(string method, params object[] arguments)
        => ((System.Collections.IEnumerable)storeType.GetMethod(method)!.Invoke(store, arguments)!).Cast<object>().Count();

    Require(Status(Record(requestId, peer, correlation, storyTarget, "fixture original")) == "Pending", "Story proposal starts pending.");
    Require(Status(Record(requestId, peer, correlation, storyTarget, "ignored duplicate")) == "Pending" &&
        Count("GetPending") == 1, "A duplicate proposal cannot create a second pending mutation.");
    Require(Read(requestId, "other-peer") is null && Read(requestId, correlationId: Guid.NewGuid()) is null &&
        Read(requestId, destination: storyTarget + "-other") is null &&
        Transition(requestId, wrongStory, "Pending", "Applying") == false, "Wrong author, correlation or story cannot read or claim the request.");
    Require(Transition(requestId, story, "Pending", "Applying") == true &&
        Transition(requestId, story, "Pending", "Applying") == false && Count("GetApplying", story) == 0,
        "A live claim permits at most one draft edit and cannot be manually recovered during the edit.");
    store = OpenProposalStore();
    Require(Status(Read(requestId)) == "Applying" && Count("GetApplying", story) == 1 && Count("GetPending") == 0,
        "Restart restores an interrupted claim without offering to execute it again.");
    Require(Transition(requestId, story, "Applying", "Applied") == false &&
        Transition(requestId, story, "Applying", "Applied", recovering: true) == true,
        "A recovered edit requires an explicit local resolution.");
    var corrected = Guid.NewGuid();
    var declined = Guid.NewGuid();
    Record(corrected, peer, correlation, storyTarget, "fixture to revise");
    Record(declined, peer, correlation, storyTarget, "fixture to decline");
    Require(Transition(corrected, story, "Pending", "Applying") == true &&
        Transition(corrected, story, "Applying", "Corrected") == true &&
        Transition(declined, story, "Pending", "Declined") == true, "Native owner records correction and dismissal independently.");
    store = OpenProposalStore();
    Require(Status(Read(requestId)) == "Applied" && Status(Read(corrected)) == "Corrected" &&
        Status(Read(declined)) == "Declined" && Count("GetPending") == 0,
        "Terminal outcomes survive an independent store instance and do not replay.");
    Console.WriteLine("PASS: compiled PublisherStudio StoryEditor receipt store recovered protected, request-scoped outcomes and rejected duplicate and wrong-story mutations.");

    var registryType = publisher.GetType("PublisherStudio.Services.OrganicPlugins.PublisherEditorSessionRegistry", throwOnError: true)!;
    var optionType = publisher.GetType("PublisherStudio.BusinessObjects.OrganicPluginOptions", throwOnError: true)!;
    var configured = typeof(Options).GetMethod("Create")!.MakeGenericMethod(optionType).Invoke(null, [Activator.CreateInstance(optionType)]);
    var runnerType = publisher.GetType("PublisherStudio.Services.SupervisedTaskRunner", throwOnError: true)!;
    var runner = Activator.CreateInstance(runnerType, CreateLogger(runnerType))!;
    var registry = Activator.CreateInstance(registryType, configured, runner, CreateLogger(registryType))!;
    var register = registryType.GetMethod("Register")!;
    var create = registryType.GetMethod("CreateAsync")!;
    var callbacks = register.GetParameters().Select(parameter => parameter.ParameterType).ToArray();
    var resultType = create.ReturnType.GenericTypeArguments[0];
    var publication = Guid.NewGuid();
    var page = Guid.NewGuid();
    var element = Guid.NewGuid();

    Delegate Reply(Type callback, object? response)
    {
        var invoke = callback.GetMethod("Invoke")!;
        var result = invoke.ReturnType.GenericTypeArguments[0];
        var completed = typeof(Task).GetMethod("FromResult")!.MakeGenericMethod(result);
        return Expression.Lambda(callback, Expression.Call(completed, Expression.Constant(response, result)),
            invoke.GetParameters().Select(parameter => Expression.Parameter(parameter.ParameterType))).Compile();
    }

    Guid RegisterEditor(bool success)
    {
        var outcome = Activator.CreateInstance(resultType)!;
        resultType.GetProperty("Success")!.SetValue(outcome, success);
        resultType.GetProperty("PublicationId")!.SetValue(outcome, publication);
        resultType.GetProperty("PageId")!.SetValue(outcome, page);
        resultType.GetProperty("ObjectId")!.SetValue(outcome, element);
        return (Guid)register.Invoke(registry, [Reply(callbacks[0], null), Reply(callbacks[1], outcome), Reply(callbacks[2], null)])!;
    }

    async Task<object> RequestDocument(string? target)
    {
        var request = Activator.CreateInstance(create.GetParameters()[1].ParameterType);
        var pending = (Task)create.Invoke(registry, [target, request, CancellationToken.None, null])!;
        await pending;
        return pending.GetType().GetProperty("Result")!.GetValue(pending)!;
    }

    var actualSession = RegisterEditor(true);
    var fromOnlyEditor = await RequestDocument(null);
    var failingEditor = RegisterEditor(false);
    Require((Guid)resultType.GetProperty("SessionId")!.GetValue(fromOnlyEditor)! == actualSession,
        "A successful sole-editor request must report the actual destination.");
    var explicitEditor = await RequestDocument(actualSession.ToString("B").ToUpperInvariant());
    Require((Guid)resultType.GetProperty("SessionId")!.GetValue(explicitEditor)! == actualSession &&
        (Guid)resultType.GetProperty("PublicationId")!.GetValue(explicitEditor)! == publication &&
        (Guid)resultType.GetProperty("PageId")!.GetValue(explicitEditor)! == page &&
        (Guid)resultType.GetProperty("ObjectId")!.GetValue(explicitEditor)! == element,
        "An explicit destination must preserve the owning editor's publication, page and element identifiers.");
    foreach (var target in new[] { null, Guid.NewGuid().ToString("D"), failingEditor.ToString("D") })
    {
        var failed = await RequestDocument(target);
        Require(!(bool)resultType.GetProperty("Success")!.GetValue(failed)! &&
            (Guid)resultType.GetProperty("SessionId")!.GetValue(failed)! == Guid.Empty,
            "A failed, unknown or ambiguous destination must never produce a successful editor receipt.");
    }
    Console.WriteLine("PASS: compiled PublisherStudio editor registry identifies the actual document destination and leaves ambiguous, unknown and failed requests unverified.");

    var creationsType = publisher.GetType("PublisherStudio.Services.OrganicPlugins.OrganicDocumentCreationStore", throwOnError: true)!;
    const BindingFlags creationMethods = BindingFlags.Instance | BindingFlags.NonPublic;
    var claim = creationsType.GetMethod("ClaimAsync", creationMethods)!;
    var completeCreation = creationsType.GetMethod("Complete", creationMethods)!;
    var getCreation = creationsType.GetMethod("GetStatusPropertiesAsync", creationMethods)!;
    var creationRoot = Path.Combine(receiptFixtureRoot, "creations");
    object OpenCreations() => Activator.CreateInstance(creationsType, creationMethods, binder: null,
        args: [DataProtectionProvider.Create(new DirectoryInfo(Path.Combine(receiptFixtureRoot, "fixture-keys"))),
            // This plain document has no recovery snapshot, workbook bytes or transfers.
            null, null, CreateLogger(creationsType), creationRoot], culture: null)!;

    var editorEnvelope = Activator.CreateInstance(claim.GetParameters()[0].ParameterType)!;
    editorEnvelope.GetType().GetProperty("MessageId")!.SetValue(editorEnvelope, documentRequestId);
    editorEnvelope.GetType().GetProperty("CorrelationId")!.SetValue(editorEnvelope, documentCorrelation);
    editorEnvelope.GetType().GetProperty("SourcePeerId")!.SetValue(editorEnvelope, "localgpt");
    var editorRequest = Activator.CreateInstance(claim.GetParameters()[2].ParameterType)!;
    const string privateFixtureContent = "fixture content kept outside the receipt";
    editorRequest.GetType().GetProperty("Content")!.SetValue(editorRequest, privateFixtureContent);
    async Task<object?> ClaimDocument(object owner)
    {
        var task = (Task)claim.Invoke(owner, [editorEnvelope, documentSession, editorRequest, CancellationToken.None])!;
        await task;
        var completed = task.GetType().GetProperty("Result")!.GetValue(task);
        return completed?.GetType().GetProperty("Receipt")!.GetValue(completed);
    }
    async Task<bool> RejectsClaim(object owner)
    {
        try { await ClaimDocument(owner); return false; }
        catch (InvalidOperationException) { return true; }
    }
    async Task<JsonElement?> DocumentStatus(object owner, string peerId, Guid correlationId, Guid sessionId)
    {
        var task = (Task<Dictionary<string, JsonElement>?>)getCreation.Invoke(owner,
            [peerId, documentRequestId, correlationId, sessionId, true, null, routeOptions, CancellationToken.None])!;
        return (await task)?["DocumentCreation"];
    }
    documentSession = actualSession;
    var originalCreation = OpenCreations();
    Require(await ClaimDocument(originalCreation) is null, "The first exact request owns the mutation.");
    var reopenedCreation = OpenCreations();
    Require(await RejectsClaim(reopenedCreation) &&
        await DocumentStatus(reopenedCreation, "localgpt", documentCorrelation, documentSession) is null,
        "Restart cannot replay an unconfirmed creation or report it as complete.");
    Require(RejectsCreation(() => completeCreation.Invoke(originalCreation, [editorEnvelope, wrongStory, explicitEditor])),
        "The editor result cannot resolve a different requested session.");
    var nativeDocument = completeCreation.Invoke(originalCreation, [editorEnvelope, documentSession, explicitEditor])!;
    reopenedCreation = OpenCreations();
    Require(Equals(nativeDocument, await ClaimDocument(reopenedCreation)) &&
        await DocumentStatus(reopenedCreation, "localgpt", documentCorrelation, documentSession) is { } storedReceipt &&
        JsonElement.DeepEquals(JsonSerializer.SerializeToElement(nativeDocument, routeOptions), storedReceipt) &&
        await DocumentStatus(reopenedCreation, "wrong-peer", documentCorrelation, documentSession) is null &&
        await DocumentStatus(reopenedCreation, "localgpt", Guid.NewGuid(), documentSession) is null &&
        await DocumentStatus(reopenedCreation, "localgpt", documentCorrelation, Guid.Empty) is null,
        "Only the original peer, message, correlation and requested session may recover a completed creation.");
    editorRequest.GetType().GetProperty("Content")!.SetValue(editorRequest, "changed fixture");
    Require(await RejectsClaim(reopenedCreation) &&
        RejectsCreation(() => completeCreation.Invoke(reopenedCreation, [editorEnvelope, documentSession, explicitEditor])),
        "A duplicate with changed content or a second completion cannot replace the original receipt.");
    pairedDocumentReceipt = JsonSerializer.SerializeToElement(nativeDocument, new JsonSerializerOptions(JsonSerializerDefaults.Web));
    Require(!pairedDocumentReceipt.Value.GetRawText().Contains(privateFixtureContent, StringComparison.Ordinal) &&
        !File.ReadAllText(Directory.GetFiles(creationRoot, "*.receipt").Single()).Contains(privateFixtureContent, StringComparison.Ordinal),
        "Neither the native receipt nor its protected record contains the document contents.");
    Console.WriteLine("PASS: compiled PublisherStudio creation claim prevents duplicate native creation and recovers one exact protected receipt after restart.");

    var waitSource = Activator.CreateInstance(typeof(TaskCompletionSource<>).MakeGenericType(resultType))!;
    var workTask = waitSource.GetType().GetProperty("Task")!.GetValue(waitSource)!;
    var callbackArgument = Expression.Parameter(callbacks[1].GetMethod("Invoke")!.GetParameters()[0].ParameterType);
    var delayedCreate = Expression.Lambda(callbacks[1], Expression.Constant(workTask, create.ReturnType), callbackArgument).Compile();
    var delayedId = (Guid)register.Invoke(registry, [Reply(callbacks[0], null), delayedCreate, Reply(callbacks[2], null)])!;
    var delayedReceipt = new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);
    var resultArgument = Expression.Parameter(resultType);
    var ownerCallback = Expression.Lambda(create.GetParameters()[3].ParameterType,
        Expression.Invoke(Expression.Constant((Action<object>)(result => delayedReceipt.SetResult(result))),
            Expression.Convert(resultArgument, typeof(object))), resultArgument).Compile();
    using var cancelWait = new CancellationTokenSource();
    var waiting = (Task)create.Invoke(registry, [delayedId.ToString("D"), editorRequest, cancelWait.Token, ownerCallback])!;
    cancelWait.Cancel();
    try { await waiting; throw new InvalidOperationException("The canceled wait unexpectedly completed."); }
    catch (OperationCanceledException) { }
    waitSource.GetType().GetMethod("SetResult")!.Invoke(waitSource, [explicitEditor]);
    var afterDisconnect = await delayedReceipt.Task.WaitAsync(TimeSpan.FromSeconds(10));
    Require((Guid)resultType.GetProperty("SessionId")!.GetValue(afterDisconnect)! == delayedId,
        "The owning session reports the exact creation after the caller is disconnected.");
    Console.WriteLine("PASS: compiled PublisherStudio registry observes a late editor result after its caller canceled the wait.");
}

if (args.Length > 2 && args[2] != "-")
{
    var localGpt = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(args[2]));

    var storyDeliveryType = localGpt.GetType("LocalGPT.Services.OneWire.PublisherStoryDeliveryStore", throwOnError: true)!;
    const BindingFlags storyMethods = BindingFlags.Instance | BindingFlags.NonPublic;
    var recordOutgoingStory = storyDeliveryType.GetMethod("RecordOutgoing", storyMethods)!;
    var receiveStoryReceipt = storyDeliveryType.GetMethod("TryRecordResult", storyMethods)!;
    var getStoryReceipt = storyDeliveryType.GetMethod("Get", storyMethods)!;
    var storyEnvelopeType = recordOutgoingStory.GetParameters()[1].ParameterType;
    var storyFixtureRoot = Path.Combine(AppContext.BaseDirectory, "localgpt-receipt-fixture");
    var storyProtectionKeys = new DirectoryInfo(Path.Combine(storyFixtureRoot, "fixture-keys"));
    object OpenOutgoingStore() => Activator.CreateInstance(storyDeliveryType, storyMethods, binder: null,
        args: [DataProtectionProvider.Create(storyProtectionKeys), CreateLogger(storyDeliveryType),
            Path.Combine(storyFixtureRoot, "deliveries")], culture: null)!;

    var outgoingStore = OpenOutgoingStore();
    var outgoingId = Guid.NewGuid();
    var outgoingCorrelation = Guid.NewGuid();
    var outgoingStory = Guid.NewGuid();
    var outgoingTarget = $"StoryEditor:{outgoingStory}:fixture";
    const string storyPublisherPeer = "publisherstudio:fixture";
    const string proposalCapability = "publisher.text.insert.propose";
    var submittedAt = DateTimeOffset.UtcNow;

    object StoryEnvelope(string kind, string source, string destination, string capability, Guid? replyTo = null)
    {
        var envelope = Activator.CreateInstance(storyEnvelopeType)!;
        var messageType = storyEnvelopeType.GetProperty("MessageType")!;
        messageType.SetValue(envelope, Enum.Parse(messageType.PropertyType, kind));
        storyEnvelopeType.GetProperty("SourcePeerId")!.SetValue(envelope, source);
        storyEnvelopeType.GetProperty("TargetPeerId")!.SetValue(envelope, destination);
        storyEnvelopeType.GetProperty("CapabilityKey")!.SetValue(envelope, capability);
        storyEnvelopeType.GetProperty("CorrelationId")!.SetValue(envelope, outgoingCorrelation);
        if (replyTo.HasValue)
            storyEnvelopeType.GetProperty("ReplyToMessageId")!.SetValue(envelope, replyTo);
        return envelope;
    }

    bool JoinStoryReceipt(string status, Guid? request = null, Guid? correlationId = null, Guid? storyId = null,
        string? destination = null, string authenticated = storyPublisherPeer, string sender = storyPublisherPeer,
        string capability = proposalCapability, DateTimeOffset? timestamp = null)
    {
        var envelope = StoryEnvelope("WorkResult", sender, "localgpt", capability, outgoingId);
        var payload = JsonSerializer.SerializeToElement(new
        {
            RequestMessageId = request ?? outgoingId,
            CorrelationId = correlationId ?? outgoingCorrelation,
            PeerId = "localgpt",
            Target = destination ?? outgoingTarget,
            StoryId = storyId ?? outgoingStory,
            Status = status,
            UpdatedUtc = timestamp ?? submittedAt
        });
        return (bool)receiveStoryReceipt.Invoke(outgoingStore, [authenticated, envelope, payload])!;
    }

    Require(!JoinStoryReceipt("Applied"), "A result without a previously recorded outgoing request is not evidence.");
    var outgoingEnvelope = StoryEnvelope("Invoke", "localgpt", storyPublisherPeer, proposalCapability);
    storyEnvelopeType.GetProperty("MessageId")!.SetValue(outgoingEnvelope, outgoingId);
    storyEnvelopeType.GetProperty("Properties")!.SetValue(outgoingEnvelope, new Dictionary<string, JsonElement>
    {
        ["Parameters"] = JsonSerializer.SerializeToElement(new { target = outgoingTarget, text = "fixture" })
    });
    recordOutgoingStory.Invoke(outgoingStore, [storyPublisherPeer, outgoingEnvelope]);
    recordOutgoingStory.Invoke(outgoingStore, [storyPublisherPeer, outgoingEnvelope]);
    outgoingStore = OpenOutgoingStore();
    Require(!JoinStoryReceipt("Applied", request: Guid.NewGuid()) &&
        !JoinStoryReceipt("Applied", correlationId: Guid.NewGuid()) &&
        !JoinStoryReceipt("Applied", storyId: Guid.NewGuid()) &&
        !JoinStoryReceipt("Applied", destination: outgoingTarget + "-wrong") &&
        !JoinStoryReceipt("Applied", authenticated: "wrong-peer") &&
        !JoinStoryReceipt("Applied", authenticated: "wrong-peer", sender: "wrong-peer") &&
        !JoinStoryReceipt("Applied", capability: "publisher.document.create"),
        "Authenticated results must bind the original wire request, peer, capability, correlation, and story target.");
    Require(JoinStoryReceipt("Pending") && JoinStoryReceipt("Applying") && !JoinStoryReceipt("Pending") &&
        JoinStoryReceipt("Corrected", timestamp: submittedAt.AddSeconds(1)) &&
        JoinStoryReceipt("Corrected", timestamp: submittedAt.AddSeconds(1)) &&
        !JoinStoryReceipt("Declined", timestamp: submittedAt.AddSeconds(2)),
        "Late native outcomes advance once and terminal receipts cannot be replaced.");
    outgoingStore = OpenOutgoingStore();
    var outgoingReceipt = getStoryReceipt.Invoke(outgoingStore, [storyPublisherPeer, outgoingId, outgoingCorrelation, outgoingTarget]);
    Require(outgoingReceipt?.GetType().GetProperty("Status")!.GetValue(outgoingReceipt)?.ToString() == "Corrected" &&
        getStoryReceipt.Invoke(outgoingStore, ["wrong-peer", outgoingId, outgoingCorrelation, outgoingTarget]) is null,
        "The exact confirmed effect can be restored after restart.");
    Console.WriteLine("PASS: compiled LocalGPT durable StoryEditor join accepted only a previously recorded and authenticated exact delivery outcome.");

    var documentDeliveryType = localGpt.GetType("LocalGPT.Services.OneWire.PublisherDocumentDeliveryStore", throwOnError: true)!;
    var recordOutgoingDocument = documentDeliveryType.GetMethod("RecordOutgoing", storyMethods)!;
    var receiveDocument = documentDeliveryType.GetMethod("TryRecordResult", storyMethods)!;
    var resultReceipt = documentDeliveryType.GetMethod("ReadResultReceipt", storyMethods)!;
    var refreshDocument = documentDeliveryType.GetMethod("RefreshAsync", storyMethods)!;
    object OpenDocumentDelivery() => Activator.CreateInstance(documentDeliveryType, storyMethods, binder: null,
        args: [DataProtectionProvider.Create(storyProtectionKeys), CreateLogger(documentDeliveryType),
            Path.Combine(storyFixtureRoot, "document-deliveries"), null], culture: null)!;

    const string documentCapability = "publisher.document.create";
    if (documentSession == Guid.Empty)
        documentSession = Guid.NewGuid();
    var documentPayload = pairedDocumentReceipt ?? JsonSerializer.SerializeToElement(new
    {
        requestMessageId = documentRequestId, correlationId = documentCorrelation, peerId = "localgpt",
        requestedSessionId = documentSession, sessionId = documentSession, publicationId = Guid.NewGuid(),
        pageId = Guid.NewGuid(), objectId = Guid.NewGuid(), kind = "txt", page = 1, presentation = "silent"
    });
    var documentOutbound = StoryEnvelope("Invoke", "localgpt", storyPublisherPeer, documentCapability);
    storyEnvelopeType.GetProperty("MessageId")!.SetValue(documentOutbound, documentRequestId);
    storyEnvelopeType.GetProperty("CorrelationId")!.SetValue(documentOutbound, documentCorrelation);
    storyEnvelopeType.GetProperty("Properties")!.SetValue(documentOutbound, new Dictionary<string, JsonElement>
    {
        ["Parameters"] = JsonSerializer.SerializeToElement(new { sessionId = documentSession.ToString("B").ToUpperInvariant(), content = "fixture" })
    });
    var documentStore = OpenDocumentDelivery();
    bool JoinDocument(JsonElement payload, string authenticatedPeer = storyPublisherPeer, string source = storyPublisherPeer,
        string capability = documentCapability, Guid? reply = null, Guid? correlationId = null, bool protectedWorkbook = true)
    {
        var response = StoryEnvelope("WorkResult", source, "localgpt", capability, reply ?? documentRequestId);
        storyEnvelopeType.GetProperty("CorrelationId")!.SetValue(response, correlationId ?? documentCorrelation);
        if (reply is not null && protectedWorkbook)
        {
            var mode = storyEnvelopeType.GetProperty("SecurityMode")!;
            mode.SetValue(response, Enum.Parse(mode.PropertyType, "EncryptedAndSigned"));
        }
        return (bool)receiveDocument.Invoke(documentStore, [authenticatedPeer, response, payload])!;
    }

    JsonElement ChangeDocument(string name, Guid newValue)
    {
        var changed = documentPayload.EnumerateObject().ToDictionary(property => property.Name, property => property.Value);
        changed[name] = JsonSerializer.SerializeToElement(newValue);
        return JsonSerializer.SerializeToElement(changed);
    }

    Require(!JoinDocument(documentPayload), "A document receipt before dispatch is unverified.");
    recordOutgoingDocument.Invoke(documentStore, [storyPublisherPeer, documentOutbound]);
    recordOutgoingDocument.Invoke(documentStore, [storyPublisherPeer, documentOutbound]);
    documentStore = OpenDocumentDelivery();
    Require(!JoinDocument(documentPayload, "wrong-peer", "wrong-peer") &&
        !JoinDocument(documentPayload, capability: proposalCapability) &&
        !JoinDocument(documentPayload, reply: Guid.NewGuid()) &&
        !JoinDocument(documentPayload, correlationId: Guid.NewGuid()) &&
        !JoinDocument(ChangeDocument("requestedSessionId", Guid.Empty)) &&
        !JoinDocument(ChangeDocument("sessionId", Guid.NewGuid())) &&
        !JoinDocument(ChangeDocument("objectId", Guid.Empty)),
        "A native effect requires the exact peer, capability, message, correlation, editor, and complete object identities.");
    var normalWorkResult = JsonSerializer.Serialize(new { success = true, documentCreation = documentPayload });
    Require(resultReceipt.Invoke(documentStore, [normalWorkResult]) is JsonElement livePayload && JoinDocument(livePayload) &&
        JoinDocument(documentPayload) && !JoinDocument(ChangeDocument("objectId", Guid.NewGuid())),
        "A normal wire result and exact retry agree on one immutable native effect.");
    documentStore = OpenDocumentDelivery();
    var rejoin = (Task)refreshDocument.Invoke(documentStore,
        [null, storyPublisherPeer, documentRequestId, documentCorrelation, documentSession, CancellationToken.None])!;
    await rejoin;
    var joinedDocument = rejoin.GetType().GetProperty("Result")!.GetValue(rejoin)!;
    Require((Guid)joinedDocument.GetType().GetProperty("ObjectId")!.GetValue(joinedDocument)! == documentPayload.GetProperty("objectId").GetGuid(),
        "The exact PublisherStudio object identity can be restored after LocalGPT restarts.");
    Console.WriteLine("PASS: compiled LocalGPT delivery joined the exact PublisherStudio creation receipt and recovered it after restart.");

    var workbookId = Guid.NewGuid();
    var workbook = JsonSerializer.SerializeToElement(new
    {
        sheetName = "Inventory",
        rows = new object[][] { new object[] { "Item", "Quantity" }, new object[] { "Squirrel", 18 },
            new object[] { "Chipmunk", 2 }, new object[] { "Total", new { sum = "B2:B3" } } }
    });
    static string Digest(byte[] bytes) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
    var workbookBytes = TypedWorksheetFixture.Create(packing: false);
    var workbookOutbound = StoryEnvelope("Invoke", "localgpt", storyPublisherPeer, documentCapability);
    storyEnvelopeType.GetProperty("MessageId")!.SetValue(workbookOutbound, workbookId);
    storyEnvelopeType.GetProperty("CorrelationId")!.SetValue(workbookOutbound, workbookId);
    void SetWorkbookRequest(string title) => storyEnvelopeType.GetProperty("Properties")!.SetValue(workbookOutbound,
        new Dictionary<string, JsonElement>
        {
            ["Parameters"] = JsonSerializer.SerializeToElement(new { kind = "spreadsheet", title, sessionId = documentSession, workbook })
        });
    SetWorkbookRequest("Inventory");
    var workbookPublication = Guid.NewGuid();
    var workbookPage = Guid.NewGuid();
    var workbookObject = Guid.NewGuid();
    JsonElement WorkbookReceipt(string contentDigest) => JsonSerializer.SerializeToElement(new
    {
        requestMessageId = workbookId, correlationId = workbookId, peerId = "localgpt",
        requestedSessionId = documentSession, sessionId = documentSession, publicationId = workbookPublication,
        pageId = workbookPage, objectId = workbookObject, kind = "spreadsheet", page = 1, presentation = "silent",
        workbook = new { sheetName = "Inventory", rowCount = 4, columnCount = 2, populatedCellCount = 8,
            formulaCount = 1, sha256 = Digest(workbookBytes), contentSha256 = contentDigest, verifier = "publisherstudio.xlsx-typed-v1" }
    });
    var workbookReceipt = WorkbookReceipt(Digest(JsonSerializer.SerializeToUtf8Bytes(workbook)));
    Require(!JoinDocument(workbookReceipt, reply: workbookId, correlationId: workbookId),
        "Typed workbook readback before dispatch is unverified.");
    recordOutgoingDocument.Invoke(documentStore, [storyPublisherPeer, workbookOutbound]);
    recordOutgoingDocument.Invoke(documentStore, [storyPublisherPeer, workbookOutbound]);
    SetWorkbookRequest("Changed title outside the original approval");
    bool changedRequestRejected = false;
    try { recordOutgoingDocument.Invoke(documentStore, [storyPublisherPeer, workbookOutbound]); }
    catch (TargetInvocationException exception) when (exception.InnerException is InvalidOperationException)
    { changedRequestRejected = true; }
    Require(changedRequestRejected, "The same workbook operation cannot be reused with changed parameters.");
    documentStore = OpenDocumentDelivery();
    Require(!JoinDocument(workbookReceipt, reply: workbookId, correlationId: workbookId, protectedWorkbook: false) &&
        !JoinDocument(workbookReceipt, "wrong-peer", "wrong-peer", reply: workbookId, correlationId: workbookId) &&
        !JoinDocument(WorkbookReceipt(Digest("different workbook"u8.ToArray())), reply: workbookId, correlationId: workbookId) &&
        JoinDocument(workbookReceipt, reply: workbookId, correlationId: workbookId),
        "Workbook readback needs the authenticated peer and the original structured input digest.");
    async Task<object?> RefreshWorkbook()
    {
        var task = (Task)refreshDocument.Invoke(documentStore,
            [null, storyPublisherPeer, workbookId, workbookId, documentSession, CancellationToken.None])!;
        await task;
        return task.GetType().GetProperty("Result")!.GetValue(task);
    }
    var verifyWorkbook = documentDeliveryType.GetMethod("VerifyWorkbookFile", storyMethods)!;
    Require(await RefreshWorkbook() is null &&
        !(bool)verifyWorkbook.Invoke(documentStore, [workbookId, "different bytes"u8.ToArray()])! &&
        await RefreshWorkbook() is null,
        "An authenticated worksheet receipt stays incomplete while its returned bytes are missing or different.");
    var spoolerType = localGpt.GetType("LocalGPT.Services.OneWire.OneWireWorkSpooler", throwOnError: true)!;
    var workbookPolicyType = localGpt.GetType("LocalGPT.Services.OneWire.AcornWorkbookPolicy", throwOnError: true)!;
    var workbookPolicy = Activator.CreateInstance(workbookPolicyType)!;
    var parseWorkbook = workbookPolicyType.GetMethod("TryReadCandidate", storyMethods)!;
    var candidate = """{"sheetName":"A &amp; B","rows":[["Item",42]]}""";
    bool CanPrepareWorkbook(string answer, out JsonElement value)
    {
        object?[] arguments = [answer, null];
        var accepted = (bool)parseWorkbook.Invoke(workbookPolicy, arguments)!;
        value = (JsonElement)arguments[1]!;
        return accepted;
    }
    Require(CanPrepareWorkbook(candidate, out var structured) && structured.GetProperty("sheetName").GetString() == "A &amp; B" &&
        CanPrepareWorkbook(fence + "json\n" + candidate + "\n" + fence, out _) &&
        !CanPrepareWorkbook("Here is the workbook:\n" + candidate, out _) &&
        !CanPrepareWorkbook("""{"sheetName":"Packing","rows":[{"Item":"Cedar","Remaining":9}]}""", out _) &&
        !CanPrepareWorkbook("""{"sheetName":"A","sheetName":"B","rows":[[42]]}""", out _) &&
        !CanPrepareWorkbook("""{"sheetName":"A","rows":[],"peerId":"unreviewed"}""", out _),
        "The workbook handoff accepts one complete object or fence, preserves literal values, and rejects prose, duplicate or unscoped fields.");
    var readWorkbookResult = workbookPolicyType.GetMethod("TryReadResultCandidate", storyMethods)!;
    var councilResultType = localGpt.GetType("LocalGPT.BusinessObjects.MultiModelCouncilResult", throwOnError: true)!;
    var councilStepType = localGpt.GetType("LocalGPT.BusinessObjects.MultiModelCouncilStep", throwOnError: true)!;
    var councilResult = Activator.CreateInstance(councilResultType)!;
    var councilStep = Activator.CreateInstance(councilStepType)!;
    var providerAnswer = fence + "json\n" + System.Net.WebUtility.HtmlEncode(candidate) + "\n" + fence;
    councilResultType.GetProperty("FinalAnswer")!.SetValue(councilResult, providerAnswer);
    councilStepType.GetProperty("VisibleContent")!.SetValue(councilStep, providerAnswer);
    ((System.Collections.IList)councilResultType.GetProperty("Steps")!.GetValue(councilResult)!).Add(councilStep);
    object?[] encodedArguments = [councilResult, null];
    Require(!(bool)readWorkbookResult.Invoke(workbookPolicy, encodedArguments)!,
        "An encoded-looking answer has no provider encoding provenance by default.");
    councilStepType.GetProperty("VisibleContentHtmlEncoded")!.SetValue(councilStep, true);
    Require((bool)readWorkbookResult.Invoke(workbookPolicy, encodedArguments)! &&
        ((JsonElement)encodedArguments[1]!).GetProperty("sheetName").GetString() == "A &amp; B",
        "An exact encoded provider answer decodes once while preserving a literal entity-like cell.");
    councilResultType.GetProperty("FinalAnswer")!.SetValue(councilResult, providerAnswer + "\nUntrusted extra text");
    Require(!(bool)readWorkbookResult.Invoke(workbookPolicy, encodedArguments)!,
        "A derived response cannot borrow a provider flag to skip the single-object boundary.");
    var workbookSpooler = Activator.CreateInstance(spoolerType, [CreateLogger(spoolerType), documentStore, workbookPolicy])!;
    SetWorkbookRequest("Inventory");
    var queuedWorkbook = spoolerType.GetMethod("Enqueue")!.Invoke(workbookSpooler, [workbookOutbound, documentSession])!;
    // Envelope protection clears these in the production sender. The spool must retain verification requirements.
    storyEnvelopeType.GetProperty("Properties")!.SetValue(workbookOutbound, null);
    var applyExternalResult = spoolerType.GetMethod("ApplyExternalResult")!;
    var statusProperty = queuedWorkbook.GetType().GetProperty("Status")!;
    string WorkbookResult(byte[] bytes) => JsonSerializer.Serialize(new
    {
        kind = "spreadsheet", documentBytes = Convert.ToBase64String(bytes), documentCreation = workbookReceipt
    });
    byte[] wrongWorkbookBytes = [.. workbookBytes, 0];
    applyExternalResult.Invoke(workbookSpooler, [workbookId, storyPublisherPeer, WorkbookResult(wrongWorkbookBytes), "", null]);
    Require(statusProperty.GetValue(queuedWorkbook)?.ToString() == "Failed" && await RefreshWorkbook() is null,
        "The queued operation still rejects mismatched bytes after the wire sender sealed its request.");
    applyExternalResult.Invoke(workbookSpooler, [workbookId, storyPublisherPeer, WorkbookResult(workbookBytes), "", null]);
    Require(statusProperty.GetValue(queuedWorkbook)?.ToString() == "Completed" &&
        queuedWorkbook.GetType().GetProperty("DocumentBytes")!.GetValue(queuedWorkbook) is byte[] download &&
        download.SequenceEqual(workbookBytes), "The matching bytes make the workbook available through the normal download path.");
    documentStore = OpenDocumentDelivery();
    var joinedWorkbook = await RefreshWorkbook();
    Require(joinedWorkbook is not null &&
        (Guid)joinedWorkbook.GetType().GetProperty("ObjectId")!.GetValue(joinedWorkbook)! == workbookObject &&
        JoinDocument(workbookReceipt, reply: workbookId, correlationId: workbookId),
        "A verified workbook effect is reopened and an exact replay preserves its native object identity.");
    var attributeWorkbook = documentDeliveryType.GetMethod("AttributeVerifiedWorkbook", storyMethods)!;
    var owningCouncilRun = Guid.NewGuid();
    object? Attribute(object? receipt, Guid run, Guid target, bool requireOwner = false) =>
        attributeWorkbook.Invoke(documentStore, [receipt, run, storyPublisherPeer, target, requireOwner]);
    var alteredWorkbook = WorkbookReceipt(Digest("changed"u8.ToArray())).Deserialize(
        joinedWorkbook!.GetType(), new JsonSerializerOptions(JsonSerializerDefaults.Web));
    Require(Attribute(joinedWorkbook, owningCouncilRun, Guid.NewGuid()) is null &&
        Attribute(alteredWorkbook, Guid.NewGuid(), documentSession) is null &&
        Attribute(joinedWorkbook, Guid.NewGuid(), documentSession, requireOwner: true) is null,
        "An unrelated editor, altered receipt or missing required owner cannot claim the verified workbook.");
    var execution = Attribute(joinedWorkbook, owningCouncilRun, documentSession);
    Require(execution is not null, "The original workbook must have an attributable execution.");
    var proof = JsonSerializer.SerializeToElement(execution);
    Require(proof.GetProperty("ObjectId").GetGuid() == workbookObject &&
        proof.GetProperty("PublicationId").GetGuid() == workbookPublication &&
        proof.GetProperty("PageId").GetGuid() == workbookPage &&
        proof.GetProperty("FileSha256").GetString() == Digest(workbookBytes) &&
        proof.GetProperty("Attempt").GetProperty("CouncilRunId").GetGuid() == owningCouncilRun &&
        proof.GetProperty("Decision").GetProperty("Contract").GetProperty("InputSha256").GetString() ==
            Digest(JsonSerializer.SerializeToUtf8Bytes(workbook)) &&
        !proof.GetRawText().Contains("Chipmunk", StringComparison.Ordinal),
        "The execution must link the exact input, readback and native object without retaining cells.");
    documentStore = OpenDocumentDelivery();
    Require(Equals(execution, Attribute(joinedWorkbook, owningCouncilRun, documentSession)) &&
        Attribute(joinedWorkbook, Guid.NewGuid(), documentSession) is null,
        "Restart and repeated observation preserve the originally attributed Council run and attempt.");
    var confirmWorkbookOwner = documentDeliveryType.GetMethod("RecordApprovedWorkbook", storyMethods)!;
    var restoreWorkbook = documentDeliveryType.GetMethod("ReadWorkbookForReconciliation", storyMethods)!;
    SetWorkbookRequest("Inventory");
    Require(restoreWorkbook.Invoke(documentStore, [workbookId, null]) is null,
        "A legacy receipt with unknown conversation ownership cannot restore a work item.");
    Require((bool)confirmWorkbookOwner.Invoke(documentStore, [storyPublisherPeer, workbookOutbound, documentSession])!,
        "An exact approved replay can bind the existing request to its authorized conversation.");
    documentStore = OpenDocumentDelivery();
    Require(Equals(execution, Attribute(joinedWorkbook, owningCouncilRun, documentSession, requireOwner: true)),
        "An exact owner binding preserves the verified execution.");
    Require(restoreWorkbook.Invoke(documentStore, [workbookId, Guid.NewGuid()]) is null &&
        restoreWorkbook.Invoke(documentStore, [workbookId, null]) is null,
        "After restart, a workbook cannot be recovered into a different or unspecified conversation.");
    var restoredItem = restoreWorkbook.Invoke(documentStore, [workbookId, documentSession])!;
    var restoreType = restoredItem.GetType();
    var restoredEnvelope = restoreType.GetProperty("Request")!.GetValue(restoredItem)!;
    Require((Guid)restoreType.GetProperty("Id")!.GetValue(restoredItem)! == workbookId &&
        restoreType.GetProperty("DocumentBytes")!.GetValue(restoredItem) is null &&
        storyEnvelopeType.GetProperty("Properties")!.GetValue(restoredEnvelope) is null,
        "The restored workbook retains the operation identity without storing cells or claiming a new download.");
    var lookupWorkbook = documentDeliveryType.GetMethod("RequestWorkbookReconciliationAsync", storyMethods)!;
    var connectionFixture = DispatchProxy.Create(lookupWorkbook.GetParameters()[0].ParameterType, typeof(WorkbookStatusFixture));
    var workbookStatus = (WorkbookStatusFixture)connectionFixture;
    Task<bool> SendWorkbookStatus(string peer, Guid correlation) =>
        (Task<bool>)lookupWorkbook.Invoke(documentStore,
            [connectionFixture, peer, workbookId, correlation, CancellationToken.None])!;
    Require(!await SendWorkbookStatus("wrong-peer", workbookId) &&
        !await SendWorkbookStatus(storyPublisherPeer, Guid.NewGuid()) && workbookStatus.Request is null,
        "A workbook replay cannot query a different peer or use a different correlation.");
    Require(await SendWorkbookStatus(storyPublisherPeer, workbookId), "An exact bound workbook must be recoverable.");
    var statusRequest = workbookStatus.Request!;
    var statusProperties = (Dictionary<string, JsonElement>)storyEnvelopeType.GetProperty("Properties")!.GetValue(statusRequest)!;
    Require(workbookStatus.Peer == storyPublisherPeer &&
        storyEnvelopeType.GetProperty("MessageType")!.GetValue(statusRequest)?.ToString() == "WorkStatusRequest" &&
        (Guid)storyEnvelopeType.GetProperty("MessageId")!.GetValue(statusRequest)! != workbookId &&
        statusProperties["OriginalRequestMessageId"].GetGuid() == workbookId &&
        statusProperties["RequestedSessionId"].GetGuid() == documentSession && statusProperties["TypedWorkbook"].GetBoolean() &&
        !statusProperties.ContainsKey("Parameters"),
        "Recovery requests the exact original effect using a fresh protected status message, without reissuing Invoke.");
    Console.WriteLine("PASS: compiled LocalGPT workbook delivery requires both digests, the exact Council run and a scoped status-only replay.");

    string Format(params string[] chunks)
    {
        var type = localGpt.GetType("LocalGPT.Services.Formatting.ChatResponseFormatter", throwOnError: true)!;
        var formatterConstructor = type.GetConstructors().Single();
        var parameters = formatterConstructor.GetParameters();
        var profile = DispatchProxy.Create(parameters[1].ParameterType, typeof(PlainTextProfile));
        var formatter = formatterConstructor.Invoke(
            new[] { Enum.Parse(parameters[0].ParameterType, "PlainText"), profile, null, "No final answer.", null, CreateLogger(type) });
        var append = type.GetMethod("AppendContent")!;
        var complete = type.GetMethod("Complete")!;
        return string.Concat(chunks.SelectMany(chunk => (IEnumerable<string>)append.Invoke(formatter, [chunk])!)
            .Concat((IEnumerable<string>)complete.Invoke(formatter, null)!));
    }
    const string literal = "Literal &quot; &amp; <script>";
    var settingsWithLiteral = valid.Replace("Conservative", literal);
    var fencedSettings = fence + "json\r\n" + settingsWithLiteral + "\r\n" + fence;
    foreach (var settingsText in new[] { settingsWithLiteral, fencedSettings })
    {
        var formatted = Format(settingsText[..19], settingsText[19..]);
        Require(formatted.Contains("&quot;", StringComparison.Ordinal) && !formatted.Contains("<script>", StringComparison.Ordinal),
            "The production formatter must keep JSON HTML-safe.");
        var semantic = checks.ToSemanticText(formatted, true);
        Require(semantic == settingsText && checks.ToSemanticText(settingsText, false) == semantic,
            "Raw and formatted settings must preserve the same characters, including literal entities.");
        Require(checks.Check(settings, semantic) == true, "Production-formatted settings JSON must pass.");
    }
    foreach (var invalid in new[] { valid[..^1], valid.Replace("256", "4097"), valid.Replace("4096", "\"4096\""),
        valid.Replace("\"parallelModels\":1", "\"parallelModels\":1,\"parallelModels\":1") })
    {
        Require(checks.Check(settings, checks.ToSemanticText(Format(invalid), true)) == false,
            "Formatting must not turn malformed or invalid settings into a correct answer.");
    }
    Console.WriteLine("PASS: raw and production-formatted, fenced and chunked settings agree; literal entities survive one decode.");

    var assessmentType = localGpt.GetType("LocalGPT.Services.NutsBenchmarkAssessment", throwOnError: true)!;
    var assessment = Activator.CreateInstance(assessmentType, null, null, CreateLogger(assessmentType))!;
    var assessAnswer = assessmentType.GetMethod("AssessAnswer", BindingFlags.Instance | BindingFlags.NonPublic)!;
    using var expectedDocument = JsonDocument.Parse("true");
    var expected = new Dictionary<string, JsonElement> { ["approved"] = expectedDocument.RootElement };
    var answers = new (string Text, bool FormatValid, bool Correct)[]
    {
        ("""{"approved":true}""", true, true),
        (checks.ToSemanticText(Format(fence + "json\n{\"approved\":true}\n" + fence), true), true, true),
        ("""{"approved":false}""", true, false),
        ("""{"approved":"true"}""", true, false),
        ("""{"approved":true""", false, false),
        ("""{"approved":true,"approved":true}""", false, false),
        ("""{"approved":true,"details":{"v":1,"v":2}}""", false, false)
    };
    foreach (var (answer, formatValid, correct) in answers)
    {
        var observed = ((bool FormatValid, bool Correct))assessAnswer.Invoke(assessment, new object[] { answer, expected })!;
        Require(observed == (formatValid, correct), $"Unexpected exact-answer disposition for {answer}: {observed}.");
    }
    using var literalDocument = JsonDocument.Parse("\"Literal &quot; &amp; <script>\"");
    var literalExpected = new Dictionary<string, JsonElement> { ["value"] = literalDocument.RootElement };
    var literalJson = """{"value":"Literal &quot; &amp; <script>"}""";
    foreach (var text in new[] { literalJson, checks.ToSemanticText(Format(literalJson), true) })
        Require(((bool, bool))assessAnswer.Invoke(assessment, [text, literalExpected])! == (true, true),
            "Exact JSON comparison must preserve literal entity-like values.");
    Console.WriteLine("PASS: compiled NUTS assessment distinguishes correct, wrong, wrong-type, truncated and duplicate-key answers.");

    var dxRegistryType = localGpt.GetType("LocalGPT.Services.DxAiFunctionRegistry", throwOnError: true)!;
    var dxRegistryConstructor = dxRegistryType.GetConstructors().Single();
    var dxRegistry = dxRegistryConstructor.Invoke(dxRegistryConstructor.GetParameters()
        .Select(parameter => parameter.Name == "logger" ? CreateLogger(dxRegistryType) : null).ToArray());
    var validateDxParameters = dxRegistryType.GetMethod("ValidateInvocationParameters", BindingFlags.Instance | BindingFlags.NonPublic)!;
    const string dxSchema = """
        {"type":"object","properties":{
          "target":{"type":["string","null"],"format":"uuid"},
          "settings":{"type":"object","additionalProperties":false},
          "weights":{"type":"object","minProperties":1,"additionalProperties":{"type":"number","exclusiveMinimum":0}},
          "style":{"$ref":"#/$defs/style"},
          "startUtc":{"type":"string","format":"date-time"}},
          "$defs":{"style":{"type":"object","properties":{"size":{"type":"integer","minimum":1}},"additionalProperties":false}}}
        """;

    foreach (var (payload, expectedErrorPath) in new (string Payload, string? ExpectedErrorPath)[]
    {
        ("""{"target":null,"settings":{},"weights":{"first":0.5},"style":{"size":1},"startUtc":"2030-01-01T10:00:00+01:00"}""", null),
        ("""{"target":42}""", "parameters.target"),
        ("""{"target":"invalid UUID"}""", "parameters.target"),
        ("""{"settings":{"unexpected":true}}""", "parameters.settings.unexpected"),
        ("""{"weights":{}}""", "parameters.weights"),
        ("""{"weights":{"first":"0.5"}}""", "parameters.weights.first"),
        ("""{"weights":{"first":0}}""", "parameters.weights.first"),
        ("""{"style":{"size":0}}""", "parameters.style.size"),
        ("""{"startUtc":"2030-01-01T10:00:00"}""", "parameters.startUtc")
    })
    {
        using var proposedParameters = JsonDocument.Parse(payload);
        var error = (string)validateDxParameters.Invoke(dxRegistry, ["fixture", dxSchema, proposedParameters.RootElement, "parameters"])!;
        Require(expectedErrorPath is null ? error.Length == 0 : error.Contains($"'{expectedErrorPath}'", StringComparison.Ordinal),
            $"DXFunction parameter validation produced an unexpected result for {payload}: {error}");
    }
    Console.WriteLine("PASS: compiled DXFunction validator checks nullable types, closed objects, typed maps, references and timestamps.");

    var scenarioParse = assessmentType.GetMethod("Parse", BindingFlags.Instance | BindingFlags.NonPublic)!;
    var scenarioFreeze = assessmentType.GetMethod("Freeze", BindingFlags.Instance | BindingFlags.NonPublic)!;
    var scenarioReportType = localGpt.GetType("LocalGPT.BusinessObjects.ProviderModelBenchmarkReport", throwOnError: true)!;
    var scenarioJsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);
    const string legacyScenario = """{"name":"Same task","heldOut":true,"cases":[{"name":"Row","teamKey":"Reporting","role":"Editor","prompt":"Review one row.","expected":{"approved":true}}]}""";
    const string scenarioId = "b3bd107c-61ea-43c2-9cd9-aec9fd8d3160";
    var versionedScenario = legacyScenario.Insert(1, $"\"scenarioId\":\"{scenarioId}\",\"revision\":1,");
    (JsonElement Archive, object Original, object Snapshot) FreezeScenario(string json)
    {
        var original = scenarioParse.Invoke(assessment, [json])!;
        var report = Activator.CreateInstance(scenarioReportType)!;
        var snapshot = scenarioFreeze.Invoke(assessment, [original, report])!;
        return (JsonSerializer.SerializeToElement(report, scenarioReportType, scenarioJsonOptions), original, snapshot);
    }
    string ScenarioDigest(JsonElement archive) => archive.GetProperty("nutsScenarioIdentity").GetProperty("sha256").GetString()!;
    var legacyDefinition = FreezeScenario(legacyScenario);
    var frozenDefinition = FreezeScenario(versionedScenario);
    var identity = frozenDefinition.Archive.GetProperty("nutsScenarioIdentity");
    Require(identity.GetProperty("scenarioId").GetGuid() == Guid.Parse(scenarioId) && identity.GetProperty("revision").GetInt32() == 1 &&
        ScenarioDigest(frozenDefinition.Archive).Length == 64, "The serialized report must retain the explicit scenario version.");
    Require(legacyDefinition.Archive.GetProperty("nutsScenarioIdentity").GetProperty("revision").ValueKind == JsonValueKind.Null &&
        legacyDefinition.Archive.GetProperty("nutsHeldOutScenarioSha256").GetString() ==
        frozenDefinition.Archive.GetProperty("nutsHeldOutScenarioSha256").GetString(),
        "Adding version metadata must preserve compatibility with legacy held-out case hashes.");
    Require(ScenarioDigest(FreezeScenario(" \r\n" + versionedScenario).Archive) == ScenarioDigest(frozenDefinition.Archive) &&
        ScenarioDigest(FreezeScenario(versionedScenario.Replace("one row", "two rows")).Archive) != ScenarioDigest(frozenDefinition.Archive) &&
        ScenarioDigest(FreezeScenario(versionedScenario.Replace("\"revision\":1", "\"revision\":2")).Archive) != ScenarioDigest(frozenDefinition.Archive),
        "Formatting is immaterial to the fingerprint. Definition or revision changes must produce a new fingerprint.");
    var scenarioCases = frozenDefinition.Original.GetType().GetProperty("Cases")!;
    ((System.Collections.IList)scenarioCases.GetValue(frozenDefinition.Original)!).Clear();
    Require(((System.Collections.IList)scenarioCases.GetValue(frozenDefinition.Snapshot)!).Count == 1,
        "Changes to a caller's scenario must not mutate the run's frozen definition.");
    foreach (var invalidScenario in new[] { versionedScenario.Replace("\"revision\":1,", ""), versionedScenario.Replace("\"revision\":1", "\"revision\":0"),
        versionedScenario.Replace(scenarioId, Guid.Empty.ToString()) })
    {
        try
        {
            FreezeScenario(invalidScenario);
            throw new InvalidOperationException("Malformed scenario version was accepted.");
        }
        catch (TargetInvocationException exception) when (exception.InnerException is ArgumentException) { }
    }
    Console.WriteLine("PASS: compiled NUTS scenario revisions survive report serialization, preserve legacy held-out keys and freeze the executed definition.");

    var serviceType = localGpt.GetType("LocalGPT.Services.ProviderModelBenchmarkService", throwOnError: true)!;
    var constructor = serviceType.GetConstructors().Single();
    var dependencies = new object?[constructor.GetParameters().Length];
    dependencies[Array.FindIndex(constructor.GetParameters(), parameter => parameter.ParameterType == assessmentType)] = assessment;
    dependencies[^1] = CreateLogger(serviceType);
    var policyIndex = Array.FindIndex(constructor.GetParameters(), parameter => parameter.Name == "runtimePolicy");
    dependencies[policyIndex] = DispatchProxy.Create(constructor.GetParameters()[policyIndex].ParameterType, typeof(ArchivePolicy));
    var sessionsIndex = Array.FindIndex(constructor.GetParameters(), parameter => parameter.Name == "liveSessions");
    dependencies[sessionsIndex] = DispatchProxy.Create(constructor.GetParameters()[sessionsIndex].ParameterType, typeof(EmptyLiveSessions));
    // Use the real archive loader with a fixed buffer setting. This fixture creates no provider client.
    var service = constructor.Invoke(dependencies);
    var readReview = serviceType.GetMethod("TryReadIndependentReview", BindingFlags.Instance | BindingFlags.NonPublic)!;
    var reviewType = localGpt.GetType("LocalGPT.BusinessObjects.ProviderModelCouncilReview", throwOnError: true)!;
    const string validReview = """{"qualityScore":100,"reliabilityScore":0,"recommendedContextTokens":512,"recommendedOutputTokens":64,"rationale":"Reviewed the exact task."}""";
    foreach (var invalidReview in new[]
    {
        "{}", "{", validReview.Replace(",\"rationale\":\"Reviewed the exact task.\"", ""),
        validReview.Replace("100", "\"100\""), validReview.Replace("100", "101"),
        validReview.Replace("512", "511"), validReview.Replace("64", "64.5"),
        validReview.Replace("Reviewed the exact task.", "  "),
        validReview.Replace("\"qualityScore\":100", "\"qualityScore\":100,\"qualityScore\":90")
    })
        Require(!ReadReview(invalidReview), $"Invalid review was accepted: {invalidReview}");
    Require(ReadReview(validReview), "A complete valid review was rejected.");
    Console.WriteLine("PASS: independent review validates all required fields, types, bounds, uniqueness and rationale.");

    bool ReadReview(string text) => (bool)readReview.Invoke(service, [text, 512, 4096, 64, 1024, Activator.CreateInstance(reviewType)!])!;

    var benchmarkTaskType = serviceType.GetNestedType("BenchmarkTask", BindingFlags.NonPublic)!;
    var taskConstructor = benchmarkTaskType.GetConstructors().Single();
    var scoringTask = taskConstructor.Invoke(taskConstructor.GetParameters().Select(parameter => parameter.Name switch
    {
        "Name" or "Prompt" => (object)"format fixture",
        "ExpectedTokens" => Array.Empty<string>(),
        "ExpectJson" => true,
        _ => parameter.DefaultValue
    }).ToArray());
    var scoreQuality = serviceType.GetMethod("ScoreQuality", BindingFlags.NonPublic | BindingFlags.Instance)!;
    double ScoreFormat(string answer) => (double)scoreQuality.Invoke(service, [answer, scoringTask])!;
    Require(ScoreFormat("""{"v":1}""") > 0, "A complete JSON object lost operational format credit.");
    foreach (var malformed in new[] { """{"v":1,}""", """{"v":1} trailing""", """{"v":{"x":1,"x":1}}""", "[]", "provider loading" })
        Require(ScoreFormat(malformed) == 0, "A malformed or non-object response earned format credit.");
    Console.WriteLine("PASS: schema-free JSON format checks require one complete strict object.");

    var load = serviceType.GetMethod("LoadStoredEvidenceAsync")!;
    var root = serviceType.GetField("<BenchmarkEvidenceRoot>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)!;
    root.SetValue(service, Path.Combine(args[3], "BenchmarkEvidence"));
    var reportType = localGpt.GetType("LocalGPT.BusinessObjects.ProviderModelBenchmarkReport", throwOnError: true)!;
    var coverageType = localGpt.GetType("LocalGPT.BusinessObjects.ProviderModelBenchmarkCoverageSnapshot", throwOnError: true)!;
    var taskFailure = """{"AttemptCount":1,"Failure":"ProviderHttpFailure"}""";
    var correctTask = """{"AttemptCount":1,"Succeeded":true,"NutsAnswerCorrect":true}""";
    var coverageReport = JsonSerializer.Deserialize("""
        {"Targets":[{"Model":{"ModelName":"coverage-fixture"},"Profiles":[{"AverageQualityScore":1,"Tasks":[
        """ + string.Join(",", new[] { correctTask }.Concat(Enumerable.Repeat(taskFailure, 9))) + "]}]}]}",
        reportType, new JsonSerializerOptions { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } })!;
    var coverage = Activator.CreateInstance(coverageType, coverageReport)!;
    int Count(string name) => (int)coverageType.GetProperty(name)!.GetValue(coverage)!;
    Require(Count("AttemptedTaskCount") == 10 && Count("SuccessfulTaskCount") == 1 && Count("MeasurableTaskCount") == 1
        && Count("CorrectTaskCount") == 1 && Count("OperationallyBlockedTaskCount") == 9,
        "A high conditional quality score must not inflate operational delivery or answer coverage.");
    Console.WriteLine("PASS: one correct answer and nine provider failures retain separate coverage denominators.");

    var goalType = localGpt.GetType("LocalGPT.Services.GoalExecutionService", throwOnError: true)!;
    var goal = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(goalType);
    var classify = goalType.GetMethod("HasApprovalGatedDeliveryRequirements", BindingFlags.Instance | BindingFlags.NonPublic)!;
    var deliveryMap = new Dictionary<string, List<string>>
    {
        ["publisher.text.insert.propose"] = ["publisher.text.proposal.request"],
        ["publisher.document.create"] = ["publisher.document.create.request"]
    };
    string[] context = ["publisher.business-context", "publisher.documentation.profile"];
    bool IsDelivery(string[] capabilities, string[] functions) => (bool)classify.Invoke(goal, [capabilities, functions, deliveryMap])!;
    Require(IsDelivery([..context, "publisher.text.insert.propose"], []), "Mixed StoryEditor requirements must enter the delivery path.");
    Require(IsDelivery([..context, "publisher.text.insert.propose", "publisher.document.create"], []), "Two mapped effects must enter delivery.");
    Require(!IsDelivery(context, []) && !IsDelivery([..context, "publisher.text.insert.propose", "publisher.unknown"], [])
        && !IsDelivery([..context, "publisher.text.insert.propose"], ["function.unknown"]), "Context-only or unresolved requirements must not enter delivery.");
    Console.WriteLine("PASS: mixed StoryEditor requirements enter exact-capability delivery classification.");

    var ef = Assembly.Load("Microsoft.EntityFrameworkCore");
    var sqlite = Assembly.Load("Microsoft.EntityFrameworkCore.Sqlite");
    var appDirectory = Path.GetDirectoryName(localGpt.Location)!;
    var sqliteLibrary = OperatingSystem.IsWindows() ? "e_sqlite3.dll" : OperatingSystem.IsMacOS() ? "libe_sqlite3.dylib" : "libe_sqlite3.so";
    var sqliteNative = Path.Combine(appDirectory, "runtimes", System.Runtime.InteropServices.RuntimeInformation.RuntimeIdentifier, "native", sqliteLibrary);
    AssemblyLoadContext.Default.ResolvingUnmanagedDll += (_, name) => name == "e_sqlite3" && File.Exists(sqliteNative)
        ? System.Runtime.InteropServices.NativeLibrary.Load(sqliteNative) : IntPtr.Zero;
    Assembly.Load("SQLitePCLRaw.batteries_v2").GetType("SQLitePCL.Batteries_V2")!.GetMethod("Init")!.Invoke(null, null);
    var dbType = localGpt.GetType("LocalGPT.BusinessObjects.EFCore.LocalGptMemoryDbContext", throwOnError: true)!;
    var builderType = ef.GetType("Microsoft.EntityFrameworkCore.DbContextOptionsBuilder`1")!.MakeGenericType(dbType);
    var builder = Activator.CreateInstance(builderType)!;
    var useSqlite = sqlite.GetType("Microsoft.EntityFrameworkCore.SqliteDbContextOptionsBuilderExtensions")!.GetMethods()
        .Single(method => method.Name == "UseSqlite" && !method.IsGenericMethod && method.GetParameters() is
            [_, { ParameterType: var connectionString }, _] && connectionString == typeof(string));
    useSqlite.Invoke(null, [builder, $"Data Source={Path.Combine(args[3], "deferred-fixture.sqlite")}", null]);
    var options = builderType.GetProperties().Single(property => property.Name == "Options"
        && property.DeclaringType == builderType).GetValue(builder)!;
    var deferredType = localGpt.GetType("LocalGPT.Services.DeferredDxAiInvocationService", throwOnError: true)!;
    var deferredConstructor = deferredType.GetConstructors().Single();
    var dbFactory = (FixtureDbContextFactory)DispatchProxy.Create(deferredConstructor.GetParameters()[1].ParameterType, typeof(FixtureDbContextFactory));
    dbFactory.Open = () => Activator.CreateInstance(dbType, options)!;
    var collaboration = DispatchProxy.Create(deferredConstructor.GetParameters().Single(p =>
        p.ParameterType.Name == "IHumanCollaborationService").ParameterType, typeof(NoHumanActions));
    var deferred = deferredConstructor.Invoke([null, dbFactory, null, null, CreateLogger(deferredType), collaboration, Type.Missing]);
    var deferredRun = Guid.NewGuid();
    var relatedRequest = Guid.NewGuid();
    var deferredEntity = localGpt.GetType("LocalGPT.BusinessObjects.DeferredDxAiInvocation", throwOnError: true)!;
    var firstCreated = DateTime.UtcNow;
    using (var db = (IDisposable)dbFactory.Open())
    {
        var database = dbType.GetProperty("Database")!.GetValue(db)!;
        database.GetType().GetMethod("EnsureCreated", Type.EmptyTypes)!.Invoke(database, null);
        for (int index = 0; index < 67; index++)
        {
            var row = Activator.CreateInstance(deferredEntity)!;
            deferredEntity.GetProperty("ApprovalRequestId")!.SetValue(row, index == 65 ? relatedRequest : Guid.NewGuid());
            deferredEntity.GetProperty("CouncilRunId")!.SetValue(row, index == 66 ? Guid.NewGuid() : deferredRun);
            deferredEntity.GetProperty("CreatedAtUtc")!.SetValue(row, firstCreated.AddSeconds(index));
            deferredEntity.GetProperty("FunctionName")!.SetValue(row, index < 65 ? "fixture.unrelated" : "publisher.text.proposal.request");
            dbType.GetMethod("Add", 0, [typeof(object)])!.Invoke(db, [row]);
        }
        dbType.GetMethod("SaveChanges", Type.EmptyTypes)!.Invoke(db, null);
    }
    var scopedQuery = deferredType.GetMethod("GetForRunFunctionsAsync")!;
    var scoped = (Task)scopedQuery.Invoke(deferred, [deferredRun, new[] { "PUBLISHER.TEXT.PROPOSAL.REQUEST" }, CancellationToken.None])!;
    await scoped;
    var relevant = ((System.Collections.IEnumerable)scoped.GetType().GetProperty("Result")!.GetValue(scoped)!).Cast<object>().ToArray();
    Require(relevant.Length == 1 && (Guid)relevant[0].GetType().GetProperty("ApprovalRequestId")!.GetValue(relevant[0])! == relatedRequest,
        "The scoped query must find the matching request after 65 unrelated records and exclude a matching function from another run.");
    Console.WriteLine("PASS: SQLite delivery query finds the intended request after 65 unrelated approvals.");

    const string publisherPeer = "PublisherStudio:test";
    const string createDocument = "publisher.document.create";
    const string proposeStory = "publisher.text.insert.propose";
    const string broker = "organic.plugin.invoke";
    const string proposalTarget = "StoryEditor:24:unique";
    var sessionTarget = Guid.NewGuid().ToString("D");
    var documentWork = Guid.NewGuid();
    var brokerDocumentCorrelation = Guid.NewGuid();
    var documentMessage = Guid.NewGuid();
    var storyWork = Guid.NewGuid();
    var storyCorrelation = Guid.NewGuid();
    var documentApproval = Guid.NewGuid();
    var storyApproval = Guid.NewGuid();
    using (var db = (IDisposable)dbFactory.Open())
    {
        void AddDelivery(string function, object parameters, string receiptPeer, string receiptCapability,
            Guid work, Guid correlation, Guid approval, Guid? message = null)
        {
            var row = Activator.CreateInstance(deferredEntity)!;
            var value = new Dictionary<string, object>
            {
                { "PeerId", receiptPeer }, { "CapabilityKey", receiptCapability },
                { "WorkItemId", work }, { "CorrelationId", correlation }
            };
            if (message is Guid messageId)
                value.Add("RequestMessageId", messageId);
            var summary = JsonSerializer.Serialize(new
            {
                Succeeded = true,
                Value = value
            });
            deferredEntity.GetProperty("ApprovalRequestId")!.SetValue(row, approval);
            deferredEntity.GetProperty("CouncilRunId")!.SetValue(row, deferredRun);
            deferredEntity.GetProperty("FunctionName")!.SetValue(row, function);
            deferredEntity.GetProperty("ParametersJson")!.SetValue(row, JsonSerializer.Serialize(parameters));
            deferredEntity.GetProperty("Status")!.SetValue(row, "Completed");
            deferredEntity.GetProperty("ResultStatus")!.SetValue(row, "Queued");
            deferredEntity.GetProperty("ResultSummary")!.SetValue(row, summary);
            dbType.GetMethod("Add", 0, [typeof(object)])!.Invoke(db, [row]);
        }

        void AddBroker(string capability, string peer, string target, string receiptPeer, string receiptCapability,
            Guid work, Guid correlation, Guid approval, Guid? message = null) =>
            AddDelivery(broker, new { peerId = peer, capabilityKey = capability, payload = new { sessionId = target } },
                receiptPeer, receiptCapability, work, correlation, approval, message);

        AddBroker("publisher.document.read", publisherPeer, sessionTarget, publisherPeer, createDocument, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        AddBroker(createDocument, "other-peer", sessionTarget, publisherPeer, createDocument, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        AddBroker(createDocument, publisherPeer, "other-session", publisherPeer, createDocument, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        AddBroker(createDocument, publisherPeer, sessionTarget, "other-peer", createDocument, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        AddBroker(createDocument, publisherPeer, sessionTarget, publisherPeer, proposeStory, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        AddBroker(createDocument, publisherPeer, Guid.Parse(sessionTarget).ToString("B").ToUpperInvariant(),
            publisherPeer, createDocument, documentWork, brokerDocumentCorrelation, documentApproval, documentMessage);
        AddDelivery("publisher.text.proposal.request", new { target = proposalTarget }, "other-peer", proposeStory,
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        AddDelivery("publisher.text.proposal.request", new { target = "StoryEditor:25:other" }, publisherPeer, proposeStory,
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        AddDelivery("publisher.text.proposal.request", new { target = proposalTarget }, publisherPeer, proposeStory,
            storyWork, storyCorrelation, storyApproval);
        dbType.GetMethod("SaveChanges", Type.EmptyTypes)!.Invoke(db, null);
    }
    var checkpointType = localGpt.GetType("LocalGPT.BusinessObjects.GoalExecutionCheckpoint", throwOnError: true)!;
    var checkpoint = JsonSerializer.Deserialize(JsonSerializer.Serialize(new
    {
        RequestingPeerId = publisherPeer,
        RequiredCapabilities = new[] { createDocument, proposeStory },
        ExternalProjectContextJson = JsonSerializer.Serialize(new { Target = proposalTarget, SessionId = sessionTarget, PeerId = "untrusted-payload-peer" })
    }), checkpointType)!;
    var resolver = goalType.GetMethod("ResolveScopedDeliveryRequirements", BindingFlags.Instance | BindingFlags.NonPublic)!;
    var requirements = resolver.Invoke(goal, [checkpoint, deliveryMap])!;
    var deliveryQuery = deferredType.GetMethod("GetForRunDeliveryAsync")!;
    var found = (Task)deliveryQuery.Invoke(deferred, [deferredRun, requirements, CancellationToken.None])!;
    await found;
    var matches = ((System.Collections.IEnumerable)found.GetType().GetProperty("Result")!.GetValue(found)!).Cast<object>()
        .ToDictionary(item => (string)item.GetType().GetProperty("CapabilityKey")!.GetValue(item)!);
    void RequireDelivery(string capability, Guid approval, Guid work, Guid correlation, Guid? message)
    {
        var evidence = matches[capability];
        var request = evidence.GetType().GetProperty("Request")!.GetValue(evidence)!;
        var dispatch = evidence.GetType().GetProperty("Dispatch")!.GetValue(evidence)!;
        Require((Guid)request.GetType().GetProperty("ApprovalRequestId")!.GetValue(request)! == approval &&
            (Guid)dispatch.GetType().GetProperty("WorkItemId")!.GetValue(dispatch)! == work &&
            (Guid)dispatch.GetType().GetProperty("CorrelationId")!.GetValue(dispatch)! == correlation &&
            (Guid?)dispatch.GetType().GetProperty("RequestMessageId")!.GetValue(dispatch) == message,
            "The target, capability, peer and dispatch must come from the matching approved invocation.");
    }
    Require(matches.Count == 2, "The two distinct effects must match after excluding unrelated broker calls and wrong peers or targets.");
    RequireDelivery(createDocument, documentApproval, documentWork, brokerDocumentCorrelation, documentMessage);
    RequireDelivery(proposeStory, storyApproval, storyWork, storyCorrelation, null);
    var vocabularyType = localGpt.GetType("LocalGPT.BusinessObjects.LocalGptVocabularySnapshot", throwOnError: true)!;
    var vocabulary = Activator.CreateInstance(vocabularyType)!;
    vocabularyType.GetProperty("DeferredCompleted")!.SetValue(vocabulary, "Completed");
    var classifyDispatch = goalType.GetMethod("ClassifyScopedDeliveryRequest", BindingFlags.Instance | BindingFlags.NonPublic)!;
    var dispatched = matches[createDocument];
    var unverified = Activator.CreateInstance(dispatched.GetType(), createDocument,
        dispatched.GetType().GetProperty("Request")!.GetValue(dispatched), null)!;
    Require((string)classifyDispatch.Invoke(goal, [dispatched, vocabulary])! == "ApprovalGatedRequestDispatched" &&
        (string)classifyDispatch.Invoke(goal, [unverified, vocabulary])! == "ApprovalGatedRequestUnknown",
        "A local completed approval without trustworthy dispatch identifiers cannot be reported as dispatched.");
    Console.WriteLine("PASS: exact linked document broker and StoryEditor dispatch match authenticated origin, capability and target.");

    var completeVerifiedDelivery = goalType.GetMethod("CompleteVerifiedDeliveryGoal", BindingFlags.Instance | BindingFlags.NonPublic)!;
    var verifyStoryStatus = goalType.GetMethod("IsVerifiedStoryDelivery", BindingFlags.Instance | BindingFlags.NonPublic)!;
    var storyReviewStatusType = verifyStoryStatus.GetParameters()[0].ParameterType;
    bool StoryStatusVerified(string status, bool reviewableProposal) => (bool)verifyStoryStatus.Invoke(goal,
        [Enum.Parse(storyReviewStatusType, status), reviewableProposal])!;
    Require(StoryStatusVerified("Pending", true) && !StoryStatusVerified("Pending", false) &&
        StoryStatusVerified("Applying", true) && !StoryStatusVerified("Applying", false) &&
        StoryStatusVerified("Applied", false) && StoryStatusVerified("Corrected", false) &&
        !StoryStatusVerified("Declined", false) && !StoryStatusVerified("Declined", true),
        "A durable reviewable proposal is a distinct boundary from an applied or corrected StoryEditor draft.");
    var storyRun = Guid.NewGuid();
    var documentDispatch = new { WorkItemId = documentWork, CorrelationId = brokerDocumentCorrelation, RequestMessageId = documentMessage };
    var storyDispatch = new { WorkItemId = storyWork, CorrelationId = storyCorrelation, RequestMessageId = Guid.NewGuid() };
    object DeliveryEvidence(string kind, string capability, Guid run, object delivery, bool succeeded = false) =>
        new { Kind = kind, CapabilityKey = capability, CouncilRunId = run, DeliveryDispatch = delivery, Succeeded = succeeded };
    var documentRequest = DeliveryEvidence("ApprovalGatedRequestDispatched", createDocument, deferredRun, documentDispatch);
    var documentOutcome = DeliveryEvidence("PublisherDocumentCreationOutcome", createDocument, deferredRun, documentDispatch, true);
    var storyRequest = DeliveryEvidence("ApprovalGatedRequestDispatched", proposeStory, storyRun, storyDispatch);
    var storyOutcome = DeliveryEvidence("PublisherStoryDraftOutcome", proposeStory, storyRun, storyDispatch, true);

    object DeliveryCheckpoint(object storyEvidence, string? extraRequirement = null, int storyState = 1,
        int expectedArtifacts = 0, object? requestEvidence = null, string? storyBoundary = null) => JsonSerializer.Deserialize(JsonSerializer.Serialize(new
        {
            State = 1,
            RequestingPeerId = publisherPeer,
            ExternalProjectContextJson = JsonSerializer.Serialize(new { StoryDeliveryBoundary = storyBoundary }),
            KeyaccountPendingObjective = "Delivery follow-up",
            KeyaccountExpectedArtifacts = expectedArtifacts,
            Steps = new[] { new { Key = "document" }, new { Key = "story" } },
            RequiredCapabilities = new[] { createDocument, "publisher.business-context", "publisher.documentation.profile", proposeStory }
                .Concat(extraRequirement is null ? Array.Empty<string>() : new[] { extraRequirement }),
            Receipts = new[]
            {
                new { StepKey = "document", CouncilRunId = deferredRun, State = 1, Answer = "Prepared the request.", Evidence = new[] { documentRequest, documentOutcome } },
                new { StepKey = "story", CouncilRunId = storyRun, State = storyState, Answer = "Prepared the story.", Evidence = new[] { requestEvidence ?? storyRequest, storyEvidence } }
            }
        }), checkpointType)!;

    var proposalOutcome = DeliveryEvidence("PublisherStoryProposalOutcome", proposeStory, storyRun, storyDispatch, true);
    var incompleteGoals = new[]
    {
        DeliveryCheckpoint(DeliveryEvidence("PublisherStoryDraftOutcome", proposeStory, storyRun, storyDispatch)),
        DeliveryCheckpoint(DeliveryEvidence("PublisherStoryDraftOutcome", proposeStory, storyRun,
            storyDispatch with { CorrelationId = Guid.NewGuid() }, true)),
        DeliveryCheckpoint(DeliveryEvidence("PublisherStoryDraftOutcome", proposeStory, storyRun,
            storyDispatch with { WorkItemId = Guid.NewGuid() }, true)),
        DeliveryCheckpoint(DeliveryEvidence("PublisherStoryDraftOutcome", proposeStory, storyRun,
            storyDispatch with { RequestMessageId = Guid.NewGuid() }, true)),
        DeliveryCheckpoint(DeliveryEvidence("PublisherStoryDraftOutcome", proposeStory, deferredRun, storyDispatch, true)),
        DeliveryCheckpoint(DeliveryEvidence("PublisherDocumentCreationOutcome", proposeStory, storyRun, storyDispatch, true)),
        DeliveryCheckpoint(storyOutcome, extraRequirement: "publisher.screen.capture"),
        DeliveryCheckpoint(storyOutcome, storyState: 3),
        DeliveryCheckpoint(storyOutcome, expectedArtifacts: 1),
        DeliveryCheckpoint(storyOutcome, requestEvidence: DeliveryEvidence("ApprovalGatedRequestPending", proposeStory, storyRun, storyDispatch)),
        DeliveryCheckpoint(proposalOutcome),
        DeliveryCheckpoint(proposalOutcome, storyBoundary: "Unknown")
    };
    foreach (var incomplete in incompleteGoals)
        Require(!(bool)completeVerifiedDelivery.Invoke(goal, [incomplete, null])! &&
            Convert.ToInt32(checkpointType.GetProperty("State")!.GetValue(incomplete)) == 1,
            "A partial, unrelated, failed or pending receiver outcome must preserve the verification checkpoint.");

    var verifiedGoal = DeliveryCheckpoint(storyOutcome);
    Require((bool)completeVerifiedDelivery.Invoke(goal, [verifiedGoal, null])! &&
        Convert.ToInt32(checkpointType.GetProperty("State")!.GetValue(verifiedGoal)) == 2 &&
        (string)checkpointType.GetProperty("KeyaccountPendingObjective")!.GetValue(verifiedGoal)! == string.Empty,
        "Both separately scoped receiving effects must close the same goal and clear its follow-up.");
    var reopenedGoal = JsonSerializer.Deserialize(JsonSerializer.Serialize(verifiedGoal), checkpointType)!;
    Require(!(bool)completeVerifiedDelivery.Invoke(goal, [reopenedGoal, null])! &&
        Convert.ToInt32(checkpointType.GetProperty("State")!.GetValue(reopenedGoal)) == 2,
        "Rejoining an already completed durable goal must keep the same result without another transition.");
    Require((bool)completeVerifiedDelivery.Invoke(goal, [DeliveryCheckpoint(proposalOutcome, storyBoundary: "ReviewableProposal"), null])!,
        "The native request's explicit proposal boundary can close with a reviewable receiver receipt.");
    Console.WriteLine("PASS: PublisherStudio goal completion requires every exact authenticated receiving effect and survives rejoin.");

    var trainingType = localGpt.GetType("LocalGPT.Services.ModelTrainingService", throwOnError: true)!;
    var training = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(trainingType);
    var progress = trainingType.GetMethod("TryReadTrainerProgress", BindingFlags.Instance | BindingFlags.NonPublic)!;
    foreach (var (mode, unit) in new[] { ("optimizer_steps", "optimizer steps"), ("mlx_iterations", "MLX iterations") })
    {
        var record = JsonSerializer.Serialize(new { @event = "schedule", mode, effective_step_budget = 60, requested_epochs = 3 });
        var phase = progress.Invoke(training, [record])?.ToString();
        Require(phase?.Contains($"60 {unit}", StringComparison.Ordinal) == true
            && phase.Contains("(3) do not control", StringComparison.Ordinal), "The job monitor must preserve the controlling budget and requested epochs.");
    }
    Console.WriteLine("PASS: compiled job monitor identifies the controlling training schedule for both backends.");

    var runId = Guid.NewGuid();
    var missingPlanId = Guid.NewGuid();
    var planned = Activator.CreateInstance(reportType)!;
    reportType.GetProperty("RunId")!.SetValue(planned, runId);
    reportType.GetProperty("PlannedTasksPerProfile")!.SetValue(planned, new List<string> { "Fixture A", "Fixture B" });
    var disposition = reportType.GetProperty("Disposition")!;
    var dispositionType = Nullable.GetUnderlyingType(disposition.PropertyType)!;
    disposition.SetValue(planned, Enum.Parse(dispositionType, "Running"));
    var writeArchive = serviceType.GetMethod("WriteArchiveAsync", BindingFlags.Instance | BindingFlags.NonPublic)!;
    await (Task)writeArchive.Invoke(service, [planned, "plan.json"])!;
    var model = Activator.CreateInstance(localGpt.GetType("LocalGPT.BusinessObjects.ProviderModelReference", throwOnError: true)!)!;
    model.GetType().GetProperty("ModelName")!.SetValue(model, "test-fixture");
    var taskType = localGpt.GetType("LocalGPT.BusinessObjects.ProviderModelBenchmarkTaskResult", throwOnError: true)!;
    var outcome = Activator.CreateInstance(taskType)!;
    taskType.GetProperty("TaskName")!.SetValue(outcome, "Fixture A");
    taskType.GetProperty("ResponseCompleted")!.SetValue(outcome, true);
    taskType.GetProperty("AnswerCorrect")!.SetValue(outcome, false);
    taskType.GetProperty("AttemptCount")!.SetValue(outcome, 2);
    var writeTask = serviceType.GetMethod("TryPersistFullTaskEvidenceAsync", BindingFlags.Instance | BindingFlags.NonPublic)!;
    var artifact = await (Task<string>)writeTask.Invoke(service, [runId, model, "Fixture", 1, "prompt", "trace", "answer", outcome])!;
    var orphan = await (Task<string>)writeTask.Invoke(service, [missingPlanId, model, "Fixture", 1, "prompt", "trace", "answer", outcome])!;
    var recoveredPlan = (await LoadReport(runId))!;
    var recoveredWithoutPlan = (await LoadReport(missingPlanId))!;
    Require(disposition.GetValue(recoveredPlan)?.ToString() == "Interrupted" &&
        (DateTimeOffset)reportType.GetProperty("CompletedAtUtc")!.GetValue(recoveredPlan)! == default &&
        ((List<string>)reportType.GetProperty("PlannedTasksPerProfile")!.GetValue(recoveredPlan)!).Count == 2,
        "Plan recovery changed its denominator or inferred a completion time.");
    Require(disposition.GetValue(recoveredWithoutPlan) is null &&
        (DateTimeOffset)reportType.GetProperty("StartedAtUtc")!.GetValue(recoveredWithoutPlan)! == default &&
        reportType.GetProperty("PlannedTasksPerProfile")!.GetValue(recoveredWithoutPlan) is null,
        "Task-only recovery inferred a plan or terminal outcome.");
    foreach (var (report, id) in new[] { (recoveredPlan, artifact), (recoveredWithoutPlan, orphan) })
    {
        var saved = ReadUnlinkedTask(report);
        Require(id.Length > 0 && (string?)taskType.GetProperty("EvidenceArtifactId")!.GetValue(saved) == id &&
            (bool?)taskType.GetProperty("ResponseCompleted")!.GetValue(saved) == true &&
            (bool?)taskType.GetProperty("AnswerCorrect")!.GetValue(saved) == false &&
            (int)taskType.GetProperty("AttemptCount")!.GetValue(saved)! == 2,
            "Recovered task changed its stable ID or recorded outcome.");
    }
    using (var export = (await (Task<Stream?>)serviceType.GetMethod("OpenStoredEvidenceExportAsync")!
        .Invoke(service, [runId, CancellationToken.None])!)!)
    using (var json = await JsonDocument.ParseAsync(export))
    {
        var exportedReport = json.RootElement.GetProperty("report");
        Require(exportedReport.GetProperty("disposition").GetString() == "Interrupted" &&
            exportedReport.GetProperty("unlinkedTasks")[0].GetProperty("task").GetProperty("evidenceArtifactId").GetString() == artifact,
            "History export lost the interrupted outcome or original task reference.");
    }
    disposition.SetValue(planned, Enum.Parse(dispositionType, "Cancelled"));
    await (Task)writeArchive.Invoke(service, [planned, "report.json"])!;
    Require(disposition.GetValue(await LoadReport(runId))?.ToString() == "Cancelled", "The saved plan shadowed the terminal report.");
    var listing = (Task)serviceType.GetMethod("GetStoredEvidenceAsync")!.Invoke(service, [20, CancellationToken.None])!;
    await listing;
    var listedRuns = ((System.Collections.IEnumerable)listing.GetType().GetProperty("Result")!.GetValue(listing)!)
        .Cast<object>().Select(item => (Guid)item.GetType().GetProperty("RunId")!.GetValue(item)!).ToHashSet();
    Require(listedRuns.SetEquals([runId, missingPlanId]), "Evidence history dropped a recovered run.");
    Console.WriteLine("PASS: archive owners preserve plan and task evidence, report unknowns, and prefer a terminal report when present.");

    async Task<object?> LoadReport(Guid id)
    {
        var read = (Task)load.Invoke(service, [id, CancellationToken.None])!;
        await read;
        return read.GetType().GetProperty("Result")!.GetValue(read);
    }

    object ReadUnlinkedTask(object report)
    {
        var linked = (System.Collections.IEnumerable)reportType.GetProperty("UnlinkedTasks")!.GetValue(report)!;
        var recovered = linked.Cast<object>().Single();
        return recovered.GetType().GetProperty("Task")!.GetValue(recovered)!;
    }

    var fixtures = new (string Run, string Task)[]
    {
        ("2dac228352b243c693bcdf1756812293", "task-b0f8e94b2c94578c-d37784e37891-01.json"),
        ("a8e709bb533245339c09ae79ffaefb16", "task-b0f8e94b2c94578c-62f3b4341e25-01.json"),
        ("f77022f5ea094165a5d21bd357746aae", "task-7648ee7265f3ff54-ebdb7e5dc01b-01.json")
    };
    if (args[4] != "-")
    {
        root.SetValue(service, args[4]);
        foreach (var (run, taskFile) in fixtures)
        {
            var report = await LoadReport(Guid.ParseExact(run, "N"));
            Require(report is not null, $"Missing legacy report {run} in the supplied evidence directory.");
            var task = ReadUnlinkedTask(report!);
            Require((string?)taskType.GetProperty("EvidenceArtifactId")!.GetValue(task) == $"{run}/{taskFile}",
                $"Recovered artifact identity differs for {run}.");
            Require(taskType.GetProperty("ResponseCompleted")!.GetValue(task) is null &&
                taskType.GetProperty("AnswerCorrect")!.GetValue(task) is null && taskType.GetProperty("Failure")!.GetValue(task) is null,
                $"The legacy artifact for {run} has an inferred terminal outcome.");
            Console.WriteLine($"PASS: restored {run}/{taskFile} with original outcome fields unknown.");
        }
    }
}

object CreateLogger(Type serviceType)
{
    var logger = typeof(NullLogger<>).MakeGenericType(serviceType);
    return logger.GetField("Instance", BindingFlags.Static | BindingFlags.Public)?.GetValue(null)
        ?? logger.GetProperty("Instance", BindingFlags.Static | BindingFlags.Public)!.GetValue(null)!;
}

bool RejectsCreation(Action action)
{
    try { action(); return false; }
    catch (TargetInvocationException exception) when (exception.InnerException is InvalidOperationException) { return true; }
}

void Require(bool condition, string message)
{
    if (!condition)
        throw new InvalidOperationException(message);
}

int SumWrongControl()
{
    var sum = 0;
    for (var i = 1; i < 5; i++)
        sum += i;
    return sum;
}

int SumInclusiveControl()
{
    var sum = 0;
    for (var i = 1; i <= 5; i++)
        sum += i;
    return sum;
}

int SumExclusiveControl()
{
    var sum = 0;
    for (var i = 1; i < 6; i++)
        sum += i;
    return sum;
}

async Task TestPublisherMediaAsync(Assembly publisher)
{
    var type = publisher.GetType("PublisherStudio.Services.OrganicPlugins.PublisherGeneratedMediaService", true)!;
    var ctor = type.GetConstructors().Single();
    var signature = ctor.GetParameters();
    var connection = DispatchProxy.Create(signature[0].ParameterType, typeof(MediaWireFixture));
    var codec = DispatchProxy.Create(signature[1].ParameterType, typeof(MediaWireFixture));
    var state = Activator.CreateInstance(signature[0].ParameterType.GetProperty("State")!.PropertyType)!;
    const string peer = "localgpt:media-fixture";
    state.GetType().GetProperty("IsLinked")!.SetValue(state, true);
    state.GetType().GetProperty("PeerId")!.SetValue(state, peer);
    var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
    var replies = ((MediaWireFixture)connection).Replies;
    replies["get_State"] = _ => state;
    replies["SendEnvelopeAsync"] = _ => Task.FromResult(Guid.NewGuid());
    ((MediaWireFixture)codec).Replies["get_JsonOptions"] = _ => json;
    var optionsType = signature[2].ParameterType.GenericTypeArguments.Single();
    var options = typeof(Options).GetMethod(nameof(Options.Create))!.MakeGenericMethod(optionsType)
        .Invoke(null, [Activator.CreateInstance(optionsType)]);
    var service = ctor.Invoke([connection, codec, options, CreateLogger(type)]);
    var download = type.GetMethod("DownloadAsync")!;
    var fromResult = typeof(Task).GetMethod(nameof(Task.FromResult))!;

    async Task Verify(string kind, string contentType, byte[] bytes, string check)
    {
        var digest = Convert.ToHexString(SHA256.HashData(bytes));
        var second = bytes[4..];
        if (check == "altered bytes") second[^1] ^= 1;
        var offset = 0;
        replies["WaitForResultAsync"] = method =>
        {
            var envelopeType = method.ReturnType.GenericTypeArguments.Single();
            var envelope = Activator.CreateInstance(envelopeType)!;
            var messageType = envelopeType.GetProperty("MessageType")!;
            messageType.SetValue(envelope, Enum.Parse(messageType.PropertyType, "WorkResult"));
            envelopeType.GetProperty("SourcePeerId")!.SetValue(envelope, peer);
            envelopeType.GetProperty("CapabilityKey")!.SetValue(envelope, "localgpt.media.delivery.read");
            var receipt = new Dictionary<string, object?>
            {
                ["status"] = "Ready", ["artifactId"] = "fixture", ["fileName"] = "fixture.media",
                ["contentType"] = contentType, ["length"] = bytes.Length, ["offset"] = offset,
                ["data"] = offset == 0 ? bytes[..4] : second
            };
            if (check != "legacy" && (offset == 0 || check != "missing digest"))
                receipt["sha256"] = offset > 0 && check == "changed digest" ? new string('0', 64) : digest;
            envelopeType.GetProperty("Properties")!.SetValue(envelope,
                new Dictionary<string, JsonElement> { ["Media"] = JsonSerializer.SerializeToElement(receipt, json) });
            offset += 4;
            return fromResult.MakeGenericMethod(envelopeType).Invoke(null, [envelope]);
        };

        var downloadTask = (Task)download.Invoke(service, [peer, Guid.NewGuid(), kind, CancellationToken.None])!;
        try
        {
            await downloadTask;
            Require(check is "valid" or "legacy", $"Publisher accepted media with {check}.");
            var asset = downloadTask.GetType().GetProperty("Result")!.GetValue(downloadTask)!;
            var delivered = (byte[])asset.GetType().GetProperty("Bytes")!.GetValue(asset)!;
            Require(delivered.SequenceEqual(bytes) && offset == 8, $"Publisher did not reconstruct both {kind} chunks.");
        }
        catch (InvalidDataException)
        {
            Require(check is "altered bytes" or "changed digest" or "missing digest",
                $"Publisher rejected {kind} media for the {check} case.");
        }
    }

    byte[] png = [137, 80, 78, 71, 13, 10, 26, 10, 7, 8];
    await Verify("picture", "image/png", png, "valid");
    await Verify("video", "video/mp4", [0, 0, 0, 12, 102, 116, 121, 112, 7, 8, 9, 10], "valid");
    await Verify("audio", "audio/wav", "RIFF0000WAVE"u8.ToArray(), "valid");
    foreach (var check in new[] { "legacy", "altered bytes", "changed digest", "missing digest" })
        await Verify("picture", "image/png", png, check);
    Console.WriteLine("PASS: PublisherStudio reconstructed PNG, MP4 and WAV delivery chunks, accepted legacy receipts and rejected altered bytes or inconsistent SHA-256.");
}

public class WorkbookStatusFixture : DispatchProxy
{
    public object? Request { get; private set; }
    public string? Peer { get; private set; }

    protected override object? Invoke(MethodInfo? method, object?[]? arguments)
    {
        if (method?.Name != "SendAsync" || arguments is not [string peer, { } request, CancellationToken])
            throw new InvalidOperationException($"Unexpected workbook status call {method?.Name}.");
        Peer = peer;
        Request = request;
        return Task.FromResult(true);
    }
}

public class MediaWireFixture : DispatchProxy
{
    public Dictionary<string, Func<MethodInfo, object?>> Replies { get; } = new(StringComparer.Ordinal);

    protected override object? Invoke(MethodInfo? method, object?[]? arguments) =>
        Replies[method!.Name](method);
}

public class ArchivePolicy : DispatchProxy
{
    protected override object? Invoke(MethodInfo? method, object?[]? arguments)
    {
        if (method?.Name != "GetJson" || arguments?[0] is not "ModelBenchmarkRuntimeParametersJson")
            throw new InvalidOperationException($"Unexpected archive policy call {method?.Name}.");

        var values = Activator.CreateInstance(method.GetGenericArguments().Single())!;
        values.GetType().GetProperty("EvidenceStreamBufferBytes")!.SetValue(values, 4096);
        values.GetType().GetProperty("MaximumPersistedEvidenceItems")!.SetValue(values, 30);
        return values;
    }
}

public class EmptyLiveSessions : DispatchProxy
{
    protected override object? Invoke(MethodInfo? method, object?[]? arguments) =>
        method?.Name is "Get" or "GetSummary" ? null : throw new InvalidOperationException(method?.Name);
}

public class NoHumanActions : DispatchProxy
{
    protected override object? Invoke(MethodInfo? method, object?[]? args) =>
        throw new InvalidOperationException("Reading deferred evidence cannot request a human action.");
}

public class FixtureDbContextFactory : DispatchProxy
{
    public Func<object> Open { get; set; } = null!;

    protected override object? Invoke(MethodInfo? method, object?[]? arguments) => method?.Name switch
    {
        "CreateDbContext" => Open(),
        "CreateDbContextAsync" => typeof(Task).GetMethod(nameof(Task.FromResult))!
            .MakeGenericMethod(method.ReturnType.GetGenericArguments()[0]).Invoke(null, [Open()]),
        _ => throw new InvalidOperationException(method?.Name)
    };
}

public class PlainTextProfile : DispatchProxy
{
    protected override object? Invoke(MethodInfo? method, object?[]? arguments) =>
        method?.Name == "NormalizeContent" ? arguments![0] : throw new InvalidOperationException(method?.Name);
}
'@ | Set-Content -LiteralPath (Join-Path $stage 'Program.cs') -Encoding UTF8

    $reportArgument = if ($HistoricalReport) { (Resolve-Path -LiteralPath $HistoricalReport).Path } else { '-' }
    $publisherArgument = if ($PublisherAssembly) { (Resolve-Path -LiteralPath $PublisherAssembly).Path } else { '-' }
    $localGptArgument = if ($LocalGptAssembly) { (Resolve-Path -LiteralPath $LocalGptAssembly).Path } else { '-' }
    $legacyRootArgument = if ($LegacyEvidenceRoot) { (Resolve-Path -LiteralPath $LegacyEvidenceRoot).Path } else { '-' }
    & $dotnet run --project (Join-Path $stage 'EvidenceChecks.csproj') -- $reportArgument $publisherArgument $localGptArgument $stage $legacyRootArgument
    if ($LASTEXITCODE -ne 0) {
        throw "NUTS evidence assertions failed with exit code $LASTEXITCODE."
    }
}
finally {
    $temp = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
    $target = [IO.Path]::GetFullPath($stage)
    if ($target.StartsWith($temp, [StringComparison]::Ordinal) -and
        ([IO.Path]::GetFileName($target) -match '^localgpt-nuts-evidence-[0-9a-f]{32}$') -and
        (Test-Path -LiteralPath $target -PathType Container)) {
        Remove-Item -LiteralPath $target -Recurse -Force
    }
}
