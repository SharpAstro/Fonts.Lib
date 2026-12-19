using System.Numerics;
using SharpAstro.Fonts.Outlines;
using SharpAstro.Fonts.Rasterizer;
using SharpAstro.Fonts.Reference;
using SharpAstro.Fonts.Scenes;
using SharpAstro.Svg;
using SharpAstro.VectorGraphics;

namespace SharpAstro.Fonts.Tests;

/// <summary>
/// Holds <see cref="SmoothRasterizer"/>, an adapter over SharpAstro.Raster's <c>PolygonRasterizer</c> since Fonts.Lib
/// 3.2, to the pixels of the scan converter it replaced, kept as <see cref="LegacySmoothRasterizer"/>. Both sample 4
/// sub-scanlines per pixel row with exact coverage at the span ends and fill non-zero or even-odd, but they were
/// written apart: before the switch, given the same straight edges, they differed in 3 of 708,861 covered pixels, by one
/// level (SharpAstro/Fonts.Lib#53), from computing a crossing's x in a different order.
/// <para>
/// Each is given the same path through the same entry point, so a difference is the scan conversion's alone: glyphs of
/// Latin, Japanese and Arabic faces and the outlines of two colour fonts, as straight edges and through
/// <see cref="SmoothRasterizer.Rasterize(Action{IGlyphSink}, float, int, int)"/> as the font draws them; and the fills
/// and stroke outlines of DIR.Lib's 29 icons, made by <see cref="SceneRasterizer"/> exactly as it draws them. Coverage
/// becomes a byte as <see cref="SmoothRasterizer"/> makes it (clamped, times 255, rounded).
/// </para>
/// <para>
/// The report goes out as xunit diagnostic messages (on in xunit.runner.json), which the CI log shows: how many pixels
/// differ and by how many levels. The result is pinned too: no pixel off by more than one level, under 100 per million
/// off at all, with the paths whole in their canvas and cut off by it, and the same boxes. Time is measured in the
/// benchmarks (RasterizerSwitchBenchmarks), not here.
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

    private const string LatinText = "!\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~ÀÉÖÜßàéöüçñ";
    private const string JapaneseText = "日本語の文章を書く漢字東京大学電話機械図書館私達自分時間世界言葉あいうえおかきくけこアイウエオカキクケコ";
    private const string ArabicText = "ابتثجحخدذرزسشصضطظعغفقكلمنهوي";

    /// <summary>Which glyphs of which face at which sizes, for the straight-edge corpus and the glyph entry point alike.</summary>
    private static (string Group, string FontFile, uint[] GlyphIds, float[] Sizes)[] GlyphSets() =>
    [
        ("latin", Fixtures.DejaVuSans, GlyphsOf(Fixtures.DejaVuSans, LatinText), LatinSizes),
        ("latin", Fixtures.NotoSans, GlyphsOf(Fixtures.NotoSans, LatinText), LatinSizes),
        ("japanese", Fixtures.NotoSansJP, GlyphsOf(Fixtures.NotoSansJP, JapaneseText), JapaneseSizes),
        ("arabic", "NotoSansArabic-Regular.ttf", GlyphsOf("NotoSansArabic-Regular.ttf", ArabicText), ArabicSizes),
        ("colour", Fixtures.Noto_COLRv1, FirstGlyphs(Fixtures.Noto_COLRv1, 400), ColourSizes),
        ("colour", Fixtures.BabelStoneXiangqiColour, FirstGlyphs(Fixtures.BabelStoneXiangqiColour, 400), ColourSizes),
    ];

    private static List<Case> Corpus()
    {
        var cases = new List<Case>();
        foreach (var (group, fontFile, glyphIds, sizes) in GlyphSets())
        {
            cases.AddRange(Glyphs(group, fontFile, glyphIds, sizes));
        }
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

    /// <summary>What a pixel holds before a call: CoverageInto sets the box it returns and must leave every other pixel as it was.</summary>
    private const float Untouched = -1f;

    /// <summary>One case's coverage and the box CoverageInto said it wrote, or none.</summary>
    private sealed record Covered(float[] Coverage, (int X0, int Y0, int X1, int Y1)? Box);

    private delegate bool CoverageIntoFn(Action<IGlyphSink> drawTo, int width, int height, bool evenOdd, float[] coverage,
        out int x0, out int y0, out int x1, out int y1, int subSamples);

    private static Covered Cover(CoverageIntoFn into, Case c)
    {
        var coverage = new float[c.Width * c.Height];
        Array.Fill(coverage, Untouched);
        return into(sink => Replay(c, sink), c.Width, c.Height, c.EvenOdd, coverage, out var x0, out var y0, out var x1, out var y1, 4)
            ? new Covered(coverage, (x0, y0, x1, y1))
            : new Covered(coverage, null);
    }

    private static Covered Smooth(Case c) => Cover(SmoothRasterizer.CoverageInto, c);

    private static Covered Legacy(Case c) => Cover(LegacySmoothRasterizer.CoverageInto, c);

    private sealed class Tally
    {
        public int Cases;
        public long Covered;
        public long Differ;
        public long DifferByOne;
        public int MostLevels;
        public float MostCoverage;
        public int BoxesDiffer;
        public long TouchedOutsideTheBox;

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

    /// <summary>
    /// Every case through both, byte for byte, per group and in all; the label says which set in the log. Both must
    /// name the same box, and the adapter must leave every pixel outside it as it was (its sweep fills a window onto
    /// the canvas that is the box itself).
    /// </summary>
    private static SortedDictionary<string, Tally> Compare(string label, IReadOnlyList<Case> cases)
    {
        var tallies = new SortedDictionary<string, Tally>(StringComparer.Ordinal) { ["all"] = new() };
        foreach (var c in cases)
        {
            var smooth = Smooth(c);
            var legacy = Legacy(c);
            if (!tallies.TryGetValue(c.Group, out var group))
            {
                tallies[c.Group] = group = new();
            }
            var all = tallies["all"];
            group.Cases++;
            all.Cases++;
            if (smooth.Box != legacy.Box)
            {
                group.BoxesDiffer++;
                all.BoxesDiffer++;
            }

            for (var y = 0; y < c.Height; y++)
            {
                for (var x = 0; x < c.Width; x++)
                {
                    var a = smooth.Coverage[(y * c.Width) + x];
                    var b = legacy.Coverage[(y * c.Width) + x];
                    var inBox = smooth.Box is var (x0, y0, x1, y1) && x >= x0 && x < x1 && y >= y0 && y < y1;
                    if (!inBox)
                    {
                        if (a != Untouched)
                        {
                            group.TouchedOutsideTheBox++;
                            all.TouchedOutsideTheBox++;
                        }
                        continue;
                    }
                    group.Count(a, b);
                    all.Count(a, b);
                }
            }
        }

        foreach (var (name, t) in tallies)
        {
            Report($"pixels {label} / {name}: {t.Cases} cases, {t.Covered} covered pixels, {t.Differ} differ "
                + $"({(t.Covered == 0 ? 0 : 1e6 * t.Differ / t.Covered):F1} per million), {t.DifferByOne} of them by one level, "
                + $"most {t.MostLevels} levels, most coverage difference {t.MostCoverage:G3}, "
                + $"{t.BoxesDiffer} boxes differ, {t.TouchedOutsideTheBox} pixels touched outside the box");
        }
        return tallies;
    }

    /// <summary>
    /// What was measured before the switch (2,464 cases: 3 of 708,861 covered pixels differ, by one level) is pinned with
    /// room: no pixel differs by more than one level and fewer than 100 per million differ. Timing is not measured here:
    /// a stopwatch inside a parallel test run says little, so it is in the benchmarks (RasterizerSwitchBenchmarks).
    /// </summary>
    [Fact]
    public void TheAdapterGivesTheOldPixelsOnTheSameEdges()
    {
        var cases = Corpus();
        cases.Count.ShouldBeGreaterThan(2_000, "premise: the corpus was built");

        var all = Compare("whole corpus", cases)["all"];
        all.Covered.ShouldBeGreaterThan(100_000, "premise: the corpus covers pixels");
        all.BoxesDiffer.ShouldBe(0, "both name the same box");
        all.TouchedOutsideTheBox.ShouldBe(0, "no pixel outside the box is touched");
        all.MostLevels.ShouldBeLessThanOrEqualTo(1, "no pixel differs by more than one level");
        (1e6 * all.Differ / all.Covered).ShouldBeLessThan(100, "fewer than 100 pixels per million differ");
    }

    /// <summary>
    /// The glyph entry point, as the font draws each glyph into it (curves cut by the rasterizer's own flattening, the
    /// bitmap placed at the glyph's box): the same bitmap sizes and placements, and the same pixels within the same bound.
    /// </summary>
    [Fact]
    public void TheAdapterGivesTheOldGlyphBitmaps()
    {
        var tally = new Tally();
        var placementsDiffer = 0;
        foreach (var (_, fontFile, glyphIds, sizes) in GlyphSets())
        {
            var font = OpenTypeFont.LoadFromFile(Fixtures.Path(fontFile));
            foreach (var size in sizes)
            {
                foreach (var gid in glyphIds)
                {
                    var smooth = SmoothRasterizer.Rasterize(sink => font.DrawGlyph(gid, sink), size, font.UnitsPerEm);
                    var legacy = LegacySmoothRasterizer.Rasterize(sink => font.DrawGlyph(gid, sink), size, font.UnitsPerEm);
                    tally.Cases++;
                    if (smooth.Width != legacy.Width || smooth.Height != legacy.Height || smooth.Left != legacy.Left || smooth.Top != legacy.Top)
                    {
                        placementsDiffer++;
                        continue;
                    }
                    for (var i = 0; i < smooth.Alpha.Length; i++)
                    {
                        tally.Count(smooth.Alpha[i] / 255f, legacy.Alpha[i] / 255f);
                    }
                }
            }
        }

        Report($"pixels glyph bitmaps: {tally.Cases} glyphs, {placementsDiffer} placed differently, {tally.Covered} covered pixels, "
            + $"{tally.Differ} differ ({(tally.Covered == 0 ? 0 : 1e6 * tally.Differ / tally.Covered):F1} per million), "
            + $"most {tally.MostLevels} levels");
        tally.Cases.ShouldBeGreaterThan(1_500, "premise: the glyphs were drawn");
        tally.Covered.ShouldBeGreaterThan(100_000, "premise: the glyphs cover pixels");
        placementsDiffer.ShouldBe(0, "every bitmap has the old size and placement");
        tally.MostLevels.ShouldBeLessThanOrEqualTo(1, "no pixel differs by more than one level");
        (1e6 * tally.Differ / tally.Covered).ShouldBeLessThan(100, "fewer than 100 pixels per million differ");
    }

    /// <summary>
    /// The same paths shifted so that they run past each edge of a canvas smaller than they are, as SceneRasterizer's
    /// whole-scene canvas and clip regions cut them: the two sweeps clamp in different places (and the adapter fills
    /// only the box, through a window onto the canvas), so this holds them
    /// to the same pixels where the canvas cuts the path off.
    /// </summary>
    [Fact]
    public void TheAdapterGivesTheOldPixelsOnPathsCutOffByTheCanvas()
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
        all.BoxesDiffer.ShouldBe(0, "both name the same box where the canvas cuts the path");
        all.TouchedOutsideTheBox.ShouldBe(0, "no pixel outside the box is touched where the canvas cuts the path");
        all.MostLevels.ShouldBeLessThanOrEqualTo(1, "no pixel differs by more than one level where the canvas cuts the path");
        (1e6 * all.Differ / all.Covered).ShouldBeLessThan(100, "fewer than 100 pixels per million differ where the canvas cuts the path");
    }
}
