using System.Text;
using SharpAstro.Fonts.Rendering;

namespace SharpAstro.Fonts.Tests.Rendering;

/// <summary>
/// <see cref="GlyphTint"/>, a colour glyph redrawn in a palette of one hue (pilot's night view, SharpAstro/.github#33): a COLR and a CBDT glyph come
/// out in the tint's colours only, keep their own alpha, and reach its brightest; every emoji is readable on black in the night tints in use and keeps
/// its outline on a lit row; a glyph that is not a colour glyph and a flat one are what they should be; and the result is kept per glyph bitmap and tint.
/// </summary>
public sealed class GlyphTintTests
{
    // pilot's night: reds only.
    private static readonly GlyphTint Night = new(new RGBAColor32(0x40, 0x00, 0x00), new RGBAColor32(0xf0, 0x00, 0x00));

    // tianwen's: black to the orange of its accent.
    private static readonly GlyphTint OrangeNight = new(new RGBAColor32(0x00, 0x00, 0x00), new RGBAColor32(0xff, 0x6a, 0x00));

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
        brightest.ShouldBe(0xf0, "its brightest solid pixel is Bright");
        darkest.ShouldBeInRange(0x40, 0x98, "and its darkest one in the lower half, so what is in the glyph is told apart");
    }

    /// <summary>
    /// 🔄 is white arrows on a blue tile. A silhouette in one colour made it a plain square in the samples the owner chose from; tinted, the
    /// arrows stay clearly brighter than the tile they are on (1.8:1 in 3.2), and no darker pixel of the glyph comes out brighter than a lighter one.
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
        var contrasts = ContrastsOnBlack(tinted);
        (contrasts[^1] / contrasts[contrasts.Length / 2]).ShouldBeGreaterThan(1.9, "the arrows to the tile, which is the pixel in the middle");
    }

    /// <summary>
    /// Every emoji of a font is seen on black at the size of an icon: a quarter of its solid pixels has the 3:1 an icon needs. Stretched from its darkest to its
    /// brightest pixel alone, a dark one with a highlight was seen as the highlight: a battery was three marks, a drop of water a speck.
    /// The contrast is of each solid pixel's colour at full strength: its coverage (alpha) is not counted, so a glyph as drawn over black can have less.
    /// </summary>
    [Theory]
    [InlineData(Fixtures.Noto_COLRv1)]
    [InlineData(Fixtures.NotoColorEmoji)]
    public void EveryEmojiIsSeenOnBlackAtNight(string fixture)
    {
        var (glyphs, unseen) = (0, new List<string>());
        foreach (var (cp, glyph) in EveryEmojiOf(fixture))
        {
            glyphs++;
            foreach (var (name, tint) in new[] { ("pilot", Night), ("tianwen", OrangeNight) })
            {
                var contrasts = ContrastsOnBlack(tint.Apply(glyph));
                var quarter = contrasts[contrasts.Length * 3 / 4];
                if (quarter < 3.0)
                {
                    unseen.Add($"U+{cp:X4} {quarter:F2}:1 in {name}'s");
                }
            }
        }

        glyphs.ShouldBeGreaterThan(1400, "the font's emoji were drawn, those outside the pictograph blocks too");
        unseen.ShouldBeEmpty();
    }

    /// <summary>
    /// Every emoji keeps its outline on the lightest ground an icon rests on at night, a chosen control in pilot's and the selected row in tianwen's: what is at
    /// least 0.4 as bright as the glyph's brightest pixel is told apart from it (1.5:1), but for 0.15 of the pixels. Stretched from its darkest pixel, whatever
    /// that was, a white house lost its red roof there and a target its outer ring, two pixels in five and one in two. The contrast is of the colour at full
    /// strength, as above.
    /// </summary>
    [Theory]
    [InlineData(Fixtures.Noto_COLRv1)]
    [InlineData(Fixtures.NotoColorEmoji)]
    public void EveryEmojiKeepsItsOutlineOnALitRowAtNight(string fixture)
    {
        (string Name, GlyphTint Tint, double Ground)[] nights = [("pilot", Night, Luminance(0x4d, 0x00, 0x00)), ("tianwen", OrangeNight, Luminance(0x3a, 0x10, 0x00))];
        var (glyphs, lost) = (0, new List<string>());
        foreach (var (cp, glyph) in EveryEmojiOf(fixture))
        {
            glyphs++;
            var own = SolidPixels(glyph);
            var outline = own.Max(static c => c.Luminance) * 0.4f;
            foreach (var (name, tint, ground) in nights)
            {
                var gone = own.Zip(SolidPixels(tint.Apply(glyph)))
                    .Count(p => p.First.Luminance >= outline && (Luminance(p.Second.Red, p.Second.Green, p.Second.Blue) + 0.05) / (ground + 0.05) < 1.5);
                if (gone > own.Count * 0.15)
                {
                    lost.Add($"U+{cp:X4} {gone} of {own.Count} pixels in {name}'s");
                }
            }
        }

        glyphs.ShouldBeGreaterThan(1400, "the font's emoji were drawn, those outside the pictograph blocks too");
        lost.ShouldBeEmpty();
    }

    // Every emoji of the font at the size of an icon, 20 pixels per em. Every code point up to the last of the pictograph blocks: emoji lie far outside their own
    // blocks too (⏸, ▶, ©, the digits of the keycaps), and one the font has nothing for comes back empty.
    private static IEnumerable<(int CodePoint, RgbaGlyphBitmap Glyph)> EveryEmojiOf(string fixture)
    {
        var rasterizer = new ManagedFontRasterizer();
        foreach (var cp in Enumerable.Range(0x20, 0x1FC00 - 0x20).Where(Rune.IsValid))
        {
            var glyph = rasterizer.RasterizeGlyph(Fixtures.Path(fixture), 20f, new Rune(cp));
            if (glyph.IsColored && SolidPixels(glyph).Count >= 8)
            {
                yield return (cp, glyph);
            }
        }
    }

    /// <summary>
    /// The planner's sun and snowflake and an asterisk, each of a few shades close together: their darker half came out as good as black, so the sun had no rays,
    /// the snowflake was in pieces and the asterisk was gone. Up to 3.2 the rim that a colour glyph had was darker than all of it and hid this.
    /// </summary>
    [Theory]
    [InlineData(0x2600)]
    [InlineData(0x2744)]
    [InlineData(0x2747)]
    public void AGlyphOfAFewShadesKeepsItsShape(int codepoint)
    {
        var rasterizer = new ManagedFontRasterizer();
        foreach (var pixelsPerEm in new[] { 16f, 20f, 32f, 48f })
        {
            var glyph = rasterizer.RasterizeGlyph(Fixtures.Path(Fixtures.Noto_COLRv1), pixelsPerEm, new Rune(codepoint));
            glyph.IsColored.ShouldBeTrue();

            // Pilot's brightest is 4.7:1 itself, tianwen's 7.3:1.
            foreach (var (tint, middle, darkestTenth) in new[] { (Night, 2.7, 2.5), (OrangeNight, 3.0, 2.8) })
            {
                var contrasts = ContrastsOnBlack(tint.Apply(glyph));
                contrasts[contrasts.Length / 2].ShouldBeGreaterThan(middle, $"the middle one of its pixels, at {pixelsPerEm} px");
                contrasts[contrasts.Length / 10].ShouldBeGreaterThan(darkestTenth, $"its darkest tenth, at {pixelsPerEm} px");
            }
        }
    }

    /// <summary>🌌 is a galaxy on a dark sky, and is read by the galaxy. Raising the sky to where a flat glyph is would drown it.</summary>
    [Fact]
    public void ThePictureOnADarkTileStaysApartFromTheTile()
    {
        var glyph = new ManagedFontRasterizer().RasterizeGlyph(Fixtures.Path(Fixtures.Noto_COLRv1), 20f, new Rune(0x1F30C));

        var contrasts = ContrastsOnBlack(OrangeNight.Apply(glyph));

        (contrasts[contrasts.Length * 9 / 10] / contrasts[contrasts.Length / 4]).ShouldBeGreaterThan(1.8);
    }

    /// <summary>Greys as many as named at each luma, and how far from Dark to Bright each is drawn.</summary>
    [Theory]
    // The whole range and much of it bright: from one end to the other.
    [InlineData(new[] { 0, 0, 128, 255 }, new[] { 0f, 0f, 0.502f, 1f })]
    // A red roof on white walls is as dark as it is beside them, and not Dark for being the darkest there is.
    [InlineData(new[] { 80, 80, 245, 245 }, new[] { 0.327f, 0.327f, 1f, 1f })]
    // A white symbol on a light tile: the tile no brighter than it has to be, so that the symbol stands off it.
    [InlineData(new[] { 130, 130, 255, 255 }, new[] { 0.4f, 0.4f, 1f, 1f })]
    // The shade at the edge of the tile does not bring the tile up to the symbol.
    [InlineData(new[] { 90, 150, 150, 150, 150, 150, 255, 255, 255, 255 }, new[] { 0.057f, 0.4f, 0.4f, 0.4f, 0.4f, 0.4f, 1f, 1f, 1f, 1f })]
    // Two dark shades in a light glyph, a face's eyes and their lids: still told apart, neither is cut off at Dark.
    [InlineData(new[] { 20, 60, 200, 200, 200, 200, 200, 200, 200, 200, 255, 255, 255, 255, 255, 255 },
        new[] { 0f, 0.17f, 0.766f, 0.766f, 0.766f, 0.766f, 0.766f, 0.766f, 0.766f, 0.766f, 1f, 1f, 1f, 1f, 1f, 1f })]
    // Two shades close together: apart as far as they are, not from one end to the other.
    [InlineData(new[] { 200, 200, 240, 240 }, new[] { 0.739f, 0.739f, 1f, 1f })]
    // Dark with a highlight: the dark is the glyph.
    [InlineData(new[] { 40, 40, 40, 40, 40, 40, 40, 40, 40, 240 }, new[] { 0.7f, 0.7f, 0.7f, 0.7f, 0.7f, 0.7f, 0.7f, 0.7f, 0.7f, 1f })]
    // Two highlights on the dark share what is left up to Bright, so they are still told apart.
    [InlineData(new[] { 40, 40, 40, 40, 40, 40, 40, 40, 140, 240 }, new[] { 0.7f, 0.7f, 0.7f, 0.7f, 0.7f, 0.7f, 0.7f, 0.7f, 0.85f, 1f })]
    // What is darker than the brightest quarter keeps its distance from it.
    [InlineData(new[] { 20, 20, 20, 20, 20, 20, 100, 100, 220, 220 }, new[] { 0.336f, 0.336f, 0.336f, 0.336f, 0.336f, 0.336f, 0.7f, 0.7f, 1f, 1f })]
    // The grain of a dark body stays grain, however bright the highlight.
    [InlineData(new[] { 30, 31, 32, 33, 34, 34, 34, 34, 34, 240 }, new[] { 0.683f, 0.688f, 0.692f, 0.696f, 0.7f, 0.7f, 0.7f, 0.7f, 0.7f, 1f })]
    // All about as bright (a range under FlatRange): Bright, where LeastRange alone would leave the darker ones short of it.
    [InlineData(new[] { 200, 200, 210, 210 }, new[] { 1f, 1f, 1f, 1f })]
    public void HowABrightnessIsPlacedInTheTint(int[] lumas, float[] along)
    {
        var rgba = lumas.SelectMany(static l => new[] { (byte)l, (byte)l, (byte)l, (byte)255 }).ToArray();
        var into = new byte[rgba.Length];

        new GlyphTint(new RGBAColor32(0, 0, 0), new RGBAColor32(255, 0, 0)).Apply(rgba, into);

        for (var i = 0; i < lumas.Length; i++)
        {
            ((float)into[i * 4]).ShouldBe(along[i] * 255f, 1.5f, $"luma {lumas[i]}");
        }
    }

    // The contrast of each solid pixel on black (WCAG), from the least to the most.
    private static double[] ContrastsOnBlack(in RgbaGlyphBitmap glyph)
    {
        return [.. SolidPixels(glyph).Select(static c => (Luminance(c.Red, c.Green, c.Blue) + 0.05) / 0.05).Order()];
    }

    // The colours of the pixels that count towards a glyph's range, from the first to the last.
    private static List<RGBAColor32> SolidPixels(in RgbaGlyphBitmap glyph)
    {
        var solid = new List<RGBAColor32>(glyph.Rgba.Length / 4);
        for (var i = 0; i < glyph.Rgba.Length; i += 4)
        {
            if (glyph.Rgba[i + 3] >= GlyphTint.SolidAlpha)
            {
                solid.Add(new RGBAColor32(glyph.Rgba[i], glyph.Rgba[i + 1], glyph.Rgba[i + 2]));
            }
        }

        return solid;
    }

    // The relative luminance of WCAG, which a contrast is made of; not a glyph's luma.
    private static double Luminance(byte r, byte g, byte b)
    {
        static double Linear(byte c) => c <= 10 ? c / 255.0 / 12.92 : Math.Pow(((c / 255.0) + 0.055) / 1.055, 2.4);

        return (0.2126 * Linear(r)) + (0.7152 * Linear(g)) + (0.0722 * Linear(b));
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
