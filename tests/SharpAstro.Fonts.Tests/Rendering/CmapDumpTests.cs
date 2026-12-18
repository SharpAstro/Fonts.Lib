using System.Text;
using SharpAstro.Fonts.Rendering;
using SharpAstro.Fonts.Tables.Cmap;

namespace SharpAstro.Fonts.Tests.Rendering;

/// <summary>
/// Subset-font glyph selection. Each of these three fixtures exists because of a real customer
/// subset-rendering bug; the first test locks in the invariant that guards those regressions, and
/// DIR.Lib's opt-in dump (CompareAllHints, which wrote to temp) first mapped out per-code behaviour and is not ported.
/// </summary>
public class CmapDumpTests
{
    [Theory]
    [InlineData("XXTIIT_Arial_subset.ttf")]
    [InlineData("Tahoma_subset.ttf")]
    [InlineData("ISOCPEUR_subset.ttf")]
    public void SubsetFont_LowCharCodes_RenderUnderEmbeddedSubsetHint(string fontFile)
    {
        // PDF subset fonts address glyphs by char code through the embedded (often (3,0) symbol)
        // cmap, not by Unicode; a regression in that path blanks the text (Width 0). The low char
        // codes are the dense, always-inked range in all three fixtures; assert each renders a
        // non-empty glyph under the EmbeddedSubset hint. (Higher codes are genuinely hint-dependent,
        // which is what DIR.Lib's CompareAllHints dump explored, so they're not asserted.)
        var fontPath = Fixtures.Path(fontFile);
        using var rasterizer = new ManagedFontRasterizer();
        var fontId = $"mem:{fontFile}";
        rasterizer.RegisterFontFromMemory(fontId, File.ReadAllBytes(fontPath)).ShouldBeTrue();

        for (uint cc = 1; cc <= 10; cc++)
        {
            var bmp = rasterizer.RasterizeGlyphWithCharCode(fontId, 24f, new Rune('?'), cc, GlyphMapHint.EmbeddedSubset);
            bmp.Width.ShouldBeGreaterThan(0, $"{fontFile} cc={cc} under EmbeddedSubset");
            bmp.Height.ShouldBeGreaterThan(0, $"{fontFile} cc={cc} under EmbeddedSubset");
        }
    }
}
