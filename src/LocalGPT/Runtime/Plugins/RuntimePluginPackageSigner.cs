using System.Security.Cryptography;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using Microsoft.AspNetCore.DataProtection;

namespace LocalGPT.Runtime.Plugins;

/// <summary>Signs a reviewed .NET package and binds trust to the current LocalGPT installation.</summary>
/// <param name="protection">Application data protection key ring.</param>
public sealed class RuntimePluginPackageSigner(IDataProtectionProvider protection)
{
    private readonly IDataProtector protector = protection.CreateProtector("LocalGPT.RuntimePlugins.PackageTrust.v1");

    internal void Sign(RuntimePluginDefinition definition)
    {
        var digest = Digest(definition);
        using var signer = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        definition.PackageSignature = $"{Convert.ToBase64String(signer.ExportSubjectPublicKeyInfo())}.{Convert.ToBase64String(signer.SignHash(digest))}";
        definition.PackageTrust = protector.Protect(TrustValue(digest, definition.PackageSignature));
    }

    internal bool IsTrusted(RuntimePluginDefinition definition)
    {
        if (definition.PackageSignature.Length is 0 or > 1024 || definition.PackageTrust.Length is 0 or > 1024)
            return false;
        try
        {
            var digest = Digest(definition);
            if (!string.Equals(protector.Unprotect(definition.PackageTrust), TrustValue(digest, definition.PackageSignature), StringComparison.Ordinal))
                return false;
            var parts = definition.PackageSignature.Split('.', 2);
            if (parts.Length != 2)
                return false;
            using var signer = ECDsa.Create();
            var key = Convert.FromBase64String(parts[0]);
            signer.ImportSubjectPublicKeyInfo(key, out var read);
            return read == key.Length && signer.KeySize == 256 && signer.VerifyHash(digest, Convert.FromBase64String(parts[1]));
        }
        catch (Exception exception) when (exception is CryptographicException or FormatException)
        {
            return false;
        }
    }

    private byte[] Digest(RuntimePluginDefinition definition) => SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
    {
        definition.Id, definition.FunctionName, definition.EntryAssemblyName, definition.EntryTypeName,
        definition.PackagePayloadBase64, definition.ParameterSchemaJson, definition.AvailableToAi,
        definition.IsReadOnly, definition.RequiresHumanConfirmation, definition.SupportsAutomaticInvocation
    }));

    private string TrustValue(byte[] digest, string signature) => $"{Convert.ToHexString(digest)}.{signature}";
}
