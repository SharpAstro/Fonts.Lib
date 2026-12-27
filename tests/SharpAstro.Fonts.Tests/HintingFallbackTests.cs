using SharpAstro.Fonts.Hinting;

namespace SharpAstro.Fonts.Tests;

/// <summary>
/// The safety net of issue #62: a hinted outline whose top or bottom is further than
/// <see cref="HintingPipeline.MaxVerticalMovePx"/> from the plain one is dropped for the plain one.
///
/// <para>The glyphs are torn on purpose: the program of the Patrick Hand subset's <c>n</c> is overwritten, in a copy of
/// the font's bytes, by one that sets one point's height.</para>
/// </summary>
public class HintingFallbackTests
{
    private const int Ppem = 40;
    private const int Limit = HintingPipeline.MaxVerticalMovePx * 64;   // F26.6

    [Theory]
    [InlineData(true, Limit, true)]
    [InlineData(true, Limit + 1, false)]
    [InlineData(false, Limit, true)]
    [InlineData(false, Limit + 1, false)]
    public void AHintedOutline_IsKeptUpToTheLimit_AndDroppedBeyondIt(bool atTheTop, int by, bool kept)
    {
        var (font, gid, target) = Torn(atTheTop, by);

        var hinted = font.LoadHintedOutline(gid, Ppem);

        if (kept)
        {
            var y = hinted.ShouldNotBeNull().Y.ToArray();
            (atTheTop ? y.Max() : y.Min()).ShouldBe(target, "the program did not move the point");
        }
        else
        {
            hinted.ShouldBeNull();
        }
        font.HintingFallbacks.ContainsKey((gid, Ppem)).ShouldBe(!kept);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ATornGlyph_IsDrawnAsItsUnhintedSelf(bool atTheTop)
    {
        var (font, gid, _) = Torn(atTheTop, 2 * Limit);
        var plain = font.RenderGlyph(gid, Ppem);

        // Twice: the second draw takes the remembered verdict.
        for (var draw = 0; draw < 2; draw++)
        {
            var hinted = font.RenderGlyphHinted(gid, Ppem);

            (hinted.Width, hinted.Height, hinted.Left, hinted.Top)
                .ShouldBe((plain.Width, plain.Height, plain.Left, plain.Top));
            hinted.Alpha.ShouldBe(plain.Alpha);
        }
    }

    /// <summary>The subset with the program of <c>n</c> replaced by one that sets its highest point
    /// <paramref name="by"/> (F26.6) above the plain top, or its lowest that far below the plain bottom.</summary>
    private static (OpenTypeFont Font, uint Gid, int Target) Torn(bool atTheTop, int by)
    {
        var bytes = File.ReadAllBytes(Fixtures.Path(Fixtures.PatrickHand_Subset));
        var gid = OpenTypeFont.Load(bytes).GetGlyphId('n');
        var program = OpenTypeFont.Load(bytes).LoadGlyphOutline(gid).Instructions.ShouldNotBeNull();
        var at = bytes.AsSpan().IndexOf(program);
        at.ShouldBeGreaterThan(0);

        // All zeros is SVTCA[y] over and over: nothing moves, so this gives the plain points as the pipeline scales them.
        var still = bytes.ToArray();
        still.AsSpan(at, program.Length).Clear();
        var plain = OpenTypeFont.Load(still).LoadHintedOutline(gid, Ppem).ShouldNotBeNull().Y.ToArray();
        var extreme = atTheTop ? plain.Max() : plain.Min();
        var point = Array.IndexOf(plain, extreme);
        var target = atTheTop ? extreme + by : extreme - by;

        // SVTCA[y], PUSHW[2] point target, SCFS. The zeros after it do nothing.
        byte[] tear = [0x00, 0xB9, 0, checked((byte)point), (byte)(target >> 8), (byte)target, 0x48];
        program.Length.ShouldBeGreaterThanOrEqualTo(tear.Length);
        tear.CopyTo(still.AsSpan(at));
        return (OpenTypeFont.Load(still), gid, target);
    }
}
