using System.Security.Cryptography;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using Microsoft.AspNetCore.DataProtection;

namespace LocalGPT.Runtime.Plugins;

/// <summary>Signs a reviewed .NET package and binds trust to the current LocalGPT installation.</summary>
/// <param name="protection">Application data protection key ring.</param>
/// <param name="diagnosticLogger">Receives operation failures without user or document content.</param>
public sealed class RuntimePluginPackageSigner(ILogger<RuntimePluginPackageSigner> diagnosticLogger, IDataProtectionProvider protection)
{
    private readonly IDataProtector protector = protection.CreateProtector("LocalGPT.RuntimePlugins.PackageTrust.v1");

    internal void Sign(RuntimePluginDefinition definition)
    {
        try
        {
            var digest = Digest(definition);
            using var signer = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            definition.PackageSignature = $"{Convert.ToBase64String(signer.ExportSubjectPublicKeyInfo())}.{Convert.ToBase64String(signer.SignHash(digest))}";
            definition.PackageTrust = protector.Protect(TrustValue(digest, definition.PackageSignature));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("RuntimePluginPackageSigner.Sign failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal bool IsTrusted(RuntimePluginDefinition definition)
    {
        try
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
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("RuntimePluginPackageSigner.IsTrusted failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private byte[] Digest(RuntimePluginDefinition definition)
    {
        try
        {
            return SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
    {
        definition.Id, definition.FunctionName, definition.EntryAssemblyName, definition.EntryTypeName,
        definition.PackagePayloadBase64, definition.ParameterSchemaJson, definition.AvailableToAi,
        definition.IsReadOnly, definition.RequiresHumanConfirmation, definition.SupportsAutomaticInvocation
    }));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("RuntimePluginPackageSigner.Digest failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private string TrustValue(byte[] digest, string signature)
    {
        try
        {
            return $"{Convert.ToHexString(digest)}.{signature}";
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("RuntimePluginPackageSigner.TrustValue failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
