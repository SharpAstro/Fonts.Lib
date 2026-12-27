using SharpAstro.Fonts.Outlines;
using SharpAstro.Fonts.Rendering;

namespace SharpAstro.Fonts.Tests.Rendering;

/// <summary>
/// The measure of a glyph's multi-channel field is what its bitmap says of itself, to the bit, without the pixels.
/// Whoever lays text out by the one and draws it by the other has the same text: a pixel's difference would move
/// letters when their glyphs arrive.
/// </summary>
public sealed class MtsdfMeasureTests : IDisposable
{
    private const string Type1Id = "mem:cmr10";

    private readonly ManagedFontRasterizer _rasterizer = new();

    public void Dispose() => _rasterizer.Dispose();

    public static TheoryData<string> Faces => [.. Fixtures.All, Fixtures.NotoSans];

    /// <summary>First forty glyphs spread evenly over each face, empty ones included. Then, only if fewer than twenty
    /// of those had a size and the face has outlines, the ids that have an outline are listed once and every
    /// (count / 40)th of them is compared. The faces are TrueType and CFF, whose outlines are turned round first,
    /// faces with holes in their glyph table (some subsets keep an outline for one glyph in seventy) and one with no
    /// outlines at all. The size is small and no whole number: a field's time grows with its area, and what is compared
    /// here does not.</summary>
    [Theory]
    [MemberData(nameof(Faces))]
    public void AMeasureIsWhatTheBitmapSays(string fixture)
    {
        const float size = 11.3f;
        var path = Fixtures.Path(fixture);
        var font = OpenTypeFont.LoadFromFile(path);
        var glyphs = (uint)font.NumGlyphs;
        var step = Math.Max(1u, glyphs / 40);
        var sized = 0;

        for (var sample = 0u; sample < glyphs; sample += step) Compare(sample);

        if (sized < 20 && font.HasOutlines)
        {
            // Glyph 0 is answered without reading its outline, so it does not count as one that has an outline.
            var outlined = Enumerable.Range(1, font.NumGlyphs - 1).Select(i => (uint)i)
                .Where(gid => HasOutline(font, gid)).ToArray();
            var outlinedStep = Math.Max(1, outlined.Length / 40);
            for (var i = 0; i < outlined.Length; i += outlinedStep) Compare(outlined[i]);
        }

        if (font.HasOutlines) sized.ShouldBeGreaterThan(0, "no size or place was compared");

        void Compare(uint gid)
        {
            var measured = _rasterizer.MeasureGlyphMtsdfByGid(path, size, gid);
            measured.ShouldBe(SaidBy(_rasterizer.RasterizeGlyphMtsdfByGid(path, size, gid)), $"glyph {gid}");
            if (measured.Width > 0) sized++;
        }
    }

    /// <summary>At the size and the spread text atlases use, glyphs of few strokes and of many, and a space.</summary>
    [Theory]
    [InlineData(Fixtures.DejaVuSans, "Ag ")]
    [InlineData(Fixtures.SourceSans3, "Ag ")]
    [InlineData(Fixtures.NotoSansSC, "一龍")]
    public void AMeasureIsWhatTheBitmapSays_AtAnAtlasSize(string fixture, string text)
    {
        var path = Fixtures.Path(fixture);
        var font = OpenTypeFont.LoadFromFile(path);

        foreach (var rune in text.EnumerateRunes())
        {
            var gid = font.GetGlyphId((uint)rune.Value);
            var measured = _rasterizer.MeasureGlyphMtsdfByGid(path, 64f, gid);

            measured.ShouldBe(SaidBy(_rasterizer.RasterizeGlyphMtsdfByGid(path, 64f, gid)), $"'{rune}'");
            measured.AdvanceX.ShouldBeGreaterThan(0f, "a space moves the pen too");
        }
    }

    [Theory]
    [InlineData("a")]
    [InlineData("fi")]
    [InlineData("no_such_glyph")]
    [InlineData(null)]
    public void AMeasureIsWhatTheBitmapSays_ForAType1Glyph(string? name)
    {
        _rasterizer.RegisterFontFromMemory(Type1Id, File.ReadAllBytes(Fixtures.Path("cmr10.pfb"))).ShouldBeTrue();

        _rasterizer.MeasureGlyphMtsdfByType1Name(Type1Id, 64f, name)
            .ShouldBe(SaidBy(_rasterizer.RasterizeGlyphMtsdfByType1Name(Type1Id, 64f, name)));
    }

    /// <summary>At this size the bitmap would take some terabytes, so an answer at all means that no pixel was
    /// computed for it. Each of the three ways to measure is asked.</summary>
    [Fact]
    public void AMeasureComputesNoPixel()
    {
        const float size = 1_000_000f;
        var path = Fixtures.Path(Fixtures.DejaVuSans);
        var font = OpenTypeFont.LoadFromFile(path);
        var gid = font.GetGlyphId('g');
        _rasterizer.RegisterFontFromMemory(Type1Id, File.ReadAllBytes(Fixtures.Path("cmr10.pfb"))).ShouldBeTrue();

        var extent = font.MeasureMtsdf(gid, size);
        var byGid = _rasterizer.MeasureGlyphMtsdfByGid(path, size, gid);
        var byName = _rasterizer.MeasureGlyphMtsdfByType1Name(Type1Id, size, "g");

        extent.Width.ShouldBeInRange(400_000, 700_000);
        extent.Height.ShouldBeInRange(700_000, 900_000);
        (byGid.Width, byGid.Height).ShouldBe((extent.Width, extent.Height));
        byName.Width.ShouldBeInRange(300_000, 700_000);
        byName.Height.ShouldBeInRange(500_000, 900_000);
    }

    private static bool HasOutline(OpenTypeFont font, uint gid)
    {
        if (!font.HasOutlines) return false;
        var sink = new ContourSeen();
        font.DrawGlyph(gid, sink);
        return sink.Seen;
    }

    private sealed class ContourSeen : IGlyphSink
    {
        public bool Seen { get; private set; }

        public void MoveTo(float x, float y) => Seen = true;
        public void LineTo(float x, float y) { }
        public void QuadTo(float cx, float cy, float x, float y) { }
        public void CubicTo(float c1x, float c1y, float c2x, float c2y, float x, float y) { }
        public void Close() { }
    }

    private static MtsdfGlyphMetrics SaidBy(MtsdfGlyphBitmap bitmap) => new(
        bitmap.Width, bitmap.Height, bitmap.BearingX, bitmap.BearingY, bitmap.AdvanceX, bitmap.Spread);
}
