namespace LocalGPT.BusinessObjects;

/// <summary>Indicates that a prerequisite for project build verification needs attention.</summary>
/// <param name="localizationKey">The key for the localized operator guidance.</param>
/// <param name="message">The fallback operator guidance.</param>
public sealed class ProjectBuildPrerequisiteException(string localizationKey, string message) : InvalidOperationException(message)
{
    /// <summary>Gets the key for the localized operator guidance.</summary>
    public string LocalizationKey { get; } = localizationKey;
}
