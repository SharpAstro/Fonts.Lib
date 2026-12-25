using System.Text;
using SharpAstro.Fonts.Rendering;

namespace SharpAstro.Fonts.Tests.Rendering;

/// <summary>
/// <see cref="GlyphTint"/>, a colour glyph redrawn in a palette of one hue (pilot's night view, SharpAstro/.github#33): a COLR and a CBDT glyph come
/// out in the tint's colours only, keep their own alpha, and span both colours; a glyph that is not a colour glyph and a flat one are what they
/// should be; and the result is kept per glyph bitmap and tint.
/// </summary>
public sealed class GlyphTintTests
{
    // pilot's night: reds only.
    private static readonly GlyphTint Night = new(new RGBAColor32(0x40, 0x00, 0x00), new RGBAColor32(0xf0, 0x00, 0x00));

    // The first glyph of a fixture among the emoji blocks that has more than one colour, drawn as a renderer would ask for it. (The first of all, U+1F300, is one flat
    // blue: it spanned both colours only while its rim was too dark.)
    private static RgbaGlyphBitmap FirstGlyphOfSeveralColours(string fixture)
    {
        var rasterizer = new ManagedFontRasterizer();
        for (var cp = 0x1F300; cp < 0x1F700; cp++)
        {
            var glyph = rasterizer.RasterizeGlyph(Fixtures.Path(fixture), 48f, new Rune(cp));
            if (glyph.IsColored && Enumerable.Range(0, glyph.Rgba.Length / 4).Where(i => glyph.Rgba[i * 4 + 3] == 255).Select(i => (glyph.Rgba[i * 4], glyph.Rgba[i * 4 + 1], glyph.Rgba[i * 4 + 2])).Distinct().Count() > 1)
            {
                return glyph;
            }
        }
        throw new InvalidOperationException($"{fixture} has no glyph of several colours in U+1F300 to U+1F6FF");
    }

    [Theory]
    [InlineData(Fixtures.Noto_COLRv1)]
    [InlineData(Fixtures.NotoColorEmoji)]
    public void AColourGlyphComesOutInTheTintsColoursOnly_WithItsOwnAlpha_FromOneEndToTheOther(string fixture)
    {
        var glyph = FirstGlyphOfSeveralColours(fixture);

        var tinted = Night.Apply(glyph);

        tinted.IsColored.ShouldBeTrue("still drawn with its own colours, which are now the tint's");
        (tinted.Width, tinted.Height, tinted.BearingX, tinted.BearingY, tinted.AdvanceX).ShouldBe((glyph.Width, glyph.Height, glyph.BearingX, glyph.BearingY, glyph.AdvanceX));
        int darkest = 255, brightest = 0;
        for (var i = 0; i < glyph.Rgba.Length; i += 4)
        {
            tinted.Rgba[i + 3].ShouldBe(glyph.Rgba[i + 3], $"the alpha of pixel {i / 4}");
            (tinted.Rgba[i + 1], tinted.Rgba[i + 2]).ShouldBe(((byte)0, (byte)0), $"pixel {i / 4} has green or blue");
            if (glyph.Rgba[i + 3] >= GlyphTint.SolidAlpha)
            {
                darkest = Math.Min(darkest, tinted.Rgba[i]);
                brightest = Math.Max(brightest, tinted.Rgba[i]);
            }
        }
        (darkest, brightest).ShouldBe((0x40, 0xf0), "the solid pixels span the tint from Dark to Bright");
    }

    /// <summary>
    /// 🔄 is white arrows on a blue tile. A silhouette in one colour made it a plain square in the samples the owner chose from; tinted, the
    /// arrows stay clearly brighter than the tile they are on, and no darker pixel of the glyph comes out brighter than a lighter one.
    /// </summary>
    [Fact]
    public void TheArrowsOnTheTileStayApart_AndBrightnessKeepsItsOrder()
    {
        var glyph = new ManagedFontRasterizer().RasterizeGlyph(Fixtures.Path(Fixtures.Noto_COLRv1), 48f, new Rune(0x1F504));
        glyph.IsColored.ShouldBeTrue();

        var tinted = Night.Apply(glyph);

        // The reds of the opaque pixels, by the luma each came from.
        var redOf = new SortedDictionary<int, byte>();
        for (var i = 0; i < glyph.Rgba.Length; i += 4)
        {
            if (glyph.Rgba[i + 3] == 255)
            {
                var luma = new RGBAColor32(glyph.Rgba[i], glyph.Rgba[i + 1], glyph.Rgba[i + 2]).Luminance;
                redOf[luma] = tinted.Rgba[i];
            }
        }
        var reds = redOf.Values.ToList();
        (reds[^1] - reds[0]).ShouldBeGreaterThan(0x60, "the arrows (white) and the tile (blue) are far apart in red");
        reds.ShouldBe(reds.Order().ToList(), "a brighter pixel is never drawn in a darker red");
    }

    [Fact]
    public void AGlyphThatIsNotAColourGlyphComesBackAsItIs()
    {
        var plain = new ManagedFontRasterizer().RasterizeGlyph(Fixtures.Path(Fixtures.DejaVuSans), 24f, new Rune('A'));
        plain.IsColored.ShouldBeFalse();

        var applied = Night.Apply(plain);

        applied.Rgba.ShouldBeSameAs(plain.Rgba);
        Night.Apply(default(RgbaGlyphBitmap)).ShouldBe(default(RgbaGlyphBitmap));
    }

    [Fact]
    public void AFlatGlyphIsDrawnInBright()
    {
        // Four opaque pixels of one blue and an antialiased edge of it.
        byte[] rgba = [0x30, 0x60, 0xf0, 255, 0x30, 0x60, 0xf0, 255, 0x30, 0x60, 0xf0, 255, 0x30, 0x60, 0xf0, 64];
        var glyph = new RgbaGlyphBitmap(rgba, 2, 2, 0, 2, 2f, IsColored: true);

        var tinted = Night.Apply(glyph);

        tinted.Rgba.ShouldBe(new byte[] { 0xf0, 0, 0, 255, 0xf0, 0, 0, 255, 0xf0, 0, 0, 255, 0xf0, 0, 0, 64 });
    }

    [Fact]
    public void TheTintsOwnAlphaFadesTheGlyph()
    {
        byte[] rgba = [255, 255, 255, 255, 0, 0, 0, 255];
        var half = new GlyphTint(new RGBAColor32(0x40, 0, 0, 128), new RGBAColor32(0xf0, 0, 0, 128));

        var tinted = half.Apply(new RgbaGlyphBitmap(rgba, 2, 1, 0, 1, 2f, IsColored: true));

        tinted.Rgba.ShouldBe(new byte[] { 0xf0, 0, 0, 128, 0x40, 0, 0, 128 });
    }

    [Fact]
    public void TheResultIsKeptPerGlyphAndTint_AndTheGlyphIsNotChanged()
    {
        var glyph = FirstGlyphOfSeveralColours(Fixtures.NotoColorEmoji);
        var before = glyph.Rgba.ToArray();
        var other = new GlyphTint(new RGBAColor32(0, 0, 0x40), new RGBAColor32(0, 0, 0xf0));

        var first = Night.Apply(glyph);
        var again = Night.Apply(glyph);
        var blue = other.Apply(glyph);

        again.Rgba.ShouldBeSameAs(first.Rgba, "the same glyph in the same tint is a look-up");
        blue.Rgba.ShouldNotBeSameAs(first.Rgba);
        blue.Rgba[2].ShouldNotBe((byte)0, "another tint is its own");
        glyph.Rgba.ShouldBe(before, "the glyph's own pixels are left as they were");
    }

    [Fact]
    public void TheStepRecolours_IntoTheSameSpanToo()
    {
        byte[] rgba = [255, 255, 255, 255, 0, 0, 0, 255, 128, 128, 128, 0];
        byte[] into = new byte[rgba.Length];

        Night.Apply(rgba, into);
        Night.Apply(rgba, rgba);

        into.ShouldBe(new byte[] { 0xf0, 0, 0, 255, 0x40, 0, 0, 255, 0x98, 0, 0, 0 });
        rgba.ShouldBe(into);
        Should.Throw<ArgumentException>(() => Night.Apply(new byte[8], new byte[4]));
        Should.Throw<ArgumentException>(() => Night.Apply(new byte[6], new byte[6]));
    }

    [Fact]
    public void AGlyphWithNoSolidPixel_IsDrawnInBright_WithItsOwnAlpha()
    {
        // Every alpha under SolidAlpha: no range to stretch, so flat.
        var rgba = new byte[] { 0, 0, 0, 100, 255, 255, 255, 50, 10, 200, 30, 0 };
        var glyph = new RgbaGlyphBitmap(rgba, 3, 1, 0, 0, 3f, IsColored: true);

        var tinted = Night.Apply(glyph).Rgba;

        tinted.ShouldBe(new byte[] { 0xf0, 0, 0, 100, 0xf0, 0, 0, 50, 0xf0, 0, 0, 0 });
    }

    [Fact]
    public void OnlyTheLastFewTintsOfAGlyphAreKept_TheOldestIsDropped()
    {
        var glyph = new RgbaGlyphBitmap([10, 20, 30, 255, 200, 210, 220, 255], 2, 1, 0, 0, 2f, IsColored: true);
        var tints = Enumerable.Range(0, GlyphTint.MaxKeptPerGlyph + 1)
            .Select(n => new GlyphTint(new RGBAColor32(0, 0, 0), new RGBAColor32((byte)(100 + n), 0, 0))).ToArray();

        var first = tints[0].Apply(glyph).Rgba;
        tints[0].Apply(glyph).Rgba.ShouldBeSameAs(first, "kept while within the cap");
        var newest = tints.Skip(1).Select(t => t.Apply(glyph).Rgba).ToArray();

        // A hit does not reorder or evict, so these checks leave the kept set as it is: the last MaxKeptPerGlyph tints are all still there.
        for (var n = 0; n < newest.Length; n++)
        {
            tints[n + 1].Apply(glyph).Rgba.ShouldBeSameAs(newest[n], $"tint {n + 1} is among the newest {GlyphTint.MaxKeptPerGlyph}, kept");
        }

        // Only now the dropped one: asking for it makes it again (and evicts the next oldest, so this goes last).
        var again = tints[0].Apply(glyph).Rgba;
        again.ShouldNotBeSameAs(first, "dropped as the oldest");
        again.ShouldBe(first, "and made again the same");
    }
}
