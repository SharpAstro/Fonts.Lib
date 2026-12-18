using SharpAstro.Fonts.Rendering;
using Shouldly;

namespace SharpAstro.Fonts.Tests.Rendering;

/// <summary>
/// The rasterizer's footprint counter, and the face metrics a baseline is seated from: both read straight from the
/// rasterizer, so they are pinned here. In memory, no waits.
/// </summary>
public sealed class RasterizerFootprintAndMetricsTests
{
    private static readonly string FontPath = Fixtures.Path(Fixtures.DejaVuSans);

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
}
