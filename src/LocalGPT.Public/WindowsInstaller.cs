using System.IO.Compression;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;

namespace LocalGPT.PublicSite;

/// <summary>Selects the Windows installer offered for a product.</summary>
internal static class WindowsInstaller
{
    private static Machine Architecture(string name) => name switch
    {
        "setupwinx64.zip" => Machine.Amd64,
        "setupwinarm64.zip" => Machine.Arm64,
        "setupwinx86.zip" => Machine.I386,
        _ => Machine.Unknown
    };

    internal static bool IsSetup(string name) => Architecture(name) != Machine.Unknown;

    // Only the background mirror calls this. Neither a request nor an archive member chooses a disk path.
    internal static async Task<(Download Installer, FileInfo File)> PrepareAsync(
        FileInfo source, Download setup, string name, byte[] buffer, CancellationToken token)
    {
        var machine = Architecture(setup.Name);
        if (machine == Machine.Unknown || name is not ("LocalGPTInstallerConsole.exe" or "PublisherStudio.Setup.exe"))
            throw new InvalidDataException();
        await using var zip = source.OpenRead();
        if (zip.Length != setup.Bytes || !(await SHA256.HashDataAsync(zip, token)).SequenceEqual(Convert.FromHexString(setup.Sha256)))
            throw new InvalidDataException();
        zip.Position = 0;
        using var archive = new ZipArchive(zip, ZipArchiveMode.Read);
        var expected = Path.GetFileNameWithoutExtension(setup.Name) + "/" + name;
        var matches = archive.Entries.Where(x => x.FullName.Equals(expected, StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
        if (matches is not [var entry] || entry.FullName != expected || entry.Length is <= 0 or > 128 * 1024 * 1024 ||
            ((entry.ExternalAttributes >> 16) & 0xf000) is not (0 or 0x8000) ||
            (entry.ExternalAttributes & (int)(FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
            throw new InvalidDataException();

        var cached = new FileInfo(source.FullName + ".console");
        if (cached.LinkTarget is not null) throw new InvalidDataException();
        var temporary = cached.FullName + "." + Guid.NewGuid().ToString("N") + ".part";
        var reuse = cached.Exists;
        var output = reuse ? null : new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, true);
        try
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            long total = 0;
            await using (output)
            await using (var input = await entry.OpenAsync(token))
            {
                int count;
                while ((count = await input.ReadAsync(buffer, token)) != 0)
                {
                    total += count;
                    if (total > entry.Length) throw new InvalidDataException();
                    hash.AppendData(buffer, 0, count);
                    if (output != null) await output.WriteAsync(buffer.AsMemory(0, count), token);
                }
            }
            if (total != entry.Length) throw new InvalidDataException();
            var digest = hash.GetHashAndReset();
            await using (var file = File.OpenRead(reuse ? cached.FullName : temporary))
            {
                if (file.Length != total || !(await SHA256.HashDataAsync(file, token)).SequenceEqual(digest))
                    throw new InvalidDataException();
                file.Position = 0;
                using var pe = new PEReader(file);
                if (pe.PEHeaders.PEHeader is null || pe.PEHeaders.CoffHeader.Machine != machine || pe.PEHeaders.IsDll)
                    throw new InvalidDataException();
            }
            token.ThrowIfCancellationRequested();
            if (!reuse) File.Move(temporary, cached.FullName);
            cached.Refresh();
            return (new(name, "Installer console (.exe)", total, Convert.ToHexStringLower(digest), null), cached);
        }
        finally
        {
            if (!reuse) File.Delete(temporary);
        }
    }
}
