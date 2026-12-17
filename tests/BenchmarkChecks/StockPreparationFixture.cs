using LocalGPT.Services.Benchmarking;
namespace LocalGPT.Validation;

using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using LocalGPT.BusinessObjects;

internal sealed class StockPreparationFixture
{
    internal static int Run(string input, string pin, string output)
    {
        try
        {
            var json = new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase, AllowDuplicateProperties = false,
                RespectRequiredConstructorParameters = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
            };
            var plan = JsonSerializer.Deserialize<StockFamilyPreparation.Plan>(Read(input, pin), json);
            if (plan is null) throw new InvalidDataException("Missing private plan.");
            var check = new StockFamilyPreparation();
            var families = check.Prepare(plan);
            var bytes = JsonSerializer.SerializeToUtf8Bytes(families, json);
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
            if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            using (var stream = new FileStream(output, options))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }
            var controls = families.Count(f => f.NegativeControl);
            Console.WriteLine($"Prepared {families.Length - controls} worksheet references and {controls} order-conflict controls. " +
                $"Families SHA-256 {Digest(bytes)}. No registration or dispatch.");
            return 0;
        }
        catch (InvalidDataException ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 2;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or JsonException or NotSupportedException)
        {
            Console.Error.WriteLine("Could not read the pinned inputs or create a new output file. Private details omitted.");
            return 2;
        }
    }

    private static byte[] Read(string path, string pin)
    {
        using var file = File.OpenRead(path);
        if (file.Length is < 1 or > 16 * 1024 * 1024) throw new InvalidDataException("Invalid reference input size.");
        var bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        if (file.ReadByte() != -1 || !Digest(bytes).Equals(pin, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Reference input differs from its SHA-256.");
        return bytes;
    }

    private static string Digest(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
}
