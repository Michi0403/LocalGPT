using LocalGPT.Services.Benchmarking;
namespace LocalGPT.Validation;

using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using LocalGPT.Services;

internal sealed class LearningExchangeQualification
{
    private const BindingFlags Internal = BindingFlags.Instance | BindingFlags.NonPublic;
    private readonly Type serviceType = typeof(LearningExchange);

    private object ActionType(string action) =>
        Enum.Parse(serviceType.GetNestedType("Operation", BindingFlags.NonPublic)!, action);

    private LearningExchange Open(string root)
    {
        var service = new LearningExchange(FaultProxy.For<ILocalGptApplicationPathService>((_, _) =>
            new LocalGptApplicationPathLayout { UserDataRoot = root }));
        serviceType.GetMethod("Prepare", Internal)!.Invoke(service, null);
        return service;
    }

    internal async Task HoldFixtureAsync(string path, string id)
    {
        if (!Guid.TryParseExact(Path.GetFileName(path), "N", out _) ||
            !Directory.Exists(Path.Combine(path, "LearningExchange", "library", id)))
            throw new InvalidDataException("A test library is required.");
        using var lease = (IDisposable)serviceType.GetMethod("HoldLayers", Internal)!.Invoke(Open(path), [new[] { id }])!;
        Console.WriteLine("ready");
        await Console.In.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(60));
    }

    private async Task CheckReaderAsync(string path, string id, Func<Task> attempt)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardInput = true,
            ArgumentList = { typeof(LearningExchangeQualification).Assembly.Location, "--verify-benchmark", "--exchange-fixture-reader", path, id }
        };
        using var reader = Process.Start(start) ?? throw new InvalidOperationException("Failed to start test reader.");
        try
        {
            if (await reader.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(20)) != "ready")
                throw new InvalidDataException("Test reader did not acquire the package.");
            await attempt();
            if (reader.HasExited) throw new InvalidDataException("Test reader exited early.");
        }
        finally
        {
            if (!reader.HasExited) reader.Kill();
            await reader.WaitForExitAsync();
        }
    }

    internal async Task RunAsync(string fixture)
    {
        var path = Path.Combine(fixture, Guid.NewGuid().ToString("N"));
        var model = new LocalAiModelInstallation
        {
            LocalPath = Path.Combine(fixture, "checkpoint"), ModelId = "test/seeded", Revision = new string('a', 40),
            Capabilities = [LocalAiCapability.ImageGeneration]
        };
        object? Property(object value, string name) => value.GetType().GetProperty(name)!.GetValue(value);
        string Id(object preview) => (string)Property(preview, "Id")!;
        var store = Open(path);
        var token = CancellationToken.None;
        async Task<object> Invoke(string method, params object?[] parameters)
        {
            var task = (Task)serviceType.GetMethod(method, Internal)!.Invoke(store, parameters)!;
            await task;
            return task.GetType().GetProperty("Result")?.GetValue(task) ?? task;
        }
        object Source(string format, string? parent = null) =>
            Activator.CreateInstance(serviceType.GetNestedType("Source", BindingFlags.NonPublic)!, format,
                "Fixture", "test-only", "offline seeded weights", parent)!;
        Task<object> Review(string name, object? source = null, bool installed = false) =>
            Invoke("PreviewAsync", model, name, ActionType(installed ? "Export" : "Import"), source, token);
        Task<object> MoveReview(string id, bool restore = false) =>
            Invoke("PreviewAsync", model, id, ActionType(restore ? "Restore" : "Archive"), null, token);
        Task<object> Save(object preview, bool confirmed = true, bool examples = false) =>
            Invoke("CommitAsync", model, preview, confirmed, examples, token);
        Task<object> Select(params string[] ids) => Invoke("ResolveAsync", model, ids, token);
        Task<object[]> Browse(int unreadable, params string[] expected) => CheckArea(false, unreadable, expected);
        async Task<object[]> CheckArea(bool archived, int unreadable, params string[] expected)
        {
            var view = await Invoke("BrowseAsync", model, archived, token);
            var items = ((System.Collections.IEnumerable)Property(view, "Items")!).Cast<object>().ToArray();
            if ((int)Property(view, "Unreadable")! != unreadable ||
                !items.Select(Id).SequenceEqual(expected))
                throw new Exception("Wrong library selection or unexpected manifest warning.");
            return items;
        }
        async Task Refuse(Func<Task> action, string reason)
        {
            try { await action(); }
            catch (Exception ex) when (ex is IOException or InvalidOperationException or InvalidDataException
                or OperationCanceledException or JsonException) { return; }
            throw new Exception($"Accepted invalid package operation ({reason}).");
        }

        const string file = "pytorch_lora_weights.safetensors";
        string Folder(string area, string name) => Path.Combine(path, "LearningExchange", area, name);
        string Incoming(string name) => Directory.CreateDirectory(Folder("incoming", name)).FullName;
        void Copy(string from, string to)
        {
            Directory.CreateDirectory(to);
            foreach (var member in Directory.GetFiles(from)) File.Copy(member, Path.Combine(to, Path.GetFileName(member)));
        }
        foreach (var name in new[] { "first", "second" }) Copy(Path.Combine(fixture, name), Incoming(name));
        var adapter = Source("sd-unet");
        var first = await Review("first", adapter);
        await Refuse(() => Review("first", Source("cogvideo")), "wrong architecture");
        await Refuse(() => Save(first, false), "no confirmation");
        await Refuse(() => Review("../first", adapter), "traversal");
        await Refuse(() => Review(Path.GetFullPath(path), adapter), "absolute path");
        File.WriteAllText(Path.Combine(Incoming("first"), "ignored"), "unexpected");
        await Refuse(() => Save(first), "unexpected extra file");
        File.Delete(Path.Combine(Incoming("first"), "ignored"));
        var weights = Path.Combine(Incoming("first"), file);
        var original = File.ReadAllBytes(weights);
        var changed = original.ToArray();
        changed[^1] ^= 1;
        File.WriteAllBytes(weights, changed);
        await Refuse(() => Save(first), "stale approval");
        File.WriteAllBytes(weights, [0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]);
        await Refuse(() => Review("first", adapter), "invalid safetensors");
        File.WriteAllBytes(weights, original);
        if (!OperatingSystem.IsWindows())
        {
            File.CreateSymbolicLink(Path.Combine(Incoming("link"), file), weights);
            await Refuse(() => Review("link", adapter), "linked payload");
            Directory.CreateSymbolicLink(Folder("incoming", "directorylink"), Incoming("first"));
            await Refuse(() => Review("directorylink", adapter), "linked folder");
        }
        await Save(first);
        await Refuse(() => Save(first), "duplicate package");
        var second = await Review("second", Source("sd-unet", Id(first)));
        await Save(second);
        store = Open(path);
        var ordered = new[] { Id(first), Id(second) }.Order(StringComparer.Ordinal).ToArray();
        var found = await Browse(0, ordered);
        var child = found.Single(item => Id(item) == Id(second));
        if ((string?)Property(child, "Parent") != Id(first) || (string?)Property(child, "Author") != "Fixture" ||
            (string?)Property(child, "Format") != "sd-unet") throw new Exception("Missing library details.");
        var metadata = Path.Combine(Folder("library", Id(second)), "manifest.json");
        var canonical = File.ReadAllBytes(metadata);
        File.WriteAllText(metadata, "{");
        await Browse(1, Id(first));
        File.Copy(Path.Combine(Folder("library", Id(first)), "manifest.json"), metadata, overwrite: true);
        await Browse(1, Id(first));
        File.WriteAllBytes(metadata, canonical);
        model.ModelId = "test/other";
        await Browse(0);
        model.ModelId = "test/seeded";
        var exported = await Review(Id(first), installed: true);
        await Save(exported);
        await Refuse(() => Save(exported), "overwrite outgoing");
        var peer = Path.Combine(fixture, Guid.NewGuid().ToString("N"));
        store = Open(peer);
        Copy(Folder("outgoing", Id(first)), Path.Combine(peer, "LearningExchange", "incoming", "shared"));
        var imported = await Review("shared");
        if (Id(first) != Id(imported)) throw new Exception("Cross-profile manifest identity drift.");
        await Save(imported);
        await Select(Id(imported));
        store = Open(path);
        await Refuse(() => Select(Id(first), Id(first)), "duplicate layers");
        await Refuse(() => Select(Id(first).ToLowerInvariant()), "noncanonical identity");
        model.Revision = new string('b', 40);
        await Browse(0);
        await Refuse(() => Select(Id(first)), "wrong revision");
        model.Revision = new string('a', 40);
        model.TrustRemoteCode = true;
        await Refuse(() => Select(Id(first)), "remote code");
        model.TrustRemoteCode = false;
        var marker = Path.Combine(model.LocalPath, "extra.json");
        File.WriteAllText(marker, "{}");
        await Browse(0);
        await Refuse(() => Select(Id(first)), "changed checkpoint");
        File.Delete(marker);
        var dataset = Path.Combine(Incoming("dataset"), "examples.jsonl");
        File.WriteAllText(dataset, "{\"prompt\":\"test\",\"completion\":\"test\",\"unexpected\":true}\n");
        await Refuse(() => Review("dataset", Source("examples")), "extra data");
        const string example = "{\"prompt\":\"test\",\"completion\":\"test\"}\n";
        File.WriteAllText(dataset, example + example);
        var rows = await Review("dataset", Source("examples"));
        await Refuse(() => Save(rows), "separate import consent");
        await Save(rows, examples: true);
        await Browse(0, [Id(rows), .. ordered]);
        var archive = await MoveReview(Id(first));
        await Refuse(() => Save(archive, false), "unconfirmed archive");
        token = new CancellationToken(true);
        await Refuse(() => Save(archive), "cancelled archive");
        token = CancellationToken.None;
        var hold = serviceType.GetMethod("HoldLayers", Internal)!;
        using (var lease = (IDisposable)hold.Invoke(store, [new[] { Id(first) }])!)
        {
            using var alsoReading = (IDisposable)hold.Invoke(Open(path), [new[] { Id(first) }])!;
            store = Open(path);
            await Refuse(() => Save(archive), "move while render is reading weights");
            await Select(Id(first));
        }
        await CheckReaderAsync(path, Id(first), () =>
            Refuse(() => Save(archive), "move while a different process holds the adapter"));
        var archivedFolder = Folder("archive", Id(first));
        Directory.CreateDirectory(archivedFolder);
        await Refuse(() => Save(archive), "overwrite archive");
        Directory.Delete(archivedFolder);
        await Save(archive);
        store = Open(path);
        await Browse(0, Id(rows), Id(second));
        await CheckArea(true, 0, Id(first));
        await Refuse(() => Save(archive), "repeated move");
        await Refuse(() => Save(first), "reimport archived identity");
        await Refuse(() => Review(Id(first), installed: true), "export archived weights");
        await Refuse(() => Select(Id(first)), "select archived weights");
        await Refuse(() => Select(Id(first), Id(second)), "use partial stack");
        await Select(Id(second));
        if (!File.ReadAllBytes(Path.Combine(Folder("outgoing", Id(first)), file)).SequenceEqual(original))
            throw new Exception("Archive affected the outgoing copy.");
        var restore = await MoveReview(Id(first), restore: true);
        model.Revision = new string('b', 40);
        await CheckArea(true, 0);
        await Refuse(() => Save(restore), "restore to a different checkpoint");
        model.Revision = new string('a', 40);
        var archivedWeights = Path.Combine(archivedFolder, file);
        File.WriteAllBytes(archivedWeights, changed);
        await Refuse(() => Save(restore), "tampered archive");
        File.WriteAllBytes(archivedWeights, original);
        await Refuse(() => Save(restore, false), "unconfirmed restore");
        await Save(restore);
        await CheckArea(true, 0);
        await Browse(0, [Id(rows), .. ordered]);
        await Select(Id(first), Id(second));
        var trainingArchive = await MoveReview(Id(rows));
        await Refuse(() => Save(trainingArchive), "examples archive without consent");
        await Save(trainingArchive, examples: true);
        var trainingRestore = await MoveReview(Id(rows), restore: true);
        await Refuse(() => Save(trainingRestore), "examples restore without consent");
        await Save(trainingRestore, examples: true);
        Console.WriteLine("PASS reviewed archive and restore, reader exclusion, restart, duplicate, consent, checkpoint and payload guards.");
        var dataExport = await Review(Id(rows), installed: true);
        await Refuse(() => Save(dataExport), "separate export consent");
        await Refuse(() => Select(Id(rows)), "examples as weights");
        await Save(dataExport, examples: true);
        var installed = Path.Combine(Folder("library", Id(first)), file);
        File.WriteAllBytes(installed, changed);
        await Browse(0, [Id(rows), .. ordered]);
        await Refuse(() => Review(Id(first), installed: true), "metadata alone cannot approve a changed payload");
        await Refuse(() => Select(Id(first)), "library tamper");
        File.WriteAllBytes(installed, original);
        token = new CancellationToken(true);
        await Refuse(() => Browse(0), "cancelled library");
        await Refuse(() => Select(Id(first)), "cancelled selection");
        token = CancellationToken.None;
        await CheckPanelAsync(store, model, Id(first), Id(second), Id(rows));
        foreach (var ids in new[] { new[] { Id(first) }, new[] { Id(first), Id(second) } })
        {
            var stack = await Select(ids);
            var parameters = stack.GetType().GetMethod("Parameters", Internal)!.Invoke(stack, null);
            File.WriteAllBytes(Path.Combine(fixture, $"stack-{ids.Length}.json"), JsonSerializer.SerializeToUtf8Bytes(parameters));
        }
        Console.WriteLine("PASS per-checkpoint library, lineage, damaged manifests, exchange consent, identity, immutability, hostile files, model isolation, two-profile round trip and ordered stacks.");
    }

    // Exercise the shipped component's event handlers without starting a web server or a model runtime.
    private async Task CheckPanelAsync(LearningExchange service, LocalAiModelInstallation model,
        string first, string second, string examples)
    {
        var other = new LocalAiModelInstallation
        {
            ModelId = model.ModelId, Revision = new string('b', 40), LocalPath = model.LocalPath,
            Capabilities = [LocalAiCapability.ImageGeneration]
        };
        var runtime = FaultProxy.For<ILocalAiRuntimeService>((method, _) =>
            method.Name == nameof(ILocalAiRuntimeService.GetInstalledModels)
                ? new[] { model, other } : throw new InvalidOperationException("Unexpected inference or runtime action."));
        using var panel = new LocalGPT.Components.Shared.LearningExchangePanel();
        var type = panel.GetType();
        type.GetProperty("Runtime", Internal)!.SetValue(panel, runtime);
        type.GetProperty("Exchange", Internal)!.SetValue(panel, service);
        object? Read(string name) => type.GetField(name, Internal)!.GetValue(panel);
        void Set(string name, object value) => type.GetField(name, Internal)!.SetValue(panel, value);
        Task Invoke(string name, params object[] args) => (Task)type.GetMethod(name, Internal)!.Invoke(panel, args)!;
        int Count(string name) => ((System.Collections.IEnumerable)Read(name)!).Cast<object>().Count();
        await Invoke("RefreshAsync");
        Set("modelId", model.InstallationId);
        await Invoke("ChangeModelAsync");
        if (Count("library") != 3) throw new Exception("Panel did not list the original checkpoint library.");
        foreach (var id in new[] { first, second })
        {
            Set("package", id);
            await Invoke("PreviewAsync", ActionType("Export"));
            await Invoke("SelectLayerAsync");
        }
        if (!((List<string>)Read("layers")!).SequenceEqual([first, second]))
            throw new Exception("Panel changed the reviewed layer order.");
        Set("package", first);
        await Invoke("PreviewAsync", ActionType("Archive"));
        await Invoke("CommitAsync");
        if (Count("library") != 2 || !((List<string>)Read("layers")!).SequenceEqual([second]))
            throw new Exception("Archiving one adapter disturbed other layers or retained it.");
        Set("archived", true);
        await Invoke("ChangeLibraryAsync");
        if (Count("library") != 1 || Read("package") is not null || Read("review") is not null)
            throw new Exception("Archive does not have an independent selection.");
        Set("package", first);
        await Invoke("PreviewAsync", ActionType("Restore"));
        await Invoke("CommitAsync");
        if (Count("library") != 3 || (bool)Read("archived")! || !((List<string>)Read("layers")!).SequenceEqual([second]))
            throw new Exception("Restore did not refresh the library or silently reactivated a layer.");
        Set("package", examples);
        await Invoke("PreviewAsync", ActionType("Export"));
        Set("consent", true);
        await Invoke("PreviewAsync", ActionType("Deduplicate"));
        if (Read("review") is null || (bool)Read("consent")!)
            throw new Exception("Another action reused consent or dropped the review.");
        Set("prompt", "test pattern");
        Set("parent", first);
        Set("modelId", other.InstallationId);
        await Invoke("ChangeModelAsync");
        if (Count("library") != 0 || Count("layers") != 0 || Read("review") is not null ||
            Read("package") is not null || Read("prompt") is not "" || Read("parent") is not "")
            throw new Exception("Switching revisions retained an incompatible selection or review.");
        Set("modelId", model.InstallationId);
        await Invoke("ChangeModelAsync");
        if (Count("library") != 3 || Count("layers") != 0 || Read("review") is not null)
            throw new Exception("Returning to the original model restored a selection or lost packages.");
        Set("package", examples);
        await Invoke("PreviewAsync", ActionType("Deduplicate"));
        var revision = (string)Read("review")!.GetType().GetProperty("ChildId")!.GetValue(Read("review"))!;
        Set("consent", true);
        await Invoke("CommitAsync");
        if (Count("library") != 4 || revision == examples || (string?)Read("package") != revision || (bool)Read("consent")!)
            throw new Exception("New version selection or consent reset failed.");
        Console.WriteLine("PASS compiled panel model switch, consent reset, version selection, ordered layers and clean return.");
    }
}
