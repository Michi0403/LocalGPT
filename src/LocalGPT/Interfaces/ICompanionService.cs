using LocalGPT.BusinessObjects;

namespace LocalGPT.Interfaces;

/// <summary>Supplies a local catalog before any gesture, so browser audio can start synchronously.</summary>
public interface ICompanionService
{
    Task<IReadOnlyList<CompanionExplanation>> ReadAsync(CancellationToken cancellationToken);
}
