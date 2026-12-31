using System.Buffers.Binary;
using System.Text;
using SharpAstro.Fonts.Outlines;
using SharpAstro.Fonts.Tables.Glyf;
using SharpAstro.Fonts.Tables.Loca;

namespace SharpAstro.Fonts.Tests;

/// <summary>
/// An outline stands with its left edge at the left side bearing that 'hmtx' states, wherever it is written. The two are
/// the same nearly everywhere, but not in Symbol: its bullet stood half a point beside its place, and the pieces of its large
/// brackets, which are drawn one above the other, did not meet. FreeType moves every glyph so.
/// </summary>
public sealed class SideBearingTests
{
    [Theory]
    [InlineData(641)]
    [InlineData(-90)]
    public void AnOutline_StandsAtItsLeftSideBearing(int by)
    {
        var plain = Font(Fixtures.DejaVuSans);
        var glyph = plain.GetGlyphId('H');
        var written = plain.LoadGlyphOutline(glyph);
        var placed = Font(Fixtures.DejaVuSans, (glyph, by)).LoadGlyphOutline(glyph);

        IsMoved(placed, written, by);
        written.Instructions.ShouldNotBeNull();
        placed.Instructions.ShouldBe(written.Instructions);
    }

    /// <summary>Of the letter é it is the e that says where it stands, and the accent goes with it.</summary>
    [Fact]
    public void AComposite_StandsWhereThePartThatLendsItsMetricsDoes()
    {
        var plain = Font(Fixtures.DejaVuSans);
        var (e, accented) = (plain.GetGlyphId('e'), plain.GetGlyphId('é'));
        Table(plain).PlacedBy(accented).GlyphId.ShouldBe(e);

        IsMoved(Font(Fixtures.DejaVuSans, (e, 100)).LoadGlyphOutline(accented), plain.LoadGlyphOutline(accented), 100);
        IsMoved(Font(Fixtures.DejaVuSans, (accented, 100)).LoadGlyphOutline(accented), plain.LoadGlyphOutline(accented), 0);
    }

    [Fact]
    public void ACompositeWhosePartsLendNothing_StandsAtItsOwnBearing()
    {
        const uint composite = 126, part = 123; // three parts, none of which lends its metrics
        var plain = Font(Fixtures.DejaVuSans);
        plain.Glyf.ShouldNotBeNull().IsComposite(composite).ShouldBeTrue();

        IsMoved(Font(Fixtures.DejaVuSans, (composite, 70)).LoadGlyphOutline(composite), plain.LoadGlyphOutline(composite), 70);
        IsMoved(Font(Fixtures.DejaVuSans, (part, 70)).LoadGlyphOutline(composite), plain.LoadGlyphOutline(composite), 0);
    }

    [Theory]
    [InlineData(0, 0, 10)]      // a plain glyph
    [InlineData(2, 2, 30)]      // two parts, neither lends
    [InlineData(3, 0, 10)]      // the first lends
    [InlineData(4, 1, 20)]      // both do: the last one counts
    [InlineData(5, 1, 20)]      // a part that is a composite itself and has it lent
    [InlineData(6, 7, 0)]       // a part with no outline
    [InlineData(7, 7, 0)]       // no outline
    [InlineData(9, 9, 90)]      // what follows the parts is the glyph's program, not one more part
    public void WhoseBearingCounts(uint glyph, uint placedBy, short begins)
    {
        ByHand.PlacedBy(glyph).ShouldBe((placedBy, begins));
        ByHand.PlacedBy(8).ShouldBe((8u, (short)0)); // lends to itself, and that comes to an end
    }

    /// <summary>The same walk over a composite's parts says how many deltas a variation has for it.</summary>
    [Fact]
    public void HowManyPartsAGlyphHas() =>
        Enumerable.Range(0, 10).Select(glyph => ByHand.GetComponentCount((uint)glyph)).ShouldBe([0, 0, 2, 2, 2, 1, 1, 0, 1, 1]);

    /// <summary>A picture of it is the same picture, further to the right, with the font's own program and without.</summary>
    [Fact]
    public void APicture_IsTheSameOne_FurtherOn()
    {
        const float pixelsPerEm = 32; // 64 units to the pixel
        var plain = Font(Fixtures.DejaVuSans);
        var glyph = plain.GetGlyphId('H');
        var moved = Font(Fixtures.DejaVuSans, (glyph, 128));

        foreach (var (before, after) in new[]
        {
            (plain.RenderGlyph(glyph, pixelsPerEm), moved.RenderGlyph(glyph, pixelsPerEm)),
            (plain.RenderGlyphHinted(glyph, pixelsPerEm), moved.RenderGlyphHinted(glyph, pixelsPerEm)),
        })
        {
            before.IsEmpty.ShouldBeFalse();
            after.Left.ShouldBe(before.Left + 2);
            (after.Width, after.Height, after.Top).ShouldBe((before.Width, before.Height, before.Top));
            after.Alpha.ShouldBe(before.Alpha);
        }
    }

    [Theory]
    [InlineData('H')]
    [InlineData('é')]
    public void AVariedOutline_StandsThereToo(char letter)
    {
        var bold = new Dictionary<string, float> { ["wght"] = 900 };
        var plain = Font(Fixtures.RobotoFlex);
        var glyph = plain.GetGlyphId(letter);
        var placedBy = Table(plain).PlacedBy(glyph).GlyphId;

        var varied = plain.WithVariation(bold).LoadGlyphOutline(glyph);
        varied.X.ToArray().ShouldNotBe(plain.LoadGlyphOutline(glyph).X.ToArray());
        IsMoved(Font(Fixtures.RobotoFlex, (placedBy, 55)).WithVariation(bold).LoadGlyphOutline(glyph), varied, 55);
    }

    /// <summary>What a damaged font moves out of the 16 bits stays at their edge, and does not come in on the other side.</summary>
    [Fact]
    public void ABearingBeyondAllBounds_LeavesNothingOnTheOtherSide()
    {
        var plain = Font(Fixtures.DejaVuSans);
        var glyph = plain.GetGlyphId('H');
        var far = short.MaxValue - plain.LoadGlyphOutline(glyph).Bounds.XMin;

        var placed = Font(Fixtures.DejaVuSans, (glyph, far)).LoadGlyphOutline(glyph);
        placed.X.ToArray().ShouldAllBe(x => x == short.MaxValue);
        placed.Bounds.XMax.ShouldBe(short.MaxValue);
    }

    [Fact]
    public void WithoutATableOfBearings_AnOutlineStandsWhereItIsWritten()
    {
        var bytes = File.ReadAllBytes(Fixtures.Path(Fixtures.DejaVuSans));
        var plain = OpenTypeFont.Load(bytes);
        bytes[Record(bytes, "hmtx") + 3] = (byte)'?';
        var without = OpenTypeFont.Load(bytes);
        without.Hmtx.ShouldBeNull();

        IsMoved(without.LoadGlyphOutline(plain.GetGlyphId('H')), plain.LoadGlyphOutline(plain.GetGlyphId('H')), 0);
    }

    private static void IsMoved(Outline placed, Outline written, int by)
    {
        placed.X.ToArray().Select(x => (int)x).ShouldBe(written.X.ToArray().Select(x => x + by));
        placed.Y.ToArray().ShouldBe(written.Y.ToArray());
        placed.Flags.ToArray().ShouldBe(written.Flags.ToArray());
        placed.ContourEnds.ToArray().ShouldBe(written.ContourEnds.ToArray());
        var (xMin, yMin, xMax, yMax) = written.Bounds;
        placed.Bounds.ShouldBe(((short)(xMin + by), yMin, (short)(xMax + by), yMax));
    }

    private static GlyfTable Table(OpenTypeFont font) => font.Glyf.ShouldNotBeNull();

    // A font of the fixtures, some of its glyphs with another left side bearing in 'hmtx'.
    private static OpenTypeFont Font(string name, params (uint Glyph, int By)[] moved)
    {
        var bytes = File.ReadAllBytes(Fixtures.Path(name));
        var full = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(Start(bytes, "hhea") + 34));
        var hmtx = Start(bytes, "hmtx");
        foreach (var (glyph, by) in moved)
        {
            var bearing = bytes.AsSpan(hmtx + (glyph < full ? 4 * (int)glyph + 2 : 4 * full + 2 * ((int)glyph - full)));
            BinaryPrimitives.WriteInt16BigEndian(bearing, (short)(BinaryPrimitives.ReadInt16BigEndian(bearing) + by));
        }
        return OpenTypeFont.Load(bytes);
    }

    private static int Start(byte[] font, string tag) => (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(Record(font, tag) + 8));

    private static int Record(byte[] font, string tag) => Enumerable.Range(0, BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4)))
        .Select(i => 12 + 16 * i).First(at => Encoding.ASCII.GetString(font, at, 4) == tag);

    // ---- a table of glyphs by hand: only what says how a glyph begins and what it is made of ------------

    private const int Lends = 0x0200, HasProgram = 0x0100;

    private static GlyfTable ByHand { get; } = Glyphs(
        Header(1, 10), Header(1, 20),
        Composite(30, (0, 0), (1, 0)), Composite(35, (0, Lends), (1, 0)), Composite(40, (0, Lends), (1, Lends)), Composite(50, (4, Lends)),
        Composite(60, (7, Lends)), [], Composite(80, (8, Lends)),
        [.. Composite(90, (0, HasProgram)), 0, 6, 0x02, 0x02, 0, 1, 0, 0]); // the program: six bytes that would be a part, too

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

    private static byte[] Header(short contours, byte xMin) => [(byte)(contours >> 8), (byte)contours, 0, xMin, 0, 0, 0, 100, 0, 100];

    private static byte[] Composite(byte xMin, params (byte Glyph, int Flags)[] parts) =>
    [
        .. Header(-1, xMin),
        .. parts.SelectMany((part, i) =>
        {
            var flags = part.Flags | 0x0002 | (i + 1 < parts.Length ? 0x0020 : 0); // offsets in bytes, and whether more come
            return new byte[] { (byte)(flags >> 8), (byte)flags, 0, part.Glyph, 0, 0 };
        }),
    ];
}
