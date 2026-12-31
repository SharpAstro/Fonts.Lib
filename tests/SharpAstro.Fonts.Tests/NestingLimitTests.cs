using System.Buffers.Binary;
using System.Text;
using SharpAstro.Fonts.Color;
using SharpAstro.Fonts.Outlines;
using SharpAstro.Fonts.Shx;
using SharpAstro.Fonts.Tables.Cff;
using SharpAstro.Fonts.Tables.Glyf;
using SharpAstro.Fonts.Tables.Loca;
using SharpAstro.Fonts.Type1;

namespace SharpAstro.Fonts.Tests;

/// <summary>
/// Fonts in which something names itself, or leads on to more and more of the same: a composite glyph, a subroutine, a
/// paint, a subshape. Followed to its end the first kind overflows the stack, which ends the process (and here the test
/// run), and the second goes on for years. Every font here is made up.
/// </summary>
public sealed class NestingLimitTests
{
    // ---- composite glyphs ------------------------------------------------------------------------------

    [Fact]
    public void ACompositeThatIsPartOfItself_IsRefused()
    {
        Should.Throw<InvalidDataException>(() => Glyphs(Composite(0)).LoadGlyph(0));
        Should.Throw<InvalidDataException>(() => Glyphs(Composite(1), Composite(0)).LoadGlyph(0));
    }

    [Fact]
    public void AVariedCompositeThatIsPartOfItself_IsRefused()
    {
        Should.Throw<InvalidDataException>(() => Glyphs(Composite(0)).LoadGlyphWithVariation(0, [(1f, 1f)]));
    }

    [Fact]
    public void CompositesOfComposites_AreLoadedToTheLimitAndNotPastIt()
    {
        // Glyph 0 is made of glyph 1, that of glyph 2, and so on down to a triangle.
        GlyfTable Chain(int composites) =>
            Glyphs([.. Enumerable.Range(1, composites).Select(next => Composite((ushort)next)), Points(3)]);

        Chain(NestingLimits.MaxDepth).LoadGlyph(0).PointCount.ShouldBe(3);
        Should.Throw<InvalidDataException>(() => Chain(NestingLimits.MaxDepth + 1).LoadGlyph(0));
    }

    [Fact]
    public void PartsThatDoubleAtEveryLevel_AreRefusedAfterAsManyAsAGlyphMayHave()
    {
        // Thirty levels of two are a thousand million parts, of a glyph that shows nothing.
        byte[][] glyphs = [.. Enumerable.Range(1, 30).Select(next => Composite((ushort)next, (ushort)next)), []];
        Should.Throw<InvalidDataException>(() => Glyphs(glyphs).LoadGlyph(0));

        // Fifteen are 65,534 parts; one part more is as many as there may be, two are too many.
        byte[][] fifteen = [.. Enumerable.Range(1, 14).Select(next => Composite((ushort)(next + 1), (ushort)(next + 1))), []];
        const ushort nothing = 15;
        Glyphs([Composite(1, 1, nothing), .. fifteen]).LoadGlyph(0).PointCount.ShouldBe(0);
        Should.Throw<InvalidDataException>(() => Glyphs([Composite(1, 1, nothing, nothing), .. fifteen]).LoadGlyph(0));
    }

    [Fact]
    public void PartsSideBySide_AreNotNested()
    {
        // More parts than there may be levels, each back before the next.
        Glyphs(Composite([.. Enumerable.Repeat((ushort)1, 200)]), Points(3)).LoadGlyph(0).PointCount.ShouldBe(600);
    }

    [Fact]
    public void ThePointsOfACompositeAreCountedOnceHoweverDeepTheyLie()
    {
        // 30,000 points three levels down: counted at every level they would be 90,000, more than there may be.
        Glyphs(Composite(1), Composite(2), Composite(3), Points(30_000)).LoadGlyph(0).PointCount.ShouldBe(30_000);

        Glyphs(Composite(1, 2), Points(32_767), Points(32_768)).LoadGlyph(0).PointCount.ShouldBe(65_535);
        Should.Throw<InvalidDataException>(() => Glyphs(Composite(1, 1), Points(32_768)).LoadGlyph(0));
    }

    [Fact]
    public void APlainGlyphMayHaveAnyPoints()
    {
        // 65,536 are what a glyph's 16-bit numbers reach; the limit above is for what a composite brings together.
        Glyphs(Points(65_536)).LoadGlyph(0).PointCount.ShouldBe(65_536);
    }

    private static GlyfTable Glyphs(params byte[][] glyphs)
    {
        var loca = new byte[(glyphs.Length + 1) * 4];
        var at = 0;
        for (var i = 0; i < glyphs.Length; i++)
        {
            at += glyphs[i].Length;
            BinaryPrimitives.WriteUInt32BigEndian(loca.AsSpan((i + 1) * 4), (uint)at);
        }
        return new GlyfTable(glyphs.SelectMany(g => g).ToArray(), LocaTable.Parse(loca, 1, (ushort)glyphs.Length));
    }

    // A composite of the given glyphs, each where it is: offsets of zero in bytes, no scale.
    private static byte[] Composite(params ushort[] parts)
    {
        var bytes = new List<byte> { 0xFF, 0xFF, 0, 0, 0, 0, 0, 100, 0, 100 };
        for (var i = 0; i < parts.Length; i++)
        {
            bytes.AddRange([0, (byte)(i + 1 < parts.Length ? 0x22 : 0x02), (byte)(parts[i] >> 8), (byte)parts[i], 0, 0]);
        }
        return [.. bytes];
    }

    // One contour of so many points, all in one place: a flag that says "as the one before" along both axes, repeated.
    private static byte[] Points(int count)
    {
        var bytes = new List<byte> { 0, 1, 0, 0, 0, 0, 0, 100, 0, 100, (byte)((count - 1) >> 8), (byte)(count - 1), 0, 0 };
        for (var left = count; left > 0;)
        {
            var run = Math.Min(left, 256);
            bytes.AddRange([0x39, (byte)(run - 1)]);
            left -= run;
        }
        return [.. bytes];
    }

    // ---- glyph programs, Type 2 (CFF) ------------------------------------------------------------------

    private const byte CallLocal = 10, CallGlobal = 29, Return = 11, Move = 21, Line = 5, End = 14;

    [Theory]
    [InlineData(CallLocal)]
    [InlineData(CallGlobal)]
    public void ASubroutineThatCallsItself_IsRefused(byte call)
    {
        Should.Throw<InvalidDataException>(() => RunType2([Number(-107), call, End], call, [Number(-107), call, Return]));
    }

    [Theory]
    [InlineData(CallLocal)]
    [InlineData(CallGlobal)]
    public void SubroutinesInSubroutines_AreRunToTheLimitAndNotPastIt(byte call)
    {
        // Subroutine 0 calls 1, that 2, and so on; the last draws a line. Their numbers are written less 107 (TN #5177, 4.7).
        PathCounter Chain(int depth) => RunType2([Number(-107), call, End], call,
            [.. Enumerable.Range(1, depth - 1).Select(next => (byte[])[Number(next - 107), call, Return]), Stroke]);

        Chain(NestingLimits.MaxDepth).Lines.ShouldBe(1);
        Should.Throw<InvalidDataException>(() => Chain(NestingLimits.MaxDepth + 1));
    }

    [Fact]
    public void SubroutinesCalledOneAfterAnother_AreNotNested()
    {
        // More calls than there may be levels, each back before the next.
        byte[] program = [.. Enumerable.Repeat((byte[])[Number(-107), CallLocal], 200).SelectMany(call => call), End];
        RunType2(program, CallLocal, Stroke).Lines.ShouldBe(200);
    }

    [Theory]
    [InlineData(CallLocal)]
    [InlineData(CallGlobal)]
    public void SubroutinesThatDoubleAtEveryLevel_AreRefused(byte call)
    {
        byte[][] subroutines =
            [.. Enumerable.Range(1, 40).Select(next => (byte[])[Number(next - 107), call, Number(next - 107), call, Return]), [Return]];
        Should.Throw<InvalidDataException>(() => RunType2([Number(-107), call, End], call, subroutines));
    }

    [Fact]
    public void AProgramOfAsManyBytesAsThereMayBe_IsRunWhole()
    {
        // hstem with nothing before it does nothing and is one byte; the move, its two numbers and the end are four more.
        byte[] Program(int bytes) => [.. Enumerable.Repeat((byte)1, bytes - 4), Number(1), Number(1), Move, End];

        RunType2(Program(NestingLimits.MaxProgramBytes), CallLocal).Moves.ShouldBe(1);
        Should.Throw<InvalidDataException>(() => RunType2(Program(NestingLimits.MaxProgramBytes + 1), CallLocal));
    }

    private static byte[] Stroke => [Number(1), Number(1), Move, Number(5), Number(5), Line, Return];

    // A number from -107 to 107 is one byte in either kind of program.
    private static byte Number(int value) => (byte)(value + 139);

    private static PathCounter RunType2(byte[] program, byte call, params byte[][] subroutines)
    {
        var sink = new PathCounter();
        var index = CffIndex.Parse(Index(subroutines), 0);
        Type2CharstringInterpreter.Execute(program, call == CallGlobal ? index : CffIndex.Empty,
            call == CallLocal ? index : CffIndex.Empty, sink);
        return sink;
    }

    // An INDEX with two-byte offsets (TN #5176, 5).
    private static byte[] Index(byte[][] objects)
    {
        if (objects.Length == 0) return [0, 0];
        var bytes = new List<byte> { (byte)(objects.Length >> 8), (byte)objects.Length, 2, 0, 1 };
        var offset = 1;
        foreach (var o in objects)
        {
            offset += o.Length;
            bytes.AddRange([(byte)(offset >> 8), (byte)offset]);
        }
        foreach (var o in objects) bytes.AddRange(o);
        return [.. bytes];
    }

    // ---- glyph programs, Type 1 ------------------------------------------------------------------------

    [Fact]
    public void AType1SubroutineThatCallsItself_IsRefused()
    {
        Should.Throw<InvalidDataException>(() => RunType1([Number(0), CallLocal, End], [Number(0), CallLocal, Return]));
    }

    [Fact]
    public void Type1SubroutinesInSubroutines_AreRunToTheLimitAndNotPastIt()
    {
        PathCounter Chain(int depth) => RunType1([Number(0), CallLocal, End],
            [.. Enumerable.Range(1, depth - 1).Select(next => (byte[])[Number(next), CallLocal, Return]), Stroke]);

        Chain(NestingLimits.MaxDepth).Lines.ShouldBe(1);
        Should.Throw<InvalidDataException>(() => Chain(NestingLimits.MaxDepth + 1));
    }

    [Fact]
    public void Type1SubroutinesCalledOneAfterAnother_AreNotNested()
    {
        byte[] program = [.. Enumerable.Repeat((byte[])[Number(0), CallLocal], 200).SelectMany(call => call), End];
        RunType1(program, Stroke).Lines.ShouldBe(200);
    }

    [Fact]
    public void Type1SubroutinesThatDoubleAtEveryLevel_AreRefused()
    {
        byte[][] subroutines =
            [.. Enumerable.Range(1, 40).Select(next => (byte[])[Number(next), CallLocal, Number(next), CallLocal, Return]), [Return]];
        Should.Throw<InvalidDataException>(() => RunType1([Number(0), CallLocal, End], subroutines));
    }

    [Fact]
    public void AType1ProgramOfAsManyBytesAsThereMayBe_IsRunWhole()
    {
        byte[] Program(int bytes) => [.. Enumerable.Repeat((byte)1, bytes - 4), Number(1), Number(1), Move, End];

        RunType1(Program(NestingLimits.MaxProgramBytes)).Moves.ShouldBe(1);
        Should.Throw<InvalidDataException>(() => RunType1(Program(NestingLimits.MaxProgramBytes + 1)));
    }

    private static PathCounter RunType1(byte[] program, params byte[][] subroutines)
    {
        var sink = new PathCounter();
        Type1CharstringInterpreter.Execute(program, subroutines, sink);
        return sink;
    }

    [Fact]
    public void AType1CompositeOfItself_DrawsWhatIsNotItself()
    {
        // 'A' is composed of itself and 'B', 'C' of 'A' and 'B', 'D' of 'B' and 'A': a composite is not drawn as a part
        // of another, as in CFF.
        var font = Type1Font.LoadType1(SyntheticType1.Program(("A", Seac('A', 'B')), ("B", [Number(0), Number(50), 13, .. Stroke, End]),
            ("C", Seac('A', 'B')), ("D", Seac('B', 'A'))));

        foreach (var name in new[] { "A", "C", "D" })
        {
            var sink = new PathCounter();
            font.DrawGlyph(name, sink).ShouldBeTrue();
            sink.Lines.ShouldBe(1);
        }
    }

    // hsbw, then seac: the accent's side bearing and its offset are zero.
    private static byte[] Seac(char letter, char accent) =>
        [Number(0), Number(50), 13, Number(0), Number(0), Number(0), Number(letter), Number(accent), 12, 6];

    private sealed class PathCounter : IGlyphSink
    {
        public int Moves { get; private set; }
        public int Lines { get; private set; }

        public void MoveTo(float x, float y) => Moves++;
        public void LineTo(float x, float y) => Lines++;
        public void QuadTo(float cx, float cy, float x, float y) { }
        public void CubicTo(float c1x, float c1y, float c2x, float c2y, float x, float y) { }
        public void Close() { }
    }

    // ---- colour glyphs ---------------------------------------------------------------------------------

    private const byte Layers = 1, Solid = 2, Glyph = 10, ColourGlyph = 11, Translate = 14, Compose = 32, SourceOver = 3;

    // The letter whose colour glyph is made up here, and its plain shape in red.
    private static byte Letter => (byte)DejaVu.GetGlyphId('H');
    private static byte[] RedLetter => [Glyph, 0, 0, 6, 0, Letter, Solid, 0, 0, 0x40, 0];

    [Fact]
    public void AColourGlyphThatIsPartOfItself_Ends()
    {
        Drawn([ColourGlyph, 0, Letter]).Width.ShouldBe(0);
        Drawn([Compose, 0, 0, 8, SourceOver, 0, 0, 8, ColourGlyph, 0, Letter]).Width.ShouldBe(0);
        Written([ColourGlyph, 0, Letter]).ShouldBeNull();
    }

    [Fact]
    public void LayersThatNameThemselves_DrawWhatIsNotThemselves()
    {
        // The red letter, then the same two layers again.
        byte[] both = [Layers, 2, 0, 0, 0, 0];
        Drawn(both, RedLetter, both).Width.ShouldBe(Drawn(RedLetter).Width);
        Written(both, RedLetter, both).ShouldNotBeNull();
    }

    [Fact]
    public void LayersSideBySide_AreNotNested()
    {
        // More layers than there may be levels, each back before the next; the last is moved by 640 units.
        byte[][] layers = [.. Enumerable.Repeat(RedLetter, 100), [Translate, 0, 0, 8, 2, 128, 0, 0, .. RedLetter]];
        byte[] all = [Layers, (byte)layers.Length, 0, 0, 0, 0];
        Drawn(all, layers).Width.ShouldBeGreaterThan(Drawn(RedLetter).Width + 5);
        Written(all, layers).ShouldNotBeNull().Split("<path").Length.ShouldBe(1 + layers.Length);
    }

    [Fact]
    public void LayersThatMultiplyAtEveryLevel_End()
    {
        // 255 layers, each the 255 layers.
        byte[] all = [Layers, 255, 0, 0, 0, 0];
        byte[][] layers = [.. Enumerable.Repeat(all, 255)];
        Drawn(all, layers).Width.ShouldBe(0);
        Written(all, layers).ShouldBeNull();
    }

    [Fact]
    public void AColourGlyphOfAsManyCompositesAsThereMayBe_IsDrawnWhole()
    {
        // The red letter put on nothing, again and again; the last one is moved by 640 units. A list has 255 layers at most.
        byte[] OnNothing(byte[] paint) => [Compose, 0, 0, 8, SourceOver, 0, 0, 0, .. paint];
        ColorBitmap Composites(int count) => Drawn([Layers, 2, 0, 0, 0, 0],
        [
            [Layers, 200, 0, 0, 0, 2], [Layers, (byte)(count - 200), 0, 0, 0, 202], .. Enumerable.Repeat(OnNothing(RedLetter), count - 1),
            OnNothing([Translate, 0, 0, 8, 2, 128, 0, 0, .. RedLetter]),
        ]);

        Composites(NestingLimits.MaxComposites).Width.ShouldBeGreaterThan(Drawn(RedLetter).Width + 5);
        Composites(NestingLimits.MaxComposites + 1).Width.ShouldBe(Drawn(RedLetter).Width);
    }

    [Fact]
    public void APaintOfNoPaint_DrawsNothing()
    {
        // An offset of zero to what is moved: nothing is, and not the paint itself. The second is the fill of a letter.
        byte[][] paints = [[Translate, 0, 0, 0, 0, 1, 0, 1], [Glyph, 0, 0, 6, 0, Letter, Translate, 0, 0, 0, 0, 1, 0, 1]];
        foreach (var paint in paints)
        {
            Drawn(paint).Width.ShouldBe(0);
            Written(paint).ShouldBeNull();
        }
    }

    [Fact]
    public void PaintsInPaints_AreDrawnToTheLimitAndNotPastIt()
    {
        // The red letter, moved by 16 units again and again.
        byte[] Moved(int times) => [.. Enumerable.Repeat((byte[])[Translate, 0, 0, 8, 0, 16, 0, 0], times).SelectMany(move => move), .. RedLetter];

        var deepest = Drawn(Moved(NestingLimits.MaxDepth - 1));
        deepest.Width.ShouldBeGreaterThan(0);
        ((float)(deepest.Left - Drawn(RedLetter).Left)).ShouldBe(16f * (NestingLimits.MaxDepth - 1) * PixelsPerEm / DejaVu.UnitsPerEm, tolerance: 1f);
        Written(Moved(NestingLimits.MaxDepth - 1)).ShouldNotBeNull();

        Drawn(Moved(NestingLimits.MaxDepth)).Width.ShouldBe(0);
        Written(Moved(NestingLimits.MaxDepth)).ShouldBeNull();
    }

    [Fact]
    public void AFillBehindMoreMovesThanThereMayBePaints_IsNotDrawn()
    {
        byte[] Filled(int moves) =>
            [Glyph, 0, 0, 6, 0, Letter, .. Enumerable.Repeat((byte[])[Translate, 0, 0, 8, 0, 1, 0, 0], moves).SelectMany(move => move), Solid, 0, 0, 0x40, 0];

        // The letter itself and its colour are two more.
        Drawn(Filled(NestingLimits.MaxPaints - 2)).Width.ShouldBe(Drawn(RedLetter).Width);
        Written(Filled(NestingLimits.MaxPaints - 2)).ShouldNotBeNull();
        Drawn(Filled(NestingLimits.MaxPaints - 1)).Width.ShouldBe(0);
        Written(Filled(NestingLimits.MaxPaints - 1)).ShouldBeNull();
    }

    private const float PixelsPerEm = 24;

    private static OpenTypeFont DejaVu => DejaVuSans.Value;
    private static readonly Lazy<OpenTypeFont> DejaVuSans = new(() => OpenTypeFont.LoadFromFile(Fixtures.Path(Fixtures.DejaVuSans)));

    private static ColorBitmap Drawn(byte[] paint, params byte[][] layers) =>
        ColrRenderer.TryRender(Coloured(paint, layers), Letter, PixelsPerEm).ShouldNotBeNull();

    private static string? Written(byte[] paint, params byte[][] layers) => ColrSvgWriter.ToSvg(Coloured(paint, layers), Letter);

    // DejaVu Sans with a colour glyph for the letter: its paint, and the font's list of layers.
    private static OpenTypeFont Coloured(byte[] paint, byte[][] layers)
    {
        const int header = 34;
        var table = new List<byte>();
        table.AddRange([0, 1, .. new byte[12]]);                                    // version 1, no version 0 glyphs
        table.AddRange([.. U32(header), .. U32(header + 10 + paint.Length), .. new byte[12]]);
        table.AddRange([.. U32(1), 0, Letter, .. U32(10), .. paint]);               // one glyph, its paint right behind
        table.AddRange(U32(layers.Length));
        var at = 4 + 4 * layers.Length;
        foreach (var layer in layers)
        {
            table.AddRange(U32(at));
            at += layer.Length;
        }
        foreach (var layer in layers) table.AddRange(layer);
        return OpenTypeFont.Load(SyntheticSvgFont.WithTables(File.ReadAllBytes(Fixtures.Path(Fixtures.DejaVuSans)),
            ("COLR", [.. table]), ("CPAL", SyntheticSvgFont.CpalTable([new RGBAColor32(255, 0, 0)]))));

        static byte[] U32(int value) => [(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value];
    }

    // ---- shape files -----------------------------------------------------------------------------------

    [Fact]
    public void ASubshapeThatLeadsOnToManyOfItself_Ends()
    {
        // A line, then the shape itself sixty times over (07 is a subshape by its code): eight levels of that are 168
        // million million lines.
        byte[] shape = [0x00, 0x10, .. Enumerable.Repeat((byte[])[0x07, 0x00, (byte)'X'], 60).SelectMany(call => call), 0x00];
        var definition = Encoding.ASCII.GetBytes("SYNTH\0").Concat(new byte[] { 8, 2, 0, 0, 0, 0 }).ToArray();
        byte[] file =
        [
            .. Encoding.ASCII.GetBytes("AutoCAD-86 unifont 1.0\r\n\x1a"), 2, 0, 0, 0, (byte)definition.Length, 0, .. definition,
            (byte)'X', 0, (byte)shape.Length, 0, .. shape,
        ];

        var sink = new PathCounter();
        ShxFont.Load(file).TryGetGlyph('X', sink).ShouldBeTrue();
        sink.Lines.ShouldBe(NestingLimits.MaxProgramBytes / (shape.Length - 1)); // a line each time the shape is run, which is all but its empty name
    }
}
