namespace SharpAstro.Fonts.Outlines;

/// <summary>
/// What the matrix of a Type 1 or CFF font does to a glyph beside making ems of its units: lean it, turn it, mirror it,
/// make it wider than it is high, move it. Nearly every font states one scale for both directions and nothing else, and
/// <see cref="Of"/> is null for those: their outlines are handed on as they are.
/// </summary>
internal sealed class GlyphMatrix
{
    // Half a thousandth of an em. An em is a whole number of units, and rounding it makes less than this.
    private const double Negligible = 0.0005;

    private readonly float _xx, _yx, _xy, _yy, _dx, _dy;

    private GlyphMatrix(ReadOnlySpan<double> matrix, double unitsPerEm)
    {
        _xx = (float)(matrix[0] * unitsPerEm);
        _yx = (float)(matrix[1] * unitsPerEm);
        _xy = (float)(matrix[2] * unitsPerEm);
        _yy = (float)(matrix[3] * unitsPerEm);
        _dx = (float)(matrix[4] * unitsPerEm);
        _dy = (float)(matrix[5] * unitsPerEm);
    }

    /// <summary>
    /// The matrix of a font whose outlines are handed on in <paramref name="unitsPerEm"/> units an em, or null where they
    /// are that already, and where the font's matrix is none (see <see cref="IsOne"/>).
    /// </summary>
    /// <param name="matrix">As the font states it: x' = a x + c y + e and y' = b x + d y + f, in ems.</param>
    public static GlyphMatrix? Of(ReadOnlySpan<double> matrix, double unitsPerEm)
    {
        if (!IsOne(matrix)) return null;
        var isEven = Math.Abs(matrix[0] * unitsPerEm - 1) < Negligible && Math.Abs(matrix[3] * unitsPerEm - 1) < Negligible
            && Math.Abs(matrix[1] * unitsPerEm) < Negligible && Math.Abs(matrix[2] * unitsPerEm) < Negligible
            && Math.Abs(matrix[4]) < Negligible && Math.Abs(matrix[5]) < Negligible;
        return isEven ? null : new GlyphMatrix(matrix, unitsPerEm);
    }

    /// <summary>False for fewer than six numbers, and for six that make a line or a point of every letter.</summary>
    public static bool IsOne(ReadOnlySpan<double> matrix)
        => matrix.Length >= 6 && Math.Abs(matrix[0] * matrix[3] - matrix[1] * matrix[2]) is > 0 and < double.PositiveInfinity
           && double.IsFinite(matrix[4]) && double.IsFinite(matrix[5]);

    /// <summary>How many units make an em by the first number of a matrix, or null where that leads to no size that a font
    /// can have ('head' allows 16 to 16,384).</summary>
    public static int? UnitsPerEm(ReadOnlySpan<double> matrix)
        => matrix.Length > 0 && matrix[0] > 0 && Math.Round(1 / matrix[0]) is >= 16 and <= 16384 and var units ? (int)units : null;

    /// <summary>One matrix for two: first <paramref name="first"/>, then <paramref name="second"/>.</summary>
    public static double[] Join(ReadOnlySpan<double> first, ReadOnlySpan<double> second) =>
    [
        second[0] * first[0] + second[2] * first[1],
        second[1] * first[0] + second[3] * first[1],
        second[0] * first[2] + second[2] * first[3],
        second[1] * first[2] + second[3] * first[3],
        second[0] * first[4] + second[2] * first[5] + second[4],
        second[1] * first[4] + second[3] * first[5] + second[5],
    ];

    /// <summary>A sink that hands on to <paramref name="inner"/> what it is given, by this matrix.</summary>
    public IGlyphSink Before(IGlyphSink inner) => new Sink(inner, this);

    private (float X, float Y) At(float x, float y) => (_xx * x + _xy * y + _dx, _yx * x + _yy * y + _dy);

    private sealed class Sink(IGlyphSink inner, GlyphMatrix matrix) : IGlyphSink
    {
        public void MoveTo(float x, float y)
        {
            (x, y) = matrix.At(x, y);
            inner.MoveTo(x, y);
        }

        public void LineTo(float x, float y)
        {
            (x, y) = matrix.At(x, y);
            inner.LineTo(x, y);
        }

        public void QuadTo(float cx, float cy, float x, float y)
        {
            (cx, cy) = matrix.At(cx, cy);
            (x, y) = matrix.At(x, y);
            inner.QuadTo(cx, cy, x, y);
        }

        public void CubicTo(float c1x, float c1y, float c2x, float c2y, float x, float y)
        {
            (c1x, c1y) = matrix.At(c1x, c1y);
            (c2x, c2y) = matrix.At(c2x, c2y);
            (x, y) = matrix.At(x, y);
            inner.CubicTo(c1x, c1y, c2x, c2y, x, y);
        }

        public void Close() => inner.Close();
    }
}
