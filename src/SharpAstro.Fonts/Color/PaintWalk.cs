namespace SharpAstro.Fonts.Color;

/// <summary>
/// Counts the paints of ONE colour glyph while they are gone through. The paints form a graph, not a tree: a list of
/// layers or a glyph can be named from anywhere, so in a malformed font a paint can lead back to itself. What lies past
/// the limits (<see cref="NestingLimits"/>) is not drawn, the rest is, as with a paint this library does not know.
/// </summary>
internal sealed class PaintWalk
{
    private int _depth;
    private int _paints;
    private int _composites;

    /// <summary>Goes on to one more paint of the same level; false past the limit.</summary>
    public bool Next() => _paints < NestingLimits.MaxPaints && ++_paints > 0;

    /// <summary>Goes on to one more composite, whose two pictures are drawn apart; false past the limit.</summary>
    public bool NextComposite() => _composites < NestingLimits.MaxComposites && ++_composites > 0;

    /// <summary>Goes into a paint, which <see cref="Leave"/> ends; false past the limits, and then nothing is to be ended.</summary>
    public bool Enter()
    {
        if (_depth >= NestingLimits.MaxDepth || !Next()) return false;
        _depth++;
        return true;
    }

    public void Leave() => _depth--;
}
