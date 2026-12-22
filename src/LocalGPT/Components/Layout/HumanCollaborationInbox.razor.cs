using LocalGPT.BusinessObjects;

namespace LocalGPT.Components.Layout;

/// <summary>
/// Renders the human collaboration inbox Razor component and coordinates the component-local state, commands, and presentation behavior used by the surrounding LocalGPT interface.
/// </summary>
public partial class HumanCollaborationInbox
{
    private bool CanSaveDraft(HumanCollaborationRequest request, HumanCollaborationRequestEditor draft)
    {
        try
        {
            return editors.GetValueOrDefault(request.Id) == draft && draft.DecisionVersion == request.DecisionVersion &&
        snapshot.Requests.Any(card => card.Id == request.Id && card.DecisionVersion == draft.DecisionVersion);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("HumanCollaborationInbox.CanSaveDraft failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private void DiscardDraft(Guid requestId, HumanCollaborationRequestEditor draft)
    {
        try
        {
            if (editors.GetValueOrDefault(requestId) == draft)
                editors.Remove(requestId);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("HumanCollaborationInbox.DiscardDraft failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
