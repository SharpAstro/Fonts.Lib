namespace SharpAstro.Fonts.Tables.Vmtx;

/// <summary>
/// Parsed 'vmtx' (vertical metrics) table.
/// Spec: https://learn.microsoft.com/typography/opentype/spec/vmtx
///
/// Layout: <c>numberOfVMetrics</c> long-metric entries (advanceHeight + tsb)
/// followed by trailing TSB-only entries that share the last advance height.
/// </summary>
public sealed class VmtxTable
{
    private readonly ushort[] _advanceHeights;
    private readonly short[] _topSideBearings;

    private VmtxTable(ushort[] advanceHeights, short[] topSideBearings)
    {
        _advanceHeights = advanceHeights;
        _topSideBearings = topSideBearings;
    }

    public ushort GetAdvanceHeight(uint glyphId)
        => _advanceHeights[Math.Min(glyphId, (uint)_advanceHeights.Length - 1)];

    public short GetTopSideBearing(uint glyphId)
        => _topSideBearings[Math.Min(glyphId, (uint)_topSideBearings.Length - 1)];

    public static VmtxTable Parse(ReadOnlySpan<byte> data, ushort numberOfVMetrics, ushort numGlyphs)
    {
        if (numberOfVMetrics == 0)
            throw new InvalidDataException("vmtx: numberOfVMetrics must be > 0.");

        var (advanceHeights, topSideBearings) = LongMetrics.Read(data, numberOfVMetrics, numGlyphs);
        return new VmtxTable(advanceHeights, topSideBearings);
    }
}
