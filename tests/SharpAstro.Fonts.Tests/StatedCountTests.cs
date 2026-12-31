using SharpAstro.Fonts.Tables.Cblc;
using SharpAstro.Fonts.Tables.Cff;
using SharpAstro.Fonts.Tables.Colr;
using SharpAstro.Fonts.Tables.Hvar;
using SharpAstro.Fonts.Type1;

namespace SharpAstro.Fonts.Tests;

/// <summary>
/// Counts and lengths that a font states far beyond its own size: a few damaged bytes that ask for gigabytes. They are
/// refused before anything is made of that length, and as damage (<see cref="InvalidDataException"/>), not as a lack of
/// memory.
/// </summary>
public sealed class StatedCountTests
{
    [Theory]
    [InlineData(1, true)]
    [InlineData(2, false)]
    [InlineData(0x3FFF_FFFF, false)]
    [InlineData(uint.MaxValue, false)]
    public void AListOfLayers_HasRoomForWhatItStates(uint layers, bool fits)
    {
        // Version 1, nothing of version 0, no colour glyphs, the list of layers at 34 with one offset in it.
        byte[] table = [0, 1, .. new byte[12], 0, 0, 0, 0, 0, 0, 0, 34, .. new byte[12], .. U32(layers), 0, 0, 0, 4];
        Holds(() => ColrTable.Parse(table), fits);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(2, false)]
    [InlineData(uint.MaxValue, false)]
    public void AListOfColourGlyphs_HasRoomForWhatItStates(uint glyphs, bool fits)
    {
        byte[] table = [0, 1, .. new byte[12], 0, 0, 0, 34, 0, 0, 0, 0, .. new byte[12], .. U32(glyphs), 0, 5, 0, 0, 0, 10];
        Holds(() => ColrTable.Parse(table), fits);
    }

    [Theory]
    [InlineData(1, 0, true)]
    [InlineData(2, 0, false)]
    [InlineData(uint.MaxValue, 0, false)]
    [InlineData(1, 1, true)]
    [InlineData(1, 2, false)]
    [InlineData(1, uint.MaxValue, false)]
    public void ATableOfBitmapSizes_HasRoomForWhatItStates(uint sizes, uint ranges, bool fits)
    {
        // One size of 48 bytes, whose ranges of glyphs are behind it: a record of eight bytes, and the header of the
        // range itself, of a format that has nothing more in it.
        byte[] table =
        [
            0, 2, 0, 0, .. U32(sizes),
            .. U32(56), .. U32(16), .. U32(ranges), .. new byte[24], 0, 1, 0, 1, 16, 16, 32, 1, .. new byte[4],
            0, 1, 0, 1, 0, 0, 0, 8,
        ];
        table.Length.ShouldBe(64);
        // Where the range's own header would be there is nothing, so a range that is let in ends in another refusal.
        if (ranges == 1 && fits) Should.Throw<ArgumentOutOfRangeException>(() => CblcTable.Parse(table));
        else Holds(() => CblcTable.Parse(table), fits);
    }

    [Theory]
    [InlineData(3, true)]
    [InlineData(4, false)]
    [InlineData(uint.MaxValue, false)]
    public void AMapOfVariations_HasRoomForWhatItStates(uint entries, bool fits)
    {
        // Format 1 (a count of 32 bits), entries of two bytes.
        byte[] table = [1, 0x10, .. U32(entries), 0, 1, 0, 2, 0, 3];
        Holds(() => DeltaSetIndexMap.Parse(table), fits);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(3, false)]
    [InlineData(uint.MaxValue, false)]
    public void AnIndexOfTheNewerCompactFormat_HasRoomForWhatItStates(uint objects, bool fits)
    {
        // One object of one byte: offsets 1 and 2, then the byte. Three objects would have four offsets.
        byte[] table = [.. U32(objects), 1, 1, 2, 14];
        Holds(() => CffIndex.Parse(table, 0, cff2: true), fits);
    }

    [Theory]
    [InlineData("2000000000")]
    [InlineData("99999999999999999999999")]
    public void AType1FontThatStatesTooManySubroutines_IsReadWithTheOnesItHas(string stated)
    {
        // Subroutine 0 draws a line. A subset states what the whole font had, so stating too many is no fault as such.
        byte[] line = [140, 140, 21, 144, 144, 5, 11];
        var font = Type1Font.LoadType1(SyntheticType1.Program($"/Subrs {stated} array", ("A", [139, 189, 13, .. line[..^1], 14], null)));

        font.HasGlyph("A").ShouldBeTrue();
        font.DrawGlyph("A", new Nothing()).ShouldBeTrue();
    }

    [Theory]
    [InlineData(int.MaxValue)]
    [InlineData(int.MaxValue - 40)]
    [InlineData(4L * int.MaxValue + 12)]
    [InlineData(5000)]
    public void AType1GlyphLongerThanItsFont_IsLeftOut(long statedLength)
    {
        var font = Type1Font.LoadType1(SyntheticType1.Program("", ("A", [139, 189, 13, 14], null), ("B", [139, 189, 13, 14], statedLength)));

        font.GlyphNames.ShouldBe(["A"]);
    }

    private static void Holds(Func<object> parse, bool fits)
    {
        if (fits) parse().ShouldNotBeNull();
        else Should.Throw<InvalidDataException>(() => parse());
    }

    private static byte[] U32(uint value) => [(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value];

    private sealed class Nothing : Outlines.IGlyphSink
    {
        public void MoveTo(float x, float y) { }
        public void LineTo(float x, float y) { }
        public void QuadTo(float cx, float cy, float x, float y) { }
        public void CubicTo(float c1x, float c1y, float c2x, float c2y, float x, float y) { }
        public void Close() { }
    }
}
