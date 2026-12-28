using BenchmarkDotNet.Attributes;
using SharpAstro.Fonts.Outlines;
using SharpAstro.Fonts.Rasterizer;
using Legacy = SharpAstro.Fonts.Reference.Msdf.MsdfRasterizer;

namespace SharpAstro.Fonts.Benchmarks;

/// <summary>
/// SDF rasterization is O(width × height × edges) — the most expensive
/// single-glyph operation. Benchmarks at multiple sizes expose the
/// quadratic scaling and are the main optimization target.
/// </summary>
[MemoryDiagnoser]
public class SdfBenchmarks
{
    private OpenTypeFont _dejaVu = null!;
    private OpenTypeFont _sourceSans = null!;
    private uint _ttGlyphA;
    private uint _ttGlyphG;
    private uint _cffGlyphA;
    private uint _cffGlyphO;
    private OpenTypeFont _notoSc = null!;
    private Action<IGlyphSink> _cubics = null!;
    private Action<IGlyphSink> _quadratics = null!;

    [GlobalSetup]
    public void Setup()
    {
        _dejaVu = OpenTypeFont.LoadFromFile(Fixtures.Path(Fixtures.DejaVuSans));
        _sourceSans = OpenTypeFont.LoadFromFile(Fixtures.Path(Fixtures.SourceSans3));

        _ttGlyphA = _dejaVu.GetGlyphId('A');
        _ttGlyphG = _dejaVu.GetGlyphId('g');
        _cffGlyphA = _sourceSans.GetGlyphId('A');
        _cffGlyphO = _sourceSans.GetGlyphId('o');

        _notoSc = OpenTypeFont.LoadFromFile(Fixtures.Path(Fixtures.NotoSansSC));
        var dense = _notoSc.GetGlyphId(0x9F8D);
        _cubics = sink => _notoSc.DrawGlyph(dense, sink);
        _quadratics = QuadraticOutline.Of(_cubics);
    }

    [Benchmark(Description = "RenderSdf 'A' TrueType")]
    [Arguments(16f)]
    [Arguments(48f)]
    public SdfBitmap SdfTT_A(float pixelsPerEm) => _dejaVu.RenderSdf(_ttGlyphA, pixelsPerEm);

    [Benchmark(Description = "RenderSdf 'g' TrueType")]
    [Arguments(16f)]
    [Arguments(48f)]
    public SdfBitmap SdfTT_g(float pixelsPerEm) => _dejaVu.RenderSdf(_ttGlyphG, pixelsPerEm);

    [Benchmark(Description = "RenderSdf 'A' CFF")]
    [Arguments(16f)]
    [Arguments(48f)]
    public SdfBitmap SdfCff_A(float pixelsPerEm) => _sourceSans.RenderSdf(_cffGlyphA, pixelsPerEm);

    // MTSDF is what the atlas renderer consumes; it layers edge coloring, per-channel
    // pseudo-distances, and the error-correction passes (winding queries + interpolation
    // sweep) on top of the base distance evaluation. 'g'/'o' are the joint-heavy round
    // glyphs that stress the y-monotone crossing counter.
    [Benchmark(Description = "RenderMtsdf 'A' TrueType")]
    [Arguments(16f)]
    [Arguments(48f)]
    public MtsdfBitmap MtsdfTT_A(float pixelsPerEm) => _dejaVu.RenderMtsdf(_ttGlyphA, pixelsPerEm);

    [Benchmark(Description = "RenderMtsdf 'g' TrueType")]
    [Arguments(16f)]
    [Arguments(48f)]
    public MtsdfBitmap MtsdfTT_g(float pixelsPerEm) => _dejaVu.RenderMtsdf(_ttGlyphG, pixelsPerEm);

    [Benchmark(Description = "RenderMtsdf 'A' CFF")]
    [Arguments(16f)]
    [Arguments(48f)]
    public MtsdfBitmap MtsdfCff_A(float pixelsPerEm) => _sourceSans.RenderMtsdf(_cffGlyphA, pixelsPerEm);

    [Benchmark(Description = "RenderMtsdf 'o' CFF")]
    [Arguments(16f)]
    [Arguments(48f)]
    public MtsdfBitmap MtsdfCff_o(float pixelsPerEm) => _sourceSans.RenderMtsdf(_cffGlyphO, pixelsPerEm);

    // A dense Chinese glyph, where nearly all the time is every edge asked at every texel: as the font has it (CFF, so
    // cubics) and with each cubic as two quadratics (what a TrueType face costs), beside the generator from before FON65.
    [Benchmark(Description = "MTSDF U+9F8D cubics")]
    [Arguments(64f)]
    public MtsdfBitmap MtsdfChineseCubics(float pixelsPerEm)
        => MsdfRasterizer.RasterizeAuto(_cubics, pixelsPerEm, _notoSc.UnitsPerEm);

    [Benchmark(Description = "MTSDF U+9F8D cubics, frozen")]
    [Arguments(64f)]
    public MtsdfBitmap MtsdfChineseCubicsFrozen(float pixelsPerEm)
        => Legacy.RasterizeAuto(_cubics, pixelsPerEm, _notoSc.UnitsPerEm);

    [Benchmark(Description = "MTSDF U+9F8D quadratics")]
    [Arguments(64f)]
    public MtsdfBitmap MtsdfChineseQuadratics(float pixelsPerEm)
        => MsdfRasterizer.RasterizeAuto(_quadratics, pixelsPerEm, _notoSc.UnitsPerEm);

    [Benchmark(Description = "MTSDF U+9F8D quadratics, frozen")]
    [Arguments(64f)]
    public MtsdfBitmap MtsdfChineseQuadraticsFrozen(float pixelsPerEm)
        => Legacy.RasterizeAuto(_quadratics, pixelsPerEm, _notoSc.UnitsPerEm);
}
