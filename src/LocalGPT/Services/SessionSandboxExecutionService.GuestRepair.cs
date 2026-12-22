using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LocalGPT.BusinessObjects;

namespace LocalGPT.Services;

// The issuer and the learning journal must agree on the exact frozen contract and attempt.
/// <summary>Checks the protocol used by generated sandbox guests.</summary>
internal sealed class CheckedGuestProtocol(ILogger diagnosticLogger)
{
    internal const string GuestPolicy = "acorn/checked-guest-v1";

    internal AcornDecision DecideGuest(SessionSandboxRunSnapshot original)
    {
        try
        {
            var binding = JsonSerializer.SerializeToUtf8Bytes(new
            {
                original.SessionId, original.ConversationId, original.ProjectId, original.ProviderId,
                original.LanguageKey, original.Runtime, original.SourceSha256, original.ExpectedOutputSha256
            });
            var contract = new AcornDeliveryContract(original.RunId, "session.sandbox.run", original.SessionId.ToString("D"),
                SessionSandboxRunSnapshot.StdoutEvaluatorRevision, Convert.ToHexString(SHA256.HashData(binding)));
            return new(original.RunId, GuestPolicy, "execute", "reviewed-source-repair",
                "Check complete stdout. Allow one separately approved source revision after a measured mismatch.", contract, 2);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("CheckedGuestProtocol.DecideGuest failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal ZergAttempt GuestAttempt(SessionSandboxRunSnapshot run, Guid decisionId)
    {
        try
        {
            return new(run.RunId, decisionId, null, run.OutputMatchesExpected.HasValue ? "stdout" : "execution",
            run.Outcome?.ToString() ?? run.Status, run.StartedUtc, run.CompletedUtc);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("CheckedGuestProtocol.GuestAttempt failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}

public sealed partial class SessionSandboxExecutionService
{
    private readonly CheckedGuestProtocol guestProtocol;

    private Guid RepairId(Guid original)
    {
        try
        {
            return new(SHA256.HashData(Encoding.UTF8.GetBytes($"{CheckedGuestProtocol.GuestPolicy}/repair/{original:D}")).AsSpan(0, 16));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("SessionSandboxExecutionService.RepairId failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private string? GetRepairGuidance(SessionSandboxRunSnapshot original)
    {
        try
        {
            if (original is not
                {
                    ProviderId: "hyperlight-unikraft", Outcome: SessionSandboxOutcomeKind.OutputMismatch,
                    OutcomeEvaluatorRevision: SessionSandboxRunSnapshot.TypedOutcomeEvaluatorRevision,
                    OutputMatchesExpected: false, StandardOutput: not null, SourceSha256.Length: 64, ExpectedOutputSha256.Length: 64,
                    ObservedOutputSha256.Length: 64, RuntimeIdentity: { GuestImageSha256.Length: 64, LauncherSha256.Length: 64 },
                    GuestExecution: { Previous: null, Decision.PolicyRevision: CheckedGuestProtocol.GuestPolicy } execution
                } || execution.Decision != guestProtocol.DecideGuest(original) || execution.Attempt != guestProtocol.GuestAttempt(original, original.RunId) ||
                runs.ContainsKey(RepairId(original.RunId)))
                return null;

            var guidance = original.StandardOutput switch
            {
                "" => "The guest printed nothing. Check whether the result reaches stdout.",
                var text when string.IsNullOrWhiteSpace(text) => "Only whitespace was printed. Check the value sent to stdout.",
                var text when text.EndsWith("\n\n", StringComparison.Ordinal) || text.EndsWith("\r\n\r\n", StringComparison.Ordinal) =>
                    "The output ends in blank lines. Only one final newline is ignored.",
                _ => "Check the calculation, formatting and any extra output."
            };
            return guidance + " Review the revised source in the editor before running it once against the original stdout check.";
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("SessionSandboxExecutionService.GetRepairGuidance failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private CheckedGuestExecution CreateGuestRepair(SessionSandboxRunSnapshot original, SessionSandboxRunSnapshot submitted)
    {
        try
        {
            if (GetRepairGuidance(original) is null || original.ObservedOutputSha256 != OutputDigest(original.StandardOutput))
                throw new InvalidOperationException("Only a verified runtime with an unused, measured stdout mismatch can be repaired.");
            if (original.SessionId != submitted.SessionId || original.ConversationId != submitted.ConversationId ||
                original.ProjectId != submitted.ProjectId || original.ProviderId != submitted.ProviderId ||
                original.Runtime != submitted.Runtime || original.LanguageKey != submitted.LanguageKey)
                throw new InvalidOperationException("The repair must use the original session, conversation, project and language.");
            if (submitted.ExpectedOutputSha256 is not null && submitted.ExpectedOutputSha256 != original.ExpectedOutputSha256)
                throw new InvalidOperationException("A repair cannot change the original expected output.");
            if (submitted.SourceSha256 == original.SourceSha256)
                throw new InvalidOperationException("Revise the source before submitting the repair.");

            var origin = original.GuestExecution!;
            return new(origin.Decision, guestProtocol.GuestAttempt(submitted, origin.Decision.Id),
                new(origin.Attempt, original.SourceSha256, original.ObservedOutputSha256!, original.RuntimeIdentity!));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("SessionSandboxExecutionService.CreateGuestRepair failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private SessionSandboxRunSnapshot PrepareCheckedGuest(SessionSandboxRunSnapshot submitted, Guid? repairOf)
    {
        try
        {
            if (repairOf is not { } originalId)
                return submitted.ExpectedOutputSha256 is null || submitted.ProviderId != "hyperlight-unikraft"
                    ? submitted
                    : submitted with { GuestExecution = new(guestProtocol.DecideGuest(submitted), guestProtocol.GuestAttempt(submitted, submitted.RunId)) };

            if (!runs.TryGetValue(originalId, out var state))
                throw new InvalidOperationException("The original guest run is unavailable. Start a new check.");
            var original = Read(state);
            var repair = submitted with { RunId = RepairId(originalId) };
            return repair with
            {
                GuestExecution = CreateGuestRepair(original, repair),
                OutputEvaluatorRevision = original.OutputEvaluatorRevision,
                ExpectedOutputSha256 = original.ExpectedOutputSha256
            };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("SessionSandboxExecutionService.PrepareCheckedGuest failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private SessionSandboxRunSnapshot UpdateGuestAttempt(SessionSandboxRunSnapshot item)
    {
        try
        {
            return item.GuestExecution is not { } execution ? item : item with
        {
            GuestExecution = execution with { Attempt = guestProtocol.GuestAttempt(item, execution.Decision.Id) }
        };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("SessionSandboxExecutionService.UpdateGuestAttempt failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
