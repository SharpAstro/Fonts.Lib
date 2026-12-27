using System.Runtime.InteropServices;
using SharpAstro.Fonts.IO;

namespace SharpAstro.Fonts.Tests;

/// <summary>A mapped font file is the file, byte for byte, and what must not be mapped is read.</summary>
public class MappedFontFileTests
{
    [Fact]
    public void EveryFixture_IsMappedAsItsFileReads()
    {
        var directory = Path.GetDirectoryName(Fixtures.Path(Fixtures.DejaVuSans))!;
        var files = Directory.GetFiles(directory, "*", SearchOption.AllDirectories);
        files.Length.ShouldBeGreaterThan(20);

        foreach (var file in files)
        {
            var read = File.ReadAllBytes(file);
            var opened = MappedFontFile.Open(file);

            // The file's length, not a whole page.
            opened.Length.ShouldBe(read.Length, file);
            opened.Span.SequenceEqual(read).ShouldBeTrue(file);
            // Mapped, not an array: this build's output is on a local drive.
            MemoryMarshal.TryGetArray(opened, out _).ShouldBeFalse(file);
        }
    }

    [Fact]
    public void AnEmptyFile_IsRead()
    {
        var file = Path.GetTempFileName();
        try
        {
            MappedFontFile.Open(file).IsEmpty.ShouldBeTrue();
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void AMissingFile_ThrowsAsReadingItDoes()
        => Should.Throw<FileNotFoundException>(() => MappedFontFile.Open(
            Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".ttf")));

    [Theory]
    [InlineData(DriveType.Fixed, true)]
    [InlineData(DriveType.Ram, true)]
    [InlineData(DriveType.Network, false)]
    [InlineData(DriveType.Removable, false)]
    [InlineData(DriveType.CDRom, false)]
    [InlineData(DriveType.Unknown, false)]
    [InlineData(DriveType.NoRootDirectory, false)]
    public void TheDriveDecidesWhetherAFileIsMapped(DriveType drive, bool mapped)
        => MappedFontFile.MayMap("/fonts/a.ttf", _ => drive).ShouldBe(mapped);

    [Theory]
    [InlineData(@"\\server\share\a.ttf")]
    [InlineData("//server/share/a.ttf")]
    public void AUncPath_IsNotMapped(string path)
        => MappedFontFile.MayMap(path, _ => DriveType.Fixed).ShouldBeFalse();

    [Fact]
    public void ADriveThatCannotBeAsked_IsNotMapped()
        => MappedFontFile.MayMap("/fonts/a.ttf", _ => throw new IOException()).ShouldBeFalse();
}
