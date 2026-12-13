using System.Diagnostics;
using LocalGPT.BusinessObjects;
using Microsoft.EntityFrameworkCore;

// This parent never starts the app. Each child owns its services and EF transactions.
// Reopen each committed snapshot independently, without tracking or write access.
internal static class CouncilReviewRecovery
{
    private sealed record Review(Guid Id, string Hash, Guid? Project, Guid? Revision);
    private sealed record Card(Guid Id, string Fingerprint);
    private sealed record Work(Guid Id, Guid Operation);

    internal static async Task RunAsync(string workspace)
    {
        var parent = Directory.CreateDirectory(Path.GetFullPath(workspace));
        Check(parent.LinkTarget == null, "A private scratch directory is required.");
        foreach (var phase in new[] { "resume", "refuse", "used", "conflict" })
        {
            var profile = parent.CreateSubdirectory("nuts-draft-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                var audit = new Audit();
                var stages = new List<string> { "review", "card", phase };
                if (phase == "resume") stages.AddRange(["abort-action", "abort-feedback", "retry"]);
                foreach (var stage in stages)
                {
                    var path = Path.Combine(profile.FullName, "qa.db");
                    await RunHostAsync(profile.FullName, path, stage);
                    await audit.InspectAsync(path, stage);
                }
                Console.WriteLine($"PASS fresh EF Core readback for {phase} across {stages.Count} cold hosts.");
            }
            finally { profile.Delete(recursive: true); }
        }
    }

    private sealed class Audit
    {
        private Review? original;
        private Card? card;
        private Work? work;

        public async Task InspectAsync(string path, string stage)
        {
            await using var db = QualificationDatabase.OpenReadOnly(path);
            Check(!await db.NutsNeuralRecords.AnyAsync(), "Unexpected learning.");
            var review = await db.CodeGenerationChangeReviews
                .Where(x => x.CouncilRunId == x.Id && x.Status == CodeGenerationReviewStatuses.AwaitingUserDecision && !x.ApprovalConsumed)
                .Select(x => new Review(x.Id, x.ReviewHash, x.ProjectId, x.ProjectRevisionId)).SingleAsync();
            original ??= review;
            Check(original == review && review.Id != Guid.Empty && review.Hash.Length == 64 &&
                review.Project.HasValue && review.Revision.HasValue, "Review identity changed.");

            var requests = db.HumanCollaborationRequests.Where(x => x.OperationKey == "dxai.function.codegen.review.execute");
            var cards = await requests.Where(x => x.CouncilRunId == review.Id)
                .Select(x => new { x.Id, x.ParameterFingerprint, x.Status, x.DecisionVersion, x.ConsumedAtUtc }).ToListAsync();
            var feedback = await db.HumanCollaborationRequests.CountAsync(x => x.OperationKey == "human.decline.feedback");
            var declined = stage is "refuse" or "retry";
            var consumed = stage == "used";
            var resolved = declined || consumed;
            Check(feedback == (resolved ? 1 : 0), "Incorrect decline feedback count.");
            Check(cards.Count == (stage == "review" ? 0 : stage == "conflict" ? 2 : 1), "Unexpected card count.");
            if (stage == "card") card = new(cards.Single().Id, cards.Single().ParameterFingerprint);
            if (card != null)
            {
                var status = consumed ? "Consumed" : declined ? "Declined" : "Pending";
                Check(cards.Any(x => x.Id == card.Id) && cards.All(x => x.ParameterFingerprint == card.Fingerprint &&
                    x.Status == status && x.DecisionVersion == (resolved ? 1 : 0) && x.ConsumedAtUtc.HasValue == consumed),
                    "The original decision or fingerprint changed.");
            }
            if (stage is "review" or "card" or "used" or "conflict")
            {
                Check(!await db.DeferredDxAiInvocations.AnyAsync(), "Unexpected work scheduled.");
                return;
            }

            Check(await requests.CountAsync(x => x.CouncilRunId != review.Id && x.Status == "Pending") == 65,
                "Unrelated cards changed.");
            var action = await db.DeferredDxAiInvocations.SingleAsync();
            work ??= new(action.Id, action.OperationId);
            Check(action.Id == work.Id && action.OperationId == work.Operation && action.OperationId != Guid.Empty &&
                action.ApprovalRequestId == card!.Id && action.FunctionName == "codegen.review.execute" &&
                action.CouncilRunId == review.Id && action.ConversationId == review.Id &&
                action.ConfirmationSummaryHash == review.Hash && action.ProjectId == review.Project &&
                action.ProjectVersionId == review.Revision && action.Status == (declined ? "Declined" : "PendingApproval") &&
                action.CompletedAtUtc.HasValue == declined && action.LastAttemptAtUtc == null && action.AttemptCount == 0,
                "The deferred operation changed or started.");
        }
    }

    private static async Task RunHostAsync(string root, string path, string stage)
    {
        var launch = new ProcessStartInfo(Environment.ProcessPath!)
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true
        };
        if (Path.GetFileNameWithoutExtension(launch.FileName).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            launch.ArgumentList.Add(typeof(CouncilReviewRecovery).Assembly.Location);
        launch.ArgumentList.Add("--handoff-" + stage);
        launch.ArgumentList.Add(root);
        foreach (var key in new[] { "HOME", "CFFIXED_USER_HOME", "USERPROFILE", "APPDATA", "LOCALAPPDATA", "XDG_DATA_HOME" })
            launch.Environment[key] = root;
        launch.Environment["LocalGptDatabase__Path"] = path;
        launch.Environment["DOTNET_USE_POLLING_FILE_WATCHER"] = "1";
        launch.Environment["DOTNET_HOSTBUILDER__RELOADCONFIGONCHANGE"] = "false";
        using var child = Process.Start(launch) ?? throw new InvalidOperationException("The private test host did not start.");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        try
        {
            await Task.WhenAll(child.StandardOutput.BaseStream.CopyToAsync(Stream.Null, timeout.Token),
                child.StandardError.BaseStream.CopyToAsync(Stream.Null, timeout.Token), child.WaitForExitAsync(timeout.Token));
        }
        finally
        {
            if (!child.HasExited)
            {
                child.Kill();
                await child.WaitForExitAsync();
            }
        }
        Check(child.ExitCode == 0, $"The {stage} test host exited with {child.ExitCode}.");
    }

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidDataException(message);
    }
}
