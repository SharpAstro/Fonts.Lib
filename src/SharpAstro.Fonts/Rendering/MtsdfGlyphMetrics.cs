namespace SharpAstro.Fonts.Rendering;

/// <summary>
/// What an <see cref="MtsdfGlyphBitmap"/> says of a glyph apart from its pixels, under the same names and the same to
/// the bit. <see cref="ManagedFontRasterizer.MeasureGlyphMtsdfByGid"/> and
/// <see cref="ManagedFontRasterizer.MeasureGlyphMtsdfByType1Name"/> read it off the outline and the font's metrics, so
/// text can be laid out before its glyphs are rasterized.
/// </summary>
public readonly record struct MtsdfGlyphMetrics(int Width, int Height, int BearingX, int BearingY, float AdvanceX, float Spread);
