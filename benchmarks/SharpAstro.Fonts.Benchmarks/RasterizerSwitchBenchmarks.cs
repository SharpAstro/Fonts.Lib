using BenchmarkDotNet.Attributes;
using SharpAstro.Fonts.Outlines;
using SharpAstro.Fonts.Rasterizer;
using SharpAstro.Fonts.Reference;

namespace SharpAstro.Fonts.Benchmarks;

/// <summary>
/// The scan converter SmoothRasterizer had until Fonts.Lib 3.2 (LegacySmoothRasterizer, the file the tests keep as
/// the reference) against SmoothRasterizer as an adapter over SharpAstro.Raster's sweep, on the same work: each glyph's
/// path is recorded once and replayed into either, so both pay for the sink calls, the flattening, the edges and the
/// bitmap, and neither for decoding the font. A run of Latin text in DejaVu Sans and of kanji and kana in Noto Sans JP,
/// at the sizes a UI and a page draw.
/// </summary>
[MemoryDiagnoser]
public class RasterizerSwitchBenchmarks
{
    private const string Latin = "The quick brown fox jumps over the lazy dog. 0123456789 ÀÉÖÜßàéöüçñ";
    private const string Japanese = "日本語の文章を書く漢字東京大学電話機械図書館あいうえおアイウエオ";

    private (RecordedPath Path, int UnitsPerEm)[] _glyphs = [];

    [Params(12, 24, 48, 96, 512, 1024)]
    public float PixelsPerEm { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        var glyphs = new List<(RecordedPath, int)>();
        foreach (var (file, text) in new[] { (Fixtures.DejaVuSans, Latin), (Fixtures.NotoSansJP, Japanese) })
        {
            var font = OpenTypeFont.LoadFromFile(Fixtures.Path(file));
            foreach (var gid in text.EnumerateRunes().Select(r => font.GetGlyphId((uint)r.Value)).Where(g => g != 0).Distinct())
            {
                var path = new RecordedPath();
                font.DrawGlyph(gid, path);
                glyphs.Add((path, font.UnitsPerEm));
            }
        }
        _glyphs = [.. glyphs];
    }

    [Benchmark(Baseline = true, Description = "old scan converter")]
    public int Legacy()
    {
        var area = 0;
        foreach (var (path, unitsPerEm) in _glyphs)
        {
            var bitmap = LegacySmoothRasterizer.Rasterize(path.Replay, PixelsPerEm, unitsPerEm);
            area += bitmap.Width * bitmap.Height;
        }
        return area;
    }

    [Benchmark(Description = "over Raster's sweep")]
    public int Adapter()
    {
        var area = 0;
        foreach (var (path, unitsPerEm) in _glyphs)
        {
            var bitmap = SmoothRasterizer.Rasterize(path.Replay, PixelsPerEm, unitsPerEm);
            area += bitmap.Width * bitmap.Height;
        }
        return area;
    }

    /// <summary>A glyph's path commands, kept to be played into a sink again.</summary>
    private sealed class RecordedPath : IGlyphSink
    {
        private readonly List<(byte Op, float A, float B, float C, float D, float E, float F)> _ops = [];

        public void MoveTo(float x, float y) => _ops.Add((0, x, y, 0, 0, 0, 0));
        public void LineTo(float x, float y) => _ops.Add((1, x, y, 0, 0, 0, 0));
        public void QuadTo(float cx, float cy, float x, float y) => _ops.Add((2, cx, cy, x, y, 0, 0));
        public void CubicTo(float c1x, float c1y, float c2x, float c2y, float x, float y) => _ops.Add((3, c1x, c1y, c2x, c2y, x, y));
        public void Close() => _ops.Add((4, 0, 0, 0, 0, 0, 0));

        public void Replay(IGlyphSink sink)
        {
            foreach (var (op, a, b, c, d, e, f) in _ops)
            {
                switch (op)
                {
                    case 0: sink.MoveTo(a, b); break;
                    case 1: sink.LineTo(a, b); break;
                    case 2: sink.QuadTo(a, b, c, d); break;
                    case 3: sink.CubicTo(a, b, c, d, e, f); break;
                    default: sink.Close(); break;
                }
            }
        }
    }
}
