using LocalGPT.BusinessObjects;
using LocalGPT.Services;

internal static class SyntheticPeftExchange
{
    // Test-PeftAdapter.ps1 supplies a fresh, generated CPU fixture and checks the recipient's output.
    internal static async Task RoundTripAsync(string root)
    {
        if (!Guid.TryParseExact(Path.GetFileName(root), "N", out _) ||
            new FileInfo(Path.Combine(root, "base", "model.safetensors")).Length > 65536 ||
            new FileInfo(Path.Combine(root, "original", "adapter_model.safetensors")).Length > 65536 ||
            Path.Exists(Path.Combine(root, "LearningExchange")) || Path.Exists(Path.Combine(root, "recipient")))
            throw new InvalidDataException("A fresh synthetic PEFT fixture is required.");

        var model = new LocalAiModelInstallation
        {
            ModelId = SyntheticMlxExchange.ModelId, Revision = SyntheticMlxExchange.Revision,
            InstallationId = "peft-source", LocalPath = Path.Combine(root, "base")
        };
        var library = new LearningExchange(new TestPaths(root));
        library.Prepare();
        var inbox = Directory.CreateDirectory(Path.Combine(root, "LearningExchange", "incoming", "demo"));
        foreach (var name in new[] { "adapter_config.json", "adapter_model.safetensors" })
            File.Copy(Path.Combine(root, "original", name), Path.Combine(inbox.FullName, name));
        var input = await library.PreviewAsync(model, "demo", LearningExchange.Operation.Import,
            new("peft", "Fixture", "test-only", "generated numbers"), default);
        await library.CommitAsync(model, input, true, false, default);
        var export = await library.PreviewAsync(model, input.Id, LearningExchange.Operation.Export, null, default);
        var id = export.ChildId ?? throw new InvalidDataException("Expected private PEFT training settings.");
        await library.CommitAsync(model, export, true, false, default);

        var destination = Directory.CreateDirectory(Path.Combine(root, "recipient")).FullName;
        var recipient = new LearningExchange(new TestPaths(destination));
        recipient.Prepare();
        var copy = Directory.CreateDirectory(Path.Combine(destination, "LearningExchange", "incoming", "copy"));
        foreach (var file in Directory.GetFiles(Path.Combine(root, "LearningExchange", "outgoing", id)))
            File.Copy(file, Path.Combine(copy.FullName, Path.GetFileName(file)));
        var relocated = Directory.CreateDirectory(Path.Combine(destination, "base"));
        foreach (var file in Directory.GetFiles(model.LocalPath))
            File.Copy(file, Path.Combine(relocated.FullName, Path.GetFileName(file)));
        model.LocalPath = relocated.FullName;
        model.InstallationId = "peft-recipient";
        var received = await recipient.PreviewAsync(model, "copy", LearningExchange.Operation.Import, null, default);
        if (received.Id != id || received.Package.Schema != 2 || received.Package.Source.Parent != input.Id)
            throw new InvalidDataException("PEFT recipient package identity changed.");
        await recipient.CommitAsync(model, received, true, false, default);
        if ((await recipient.PreviewAsync(model, id, LearningExchange.Operation.Export, null, default)).ChildId is not null)
            throw new InvalidDataException("Re-export changed the portable PEFT identity.");
    }
}
