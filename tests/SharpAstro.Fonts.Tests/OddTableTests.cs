using System.Buffers.Binary;
using System.Text;
using SharpAstro.Fonts.Outlines;
using SharpAstro.Fonts.Rendering;
using SharpAstro.Fonts.Tables;
using SharpAstro.Fonts.Tables.Cff;
using SharpAstro.Fonts.Tables.Cmap;
using SharpAstro.Fonts.Tables.Glyf;
using SharpAstro.Fonts.Tables.Loca;
using SharpAstro.Fonts.Type1;

namespace SharpAstro.Fonts.Tests;

/// <summary>
/// Fonts whose letters are whole and one of whose tables is not as the specification wants it. PDF producers write them when
/// they take a few letters out of a font, and FreeType draws them: one odd number is no reason to do without all letters.
/// </summary>
public sealed class OddTableTests
{
    // ---- Type 1: what stands before each glyph's program ---------------------------------------------------

    [Theory]
    [InlineData(4)]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(9)]
    // Not encrypted at all, which some converters write.
    [InlineData(-1)]
    public void AType1Letter_BeginsBehindAsManyRandomBytesAsTheFontSays(int lenIV)
    {
        // The first line is in the letter's own program, the other one in a subroutine.
        const byte call = 10, back = 11, move = 21, line = 5, end = 14, sideBearingAndWidth = 13;
        byte[] letter = [N(0), N(50), sideBearingAndWidth, N(10), N(0), move, N(100), N(0), line, N(0), call, end];
        var font = Type1Font.LoadType1(SyntheticType1.Program("0.001 0 0 0.001 0 0", lenIV, [[N(0), N(70), line, back]], ("A", letter)));

        var sink = new Points();
        font.DrawGlyph("A", sink).ShouldBeTrue();
        sink.All.ShouldBe([(10, 0), (110, 0), (110, 70)]);
    }

    // ---- CFF: a number that is none --------------------------------------------------------------------------

    [Theory]
    [InlineData("0.001", 0.001)]
    [InlineData("-2.25", -2.25)]
    [InlineData("5E3", 5000)]
    [InlineData("", 0)]
    [InlineData("-", 0)]
    [InlineData("1.2.3", 0)]
    [InlineData("1E", 0)]
    public void ARealNumberThatIsNone_IsZero(string written, double value)
    {
        var dict = CffDict.Parse([.. SyntheticCff.Real(written), 139 + 7, 12, 7]);

        // What stands behind it is read, too.
        dict.TryGetArray(TopDictOps.FontMatrix, out var numbers).ShouldBeTrue();
        numbers.ShouldBe([value, 7]);
    }

    [Fact]
    public void ARealNumberOfAnyLength_EndsWithItsDictionary()
    {
        var dict = CffDict.Parse([.. SyntheticCff.Real("0." + new string('0', 300) + "5"), 12, 7]);
        dict.TryGetArray(TopDictOps.FontMatrix, out var numbers).ShouldBeTrue();
        numbers.ShouldBe([0]);

        // Nothing says that it ends, so it goes on to the end of the dictionary and belongs to no entry.
        CffDict.Parse([139, 15, 30, 0x12, 0x34]).Entries.Count.ShouldBe(1);
    }

    // ---- hmtx and vmtx: another number of entries than glyphs ---------------------------------------------

    [Fact]
    public void MoreWidthsThanGlyphs_AreNobodys()
    {
        var (advances, bearings) = LongMetrics.Read(Big(500, 10, 600, 20, 700, 30), stated: 3, numGlyphs: 2);
        advances.ShouldBe([(ushort)500, (ushort)600]);
        bearings.ShouldBe([(short)10, (short)20]);
    }

    [Fact]
    public void GlyphsWithoutAWidthOfTheirOwn_HaveTheLastOne()
    {
        var (advances, bearings) = LongMetrics.Read(Big(500, 10, 600, 20, 30), stated: 2, numGlyphs: 4);
        advances.ShouldBe([(ushort)500, (ushort)600, (ushort)600, (ushort)600]);
        // The list of bearings is one short.
        bearings.ShouldBe([(short)10, (short)20, (short)30, (short)0]);
    }

    [Fact]
    public void AListOfWidthsThatIsCutShort_LeavesTheOthersAtZero()
    {
        // Three are stated, one and a half are there: the half is no bearing of a later glyph.
        var (advances, bearings) = LongMetrics.Read(Big(500, 10, 600), stated: 3, numGlyphs: 5);
        advances.ShouldBe([(ushort)500, (ushort)0, (ushort)0, (ushort)0, (ushort)0]);
        bearings.ShouldBe([(short)10, (short)0, (short)0, (short)0, (short)0]);
    }

    // ---- loca: places out of order, too few, and past the end ---------------------------------------------

    [Fact]
    public void AGlyphWhoseNextOneBeginsBeforeIt_IsDrawn()
    {
        // The glyphs are in the table in the order 2, 0, 1.
        byte[][] glyphs = [Triangle(10), Triangle(20), Triangle(30)];
        var at = glyphs[0].Length;
        var table = Table([.. glyphs[2], .. glyphs[0], .. glyphs[1]], at, 2 * at, 0, at);

        Xs(table, 0).ShouldBe([0, 10, 10]);
        Xs(table, 1).ShouldBe([0, 20, 20]);
        Xs(table, 2).ShouldBe([0, 30, 30]);
        table.IsComposite(1).ShouldBeFalse();
        table.PlacedBy(1).ShouldBe((1u, (short)0));
    }

    [Fact]
    public void AGlyphPastTheEndOfTheTable_IsNone()
    {
        var glyph = Triangle(10);
        var length = glyph.Length;

        // The second one begins past the end; the first one ends there, and it is not the last.
        var table = Table(glyph, 0, length + 1, length + 50);
        table.LoadGlyph(0).IsEmpty.ShouldBeTrue();
        table.LoadGlyph(1).IsEmpty.ShouldBeTrue();
        table.GetComponentCount(1).ShouldBe(0);

        // The last one has what is there.
        Xs(Table(glyph, 0, length + 7), 0).ShouldBe([0, 10, 10]);
        // One that begins where the table ends has nothing.
        Table(glyph, 0, length, length).LoadGlyph(1).IsEmpty.ShouldBeTrue();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void GlyphsForWhichThereIsNoPlace_HaveNoOutline(short format)
    {
        var glyph = Triangle(10);
        var end = glyph.Length;
        byte[] places = format == 0 ? Big(0, end / 2) : Big(0, 0, 0, end);
        var loca = LocaTable.Parse(places, format, numGlyphs: 4);
        var table = new GlyfTable(glyph, loca);

        loca.Count.ShouldBe(4);
        Xs(table, 0).ShouldBe([0, 10, 10]);
        for (var i = 1u; i < 4; i++) table.LoadGlyph(i).IsEmpty.ShouldBeTrue();
    }

    // ---- glyph 0, asked for by its number -----------------------------------------------------------------

    [Theory]
    [InlineData(Fixtures.DejaVuSans)]
    [InlineData(Fixtures.SourceSans3)]
    public void GlyphZero_IsFoundByItsNumberAlone(string fixture)
    {
        var path = Fixtures.Path(fixture);
        using var fonts = new ManagedFontRasterizer();
        var font = OpenTypeFont.LoadFromFile(path);

        // By a letter, or by a code that the font's tables do not have, it says that there is none.
        foreach (var hint in new[] { GlyphMapHint.Auto, GlyphMapHint.EmbeddedSubset })
            fonts.ResolveGlyphIdentity(path, default, 0, hint).ShouldBe(default);
        fonts.ResolveGlyphIdentity(path, new Rune(0x10FFFF), -1, GlyphMapHint.CharCodeIsGID).ShouldBe(default);
        fonts.ResolveGlyphIdentity(path, default, font.NumGlyphs, GlyphMapHint.CharCodeIsGID).ShouldBe(default);

        var zero = fonts.ResolveGlyphIdentity(path, default, 0, GlyphMapHint.CharCodeIsGID);
        zero.ShouldNotBe(default);
        zero.ShouldBe(fonts.ResolveGlyphIdentity(path, default, 0, GlyphMapHint.CharCodeIsGID));

        var (written, expected) = (new Points(), new Points());
        fonts.TryDrawGlyphOutline(path, zero, written, out var unitsPerEm).ShouldBeTrue();
        unitsPerEm.ShouldBe(font.UnitsPerEm);
        font.DrawGlyph(0, expected);
        expected.All.ShouldNotBeEmpty();
        written.All.ShouldBe(expected.All);

        // In pictures, and in what is said of one before it is made.
        var drawn = fonts.RasterizeGlyphByType1Name(path, 32, zero.Type1Name);
        drawn.Rgba.Any(b => b != 0).ShouldBeTrue();
        var field = fonts.RasterizeGlyphMtsdfByType1Name(path, 32, zero.Type1Name);
        var measured = fonts.MeasureGlyphMtsdfByType1Name(path, 32, zero.Type1Name);
        field.Width.ShouldBeGreaterThan(0);
        (measured.Width, measured.Height, measured.BearingX, measured.BearingY, measured.AdvanceX)
            .ShouldBe((field.Width, field.Height, field.BearingX, field.BearingY, field.AdvanceX));
        field.AdvanceX.ShouldBeGreaterThan(0);
    }

    [Fact]
    public void AnOpenTypeFont_HasNoOtherGlyphByAName()
    {
        var path = Fixtures.Path(Fixtures.SourceSans3);
        using var fonts = new ManagedFontRasterizer();

        foreach (var name in new[] { "A", "", null })
        {
            fonts.RasterizeGlyphByType1Name(path, 32, name).ShouldBe(default);
            fonts.RasterizeGlyphMtsdfByType1Name(path, 32, name).ShouldBe(default);
            fonts.MeasureGlyphMtsdfByType1Name(path, 32, name).ShouldBe(default);
        }
        fonts.TryDrawGlyphOutline(path, new GlyphIdentity(0, "A"), new Points(), out _).ShouldBeFalse();
        // Of a font that is not there, nothing by any name.
        fonts.RasterizeGlyphByType1Name("mem:none", 32, ".notdef").ShouldBe(default);
        fonts.RasterizeGlyphMtsdfByType1Name("mem:none", 32, ".notdef").ShouldBe(default);
        fonts.MeasureGlyphMtsdfByType1Name("mem:none", 32, ".notdef").ShouldBe(default);
    }

    private static byte N(int value) => (byte)(value + 139);

    private static byte[] Big(params int[] words) => [.. words.SelectMany(w => new[] { (byte)(w >> 8), (byte)w })];

    // (0, 0), (width, 0), (width, 10), with an even number of bytes, as short places need them.
    private static byte[] Triangle(byte width) =>
        [.. Big(1, 0, 0, width, 10, 2, 0), 0x31, 0x33, 0x35, width, 10, 0];

    private static GlyfTable Table(byte[] data, params int[] places)
    {
        var loca = new byte[places.Length * 4];
        for (var i = 0; i < places.Length; i++) BinaryPrimitives.WriteInt32BigEndian(loca.AsSpan(i * 4), places[i]);
        return new GlyfTable(data, LocaTable.Parse(loca, 1, (ushort)(places.Length - 1)));
    }

    private static int[] Xs(GlyfTable table, uint glyph)
    {
        var outline = table.LoadGlyph(glyph);
        return [.. Enumerable.Range(0, outline.PointCount).Select(i => (int)outline.X[i])];
    }

    private sealed class Points : IGlyphSink
    {
        public List<(float X, float Y)> All { get; } = [];

        public void MoveTo(float x, float y) => All.Add((x, y));
        public void LineTo(float x, float y) => All.Add((x, y));
        public void QuadTo(float cx, float cy, float x, float y) => All.AddRange([(cx, cy), (x, y)]);
        public void CubicTo(float c1x, float c1y, float c2x, float c2y, float x, float y) => All.AddRange([(c1x, c1y), (c2x, c2y), (x, y)]);
        public void Close() { }
    }
}
