using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using SharpAstro.Fonts.Outlines;
using SharpAstro.Fonts.Type1;

namespace SharpAstro.Fonts.Tests;

/// <summary>
/// What a font's matrix does to its letters beside making ems of its units. Nearly every font states a thousandth for both
/// directions and nothing else. Some lean a font by it (the slanted Times of TeX), some make it narrower, and a CID-keyed
/// font can have one for each of its parts.
/// </summary>
public sealed class FontMatrixTests
{
    private const byte Move = 21, Line = 5, End = 14, SideBearingAndWidth = 13;

    // A triangle from (10, 0) over (110, 0) to (110, 100).
    private static byte[] Triangle => [N(10), N(0), Move, N(100), N(0), Line, N(0), N(100), Line, End];

    private static readonly double[] Thousandth = [0.001, 0, 0, 0.001, 0, 0];

    [Theory]
    [InlineData("0.001 0 0 0.001 0 0", 1000, "M 10 0 L 110 0 L 110 100 Z")]
    [InlineData("0.00048828125 0 0 0.00048828125 0 0", 2048, "M 10 0 L 110 0 L 110 100 Z")]
    // Leaned, as it is high: a fifth of it.
    [InlineData("0.001 0 0.0002 0.001 0 0", 1000, "M 10 0 L 110 0 L 130 100 Z")]
    // Half as wide as it is high.
    [InlineData("0.0005 0 0 0.001 0 0", 2000, "M 10 0 L 110 0 L 110 200 Z")]
    // Turned by a quarter, to the left.
    [InlineData("0 0.001 -0.001 0 0 0", 1000, "M 0 10 L 0 110 L -100 110 Z")]
    // Seen in a mirror, and moved by a tenth of an em.
    [InlineData("-0.001 0 0 0.001 0.1 0.05", 1000, "M 90 50 L -10 50 L -10 150 Z")]
    // No size that a font can have by itself: an outline in ems.
    [InlineData("1 0 0 1 0 0", 1000, "M 10000 0 L 110000 0 L 110000 100000 Z")]
    // These make a line or a point of each letter, so they are none.
    [InlineData("0 0 0 0 0 0", 1000, "M 10 0 L 110 0 L 110 100 Z")]
    [InlineData("0.001 0.001 0.001 0.001 0 0", 1000, "M 10 0 L 110 0 L 110 100 Z")]
    public void ALetter_IsAsTheMatrixOfItsFontSays(string matrix, int unitsPerEm, string outline)
    {
        double[] numbers = [.. matrix.Split(' ').Select(n => double.Parse(n, CultureInfo.InvariantCulture))];

        var type1 = Type1Font.LoadType1(SyntheticType1.Program(matrix, 4, [], ("A", [N(0), N(50), SideBearingAndWidth, .. Triangle[..^1], 9, End])));
        type1.UnitsPerEm.ShouldBe(unitsPerEm);
        Written(sink => type1.DrawGlyph("A", sink).ShouldBeTrue()).ShouldBe(outline);

        var cff = OpenTypeFont.Load(SyntheticCff.Program(numbers, [End], Triangle));
        cff.UnitsPerEm.ShouldBe((ushort)unitsPerEm);
        Written(sink => cff.DrawGlyph(1, sink)).ShouldBe(outline);

        var inParts = OpenTypeFont.Load(SyntheticCff.InParts(null, [numbers], (0, [End]), (0, Triangle)));
        inParts.UnitsPerEm.ShouldBe((ushort)unitsPerEm);
        Written(sink => inParts.DrawGlyph(1, sink)).ShouldBe(outline);
    }

    [Fact]
    public void EveryPartOfAFont_HasAMatrixOfItsOwn()
    {
        double[] leaned = [0.001, 0, 0.0002, 0.001, 0, 0], half = [0.0005, 0, 0, 0.0005, 0, 0];
        var font = OpenTypeFont.Load(SyntheticCff.InParts(null, [Thousandth, leaned, half, null], (0, [End]), (0, Triangle), (1, Triangle), (2, Triangle), (3, Triangle)));

        font.UnitsPerEm.ShouldBe((ushort)1000);
        Written(sink => font.DrawGlyph(1, sink)).ShouldBe("M 10 0 L 110 0 L 110 100 Z");
        Written(sink => font.DrawGlyph(2, sink)).ShouldBe("M 10 0 L 110 0 L 130 100 Z");
        Written(sink => font.DrawGlyph(3, sink)).ShouldBe("M 5 0 L 55 0 L 55 50 Z");
        // A part that states none has a thousandth, as every font.
        Written(sink => font.DrawGlyph(4, sink)).ShouldBe("M 10 0 L 110 0 L 110 100 Z");
    }

    [Fact]
    public void WhereAFontAndItsPartBothStateAMatrix_ALetterGoesThroughOneAfterTheOther()
    {
        double[] same = [1, 0, 0, 1, 0, 0], leaned = [1, 0, 0.2, 1, 0, 0], turned = [0, 0.001, -0.001, 0, 0, 0], moved = [1, 0, 0, 1, 50, 30];

        // Most CID-keyed fonts are written so: the thousandth in the one and nothing in the other.
        Drawn(Thousandth, same).ShouldBe("1000: M 10 0 L 110 0 L 110 100 Z");
        Drawn(same, Thousandth).ShouldBe("1000: M 10 0 L 110 0 L 110 100 Z");
        // First it is leaned, then the leaned one is turned; and first moved, by units of the part, then turned.
        Drawn(turned, leaned).ShouldBe("1000: M 0 10 L 0 110 L -100 130 Z");
        Drawn(turned, moved).ShouldBe("1000: M -30 60 L -30 160 L -130 160 Z");
        // What the font itself moves by is in ems.
        Drawn([0.001, 0, 0, 0.001, 0.02, 0.01], leaned).ShouldBe("1000: M 30 10 L 130 10 L 150 110 Z");
        // A part without one has that of the font.
        Drawn(turned, null).ShouldBe("1000: M 0 10 L 0 110 L -100 110 Z");

        static string Drawn(double[] whole, double[]? part)
        {
            var font = OpenTypeFont.Load(SyntheticCff.InParts(whole, [part], (0, [End]), (0, Triangle)));
            return $"{font.UnitsPerEm}: {Written(sink => font.DrawGlyph(1, sink))}";
        }
    }

    [Fact]
    public void AFontOfPartsThatHasNone_IsDamaged()
        => Should.Throw<InvalidDataException>(() => OpenTypeFont.Load(SyntheticCff.InParts(null, [], (0, [End]), (0, Triangle)))).Message.ShouldContain("FDArray");

    [Fact]
    public void InAnOpenTypeFont_TheUnitsAreThoseOfItsHead()
    {
        // 'head' says 2,000 units an em. A matrix of the whole font leans it and sizes nothing, as in FreeType; that of a part
        // is told by it.
        double[] leaned = [0.001, 0, 0.0002, 0.001, 0, 0];
        Drawn(SyntheticCff.Program(null, [End], Triangle)).ShouldBe("M 10 0 L 110 0 L 110 100 Z");
        Drawn(SyntheticCff.Program(leaned, [End], Triangle)).ShouldBe("M 10 0 L 110 0 L 130 100 Z");
        Drawn(SyntheticCff.InParts(null, [[0.0005, 0, 0, 0.0005, 0, 0]], (0, [End]), (0, Triangle))).ShouldBe("M 10 0 L 110 0 L 110 100 Z");
        Drawn(SyntheticCff.InParts(null, [Thousandth], (0, [End]), (0, Triangle))).ShouldBe("M 20 0 L 220 0 L 220 200 Z");

        static string Drawn(byte[] program)
        {
            var font = OpenTypeFont.Load(InOpenType(program, unitsPerEm: 2000, glyphs: 2));
            font.UnitsPerEm.ShouldBe((ushort)2000);
            return Written(sink => font.DrawGlyph(1, sink));
        }
    }

    [Fact]
    public void APartOfAnAccentedLetter_IsLeanedOnce()
    {
        // 'C' is composed of 'A' and of 'B', which is moved by 20 and 100 before the whole is leaned.
        byte[] composed = [N(0), N(50), SideBearingAndWidth, N(0), N(20), N(100), N('A'), N('B'), 12, 6];
        byte[] letter = [N(0), N(50), SideBearingAndWidth, N(0), N(0), Move, N(50), N(0), Line, N(0), N(50), Line, 9, End];
        var font = Type1Font.LoadType1(SyntheticType1.Program("0.001 0 0.0002 0.001 0 0", 4, [], ("A", letter), ("B", letter), ("C", composed)));

        Written(sink => font.DrawGlyph("C", sink)).ShouldBe("M 0 0 L 50 0 L 60 50 Z M 40 100 L 90 100 L 100 150 Z");
    }

    private static byte N(int value) => (byte)(value + 139);

    // The three tables that a CFF needs around it.
    private static byte[] InOpenType(byte[] cff, int unitsPerEm, int glyphs)
    {
        var head = new byte[54];
        BinaryPrimitives.WriteUInt16BigEndian(head.AsSpan(18), (ushort)unitsPerEm);
        byte[] maxp = [0, 0, 0x50, 0, (byte)(glyphs >> 8), (byte)glyphs];
        (string Tag, byte[] Data)[] tables = [("CFF ", cff), ("head", head), ("maxp", maxp)];

        var font = new List<byte>([.. "OTTO"u8, 0, (byte)tables.Length, 0, 0, 0, 0, 0, 0]);
        var at = 12 + 16 * tables.Length;
        foreach (var (tag, data) in tables)
        {
            font.AddRange([.. Encoding.ASCII.GetBytes(tag), 0, 0, 0, 0, .. U32(at), .. U32(data.Length)]);
            at += data.Length;
        }
        return [.. font, .. tables.SelectMany(t => t.Data)];

        static byte[] U32(int value) => [(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value];
    }

    private static string Written(Action<IGlyphSink> draw)
    {
        var sink = new Writer();
        draw(sink);
        return string.Join(' ', sink.Steps);
    }

    private sealed class Writer : IGlyphSink
    {
        public List<string> Steps { get; } = [];

        public void MoveTo(float x, float y) => Steps.Add($"M {At(x, y)}");
        public void LineTo(float x, float y) => Steps.Add($"L {At(x, y)}");
        public void QuadTo(float cx, float cy, float x, float y) => Steps.Add($"Q {At(cx, cy)} {At(x, y)}");
        public void CubicTo(float c1x, float c1y, float c2x, float c2y, float x, float y) => Steps.Add($"C {At(c1x, c1y)} {At(c2x, c2y)} {At(x, y)}");
        public void Close() => Steps.Add("Z");

        private static string At(float x, float y) => string.Create(CultureInfo.InvariantCulture, $"{MathF.Round(x, 2) + 0f:0.##} {MathF.Round(y, 2) + 0f:0.##}");
    }
}
