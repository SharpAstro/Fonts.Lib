using System.Buffers.Binary;
using SharpAstro.Fonts.Outlines;
using SharpAstro.Fonts.Tables.Glyf;
using SharpAstro.Fonts.Tables.Loca;

namespace SharpAstro.Fonts.Tests;

/// <summary>
/// A part of a composite glyph may be turned, and its four numbers say which way. Two of them were taken for one another: a part turned by a quarter was
/// turned the other way, and its offset, meant for the right way, put it beside its place. So it was with the arrows and hands of Wingdings, and with
/// all the arrows and triangles of Wingdings 3 that are made from another one.
/// </summary>
public sealed class TurnedPartTests
{
    // An L, whose turns can all be told apart: 60 wide, 100 high, its strokes 10 thick.
    private static readonly (int X, int Y)[] L = [(0, 0), (60, 0), (60, 10), (10, 10), (10, 100), (0, 100)];

    private const int Words = 0x0001, Offsets = 0x0002, More = 0x0020, FourNumbers = 0x0080, OffsetsGoWithThePart = 0x0800, OffsetsAreAsWritten = 0x1000;

    [Fact]
    public void APart_IsTurnedTheWayTheFontSays()
    {
        // In the order of the file: what x gives to x, what x gives to y, what y gives to x, what y gives to y.
        Points(Turned(0, 1, -1, 0, 100, 0)).ShouldBe([(100, 0), (100, 60), (90, 60), (90, 10), (0, 10), (0, 0)]);     // to the left
        Points(Turned(0, -1, 1, 0, 0, 60)).ShouldBe([(0, 60), (0, 0), (10, 0), (10, 50), (100, 50), (100, 60)]);      // to the right
        Points(Turned(-1, 0, 0, -1, 60, 100)).ShouldBe([(60, 100), (0, 100), (0, 90), (50, 90), (50, 0), (60, 0)]);   // upside down
        Points(Turned(1, 0, 0.5f, 1, 0, 0)).ShouldBe([(0, 0), (60, 0), (65, 10), (15, 10), (60, 100), (50, 100)]);    // leaning
        Points(Turned(0, 1, 1, 0, 0, 0)).ShouldBe([(0, 0), (0, 60), (10, 60), (10, 10), (100, 10), (100, 0)]);        // over the diagonal
    }

    /// <summary>One that is turned and made of one that is turned stands upside down.</summary>
    [Fact]
    public void APartOfAPart_IsTurnedTwice()
    {
        var glyphs = Glyphs(Plain(L), Turned(0, 1, -1, 0, 100, 0), [.. Header(-1), .. Part(1, FourNumbers, 60, 0, 0, 1, -1, 0)]);

        Outline(glyphs, 2).ShouldBe([(60, 100), (0, 100), (0, 90), (50, 90), (50, 0), (60, 0)]);
    }

    /// <summary>An offset is as it is written, unless the font says that it goes with the part.</summary>
    [Theory]
    [InlineData(0, 100, 30)]
    [InlineData(OffsetsAreAsWritten, 100, 30)]
    [InlineData(OffsetsGoWithThePart | OffsetsAreAsWritten, 100, 30)]
    [InlineData(OffsetsGoWithThePart, -30, 100)]
    public void AnOffset_GoesWithThePartWhereTheFontSaysSo(int flags, int x, int y) =>
        Points([.. Header(-1), .. Part(0, FourNumbers | flags, 100, 30, 0, 1, -1, 0)])
            .ShouldBe([(x, y), (x, y + 60), (x - 10, y + 60), (x - 10, y + 10), (x - 100, y + 10), (x - 100, y)]);

    /// <summary>A part can be hung on a point: here the turned L's third corner on the fifth of the first.</summary>
    [Fact]
    public void APartThatHangsOnAPoint_IsTurnedAndThenHung()
    {
        byte[] both = [.. Header(-1), .. Part(0, More, 0, 0), .. Part(0, FourNumbers, 4, 2, 0, 1, -1, 0, offsets: false)];

        Points(both).ShouldBe([.. L, (20, 40), (20, 100), (10, 100), (10, 50), (-80, 50), (-80, 40)]);
    }

    private static (int, int)[] Points(byte[] glyph) => Outline(Glyphs(Plain(L), glyph), 1);

    private static (int, int)[] Outline(GlyfTable glyphs, uint glyph)
    {
        Outline outline = glyphs.LoadGlyph(glyph);
        return [.. Enumerable.Range(0, outline.PointCount).Select(i => ((int)outline.X[i], (int)outline.Y[i]))];
    }

    // ---- glyphs by hand --------------------------------------------------------------------------------

    private static byte[] Turned(float xx, float yx, float xy, float yy, int dx, int dy) => [.. Header(-1), .. Part(0, FourNumbers, dx, dy, xx, yx, xy, yy)];

    private static byte[] Part(int glyph, int flags, int dx, int dy, float xx = 1, float yx = 0, float xy = 0, float yy = 1, bool offsets = true)
    {
        var words = new List<int> { flags | Words | (offsets ? Offsets : 0), glyph, dx, dy };
        if ((flags & FourNumbers) != 0) words.AddRange(new[] { xx, yx, xy, yy }.Select(v => (int)(v * 16384)));
        return Big(words);
    }

    private static byte[] Plain((int X, int Y)[] points) =>
    [
        .. Header(1), .. Big([points.Length - 1, 0]), .. points.Select(_ => (byte)1), // one outline, no program, all of its points on it
        .. Big(points.Select((p, i) => p.X - (i > 0 ? points[i - 1].X : 0))),
        .. Big(points.Select((p, i) => p.Y - (i > 0 ? points[i - 1].Y : 0))),
    ];

    private static byte[] Header(int contours) => Big([contours, 0, 0, 100, 100]);

    private static byte[] Big(IEnumerable<int> words) => [.. words.SelectMany(w => new[] { (byte)(w >> 8), (byte)w })];

    private static GlyfTable Glyphs(params byte[][] glyphs)
    {
        var loca = new byte[(glyphs.Length + 1) * 4];
        for (int i = 0, at = 0; i < glyphs.Length; i++)
            BinaryPrimitives.WriteUInt32BigEndian(loca.AsSpan((i + 1) * 4), (uint)(at += glyphs[i].Length));
        return new GlyfTable(glyphs.SelectMany(g => g).ToArray(), LocaTable.Parse(loca, 1, (ushort)glyphs.Length));
    }
}
