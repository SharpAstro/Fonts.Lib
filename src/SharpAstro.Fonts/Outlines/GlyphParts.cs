using SharpAstro.Fonts.Tables.Glyf;

namespace SharpAstro.Fonts.Outlines;

/// <summary>
/// Loads what ONE composite glyph is made of, the parts of its parts with them, and refuses a glyph that has no end: one
/// that is part of itself, or whose parts multiply from level to level (see <see cref="NestingLimits"/>).
/// </summary>
internal sealed class GlyphParts(GlyfTable table)
{
    private int _depth;
    private int _parts;
    private int _points;

    /// <exception cref="InvalidDataException">The composite nests too deep, or is made of too much.</exception>
    public Outline Load(uint glyphId)
    {
        if (_depth >= NestingLimits.MaxDepth)
            throw new InvalidDataException($"Composite glyph: its parts nest more than {NestingLimits.MaxDepth} deep, at glyph {glyphId}.");
        if (++_parts > NestingLimits.MaxParts)
            throw new InvalidDataException($"Composite glyph: more than {NestingLimits.MaxParts} parts.");
        _depth++;
        var outline = table.LoadGlyph(glyphId, null, this);
        _depth--;
        return outline;
    }

    /// <summary>Counts the points of a part that is no composite itself.</summary>
    public void CountPoints(int points)
    {
        _points += points;
        if (_points > NestingLimits.MaxParts)
            throw new InvalidDataException($"Composite glyph: more than {NestingLimits.MaxParts} points.");
    }
}
