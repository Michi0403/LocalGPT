using System.Reflection;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using LocalGPT.Services;

internal sealed class LearningExchangeQualification
{
    private const BindingFlags Internal = BindingFlags.Instance | BindingFlags.NonPublic;
    private readonly Type serviceType = typeof(LearningExchange);

    internal async Task RunAsync(string fixture)
    {
        var path = Path.Combine(fixture, Guid.NewGuid().ToString("N"));
        var model = new LocalAiModelInstallation
        {
            LocalPath = Path.Combine(fixture, "checkpoint"), ModelId = "test/seeded", Revision = new string('a', 40),
            Capabilities = [LocalAiCapability.ImageGeneration]
        };
        LearningExchange Open(string root)
        {
            var service = new LearningExchange(FaultProxy.For<ILocalGptApplicationPathService>((_, _) =>
                new LocalGptApplicationPathLayout { UserDataRoot = root }));
            serviceType.GetMethod("Prepare", Internal)!.Invoke(service, null);
            return service;
        }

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
            Invoke("PreviewAsync", model, name, installed, source, token);
        Task<object> Save(object preview, bool confirmed = true, bool examples = false) =>
            Invoke("CommitAsync", model, preview, confirmed, examples, token);
        Task<object> Select(params string[] ids) => Invoke("ResolveAsync", model, ids, token);
        async Task<object[]> Browse(int unreadable, params string[] expected)
        {
            var view = await Invoke("BrowseAsync", model, token);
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
        File.WriteAllText(dataset, "{\"prompt\":\"test\",\"completion\":\"test\"}\n");
        var rows = await Review("dataset", Source("examples"));
        await Refuse(() => Save(rows), "separate import consent");
        await Save(rows, examples: true);
        await Browse(0, [Id(rows), .. ordered]);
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
        foreach (var ids in new[] { new[] { Id(first) }, new[] { Id(first), Id(second) } })
        {
            var stack = await Select(ids);
            var parameters = stack.GetType().GetMethod("Parameters", Internal)!.Invoke(stack, null);
            File.WriteAllBytes(Path.Combine(fixture, $"stack-{ids.Length}.json"), JsonSerializer.SerializeToUtf8Bytes(parameters));
        }
        Console.WriteLine("PASS per-checkpoint library, lineage, damaged manifests, exchange consent, identity, immutability, hostile files, model isolation, two-profile round trip and ordered stacks.");
    }
}
