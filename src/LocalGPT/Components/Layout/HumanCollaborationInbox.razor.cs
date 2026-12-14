using LocalGPT.BusinessObjects;

namespace LocalGPT.Components.Layout;

/// <summary>
/// Renders the human collaboration inbox Razor component and coordinates the component-local state, commands, and presentation behavior used by the surrounding LocalGPT interface.
/// </summary>
public partial class HumanCollaborationInbox
{
    private bool CanSaveDraft(HumanCollaborationRequest request, HumanCollaborationRequestEditor draft) =>
        editors.GetValueOrDefault(request.Id) == draft && draft.DecisionVersion == request.DecisionVersion &&
        snapshot.Requests.Any(card => card.Id == request.Id && card.DecisionVersion == draft.DecisionVersion);

    private void DiscardDraft(Guid requestId, HumanCollaborationRequestEditor draft)
    {
        if (editors.GetValueOrDefault(requestId) == draft)
            editors.Remove(requestId);
    }
}
