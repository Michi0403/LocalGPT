using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;

namespace LocalGPT.Services;

/// <summary>Owns separately approved Whisper adapter tests against a single immutable held-out WAV.</summary>
public sealed class GraftWhisperLoraTestDeploymentStore(ILogger<GraftWhisperLoraTestDeploymentStore> diagnosticLogger, GraftImageLoraDeploymentStore files,
    ILocalGptRuntimePolicyDataService policy)
{
    private sealed record Pin(string ModelId, string Revision, string WeightsSha256);
    private sealed record Deployment(Guid AttemptId, Guid ActivationId, string CheckpointInstallationId,
        string CheckpointRevision, string AdapterSha256, string AdapterConfigSha256, string CheckpointSha256,
        string HeldOutAudioSha256, string Language, bool Active);

    internal sealed record ServingTest(Guid AttemptId, string AdapterDirectory, string AdapterSha256,
        string AdapterConfigSha256, string CheckpointSha256, IReadOnlyList<GraftImageLoraDeploymentStore.FileDigest> CheckpointFiles,
        string HeldOutAudioSha256, string Language, string ApprovalFile, string ApprovalSha256);

    private readonly SemaphoreSlim mutations = new(1, 1);
    private readonly GraftWhisperCheckpointEvidence checkpoint = new(diagnosticLogger, files);

    /// <summary>Applies an approved test activation or revocation for the exact adapter and held-out input.</summary>
    public async Task ChangeAsync(GraftWhisperLoraTestDeploymentRequest request, LocalAiModelInstallation? model,
        bool userConfirmed, CancellationToken cancellationToken)
    {
        try
        {
            if (!userConfirmed)
                throw new InvalidOperationException("Activating or revoking a Whisper serving test requires human approval.");
            if (request.AttemptId == Guid.Empty || !IsDigest(request.AdapterSha256) || !IsDigest(request.HeldOutAudioSha256))
                throw new InvalidOperationException("Specify the completed training attempt and exact adapter and held-out audio digests.");
            var adapterSha = request.AdapterSha256.ToUpperInvariant();
            var audioSha = request.HeldOutAudioSha256.ToUpperInvariant();
            await mutations.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var directory = files.ResolveAttempt(request.AttemptId, "whisper-lora");
                var path = Path.Combine(directory, "whisper-serving-test.json");
                Deployment record;
                if (request.Active)
                {
                    if (model is null || model.InstallationId != request.CheckpointInstallationId || model.Revision != request.CheckpointRevision)
                        throw new InvalidOperationException("The selected Whisper installation and exact revision must still be registered.");
                    var verified = await VerifyAsync(directory, request.AttemptId, model, adapterSha, audioSha, cancellationToken)
                        .ConfigureAwait(false);
                    record = new(request.AttemptId, Guid.NewGuid(), model.InstallationId, model.Revision, adapterSha,
                        verified.AdapterConfigSha256, verified.CheckpointSha256, audioSha, verified.Language, true);
                }
                else
                {
                    var (previous, _) = await ReadAuthorizationAsync(directory, path, cancellationToken).ConfigureAwait(false);
                    if (previous.AttemptId != request.AttemptId || previous.CheckpointInstallationId != request.CheckpointInstallationId
                        || previous.CheckpointRevision != request.CheckpointRevision || previous.AdapterSha256 != adapterSha
                        || previous.HeldOutAudioSha256 != audioSha)
                        throw new InvalidOperationException("The Whisper test identity does not match the revocation request.");
                    record = previous with { Active = false };
                }

                var temporary = path + $"-{Guid.NewGuid():N}.tmp";
                try
                {
                    await File.WriteAllBytesAsync(temporary, JsonSerializer.SerializeToUtf8Bytes(record), cancellationToken).ConfigureAwait(false);
                    File.Move(temporary, path, overwrite: true);
                }
                finally { File.Delete(temporary); }
            }
            finally { mutations.Release(); }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("GraftWhisperLoraTestDeploymentStore.ChangeAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal async Task<ServingTest> ResolveActiveAsync(Guid attemptId, LocalAiModelInstallation model, CancellationToken cancellationToken)
    {
        try
        {
            var directory = files.ResolveAttempt(attemptId, "whisper-lora");
            var path = Path.Combine(directory, "whisper-serving-test.json");
            var (record, approvalHash) = await ReadAuthorizationAsync(directory, path, cancellationToken).ConfigureAwait(false);
            if (!record.Active || record.AttemptId != attemptId || record.CheckpointInstallationId != model.InstallationId
                || record.CheckpointRevision != model.Revision)
                throw new LocalAiModelVerificationException("The selected Whisper serving test is unavailable for this model revision.");
            var verified = await VerifyAsync(directory, attemptId, model, record.AdapterSha256, record.HeldOutAudioSha256, cancellationToken)
                .ConfigureAwait(false);
            if (record.AdapterConfigSha256 != verified.AdapterConfigSha256 || record.CheckpointSha256 != verified.CheckpointSha256
                || record.Language != verified.Language)
                throw new InvalidOperationException("The Whisper test adapter configuration, language or checkpoint has changed since approval.");
            return verified with { ApprovalFile = path, ApprovalSha256 = approvalHash };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("GraftWhisperLoraTestDeploymentStore.ResolveActiveAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal async Task EnsureUnchangedAsync(ServingTest test, CancellationToken cancellationToken)
    {
        try
        {
            var directory = files.ResolveAttempt(test.AttemptId, "whisper-lora");
            var (record, hash) = await ReadAuthorizationAsync(directory, test.ApprovalFile, cancellationToken).ConfigureAwait(false);
            if (!record.Active || hash != test.ApprovalSha256)
                throw new LocalAiModelVerificationException("The approved Whisper serving test was revoked or replaced while transcribing.");
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("GraftWhisperLoraTestDeploymentStore.EnsureUnchangedAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<ServingTest> VerifyAsync(string directory, Guid attemptId, LocalAiModelInstallation model,
        string adapterSha, string audioSha, CancellationToken cancellationToken)
    {
        try
        {
            var pin = policy.GetJson<Pin>("ModelTrainingWhisperLoraOptionsJson");
            if (pin is null || model.ModelId != pin.ModelId || model.Revision != pin.Revision || model.TrustRemoteCode
                || model.SourceProvider != "Hugging Face Hub" || model.Adapter != "transformers-asr"
                || !model.Capabilities.Contains(LocalAiCapability.SpeechRecognition))
                throw new InvalidOperationException("The serving test requires the pinned multilingual Whisper Transformers checkpoint.");
            var state = await files.ReadRecordAsync(directory, "attempt.json", cancellationToken).ConfigureAwait(false);
            var receipt = await files.ReadRecordAsync(directory, "provenance.json", cancellationToken).ConfigureAwait(false);
            var language = receipt["Language"]?.GetValue<string>();
            var configurationSha = receipt["AdapterConfiguration"]?["Sha256"]?.GetValue<string>();
            if (state["attemptId"]?.GetValue<Guid>() != attemptId || state["status"]?.GetValue<string>() != "completed"
                || receipt["AttemptId"]?.GetValue<Guid>() != attemptId || receipt["Recipe"]?.GetValue<string>() != "whisper-multilingual-attention-lora-v1"
                || receipt["Model"]?.GetValue<string>() != model.ModelId || receipt["InstallationId"]?.GetValue<string>() != model.InstallationId
                || receipt["Revision"]?.GetValue<string>() != model.Revision || string.IsNullOrWhiteSpace(language)
                || receipt["IndependentVerification"]?["status"]?.GetValue<string>() != "whisper_adapter_reload_verified"
                || !string.Equals(receipt["IndependentVerification"]?["adapter_sha256"]?.GetValue<string>(), adapterSha, StringComparison.OrdinalIgnoreCase)
                || receipt["Adapter"]?["FileName"]?.GetValue<string>() != "adapter_model.safetensors"
                || receipt["Adapter"]?["Sha256"]?.GetValue<string>() != adapterSha
                || receipt["AdapterConfiguration"]?["FileName"]?.GetValue<string>() != "adapter_config.json" || !IsDigest(configurationSha)
                || receipt["Inputs"] is not JsonArray inputs || !inputs.Any(input => input?["Evaluation"]?.GetValue<bool>() == true
                    && input["AudioSha256"]?.GetValue<string>() == audioSha))
                throw new InvalidOperationException("The Whisper test requires a completed exact reload receipt and an approved held-out recording.");

            var output = Path.Combine(directory, "output");
            var adapter = Path.Combine(output, "adapter_model.safetensors");
            var adapterConfig = Path.Combine(output, "adapter_config.json");
            files.EnsureRegular(directory, adapter, expectDirectory: false);
            files.EnsureRegular(directory, adapterConfig, expectDirectory: false);
            if (new FileInfo(adapter).Length is <= 0 or > 16 * 1024 * 1024 || new FileInfo(adapterConfig).Length is <= 0 or > 64 * 1024
                || await files.HashAsync(adapter, cancellationToken).ConfigureAwait(false) != adapterSha
                || await files.HashAsync(adapterConfig, cancellationToken).ConfigureAwait(false) != configurationSha)
                throw new InvalidOperationException("The Whisper test adapter files do not match the trained digests.");
            var actual = await checkpoint.InspectAsync(model.LocalPath, pin.WeightsSha256, cancellationToken).ConfigureAwait(false);
            var expected = receipt["BaseFiles"]?.Deserialize<GraftImageLoraDeploymentStore.FileDigest[]>();
            if (expected is null || !expected.SequenceEqual(actual))
                throw new InvalidOperationException("The Whisper test checkpoint differs from the base verified during training.");
            var checkpointSha = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(actual)));
            return new(attemptId, output, adapterSha, configurationSha!, checkpointSha, actual, audioSha, language, "", "");
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("GraftWhisperLoraTestDeploymentStore.VerifyAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<(Deployment Record, string Sha256)> ReadAuthorizationAsync(string directory, string path,
        CancellationToken cancellationToken)
    {
        try
        {
            if (!File.Exists(path))
                throw new InvalidOperationException("There is no approved Whisper test deployment for this training attempt.");
            files.EnsureRegular(directory, path, expectDirectory: false);
            await using var stream = File.OpenRead(path);
            if (stream.Length is <= 0 or > 16_384)
                throw new InvalidOperationException("The recorded Whisper serving test authorization is invalid.");
            var data = new byte[stream.Length];
            await stream.ReadExactlyAsync(data, cancellationToken).ConfigureAwait(false);
            if (await stream.ReadAsync(new byte[1], cancellationToken).ConfigureAwait(false) != 0)
                throw new InvalidOperationException("The recorded Whisper serving test authorization changed while reading.");
            var record = JsonSerializer.Deserialize<Deployment>(data);
            if (record is null || record.ActivationId == Guid.Empty)
                throw new InvalidOperationException("The recorded Whisper serving test authorization is incomplete.");
            return (record, Convert.ToHexString(SHA256.HashData(data)));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("GraftWhisperLoraTestDeploymentStore.ReadAuthorizationAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool IsDigest(string? hash)
    {
        try
        {
            return hash is { Length: 64 } && hash.All(Uri.IsHexDigit);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("GraftWhisperLoraTestDeploymentStore.IsDigest failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
