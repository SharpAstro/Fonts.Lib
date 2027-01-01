using SharpAstro.Fonts.IO;

namespace SharpAstro.Fonts.Tables;

/// <summary>
/// The list that 'hmtx' and 'vmtx' both are: an advance and a bearing for each of the first glyphs, then a bearing alone for
/// the others, which share the last advance.
/// </summary>
internal static class LongMetrics
{
    /// <param name="stated">How many glyphs have an advance of their own, as 'hhea' or 'vhea' say. A subset can keep the
    /// count of the whole font, and with it more entries than it has glyphs: those behind the last glyph are nobody's.</param>
    public static (ushort[] Advances, short[] Bearings) Read(ReadOnlySpan<byte> data, ushort stated, ushort numGlyphs)
    {
        var r = new BigEndianReader(data);
        var advances = new ushort[numGlyphs];
        var bearings = new short[numGlyphs];

        ushort advance = 0;
        for (var i = 0; i < numGlyphs; i++)
        {
            if (i < stated)
            {
                // A table that is cut short says nothing of any glyph from here on. They have zeros, as in FreeType.
                if (r.Remaining < 4) break;
                advance = r.ReadUInt16();
            }
            advances[i] = advance;
            // Some fonts truncate the trailing array of bearings; guard.
            bearings[i] = r.Remaining >= 2 ? r.ReadInt16() : (short)0;
        }
        return (advances, bearings);
    }
}
