using SharpAstro.Fonts.IO;
using SharpAstro.Fonts.Outlines;
using SharpAstro.Fonts.Tables.Loca;

namespace SharpAstro.Fonts.Tables.Glyf;

/// <summary>
/// Lazy view over the 'glyf' table. Holds only the raw byte slice + a
/// reference to the parsed 'loca' offsets — outlines are decoded on demand
/// in <see cref="LoadGlyph(uint)"/>.
///
/// Thread-safe: all state is immutable; parsing allocates per-call.
/// </summary>
public sealed class GlyfTable
{
    private readonly ReadOnlyMemory<byte> _data;
    private readonly LocaTable _loca;

    public GlyfTable(ReadOnlyMemory<byte> data, LocaTable loca)
    {
        _data = data;
        _loca = loca;
    }

    /// <summary>
    /// Decode an outline. Returns <see cref="Outline.Empty"/> for glyphs with
    /// zero length in 'loca' (e.g. space), and for those that it puts outside the table.
    /// </summary>
    /// <exception cref="InvalidDataException">The glyph is a composite that is part of itself, or of more parts or
    /// points than a glyph can have.</exception>
    public Outline LoadGlyph(uint glyphId) => LoadGlyph(glyphId, null, null);

    /// <summary>
    /// Decode an outline applying per-component offset variation deltas when
    /// <paramref name="componentOffsetDeltas"/> is non-null. Only used for
    /// composite glyphs where gvar provides component-anchor adjustments.
    /// Each element is (dx, dy) to add to the corresponding component's
    /// arg1/arg2 translation values before assembling the composite outline.
    /// </summary>
    public Outline LoadGlyphWithVariation(uint glyphId,
        (float Dx, float Dy)[]? componentOffsetDeltas) => LoadGlyph(glyphId, componentOffsetDeltas, null);

    /// <param name="parts">What has been loaded so far for the composite that this glyph is a part of, and null for a
    /// glyph asked for by itself.</param>
    internal Outline LoadGlyph(uint glyphId, (float Dx, float Dy)[]? componentOffsetDeltas, GlyphParts? parts)
    {
        var span = BytesOf(glyphId);
        return span.IsEmpty ? Outline.Empty : DecodeGlyph(span, componentOffsetDeltas, parts);
    }

    /// <summary>
    /// The glyph's bytes, and none where it has no outline. 'loca' must be in order, and in some fonts it is not, whose
    /// letters are whole all the same. FreeType draws them, and so does this: where the next glyph begins before this one,
    /// this one may take what is left of the table, of which its own header says how much it needs. A glyph that begins or
    /// ends past the table is none, but for the last one, which has what is there.
    /// </summary>
    private ReadOnlySpan<byte> BytesOf(uint glyphId)
    {
        var (start, end, length) = (_loca.GetOffset(glyphId), _loca.GetOffset(glyphId + 1), (uint)_data.Length);
        if (start > length || (end > length && glyphId + 1 != _loca.Count)) return default;
        return _data.Span[(int)start..(int)(end < start ? length : Math.Min(end, length))];
    }

    /// <summary>
    /// Returns true if the glyph at <paramref name="glyphId"/> is a composite
    /// glyph (numContours == -1). Returns false for empty / simple glyphs.
    /// </summary>
    public bool IsComposite(uint glyphId)
    {
        var span = BytesOf(glyphId);
        if (span.Length < 2) return false;
        // numContours is the first int16; negative = composite.
        return (short)((span[0] << 8) | span[1]) < 0;
    }

    /// <summary>
    /// Count the number of components in a composite glyph. Used to
    /// determine how many gvar delta entries to read for component-offset
    /// variation. Returns 0 for non-composite or empty glyphs.
    /// </summary>
    public int GetComponentCount(uint glyphId)
    {
        var span = BytesOf(glyphId);
        if (span.Length < HeaderBytes) return 0;
        var r = new BigEndianReader(span);
        if (r.ReadInt16() >= 0) return 0;  // not composite
        r.Skip(8);  // skip bbox

        var count = 0;
        while (NextComponent(ref r, out _, out _)) count++;
        return count;
    }

    /// <summary>
    /// The glyph whose entry in 'hmtx' places <paramref name="glyphId"/>, and where that glyph's outline begins (its
    /// header's xMin): the glyph itself, or the last of a composite's parts that is to lend its metrics
    /// (USE_MY_METRICS), and of that one the same again.
    /// </summary>
    internal (uint GlyphId, short XMin) PlacedBy(uint glyphId)
    {
        const ushort UseMyMetrics = 0x0200;
        for (var depth = 0; depth < NestingLimits.MaxDepth; depth++)
        {
            var span = BytesOf(glyphId);
            if (span.Length < HeaderBytes) return (glyphId, 0); // no outline, so it begins nowhere
            var r = new BigEndianReader(span);
            var isComposite = r.ReadInt16() < 0;
            var xMin = r.ReadInt16();
            r.Skip(6);

            uint? lends = null;
            while (isComposite && NextComponent(ref r, out var flags, out var part))
                if ((flags & UseMyMetrics) != 0) lends = part;
            if (lends is not { } lending) return (glyphId, xMin);
            glyphId = lending;
        }
        return (glyphId, 0);
    }

    private const int HeaderBytes = 10;

    /// <summary>Reads which glyph a composite's next part is and steps over the rest of it. False behind the last
    /// one: its flags do not say that more come, which <paramref name="r"/> then no longer has.</summary>
    private static bool NextComponent(ref BigEndianReader r, out ushort flags, out ushort glyphId)
    {
        // Composite flag constants (duplicated from CompositeGlyphParser for self-containment).
        const ushort ArgsAreWords       = 0x0001;
        const ushort WeHaveAScale       = 0x0008;
        const ushort MoreComponents     = 0x0020;
        const ushort WeHaveAnXAndYScale = 0x0040;
        const ushort WeHaveATwoByTwo    = 0x0080;

        (flags, glyphId) = (0, 0);
        if (r.Remaining < 4) return false;
        flags = r.ReadUInt16();
        glyphId = r.ReadUInt16();
        // Skip arg1+arg2
        r.Skip((flags & ArgsAreWords) != 0 ? 4 : 2);
        // Skip transform
        if ((flags & WeHaveAScale) != 0) r.Skip(2);
        else if ((flags & WeHaveAnXAndYScale) != 0) r.Skip(4);
        else if ((flags & WeHaveATwoByTwo) != 0) r.Skip(8);
        // Behind the last part may stand the glyph's program: nothing of it is taken for another part.
        if ((flags & MoreComponents) == 0) r.Position = r.Length;
        return true;
    }

    private Outline DecodeGlyph(ReadOnlySpan<byte> span,
        (float Dx, float Dy)[]? componentOffsetDeltas, GlyphParts? parts)
    {
        var r = new BigEndianReader(span);
        var numContours = r.ReadInt16();
        var xMin = r.ReadInt16();
        var yMin = r.ReadInt16();
        var xMax = r.ReadInt16();
        var yMax = r.ReadInt16();
        var bounds = (xMin, yMin, xMax, yMax);

        if (numContours >= 0)
        {
            var outline = SimpleGlyphParser.Parse(ref r, numContours, bounds);
            parts?.CountPoints(outline.PointCount);
            return outline;
        }

        // Composite glyph: -1. Pass component offset deltas for gvar variation.
        return CompositeGlyphParser.Parse(ref r, bounds, parts ?? new GlyphParts(this), componentOffsetDeltas);
    }
}
