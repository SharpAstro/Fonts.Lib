namespace SharpAstro.Fonts;

/// <summary>
/// How far one glyph may lead into the rest of its font: into the glyphs a composite is made of, the subroutines its
/// program calls, the paints of a colour glyph.
/// </summary>
/// <remarks>
/// <para>All of these are numbers in the file, so a damaged font, or one made to do harm, can have a glyph name itself.
/// Following it ends the process: a .NET stack overflow cannot be caught, so no caller can defend itself and the limit
/// has to be here. Fonts come out of documents and web pages, so this one library reads files nobody has vouched
/// for.</para>
/// <para>A limit on the depth alone is not enough: where every level leads on twice, thirty levels are a thousand
/// million steps. So each walk counts what it goes through as well, against a limit of its own.</para>
/// <para>What real fonts need is far below: in 550 faces of a Windows machine and of the tests, three million glyphs,
/// composites nest 4 deep, with 27 parts and 1,244 points at most, subroutines nest 8 deep (the specification allows
/// 10), the longest glyph program runs through 2,004 bytes, and colour glyphs nest 9 deep, the largest an emoji of
/// 6,665 paints, with 12 composites at most.</para>
/// </remarks>
internal static class NestingLimits
{
    /// <summary>The deepest nesting that is followed.</summary>
    public const int MaxDepth = 32;

    /// <summary>
    /// The most parts one composite glyph is made of, the parts of its parts with them, and the most points they have
    /// together: a glyph's points are numbered with 16 bits.
    /// </summary>
    public const int MaxParts = ushort.MaxValue;

    /// <summary>
    /// The most bytes one glyph program runs through, those of its subroutines at every call. Counted when a program or
    /// a subroutine starts, so that a letter does not pay for it step by step.
    /// </summary>
    public const int MaxProgramBytes = 1_000_000;

    /// <summary>The most paints one colour glyph is made of.</summary>
    public const int MaxPaints = ushort.MaxValue;

    /// <summary>
    /// The most composites among them. Each takes two pictures as large as the glyph's own, so as many as there may be
    /// paints would take minutes.
    /// </summary>
    public const int MaxComposites = 256;
}
