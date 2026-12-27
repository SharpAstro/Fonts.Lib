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

    /// <summary>Forty glyphs spread over each face: TrueType and CFF, whose outlines are turned round first, faces
    /// with holes in their glyph table and one with no outlines at all. The size is small and no whole number: a
    /// field's time grows with its area, and what is compared here does not.</summary>
    [Theory]
    [MemberData(nameof(Faces))]
    public void AMeasureIsWhatTheBitmapSays(string fixture)
    {
        const float size = 11.3f;
        var path = Fixtures.Path(fixture);
        var glyphs = (uint)OpenTypeFont.LoadFromFile(path).NumGlyphs;
        var step = Math.Max(1u, glyphs / 40);

        for (var gid = 0u; gid < glyphs; gid += step)
            _rasterizer.MeasureGlyphMtsdfByGid(path, size, gid)
                .ShouldBe(SaidBy(_rasterizer.RasterizeGlyphMtsdfByGid(path, size, gid)), $"glyph {gid}");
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
    /// computed for it.</summary>
    [Fact]
    public void AMeasureComputesNoPixel()
    {
        var font = OpenTypeFont.LoadFromFile(Fixtures.Path(Fixtures.DejaVuSans));

        var extent = font.MeasureMtsdf(font.GetGlyphId('g'), pixelsPerEm: 1_000_000f);

        extent.Width.ShouldBeInRange(400_000, 700_000);
        extent.Height.ShouldBeInRange(700_000, 900_000);
    }

    private static MtsdfGlyphMetrics SaidBy(MtsdfGlyphBitmap bitmap) => new(
        bitmap.Width, bitmap.Height, bitmap.BearingX, bitmap.BearingY, bitmap.AdvanceX, bitmap.Spread);
}
