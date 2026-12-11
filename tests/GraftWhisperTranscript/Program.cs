using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using LocalGPT.WireProtocol;
using Microsoft.Extensions.DependencyInjection;

if (args is not [var location, ("train" or "publish" or "rolled-back") and var phase])
    throw new ArgumentException("Supply an isolated SSD scratch directory and phase train, publish, or rolled-back.");
var scratch = Path.GetFullPath(location);
var profile = Path.Combine(scratch, "managed-profile");
var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify);
Check(appData.StartsWith(profile + Path.DirectorySeparatorChar, StringComparison.Ordinal), "profile isolation");
const string Installation = "whisper-fixture";
const string Revision = "169d4a4341b33bc18d8881c4b69c2e104e1cc0af";
const string Peer = "publisher-whisper-fixture";
const string Capability = "publisher.document.create";
const string Publish = "localgpt.training.whisper-lora.publish-transcript";
var model = new LocalAiModelInstallation
{
    InstallationId = Installation, ModelId = "openai/whisper-tiny", SourceProvider = "Hugging Face Hub",
    Revision = Revision, LocalPath = Path.Combine(scratch, "model"), Adapter = "transformers-asr",
    Capabilities = [LocalAiCapability.SpeechRecognition]
};
var modelManifests = Path.Combine(scratch, ".localgpt", "manifests");
Directory.CreateDirectory(modelManifests);
var wireJson = new JsonSerializerOptions(JsonSerializerDefaults.Web);
await File.WriteAllTextAsync(Path.Combine(modelManifests, Installation + ".json"), JsonSerializer.Serialize(model, wireJson));

await using var app = LocalGPT.Program.BuildWebApp(["--port", "0"]);
await using var scope = app.Services.CreateAsyncScope();
var services = scope.ServiceProvider;
await services.GetRequiredService<IDatabaseInitializationService>().InitializeAsync();
var runtime = services.GetRequiredService<ILocalAiRuntimeService>();
Check(runtime.GetInstalledModels().Single().InstallationId == Installation, "exact pinned installed checkpoint");
var handlers = services.GetServices<IDxAiFunctionHandler>().ToDictionary(handler => handler.Descriptor.Name);
var catalog = services.GetRequiredService<IDxAiFunctionCatalogService>();
Check(!(await catalog.GetAiFunctionsAsync()).Any(row => row.Function.Name == Publish),
    "operator transcript delivery is absent from AI discovery");
var directPreview = await services.GetRequiredService<IDxAiFunctionRegistry>().InvokeAsync(Publish, new()
{
    PreviewOnly = true,
    Parameters = JsonSerializer.SerializeToElement(new { })
});
Check(!directPreview.Succeeded && directPreview.Status == "DisabledByUserPolicy",
    "the ordinary function dispatcher does not admit operator transcript delivery");
var workspace = Path.Combine(services.GetRequiredService<IChatUploadWorkspaceService>().WorkspaceRoot, "graft-whisper-fixture");
Check(workspace.StartsWith(profile + Path.DirectorySeparatorChar, StringComparison.Ordinal), "workspace isolation");
Directory.CreateDirectory(workspace);
using var data = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(scratch, "fixture.json")));
var samples = data.RootElement.GetProperty("samples").EnumerateArray().Select(row =>
{
    var file = row.GetProperty("audio").GetString()!;
    var name = Path.GetFileName(file);
    File.Copy(file, Path.Combine(workspace, name), true);
    var evaluation = row.GetProperty("evaluation").GetBoolean();
    return new ModelTrainingWhisperLoraSample(name, row.GetProperty("sha256").GetString()!, row.GetProperty("transcript").GetString()!,
        evaluation ? "Daniel" : "Samantha", evaluation);
}).ToArray();
const string Training = "localgpt.training.whisper-lora.run";
const string Deploy = "localgpt.training.whisper-lora.deploy-test";
var proofFile = Path.Combine(scratch, "managed-whisper-proof.json");
GraftWhisperLoraTestDeploymentRequest deployment;
if (phase == "train")
{
    var request = new ModelTrainingWhisperLoraRequest
    {
        CheckpointInstallationId = Installation, CheckpointRevision = Revision, WorkspaceName = "graft-whisper-fixture",
        Language = "en", Samples = samples
    };
    Check(!(await Invoke(Training, request, false)).Succeeded, "training requires one-time approval");
    var trained = await Invoke(Training, request, true);
    Check(trained.Succeeded, trained.Error);
    var proof = JsonSerializer.SerializeToElement(trained.Value, wireJson);
    deployment = new()
    {
        AttemptId = proof.GetProperty("attemptId").GetGuid(), CheckpointInstallationId = Installation, CheckpointRevision = Revision,
        AdapterSha256 = proof.GetProperty("adapterSha256").GetString()!, HeldOutAudioSha256 = samples[3].AudioSha256, Active = true
    };
    Check(!(await Invoke(Deploy, deployment, false)).Succeeded, "activation requires separate approval");
    var approved = await Invoke(Deploy, deployment, true);
    Check(approved.Succeeded, approved.Error);
    await File.WriteAllTextAsync(proofFile, JsonSerializer.Serialize(deployment, wireJson));
    Console.WriteLine("MANAGED TRAINING " + proof.GetProperty("baseline") + " -> " + proof.GetProperty("adapted") + " SA " + deployment.AdapterSha256);
}
else
{
    deployment = JsonSerializer.Deserialize<GraftWhisperLoraTestDeploymentRequest>(await File.ReadAllTextAsync(proofFile), wireJson)!;
}

if (phase == "rolled-back")
{
    try { await Transcribe(deployment.AttemptId); }
    catch (InvalidOperationException failure) when (failure.Message.Contains("unavailable", StringComparison.Ordinal)) {
        Console.WriteLine("PASS approved Whisper revocation survived process restart"); return;
    }
    throw new InvalidOperationException("Revoked adapter was not rejected.");
}

var baseline = await Transcribe(null);
Check(baseline.Succeeded && !baseline.Metadata.ContainsKey("graft_whisper_test_adapter_sha256"), "ordinary baseline uses the checkpoint: " + baseline.Message);
var adapted = await Transcribe(deployment.AttemptId);
Check(adapted.Succeeded && adapted.Metadata["graft_whisper_test_adapter_sha256"] == deployment.AdapterSha256, "explicit adapter: " + adapted.Message);
var baselineSha = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(baseline.Text)));
var baselineFile = Path.Combine(scratch, "managed-whisper-baseline.sha256");
if (phase == "train") await File.WriteAllTextAsync(baselineFile, baselineSha);
else Check(baselineSha == await File.ReadAllTextAsync(baselineFile), "same ordinary checkpoint after restart");

if (phase == "publish")
{
    var peers = services.GetRequiredService<IOneWirePeerRegistry>();
    var connections = services.GetRequiredService<IOneWireConnectionRegistry>();
    peers.Upsert(new OneWirePeerAdvertisement
    {
        PeerId = Peer, Capabilities = [new OneWireCapabilityDescriptor
        {
            Key = Capability, IsOnline = true, IsEnabled = true, UiActivationKeys = ["publisherstudio.transcript.verified"],
            RequiresHumanConfirmation = true
        }]
    });
    OneWireEnvelope? captured = null;
    connections.Register(Peer, (message, _) => { captured = message; return Task.CompletedTask; });
    var target = new
    {
        modelInstallationId = Installation, testDeploymentId = deployment.AttemptId, workspaceName = "graft-whisper-fixture",
        relativePath = samples[3].RelativePath, peerId = Peer, sessionId = Guid.NewGuid(), publicationId = Guid.NewGuid(), page = 1,
        title = "Approved inventory transcription"
    };
    var invocationId = Guid.NewGuid();
    Check(!(await Invoke(Publish, target, false, invocationId)).Succeeded && captured is null, "publication requires a fresh approval");
    var result = await Invoke(Publish, target, true, invocationId);
    Check(result.Succeeded && result.Status == "Queued" && captured is not null, "receiver fixture queued: " + result.Error);
    var payload = captured!.Properties!["Parameters"];
    var sentText = payload.GetProperty("content").GetString()!;
    var source = payload.GetProperty("transcript");
    Check(source.GetProperty("adapterSha256").GetString() == deployment.AdapterSha256 &&
        source.GetProperty("audioSha256").GetString()!.Equals(deployment.HeldOutAudioSha256, StringComparison.OrdinalIgnoreCase) &&
        source.GetProperty("modelRevision").GetString() == Revision &&
        source.GetProperty("transcriptSha256").GetString() == Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sentText))), "verified real transcript provenance");
    await File.WriteAllTextAsync(Path.Combine(scratch, "managed-transcript.json"), payload.GetRawText());
    var repeated = await Invoke(Publish, target, true, invocationId);
    Check(repeated.Status == "AlreadyDispatched", "same approved operation suppressed");
    deployment.Active = false;
    Check(!(await Invoke(Deploy, deployment, false)).Succeeded, "revocation requires approval");
    var revoked = await Invoke(Deploy, deployment, true);
    Check(revoked.Succeeded, revoked.Error);
    var repeatedBase = await Transcribe(null);
    Check(repeatedBase.Succeeded && baseline.Text == repeatedBase.Text, "rollback preserves default inference");
    Console.WriteLine("PASS cold adapter serving, approved typed transcript production, duplicate authority, and scoped revocation");
}
else Console.WriteLine("PASS first separately approved adapter serving through the embedded runtime");

async Task<DxAiFunctionInvocationResult> Invoke(string name, object parameters, bool approved, Guid? id = null) =>
    await handlers[name].InvokeAsync(new()
    {
        Parameters = JsonSerializer.SerializeToElement(parameters, wireJson), UserConfirmed = approved, OperationId = id
    });

Task<LocalAiRuntimeJobResult> Transcribe(Guid? id) => runtime.TranscribeWorkspaceAudioAsync(new()
{
    ModelInstallationId = Installation, WorkspaceName = "graft-whisper-fixture", RelativePath = samples[3].RelativePath,
    GraftWhisperLoraTestDeploymentId = id, Device = "cpu"
});

static void Check(bool success, string? stage)
{
    if (!success) throw new InvalidOperationException(stage);
}
