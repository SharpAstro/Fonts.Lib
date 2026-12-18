using System.Text;
using SharpAstro.Fonts.Rendering;
using SharpAstro.Fonts.Tables.Cmap;
using Shouldly;

namespace SharpAstro.Fonts.Tests.Rendering;

/// <summary>
/// A glyph with no ink still has an advance. These tests pin that: a space is an empty outline
/// whose <c>hmtx</c> advance is the whole reason it exists, so the rasterizer must carry that
/// advance out even though there are no pixels to carry with it.
///
/// <para>The bug this locks down: every rasterize entry point bailed out with <c>default</c> on an
/// empty outline, dropping the advance. Whitespace drawn by codepoint papered over it by borrowing
/// the <c>'n'</c> glyph's advance, but a shaped run addresses glyphs by <em>id</em> (a shaper emits
/// the real space glyph, not a codepoint) and that path had nothing to borrow, so it advanced the
/// pen by zero and ran every word of shaped text together.</para>
///
/// <para>The facts that need DIR.Lib's <c>SdfFontAtlas</c> or <c>RgbaImageRenderer</c> stay in DIR.Lib's
/// <c>WhitespaceAdvanceTests</c>.</para>
/// </summary>
public sealed class WhitespaceAdvanceTests : IDisposable
{
    private static readonly string FontPath = Fixtures.Path(Fixtures.DejaVuSans);

    private readonly ManagedFontRasterizer _rasterizer = new();

    public void Dispose() => _rasterizer.Dispose();

    /// <summary>The font's own glyph id for U+0020, resolved the way a shaper would.</summary>
    private uint SpaceGid =>
        _rasterizer.ResolveGlyphIdentity(FontPath, new Rune(' '), charCode: -1, GlyphMapHint.Auto).Gid;

    private const float Size = 64f;

    [Fact]
    public void TheSpaceGlyphHasItsOwnGlyphId()
        // Everything below addresses the space by id, so a font that maps it to .notdef would make
        // these tests vacuous rather than failing.
        => SpaceGid.ShouldBeGreaterThan(0u);

    [Fact]
    public void AnInkFreeGlyphKeepsItsAdvance_Mtsdf()
    {
        var space = _rasterizer.RasterizeGlyphMtsdfByGid(FontPath, Size, SpaceGid);

        space.Width.ShouldBe(0, "a space has no ink");
        space.Height.ShouldBe(0);
        space.AdvanceX.ShouldBeGreaterThan(0f, "but it still moves the pen");
    }

    [Fact]
    public void AnInkFreeGlyphKeepsItsAdvance_Sdf()
    {
        // No by-gid SDF entry point exists, so this goes in by codepoint, the same RenderSdf tail
        // either way.
        var space = _rasterizer.RasterizeGlyphSdf(FontPath, Size, new Rune(' '));

        space.Width.ShouldBe(0);
        space.AdvanceX.ShouldBeGreaterThan(0f);
    }

    [Fact]
    public void AnInkFreeGlyphKeepsItsAdvance_Bitmap()
    {
        var space = _rasterizer.RasterizeGlyphByGid(FontPath, Size, SpaceGid);

        space.Width.ShouldBe(0);
        space.AdvanceX.ShouldBeGreaterThan(0f);
    }

    [Fact]
    public void TheAdvanceIsTheFontsOwn_ReadStraightFromHmtx()
    {
        _rasterizer.TryGetOpenTypeFont(FontPath, out var font).ShouldBeTrue();
        var expected = font.Hmtx!.GetAdvanceWidth(SpaceGid) * Size / font.UnitsPerEm;

        _rasterizer.RasterizeGlyphMtsdfByGid(FontPath, Size, SpaceGid).AdvanceX
            .ShouldBe(expected, tolerance: 0.001f);
    }

    [Fact]
    public void TheAdvanceIsNotBorrowedFromTheNGlyph()
    {
        // 'n' is the glyph the codepoint path used to borrow an advance from. A space is far narrower,
        // so pinning the gap is what catches a regression back to the borrowed metric, and asserting
        // both ends keeps the test from passing on a zero advance, which is less than anything.
        var space = _rasterizer.RasterizeGlyphMtsdfByGid(FontPath, Size, SpaceGid).AdvanceX;
        var en = _rasterizer.RasterizeGlyphMtsdf(FontPath, Size, new Rune('n')).AdvanceX;

        en.ShouldBeGreaterThan(0f);
        space.ShouldBeInRange(en * 0.2f, en * 0.75f,
            $"DejaVu Sans space ({space:F2}px) sits well below 'n' ({en:F2}px) at {Size}px");
    }

    [Fact]
    public void AGenuinelyMissingGlyphStillHasNoAdvance()
        // The empty-outline relaxation must not turn "this font has no such glyph" into a phantom
        // space: gid 0 is .notdef and stays a hard miss.
        => _rasterizer.RasterizeGlyphMtsdfByGid(FontPath, Size, 0).AdvanceX.ShouldBe(0f);
}
