using SharpAstro.Fonts.Rendering;
using SharpAstro.Fonts.Tables.Cmap;
using Shouldly;

namespace SharpAstro.Fonts.Tests.Rendering;

/// <summary>
/// The rasterizer's footprint counters (fonts loaded, and the glyph identity memo under its cap), and the face metrics a
/// baseline is seated from: all read straight from the rasterizer, so they are pinned here. In memory, no waits.
/// </summary>
public sealed class RasterizerFootprintAndMetricsTests
{
    private static readonly string FontPath = Fixtures.Path(Fixtures.DejaVuSans);

    private static readonly string[] Strings =
    [
        "Pilot Buddy", "Mount connected", "Guiding: RMS 0.62 arcsec",
        "Exposure 120 s, gain 100, offset 30, binning 2x2",
        "The quick brown fox jumps over the lazy dog. Sphinx of black quartz, judge my vow! "
            + "Pack my box with five dozen liquor jugs 0123456789.",
        "Start", "Stop", "Settings", "Cancel", "OK", "Focus: HFR 2.31", "Temp -10.2 °C",
    ];

    [Fact]
    public void Rasterizer_CountsFontsLoaded()
    {
        using var rasterizer = new ManagedFontRasterizer();
        rasterizer.Footprint.ShouldBe(default);
        rasterizer.RasterizeGlyph(FontPath, 16f, new System.Text.Rune('A'));
        rasterizer.Footprint.Fonts.ShouldBe(1);
    }

    /// <summary>
    /// <see cref="ManagedFontRasterizer.GetVerticalMetrics"/> reports a positive rise and a positive depth,
    /// scaling with the size, since every caller converts through the requested pixel size.
    /// </summary>
    [Fact]
    public void FaceMetricsAreAPositiveRiseAndDepthThatScaleWithSize()
    {
        using var rasterizer = new ManagedFontRasterizer();

        var at24 = rasterizer.GetVerticalMetrics(FontPath, 24f);
        var at48 = rasterizer.GetVerticalMetrics(FontPath, 48f);

        at24.ShouldNotBeNull("DejaVuSans declares an hhea table");
        at48.ShouldNotBeNull();

        at24.Value.Ascent.ShouldBeGreaterThan(0f);
        at24.Value.Descent.ShouldBeGreaterThan(0f, "descent is reported as a depth, not as hhea's negative");
        at48.Value.Ascent.ShouldBe(at24.Value.Ascent * 2f, tolerance: 0.01f);
        at48.Value.Descent.ShouldBe(at24.Value.Descent * 2f, tolerance: 0.01f);
    }

    /// <summary>
    /// A rasterizer with <see cref="ManagedFontRasterizer.IdentityMemoMaxEntries"/> set keeps its identity memo within
    /// the cap (<see cref="RasterizerFootprint.IdentityMemoEntries"/>) and still resolves every rune to the identity an
    /// uncapped one does; the uncapped one keeps one entry per distinct rune.
    /// </summary>
    [Fact]
    public void CappedRasterizer_IdentityMemoStaysWithinCapAndResolvesTheSame()
    {
        const int cap = 20;
        using var capped = new ManagedFontRasterizer { IdentityMemoMaxEntries = cap };
        using var plain = new ManagedFontRasterizer();
        var runes = Strings.SelectMany(s => s.EnumerateRunes()).Distinct().ToList();
        runes.Count.ShouldBeGreaterThan(cap);
        for (var pass = 0; pass < 2; pass++)
            foreach (var rune in runes)
            {
                var a = capped.ResolveGlyphIdentity(FontPath, rune, 0, GlyphMapHint.Auto);
                a.ShouldBe(plain.ResolveGlyphIdentity(FontPath, rune, 0, GlyphMapHint.Auto));
                capped.Footprint.IdentityMemoEntries.ShouldBeLessThanOrEqualTo(cap);
            }
        plain.Footprint.IdentityMemoEntries.ShouldBe(runes.Count);
    }
}
