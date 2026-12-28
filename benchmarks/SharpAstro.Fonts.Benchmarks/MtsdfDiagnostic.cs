using System.Diagnostics;
using System.Globalization;
using SharpAstro.Fonts.Outlines;
using SharpAstro.Fonts.Rasterizer;
using Legacy = SharpAstro.Fonts.Reference.Msdf.MsdfRasterizer;

namespace SharpAstro.Fonts.Benchmarks;

/// <summary>
/// The mtsdf diagnostic: many glyphs through the MTSDF generator as it was and as it is, at 64 px with a spread of 4,
/// in CPU time (the machine is shared, so wall time is noise), with the number of glyphs that differ in any byte.
/// </summary>
internal static class MtsdfDiagnostic
{
    private const float PixelsPerEm = 64f;
    private const float Spread = 4f;

    // A row is timed over whole passes until each side has this much, so that the clock's steps (15 ms on Windows) do
    // not show.
    private static readonly TimeSpan LeastCpu = TimeSpan.FromSeconds(1);

    private sealed record Glyph(Action<IGlyphSink> Draw, int UnitsPerEm);

    private delegate MtsdfBitmap Generator(Action<IGlyphSink> draw, float pixelsPerEm, int unitsPerEm, float spread);

    /// <param name="count">How many characters to take from each of the two Chinese ranges.</param>
    public static void Run(int count)
    {
        var whole = Stopwatch.StartNew();
        var dejaVu = OpenTypeFont.LoadFromFile(Fixtures.Path(Fixtures.DejaVuSans));
        var notoSc = OpenTypeFont.LoadFromFile(Fixtures.Path(Fixtures.NotoSansSC));

        List<(string Name, Glyph[] Glyphs)> rows =
        [
            ("DejaVuSans a to z", Glyphs(dejaVu, Enumerable.Range('a', 26))),
        ];
        foreach (var first in new[] { 0x4E00, 0x9F00 })
        {
            var cubics = Glyphs(notoSc, Enumerable.Range(0, count).Select(i => first + 5 * i));
            rows.Add(($"NotoSansSC U+{first:X4}, cubics", cubics));
            rows.Add(($"NotoSansSC U+{first:X4}, quadratics",
                [.. cubics.Select(g => g with { Draw = QuadraticOutline.Of(g.Draw) })]));
        }

        // Past the runtime's call counting, then a pause for the background compiler.
        for (var pass = 0; pass < 2; pass++)
        {
            foreach (var (_, glyphs) in rows)
            {
                foreach (var glyph in glyphs.Take(20))
                {
                    Render(Legacy.RasterizeAuto, glyph);
                    Render(MsdfRasterizer.RasterizeAuto, glyph);
                }
            }

            Thread.Sleep(500);
        }

        Console.WriteLine($"MTSDF at {PixelsPerEm} px, spread {Spread}. CPU time per glyph.");
        Console.WriteLine($"{"glyphs",-34}{"count",6}{"edges",8}{"old ms",9}{"new ms",9}{"old/new",9}{"differ",8}");
        foreach (var (name, glyphs) in rows)
        {
            var before = new MtsdfBitmap[glyphs.Length];
            var after = new MtsdfBitmap[glyphs.Length];
            TimeSpan oldCpu = default, newCpu = default;
            var passes = 0;
            do
            {
                // The sides take turns to go first, so that neither always pays for what the other leaves behind.
                if (passes % 2 == 0)
                {
                    oldCpu += Time(Legacy.RasterizeAuto, glyphs, before);
                    newCpu += Time(MsdfRasterizer.RasterizeAuto, glyphs, after);
                }
                else
                {
                    newCpu += Time(MsdfRasterizer.RasterizeAuto, glyphs, after);
                    oldCpu += Time(Legacy.RasterizeAuto, glyphs, before);
                }

                passes++;
            }
            while (passes % 2 != 0 || oldCpu < LeastCpu || newCpu < LeastCpu);

            var differ = before.Zip(after).Count(pair => !Same(pair.First, pair.Second));
            var oldMs = oldCpu.TotalMilliseconds / (passes * glyphs.Length);
            var newMs = newCpu.TotalMilliseconds / (passes * glyphs.Length);
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{name,-34}{glyphs.Length,6}{glyphs.Average(Edges),8:F1}{oldMs,9:F2}{newMs,9:F2}{oldMs / newMs,9:F2}{differ,8}"));
        }

        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Took {whole.Elapsed.TotalSeconds:F0} s."));
    }

    private static Glyph[] Glyphs(OpenTypeFont font, IEnumerable<int> codepoints) =>
    [
        .. codepoints
            .Select(c => font.GetGlyphId((uint)c))
            .Where(gid => gid != 0)
            .Select(gid => new Glyph(sink => font.DrawGlyph(gid, sink), font.UnitsPerEm)),
    ];

    private static MtsdfBitmap Render(Generator generate, Glyph glyph)
        => generate(glyph.Draw, PixelsPerEm, glyph.UnitsPerEm, Spread);

    private static TimeSpan Time(Generator generate, Glyph[] glyphs, MtsdfBitmap[] into)
    {
        var start = Environment.CpuUsage.TotalTime;
        for (var i = 0; i < glyphs.Length; i++)
            into[i] = Render(generate, glyphs[i]);
        return Environment.CpuUsage.TotalTime - start;
    }

    private static bool Same(MtsdfBitmap a, MtsdfBitmap b)
        => a.Width == b.Width && a.Height == b.Height && a.Left == b.Left && a.Top == b.Top
            && a.Rgba.AsSpan().SequenceEqual(b.Rgba);

    private static int Edges(Glyph glyph)
    {
        var counter = new EdgeCounter();
        glyph.Draw(counter);
        return counter.Count;
    }

    // Counts what the generator takes as edges: every segment, and the line that closes a contour which does not end
    // where it began.
    private sealed class EdgeCounter : IGlyphSink
    {
        private (float X, float Y) _current, _start;

        public int Count { get; private set; }

        public void MoveTo(float x, float y) => _current = _start = (x, y);

        public void LineTo(float x, float y) => Edge(x, y);

        public void QuadTo(float cx, float cy, float x, float y) => Edge(x, y);

        public void CubicTo(float c1x, float c1y, float c2x, float c2y, float x, float y) => Edge(x, y);

        public void Close()
        {
            if (_current != _start)
                Edge(_start.X, _start.Y);
        }

        private void Edge(float x, float y)
        {
            Count++;
            _current = (x, y);
        }
    }
}
