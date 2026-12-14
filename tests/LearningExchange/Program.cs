using System.Buffers.Binary;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using LocalGPT.Services;
using Action = LocalGPT.Services.LearningExchange.Operation;

if (args is ["--reader", var profile, var package])
{
    if (!Guid.TryParseExact(Path.GetFileName(profile), "N", out _) ||
        !Directory.Exists(Path.Combine(profile, "LearningExchange", "library", package)))
        throw new InvalidDataException("A test profile is required.");
    var reader = new LearningExchange(new TestPaths(profile));
    using var hold = reader.HoldLayers([package]);
    Console.WriteLine("ready");
    await Console.In.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(60));
    return;
}

if (args is ["--synthetic-peft", var scratch])
{
    await SyntheticPeftExchange.RoundTripAsync(scratch);
    return;
}

if (args.Length != 0) throw new ArgumentException("Unexpected arguments.");
var temp = Directory.CreateTempSubdirectory("exchange-test-");
try
{
    var root = temp.CreateSubdirectory(Guid.NewGuid().ToString("N")).FullName;
    var paths = new TestPaths(root);
    var service = new LearningExchange(paths);
    service.Prepare();
    var model = new LocalAiModelInstallation
    {
        ModelId = "test/seeded", LocalPath = temp.CreateSubdirectory("checkpoint").FullName,
        Revision = new string('a', 40), Capabilities = [LocalAiCapability.ImageGeneration]
    };
    var checkpoint = Path.Combine(model.LocalPath, "model.safetensors");
    File.WriteAllBytes(checkpoint, Weights());
    File.WriteAllText(Path.Combine(model.LocalPath, "model_index.json"), """{"_class_name":"StableDiffusionPipeline"}""");
    string Folder(string area, string name) => Path.Combine(root, "LearningExchange", area, name);
    string Dataset(string id) => Path.Combine(Folder("library", id), "examples.jsonl");
    Task<LearningExchange.Preview> Review(string id, Action action, string? format = null) =>
        service.PreviewAsync(model, id, action, format is null ? null : new(format, "Fixture", "test-only", "synthetic"), default);
    Task Commit(LearningExchange.Preview item, bool confirmed = true, bool consent = false) =>
        service.CommitAsync(model, item, confirmed, consent, default);

    var input = Directory.CreateDirectory(Folder("incoming", "adapter")).FullName;
    File.WriteAllBytes(Path.Combine(input, "pytorch_lora_weights.safetensors"), Weights());
    var layer = await Review("adapter", Action.Import, "sd-unet");
    await Commit(layer);
    var move = await Review(layer.Id, Action.Archive);
    using (var child = Process.Start(new ProcessStartInfo("dotnet")
    {
        RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false,
        ArgumentList = { typeof(Program).Assembly.Location, "--reader", root, layer.Id }
    }) ?? throw new InvalidOperationException("Failed to start reader."))
    {
        try
        {
            Require(await child.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(20)) == "ready", "Reader unavailable.");
            using (service.HoldLayers([layer.Id]))
                await service.ResolveAsync(model, [layer.Id], default);
            await Reject<IOException>(() => Commit(move), "An active layer was moved.");
            Require(!child.HasExited && Directory.Exists(Folder("library", layer.Id)), "Reader or layer missing.");
        }
        finally
        {
            if (!child.HasExited) child.Kill();
            await child.WaitForExitAsync();
        }
    }
    await Commit(move);
    service = new LearningExchange(paths);
    Require((await service.BrowseAsync(model, true, default)).Items.Single().Id == layer.Id, "Archive missing after restart.");
    await Reject<IOException>(() => service.ResolveAsync(model, [layer.Id], default), "Archived adapter was selected.");
    await Commit(await Review(layer.Id, Action.Restore));
    var chatTemplate = Path.Combine(model.LocalPath, "chat_template.jinja");
    File.WriteAllText(chatTemplate, "unrelated text template");
    var imageStack = await service.ResolveAsync(model, [layer.Id], default);
    Require(layer.Package.Schema == 1 && imageStack.Checkpoint == layer.Package.Checkpoint
        && !imageStack.BaseFiles.Any(p => p.Name.EndsWith(".jinja")), "Changed v1 image identity.");
    File.Delete(chatTemplate);
    await Reject<InvalidOperationException>(() => Review(layer.Id, Action.Deduplicate), "Adapter treated as examples.");
    Console.WriteLine("Passed concurrent reads, writer refusal, reader interruption, archive, restart and restore.");

    const string first = """{"prompt":"Fictional  Probe","completion":"alpha"}""";
    const string duplicate = """{"completion":"\u0061lpha","prompt":"Fictional  Probe"}""";
    const string alternate = """{"prompt":"Fictional  Probe","completion":"beta"}""";
    const string variant = """{"prompt":"fictional probe","completion":"alpha"}""";
    const string last = """{"prompt":"Different","completion":"gamma"}""";
    var before = string.Join("\r\n", first, duplicate, alternate, variant, last, last);
    var after = string.Join("\n", first, alternate, variant, last) + "\n";
    var data = Directory.CreateDirectory(Folder("incoming", "review")).FullName;
    var file = Path.Combine(data, "examples.jsonl");
    foreach (var invalid in new[] { "", "{}", """{"prompt":"a","prompt":"b","completion":"c"}""",
        """{"prompt":"a","completion":"b","other":"c"}""", """{"prompt":"","completion":"a"}""" })
    {
        File.WriteAllText(file, invalid);
        try { await Review("review", Action.Import, "examples"); }
        catch (Exception e) when (e is InvalidDataException or JsonException) { continue; }
        throw new Exception("Invalid example accepted.");
    }
    File.WriteAllText(file, before);
    var original = await Review("review", Action.Import, "examples");
    Require(original.Examples is { Rows: 6, Repeats: 2, MultipleAnswers: 1 } && original.ChildId is null, "Incorrect counts.");
    await Reject<InvalidOperationException>(() => Commit(original), "Missing import consent.");
    await Commit(original, consent: true);
    var plan = await Review(original.Id, Action.Deduplicate);
    var next = plan.ChildId ?? throw new Exception("Missing preview identity.");
    Require(!JsonSerializer.Serialize(plan).Contains("Fictional", StringComparison.OrdinalIgnoreCase), "Preview revealed a row.");
    await Reject<InvalidOperationException>(() => Commit(plan), "Missing data consent.");
    await Reject<InvalidOperationException>(() => Commit(plan, confirmed: false, consent: true), "Missing confirmation.");
    await Reject<InvalidDataException>(() => Commit(plan with { ChildId = layer.Id }, consent: true), "Changed destination.");
    await Reject<OperationCanceledException>(() => service.CommitAsync(model, plan, true, true, new(true)), "Cancelled revision.");
    File.WriteAllText(Dataset(original.Id), last);
    await Reject<InvalidDataException>(() => Commit(plan, consent: true), "Changed source.");
    File.WriteAllText(Dataset(original.Id), before);
    model.Revision = new string('b', 40);
    await Reject<InvalidDataException>(() => Commit(plan, consent: true), "Changed checkpoint.");
    model.Revision = new string('a', 40);
    Require(!Directory.Exists(Folder("library", next)), "Published before confirmation.");
    await Commit(plan, consent: true);
    Require(File.ReadAllText(Dataset(original.Id)) == before && File.ReadAllText(Dataset(next)) == after, "Incorrect retained rows.");
    Require(!Directory.EnumerateFileSystemEntries(Path.Combine(root, "LearningExchange", "outgoing")).Any(), "Unexpected export.");
    var version = await Review(next, Action.Export);
    Require(version.Package.Source == (original.Package.Source with { Parent = original.Id }) &&
        version.Examples is { Rows: 4, Repeats: 0, MultipleAnswers: 1 }, "Lost lineage or distinct answers.");
    await Reject<InvalidOperationException>(() => Commit(version), "Reused creation consent for export.");
    await Reject<InvalidOperationException>(() => Review(next, Action.Deduplicate), "Unnecessary revision.");
    await Reject<IOException>(() => Commit(plan, consent: true), "Overwrote existing result.");
    await Commit(await Review(next, Action.Archive), consent: true);
    await Reject<InvalidOperationException>(() => Commit(plan, consent: true), "Duplicated archived child.");
    await Commit(await Review(next, Action.Restore), consent: true);
    Require(File.ReadAllText(Dataset(next)) == after, "Restore changed the result.");
    Console.WriteLine("Passed aggregate-only review, consent, cancellation, stale input, output pinning, stable order, lineage and rollback.");

    model.Capabilities = [];
    File.WriteAllText(Path.Combine(model.LocalPath, "config.json"), """{"model_type":"fixture"}""");
    File.WriteAllText(file, first + "\n" + last);
    var text = await Review("review", Action.Import, "examples");
    await Commit(text, consent: true);
    var local = Folder("reviews", text.Id + ".json");
    await service.CreateReviewTemplateAsync(model, text.Id, default);
    var template = File.ReadAllText(local);
    Require(template.Contains(text.Id) && !template.Contains("Fictional"), "Template copied example text.");
    await Reject<IOException>(() => service.CreateReviewTemplateAsync(model, text.Id, default), "Overwrote private review.");
    Task<LearningExchange.TrainingInputs> Split() => service.ReadTrainingInputsAsync(model, text.Id, default);
    await Reject<InvalidOperationException>(Split, "Incomplete template.");
    string ReviewText(string family = "fresh", string prompt = "Separate question", string? pin = null) =>
        JsonSerializer.Serialize(new
        {
            schema = 1, packageId = pin ?? text.Id, trainingFamilies = new[] { "numbers", "facts" },
            evaluation = new[] { new { family, prompt, completion = "ALPHA" } }
        });
    foreach (var invalid in new[] { ReviewText("ＮＵＭＢＥＲＳ "), ReviewText(prompt: "Ｆictional probe"),
        ReviewText(pin: next), ReviewText().Replace("[\"numbers\",", "[") })
    {
        File.WriteAllText(local, invalid);
        await Reject<InvalidOperationException>(Split, "Missing, stale or overlapping split.");
    }
    File.WriteAllText(local, ReviewText().Replace("{", "{\"approved\":true,"));
    await Reject<JsonException>(Split, "Review file included approval.");
    File.WriteAllText(local, ReviewText());
    var split = await Split();
    Require(split.Summary is { TrainSamples: 2, EvalSamples: 1, TrainFamilies: 2, EvalFamilies: 1, SharedAnswers: 1 }
        && !JsonSerializer.Serialize(split.Summary).Contains("Separate"), "Private review counts or privacy.");
    await Reject<OperationCanceledException>(() => service.ReadTrainingInputsAsync(model, text.Id, new(true)), "Cancelled local review.");
    var export = await Review(text.Id, Action.Export);
    await Commit(export, consent: true);
    var outgoing = Folder("outgoing", text.Id);
    Require(Directory.GetFiles(outgoing).Length == 2 && File.ReadAllText(Path.Combine(outgoing, "examples.jsonl")) == first + "\n" + last
        && !File.ReadAllText(Path.Combine(outgoing, "manifest.json")).Contains(split.Summary.ReviewSha256), "Private evaluation was exported.");
    await Commit(await Review(text.Id, Action.Archive), consent: true);
    await Reject<IOException>(Split, "Archived package supplied training rows.");
    await Commit(await Review(text.Id, Action.Restore), consent: true);
    Require((await Split()).Summary == split.Summary, "Restore lost private split identity.");

    // At this point no separate template exists, so both versions have the same file inventory.
    var legacyInput = Directory.CreateDirectory(Folder("incoming", "legacy")).FullName;
    File.Copy(Path.Combine(outgoing, "examples.jsonl"), Path.Combine(legacyInput, "examples.jsonl"));
    var v1 = File.ReadAllText(Path.Combine(outgoing, "manifest.json")).Replace("\"schema\":2", "\"schema\":1");
    File.WriteAllText(Path.Combine(legacyInput, "manifest.json"), v1);
    var legacy = await Review("legacy", Action.Import);
    Require(text.Package.Schema == 2 && legacy.Package.Schema == 1 && legacy.Id != text.Id, "Ambiguous text schema.");
    await Commit(legacy, consent: true);
    var oldReview = Folder("reviews", legacy.Id + ".json");
    File.WriteAllText(oldReview, ReviewText(pin: legacy.Id));
    await Reject<InvalidOperationException>(() => service.ReadTrainingInputsAsync(model, legacy.Id, default), "v1 training.");
    await Reject<InvalidOperationException>(() => Review(legacy.Id, Action.Export), "v1 export.");
    await Reject<InvalidOperationException>(() => Review(legacy.Id, Action.Deduplicate), "v1 deduplication.");
    await Reject<InvalidOperationException>(() => Review(text.Id, Action.PinText), "Rebound a current package.");

    File.WriteAllText(chatTemplate, "template alpha");
    await Reject<InvalidDataException>(Split, "New template did not invalidate training.");
    var oldItem = (await service.BrowseAsync(model, false, default)).Items.Single(i => i.Id == legacy.Id);
    Require(oldItem.RequiresTextReview, "Missing legacy warning.");
    var pin = await Review(legacy.Id, Action.PinText);
    var pinned = pin.ChildId ?? throw new Exception("Missing bound copy.");
    Require(pin.TextCheckpoint != legacy.Package.Checkpoint, "Missing template hash.");
    await Reject<InvalidOperationException>(() => Commit(pin), "Missing example consent.");
    await Reject<InvalidOperationException>(() => Commit(pin, confirmed: false, consent: true), "Unconfirmed template review.");
    await Reject<InvalidDataException>(() => Commit(pin with { TextCheckpoint = legacy.Package.Checkpoint }, consent: true), "Changed template receipt.");
    File.WriteAllText(chatTemplate, "template omega");
    await Reject<InvalidDataException>(() => Commit(pin, consent: true), "Accepted changed template after review.");
    Require(!Directory.Exists(Folder("library", pinned)), "Stale pin left a package.");
    File.WriteAllText(chatTemplate, "template alpha");
    await Commit(pin, consent: true);
    var current = await Review(pinned, Action.Export);
    Require(current.Package.Schema == 2 && current.Package.Source.Parent == legacy.Id
        && current.Package.Checkpoint == pin.TextCheckpoint && File.ReadAllText(Dataset(pinned)) == File.ReadAllText(Dataset(legacy.Id))
        && !File.Exists(Folder("reviews", pinned + ".json")) && File.ReadAllText(oldReview) == ReviewText(pin: legacy.Id)
        && File.ReadAllText(Path.Combine(Folder("library", legacy.Id), "manifest.json")) == v1, "Migration lost identity or reused consent.");
    await Reject<IOException>(() => Commit(pin, consent: true), "Overwrote bound package.");
    var nested = Directory.CreateDirectory(Path.Combine(model.LocalPath, "chat_templates")).FullName;
    foreach (var name in new[] { "named.jinja", "other.JINJA2", "encoder.bpe", "vocabulary.spm", "tokenizer.JSON" })
    {
        var part = Path.Combine(nested, name);
        File.WriteAllText(part, "fixture");
        await Reject<InvalidDataException>(() => Commit(current, consent: true), "Ignored tokenizer component " + name);
        File.Delete(part);
    }
    await Commit(await Review(legacy.Id, Action.Archive), consent: true);
    service = new LearningExchange(paths);
    await Commit(await Review(legacy.Id, Action.Restore), consent: true);
    await Commit(current, consent: true);
    File.Delete(chatTemplate);
    await Reject<InvalidDataException>(() => Review(pinned, Action.Export), "Removed template accepted.");
    Require((await Split()).Summary == split.Summary, "Original text receipt did not recover.");
    Console.WriteLine("Passed v1 preservation, v2 template review, consent, mutation, nested components and rollback.");
    if (!OperatingSystem.IsWindows())
    {
        var saved = local + ".saved";
        File.Move(local, saved);
        File.CreateSymbolicLink(local, saved);
        await Reject<InvalidDataException>(Split, "Linked private review.");
    }
    Console.WriteLine("Passed private review template, package pin, family and prompt isolation, cancellation, archive and export separation.");

    const string configName = "adapter_config.json";
    const string weightsName = "adapters.safetensors";
    const string settings = """{"rank":1,"scale":2,"dropout":0,"keys":["q_proj"]}""";
    var config = $$"""{"model":"/home/private/model","data":"file:///private/train","report_to":"private","fine_tune_type":"lora","num_layers":1,"lora_parameters":{{settings}}}""";
    var inputMlx = Directory.CreateDirectory(Folder("incoming", "mlx")).FullName;
    async Task<string> StoreMlx(string configuration, byte[] weights)
    {
        File.WriteAllText(Path.Combine(inputMlx, configName), configuration);
        File.WriteAllBytes(Path.Combine(inputMlx, weightsName), weights);
        var item = await Review("mlx", Action.Import, "mlx");
        await Commit(item);
        return item.Id;
    }

    var mlxId = await StoreMlx(config, MlxWeights());
    var mlxExport = await Review(mlxId, Action.Export);
    Require(mlxExport.Package.Schema == 2, "Unbound MLX package.");
    File.WriteAllText(chatTemplate, "changed");
    await Reject<InvalidDataException>(() => Commit(mlxExport), "MLX template changed before export.");
    File.Delete(chatTemplate);
    var portableId = mlxExport.ChildId ?? throw new Exception("Missing MLX child.");
    var target = Folder("outgoing", portableId);
    var stored = Path.Combine(Folder("library", mlxId), configName);
    Require(mlxExport.PortableAdapter is not null && portableId != mlxId && !Directory.Exists(target), "MLX export preview.");
    await Reject<InvalidOperationException>(() => Commit(mlxExport, confirmed: false), "Unconfirmed MLX export.");
    await Reject<InvalidDataException>(() => Commit(mlxExport with { ChildId = mlxId }), "Changed outgoing identity.");
    File.AppendAllText(stored, " ");
    await Reject<InvalidDataException>(() => Commit(mlxExport), "Stale MLX source.");
    File.WriteAllText(stored, config);
    await Reject<OperationCanceledException>(() => service.CommitAsync(model, mlxExport, true, false, new(true)), "Cancelled MLX export.");
    Require(!Directory.Exists(target), "Failed MLX export left a package.");
    await Commit(mlxExport);
    var clean = File.ReadAllText(Path.Combine(target, configName));
    Require(!clean.Contains("private") && clean.Contains(settings) && File.ReadAllText(stored) == config &&
        MlxWeights().SequenceEqual(File.ReadAllBytes(Path.Combine(target, weightsName))), "MLX privacy or payload changed.");
    await Reject<IOException>(() => Commit(mlxExport), "Overwrote portable MLX export.");
    var incoming = Directory.CreateDirectory(Folder("incoming", "recipient")).FullName;
    foreach (var member in Directory.GetFiles(target)) File.Copy(member, Path.Combine(incoming, Path.GetFileName(member)));
    var recipient = await Review("recipient", Action.Import);
    Require(recipient.Id == portableId && recipient.Package.Source.Parent == mlxId, "Portable lineage.");
    await Commit(recipient);
    Require((await Review(portableId, Action.Export)).ChildId is null, "Canonical export should retain its identity.");
    foreach (var bad in new[]
    {
        (config.Replace("\"rank\":1", "\"rank\":2"), MlxWeights()),
        (config.Replace("q_proj", "../private"), MlxWeights()),
        (config.Replace("\"lora\"", "\"dora\""), MlxWeights()),
        (config, MlxWeights("other")),
        (config, MlxWeights(metadata: true))
    })
    {
        var id = await StoreMlx(bad.Item1, bad.Item2);
        await Reject<InvalidDataException>(() => Review(id, Action.Export), "Unshareable MLX payload.");
    }
    await Reject<JsonException>(async () =>
    {
        var id = await StoreMlx(config.Replace("\"dropout\":0", "\"extra\":1,\"dropout\":0"), MlxWeights());
        await Review(id, Action.Export);
    }, "Unknown MLX layer setting.");
    Console.WriteLine("Passed MLX private settings removal, confirmation, stale source, paired weights, lineage and re-import.");

    Task<LearningExchange.TextSource<LearningExchange.MlxConfig>> Resolve(params string[] ids) => service.ResolveMlxAsync(model, ids, default);
    await Reject<InvalidDataException>(() => Resolve(mlxId, mlxId), "Repeated MLX package.");
    await Reject<InvalidDataException>(() => Resolve(mlxId, portableId), "Duplicate MLX weights with different manifests.");
    await Reject<InvalidDataException>(() => Resolve(mlxId, portableId, mlxId), "Three MLX adapters.");
    var otherWeights = MlxWeights();
    otherWeights[^1] = 1;
    var secondId = await StoreMlx(config.Replace("\"scale\":2", "\"scale\":1"), otherWeights);
    var pair = await Resolve(mlxId, secondId);
    Require(pair.Layers is [{ Settings.Parameters.Scale: 2 }, { Settings.Parameters.Scale: 1 }] &&
        pair.Layers[0].Id == mlxId && pair.Layers[1].Id == secondId &&
        !JsonSerializer.Serialize(pair).Contains("/home/private"), "Unordered or unsanitized MLX selection.");
    using (service.HoldLayers([mlxId, secondId]))
    {
        foreach (var id in new[] { mlxId, secondId })
        {
            var archive = await Review(id, Action.Archive);
            await Reject<IOException>(() => Commit(archive), "Archived an active MLX adapter.");
        }
    }
    await Commit(await Review(secondId, Action.Archive));
    await Reject<IOException>(() => Resolve(mlxId, secondId), "Used an archived second adapter.");
    await Commit(await Review(secondId, Action.Restore));
    Require((await Resolve(secondId, mlxId)).Layers[0].Id == secondId, "Lost reversed package order.");
    var otherKey = await StoreMlx(config.Replace("q_proj", "k_proj"), otherWeights);
    await Reject<InvalidDataException>(() => Resolve(mlxId, otherKey), "Different MLX layer keys.");
    var otherDepth = await StoreMlx(config.Replace("\"num_layers\":1", "\"num_layers\":2"), otherWeights);
    await Reject<InvalidDataException>(() => Resolve(mlxId, otherDepth), "Different MLX layer counts.");
    const string largeHeader = """{"q_proj.lora_a":{"dtype":"F32","shape":[1,1024],"data_offsets":[0,4096]},"q_proj.lora_b":{"dtype":"F32","shape":[1024,1],"data_offsets":[4096,8192]}}""";
    var large = await StoreMlx(config.Replace("\"rank\":1", "\"rank\":1024"), TensorPair(largeHeader, 8192));
    Require((await Resolve(large)).Layers.Single().Settings.Parameters.Rank == 1024, "Single rank limit.");
    await Reject<InvalidDataException>(() => Resolve(mlxId, large), "Excessive combined rank.");
    Console.WriteLine("Passed MLX pair ordering, locks, archive, rollback, rank, duplicate weights and target restrictions.");

    const string peftWeights = "adapter_model.safetensors";
    const string peftConfig = """{"base_model_name_or_path":"C:\\private\\model","revision":"private","peft_type":"LORA","task_type":"CAUSAL_LM","bias":"none","inference_mode":true,"r":1,"lora_alpha":2,"lora_dropout":0,"target_modules":["q_proj"]}""";
    var peftFolder = Directory.CreateDirectory(Folder("incoming", "peft")).FullName;
    async Task<string> StorePeft(string configuration, byte[] weights)
    {
        File.WriteAllText(Path.Combine(peftFolder, configName), configuration);
        File.WriteAllBytes(Path.Combine(peftFolder, peftWeights), weights);
        var item = await Review("peft", Action.Import, "peft");
        await Commit(item);
        return item.Id;
    }

    var originalPeft = await StorePeft(peftConfig, PeftWeights());
    var peftExport = await Review(originalPeft, Action.Export);
    var peftOutgoing = peftExport.ChildId ?? throw new Exception("Missing PEFT child.");
    var destination = Folder("outgoing", peftOutgoing);
    var privateConfig = Path.Combine(Folder("library", originalPeft), configName);
    Require(peftExport.Package.Schema == 2 && peftExport.PortableAdapter is not null && peftOutgoing != originalPeft, "PEFT preview.");
    await Reject<InvalidOperationException>(() => Commit(peftExport, confirmed: false), "Unconfirmed PEFT copy.");
    await Reject<InvalidDataException>(() => Commit(peftExport with { ChildId = originalPeft }), "Changed PEFT identity.");
    File.AppendAllText(privateConfig, " ");
    await Reject<InvalidDataException>(() => Commit(peftExport), "Changed PEFT settings.");
    File.WriteAllText(privateConfig, peftConfig);
    var originalWeights = Path.Combine(Folder("library", originalPeft), peftWeights);
    File.WriteAllBytes(originalWeights, PeftWeights(metadata: true));
    await Reject<InvalidDataException>(() => Commit(peftExport), "Changed PEFT weights.");
    File.WriteAllBytes(originalWeights, PeftWeights());
    Require(!Directory.Exists(destination), "Failed PEFT preview left an export.");
    await Commit(peftExport);
    var sanitized = File.ReadAllText(Path.Combine(destination, configName));
    Require(!sanitized.Contains("private") && !sanitized.Contains("base_model_name_or_path") &&
        File.ReadAllText(privateConfig) == peftConfig &&
        PeftWeights().SequenceEqual(File.ReadAllBytes(Path.Combine(destination, peftWeights))), "PEFT paths or weights.");
    await Reject<IOException>(() => Commit(peftExport), "Overwrote portable PEFT export.");
    var recipientFolder = Directory.CreateDirectory(Folder("incoming", "peft-copy")).FullName;
    foreach (var member in Directory.GetFiles(destination)) File.Copy(member, Path.Combine(recipientFolder, Path.GetFileName(member)));
    var copy = await Review("peft-copy", Action.Import);
    await Commit(copy);
    Require(copy.Id == peftOutgoing && copy.Package.Source.Parent == originalPeft &&
        (await Review(copy.Id, Action.Export)).ChildId is null, "PEFT copy lost lineage or changed identity.");

    Task<LearningExchange.TextSource<LearningExchange.PeftConfig>> Peft(params string[] ids) =>
        service.ResolvePeftAsync(model, ids, default);
    await Reject<InvalidDataException>(() => Peft(originalPeft, copy.Id), "Duplicate PEFT weights across lineage.");
    await Reject<InvalidDataException>(() => Peft(originalPeft, originalPeft), "Repeated PEFT package.");
    await Reject<InvalidOperationException>(() => Peft(originalPeft, mlxId), "Mixed MLX and PEFT.");
    await Reject<InvalidOperationException>(() => Resolve(mlxId, originalPeft), "Mixed PEFT and MLX.");
    var otherPeftWeights = PeftWeights();
    otherPeftWeights[^1] = 1;
    var secondPeft = await StorePeft(peftConfig.Replace("\"lora_alpha\":2", "\"lora_alpha\":1"), otherPeftWeights);
    var peftPair = await Peft(originalPeft, secondPeft);
    Require(peftPair.Layers is [{ Settings.Alpha: 2 }, { Settings.Alpha: 1 }] &&
        peftPair.Layers[0].Id == originalPeft && peftPair.Layers[1].Id == secondPeft &&
        !JsonSerializer.Serialize(peftPair).Contains("private"), "PEFT order or reduced settings.");
    using (service.HoldLayers([originalPeft, secondPeft]))
    {
        foreach (var id in new[] { originalPeft, secondPeft })
        {
            var archive = await Review(id, Action.Archive);
            await Reject<IOException>(() => Commit(archive), "Archived a PEFT reader.");
        }
    }
    await Commit(await Review(secondPeft, Action.Archive));
    await Reject<IOException>(() => Peft(originalPeft, secondPeft), "Used archived PEFT weights.");
    await Commit(await Review(secondPeft, Action.Restore));
    Require((await Peft(secondPeft, originalPeft)).Layers[0].Id == secondPeft, "Lost reversed PEFT order.");
    var differentPeftTarget = await StorePeft(peftConfig.Replace("q_proj", "v_proj"), PeftWeights("v_proj", first: "v_proj"));
    await Reject<InvalidDataException>(() => Peft(originalPeft, differentPeftTarget), "Different PEFT targets.");
    Console.WriteLine("Passed PEFT pair ordering, locks, archive, rollback, duplicate weights, mixed formats and target restrictions.");

    foreach (var bad in new[]
    {
        (peftConfig.Replace("\"r\":1", "\"r\":2"), PeftWeights()),
        (peftConfig.Replace("q_proj", "v_proj"), PeftWeights()),
        (peftConfig.Replace("q_proj", "q_proj\",\"v_proj"), PeftWeights()),
        (peftConfig.Replace("q_proj", "../../private"), PeftWeights()),
        (peftConfig.Replace("q_proj", "q_proj\",\"q_proj"), PeftWeights()),
        (peftConfig.Replace("CAUSAL_LM", "SEQ_CLS"), PeftWeights()),
        (peftConfig[..^1] + ",\"use_rslora\":true}", PeftWeights()),
        (peftConfig[..^1] + ",\"rank_pattern\":{\"q_proj\":2}}", PeftWeights()),
        (peftConfig[..^1] + ",\"new_option\":true}", PeftWeights()),
        (peftConfig, PeftWeights(partner: "v_proj")),
        (peftConfig, PeftWeights(metadata: true))
    })
    {
        var id = await StorePeft(bad.Item1, bad.Item2);
        await Reject<InvalidDataException>(() => Review(id, Action.Export), "Unshareable PEFT payload.");
    }
    Console.WriteLine("Passed PEFT path removal, paired targets, metadata, variant refusal, stale files, re-import and lineage.");
}
finally { temp.Delete(true); }

static void Require(bool ok, string error)
{
    if (!ok) throw new InvalidDataException(error);
}

static async Task Reject<T>(Func<Task> run, string error) where T : Exception
{
    try { await run(); }
    catch (T) { return; }
    throw new Exception(error);
}

static byte[] Weights()
{
    const string header = """{"unet.q.lora.down.weight":{"dtype":"F32","shape":[1,1],"data_offsets":[0,4]},"unet.q.lora.up.weight":{"dtype":"F32","shape":[1,1],"data_offsets":[4,8]}}""";
    return TensorPair(header);
}

static byte[] MlxWeights(string partner = "q_proj", bool metadata = false)
{
    const string header = """{"q_proj.lora_a":{"dtype":"F32","shape":[1,1],"data_offsets":[0,4]},"q_proj.lora_b":{"dtype":"F32","shape":[1,1],"data_offsets":[4,8]}}""";
    var index = header.Replace("q_proj.lora_b", partner + ".lora_b");
    index = index[..^1] + (metadata ? ",\"__metadata__\":{\"note\":\"private\"}}" : ",\"__metadata__\":null}");
    return TensorPair(index);
}

static byte[] PeftWeights(string partner = "q_proj", bool metadata = false, string first = "q_proj")
{
    const string header = """{"base_model.model.layer.q_proj.lora_A.weight":{"dtype":"F32","shape":[1,1],"data_offsets":[0,4]},"base_model.model.layer.q_proj.lora_B.weight":{"dtype":"F32","shape":[1,1],"data_offsets":[4,8]},"__metadata__":{"format":"pt"}}""";
    var index = header.Replace("q_proj.lora_A", first + ".lora_A").Replace("q_proj.lora_B", partner + ".lora_B");
    return TensorPair(metadata ? index.Replace("\"format\":\"pt\"", "\"note\":\"private\"") : index);
}

static byte[] TensorPair(string header, int payloadBytes = 8)
{
    var bytes = Encoding.UTF8.GetBytes(header.PadRight((header.Length + 7) / 8 * 8));
    var payload = new byte[8 + bytes.Length + payloadBytes];
    BinaryPrimitives.WriteInt64LittleEndian(payload, bytes.Length);
    bytes.CopyTo(payload, 8);
    return payload;
}

internal sealed class TestPaths(string root) : ILocalGptApplicationPathService
{
    public LocalGptApplicationPathLayout GetLayout() => new() { UserDataRoot = root };
    public LocalGptApplicationPathLayout EnsureAndDocumentLayout() => throw new NotSupportedException();
    public string BuildKnowledgeSummary() => throw new NotSupportedException();
}
