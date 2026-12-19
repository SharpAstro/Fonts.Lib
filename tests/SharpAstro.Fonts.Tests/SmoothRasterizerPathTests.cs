using SharpAstro.Fonts.Outlines;
using SharpAstro.Fonts.Rasterizer;
using SharpAstro.Fonts.Reference;

namespace SharpAstro.Fonts.Tests;

/// <summary>The behaviours of the adapter over Raster's sweep that no glyph in the corpus exercises.</summary>
public class SmoothRasterizerPathTests
{
    // Two triangles; the first is left open when close is false, then a second MoveTo starts the second contour.
    private static void Draw(IGlyphSink s, bool close)
    {
        s.MoveTo(10, 10); s.LineTo(90, 10); s.LineTo(50, 80);
        if (close) s.Close();
        s.MoveTo(100, 20); s.LineTo(180, 20); s.LineTo(140, 90);
        if (close) s.Close();
    }

    private static bool Same(GlyphBitmap a, GlyphBitmap b)
        => a.Width == b.Width && a.Height == b.Height && a.Left == b.Left && a.Top == b.Top
           && a.Alpha.AsSpan().SequenceEqual(b.Alpha.AsSpan());

    [Fact]
    public void AContourLeftOpen_IsClosed_ThroughRasterize()
    {
        var open = SmoothRasterizer.Rasterize(s => Draw(s, false), 100f, 100);
        var closed = SmoothRasterizer.Rasterize(s => Draw(s, true), 100f, 100);

        open.IsEmpty.ShouldBeFalse();
        Same(open, closed).ShouldBeTrue();
        open.Alpha.Any(a => a == 255).ShouldBeTrue();
    }

    [Fact]
    public void AContourLeftOpen_IsClosed_ThroughCoverageInto()
    {
        const int w = 200, h = 100;
        float[] Run(bool close, out (int, int, int, int) box)
        {
            var cov = new float[w * h];
            SmoothRasterizer.CoverageInto(s => Draw(s, close), w, h, evenOdd: false, cov, out var x0, out var y0, out var x1, out var y1)
                .ShouldBeTrue();
            box = (x0, y0, x1, y1);
            return cov;
        }
        var open = Run(false, out var openBox);
        var closed = Run(true, out var closedBox);
        openBox.ShouldBe(closedBox);
        open.AsSpan().SequenceEqual(closed).ShouldBeTrue();
        open.Any(c => c > 0.99f).ShouldBeTrue();
    }

    [Fact]
    public void AContourLeftOpen_DiffersUnderTheOldScanConverter_WhichLeftOutItsClosingEdge()
    {
        var closed = SmoothRasterizer.Rasterize(s => Draw(s, true), 100f, 100);
        var legacy = LegacySmoothRasterizer.Rasterize(s => Draw(s, false), 100f, 100);
        Same(legacy, closed).ShouldBeFalse();
    }

    [Fact]
    public void APathProducerThatRasterizesInsideItsOwnDrawTo_DrawsAsWhenItDoesNot()
    {
        var plain = SmoothRasterizer.Rasterize(s => Draw(s, true), 100f, 100);
        var inner = SmoothRasterizer.Rasterize(s => Draw(s, true), 40f, 100);

        var outer = SmoothRasterizer.Rasterize(s =>
        {
            // Draws part of the path, rasterizes, then draws the rest: the nested call must not touch this path.
            s.MoveTo(10, 10); s.LineTo(90, 10);
            Same(SmoothRasterizer.Rasterize(t => Draw(t, true), 40f, 100), inner).ShouldBeTrue();
            s.LineTo(50, 80); s.Close();
            s.MoveTo(100, 20); s.LineTo(180, 20); s.LineTo(140, 90); s.Close();
        }, 100f, 100);

        Same(outer, plain).ShouldBeTrue();
        Same(SmoothRasterizer.Rasterize(s => Draw(s, true), 100f, 100), plain).ShouldBeTrue();
    }

    [Fact]
    public void AGlyphOver512By512_IsExact_AndLeavesNothingOnTheThread()
    {
        static void Box(IGlyphSink s, float size)
        {
            s.MoveTo(0, 0); s.LineTo(size, 0); s.LineTo(size, size * 0.5f); s.LineTo(0, size); s.Close();
        }
        var before = SmoothRasterizer.Rasterize(s => Box(s, 30), 30f, 30);
        var huge = SmoothRasterizer.Rasterize(s => Box(s, 700), 700f, 700);
        var after = SmoothRasterizer.Rasterize(s => Box(s, 30), 30f, 30);

        (huge.Width * huge.Height).ShouldBeGreaterThan(512 * 512);
        huge.Alpha[(699 * 700) + 5].ShouldBe((byte)255);
        Same(before, after).ShouldBeTrue();
    }

    [Fact]
    public void AThrowingPathProducer_LeavesNoGhostPixelsOnTheThread()
    {
        var expected = SmoothRasterizer.Rasterize(s => Draw(s, true), 50f, 100);
        Should.Throw<InvalidOperationException>(() =>
            SmoothRasterizer.Rasterize(s => { Draw(s, true); throw new InvalidOperationException(); }, 50f, 100));
        Same(SmoothRasterizer.Rasterize(s => Draw(s, true), 50f, 100), expected).ShouldBeTrue();
    }
}
