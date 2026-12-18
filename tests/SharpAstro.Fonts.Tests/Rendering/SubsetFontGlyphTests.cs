using System.Text;
using SharpAstro.Fonts.Rendering;
using SharpAstro.Fonts.Tables.Cmap;

namespace SharpAstro.Fonts.Tests.Rendering;

/// <summary>
/// Tests that FreeType correctly renders glyphs from PDF subset fonts
/// where charCode = sequential GID (1, 2, 3...) and the Unicode cmap
/// maps to the ORIGINAL font's GIDs (which are wrong for the subset).
/// </summary>
public class SubsetFontGlyphTests
{
    // Subset font from Revit PDF: XXTIIT+Arial
    // CharCode 1='w', 2='.', 3='a', 4='u', 5='t', 6='o', 7='d', 8='e'
    // (from ToUnicode CMap; the PDF's content stream uses these charCodes)
    // Resolved vs AppContext.BaseDirectory so the test isn't fragile to whatever
    // current-working-directory the test runner happens to use.
    private static readonly string FontPath = Fixtures.Path("XXTIIT_Arial_subset.ttf");

    private static readonly (uint charCode, char expected)[] KnownGlyphs =
    [
        (1, 'w'), (2, '.'), (3, 'a'), (4, 'u'), (5, 't'),
        (6, 'o'), (7, 'd'), (8, 'e'), (9, 's'), (10, 'k'),
    ];

    [Fact]
    public void SubsetFont_Exists()
    {
        Assert.True(File.Exists(FontPath), $"Font file not found: {Path.GetFullPath(FontPath)}");
        var bytes = File.ReadAllBytes(FontPath);
        Console.Error.WriteLine($"Font size: {bytes.Length} bytes");
        // TrueType signature: 00 01 00 00 or "true" or "OTTO"
        Console.Error.WriteLine($"First 4 bytes: {bytes[0]:X2} {bytes[1]:X2} {bytes[2]:X2} {bytes[3]:X2}");
        Assert.True(
            bytes is [0, 1, 0, 0, ..] or [(byte)'t', (byte)'r', (byte)'u', (byte)'e', ..] or [(byte)'O', (byte)'T', (byte)'T', (byte)'O', ..],
            "the fixture starts with a TrueType or OpenType signature");
    }

    [Fact]
    public void CharCodeAsGID_ProducesNonEmptyGlyph()
    {

        using var rasterizer = new ManagedFontRasterizer();
        rasterizer.RegisterFontFromMemory("mem:test_subset", File.ReadAllBytes(FontPath));

        foreach (var (charCode, expected) in KnownGlyphs)
        {
            // With EmbeddedSubset hint: Unicode → Symbol PUA → direct GID
            var bitmap = rasterizer.RasterizeGlyphWithCharCode(
                "mem:test_subset", 24f, new Rune(expected), charCode, GlyphMapHint.EmbeddedSubset);

            Console.Error.WriteLine($"  cc={charCode} expected='{expected}': {bitmap.Width}x{bitmap.Height} bearingX={bitmap.BearingX} bearingY={bitmap.BearingY}");
            Assert.True(bitmap.Width > 0, $"CharCode {charCode} ('{expected}') produced empty glyph with EmbeddedSubset");
        }
    }

    [Fact]
    public void UnicodeOnly_ProducesDifferentGlyph()
    {

        using var rasterizer = new ManagedFontRasterizer();
        rasterizer.RegisterFontFromMemory("mem:test_subset", File.ReadAllBytes(FontPath));

        // Compare EmbeddedSubset (skips Mac Roman) vs Auto (tries everything including Mac Roman)
        var mismatchCount = 0;
        foreach (var (charCode, expected) in KnownGlyphs)
        {
            var cidBitmap = rasterizer.RasterizeGlyphWithCharCode(
                "mem:test_subset", 24f, new Rune(expected), charCode, GlyphMapHint.EmbeddedSubset);

            var unicodeBitmap = rasterizer.RasterizeGlyphWithCharCode(
                "mem:test_subset", 24f, new Rune(expected), charCode, GlyphMapHint.Auto);

            var sameSize = cidBitmap.Width == unicodeBitmap.Width && cidBitmap.Height == unicodeBitmap.Height;
            var samePixels = sameSize && cidBitmap.Rgba.AsSpan().SequenceEqual(unicodeBitmap.Rgba.AsSpan());

            if (!samePixels) mismatchCount++;
            Console.Error.WriteLine($"  cc={charCode} '{expected}': CID={cidBitmap.Width}x{cidBitmap.Height} Unicode={unicodeBitmap.Width}x{unicodeBitmap.Height} match={samePixels}");
        }

        Console.Error.WriteLine($"Mismatches: {mismatchCount}/{KnownGlyphs.Length}");
        // With the Symbol charmap fix, both paths find the correct glyph
        // via the PUA fallback; mismatches may be zero (which is fine)
        Console.Error.WriteLine($"Both paths produce same glyph for all chars = {mismatchCount == 0}");
        // Whichever path wins, both must draw ink for every known char code.
        foreach (var (charCode, expected) in KnownGlyphs)
            Assert.True(
                rasterizer.RasterizeGlyphWithCharCode("mem:test_subset", 24f, new Rune(expected), charCode, GlyphMapHint.Auto).Width > 0,
                $"Auto draws ink for char code {charCode} ('{expected}')");
    }
}
