using LocalGPT.Services.Benchmarking;
namespace LocalGPT.Validation;

using System.Text.Json;

internal sealed class StockPreparationFixture
{
    internal static int Run(string input, string pin, string output)
    {
        try
        {
            var review = new StockFamilyPreparation().PreparePinned(Read(input), pin);
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
            if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            using (var stream = new FileStream(output, options))
            {
                stream.Write(review.Bytes);
                stream.Flush(flushToDisk: true);
            }
            Console.WriteLine($"Prepared {review.Positive} worksheet references and {review.Controls} order-conflict controls. " +
                $"Families SHA-256 {review.Sha256.ToUpperInvariant()}. No registration or dispatch.");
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

    private static byte[] Read(string path)
    {
        using var file = File.OpenRead(path);
        if (file.Length is < 1 or > StockFamilyPreparation.MaximumBytes) throw new InvalidDataException("Invalid reference input size.");
        var bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        if (file.ReadByte() != -1)
            throw new InvalidDataException("Reference input differs from its SHA-256.");
        return bytes;
    }
}
