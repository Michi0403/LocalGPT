using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using Microsoft.EntityFrameworkCore;

namespace LocalGPT.Services;

/// <summary>Tracks proposed revisions of sandbox guest code.</summary>
public sealed partial class NutsNeuralPolicyService
{
    internal sealed record GuestProposal(string Scope, Guid TrialId, Guid RunId, Guid OriginalId, Guid AuthorCallId,
        DateTimeOffset StartedUtc, string OriginalReceiptSha256);
    private sealed record GuestProposalEnd(Guid AuthorCallId, DateTimeOffset CompletedUtc, GuestRevisionEvidence? Evidence, bool Cancelled);
    private sealed record GuestRevisionResult(Guid OriginalId, GuestRevisionEvidence Evidence, NutsSandboxObservation Measurement);

    private T? IssuedGuest<T>(LocalGptMemoryDbContext db, string scope, string kind, Guid original) where T : class
    {
        try
        {
            var key = kind + ":" + original;
            var row = db.NutsNeuralRecords.AsNoTracking().SingleOrDefault(x => x.Scope == scope && x.Key == key && x.Kind == kind);
            return row != null && Issued(db, row) ? Read<T>(row) : null;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.IssuedGuest failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    // Only the ordinary, operator-requested preview can reserve the one extra author call.
    // This reservation confers no authority to run the proposed code.
    internal GuestProposal? ReserveStrategyProposal(SessionSandboxRunSnapshot original, Guid authorCallId, string task,
        NutsRouteRevision author)
    {
        try
        {
            if (!learning.Enabled) return null;
            using var db = database.CreateDbContext();
            using var transaction = db.Database.BeginTransaction();
            var row = db.NutsNeuralRecords.AsNoTracking().SingleOrDefault(x => x.Key == "effect:" + original.RunId && x.Kind == "effect");
            if (row == null || !Issued(db, row)) return null;
            var first = Read<NutsSandboxObservation>(row);
            if (VerifiedGrade(first) != false || first.Binding.CouncilRunId != original.SessionId ||
                first.Binding.GuestRunId != original.RunId || first.Binding.SourceSha256 != original.SourceSha256 ||
                first.RuntimeIdentity != original.RuntimeIdentity || first.ObservedOutputSha256 != original.ObservedOutputSha256) return null;
            var scope = row.Scope;
            var decision = Latest(db, scope, "decision");
            if (decision == null || !Issued(db, decision) || Read<NutsPolicyDecision>(decision) is not { Action: "freeze" } active ||
                active.TrialId != first.Binding.ExperimentId) return null;
            var trial = Read<NutsPolicyTrial>(db.NutsNeuralRecords.AsNoTracking().Single(x => x.Scope == scope && x.Key == "trial:" + active.TrialId));
            if (!IsGuestStrategy(trial.Specification.Comparison) || !ApprovedContract(db, scope, active.TrialId, ranker.Hash(trial))) return null;
            var selection = db.NutsNeuralRecords.AsNoTracking().Single(x => x.Scope == scope &&
                x.Key == $"selection:{original.SessionId}:{scope}" && x.Kind == "selection");
            if (!Issued(db, selection)) return null;
            var choice = Read<NutsPolicySelection>(selection);
            if (choice.TrialId != active.TrialId || choice.StrategyArm is not ("Fixed" or "Learned")) return null;
            if (choice.Selected is not [var route] || route != author || !EqualDigest(choice.PromptSha256, learning.ComputePromptSha256(task)))
                throw new InvalidOperationException("For this trial, use the original task and the model revision selected by the Council.");
            var start = DateTimeOffset.UtcNow;
            if (start < first.CompletedUtc || start > choice.StartedUtc.AddMilliseconds(trial.Specification.StrategyMaxMilliseconds!.Value))
                throw new InvalidOperationException("The trial revision window has closed.");
            var key = "guest-proposal:" + original.RunId;
            if (db.NutsNeuralRecords.Any(x => x.Key == key))
                throw new InvalidOperationException("This trial already reserved its one revision proposal.");
            var proposal = new GuestProposal(scope, active.TrialId, choice.RunId, original.RunId, authorCallId, start, ranker.Hash(first));
            Append(db, key, scope, "guest-proposal", proposal);
            db.SaveChanges();
            transaction.Commit();
            return proposal;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.ReserveStrategyProposal failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal void FinishStrategyProposal(GuestProposal proposal, GuestRevisionEvidence? evidence, bool cancelled)
    {
        try
        {
            if (!learning.Enabled) return;
            using var db = database.CreateDbContext();
            using var transaction = db.Database.BeginTransaction();
            var key = "guest-proposal-end:" + proposal.OriginalId;
            if (IssuedGuest<GuestProposal>(db, proposal.Scope, "guest-proposal", proposal.OriginalId) != proposal ||
                db.NutsNeuralRecords.Any(x => x.Key == key)) return;
            Append(db, key, proposal.Scope, "guest-proposal-end",
                new GuestProposalEnd(proposal.AuthorCallId, DateTimeOffset.UtcNow, evidence, cancelled));
            db.SaveChanges();
            transaction.Commit();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.FinishStrategyProposal failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private void ObserveStrategyRevision(SessionSandboxRunSnapshot guest)
    {
        try
        {
            if (guest.GuestExecution is not { Previous: { } previous } execution || guest.ReviewedRevision is not { } review ||
                review.OriginalRunId != previous.Attempt.Id || execution.Decision.Id != review.OriginalRunId ||
                execution.Attempt != guestProtocol.GuestAttempt(guest, review.OriginalRunId) ||
                guest.SourceSha256 != review.RevisedSourceSha256 || guest.RunId == review.OriginalRunId ||
                guest.ProviderId != "hyperlight-unikraft" || guest.OutputEvaluatorRevision != SessionSandboxRunSnapshot.StdoutEvaluatorRevision)
                return;
            using var db = database.CreateDbContext();
            using var transaction = db.Database.BeginTransaction();
            var id = review.OriginalRunId;
            var row = db.NutsNeuralRecords.AsNoTracking().SingleOrDefault(x => x.Key == "effect:" + id && x.Kind == "effect");
            if (row == null || !Issued(db, row)) return;
            var first = Read<NutsSandboxObservation>(row);
            var scope = row.Scope;
            if (first.Binding.Launch is not { } launch || first.Binding.CouncilRunId != guest.SessionId ||
                first.Binding.GuestRunId != id || first.Binding.SourceSha256 != previous.SourceSha256 ||
                first.ObservedOutputSha256 != previous.ObservedOutputSha256 || first.RuntimeIdentity != previous.RuntimeIdentity ||
                first.RuntimeIdentity != guest.RuntimeIdentity || guest.ExpectedOutputSha256 != first.Binding.ExpectedOutputSha256 ||
                launch.ProjectId != guest.ProjectId || launch.Runtime != guest.Runtime || launch.LanguageKey != guest.LanguageKey ||
                launch.CheckedContractSha256 != execution.Decision.Contract.InputSha256 ||
                IssuedGuest<GuestProposalEnd>(db, scope, "guest-proposal-end", id) is not { Cancelled: false } end ||
                end.Evidence != review || end.CompletedUtc > guest.StartedUtc || end.AuthorCallId != review.CouncilRunId ||
                db.NutsNeuralRecords.Any(x => x.Key == "guest-revision:" + id)) return;
            // A separate measurement retains the original contract and names the new source receipt.
            var binding = first.Binding with
            {
                GuestRunId = guest.RunId, SourceReceiptId = review.CouncilRunId.ToString("D"),
                SourceSha256 = guest.SourceSha256, Launch = launch with { StartedUtc = guest.StartedUtc },
                ProvenanceSha256 = ranker.Hash(review)
            };
            var measurement = new NutsSandboxObservation(binding, guest.ObservedOutputSha256, guest.OutputEvaluatorRevision!,
                guest.Status, guest.ExitCode, guest.OutputMatchesExpected)
            {
                RuntimeIdentity = guest.RuntimeIdentity, Outcome = guest.Outcome,
                OutcomeEvaluatorRevision = guest.OutcomeEvaluatorRevision, CompletedUtc = guest.CompletedUtc
            };
            Append(db, "guest-revision:" + id, scope, "guest-revision", new GuestRevisionResult(id, review, measurement));
            db.SaveChanges();
            transaction.Commit();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.ObserveStrategyRevision failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
