using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using SharpAstro.Fonts.IO;
using SharpAstro.Fonts.Rendering;

namespace SharpAstro.Fonts.Tests;

/// <summary>
/// <see cref="OpenTypeFont.LoadShared"/>: one face for one file and index. Every test works on a copy of its own, so
/// no other test has loaded it first.
/// </summary>
public sealed class SharedFontFaceTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("shared-faces-").FullName;

    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch (IOException)
        {
            // A mapped file is deleted by name where the file system can; the temp folder is not worth failing for.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    [Fact]
    public void ManyCallers_GetOneObject()
    {
        var path = Copy(Fixtures.DejaVuSans);
        var faces = new OpenTypeFont[64];

        Parallel.For(0, faces.Length, i => faces[i] = OpenTypeFont.LoadShared(path));

        faces.ShouldAllBe(f => ReferenceEquals(f, faces[0]));
    }

    [Fact]
    public void TheFacesOfACollection_AreTwoObjectsOnOneMapping()
    {
        var dejavu = File.ReadAllBytes(Fixtures.Path(Fixtures.DejaVuSans));
        var path = Path.Combine(_directory, "two.ttc");
        File.WriteAllBytes(path, SyntheticTtc.Build(1, [dejavu, dejavu]));

        var first = OpenTypeFont.LoadShared(path, 0);
        var second = OpenTypeFont.LoadShared(path, 1);

        second.ShouldNotBeSameAs(first);
        // The same table of the two faces lies as far apart in memory as in the file: one buffer.
        first.TryGetTable(new Tag("head"), out var firstHead).ShouldBeTrue();
        second.TryGetTable(new Tag("head"), out var secondHead).ShouldBeTrue();
        var apart = Unsafe.ByteOffset(ref MemoryMarshal.GetReference(firstHead.Span),
            ref MemoryMarshal.GetReference(secondHead.Span));
        ((long)apart).ShouldBe(RecordOffset(second) - RecordOffset(first));

        static long RecordOffset(OpenTypeFont font)
            => font.Directory.TryGet(new Tag("head"), out var record) ? record.Offset : -1;
    }

    [Fact]
    public void AFaceId_AndItsPathWithTheIndex_AreOneObject()
    {
        var dejavu = File.ReadAllBytes(Fixtures.Path(Fixtures.DejaVuSans));
        var path = Path.Combine(_directory, "byid.ttc");
        File.WriteAllBytes(path, SyntheticTtc.Build(1, [dejavu, dejavu]));

        OpenTypeFont.LoadSharedById(FontFaceId.Create(path, 1)).ShouldBeSameAs(OpenTypeFont.LoadShared(path, 1));
        OpenTypeFont.LoadSharedById(path).ShouldBeSameAs(OpenTypeFont.LoadShared(path, 0));
    }

    [Fact]
    public void AFileWhoseNameEndsLikeAFaceId_IsThatFile()
    {
        var path = Path.Combine(_directory, "font#2");
        File.Copy(Fixtures.Path(Fixtures.DejaVuSans), path);

        OpenTypeFont.LoadSharedById(path).ShouldBeSameAs(OpenTypeFont.LoadShared(path));
    }

    [Fact]
    public void AReplacedFile_IsANewFace_AndTheOldOneStillDraws()
    {
        var path = Copy(Fixtures.DejaVuSans);
        var bytes = File.ReadAllBytes(path);
        var written = File.GetLastWriteTimeUtc(path);
        var old = OpenTypeFont.LoadShared(path);

        File.Delete(path);
        File.WriteAllBytes(path, bytes);
        File.SetLastWriteTimeUtc(path, written.AddHours(1));
        var replaced = OpenTypeFont.LoadShared(path);

        replaced.ShouldNotBeSameAs(old);
        old.RenderGlyph(old.GetGlyphId('A'), 32f).Width.ShouldBeGreaterThan(0);
    }

    [Fact]
    public void AFaceNobodyHolds_IsCollected()
    {
        var path = Copy(Fixtures.DejaVuSans);
        var face = LoadAndDrop(path);

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        face.TryGetTarget(out _).ShouldBeFalse();
        OpenTypeFont.LoadShared(path).NumGlyphs.ShouldBeGreaterThan((ushort)0);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference<OpenTypeFont> LoadAndDrop(string path) => new(OpenTypeFont.LoadShared(path));

    [Fact]
    public void AMissingFile_ThrowsAsLoadFromFileDoes()
    {
        ThrowsAsLoadFromFile(Path.Combine(_directory, "none.ttf"));
        ThrowsAsLoadFromFile(Path.Combine(_directory, "no", "folder.ttf"));
        ThrowsAsLoadFromFile(_directory);
        ThrowsAsLoadFromFile("");
    }

    [Fact]
    public void ABrokenFile_ThrowsAsLoadFromFileDoes_AndLoadsOnceRepaired()
    {
        var path = Path.Combine(_directory, "broken.ttf");
        File.WriteAllBytes(path, new byte[100]);
        ThrowsAsLoadFromFile(path);
        ThrowsAsLoadFromFile(path); // the failure was not remembered, and is the same again

        // Replaced by a new file, as a font is.
        File.Delete(path);
        File.Copy(Fixtures.Path(Fixtures.DejaVuSans), path);

        OpenTypeFont.LoadShared(path).NumGlyphs.ShouldBeGreaterThan((ushort)0);
    }

    [Fact]
    public void AFaceIndexThatIsNotThere_ThrowsAsLoadFromFileDoes()
    {
        var path = Copy(Fixtures.DejaVuSans);

        Should.Throw<ArgumentOutOfRangeException>(() => OpenTypeFont.LoadShared(path, 1));
        OpenTypeFont.LoadShared(path).NumGlyphs.ShouldBeGreaterThan((ushort)0);
    }

    [Fact]
    public void ALargeFace_CostsAFractionOfItsFile_AndASecondCallerNextToNothing()
    {
        var path = Copy(Fixtures.NotoSansSC);
        var length = new FileInfo(path).Length;
        // What is set up once in a process is not what a face costs.
        OpenTypeFont.LoadShared(Copy(Fixtures.SourceSans3)).RenderGlyph(1, 32f);

        var before = GC.GetAllocatedBytesForCurrentThread();
        var font = OpenTypeFont.LoadShared(path);
        font.RenderGlyph(font.GetGlyphId(0x4E2D), 32f).Width.ShouldBeGreaterThan(0);
        var first = GC.GetAllocatedBytesForCurrentThread() - before;

        before = GC.GetAllocatedBytesForCurrentThread();
        var again = OpenTypeFont.LoadShared(path);
        var second = GC.GetAllocatedBytesForCurrentThread() - before;

        again.ShouldBeSameAs(font);
        first.ShouldBeLessThan(length / 4);
        second.ShouldBeLessThan(4096);
    }

    private string Copy(string fixture)
    {
        var path = Path.Combine(_directory, Guid.NewGuid().ToString("N") + Path.GetExtension(fixture));
        File.Copy(Fixtures.Path(fixture), path);
        return path;
    }

    private static void ThrowsAsLoadFromFile(string path)
    {
        var expected = Record.Exception(() => OpenTypeFont.LoadFromFile(path)).ShouldNotBeNull();
        var actual = Record.Exception(() => OpenTypeFont.LoadShared(path)).ShouldNotBeNull();
        actual.GetType().ShouldBe(expected.GetType(), path);
    }
}
