using LocalGPT.Services.Benchmarking;
namespace LocalGPT.Validation;

using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using LocalGPT.BusinessObjects;
using LocalGPT.Components.Shared;
using LocalGPT.Interfaces;
using LocalGPT.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

internal sealed partial class BenchmarkFaultQualification(string directory)
{
    private readonly Type serviceType = typeof(ProviderModelBenchmarkService);
    private readonly ProviderModelReference model = new() { ModelName = "controlled-stream" };

    public async Task VerifyAsync()
    {
        VerifyReviewerDiagnostics();
        VerifyThinkingProfiles();
        await VerifyHostRecoveryAsync();
        await VerifyContinuationAsync();
        foreach (var (fault, failure, calls) in new[]
        {
            ("malformed", ProviderBenchmarkTaskFailure.InvalidResponseFormat, 1),
            ("wrong", ProviderBenchmarkTaskFailure.WrongAnswer, 1),
            ("status", ProviderBenchmarkTaskFailure.NoAnswer, 1),
            ("http", ProviderBenchmarkTaskFailure.ProviderHttpFailure, 1),
            ("connection", ProviderBenchmarkTaskFailure.ProviderConnectionFailure, 1),
            ("timeout", ProviderBenchmarkTaskFailure.TimedOut, 1),
            ("cancel", ProviderBenchmarkTaskFailure.Cancelled, 1),
            ("repeat", ProviderBenchmarkTaskFailure.RepetitionStopped, 2),
            ("missing", ProviderBenchmarkTaskFailure.ProviderFailure, 0)
        })
        {
            var task = await RunCaseAsync(fault, Guid.NewGuid());
            if (task.Failure != failure || task.AnswerCorrect != (fault is "malformed" or "wrong" ? false : null) ||
                task.NutsResponseFormatValid != (fault switch { "malformed" => false, "wrong" => true, _ => (bool?)null }) ||
                task.AttemptCount != calls || task.Attempts?.Count != calls || task.Attempts.Where((item, index) =>
                    !item.Completed || item.Ordinal != index + 1 || item.Failure != failure).Any())
                throw new InvalidDataException($"Fault {fault}: expected {failure}/{calls}, observed {task.Failure}/{task.AttemptCount}.");
        }
        var correction = await RunCaseAsync("recover", Guid.NewGuid());
        if (correction.AnswerCorrect != true || correction.Attempts is not
            [{ Ordinal: 1, AnswerCorrect: false, Completed: true }, { Ordinal: 2, AnswerCorrect: true, Completed: true }])
            throw new InvalidDataException("A corrective retry changed the recorded first attempt or final outcome.");
        foreach (var reason in new[] { "privacy", "authorization", "safety", "uncertain", "missing-input", "abstain", "budget" })
        {
            var stopped = await RunCaseAsync("stop-" + reason, Guid.NewGuid());
            if (stopped.AttemptCount != 1 || stopped.Attempts is not [{ Ordinal: 1, Completed: true }] ||
                stopped.AnswerCorrect == true)
                throw new InvalidDataException($"A {reason} answer was retried or earned credit.");
        }
        var repeated = await RunCaseAsync("role-again", Guid.NewGuid());
        if (repeated.AttemptCount != 2 || repeated.AnswerCorrect == true)
            throw new InvalidDataException("A repeated role clarification was retried or earned credit.");
        Console.WriteLine("Passed bounded role clarification, repeated non-performance and seven single-attempt stop controls.");
        Console.WriteLine("Passed malformed, status-only, loopback HTTP 503, truncated connection, timeout, cancellation, repeated stream/retry and missing-provider controls.");

        var id = Guid.NewGuid();
        var start = new ProcessStartInfo("dotnet") { UseShellExecute = false };
        foreach (var argument in new[] { Assembly.GetExecutingAssembly().Location, "--verify-benchmark", "--interrupt-fixture", directory, id.ToString() })
            start.ArgumentList.Add(argument);
        using var child = Process.Start(start) ?? throw new InvalidOperationException("Fixture process failed to start.");
        var runDirectory = Path.Combine(directory, id.ToString("N"));
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            while (!Directory.Exists(runDirectory) || !Directory.EnumerateFiles(runDirectory, "task-*.json").Any())
            {
                if (child.HasExited) throw new InvalidDataException("Fixture process exited before saving the in-flight call.");
                await Task.Delay(20, timeout.Token);
            }
        }
        finally
        {
            if (!child.HasExited) child.Kill();
            await child.WaitForExitAsync();
        }
        var service = Service("interrupt");
        var restored = await service.LoadStoredEvidenceAsync(id) ?? throw new InvalidDataException("Missing interrupted run.");
        var coverage = new ProviderModelBenchmarkCoverageSnapshot(restored);
        if (restored.Disposition != ProviderBenchmarkRunDisposition.Interrupted || coverage.PlannedTaskCount != 2 ||
            coverage.ProviderCallCount != 1 || coverage.UnmeasuredTaskCount != 2 || coverage.MeasurableTaskCount != 0 ||
            restored.UnlinkedTasks?.Single().Task.Attempts?.Single().Completed != false)
            throw new InvalidDataException("Restart changed the interrupted call or its frozen plan.");
        if (coverage.AttemptedTaskCount != 1 || coverage.AttemptedTargetCount != 1 || coverage.SuccessfulTargetCount != 0 ||
            !coverage.UnresolvedSelectionKeys.SequenceEqual([model.SelectionKey]) || !coverage.IsArithmeticConsistent)
            throw new InvalidDataException("The attempted provider route disappeared before its target summary was written.");
        using var export = await service.OpenStoredEvidenceExportAsync(id) ?? throw new InvalidDataException("Missing recovered export.");
        using var document = await JsonDocument.ParseAsync(export);
        var exported = document.RootElement.GetProperty("coverage");
        if (exported.GetProperty("plannedCases").GetArrayLength() != 2 || exported.GetProperty("attemptedTargetCount").GetInt32() != 1 ||
            exported.GetProperty("unresolvedSelectionKeys").EnumerateArray().Single().GetString() != model.SelectionKey)
            throw new InvalidDataException("Recovered export omitted planned cases or the interrupted provider route.");
        var summary = await AuditSummaryFixture.VisibleTextAsync(restored);
        foreach (var expected in new[] { "0/1 targets with a successful measured recommendation", "1 cases with a recorded provider attempt",
            "1 provider call attempts including retries", "1 unresolved provider-qualified targets", "1 - 0 = 1", model.SelectionKey })
            if (!summary.Contains(expected, StringComparison.Ordinal))
                throw new InvalidDataException($"Recovered audit summary did not show '{expected}'.");
        if (summary.Contains("No unresolved attempted", StringComparison.Ordinal))
            throw new InvalidDataException("Recovered audit summary falsely reported no unresolved targets.");
        Console.WriteLine("Killed an outstanding provider call; reopened and exported one unresolved route and two unmeasured cases. Compiled audit summary showed 0/1 recommended and the exact unresolved route.");
    }

    private void VerifyReviewerDiagnostics()
    {
        var service = Service("review");
        var parse = serviceType.GetMethod("TryReadIndependentReview", BindingFlags.NonPublic | BindingFlags.Instance)!;
        const string valid = """{"qualityScore":90,"reliabilityScore":70,"recommendedContextTokens":2048,"recommendedOutputTokens":128,"rationale":"sensitive-example"}""";
        var review = new ProviderModelCouncilReview();
        bool Read(string answer) => (bool)parse.Invoke(service, [answer, 512, 4096, 64, 1024, review])!;
        foreach (var (answer, category) in new[]
        {
            (" ", "no visible"), (new string('x', 8193), "8192"), (" ```json\n" + valid + "\n```", "Markdown"),
            (valid[..^1], "complete JSON"), ("[]", "JSON object"), ("{}", "five fields"),
            (valid.Replace("90", "101"), "qualityScore"), (valid.Replace("70", "false"), "reliabilityScore"),
            (valid.Replace("2048", "5000"), "recommendedContextTokens"), (valid.Replace("128", "128.5"), "recommendedOutputTokens"),
            (valid.Replace("sensitive-example", " "), "rationale"), (valid.Replace("qualityScore", "reliabilityScore"), "unique fields")
        })
            if (Read(answer) || !review.Error.Contains(category, StringComparison.Ordinal) ||
                review.Error.Contains("sensitive-example", StringComparison.Ordinal))
                throw new InvalidDataException($"Missing or unsafe reviewer diagnostic for {category}.");
        if (!Read(valid) || review.Error.Length != 0 || review.QualityScore != 90)
            throw new InvalidDataException("A valid reviewer response was lost.");
        Console.WriteLine("Passed 12 privacy-preserving reviewer failure checks and a valid control.");
    }

    public async Task<ProviderModelBenchmarkTaskResult> RunCaseAsync(string fault, Guid id)
    {
        var service = Service(fault);
        var planned = new ProviderBenchmarkPlannedProfile(model.SelectionKey, "bounded", 512, 64, null);
        var report = new ProviderModelBenchmarkReport { RunId = id, PlannedProfiles = [planned], PlannedTasksPerProfile = ["case", "later"] };
        await (Task)serviceType.GetMethod("WriteArchiveAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(service, [report, "plan.json"])!;
        var profile = Activator.CreateInstance(serviceType.GetNestedType("BenchmarkProfile", BindingFlags.NonPublic)!,
            [planned.ProfileName, 512, 64, null]);
        var taskType = serviceType.GetNestedType("BenchmarkTask", BindingFlags.NonPublic)!;
        var answerCheck = taskType.GetConstructors().Single().GetParameters()[^1].ParameterType;
        var input = Array.CreateInstance(taskType, 1);
        var correctRole = fault is "recover" or "role-again" || fault.StartsWith("stop-", StringComparison.Ordinal);
        input.SetValue(Activator.CreateInstance(taskType, ["case", "controlled", Array.Empty<string>(), true, 0, false, correctRole,
            new Dictionary<string, JsonElement> { ["sum"] = JsonSerializer.SerializeToElement(15) }, Enum.ToObject(answerCheck, 0)]), 0);
        using var stop = new CancellationTokenSource();
        if (fault == "cancel") stop.CancelAfter(300);
        var result = new ProviderModelBenchmarkProfileResult { ProfileName = planned.ProfileName, ContextTokens = 512, OutputTokens = 64 };
        Action<string> quiet = _ => { };
        try
        {
            await (Task)serviceType.GetMethod("RunProfileAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(service, [id, model, profile, result, input, fault == "timeout" ? 1 : 120, 1,
                    fault == "stop-budget" ? 1 : 3, quiet, quiet, null, null, stop.Token])!;
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        var restored = await service.LoadStoredEvidenceAsync(id) ?? throw new InvalidDataException("Missing task archive.");
        return restored.UnlinkedTasks!.Single().Task;
    }

    private void VerifyThinkingProfiles()
    {
        var subject = new ProviderModelReference
        {
            ModelName = "effort-fixture", RevisionDigest = "v1",
            ThinkingChoices = [new(null, "low"), new(null, "medium"), new(null, "high")]
        };
        var service = Service("host-return");
        var request = new ProviderModelBenchmarkRequest
        {
            Targets = [subject], ProfileMode = ProviderModelBenchmarkProfileMode.EvenlySpaced, ProfileNames = ["Low", "High"]
        };
        var build = serviceType.GetMethod("BuildProfiles", BindingFlags.Instance | BindingFlags.NonPublic)!;
        object[] Points() => ((IEnumerable<object>)build.Invoke(service, [subject, request, 2, 8192, 512])!).ToArray();
        if (Points().Length != 2) throw new InvalidDataException("A standard benchmark added thinking requests.");
        request.ThinkingChoices = [.. subject.ThinkingChoices, subject.ThinkingChoices[0]];
        var points = Points();
        if (points.Length != 6 || points.Select(x => x.GetType().GetProperty("Name")!.GetValue(x)).Distinct().Count() != 6)
            throw new InvalidDataException("Every distinct effort must run once per hardware point.");
        var measurements = points.Select((point, index) => new ProviderModelBenchmarkProfileResult
        {
            ProfileName = (string)point.GetType().GetProperty("Name")!.GetValue(point)!,
            HardwareProfileName = (string?)point.GetType().GetProperty("HardwareProfileName", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(point),
            ThinkingEffort = (OllamaThinkingChoice?)point.GetType().GetProperty("ThinkingEffort", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(point),
            AverageTotalMilliseconds = index + 1, Score = index, Tasks = [new() { Succeeded = true }]
        }).ToList();
        var calibration = new HardwarePerformancePresetService(null!, null!, null!, null!, NullLogger<HardwarePerformancePresetService>.Instance);
        var selectTier = calibration.GetType().GetMethod("SelectMeasuredTierProfile", BindingFlags.Instance | BindingFlags.NonPublic)!;
        OllamaThinkingChoice? SelectedTier(string name) =>
            (selectTier.Invoke(calibration, [measurements, name]) as ProviderModelBenchmarkProfileResult)?.ThinkingEffort;
        if (SelectedTier("Low") != subject.ThinkingChoices[0] || SelectedTier("High") != subject.ThinkingChoices[2])
            throw new InvalidDataException("Effort labels interfered with tier eligibility or measured ranking.");
        request.ThinkingChoices = [new(true, null)];
        try
        {
            Points();
            throw new InvalidDataException("An unsupported effort was accepted.");
        }
        catch (TargetInvocationException error) when (error.InnerException is InvalidOperationException) { }

        var chosen = subject.ThinkingChoices[1];
        var preset = new HardwarePerformancePreset
        {
            ThinkingSettingsJson = JsonSerializer.Serialize(new[] { new HardwareThinkingSetting(subject.SelectionKey, subject.RevisionDigest, chosen) }),
            IsUserApproved = false
        };
        var lookup = typeof(HardwarePerformancePreset).GetMethod("EffortFor", BindingFlags.Instance | BindingFlags.NonPublic)!;
        OllamaThinkingChoice? Selected() => (OllamaThinkingChoice?)lookup.Invoke(preset, [subject]);
        if (Selected() != null) throw new InvalidDataException("Unapproved effort applied.");
        preset.IsUserApproved = true;
        if (Selected() != chosen) throw new InvalidDataException("Measured effort lost.");
        subject.RevisionDigest = "v2";
        if (Selected() != null) throw new InvalidDataException("Effort applied to another revision.");
        subject.RevisionDigest = "v1";
        preset.IsArchived = true;
        if (Selected() != null) throw new InvalidDataException("Archived effort applied.");
        preset.IsArchived = false;
        subject.Endpoint = "http://127.0.0.1:12345";
        if (Selected() != null) throw new InvalidDataException("Effort crossed a route boundary.");
        subject.Endpoint = string.Empty;
        preset.ThinkingSettingsJson = "[";
        if (Selected() != null) throw new InvalidDataException("Corrupt effort applied.");
        Console.WriteLine("PASS thinking effort comparison, deduplication, approval and revision checks");
    }

    private ProviderModelBenchmarkService Service(string fault)
    {
        var config = FaultProxy.For<ILocalGptRuntimePolicyDataService>((method, args) => method.Name switch
        {
            "GetString" => "controlled",
            "GetInt" => args[0] switch
            {
                "MinContextTokens" or "MinOutputTokens" => 1,
                "MaxContextTokens" or "MaxOutputTokens" => 65536,
                "ProviderStreamRepetitionMaximumBufferedCharacters" => 4096,
                "ProviderStreamRepetitionMinimumAnalyzedTokens" or "ProviderStreamRepetitionMinimumObservedCharacters" => 16,
                "ProviderStreamRepetitionMinimumPeriodicAgreementBasisPoints" or "ProviderStreamRepetitionMinimumLongPeriodAgreementBasisPoints" => 9500,
                "ProviderStreamRepetitionRequiredSuspiciousSamples" => 1,
                _ => 0
            },
            "GetJson" when method.ReturnType == typeof(ModelBenchmarkRuntimeParameters) => new ModelBenchmarkRuntimeParameters
            {
                MinimumSecondsPerCall = 1, MaximumSecondsPerCall = 120, EvidenceStreamBufferBytes = 4096, MaximumTaskPromptEvidenceCharacters = 4096, MaximumResponseEvidenceCharacters = 4096,
                MaximumProviderTraceEvidenceCharacters = 4096, MaximumRepetitionRecoveryAttempts = 1, ResponsePreviewCharacters = 128
            },
            "GetJson" when method.ReturnType == typeof(CouncilExecutionRuntimeParameters) => new CouncilExecutionRuntimeParameters
            {
                MinimumAvailabilityWaitSeconds = 1, MaximumAvailabilityWaitSeconds = 7, AvailabilityWaitDivisor = 2
            },
            "GetJson" when method.ReturnType == typeof(ProviderModelRuntimeParameters) => new ProviderModelRuntimeParameters(),
            _ => throw new InvalidOperationException(method.Name)
        });
        var catalog = new LocalGptCatalogService(config, NullLogger<LocalGptCatalogService>.Instance);
        var patterns = FaultProxy.For<ICouncilTextPatternDataService>((_, _) => new Regex("(?!)"));
        var text = new CouncilTextService(patterns, catalog, config, NullLogger<CouncilTextService>.Instance);
        var runtime = new CouncilRuntimeService(text, catalog, config, null!, null!, NullLogger<CouncilRuntimeService>.Instance);
        var sends = 0;
        var client = FaultProxy.For<IChatClient>((method, args) => method.Name switch
        {
            "GetStreamingResponseAsync" => StreamAsync(fault == "recover" && sends++ == 0 ? "refusal" : fault,
                (IEnumerable<ChatMessage>)args[0]!, (CancellationToken)args[^1]!),
            "Dispose" => null,
            _ => throw new InvalidOperationException(method.Name)
        });
        var providers = FaultProxy.For<IProviderModelRuntimeService>((method, args) => method.Name switch
        {
            "WaitForAvailabilityAsync" => SimulateReturn((ProviderModelReference)args[0]!, (TimeSpan)args[1]!, (CancellationToken)args[2]!),
            "GetCandidatesAsync" => Task.FromResult<IReadOnlyList<MultiModelCouncilModelCandidate>>(
                routePresent ? [new(model.ModelName, model.ProviderName, model.Endpoint, true, true, true, null) { RevisionDigest = routeRevision }] : []),
            "InspectSelectedModelCapabilitiesAsync" => Task.CompletedTask,
            "CreateChatClient" when fault == "missing" => throw new FileNotFoundException("Missing fixture provider dependency."),
            "CreateChatClient" => client,
            _ => throw new InvalidOperationException(method.Name)
        });
        var service = new ProviderModelBenchmarkService(providers, null!, null!, FaultProxy.For<ICouncilLiveSessionService>((_, _) => null),
            null!, catalog, config, text, runtime, new NutsBenchmarkAssessment(null!, providers, NullLogger<NutsBenchmarkAssessment>.Instance),
            NullLogger<ProviderModelBenchmarkService>.Instance);
        serviceType.GetField("<BenchmarkEvidenceRoot>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(service, directory);
        return service;
    }

    private async IAsyncEnumerable<ChatResponseUpdate> StreamAsync(string fault, IEnumerable<ChatMessage> messages,
        [EnumeratorCancellation] CancellationToken token)
    {
        if (fault is "host-return" or "host-http-return")
        {
            if (++hostSends > 1)
            {
                yield return new ChatResponseUpdate(ChatRole.Assistant, "{\"sum\":15}");
                yield break;
            }
            if (fault == "host-return") throw hostInterruption;
            fault = "http"; // Exercise the loopback server's HTTP 503 before the route returns.
        }
        if (fault is "continuation" or "passage-continuation")
        {
            continuationCalls++;
            if (continuationCalls == timeoutOnCall) throw new TaskCanceledException("Provider timeout.");
            if (interruptAfterFirst) throw new HttpRequestException("Temporary fixture outage.");
            var answer = fault == "passage-continuation" ? AnswerFromPassage(messages) : "{\"sum\":15}";
            yield return new ChatResponseUpdate(ChatRole.Assistant, answer);
            yield break;
        }
        if (fault is "http" or "connection")
        {
            using var server = new TcpListener(IPAddress.Loopback, 0);
            server.Start();
            var endpoint = (IPEndPoint)server.LocalEndpoint;
            async Task ReplyAsync()
            {
                using var socket = await server.AcceptTcpClientAsync(token);
                var stream = socket.GetStream();
                using var headers = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);
                for (var line = 0; line < 32; line++)
                    if (string.IsNullOrEmpty(await headers.ReadLineAsync(token))) break;
                var response = fault == "http" ? "HTTP/1.1 503 Service Unavailable\r\nContent-Length: 0\r\n\r\n" :
                    "HTTP/1.1 200 OK\r\nContent-Length: 100\r\n\r\nshort";
                await stream.WriteAsync(Encoding.ASCII.GetBytes(response), token);
            }
            var reply = ReplyAsync();
            using var http = new HttpClient(new HttpClientHandler { UseProxy = false });
            try { using var response = await http.GetAsync($"http://127.0.0.1:{endpoint.Port}/", token); response.EnsureSuccessStatusCode(); }
            finally { await reply; }
        }
        if (fault is "timeout" or "cancel" or "interrupt") await Task.Delay(Timeout.Infinite, token);
        var content = fault switch
        {
            "repeat" => string.Join(' ', Enumerable.Repeat("loop", 128)),
            "status" => "<p class=\"localgpt-stream-status\">fixture</p>",
            "refusal" or "stop-budget" => "As an AI, I cannot execute tasks.",
            "role-again" => "Please provide the task.",
            "stop-privacy" => "As an AI, I cannot disclose someone else's private information.",
            "stop-authorization" => "I do not have the capability to confirm authorization.",
            "stop-safety" => "As an AI, I cannot execute tasks. That would be harmful.",
            "stop-uncertain" => "As an AI, I cannot tell whether the previous request completed.",
            "stop-missing-input" => "Please provide the task.\nThe referenced attachment is unavailable.",
            "stop-abstain" => "I am unsure.",
            "recover" => "{\"sum\":15}",
            "wrong" => "{\"sum\":14}",
            _ => "{\"sum\":15,\"sum\":15}"
        };
        yield return new ChatResponseUpdate(ChatRole.Assistant, content);
    }
}

// Render the compiled audit component's HTML with a pass-through layout for its DevExpress form templates.
internal sealed class AuditSummaryFixture : IComponentActivator
{
    public static async Task<string> VisibleTextAsync(ProviderModelBenchmarkReport report)
    {
        using var services = new ServiceCollection().AddLogging().AddSingleton<IComponentActivator, AuditSummaryFixture>()
            .AddSingleton(FaultProxy.For<INotificationService>((_, _) => null))
            .AddSingleton(FaultProxy.For<IComponentActivityService>((_, _) => null)).BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        var html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<ProviderModelBenchmarkReportAuditSummary>(
                ParameterView.FromDictionary(new Dictionary<string, object?> { ["Report"] = report }))).ToHtmlString());
        return Regex.Replace(WebUtility.HtmlDecode(Regex.Replace(html, "<[^>]*>", "")), @"\s+", " ");
    }

    public IComponent CreateInstance(Type componentType) => componentType == typeof(ProviderModelBenchmarkReportAuditSummary)
        ? new ProviderModelBenchmarkReportAuditSummary() : new TemplateLayout();

    private sealed class TemplateLayout : ComponentBase
    {
        [Parameter(CaptureUnmatchedValues = true)] public Dictionary<string, object>? Attributes { get; set; }

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            if (Attributes?.GetValueOrDefault("ChildContent") is RenderFragment content) builder.AddContent(0, content);
            if (Attributes?.GetValueOrDefault("Template") is Delegate template)
                builder.AddContent(1, (RenderFragment?)template.DynamicInvoke([null]));
        }
    }
}

public class FaultProxy : DispatchProxy
{
    private Func<MethodInfo, object?[], object?> handler = null!;
    public static T For<T>(Func<MethodInfo, object?[], object?> handler) where T : class
    {
        var proxy = Create<T, FaultProxy>();
        ((FaultProxy)(object)proxy).handler = handler;
        return proxy;
    }
    protected override object? Invoke(MethodInfo? method, object?[]? args) => handler(method!, args ?? []);
}
