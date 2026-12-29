using SharpAstro.Fonts.Outlines;
using SharpAstro.Fonts.Rasterizer;
using SharpAstro.Fonts.Rendering;
using SharpAstro.Fonts.Type1;
using Legacy = SharpAstro.Fonts.Reference.Msdf.MsdfRasterizer;

namespace SharpAstro.Fonts.Tests;

/// <summary>
/// The MTSDF generator may get faster but may not change a byte: every picture here is made by the product and by the
/// generator as it was (<c>Reference/LegacyMsdf</c>), and the two are compared texel by texel, with size and place.
/// Both run in this process and nothing is stored, because the quadratic solve uses <c>Math.Acos</c>, <c>Cos</c> and
/// <c>Pow</c>, whose last bit differs between operating systems.
/// </summary>
public class MtsdfSameBytesTests
{
    /// <summary>64 px, and a small size whose scale puts no outline point on a whole pixel.</summary>
    private static readonly float[] Sizes = [64f, 11.3f];

    // ---- Font glyphs ----

    // Joints on extrema (g, 8), counters (B, &, @) and, in several of these faces, overlapping contours (%, RobotoFlex).
    [Theory]
    [InlineData(Fixtures.DejaVuSans, "gB8&@%")]
    [InlineData(Fixtures.NotoSans, "gB8&@%")]
    [InlineData(Fixtures.RobotoFlex, "gB8&@%")]
    // Merida is a chess face with no B, &, @ or %: letters and figures it has, and three of its pieces.
    [InlineData(Fixtures.Merida, "g8b\u265A\u2658\u2654")]
    [InlineData(Fixtures.SourceSans3, "gB8&@%")]
    // U+4E00 is one stroke, U+56FD and U+9F8D are dense.
    [InlineData(Fixtures.NotoSansSC, "\u4E00\u56FD\u9F8D")]
    public void FontGlyphs_HaveTheFrozenGeneratorsBytes(string fontFile, string chars)
    {
        var font = OpenTypeFont.LoadFromFile(Fixtures.Path(fontFile));
        foreach (var c in chars)
        {
            var gid = font.GetGlyphId(c);
            gid.ShouldNotBe(0u, $"{fontFile} has no glyph for U+{(int)c:X4}");
            foreach (var size in Sizes)
            {
                var actual = font.RenderMtsdf(gid, size);
                var expected = Legacy.RasterizeAuto(sink => font.DrawGlyph(gid, sink), size, font.UnitsPerEm);
                expected.IsEmpty.ShouldBeFalse();
                ShouldBeSame(expected, actual, $"{fontFile} U+{(int)c:X4} at {size} px");
            }
        }
    }

    [Fact]
    public void Type1Glyphs_HaveTheFrozenGeneratorsBytes()
    {
        var font = Type1Font.LoadPfbFromFile(Fixtures.Path("cmr10.pfb"));
        foreach (var name in new[] { "g", "B", "eight", "ampersand", "at", "percent" })
        {
            foreach (var size in Sizes)
            {
                var actual = MsdfRasterizer.RasterizeAuto(sink => font.DrawGlyph(name, sink), size, font.UnitsPerEm);
                var expected = Legacy.RasterizeAuto(sink => font.DrawGlyph(name, sink), size, font.UnitsPerEm);
                expected.IsEmpty.ShouldBeFalse();
                ShouldBeSame(expected, actual, $"cmr10.pfb /{name} at {size} px");
            }
        }
    }

    [Fact]
    public void ManagedFontRasterizer_HasTheFrozenGeneratorsBytes()
    {
        using var rasterizer = new ManagedFontRasterizer();

        var path = Fixtures.Path(Fixtures.DejaVuSans);
        var font = OpenTypeFont.LoadFromFile(path);
        var gid = font.GetGlyphId('g');
        ShouldBeSame(
            Legacy.RasterizeAuto(sink => font.DrawGlyph(gid, sink), 64f, font.UnitsPerEm),
            rasterizer.RasterizeGlyphMtsdfByGid(path, 64f, gid),
            "RasterizeGlyphMtsdfByGid, DejaVuSans g at 64 px");

        var pfb = File.ReadAllBytes(Fixtures.Path("cmr10.pfb"));
        var t1 = Type1Font.LoadPfb(pfb);
        rasterizer.RegisterFontFromMemory("mem:cmr10", pfb).ShouldBeTrue();
        ShouldBeSame(
            Legacy.RasterizeAuto(sink => t1.DrawGlyph("g", sink), 64f, t1.UnitsPerEm),
            rasterizer.RasterizeGlyphMtsdfByType1Name("mem:cmr10", 64f, "g"),
            "RasterizeGlyphMtsdfByType1Name, cmr10 /g at 64 px");
    }

    // ---- Outlines drawn straight into the rasterizer ----

    // Coordinates are pixels (16 units per em at 16 px) and y points up. A bitmap's top is on a whole pixel, so a row
    // of texel centres is at every half: y = 2.5, 8.5 and so on are exactly on one.
    private static readonly (string Name, Action<IGlyphSink> Draw)[] HandMade =
    [
        // A reversed curve works out its extremum with other last bits, and this one's lies on a whole pixel: the
        // bitmap is 18x74, and 18x73 if its bounds are taken before the outline is wound like TrueType's.
        ("an outline wound counter-clockwise, a curve's extremum on a whole pixel", s =>
        {
            s.MoveTo(2, 52);
            s.CubicTo(5, 0, 9, -13, 12, 13);
            s.LineTo(12, 65);
            s.LineTo(2, 65);
            s.Close();
        }),
        ("two squares overlapping, wound the same way", s =>
        {
            Clockwise(s, 1, 1, 10, 10);
            Clockwise(s, 6, 5, 15, 14);
        }),
        ("two squares overlapping, wound opposite ways", s =>
        {
            Clockwise(s, 1, 1, 10, 10);
            CounterClockwise(s, 6, 5, 15, 14);
        }),
        ("an outline wound counter-clockwise, with a hole", s =>
        {
            CounterClockwise(s, 1, 1, 15, 15);
            Clockwise(s, 5, 5, 11, 11);
        }),
        ("joints and horizontal edges on a row centre", s =>
        {
            s.MoveTo(1, 2.5f);
            s.LineTo(1, 8.5f);
            s.QuadTo(1, 12.5f, 5, 12.5f);
            s.QuadTo(9, 12.5f, 9, 8.5f);
            s.LineTo(12, 8.5f);
            s.CubicTo(14, 8.5f, 15, 6.5f, 15, 4.5f);
            s.LineTo(15, 2.5f);
            s.Close();
        }),
        ("a zero-length line", s =>
        {
            s.MoveTo(2, 2);
            s.LineTo(2, 12);
            s.LineTo(2, 12);
            s.LineTo(12, 12);
            s.LineTo(12, 2);
            s.Close();
        }),
        ("quadratics whose control point is an endpoint", s =>
        {
            s.MoveTo(2, 2);
            s.QuadTo(2, 2, 3, 12);
            s.QuadTo(13, 13, 13, 13);
            s.LineTo(12, 2);
            s.Close();
        }),
        ("cubics whose control points are endpoints", s =>
        {
            s.MoveTo(2, 2);
            s.CubicTo(2, 2, 1, 9, 3, 12);
            s.CubicTo(7, 15, 13, 13, 13, 13);
            s.CubicTo(13, 13, 12, 2, 12, 2);
            s.Close();
        }),
        ("a cubic with a loop", s =>
        {
            s.MoveTo(2, 2);
            s.CubicTo(20, 16, -6, 16, 12, 2);
            s.Close();
        }),
        ("a cubic with a cusp", s =>
        {
            s.MoveTo(2, 2);
            s.CubicTo(14, 14, 2, 14, 14, 2);
            s.Close();
        }),
        ("one edge, a cubic back to its start", s =>
        {
            s.MoveTo(3, 3);
            s.CubicTo(3, 17, 17, 3, 3, 3);
            s.Close();
        }),
        ("one edge, a quadratic back to its start", s =>
        {
            s.MoveTo(3, 3);
            s.QuadTo(12, 12, 3, 3);
            s.Close();
        }),
        ("two edges, a quadratic and the closing line", s =>
        {
            s.MoveTo(3, 3);
            s.QuadTo(20, 8, 3, 13);
            s.Close();
        }),
        ("two edges, two quadratics", s =>
        {
            s.MoveTo(3, 8);
            s.QuadTo(8, 18, 13, 8);
            s.QuadTo(8, -2, 3, 8);
            s.Close();
        }),
    ];

    [Fact]
    public void HandMadeOutlines_HaveTheFrozenGeneratorsBytes()
    {
        foreach (var (name, draw) in HandMade)
        {
            var actual = MsdfRasterizer.RasterizeAuto(draw, 16f, 16);
            var expected = Legacy.RasterizeAuto(draw, 16f, 16);
            expected.IsEmpty.ShouldBeFalse(name);
            ShouldBeSame(expected, actual, $"{name} at 16 px");
        }
    }

    // The cubic closest-point search is a Newton search that can miss the nearest point, and only odd curves show a
    // shortcut that wrongly trusts it.
    [Fact]
    public void RandomOutlines_HaveTheFrozenGeneratorsBytes()
    {
        const int Seed = 65;
        var random = new Random(Seed);
        for (var i = 0; i < 300; i++)
        {
            var draw = RandomOutline(random);
            var actual = MsdfRasterizer.RasterizeAuto(draw, 16f, 1000);
            var expected = Legacy.RasterizeAuto(draw, 16f, 1000);
            ShouldBeSame(expected, actual, $"random outline {i} of seed {Seed} at 16 px");
        }
    }

    // The generator starts a texel from what it found next to it, and works a contour out again where the cubic search
    // came out farther than that allows. Without the second time, these two outlines come out with other bytes.
    [Theory]
    [InlineData(64f, new[]
    {
        60, 302,
        4, 870, 882, 118, 99, 845,
        975, 308, 888, 154, 4, 631,
    })]
    [InlineData(64f, new[]
    {
        114, 198,
        912, 763, 58, 91, 65, 643,
        636, 367, 143, 260, 978, 880,
        105, 332, 545, 734, 796, 164,
    })]
    public void CubicsThatAreWorkedOutTwice_HaveTheFrozenGeneratorsBytes(float size, int[] v)
    {
        Action<IGlyphSink> draw = s =>
        {
            s.MoveTo(v[0], v[1]);
            for (var i = 2; i < v.Length; i += 6)
                s.CubicTo(v[i], v[i + 1], v[i + 2], v[i + 3], v[i + 4], v[i + 5]);
            s.Close();
        };

        ShouldBeSame(
            Legacy.RasterizeAuto(draw, size, 1000), MsdfRasterizer.RasterizeAuto(draw, size, 1000),
            $"cubics from ({v[0]}, {v[1]}) at {size} px");
    }

    /// <summary>One to three contours of one to six lines, quadratics and cubics, in a square of one em (1000 units).</summary>
    private static Action<IGlyphSink> RandomOutline(Random random)
    {
        // Drawn up front: the outline is walked once by each generator and must be the same both times.
        var commands = new List<Action<IGlyphSink>>();
        (float X, float Y) Point() => (random.Next(0, 1001), random.Next(0, 1001));

        for (var contours = random.Next(1, 4); contours > 0; contours--)
        {
            var start = Point();
            commands.Add(s => s.MoveTo(start.X, start.Y));
            for (var edges = random.Next(1, 7); edges > 0; edges--)
            {
                var (a, b, c) = (Point(), Point(), Point());
                commands.Add(random.Next(3) switch
                {
                    0 => s => s.LineTo(a.X, a.Y),
                    1 => s => s.QuadTo(a.X, a.Y, b.X, b.Y),
                    _ => s => s.CubicTo(a.X, a.Y, b.X, b.Y, c.X, c.Y),
                });
            }

            commands.Add(s => s.Close());
        }

        return sink =>
        {
            foreach (var command in commands)
                command(sink);
        };
    }

    private static void Clockwise(IGlyphSink s, float left, float bottom, float right, float top)
    {
        s.MoveTo(left, bottom);
        s.LineTo(left, top);
        s.LineTo(right, top);
        s.LineTo(right, bottom);
        s.Close();
    }

    private static void CounterClockwise(IGlyphSink s, float left, float bottom, float right, float top)
    {
        s.MoveTo(left, bottom);
        s.LineTo(right, bottom);
        s.LineTo(right, top);
        s.LineTo(left, top);
        s.Close();
    }

    // ---- Comparison ----

    private static void ShouldBeSame(MtsdfBitmap expected, MtsdfBitmap actual, string what)
        => ShouldBeSame(
            (expected.Width, expected.Height, expected.Left, expected.Top, expected.Spread), expected.Rgba,
            (actual.Width, actual.Height, actual.Left, actual.Top, actual.Spread), actual.Rgba, what);

    private static void ShouldBeSame(MtsdfBitmap expected, MtsdfGlyphBitmap actual, string what)
        => ShouldBeSame(
            (expected.Width, expected.Height, expected.Left, expected.Top, expected.Spread), expected.Rgba,
            (actual.Width, actual.Height, actual.BearingX, actual.BearingY, actual.Spread), actual.Rgba, what);

    private static void ShouldBeSame(
        (int Width, int Height, int Left, int Top, float Spread) expected, byte[] expectedRgba,
        (int Width, int Height, int Left, int Top, float Spread) actual, byte[] actualRgba,
        string what)
    {
        actual.ShouldBe(expected, $"{what}: size, place or spread differs");
        actualRgba.Length.ShouldBe(expectedRgba.Length, what);

        var i = expectedRgba.AsSpan().CommonPrefixLength(actualRgba);
        if (i == expectedRgba.Length)
            return;

        var texel = i / 4;
        Assert.Fail($"{what}: the first differing texel is ({texel % expected.Width}, {texel / expected.Width}), " +
            $"channel {"RGBA"[i % 4]}: the frozen generator has {expectedRgba[i]}, the product {actualRgba[i]}");
    }
}
