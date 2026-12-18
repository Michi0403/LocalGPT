using LocalGPT.Services.Benchmarking;
namespace LocalGPT.Validation;

using System.Text.Json;
using LocalGPT.BusinessObjects;

internal sealed class BenchmarkChecks
{
    internal async Task RunAsync(string[] args)
    {
        if (args is ["--transfer", .. var transferOptions])
        {
            new Transfer.TransferChecks().Run(transferOptions);
            return;
        }
        if (args is ["--workspace", .. var workspaceOptions])
        {
            await new Workspace.WorkspaceChecks().RunAsync(workspaceOptions);
            return;
        }
        if (args is ["--verify-import", var database, var selection, var document, var count, var tag] &&
            int.TryParse(count, out var passageCount) && passageCount > 0)
        {
            await new SchedulerChecks().VerifyImportAsync(database, selection, document, passageCount, tag);
            return;
        }
        if (args is ["--conversation-practice"])
        {
            new ConversationPracticeChecks().Run();
            return;
        }
        if (args is ["--scheduler"])
        {
            await new SchedulerChecks().RunAsync();
            return;
        }
        if (args is ["--neural", .. var options])
        {
            await new Neural.NeuralChecks().RunAsync(options);
            return;
        }

        if (args is ["--prepare-stock-families", ..])
        {
            if (args is [_, var privateFile, "--sha256", var expectedHash, "--output", var newFile])
            {
                Environment.ExitCode = StockPreparationFixture.Run(privateFile, expectedHash, newFile);
                return;
            }
            Console.Error.WriteLine("Supply --prepare-stock-families PRIVATE_FILE --sha256 DIGEST --output NEW_FILE from the repository root.");
            Environment.ExitCode = 2;
            return;
        }

        if (args is ["--public-council-results", var evidenceRoot, var outputFile])
        {
            new PublicCouncilResults().Export(evidenceRoot, outputFile);
            return;
        }

        if (args is ["--preview-difficulty", var snapshot, var definition, "--plan-sha256", var planDigest])
        {
            new DirectEvidenceReplay(Console.Out).Verify(Path.GetFullPath(snapshot), Path.GetFullPath(definition), planDigest,
                preview: new DirectDifficultyPreview(Path.GetFullPath(snapshot)));
            return;
        }

        if (args is ["--snapshot-direct" or "--check-direct-snapshot", var sourceDirectory, var scenario, "--plan-sha256", var pin, var file])
        {
            new DirectEvidenceReplay(Console.Out).Verify(Path.GetFullPath(sourceDirectory), Path.GetFullPath(scenario), pin,
                continuation: index => index.SaveOrCheck(sourceDirectory, file, args[0] == "--check-direct-snapshot"));
            return;
        }

        if (args is ["--exchange-fixture-reader", var readerProfile, var readerId])
        {
            await new LearningExchangeQualification().HoldFixtureAsync(readerProfile, readerId);
            return;
        }

        if (args is ["--learning-exchange", var exchangeFixture])
        {
            await new LearningExchangeQualification().RunAsync(Path.GetFullPath(exchangeFixture));
            return;
        }

        if (args is ["--check-stock-revision", ..])
        {
            if (args.Length != 4)
            {
                Console.Error.WriteLine("Supply --check-stock-revision ORIGINAL_SCENARIO REVISED_SCENARIO LEDGER_FILE.");
                Environment.ExitCode = 2;
                return;
            }
            new DirectEvidenceReplay(Console.Out).CheckStockRevision(args[1], args[2], args[3]);
            return;
        }

        if (args is ["--check-stock-balances", var runFolder, var scenarioPath, "--plan-sha256", var planPin,
            "--stock-ledger", var movementsPath, "--ledger-sha256", var ledgerPin])
        {
            try
            {
                new DirectEvidenceReplay(Console.Out).Verify(Path.GetFullPath(runFolder), Path.GetFullPath(scenarioPath),
                    planPin, Path.GetFullPath(movementsPath), balanceLedgerSha256: ledgerPin);
            }
            catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or JsonException)
            {
                Console.Error.WriteLine(ex is InvalidDataException ? ex.Message : "Could not read the pinned calibration evidence.");
                Environment.ExitCode = 2;
            }
            return;
        }
        if (args is ["--check-stock-balances", ..])
        {
            Console.Error.WriteLine("Supply --check-stock-balances RUN_DIRECTORY SCENARIO_FILE --plan-sha256 DIGEST --stock-ledger LEDGER_FILE --ledger-sha256 DIGEST.");
            Environment.ExitCode = 2;
            return;
        }

        if (args is ["--replay-direct", ..])
        {
            if (args.Length != 3 && args is not [_, _, _, "--plan-sha256", _] and not [_, _, _, "--plan-sha256", _, "--stock-ledger", _])
            {
                Console.Error.WriteLine("Supply --replay-direct RUN_DIRECTORY SCENARIO_FILE [--plan-sha256 DIGEST [--stock-ledger LEDGER_FILE]].");
                Environment.ExitCode = 2;
                return;
            }
            new DirectEvidenceReplay(Console.Out).Verify(Path.GetFullPath(args[1]), Path.GetFullPath(args[2]),
                args.Length >= 5 ? args[4] : null, args.Length == 7 ? Path.GetFullPath(args[6]) : null);
            return;
        }

        if (args is [var trainingControl, var packagedRoot, var managedPython, var checkpoint, var fixtureParent] &&
            trainingControl is "--training-lifecycle" or "--training-queue-interruption")
        {
            await new TrainingQualification().RunAsync(Path.GetFullPath(packagedRoot), Path.GetFullPath(managedPython),
                Path.GetFullPath(checkpoint), Path.GetFullPath(fixtureParent), trainingControl == "--training-queue-interruption");
            return;
        }

        if (args is ["--reopen-limit-fixture", var budgetRoot, var budgetRun])
        {
            await new BenchmarkFaultQualification(budgetRoot).VerifyContinuationAsync(Guid.Parse(budgetRun));
            return;
        }

        if (args is ["--interrupt-fixture", var root, var run])
        {
            await new BenchmarkFaultQualification(root).RunCaseAsync("interrupt", Guid.Parse(run));
            return;
        }

        // Only these guest checks share the default accounting controls. A typo must never look like a passing suite.
        if (args is not [] and not ["--guest-fixtures" or "--guest-outcomes" or "--guest-repair", _])
        {
            Console.Error.WriteLine("Unknown or incomplete benchmark check. See docs/engineering/build-validation.md.");
            Environment.ExitCode = 2;
            return;
        }

        var model = new ProviderModelReference { ModelName = "case-fixture" };
        var small = new ProviderBenchmarkPlannedProfile(model.SelectionKey, "same name", 512, 64, null);
        var large = small with { ContextTokens = 1024 };
        var report = new ProviderModelBenchmarkReport
        {
            RequestedTargets = [model.SelectionKey, "unavailable"],
            EffectiveTargets = [model.SelectionKey],
            BlockedTargets = ["unavailable"],
            PlannedTasksPerProfile = ["retry", "wrong", "text", "offline"],
            PlannedProfiles = [small, large],
            Targets = [new()
            {
                Model = model, Profiles = [new()
                {
                    ProfileName = small.ProfileName, ContextTokens = small.ContextTokens, OutputTokens = small.OutputTokens,
                    Tasks = [
                        new() { TaskName = "retry", AttemptCount = 2, ResponseCompleted = true, AnswerCorrect = true, Succeeded = true,
                            Attempts = [new(1, DateTimeOffset.UnixEpoch, 1, ProviderBenchmarkTaskFailure.WrongAnswer, false),
                                new(2, DateTimeOffset.UnixEpoch, 1, null, true)] },
                        new() { TaskName = "wrong", AttemptCount = 1, AnswerCorrect = false },
                        new() { TaskName = "text", AttemptCount = 1, Succeeded = true, ResponseCompleted = true },
                        new() { TaskName = "offline", AttemptCount = 1, Failure = ProviderBenchmarkTaskFailure.ProviderConnectionFailure }
                    ]
                }]
            }],
            UnlinkedTasks = [
                new(model.SelectionKey, large.ProfileName, 1, new() { TaskName = "retry", PlannedProfile = large, AttemptCount = 1, Failure = ProviderBenchmarkTaskFailure.Cancelled }),
                new(model.SelectionKey, small.ProfileName, 1, new() { TaskName = "retry", PlannedProfile = small, AttemptCount = 2, AnswerCorrect = true }),
                new(model.SelectionKey, large.ProfileName, 2, new() { TaskName = "wrong", AttemptCount = 1, AnswerCorrect = true }),
                new("foreign-route", large.ProfileName, 2, new() { TaskName = "wrong", PlannedProfile = large, AttemptCount = 1, AnswerCorrect = true })
            ]
        };
        var recovered = JsonSerializer.Deserialize<ProviderModelBenchmarkReport>(JsonSerializer.Serialize(report))!;
        var coverage = new ProviderModelBenchmarkCoverageSnapshot(recovered);
        Require(coverage.RequestedTargetCount == 2 && coverage.EligibleTargetCount == 1 && coverage.BlockedTargetCount == 1, "Route denominators");
        Require(coverage.AttemptedSelectionKeys.SequenceEqual([model.SelectionKey]) && coverage.IsArithmeticConsistent,
            "Deduplicate the same target across aggregate, pending and foreign records");
        Require(coverage.PlannedTaskCount == 8 && coverage.AttemptedTaskCount == 5 && coverage.ProviderCallCount == 6, "Case and call denominators");
        Require(coverage.FirstAttemptPassedCount == 0 && coverage.FirstAttemptAssessedCount == 1, "First-attempt verdict");
        Require(coverage.CorrectTaskCount == 1 && coverage.IncorrectTaskCount == 1 && coverage.MeasurableTaskCount == 2, "Final answer verdicts");
        Require(coverage.OperationalOnlyTaskCount == 1 && coverage.OperationallyBlockedTaskCount == 1 && coverage.CancelledTaskCount == 1, "Non-answer dispositions");
        Require(coverage.UnmatchedTaskReceiptCount == 3 && coverage.UnmeasuredTaskCount == 3, "Duplicate, ambiguous and foreign receipts");
        Require(coverage.RetryEvidence is null, "A disputed task cannot establish a retry benefit");
        Require(coverage.PlannedCases!.Select(row => row.Disposition).SequenceEqual([
            ProviderBenchmarkCaseDisposition.Passed, ProviderBenchmarkCaseDisposition.Failed, ProviderBenchmarkCaseDisposition.Operational,
            ProviderBenchmarkCaseDisposition.Blocked, ProviderBenchmarkCaseDisposition.Cancelled, ProviderBenchmarkCaseDisposition.Unmeasured,
            ProviderBenchmarkCaseDisposition.Unmeasured, ProviderBenchmarkCaseDisposition.Unmeasured]), "One disposition in plan order");
        Require(new ProviderModelBenchmarkCoverageSnapshot(new()).PlannedCases is null, "Unknown historical plan");
        Console.WriteLine("Passed 8 planned cases, 6 calls, 3 rejected receipts and legacy unknown-plan controls.");

        await RetryQualification.VerifyAsync(model, small);
        DirectReplayQualification.Verify();

        var faultCases = new[]
        {
            ProviderBenchmarkTaskFailure.TimedOut, ProviderBenchmarkTaskFailure.RepetitionStopped,
            ProviderBenchmarkTaskFailure.ProviderHttpFailure, ProviderBenchmarkTaskFailure.ProviderConnectionFailure,
            ProviderBenchmarkTaskFailure.NoAnswer, ProviderBenchmarkTaskFailure.ProviderFailure
        };
        var faultReport = new ProviderModelBenchmarkReport
        {
            PlannedTasksPerProfile = [.. faultCases.Select(fault => fault.ToString()), "interrupted"], PlannedProfiles = [small],
            UnlinkedTasks = faultCases.Select((fault, index) => new ProviderBenchmarkUnlinkedTask(model.SelectionKey, small.ProfileName,
                index + 1, new() { TaskName = fault.ToString(), PlannedProfile = small, Failure = fault,
                    AttemptCount = fault == ProviderBenchmarkTaskFailure.ProviderFailure ? 0 : 1 })).ToList()
        };
        faultReport.UnlinkedTasks.Add(new(model.SelectionKey, small.ProfileName, faultCases.Length + 1,
            new() { TaskName = "interrupted", PlannedProfile = small, AttemptCount = 1, ResponseCompleted = false,
                Attempts = [new(1, DateTimeOffset.UnixEpoch, 0, null, null, Completed: false)] }));
        var interrupted = JsonSerializer.Deserialize<ProviderModelBenchmarkReport>(JsonSerializer.Serialize(faultReport))!;
        var faults = new ProviderModelBenchmarkCoverageSnapshot(interrupted);
        Require(faults.OperationallyBlockedTaskCount == 6 && faults.UnmeasuredTaskCount == 1 && faults.AttemptedTaskCount == 6 &&
            faults.ProviderCallCount == 6 && faults.FirstAttemptAssessedCount == 0 && faults.MeasurableTaskCount == 0 &&
            interrupted.UnlinkedTasks![^1].Task.Attempts![0].Completed == false, "Retained interrupted call and qualified fault counts");
        Console.WriteLine("Passed 6 typed operational fault projections and an in-flight call recovery control.");

        var unsent = small with { TargetSelectionKey = "no-send" };
        var untouched = small with { TargetSelectionKey = "only-planned" };
        var unrouted = new ProviderModelBenchmarkReport
        {
            PlannedTasksPerProfile = ["case"], PlannedProfiles = [small, unsent, untouched],
            UnlinkedTasks = [
                new(unsent.TargetSelectionKey, unsent.ProfileName, 1, new() { TaskName = "case", PlannedProfile = unsent, AttemptCount = 0 }),
                new(untouched.TargetSelectionKey, small.ProfileName, 1, new() { TaskName = "case", PlannedProfile = small, AttemptCount = 1 })
            ]
        };
        var unsentCoverage = new ProviderModelBenchmarkCoverageSnapshot(unrouted);
        Require(unsentCoverage.AttemptedTargetCount == 0 && unsentCoverage.UnresolvedTargetCount == 0 && unsentCoverage.ProviderCallCount == 0 &&
            unsentCoverage.UnmatchedTaskReceiptCount == 1, "Planned, zero-send and mismatched routes stay unattempted");
        unrouted.PlannedProfiles = null;
        Require(new ProviderModelBenchmarkCoverageSnapshot(unrouted).AttemptedTargetCount == 0,
            "A planless legacy receipt cannot establish a recovered target identity");

        var digest = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData("15"u8));
        var sandbox = new SessionSandboxRunSnapshot
        {
            SessionId = Guid.NewGuid(), RunId = Guid.NewGuid(), ProviderId = "fixture", LanguageKey = "fixture", Runtime = "fixture",
            Status = "Completed", ExitCode = 0, StartedUtc = DateTimeOffset.UnixEpoch, CompletedUtc = DateTimeOffset.UnixEpoch,
            OutputEvaluatorRevision = SessionSandboxRunSnapshot.StdoutEvaluatorRevision, ExpectedOutputSha256 = digest, ObservedOutputSha256 = digest
        };
        Require(sandbox.OutputMatchesExpected == true, "Matching complete stdout");
        Require((sandbox with { ObservedOutputSha256 = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData("10"u8)) }).OutputMatchesExpected == false, "Wrong zero-exit output");
        foreach (var incomplete in new[] { sandbox with { OutputTruncated = true }, sandbox with { ExpectedOutputSha256 = null },
            sandbox with { ObservedOutputSha256 = null }, sandbox with { Status = "Interrupted" }, sandbox with { ExitCode = 1 },
            sandbox with { CompletedUtc = null }, sandbox with { OutputEvaluatorRevision = null } })
            Require(incomplete.OutputMatchesExpected is null, "Incomplete output evidence");
        Console.WriteLine("Passed correct, incorrect and 7 unmeasured stdout receipt controls.");

        if (args is ["--guest-fixtures", var directory])
            await new GuestQualification().RunAsync(Path.GetFullPath(directory));
        else if (args is ["--guest-outcomes", var outcomeDirectory])
            await new GuestOutcomeQualification().RunAsync(Path.GetFullPath(outcomeDirectory));
        else if (args is ["--guest-repair", var repairDirectory])
            await new GuestOutcomeQualification().RunRepairAsync(Path.GetFullPath(repairDirectory));
        else if (args.Length == 0)
        {
            await new TrainingFeedbackQualification().VerifyAsync();
            await new DifficultyQualification().VerifyAsync();
            var faultDirectory = Directory.CreateTempSubdirectory("nuts-stream-faults-");
            try { await new BenchmarkFaultQualification(faultDirectory.FullName).VerifyAsync(); }
            finally { faultDirectory.Delete(recursive: true); }
        }

        void Require(bool condition, string check)
        {
            if (!condition) throw new InvalidOperationException(check);
        }
    }
}
