using System.Numerics;
using SharpAstro.Fonts.Outlines;
using SharpAstro.Fonts.Rasterizer;
using SharpAstro.Fonts.Scenes;
using SharpAstro.Svg;
using SharpAstro.VectorGraphics;
using Raster = SharpAstro.Raster;

namespace SharpAstro.Fonts.Tests;

/// <summary>
/// Holds <see cref="SmoothRasterizer"/> against SharpAstro.Raster's <see cref="Raster.PolygonRasterizer"/>, the question
/// before one is made an adapter over the other. Both sample 4 sub-scanlines per pixel row with exact coverage at the
/// span ends and fill non-zero or even-odd, but they were written apart, and only the Raster one got DIR.Lib 12.8's
/// speed-ups (a sweep that carries its active edges from row to row, where this one tests every edge on every
/// sub-scanline).
/// <para>
/// Each is given the same straight edges in device pixels, y down, and the same fill rule, so a difference is the scan
/// conversion's alone: glyphs of Latin, Japanese and Arabic faces and the outlines of two colour fonts, flattened here
/// once; and the fills and stroke outlines of DIR.Lib's 29 icons, made by <see cref="SceneRasterizer"/> exactly as it
/// draws them. Coverage becomes a byte as <see cref="SmoothRasterizer"/> makes it (clamped, times 255, rounded).
/// </para>
/// <para>
/// The report goes out as xunit diagnostic messages (on in xunit.runner.json), which the CI log shows: how many pixels
/// differ and by how many levels. The result is pinned too: no pixel off by more than one level, under 100 per million
/// off at all, with the paths whole in their canvas and cut off by it. Time is not measured here.
/// </para>
/// </summary>
public sealed class RasterizerComparisonTests
{
    /// <summary>One path to fill: its contours as flat x,y pairs and where each starts (in points), on a canvas that holds it.</summary>
    private sealed record Case(string Group, float[] Points, int[] Starts, int Width, int Height, bool EvenOdd);

    /// <summary>Flattens what is drawn into it to straight contours, through <paramref name="map"/> into device pixels.</summary>
    private sealed class Polylines(Func<float, float, Vector2> map) : IGlyphSink
    {
        public List<List<Vector2>> Contours { get; } = [];
        private List<Vector2>? _current;
        private Vector2 _last;

        public void MoveTo(float x, float y)
        {
            Close();
            _last = map(x, y);
            _current = [_last];
        }

        public void LineTo(float x, float y)
        {
            _last = map(x, y);
            _current?.Add(_last);
        }

        public void QuadTo(float cx, float cy, float x, float y)
        {
            var p0 = _last;
            var c = map(cx, cy);
            var p = map(x, y);
            var n = Pieces((p0 - 2 * c + p).Length());
            for (var i = 1; i <= n; i++)
            {
                var t = i / (float)n;
                var u = 1 - t;
                _current?.Add((u * u * p0) + (2 * u * t * c) + (t * t * p));
            }
            _last = p;
        }

        public void CubicTo(float c1x, float c1y, float c2x, float c2y, float x, float y)
        {
            var p0 = _last;
            var c1 = map(c1x, c1y);
            var c2 = map(c2x, c2y);
            var p = map(x, y);
            var n = Pieces(1.5f * MathF.Max((p0 - 2 * c1 + c2).Length(), (c1 - 2 * c2 + p).Length()));
            for (var i = 1; i <= n; i++)
            {
                var t = i / (float)n;
                var u = 1 - t;
                _current?.Add((u * u * u * p0) + (3 * u * u * t * c1) + (3 * u * t * t * c2) + (t * t * t * p));
            }
            _last = p;
        }

        public void Close()
        {
            if (_current is { Count: >= 3 })
            {
                Contours.Add(_current);
            }
            _current = null;
        }

        /// <summary>Enough pieces that a curve of this second difference stays within about 0.05 px of them.</summary>
        private static int Pieces(float secondDifference) => Math.Clamp((int)MathF.Ceiling(MathF.Sqrt(secondDifference / 0.4f)), 1, 64);
    }

    /// <summary>The flattened contours moved so the path starts 2 px and a fraction in from the canvas corner, as a case.</summary>
    private static Case? ToCase(string group, Polylines lines, bool evenOdd)
    {
        lines.Close();
        if (lines.Contours.Count == 0)
        {
            return null;
        }

        var min = new Vector2(float.MaxValue);
        var max = new Vector2(float.MinValue);
        foreach (var contour in lines.Contours)
        {
            foreach (var p in contour)
            {
                min = Vector2.Min(min, p);
                max = Vector2.Max(max, p);
            }
        }

        var shift = new Vector2(2.37f - MathF.Floor(min.X), 2.71f - MathF.Floor(min.Y));
        var points = new List<float>();
        var starts = new List<int>();
        foreach (var contour in lines.Contours)
        {
            starts.Add(points.Count / 2);
            foreach (var p in contour)
            {
                points.Add(p.X + shift.X);
                points.Add(p.Y + shift.Y);
            }
        }

        var width = (int)MathF.Ceiling(max.X + shift.X) + 2;
        var height = (int)MathF.Ceiling(max.Y + shift.Y) + 2;
        return new Case(group, [.. points], [.. starts], width, height, evenOdd);
    }

    private static IEnumerable<Case> Glyphs(string group, string fontFile, uint[] glyphIds, float[] sizes)
    {
        var font = OpenTypeFont.LoadFromFile(Fixtures.Path(fontFile));
        foreach (var size in sizes)
        {
            var scale = size / font.UnitsPerEm;
            foreach (var gid in glyphIds)
            {
                var lines = new Polylines((x, y) => new Vector2(x * scale, -y * scale));
                font.DrawGlyph(gid, lines);
                if (ToCase(group, lines, evenOdd: false) is { } made)
                {
                    yield return made;
                }
            }
        }
    }

    private static uint[] GlyphsOf(string fontFile, string text)
    {
        var font = OpenTypeFont.LoadFromFile(Fixtures.Path(fontFile));
        return text.EnumerateRunes().Select(r => font.GetGlyphId((uint)r.Value)).Where(g => g != 0).Distinct().ToArray();
    }

    private static uint[] FirstGlyphs(string fontFile, int most)
    {
        var font = OpenTypeFont.LoadFromFile(Fixtures.Path(fontFile));
        return Enumerable.Range(1, Math.Min(most, font.NumGlyphs - 1)).Select(g => (uint)g).ToArray();
    }

    /// <summary>Every fill and stroke outline of every shape of every icon, as <see cref="SceneRasterizer"/> makes them.</summary>
    private static IEnumerable<Case> Icons(float[] sizes)
    {
        var files = Directory.GetFiles(Fixtures.Path("Icons"), "*.svg").OrderBy(f => f, StringComparer.Ordinal).ToArray();
        files.Length.ShouldBe(29, "premise: DIR.Lib's icon set");
        foreach (var file in files)
        {
            var scene = SvgReader.Parse(File.ReadAllText(file)).Scene;
            foreach (var size in sizes)
            {
                var sceneToPixels = Matrix3x2.CreateScale(size / scene.Width);
                foreach (var shape in Shapes(scene.Nodes))
                {
                    var toPixels = shape.Transform * sceneToPixels;
                    if (shape.Fill is { } fill)
                    {
                        var lines = new Polylines((x, y) => new Vector2(x, y));
                        SceneRasterizer.Emit(shape.Path, toPixels, lines, closeOpen: true);
                        if (ToCase("icons", lines, fill.Rule == FillRule.EvenOdd) is { } made)
                        {
                            yield return made;
                        }
                    }
                    if (shape.Stroke is { } stroke)
                    {
                        var lines = new Polylines((x, y) => new Vector2(x, y));
                        SceneRasterizer.StrokeInto(shape.Path, stroke, toPixels, lines);
                        if (ToCase("icons", lines, evenOdd: false) is { } made)
                        {
                            yield return made;
                        }
                    }
                }
            }
        }
    }

    private static IEnumerable<VectorShape> Shapes(IEnumerable<VectorNode> nodes)
    {
        foreach (var node in nodes)
        {
            if (node is VectorShape shape)
            {
                yield return shape;
            }
            else if (node is VectorGroup group)
            {
                foreach (var inner in Shapes(group.Children))
                {
                    yield return inner;
                }
            }
        }
    }

    private static readonly float[] LatinSizes = [9, 12, 16, 24, 48, 96];
    private static readonly float[] JapaneseSizes = [12, 24, 48];
    private static readonly float[] ArabicSizes = [16, 32];
    private static readonly float[] ColourSizes = [24, 64];
    private static readonly float[] IconSizes = [16, 24, 32, 48];

    private static List<Case> Corpus()
    {
        const string latin = "!\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~ÀÉÖÜßàéöüçñ";
        const string japanese = "日本語の文章を書く漢字東京大学電話機械図書館私達自分時間世界言葉あいうえおかきくけこアイウエオカキクケコ";
        const string arabic = "ابتثجحخدذرزسشصضطظعغفقكلمنهوي";
        var cases = new List<Case>();
        cases.AddRange(Glyphs("latin", Fixtures.DejaVuSans, GlyphsOf(Fixtures.DejaVuSans, latin), LatinSizes));
        cases.AddRange(Glyphs("latin", Fixtures.NotoSans, GlyphsOf(Fixtures.NotoSans, latin), LatinSizes));
        cases.AddRange(Glyphs("japanese", Fixtures.NotoSansJP, GlyphsOf(Fixtures.NotoSansJP, japanese), JapaneseSizes));
        cases.AddRange(Glyphs("arabic", "NotoSansArabic-Regular.ttf", GlyphsOf("NotoSansArabic-Regular.ttf", arabic), ArabicSizes));
        cases.AddRange(Glyphs("colour", Fixtures.Noto_COLRv1, FirstGlyphs(Fixtures.Noto_COLRv1, 400), ColourSizes));
        cases.AddRange(Glyphs("colour", Fixtures.BabelStoneXiangqiColour, FirstGlyphs(Fixtures.BabelStoneXiangqiColour, 400), ColourSizes));
        cases.AddRange(Icons(IconSizes));
        return cases;
    }

    private static byte Level(float coverage) => (byte)((Math.Clamp(coverage, 0f, 1f) * 255f) + 0.5f);

    private static void Replay(Case c, IGlyphSink sink)
    {
        for (var k = 0; k < c.Starts.Length; k++)
        {
            var from = c.Starts[k];
            var to = k + 1 < c.Starts.Length ? c.Starts[k + 1] : c.Points.Length / 2;
            sink.MoveTo(c.Points[from * 2], c.Points[(from * 2) + 1]);
            for (var i = from + 1; i < to; i++)
            {
                sink.LineTo(c.Points[i * 2], c.Points[(i * 2) + 1]);
            }
            sink.Close();
        }
    }

    private static float[] Smooth(Case c)
    {
        var coverage = new float[c.Width * c.Height];
        SmoothRasterizer.CoverageInto(sink => Replay(c, sink), c.Width, c.Height, c.EvenOdd, coverage, out _, out _, out _, out _);
        return coverage;
    }

    private static Raster.CoverageMask Polygon(Raster.PolygonRasterizer rasterizer, Case c)
    {
        var mask = new Raster.CoverageMask(c.Width, c.Height);
        rasterizer.FillInto(mask, c.Points, c.Starts, c.EvenOdd);
        return mask;
    }

    private sealed class Tally
    {
        public int Cases;
        public long Covered;
        public long Differ;
        public long DifferByOne;
        public int MostLevels;
        public float MostCoverage;

        public void Count(float a, float b)
        {
            var la = Level(a);
            var lb = Level(b);
            if (la != 0 || lb != 0) Covered++;
            if (la == lb) return;
            Differ++;
            var levels = Math.Abs(la - lb);
            if (levels == 1) DifferByOne++;
            MostLevels = Math.Max(MostLevels, levels);
            MostCoverage = MathF.Max(MostCoverage, MathF.Abs(a - b));
        }
    }

    private static void Report(string line)
    {
        TestContext.Current.SendDiagnosticMessage("RASTER-CMP " + line);
        TestContext.Current.TestOutputHelper?.WriteLine(line);
    }

    /// <summary>Every case through both, byte for byte, per group and in all; the label says which set in the log.</summary>
    private static SortedDictionary<string, Tally> Compare(string label, IReadOnlyList<Case> cases)
    {
        var rasterizer = new Raster.PolygonRasterizer();
        var tallies = new SortedDictionary<string, Tally>(StringComparer.Ordinal) { ["all"] = new() };
        foreach (var c in cases)
        {
            var smooth = Smooth(c);
            var polygon = Polygon(rasterizer, c);
            if (!tallies.TryGetValue(c.Group, out var group))
            {
                tallies[c.Group] = group = new();
            }
            var all = tallies["all"];
            group.Cases++;
            all.Cases++;

            for (var y = 0; y < c.Height; y++)
            {
                var row = polygon.Row(y);
                for (var x = 0; x < c.Width; x++)
                {
                    var a = smooth[(y * c.Width) + x];
                    var b = row[x];
                    group.Count(a, b);
                    all.Count(a, b);
                }
            }
        }

        foreach (var (name, t) in tallies)
        {
            Report($"pixels {label} / {name}: {t.Cases} cases, {t.Covered} covered pixels, {t.Differ} differ "
                + $"({(t.Covered == 0 ? 0 : 1e6 * t.Differ / t.Covered):F1} per million), {t.DifferByOne} of them by one level, "
                + $"most {t.MostLevels} levels, most coverage difference {t.MostCoverage:G3}");
        }
        return tallies;
    }

    /// <summary>
    /// What was measured (2,464 cases: 3 of 708,861 covered pixels differ, by one level) is pinned with room: no pixel
    /// differs by more than one level and fewer than 100 per million differ. Timing is not measured here: the two were
    /// never timed on like work as the work of an adapter would be (a fresh instance, the edges collected
    /// inside the timed region), and a stopwatch inside a parallel test run says little; that belongs in the benchmarks.
    /// </summary>
    [Fact]
    public void TheTwoRasterizersGiveTheSamePixelsOnTheSameEdges()
    {
        var cases = Corpus();
        cases.Count.ShouldBeGreaterThan(2_000, "premise: the corpus was built");

        var all = Compare("whole corpus", cases)["all"];
        all.Covered.ShouldBeGreaterThan(100_000, "premise: the corpus covers pixels");
        all.MostLevels.ShouldBeLessThanOrEqualTo(1, "no pixel differs by more than one level");
        (1e6 * all.Differ / all.Covered).ShouldBeLessThan(100, "fewer than 100 pixels per million differ");
    }

    /// <summary>
    /// The same paths shifted so that they run past each edge of a canvas smaller than they are, as SceneRasterizer's
    /// whole-scene canvas and clip regions cut them: the two sweeps clamp in different places, so this holds them
    /// to the same pixels where the canvas cuts the path off.
    /// </summary>
    [Fact]
    public void TheTwoRasterizersAgreeOnPathsCutOffByTheCanvas()
    {
        var clipped = new List<Case>();
        var n = 0;
        foreach (var c in Corpus())
        {
            if (c.Width < 12 || c.Height < 12 || n++ % 7 != 0)
            {
                continue;
            }
            // Left, right, top, bottom, and the four corners: a third of the canvas, so that part of the path is outside.
            var dx = c.Width / 3f + 0.37f;
            var dy = c.Height / 3f + 0.21f;
            foreach (var (sx, sy) in new[] { (-1, 0), (1, 0), (0, -1), (0, 1), (-1, -1), (1, 1), (-1, 1), (1, -1) })
            {
                var points = new float[c.Points.Length];
                for (var i = 0; i < points.Length; i += 2)
                {
                    points[i] = c.Points[i] + (sx * dx);
                    points[i + 1] = c.Points[i + 1] + (sy * dy);
                }
                clipped.Add(c with { Points = points });
            }
        }
        clipped.Count.ShouldBeGreaterThan(500, "premise: clipped cases were built");

        var all = Compare("cut off by the canvas", clipped)["all"];
        all.Covered.ShouldBeGreaterThan(50_000, "premise: the clipped cases cover pixels");
        all.MostLevels.ShouldBeLessThanOrEqualTo(1, "no pixel differs by more than one level where the canvas cuts the path");
        (1e6 * all.Differ / all.Covered).ShouldBeLessThan(100, "fewer than 100 pixels per million differ where the canvas cuts the path");
    }
}
