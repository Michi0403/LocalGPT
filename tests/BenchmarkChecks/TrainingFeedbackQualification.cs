using LocalGPT.Services.Benchmarking;
namespace LocalGPT.Validation;

using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using LocalGPT.BusinessObjects;
using LocalGPT.Services;
using Microsoft.Extensions.Logging.Abstractions;

internal sealed class TrainingFeedbackQualification
{
    public async Task VerifyAsync()
    {
        var assessment = new NutsBenchmarkAssessment(null!, null!, NullLogger<NutsBenchmarkAssessment>.Instance);
        var record = typeof(NutsBenchmarkAssessment).GetMethod("Record", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var cases = new[] { "kept", "invalid", "content", "second invalid" };
        ProviderModelBenchmarkProfileResult Profile(int context, string verdicts, int? gpu = null) => new()
        {
            ProfileName = $"limit {context}", ContextTokens = context, OutputTokens = 128, OllamaNumGpu = gpu,
            Tasks = verdicts.Select((v, i) => new ProviderModelBenchmarkTaskResult
            {
                TaskName = cases[i], NutsResponseFormatValid = v != 'F', NutsAnswerCorrect = v == 'P',
                AttemptCount = 1, AnswerCorrect = v == 'P', Succeeded = v == 'P',
                // Earlier releases used WrongAnswer for malformed JSON too.
                Failure = v == 'P' ? null : ProviderBenchmarkTaskFailure.WrongAnswer
            }).ToList()
        };
        ProviderModelBenchmarkReport Run(bool heldOut, params ProviderModelBenchmarkProfileResult[] alternatives)
        {
            var scenario = new NutsBenchmarkScenario
            {
                Name = "feedback", HeldOut = heldOut, Cases = cases.Select(name => new NutsBenchmarkCase
                    { Name = name, TeamKey = "team", Role = "author" }).ToList()
            };
            var report = new ProviderModelBenchmarkReport
            {
                PlannedTasksPerProfile = [.. cases],
                NutsCalibrationCases = cases.Select(name => new NutsCalibrationCase("TEAM", "AUTHOR", null, name)).ToList(),
                Targets = [new() { Model = new() { ModelName = "same" }, Profiles = [Profile(2048, "PFWF"), ..alternatives] },
                    new() { Model = new() { ModelName = "other" }, Profiles = [Profile(4096, "PPPP")] }]
            };
            record.Invoke(assessment, [scenario, report]);
            return JsonSerializer.Deserialize<ProviderModelBenchmarkReport>(JsonSerializer.Serialize(report))!;
        }

        var result = Run(false, Profile(17408, "PPWW"), Profile(9728, "PPWW"));
        var enrich = typeof(NutsBenchmarkAssessment).GetMethod("AnnotateRoleEvidence", BindingFlags.NonPublic | BindingFlags.Instance)!;
        result.NutsRoleEvidence[0] = result.NutsRoleEvidence[0] with
            { InvalidFormatCases = null, WrongContentCases = null, FormatRecovery = null };
        enrich.Invoke(assessment, [result, false]);
        var row = result.NutsRoleEvidence.First();
        if (row.InvalidFormatCases is not ["invalid", "second invalid"] || row.WrongContentCases is not ["content"]
            || row.CapabilityGaps.Count != 3 || row.FormatRecovery is not { ContextTokens: 9728, RecoveredCases: 1 }
            || result.NutsRoleRecommendations.Single().ModelSelectionKey != result.Targets.Last().Model.SelectionKey)
            throw new InvalidDataException("Matched format recovery or strict qualification changed.");
        if (Run(false, Profile(4000, "WPPP"), Profile(5000, "PPPP", 2), Profile(6000, "PPP"),
                Profile(7000, "PWPW"), Profile(2048, "PPPP")).NutsRoleEvidence.First().FormatRecovery != null
            || Run(true, Profile(9728, "PPPP")).NutsRoleEvidence.Any(r => r.FormatRecovery != null))
            throw new InvalidDataException("Recovery used a regression, GPU change, incomplete, unpaired or held-out result.");
        void RejectDamagedEvidence(Action<ProviderModelBenchmarkReport> damage)
        {
            var saved = Run(false, Profile(9728, "PPPP"));
            if (saved.NutsRoleEvidence[0].FormatRecovery?.RecoveredCases != 2)
                throw new InvalidDataException("Expected an intact four-case comparison before removing evidence.");
            damage(saved);
            enrich.Invoke(assessment, [saved, false]);
            if (saved.NutsRoleEvidence[0].FormatRecovery is not null)
                throw new InvalidDataException("A saved pass count concealed missing or conflicting role evidence.");
        }
        RejectDamagedEvidence(saved => saved.Targets[0].Profiles[0].Tasks.RemoveAt(0));
        RejectDamagedEvidence(saved => saved.Targets[0].Profiles[1].Tasks.RemoveAt(0));
        RejectDamagedEvidence(saved => saved.Targets[0].Profiles[1].Tasks[0].Failure = ProviderBenchmarkTaskFailure.TimedOut);
        RejectDamagedEvidence(saved => saved.Targets[0].Profiles[1].Tasks[0].NutsAnswerCorrect = false);
        RejectDamagedEvidence(saved => saved.Targets[0].Profiles[0].Tasks[1].ResponseCompleted = false);
        RejectDamagedEvidence(saved => saved.Targets[0].Profiles[1].Tasks.Add(saved.Targets[0].Profiles[1].Tasks[0]));
        RejectDamagedEvidence(saved => saved.NutsCalibrationCases![0] = new("TEAM", "REVIEWER", null, "kept"));
        RejectDamagedEvidence(saved => saved.PlannedTasksPerProfile = null);
        RejectDamagedEvidence(saved => saved.NutsCalibrationCases = null);
        var coverage = new ProviderModelBenchmarkCoverageSnapshot(result);
        var summary = await AuditSummaryFixture.VisibleTextAsync(result);
        if (coverage.IncorrectTaskCount != 7 || coverage.InvalidFormatTaskCount != 2 ||
            !summary.Contains("2 lacked a valid JSON object", StringComparison.Ordinal))
            throw new InvalidDataException("The compiled audit did not preserve the old format flags and failed total.");
        result.Targets[0].Profiles.Add(result.Targets[0].Profiles[0]);
        enrich.Invoke(assessment, [result, false]);
        if (result.NutsRoleEvidence[0] is not { InvalidFormatCases: null, WrongContentCases: null, FormatRecovery: null })
            throw new InvalidDataException("An ambiguous legacy receipt supplied a training signal.");
        Console.WriteLine("Passed NUTS paired recovery, regression, held-out, legacy receipt and rendered audit checks.");
        VerifyWhisperMetrics();
        await VerifyChangedReviewerAsync();
    }

    private async Task VerifyChangedReviewerAsync()
    {
        var card = new LocalGPT.Components.Shared.HumanCollaborationRequestCard();
        var type = card.GetType();
        var flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        var reads = 0;
        var service = FaultProxy.For<LocalGPT.Interfaces.IHumanCollaborationService>((method, _) =>
        {
            if (method.Name != "GetProfileAsync")
                throw new InvalidDataException("A stale participant must never reach decision storage.");
            reads++;
            return Task.FromResult(new HumanCouncilParticipantProfile { DisplayName = "Second reviewer" });
        });
        type.GetProperty("Collaboration", flags)!.SetValue(card, service);
        type.GetProperty("ExpectedReviewer", flags)!.SetValue(card, "First reviewer");
        await (Task)type.GetMethod("SubmitAsync", flags)!.Invoke(card, [true])!;
        var message = (string)type.GetField("statusText", flags)!.GetValue(card)!;
        if (reads != 1 || !message.Contains("participant changed", StringComparison.Ordinal))
            throw new InvalidDataException("The changed participant was not surfaced for review.");
        Console.WriteLine("Passed stale reviewer check before any approval or deferred action.");
    }

    private void VerifyWhisperMetrics()
    {
        var type = typeof(ModelTrainingService).Assembly.GetType("LocalGPT.Services.GraftWhisperCheckpointEvidence", true)!;
        var service = Activator.CreateInstance(type, new object?[] { null });
        var compare = type.GetMethod("Compare", BindingFlags.NonPublic | BindingFlags.Instance)!;
        JsonObject Metrics(int errors, double rate, int words = 4) => new()
            { ["examples"] = 1, ["reference_words"] = words, ["word_errors"] = errors, ["word_error_rate"] = rate };
        string Trend(JsonObject adapted)
        {
            var pair = new JsonObject { ["baseline"] = Metrics(2, 0.5), ["adapted"] = adapted };
            var result = compare.Invoke(service, [pair, 1])!;
            return (string)result.GetType().GetProperty("WordErrorTrend")!.GetValue(result)!;
        }
        if (Trend(Metrics(1, 0.25)) != "Improved" || Trend(Metrics(2, 0.5)) != "Unchanged"
            || Trend(Metrics(5, 1.25)) != "Regressed")
            throw new InvalidDataException("Incorrect Whisper improvement direction.");
        foreach (var invalid in new[] { Metrics(1, 0.5), Metrics(1, 0.5, 2), Metrics(-1, -0.25), new JsonObject() })
        {
            try { Trend(invalid); throw new InvalidDataException("Invalid Whisper comparison accepted."); }
            catch (TargetInvocationException error) when (error.InnerException is InvalidOperationException) { }
        }
        Console.WriteLine("Passed Whisper improved, unchanged, regressed, insertion and inconsistent metric checks.");
    }
}
