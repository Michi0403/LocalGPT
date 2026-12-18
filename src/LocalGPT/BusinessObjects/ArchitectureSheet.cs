namespace LocalGPT.BusinessObjects;

/// <summary>Only displayed names and approval flags from one saved project. No artifact values or filesystem paths.</summary>
public sealed class ArchitectureSheet
{
    public sealed record Entry(Guid Id, string Label, bool Approved);
    public sealed record Requirement(Entry Record, Entry[] Links, Entry[] Artifacts);
    public sealed record Revision(Entry Record, Guid? ParentId, bool Current, Requirement[] Requirements);

    internal IReadOnlyList<Revision> Revisions { get; }

    internal ArchitectureSheet(LocalGptProjectDetails project)
    {
        var id = project.Project.Id;
        var requirements = project.Requirements.Where(r => r.ProjectId == id)
            .OrderBy(r => r.Name, StringComparer.Ordinal).ThenBy(r => r.Id).ToLookup(r => r.RevisionId);
        var artifacts = project.Artifacts.Where(a => a.ProjectId == id && a.RequirementId.HasValue && !a.IsSensitive)
            .OrderBy(a => a.Name, StringComparer.Ordinal).ThenBy(a => a.Id)
            .ToLookup(a => (a.RevisionId, a.RequirementId!.Value));

        Requirement Map(LocalGptProjectRequirement item) =>
            new(new(item.Id, item.Name, item.IsUserApproved),
                item.Links.Where(link => link.RequirementId == item.Id)
                    .OrderBy(link => link.TargetName, StringComparer.Ordinal).ThenBy(link => link.Id)
                    .Select(link => new Entry(link.Id, $"{link.TargetKind} · {link.TargetName}", link.IsUserApproved)).ToArray(),
                artifacts[(item.RevisionId, item.Id)]
                    .Select(a => new Entry(a.Id, $"{a.ArtifactKind} · {a.Name}", a.IsUserApproved)).ToArray());

        var revisions = project.Revisions.Where(r => r.ProjectId == id && r.Id != Guid.Empty)
            .OrderByDescending(r => r.IsCurrent).ThenByDescending(r => r.UpdatedAtUtc).ThenBy(r => r.Id)
            .Select(r => new Revision(new(r.Id, $"{r.BranchName} / {r.RevisionName}", r.IsUserApproved),
                r.ParentRevisionId, r.IsCurrent, requirements[r.Id].Select(Map).ToArray())).ToList();
        if (requirements.Contains(null))
            revisions.Add(new(new(Guid.Empty, "No revision assigned", false), null, false,
                requirements[null].Select(Map).ToArray()));
        Revisions = revisions;
    }
}
