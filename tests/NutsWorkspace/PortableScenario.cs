using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using LocalGPT.BusinessObjects;
using LocalGPT.Components.Shared;
using LocalGPT.Services;
using LocalGPT.Services.OneWire;
using LocalGPT.WireProtocol;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.Logging.Abstractions;

namespace LocalGPT.Validation.Workspace;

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
        async Task<(string Export, NutsBenchmarkScenarioIdentity Identity, string? HeldOut)> ReopenEditor(string? input, byte[]? zip = null)
        {
            var editor = new NutsBenchmarkScenarioEditor();
            editorType.GetProperty("Assessment", methods)!.SetValue(editor, assessor);
            if (zip == null)
            {
                editorType.GetMethod("EditJson", methods)!.Invoke(editor, [input]);
                editorType.GetMethod("ImportJson", methods)!.Invoke(editor, []);
            }
            else
            {
                var selection = new InputFileChangeEventArgs([new ScenarioBrowserFile(zip)]);
                await (Task)editorType.GetMethod("ImportPackageAsync", methods)!.Invoke(editor, [selection])!;
            }
            var definition = (NutsBenchmarkScenario)editorType.GetMethod("GetScenario", methods)!.Invoke(editor, [])!;
            var report = new ProviderModelBenchmarkReport();
            typeof(NutsBenchmarkAssessment).GetMethod("Freeze", methods)!.Invoke(assessor, [definition, report]);
            if (definition.Attachments is { Count: > 0 })
            {
                var tasks = (System.Collections.Generic.IReadOnlyList<ProviderModelBenchmarkTaskDefinition>)
                    typeof(NutsBenchmarkAssessment).GetMethod("CreateTasks", methods)!.Invoke(assessor, [definition])!;
                var prompt = tasks.Single().Prompt;
                var start = prompt.IndexOf("\n[", StringComparison.Ordinal) + 1;
                var end = prompt.IndexOf("\n\nReturn one", start, StringComparison.Ordinal);
                using var data = JsonDocument.Parse(prompt[start..end]);
                if (data.RootElement[0].GetProperty("text").GetString() != definition.Attachments[0].Text)
                    throw new InvalidDataException("Direct benchmark task did not bind the same attached reference file.");
            }
            editorType.GetMethod("ExportJson", methods)!.Invoke(editor, []);
            return ((string)editorType.GetField("jsonText", methods)!.GetValue(editor)!, report.NutsScenarioIdentity!, report.NutsHeldOutScenarioSha256);
        }
        var first = await ReopenEditor(inline);
        var harder = inline.Replace("\"heldOut\":true", "\"heldOut\":false")
            .Replace("\"name\":\"units\"", $"\"name\":\"units\",\"difficulty\":{{\"level\":2,\"originalName\":\"units\",\"parentSha256\":\"{first.Identity.Sha256}\"}}")
            .Replace("\"units\":12", "\"answer\":{\"units\":12},\"audit\":[14,9,10]");
        var practice = await ReopenEditor(harder);
        if (practice.Identity != (await ReopenEditor(practice.Export)).Identity ||
            JsonDocument.Parse(practice.Export).RootElement.GetProperty("cases")[0].GetProperty("difficulty").GetProperty("level").GetInt32() != 2)
            throw new InvalidDataException("A fresh form lost the difficulty level or nested answer key.");
        var second = await ReopenEditor(first.Export);
        if (first.Identity != second.Identity || first.Identity.ScenarioId != Guid.Parse(id) || first.Identity.Revision != 1 ||
            first.Identity.Sha256 != "8E65EB29D3F7B81F90119CE1289523B88FA1E8E3AF67B52D860ABE3CFEB1634F")
            throw new InvalidDataException("A fresh form changed the executable scenario identity.");
        if ((await ReopenEditor(inline.Replace("unit count", "total price"))).Identity.Sha256 == first.Identity.Sha256)
            throw new InvalidDataException("Changing the executable prompt did not change the frozen scenario identity.");

        async Task<(string Workspace, string PackageHash, string OrderHash, string DefinitionHash, string? HeldOut)> Package(string label, string order)
        {
            var sourceHash = Digest(Encoding.UTF8.GetBytes(order));
            var declaration = JsonSerializer.Serialize(new[] { new { path = "order.json", sha256 = sourceHash } });
            var extended = inline[..^1] + ",\"attachments\":" + declaration + "}";
            var archivePath = Path.Combine(stage, label + ".zip");
            await File.WriteAllBytesAsync(archivePath, Zip(("scenario.json", extended), ("order.json", order)));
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
            if (await Read("scenario.json") != extended) throw new InvalidDataException("The reopened manifest differs from the original.");
            var storedName = page.OriginalUploads.Single().RelativePath;
            var storedPath = Path.GetFullPath(Path.Combine(workspace.RootPath, storedName));
            if (!storedPath.StartsWith(Path.TrimEndingDirectorySeparator(workspace.RootPath) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Original package escaped fixture storage.");
            var stored = await File.ReadAllBytesAsync(storedPath);
            if (!bytes.SequenceEqual(stored)) throw new InvalidDataException("The stored original package differs from the submitted bytes.");
            var copied = await ReopenEditor(null, stored);
            using var doc = JsonDocument.Parse(copied.Export);
            var attached = doc.RootElement.GetProperty("attachments")[0];
            var reopened = await ReopenEditor(copied.Export);
            if (attached.GetProperty("path").GetString() != "order.json" || attached.GetProperty("sha256").GetString() != sourceHash ||
                attached.GetProperty("text").GetString() != order || copied.Identity != reopened.Identity || copied.HeldOut != reopened.HeldOut)
                throw new InvalidDataException("The exported scenario did not reopen with the exact source and its frozen identities.");
            return (workspace.WorkspaceName, Digest(bytes), sourceHash, copied.Identity.Sha256, copied.HeldOut);
        }
        var original = await Package("original", """{"order":"F00","units":12}""");
        var changed = await Package("changed", """{"order":"F00","units":13}""");
        if (original.OrderHash == changed.OrderHash || original.PackageHash == changed.PackageHash ||
            original.DefinitionHash == changed.DefinitionHash || original.HeldOut == changed.HeldOut || original.DefinitionHash == first.Identity.Sha256)
            throw new InvalidDataException("The changed attachment control did not change every bound input identity.");
        string Declare(string path, string? text = null) => inline[..^1] + ",\"attachments\":" +
            JsonSerializer.Serialize(new[] { new { path, sha256 = original.OrderHash, text } }) + "}";
        void RejectPackage(string label, params (string Name, string Content)[] entries)
        {
            using var stream = new MemoryStream(Zip(entries));
            try { typeof(NutsBenchmarkAssessment).GetMethod("ImportPackage", methods)!.Invoke(assessor, [stream]); }
            catch (TargetInvocationException error) when (error.InnerException is ArgumentException or InvalidDataException) { return; }
            throw new InvalidDataException("Accepted " + label);
        }
        var validManifest = Declare("order.json");
        RejectPackage("missing content", ("scenario.json", validManifest));
        RejectPackage("tampered sidecar", ("scenario.json", validManifest), ("order.json", "changed"));
        RejectPackage("tampered inline content", ("scenario.json", Declare("order.json", "changed")));
        RejectPackage("unsafe path", ("scenario.json", Declare("../order.json")), ("../order.json", "outside"));
        RejectPackage("ambiguous casing", ("scenario.json", validManifest), ("order.json", "x"), ("ORDER.JSON", "x"));
        RejectPackage("undeclared file", ("scenario.json", inline), ("unbound.json", "x"));
        var oldForm = new NutsBenchmarkScenarioEditor();
        editorType.GetProperty("Assessment", methods)!.SetValue(oldForm, assessor);
        editorType.GetMethod("EditJson", methods)!.Invoke(oldForm, [inline]);
        editorType.GetMethod("ImportJson", methods)!.Invoke(oldForm, []);
        var incompleteUpload = new InputFileChangeEventArgs([new ScenarioBrowserFile(Zip(("scenario.json", validManifest)))]);
        await (Task)editorType.GetMethod("ImportPackageAsync", methods)!.Invoke(oldForm, [incompleteUpload])!;
        try
        {
            editorType.GetMethod("GetScenario", methods)!.Invoke(oldForm, []);
            throw new InvalidDataException("A failed package import allowed the previous exercise to be dispatched.");
        }
        catch (TargetInvocationException error) when (error.InnerException is ArgumentException) { }
        editorType.GetMethod("DiscardJson", methods)!.Invoke(oldForm, []);
        var restored = (NutsBenchmarkScenario)editorType.GetMethod("GetScenario", methods)!.Invoke(oldForm, [])!;
        if (restored.Attachments != null || restored.ScenarioId != first.Identity.ScenarioId)
            throw new InvalidDataException("Discard did not restore the previous scenario.");
        string? wireHash = null;
        if (publisherDll is not null)
        {
            // Supply only a reference. Answer keys stay inside the assessment archive.
            var context = JsonSerializer.Serialize(new { scenarioId = id, revision = 1, scenarioSha256 = original.DefinitionHash, attachmentSha256 = original.OrderHash });
            wireHash = RoundTripPublisher(stage, publisherDll, context);
        }
        var receipt = JsonSerializer.Serialize(new
        {
            first.Identity, original = new { original.Workspace, original.PackageHash, original.OrderHash, original.DefinitionHash, original.HeldOut },
            changed = new { changed.Workspace, changed.PackageHash, changed.OrderHash, changed.DefinitionHash, changed.HeldOut },
            rejectedInvalidPackages = 6, publisherEnvelopeSha256 = wireHash
        }, new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(Path.Combine(stage, "scenario-receipt.json"), receipt);
        Console.WriteLine(receipt);
    }

    private static byte[] Zip(params (string Name, string Content)[] entries)
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var item in entries)
            {
                var entry = zip.CreateEntry(item.Name);
                entry.LastWriteTime = new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero);
                using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
                writer.Write(item.Content);
            }
        }
        return buffer.ToArray();
    }

    private sealed class ScenarioBrowserFile(byte[] bytes) : IBrowserFile
    {
        public string Name => "scenario.zip";
        public DateTimeOffset LastModified => DateTimeOffset.UnixEpoch;
        public long Size => bytes.Length;
        public string ContentType => "application/zip";
        public Stream OpenReadStream(long maxAllowedSize = 512000, CancellationToken cancellationToken = default)
            => Size <= maxAllowedSize ? new MemoryStream(bytes, writable: false) : throw new IOException("Fixture exceeds upload limit.");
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
