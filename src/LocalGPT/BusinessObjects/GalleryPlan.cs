namespace LocalGPT.BusinessObjects;

/// <summary>A bounded, non-executable proposal. Only the operator can supply installation and adapter IDs.</summary>
public sealed record GalleryPlan(string Title, string Introduction, string Background, string Text, string Accent,
    string Navigation, string Layout, string Entrance, GalleryFrame[] Frames, string[]? SectionAccents = null);
public sealed record GalleryFrame(string Section, string Caption, string Prompt, long Seed);

/// <summary>One reviewable Council batch for an installed generator and a specific optional deployment.</summary>
public sealed class GalleryBatch
{
    public GalleryPlan? Plan { get; set; }
    public string ModelInstallationId { get; set; } = "";
    public Guid? GraftImageLoraDeploymentId { get; set; }
    public int Steps { get; set; } = 32;
    public int Width { get; set; } = 1216;
    public int Height { get; set; } = 704;
    public double GuidanceScale { get; set; } = 6.5;
}
