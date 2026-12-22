using System.Text.Json;
using System.Text.Json.Serialization;

namespace LocalGPT.Learning;

/// <summary>Describes a file included in a published training package.</summary>
internal sealed record TrainingFile(string Name, long Bytes, string Sha256);

internal sealed record TrainingPack(string Id, string Version, string Title, string Scenario, string Format,
    string Model, string Revision, string[] Hardware, string Author, string License, string Verification,
    int Rows, TrainingFile[] Files)
{
    internal string PathFor(TrainingFile file) => $"{Id}/{Version}/{file.Name}";
    internal bool Examples => Format == "examples";

    internal bool Matches(string model, string revision, string hardware, string scenario, string version, string format) =>
        (Model == "*" || model.Length == 0 || Model.Equals(model.Trim(), StringComparison.OrdinalIgnoreCase)) &&
        (Revision == "*" || revision.Length == 0 || Revision.Equals(revision.Trim(), StringComparison.Ordinal)) &&
        (hardware.Length == 0 || Hardware.Contains("*") || Hardware.Contains(hardware, StringComparer.OrdinalIgnoreCase)) &&
        (scenario.Length == 0 || Scenario == scenario) && (version.Length == 0 || Version == version) &&
        (format.Length == 0 || Format == format);

    internal static string[] Members(string format) => format switch
    {
        "sd-unet" or "cogvideo" or "instruct-pix2pix" => ["pytorch_lora_weights.safetensors"],
        "mlx" => ["adapter_config.json", "adapters.safetensors"],
        "peft" => ["adapter_config.json", "adapter_model.safetensors"],
        "examples" => ["examples.jsonl"],
        _ => throw new InvalidDataException("Unsupported learning format.")
    };
}

internal sealed record TrainingCatalog(int Schema, TrainingPack[] Packs)
{
    internal const int Limit = 512 * 1024;
    internal static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web)
    {
        AllowDuplicateProperties = false, PropertyNameCaseInsensitive = false, MaxDepth = 10,
        RespectRequiredConstructorParameters = true, RespectNullableAnnotations = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        NumberHandling = JsonNumberHandling.Strict
    };

    internal static TrainingCatalog Parse(byte[] data)
    {
        static bool Label(string? text) => !string.IsNullOrWhiteSpace(text) && text.Length <= 160 &&
            text == text.Trim() && text.All(c => c >= 32 && c <= 126);
        static bool Key(string? text) => text is { Length: > 0 and <= 48 } && char.IsAsciiLetterOrDigit(text[0])
            && text.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
        if (data.Length > Limit || JsonSerializer.Deserialize<TrainingCatalog>(data, Json)
            is not { Schema: 1, Packs.Length: <= 256 } catalog)
            throw new InvalidDataException("Unsupported training catalog.");

        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in catalog.Packs)
        {
            if (p is null || !Key(p.Id) || !Version.TryParse(p.Version, out var version) ||
                version.ToString() != p.Version || !keys.Add($"{p.Id}/{p.Version}") ||
                !new[] { p.Title, p.Scenario, p.Model, p.Revision, p.Author, p.License, p.Verification }.All(Label) ||
                p.Hardware is not { Length: >= 1 and <= 32 } || !p.Hardware.All(Label) ||
                (p.Hardware.Contains("*") && p.Hardware.Length != 1) ||
                (p.Examples ? p.Rows is < 2 or > 255 : p.Rows != 0 || p.Model == "*" || p.Revision.Length != 40 ||
                    !p.Revision.All(char.IsAsciiHexDigit) || p.Hardware.Contains("*")) ||
                (p.Model == "*" && p.Revision != "*") ||
                p.Files is not { Length: 1 or 2 } || p.Files.Any(f => f is null ||
                    f.Bytes < 1 || f.Bytes > (p.Examples ? 16L << 20 : 2L << 30) ||
                    f.Sha256 is not { Length: 64 } || !f.Sha256.All(char.IsAsciiHexDigit)) ||
                !p.Files.Select(f => f.Name).Order(StringComparer.Ordinal).SequenceEqual(TrainingPack.Members(p.Format)))
                throw new InvalidDataException("Invalid package metadata or file list.");
        }
        return catalog;
    }

    internal static (string Prompt, string Completion) CheckExamples(byte[] data, int count)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        using var reader = new StringReader(new System.Text.UTF8Encoding(false, true).GetString(data));
        Example? first = null;
        while (reader.ReadLine() is { } line)
        {
            if (line.Length > 65536 || JsonSerializer.Deserialize<Example>(line, Json) is not { } row ||
                string.IsNullOrWhiteSpace(row.Prompt) || string.IsNullOrWhiteSpace(row.Completion) ||
                !seen.Add(row.Prompt) || seen.Count > count)
                throw new InvalidDataException("Invalid training example.");
            first ??= row;
        }
        if (first is null || seen.Count != count) throw new InvalidDataException("Incorrect training row count.");
        return (first.Prompt, first.Completion);
    }

    private sealed record Example(string Prompt, string Completion);
}
