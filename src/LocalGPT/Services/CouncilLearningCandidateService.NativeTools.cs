using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using Microsoft.EntityFrameworkCore;

namespace LocalGPT.Services;

public sealed partial class CouncilLearningCandidateService
{
    /// <summary>Stages a native parameter-schema observation in the same commit as the trusted registry audit.</summary>
    internal async Task<bool> StageNativeOperationAsync(LocalGptMemoryDbContext db, DxAiFunctionInvocationAuditEntry audit,
        CouncilNativeToolParticipant participant, CancellationToken token)
    {
        try
        {
            if (!Enabled || audit.CouncilRunId is not Guid run || run == Guid.Empty || participant.RunId != run ||
                audit.OperationId == Guid.Empty ||
                audit.DescriptorReadOnly != true || audit.CouncilRound is not int round || string.IsNullOrWhiteSpace(audit.Phase) ||
                string.IsNullOrWhiteSpace(participant.Role) || string.IsNullOrWhiteSpace(participant.RouteKey) ||
                string.IsNullOrWhiteSpace(audit.FunctionName) || audit.SchemaHash is not { Length: 64 } || !audit.SchemaHash.All(Uri.IsHexDigit))
                return false;

            // A corrected read can succeed while the original model input failed the registered schema.
            // Never infer input quality from a policy, provider, approval or handler failure alone.
            var corrected = audit.InputFeedback.Any(code => code is "QuotedInteger" or "QuotedBoolean");
            var accepted = !corrected && audit.Succeeded && audit.HandlerDispatched == true;
            if (!corrected && !accepted && (audit.Succeeded || audit.HandlerDispatched != false || audit.Status != "InvalidParameters")) return false;
            var anchor = await db.CouncilLearningEvidence.FindAsync([Hash($"CouncilLearningRun/1/{run:D}")], token).ConfigureAwait(false);
            if (anchor?.EvidenceKind != "RunConsent" || (anchor.ChatRunId ?? run) != audit.ChatRunId ||
                anchor.ProjectId != audit.ProjectId || anchor.ProjectRevisionId != audit.ProjectRevisionId) return false;

            var id = Hash($"CouncilNativeParameters/1/{run:D}/{audit.OperationId:D}");
            if (await db.CouncilLearningEvidence.AnyAsync(item => item.Id == id, token).ConfigureAwait(false)) return false;
            var evaluator = "dx.native.parameters/" + audit.FunctionName;
            db.CouncilLearningEvidence.Add(new CouncilLearningEvidence
            {
                Id = id, CandidateId = Hash(JsonSerializer.Serialize(new { anchor.ProjectId, anchor.ProjectRevisionId,
                    anchor.TeamKey, participant.Role, participant.RouteKey, participant.ModelRevision, evaluator, audit.SchemaHash })),
                RunId = run, ChatRunId = anchor.ChatRunId, ProjectId = anchor.ProjectId, ProjectRevisionId = anchor.ProjectRevisionId,
                TeamKey = anchor.TeamKey, Role = participant.Role, RouteKey = participant.RouteKey, ModelRevision = participant.ModelRevision,
                Round = round, Phase = audit.Phase, EvidenceKind = "NativeParameterValidation", Evaluator = evaluator, EvaluatorRevision = "1",
                SourceSha256 = Hash(audit.OperationId.ToString("D")), RelatedSourceSha256 = audit.SchemaHash,
                PromptSha256 = anchor.PromptSha256, ObservedUtc = audit.CreatedAtUtc, Passed = accepted
            });
            return true;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("CouncilLearningCandidateService.StageNativeOperationAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
