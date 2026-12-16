using System.Collections.Immutable;
using System.IO.Compression;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

// A PE header with a data section only. The site never executes a downloaded file.
internal sealed class ConsoleFixture() : PEBuilder(
    new PEHeaderBuilder(machine: Machine.Amd64, imageCharacteristics: Characteristics.ExecutableImage), null)
{
    protected override ImmutableArray<Section> CreateSections() =>
        [new Section(".data", SectionCharacteristics.ContainsInitializedData | SectionCharacteristics.MemRead)];

    protected override BlobBuilder SerializeSection(string name, SectionLocation location)
    {
        var section = new BlobBuilder();
        section.WriteInt32(42);
        return section;
    }

    protected override PEDirectoriesBuilder GetDirectories() => new();

    internal static byte[] Build()
    {
        var bytes = new BlobBuilder();
        new ConsoleFixture().Serialize(bytes);
        return bytes.ToArray();
    }

    internal static byte[] Zip(byte[] console)
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            zip.CreateEntry("setupwinx64/Install.cmd");
            using var stream = zip.CreateEntry("setupwinx64/LocalGPTInstallerConsole.exe").Open();
            stream.Write(console);
        }
        return buffer.ToArray();
    }
}
