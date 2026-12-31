using LocalGPT.BusinessObjects;

namespace LocalGPT.Services.OneWire;

/// <summary>Assigns bounded roles using local build policies and the latest verified inventory.</summary>
/// <param name="logger">Reports allocation errors without inventory data.</param>
public sealed class MaintenancePlanner(ILogger<MaintenancePlanner> logger)
{
    /// <summary>Allocate the single handbook first, then native jobs before cross builds. A missing target remains visible.</summary>
    /// <param name="members">Authenticated, enrolled participants plus this computer.</param>
    /// <param name="targets">Distinct approved runtime identifiers.</param>
    /// <param name="commit">Exact source required by the meeting.</param>
    /// <param name="release">Require explicit release recipes and native Apple signing hosts.</param>
    /// <param name="sync">Allow hosts that permit a separately reviewed fast-forward.</param>
    /// <param name="documentation">Require a single producer and a shared handbook for all consumers.</param>
    /// <returns>In-order immutable assignments including any coverage gaps.</returns>
    internal MaintenanceAssignment[] Allocate(MaintenanceMember[] members, string[] targets, string commit,
        bool release, bool sync, bool documentation)
    {
        try
        {
            if (targets.Length is < 1 or > 32 || targets.Distinct().Count() != targets.Length || !targets.All(t => new MeetingTarget(t).Valid))
                throw new InvalidDataException("Choose distinct supported build targets.");
            var eligible = members.Where(m => m.Evidence.Valid && m.Evidence.Commit != null &&
                (m.Evidence.Commit == commit || sync && m.Evidence.CanSync)).ToArray();
            var tasks = new List<MaintenanceAssignment>();
            if (documentation)
            {
                var author = eligible.Where(m => m.Evidence.CanDocument)
                    .OrderByDescending(m => m.Evidence.Capacity).ThenBy(m => m.Name, StringComparer.Ordinal).FirstOrDefault();
                tasks.Add(new("documentation", author, author == null ? "Unassigned" : "Ready"));
            }
            var candidates = eligible.Where(m => (!release || m.Evidence.CanRelease) &&
                (!documentation || m.Evidence.CanReadHandbook)).ToArray();
            foreach (var target in targets.OrderByDescending(t => candidates.Any(m => m.Native == t && m.Evidence.Targets.Contains(t)))
                         .ThenBy(t => t, StringComparer.Ordinal))
            {
                var os = target.Split('-')[0] + "-";
                var builder = candidates.Where(m => m.Evidence.Targets.Contains(target) &&
                        (!release || os != "osx-" || m.Native.StartsWith(os, StringComparison.Ordinal)))
                    .OrderBy(m => m.Native == target ? 0 : m.Native.StartsWith(os, StringComparison.Ordinal) ? 1 : 2)
                    .ThenBy(m => (1d + tasks.Count(t => t.Member == m && t.Target != "documentation")) / m.Evidence.Capacity)
                    .ThenBy(m => m.Name, StringComparer.Ordinal).FirstOrDefault();
                tasks.Add(new(target, builder, builder == null ? "Unassigned" : "Ready"));
            }
            return tasks.ToArray();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Cannot allocate the requested maintenance targets ({Type}).", ex.GetType().Name);
            throw;
        }
    }
}
