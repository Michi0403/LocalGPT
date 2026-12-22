using System.Text.Json;
using System.Text.Json.Serialization;

namespace LocalGPT.PublicSite;

/// <summary>Reads deployment configuration for the public site.</summary>
internal sealed record SiteSettings(bool MirrorReleases = false, string? Operator = null,
    string[]? Address = null, string[]? AdditionalDetails = null, bool RefreshCouncilResults = false,
    bool MirrorBrowserModels = false)
{
    internal static async Task<SiteSettings> ReadAsync()
    {
        var file = new FileInfo(Path.Combine(AppContext.BaseDirectory, "site-settings.json"));
        if (file.LinkTarget is not null) throw new InvalidDataException("Invalid site settings path.");
        if (!file.Exists) return new();
        if (file.Length > 16384) throw new InvalidDataException("Oversized site settings.");
        await using var stream = file.OpenRead();
        return await JsonSerializer.DeserializeAsync<SiteSettings>(stream, new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            AllowDuplicateProperties = false
        }) ?? throw new InvalidDataException("Empty site settings.");
    }
}
