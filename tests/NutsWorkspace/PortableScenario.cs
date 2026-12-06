using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using LocalGPT.BusinessObjects;
using LocalGPT.Components.Shared;
using LocalGPT.Services;
using LocalGPT.Services.OneWire;
using LocalGPT.WireProtocol;
using Microsoft.Extensions.Logging.Abstractions;

internal static class PortableScenario
{
    internal static async Task RunAsync(string stage, ChatUploadWorkspaceService uploads, string? publisherDll)
    {
        const string id = "1b50985d-1c76-4972-aba4-1e2969f8bb67";
        const string inline = """
            {"scenarioId":"1b50985d-1c76-4972-aba4-1e2969f8bb67","revision":1,"name":"F00 purchase order","heldOut":true,"cases":[{"name":"units","teamKey":"procurement","role":"reviewer","prompt":"Return the unit count from the reviewed order as a JSON object.","expected":{"units":12}}]}
            """;
        var assessor = new NutsBenchmarkAssessment(null!, null!, NullLogger<NutsBenchmarkAssessment>.Instance);
        var methods = BindingFlags.Instance | BindingFlags.NonPublic;
        var editorType = typeof(NutsBenchmarkScenarioEditor);
        (string Export, NutsBenchmarkScenarioIdentity Identity) ReopenEditor(string input)
        {
            var editor = new NutsBenchmarkScenarioEditor();
            editorType.GetProperty("Assessment", methods)!.SetValue(editor, assessor);
            editorType.GetMethod("EditJson", methods)!.Invoke(editor, [input]);
            editorType.GetMethod("ImportJson", methods)!.Invoke(editor, []);
            var definition = (NutsBenchmarkScenario)editorType.GetMethod("GetScenario", methods)!.Invoke(editor, [])!;
            var report = new ProviderModelBenchmarkReport();
            typeof(NutsBenchmarkAssessment).GetMethod("Freeze", methods)!.Invoke(assessor, [definition, report]);
            editorType.GetMethod("ExportJson", methods)!.Invoke(editor, []);
            return ((string)editorType.GetField("jsonText", methods)!.GetValue(editor)!, report.NutsScenarioIdentity!);
        }
        var first = ReopenEditor(inline);
        var second = ReopenEditor(first.Export);
        if (first.Identity != second.Identity || first.Identity.ScenarioId != Guid.Parse(id) || first.Identity.Revision != 1)
            throw new InvalidDataException("A fresh form changed the executable scenario identity.");
        if (ReopenEditor(inline.Replace("unit count", "total price")).Identity.Sha256 == first.Identity.Sha256)
            throw new InvalidDataException("Changing the executable prompt did not change the frozen scenario identity.");

        async Task<(string Workspace, string PackageHash, string OrderHash, string DefinitionHash, bool PointerRetained)> Package(string label, string order)
        {
            var sourceHash = Digest(Encoding.UTF8.GetBytes(order));
            // This sidecar declaration probes whether the scenario form actually binds uploaded source to its identity.
            var declaration = JsonSerializer.Serialize(new[] { new { path = "order.json", sha256 = sourceHash } });
            var extended = inline[..^1] + ",\"attachments\":" + declaration + "}";
            var archivePath = Path.Combine(stage, label + ".zip");
            using (var zip = ZipFile.Open(archivePath, ZipArchiveMode.Create))
            {
                foreach (var item in new[] { (Name: "scenario.json", Content: extended), (Name: "order.json", Content: order) })
                {
                    var entry = zip.CreateEntry(item.Name);
                    entry.LastWriteTime = new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero);
                    using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
                    writer.Write(item.Content);
                }
            }
            var bytes = await File.ReadAllBytesAsync(archivePath);
            var workspace = await uploads.CreateWorkspaceAsync("Codex testing F00 " + label, [new(label + ".zip", "application/zip", bytes.Length, bytes)]);
            var page = uploads.QueryFiles(workspace.WorkspaceName, 25, 0, extension: "json");
            async Task<string> Read(string name)
            {
                var path = page.Files.Single(file => file.RelativePath.StartsWith("extracted/") && file.RelativePath.EndsWith("/" + name)).RelativePath;
                var result = await uploads.ReadFileAsync(workspace.WorkspaceName, path, 8192);
                if (result is not { HasMore: false, Kind: "text" }) throw new InvalidDataException("The reopened package was incomplete.");
                return result.Content;
            }
            var readOrder = await Read("order.json");
            if (Digest(Encoding.UTF8.GetBytes(readOrder)) != sourceHash) throw new InvalidDataException("The reopened order differs from the original.");
            var copied = ReopenEditor(await Read("scenario.json"));
            using var doc = JsonDocument.Parse(copied.Export);
            return (workspace.WorkspaceName, Digest(bytes), sourceHash, copied.Identity.Sha256, doc.RootElement.TryGetProperty("attachments", out _));
        }
        var original = await Package("original", """{"order":"F00","units":12}""");
        var changed = await Package("changed", """{"order":"F00","units":13}""");
        if (original.OrderHash == changed.OrderHash || original.PackageHash == changed.PackageHash)
            throw new InvalidDataException("Changed attachment control did not change the input.");
        string? wireHash = null;
        if (publisherDll is not null)
        {
            // Supply only a reference. Answer keys stay inside the assessment archive.
            var context = JsonSerializer.Serialize(new { scenarioId = id, revision = 1, scenarioSha256 = first.Identity.Sha256, attachmentSha256 = original.OrderHash });
            wireHash = RoundTripPublisher(stage, publisherDll, context);
        }
        var receipt = JsonSerializer.Serialize(new
        {
            first.Identity, original = new { original.Workspace, original.PackageHash, original.OrderHash, original.DefinitionHash, original.PointerRetained },
            changed = new { changed.Workspace, changed.PackageHash, changed.OrderHash, changed.DefinitionHash, changed.PointerRetained },
            appliedAttachmentChange = changed.DefinitionHash != original.DefinitionHash, publisherEnvelopeSha256 = wireHash
        }, new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(Path.Combine(stage, "scenario-receipt.json"), receipt);
        Console.WriteLine(receipt);
    }

    private static string RoundTripPublisher(string stage, string publisherDll, string context)
    {
        var assembly = Assembly.LoadFrom(Path.GetFullPath(publisherDll));
        var form = assembly.GetType("PublisherStudio.BusinessObjects.OrganicCouncilRequestFormModel", true)!;
        var draft = Activator.CreateInstance(form)!;
        form.GetProperty("Prompt")!.SetValue(draft, "Codex testing F00 reference transport");
        form.GetProperty("TeamKey")!.SetValue(draft, "procurement");
        form.GetProperty("ExternalProjectContextJson")!.SetValue(draft, context);
        var request = new OneWireCouncilRequest();
        form.GetMethod("ApplyTo")!.Invoke(draft, [request]);
        var factory = assembly.GetType("PublisherStudio.Services.OrganicPlugins.OrganicWireEnvelopeFactory", true)!;
        var codec = assembly.GetType("PublisherStudio.Services.OrganicPlugins.OrganicPluginProtocolCodec", true)!;
        var sender = Activator.CreateInstance(codec)!;
        var logger = typeof(NullLogger<>).MakeGenericType(factory).GetField("Instance")!.GetValue(null);
        var envelopeFactory = Activator.CreateInstance(factory, sender, logger)!;
        var envelope = factory.GetMethod("CreateCouncilEnvelope")!.Invoke(envelopeFactory, [request, "publisher-f00", "localgpt-f00"]);
        var wire = (string)codec.GetMethod("Serialize")!.Invoke(sender, [envelope, true])!;
        var path = Path.Combine(stage, "publisher-envelope.json");
        File.WriteAllText(path, wire);
        var receiver = new OneWireEnvelopeCodec(NullLogger<OneWireEnvelopeCodec>.Instance);
        var decoded = receiver.DeserializeAndValidate(File.ReadAllText(path));
        var reopened = decoded.Properties!["CouncilRequest"].Deserialize<OneWireCouncilRequest>(receiver.JsonOptions)!;
        if (reopened.ExternalProjectContextJson != context || reopened.Prompt != request.Prompt || reopened.TeamKey != request.TeamKey)
            throw new InvalidDataException("Cross-application envelope validation changed the scoped scenario pointer.");
        return Digest(File.ReadAllBytes(path));
    }

    private static string Digest(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
}
