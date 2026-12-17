using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using LocalGPT.Services.Benchmarking;
using Microsoft.Extensions.Logging.Abstractions;
using System.Text.Json;

namespace LocalGPT.Validation;

internal sealed partial class SchedulerChecks
{
    private async Task CheckMediaHistoryAsync(Storage db, string folder, CancellationToken token)
    {
        const string model = "f1b6ecacb90036dc2ba5";
        var id = Guid.NewGuid().ToString("N");
        var path = Path.Combine(folder, "shot.png");
        await File.WriteAllBytesAsync(path, [1, 2, 3], token);
        var url = $"/__artifacts/media/{id}/shot.png";
        var media = FaultProxy.For<ILocalAiArtifactService>((method, args) =>
            method.Name == "Resolve" && (string?)args[0] == id && (string?)args[1] == "shot.png"
                ? new LocalAiArtifactDescriptor { ArtifactId = id, DownloadUrl = url, FullPath = path, FileName = "shot.png",
                    ContentType = "image/png", Length = 3 } : throw new InvalidOperationException("Unexpected file access."));
        var runtime = FaultProxy.For<ILocalAiRuntimeService>((method, _) =>
            method.Name == "GetInstalledModels" ? new[] { new LocalAiModelInstallation { InstallationId = model,
                ModelId = "fixture/still", Capabilities = Enum.GetValues<LocalAiCapability>().ToList() } } :
                throw new InvalidOperationException("History must not dispatch media jobs."));
        var uploads = FaultProxy.For<IChatUploadWorkspaceService>((method, _) => method.Name switch
        {
            "ListWorkspaces" => new[] { new ChatUploadWorkspaceSummary("samples", "", default, default, 2, 6, "") },
            "ListFiles" => new[] { new ChatUploadWorkspaceFileSummary("a.png", "", 3, default, false, ""),
                new ChatUploadWorkspaceFileSummary("a.wav", "", 3, default, false, "") },
            _ => throw new InvalidOperationException()
        });
        var calls = new List<string>();
        var chat = Guid.NewGuid();
        var registry = FaultProxy.For<IDxAiFunctionRegistry>((method, args) =>
        {
            var request = (DxAiFunctionInvocationRequest)args[1]!;
            Check(method.Name == "InvokeAsync" && request.ConversationId == chat &&
                !request.UserConfirmed && !request.AutomaticInvocation && request.ConfirmationSummaryHash == null &&
                request.Parameters.GetProperty("modelInstallationId").GetString() == model,
                "The media composer bypassed approval or changed identity.");
            calls.Add((string)args[0]!);
            return Task.FromResult(new DxAiFunctionInvocationResult { Status = "HumanApprovalPending" });
        });
        var runs = new MediaRunService(db, registry, runtime, media, uploads, NullLogger<MediaRunService>.Instance);
        foreach (var kind in runs.Kinds)
        {
            var draft = new MediaRunService.Draft { Installation = model, Workspace = "samples", File = kind.Audio ? "a.wav" : "a.png",
                Prompt = "sample", Seed = 47 };
            await runs.RequestAsync(kind, draft, chat, token);
            draft.Installation = "unknown";
            await runs.RequestAsync(kind, draft, chat, token);
        }
        Check(calls.Count == 6 && calls.Distinct().Count() == 6, "Each known media operation must request approval exactly once.");
        DeferredDxAiInvocation Record(Guid conversation, string summary, int age) => new()
        {
            ConversationId = conversation, ApprovalRequestId = Guid.NewGuid(), OperationId = Guid.NewGuid(),
            FunctionName = "localai.image.generate", Status = "Completed", ResultSummary = summary,
            CreatedAtUtc = DateTime.UtcNow.AddMinutes(-age), LastAttemptAtUtc = DateTime.UtcNow.AddSeconds(-age), CompletedAtUtc = DateTime.UtcNow,
            ParametersJson = JsonSerializer.Serialize(new { modelInstallationId = model, width = 512, height = 512,
                steps = 4, seed = 47, prompt = "private-marker" })
        };
        string Reply(bool success, string file) => JsonSerializer.Serialize(new { Succeeded = success,
            Value = new { Succeeded = success, ArtifactId = id, ArtifactFileName = file, ArtifactUrl = "https://invalid.invalid/",
                Text = "private-marker", Metadata = new { device = "mps" } } });
        await using (var context = db.CreateDbContext())
        {
            context.DeferredDxAiInvocations.AddRange(Record(chat, Reply(true, "shot.png"), 1),
                Record(chat, Reply(false, "shot.png"), 2), Record(chat, "{", 3), Record(chat, Reply(true, "../shot.png"), 4),
                Record(Guid.NewGuid(), Reply(true, "shot.png"), 5));
            await context.SaveChangesAsync(token);
        }
        var rows = await runs.HistoryAsync(chat, 0, token);
        Check(rows.Count == 4 && rows[0].Preview == url && rows[0].Settings.Contains("seed 47") && rows[0].Device == "mps" &&
            rows.Skip(1).All(r => r.Preview == null) && rows[1].Outcome.Contains("failure") && rows[2].Outcome.Contains("no complete") &&
            !JsonSerializer.Serialize(rows).Contains("private-marker") && (await runs.HistoryAsync(null, 0, token)).Count == 5 &&
            calls.Count == 6, "A foreign, failed, malformed or private media receipt escaped its boundary.");
        var measurements = await runs.MeasurementsAsync(new LocalAiModelInstallation
        {
            InstallationId = model, InstalledAtUtc = DateTime.UtcNow.AddDays(-1),
            Capabilities = [LocalAiCapability.ImageGeneration]
        },token);
        Check(measurements.Length > 0 && !JsonSerializer.Serialize(measurements).Contains("private-marker"),
            "A media measurement disappeared or exposed a private prompt.");
        var unready = FaultProxy.For<ILocalAiRuntimeService>((m, _) =>
            m.Name == "ProbeAsync" ? Task.FromResult(new LocalAiRuntimeStatus()) : throw new InvalidOperationException());
        var gallery = new GalleryCouncil(null!,null!,registry,unready,
            new GalleryPublicationService(media,NullLogger<GalleryPublicationService>.Instance),NullLogger<GalleryCouncil>.Instance);
        var plan = new GalleryPlan("Fixture","Welcome","#111111","#eeeeee","#ab2331","tabs","image-left","Fade",
            [new("Day","Garden","Daylight",1), new("Night","Sky","Stars",2)]);
        var encoded = JsonSerializer.Serialize(plan,new JsonSerializerOptions(JsonSerializerDefaults.Web)
            { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull });
        var palette = encoded.Replace("\"#ab2331\"", "[\"#ab2331\",\"#41ccaa\"]");
        Check(gallery.ReadProposal(encoded,2) != null && gallery.ReadProposal(palette,2)?.SectionAccents?.Length == 2 &&
            gallery.ReadProposal(palette,3) == null && gallery.ReadProposal(palette.Replace("#41ccaa","invalid"),2) == null &&
            gallery.ReadProposal(encoded.Replace("\"Fixture\"", "\"Fixture\",\"title\":\"Second\""),2) == null,
            "The gallery accepted malformed, duplicate or unsafe parameters.");
        Check(await gallery.QueueAsync(new() { Plan = plan, ModelInstallationId = model },chat,token) == "RuntimeUnavailable" &&
            calls.Count == 6, "An unready runtime consumed an approval.");
        Console.WriteLine("PASS gallery palette, duplicate field rejection, runtime gate and prompt-free execution measurements.");
        Console.WriteLine("PASS six approval-only media requests, SQLite chat isolation, local previews, incomplete receipts and privacy.");
    }
}
