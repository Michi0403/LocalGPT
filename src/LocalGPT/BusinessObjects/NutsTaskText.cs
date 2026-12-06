using System.Security.Cryptography;
using System.Text;

namespace LocalGPT.BusinessObjects;

/// <summary>Canonical task text for comparing operator-assigned families and prompt fingerprints.</summary>
internal readonly record struct NutsTaskText(string Value)
{
    internal string Normalized => string.Join(' ', Value.Normalize(NormalizationForm.FormKC)
        .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();

    internal string Sha256 => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Normalized)));
}
