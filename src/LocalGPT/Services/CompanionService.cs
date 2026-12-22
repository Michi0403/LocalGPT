using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace LocalGPT.Services;

/// <summary>Resolves the companion guidance stored for the current application context.</summary>
public sealed class CompanionService(IDbContextFactory<LocalGptMemoryDbContext> database,
    ILogger<CompanionService> logger) : ICompanionService
{
    public async Task<IReadOnlyList<CompanionExplanation>> ReadAsync(CancellationToken cancellationToken)
    {
        var defaults = new CompanionDefaults().Entries;
        try
        {
            await using var db = await database.CreateDbContextAsync(cancellationToken);
            var keys = defaults.Select(e => e.Component).Distinct().ToArray();
            var reactions = defaults.Select(e => e.Reaction).Distinct().ToArray();
            var rows = await db.CompanionExplanations.AsNoTracking()
                .Where(e => keys.Contains(e.Component) && reactions.Contains(e.Reaction) &&
                    e.Title.Length <= 80 && e.Message.Length <= 480 && e.Guide.Length <= 64)
                .ToDictionaryAsync(e => (e.Component, e.Reaction), cancellationToken);
            return defaults.Select(item => rows.TryGetValue((item.Component, item.Reaction), out var saved) &&
                !string.IsNullOrWhiteSpace(saved.Message) && !string.IsNullOrWhiteSpace(saved.Title) ? saved : item).ToArray();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            logger.LogWarning("Companion catalog unavailable ({Reason}). Using built-in guidance.", ex.GetType().Name);
            return defaults;
        }
    }
}
