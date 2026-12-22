using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Schema;
using System.Text.Json.Serialization;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;

namespace LocalGPT.Services;

/// <summary>Operator-only reservation of independently reviewed workbook families through Human Collaboration.</summary>
public sealed class NutsWorkbookReservationFunction(ILogger<NutsWorkbookReservationFunction> diagnosticLogger, NutsNeuralPolicyService policies, IDxAiFunctionJsonService json,
    ILocalGptApplicationPathService paths)
    : IDxAiFunctionHandler
{
    /// <inheritdoc />
    public DxaichatFunctionInfo Descriptor { get; } = new("localgpt.nuts.reserve_workbook", "POST",
        "/api/dxai/functions/localgpt.nuts.reserve_workbook/invoke",
        "Reserve independently reviewed stock comparison families before any assignment.",
        "Supply the original workbook qualification request as check, the reviewed planSha256 and the trialId and frozenAtUtc from the exact retained plan. For large sets use an empty check.families array and usePreparedFamiliesFile with the exact prepared array in WorkbookReviews/<familiesSha256>.json. Use only opaque labels and digests.",
        "Permanently excludes these families, prompts and stock movements from later NUTS training in this profile. Does not dispatch tasks or activate a policy.",
        IsReadOnly: false, AvailableToAi: false, RequiresHumanConfirmation: true, SupportsDirectInvocation: true,
        SupportsAutomaticInvocation: false, SupportsDeferredApprovalRequest: true, ApprovalRequiredBeforeCompletion: true,
        Source: "DIHandler", ParameterSchemaJson: JsonSerializerOptions.Web
            .GetJsonSchemaAsNode(typeof(NutsWorkbookReservationRequest)).ToJsonString()) { WorkbenchOnly = true };

    /// <inheritdoc />
    public async Task<DxAiFunctionInvocationResult> InvokeAsync(DxAiFunctionInvocationRequest request,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (!request.UserConfirmed || request.OperationId is not Guid operation || operation == Guid.Empty)
                return json.InvalidParameters("This operation requires an exact Human Collaboration approval.");
            try
            {
                var input = request.Parameters.Deserialize<NutsWorkbookReservationRequest>(new JsonSerializerOptions
                {
                    PropertyNamingPolicy = JsonNamingPolicy.CamelCase, AllowDuplicateProperties = false,
                    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
                }) ?? throw new JsonException();
                return json.Success(await policies.ReserveWorkbookAsync(operation, input, ReadFamiliesAsync, cancellationToken).ConfigureAwait(false));
            }
            catch (Exception ex) when (ex is JsonException or ArgumentException)
            {
                return json.InvalidParameters("Supply the original prospective comparison, trial ID, UTC time and reviewed plan digest.");
            }
            catch (NutsDatasetValidationException ex) { return json.InvalidParameters(ex.Message); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                return json.InvalidParameters("Check the original prepared family file, its SHA-256 and the local review folder.");
            }
            catch (InvalidOperationException)
            {
                return json.InvalidParameters("Check Council learning, the exact approval and the retained plan. Recheck the family set before another reservation.");
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsWorkbookReservationFunction.InvokeAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<NutsWorkbookFamily[]> ReadFamiliesAsync(string digest, CancellationToken token)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            // The workbench accepts a reviewed digest only, never a caller-selected filesystem path.
            if (digest.Length != 64 || !digest.All(Uri.IsHexDigit)) throw new InvalidDataException();
            var root = new DirectoryInfo(paths.GetLayout().UserDataRoot);
            var folder = new DirectoryInfo(Path.Combine(root.FullName, "WorkbookReviews"));
            var file = new FileInfo(Path.Combine(folder.FullName, digest.ToLowerInvariant() + ".json"));
            foreach (var item in new FileSystemInfo[] { root, folder, file })
                if (!item.Exists || item.LinkTarget is not null || item.Attributes.HasFlag(FileAttributes.ReparsePoint))
                    throw new InvalidDataException();
            if (file.Length is < 1 or > 4 * 1024 * 1024) throw new InvalidDataException();
            var bytes = new byte[file.Length];
            await using var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.Read,
                64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            await stream.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
            if (stream.ReadByte() != -1 || !string.Equals(Convert.ToHexString(SHA256.HashData(bytes)), digest, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException();
            return JsonSerializer.Deserialize<NutsWorkbookFamily[]>(bytes, new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase, AllowDuplicateProperties = false,
                RespectRequiredConstructorParameters = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
            }) ?? throw new InvalidDataException();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsWorkbookReservationFunction.ReadFamiliesAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
