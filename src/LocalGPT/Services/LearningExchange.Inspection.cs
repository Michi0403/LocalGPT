using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace LocalGPT.Services;

public sealed partial class LearningExchange
{
    private async Task<byte[]> ReadLimitedAsync(string path, int maximum, CancellationToken token)
    {
        await using var stream = File.OpenRead(path);
        if (stream.Length <= 0 || stream.Length > maximum) throw new InvalidDataException("Invalid package member size.");
        var bytes = new byte[stream.Length];
        await stream.ReadExactlyAsync(bytes, token);
        return bytes;
    }

    private async Task<Part> InspectFileAsync(string path, string format, CancellationToken token)
    {
        var name = Path.GetFileName(path);
        if (name.EndsWith(".safetensors", StringComparison.Ordinal))
        {
            await using var stream = File.OpenRead(path);
            if (stream.Length is < 12 or > 536870912) throw new InvalidDataException("Invalid adapter file size.");
            var prefix = new byte[8];
            await stream.ReadExactlyAsync(prefix, token);
            var length = BinaryPrimitives.ReadInt64LittleEndian(prefix);
            if (length is < 2 or > 4194304 || length >= stream.Length - 8)
                throw new InvalidDataException("Invalid safetensors header length.");
            var header = new byte[length];
            await stream.ReadExactlyAsync(header, token);
            InspectTensors(header, stream.Length - length - 8, format);
            stream.Position = 0;
            return new(name, stream.Length, Convert.ToHexString(await SHA256.HashDataAsync(stream, token)));
        }

        var bytes = await ReadLimitedAsync(path, format == "examples" ? 16 * 1024 * 1024 : 65536, token);
        if (format == "examples")
        {
            var count = 0;
            using var reader = new StringReader(new UTF8Encoding(false, true).GetString(bytes));
            while (reader.ReadLine() is { } line)
            {
                token.ThrowIfCancellationRequested();
                if (line.Length > 65536 || ++count > 10000) throw new InvalidDataException("Training examples exceed limits.");
                var record = JsonSerializer.Deserialize<Dictionary<string, string>>(line, json);
                if (record is not { Count: 2 } || string.IsNullOrWhiteSpace(record.GetValueOrDefault("prompt")) ||
                    string.IsNullOrWhiteSpace(record.GetValueOrDefault("completion")))
                    throw new InvalidDataException("Use only prompt and completion strings.");
            }
            if (count == 0) throw new InvalidDataException("Supply at least one example.");
        }
        else
        {
            var config = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(bytes, json);
            if (config is not { Count: > 0 } || config.ContainsKey("auto_map") ||
                format == "peft" && (!config.TryGetValue("peft_type", out var type) || type.GetString() != "LORA"))
                throw new InvalidDataException("Expected a portable adapter configuration.");
        }
        return new(name, bytes.LongLength, Convert.ToHexString(SHA256.HashData(bytes)));
    }

    private sealed record Tensor(string Dtype, int[] Shape,
        [property: System.Text.Json.Serialization.JsonPropertyName("data_offsets")] long[] Offsets);

    private void InspectTensors(byte[] header, long size, string format)
    {
        var tensors = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(header, json)
            ?? throw new InvalidDataException("Missing tensor index.");
        if (tensors.Remove("__metadata__", out var metadata) &&
            (metadata.ValueKind != JsonValueKind.Object || metadata.EnumerateObject().Any(e => e.Value.ValueKind != JsonValueKind.String)))
            throw new InvalidDataException("Invalid adapter metadata.");
        if (tensors.Count is < 2 or > 16384) throw new InvalidDataException("Unexpected tensor count.");
        var ranges = new List<(long Start, long End)>();
        foreach (var (name, value) in tensors)
        {
            var t = value.Deserialize<Tensor>(json);
            if (t is not { Dtype: "F32" or "F16" or "BF16", Shape: { Length: 2 }, Offsets: { Length: 2 } } ||
                t.Shape.Any(n => n is < 1 or > 262144) || t.Shape.Min() > 1024 || name.Length > 512 ||
                !name.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '.') ||
                !name.Contains("lora", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Expected floating-point LoRA matrices.");
            if (format == "sd-unet")
            {
                var down = name.EndsWith(".lora.down.weight", StringComparison.Ordinal);
                var up = name.EndsWith(".lora.up.weight", StringComparison.Ordinal);
                var partner = down ? name.Replace(".lora.down.weight", ".lora.up.weight", StringComparison.Ordinal)
                    : name.Replace(".lora.up.weight", ".lora.down.weight", StringComparison.Ordinal);
                if (!name.StartsWith("unet.", StringComparison.Ordinal) || (!down && !up) ||
                    !tensors.ContainsKey(partner) || t.Shape[down ? 0 : 1] > 256)
                    throw new InvalidDataException("Expected matching Stable Diffusion UNet pairs.");
            }
            var length = (long)t.Shape[0] * t.Shape[1] * (t.Dtype == "F32" ? 4 : 2);
            if (t.Offsets[0] < 0 || t.Offsets[1] > size || t.Offsets[1] - t.Offsets[0] != length)
                throw new InvalidDataException("Invalid tensor byte range.");
            ranges.Add((t.Offsets[0], t.Offsets[1]));
        }
        long position = 0;
        foreach (var range in ranges.OrderBy(r => r.Start))
        {
            if (range.Start != position) throw new InvalidDataException("Overlapping or missing adapter bytes.");
            position = range.End;
        }
        if (position != size) throw new InvalidDataException("Unexpected trailing adapter bytes.");
    }
}
