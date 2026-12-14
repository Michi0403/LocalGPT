using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Services;

// Write the portable package with the same sources exercised by the cross-platform tests.
// GraftMlx reads it through the compiled application's public training API.
public sealed class SyntheticMlxExchange(string scratch)
{
    public const string ModelId = "test/seeded-qwen2";
    public const string InstallationId = "synthetic-only";
    public static string Revision => new('a', 40);

    private readonly LocalAiModelInstallation model = new()
    {
        ModelId = ModelId, InstallationId = InstallationId, Revision = Revision, LocalPath = Path.Combine(scratch, "base")
    };

    public async Task<string> ImportAsync()
    {
        var area = Path.Combine(scratch, "LearningExchange");
        if (Directory.Exists(area) || File.Exists(area))
            throw new InvalidOperationException("Use a fresh synthetic checkpoint directory.");
        var library = new LearningExchange(new TestPaths(scratch));
        library.Prepare();
        var source = Directory.CreateDirectory(Path.Combine(area, "incoming", "demo"));
        var rows = new ModelTrainingExample[] { new("1", "r"), new("2", "gb"), new("3", "b"), new("4", "r") };
        File.WriteAllLines(Path.Combine(source.FullName, "examples.jsonl"), rows.Select(row => JsonSerializer.Serialize(row)));
        var preview = await library.PreviewAsync(model, "demo", LearningExchange.Operation.Import,
            new("examples", "Fixture", "test-only", "generated numeric rows"), default);
        await library.CommitAsync(model, preview, confirmed: true, consentExamples: true, default);
        await library.CreateReviewTemplateAsync(model, preview.Id, default);
        File.WriteAllText(Path.Combine(area, "reviews", preview.Id + ".json"), JsonSerializer.Serialize(new
        {
            schema = 1, packageId = preview.Id,
            trainingFamilies = new[] { "dev-1", "dev-2", "dev-3", "dev-4" },
            evaluation = new[]
            {
                new { family = "held-1", prompt = "5", completion = "r" },
                new { family = "held-2", prompt = "67", completion = "gbr" }
            }
        }));
        return preview.Id;
    }

    public async Task<string> ImportSecondAsync(string folder, string format = "mlx")
    {
        var weights = format switch
        {
            "peft" => "adapter_model.safetensors",
            "mlx" => "adapters.safetensors",
            _ => throw new InvalidDataException("Expected a text adapter.")
        };
        var source = new DirectoryInfo(folder);
        if (!source.Exists || source.LinkTarget is not null || source.Name.Length != 64 || !source.Name.All(char.IsAsciiHexDigitUpper))
            throw new InvalidDataException("Expected a second generated recipient package.");
        var inbox = Directory.CreateDirectory(Path.Combine(scratch, "LearningExchange", "incoming", "second"));
        foreach (var name in new[] { "manifest.json", "adapter_config.json", weights })
        {
            var part = new FileInfo(Path.Combine(source.FullName, name));
            if (part.LinkTarget is not null || part.Length > 65536) throw new InvalidDataException("Expected a tiny fixture.");
            part.CopyTo(Path.Combine(inbox.FullName, name));
        }
        var library = new LearningExchange(new TestPaths(scratch));
        var review = await library.PreviewAsync(model, "second", LearningExchange.Operation.Import, null, default);
        if (review.Id != source.Name || review.Package is not { Schema: 2, Source.License: "test-only" } ||
            review.Package.Source.Format != format)
            throw new InvalidDataException("Unexpected text fixture.");
        await library.CommitAsync(model, review, true, false, default);
        return review.Id;
    }

    public async Task SetArchivedAsync(string id, bool archived)
    {
        var library = new LearningExchange(new TestPaths(scratch));
        var action = archived ? LearningExchange.Operation.Archive : LearningExchange.Operation.Restore;
        var change = await library.PreviewAsync(model, id, action, null, default);
        await library.CommitAsync(model, change, confirmed: true, consentExamples: true, default);
    }

    public async Task RoundTripAsync(string attempt)
    {
        var source = new LearningExchange(new TestPaths(scratch));
        var input = Directory.CreateDirectory(Path.Combine(scratch, "LearningExchange", "incoming", "result"));
        foreach (var name in new[] { "adapter_config.json", "adapters.safetensors" })
            File.Copy(Path.Combine(attempt, "output", "adapter", name), Path.Combine(input.FullName, name));
        var imported = await source.PreviewAsync(model, "result", LearningExchange.Operation.Import,
            new("mlx", "Fixture", "test-only", "synthetic local training"), default);
        await source.CommitAsync(model, imported, true, false, default);
        var export = await source.PreviewAsync(model, imported.Id, LearningExchange.Operation.Export, null, default);
        var id = export.ChildId ?? throw new InvalidDataException("Expected private MLX training settings.");
        await source.CommitAsync(model, export, true, false, default);
        var target = Path.Combine(scratch, "recipient");
        var recipient = new LearningExchange(new TestPaths(target));
        recipient.Prepare();
        var inbox = Directory.CreateDirectory(Path.Combine(target, "LearningExchange", "incoming", "copy"));
        foreach (var path in Directory.GetFiles(Path.Combine(scratch, "LearningExchange", "outgoing", id)))
            File.Copy(path, Path.Combine(inbox.FullName, Path.GetFileName(path)));
        var recipientBase = Directory.CreateDirectory(Path.Combine(target, "base")).FullName;
        var destination = new LocalAiModelInstallation
        {
            ModelId = ModelId, InstallationId = "recipient-only", Revision = Revision, LocalPath = recipientBase
        };
        foreach (var name in new[] { "config.json", "model.safetensors", "tokenizer.json", "tokenizer_config.json", "chat_template.jinja" })
            File.Copy(Path.Combine(model.LocalPath, name), Path.Combine(recipientBase, name));
        var copy = await recipient.PreviewAsync(destination, "copy", LearningExchange.Operation.Import, null, default);
        if (copy.Package.Schema != 2 || copy.Id != id || copy.Package.Source.Parent != imported.Id)
            throw new InvalidDataException("Portable adapter lineage mismatch.");
        var template = Path.Combine(recipientBase, "chat_template.jinja");
        var before = File.ReadAllBytes(template);
        File.WriteAllBytes(template, [(byte)'1', .. before]);
        var rejected = false;
        try { await recipient.CommitAsync(destination, copy, true, false, default); }
        catch (InvalidDataException) { rejected = true; }
        if (!rejected || Directory.EnumerateDirectories(Path.Combine(target, "LearningExchange", "library")).Any())
            throw new InvalidDataException("Recipient accepted a changed chat template.");
        File.WriteAllBytes(template, before);
        await recipient.CommitAsync(destination, copy, true, false, default);
    }
}
