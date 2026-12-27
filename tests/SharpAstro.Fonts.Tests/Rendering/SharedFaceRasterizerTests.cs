using System.Text;
using SharpAstro.Fonts.Rendering;
using Shouldly;

namespace SharpAstro.Fonts.Tests.Rendering;

/// <summary>
/// <see cref="ManagedFontRasterizer"/> draws a font file from the face of the process
/// (<see cref="OpenTypeFont.LoadShared"/>), and a memory font from its own.
/// </summary>
public sealed class SharedFaceRasterizerTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("shared-face-rasterizer-").FullName;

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
    public void TwoRasterizersAndALoadSharedCaller_HoldOneFace()
    {
        var path = Copy(Fixtures.DejaVuSans);
        using var first = new ManagedFontRasterizer();
        using var second = new ManagedFontRasterizer();

        first.TryGetOpenTypeFont(path, out var one).ShouldBeTrue();
        second.RasterizeGlyph(path, 16f, new Rune('A')).Width.ShouldBeGreaterThan(0);
        second.TryGetOpenTypeFont(path, out var two).ShouldBeTrue();

        two.ShouldBeSameAs(one);
        OpenTypeFont.LoadShared(path).ShouldBeSameAs(one);
    }

    [Fact]
    public void ADisposedRasterizer_LeavesTheOtherDrawing()
    {
        var path = Copy(Fixtures.DejaVuSans);
        using var first = new ManagedFontRasterizer();
        using var second = new ManagedFontRasterizer();
        var before = first.RasterizeGlyph(path, 16f, new Rune('g'));
        second.RasterizeGlyph(path, 16f, new Rune('g'));

        first.Dispose();

        second.RasterizeGlyph(path, 16f, new Rune('g')).Rgba.ShouldBe(before.Rgba);
    }

    [Fact]
    public void AMemoryFont_IsNotShared()
    {
        var bytes = File.ReadAllBytes(Fixtures.Path(Fixtures.DejaVuSans));
        using var first = new ManagedFontRasterizer();
        using var second = new ManagedFontRasterizer();
        first.RegisterFontFromMemory("mem:font", bytes).ShouldBeTrue();
        second.RegisterFontFromMemory("mem:font", bytes).ShouldBeTrue();

        first.TryGetOpenTypeFont("mem:font", out var one).ShouldBeTrue();
        second.TryGetOpenTypeFont("mem:font", out var two).ShouldBeTrue();

        two.ShouldNotBeSameAs(one);
    }

    [Theory]
    [InlineData(Fixtures.DejaVuSans, "Ag@é4", false)]
    [InlineData(Fixtures.SourceSans3, "Ag@é4", false)]
    [InlineData(Fixtures.Noto_COLRv1, "😀❤🎉🌍🔋", true)]
    [InlineData(Fixtures.NotoColorEmoji, "😀❤🎉🌍🔋", true)]
    public void AFileDraws_AsItsBytesDo(string fixture, string characters, bool colored)
    {
        var path = Fixtures.Path(fixture);
        using var rasterizer = new ManagedFontRasterizer();
        rasterizer.RegisterFontFromMemory("mem:font", File.ReadAllBytes(path)).ShouldBeTrue();

        foreach (var character in characters.EnumerateRunes())
        {
            var mapped = rasterizer.RasterizeGlyph(path, 20f, character);
            var read = rasterizer.RasterizeGlyph("mem:font", 20f, character);
            var what = $"{fixture} U+{character.Value:X4}";

            read.Width.ShouldBeGreaterThan(0, what);
            read.IsColored.ShouldBe(colored, what);
            (mapped.Width, mapped.Height, mapped.BearingX, mapped.BearingY, mapped.AdvanceX, mapped.IsColored)
                .ShouldBe((read.Width, read.Height, read.BearingX, read.BearingY, read.AdvanceX, read.IsColored), what);
            mapped.Rgba.AsSpan().SequenceEqual(read.Rgba).ShouldBeTrue(what);
        }
    }

    [Fact]
    public void ALookupAndADrawingThroughTwoObjects_CostAFractionOfTheFile()
    {
        var path = Copy(Fixtures.NotoSansSC);
        var length = new FileInfo(path).Length;
        // What is set up once in a process is not what a face costs.
        using (var warmUp = new ManagedFontRasterizer())
            warmUp.RasterizeGlyph(Copy(Fixtures.SourceSans3), 32f, new Rune('A'));

        var before = GC.GetAllocatedBytesForCurrentThread();
        var gid = OpenTypeFont.LoadShared(path).GetGlyphId(0x4E2D);
        using var rasterizer = new ManagedFontRasterizer();
        var bitmap = rasterizer.RasterizeGlyph(path, 32f, new Rune(0x4E2D));
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        gid.ShouldBeGreaterThan(0u);
        bitmap.Width.ShouldBeGreaterThan(0);
        allocated.ShouldBeLessThan(length / 4);
    }

    private string Copy(string fixture)
    {
        var path = Path.Combine(_directory, Guid.NewGuid().ToString("N") + Path.GetExtension(fixture));
        File.Copy(Fixtures.Path(fixture), path);
        return path;
    }
}
