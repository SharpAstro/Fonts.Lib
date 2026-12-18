namespace SharpAstro.Fonts.Rendering;

/// <summary>
/// Raw RGBA bitmap of a single rasterized glyph. Not the 8-bit coverage <see cref="SharpAstro.Fonts.Rasterizer.GlyphBitmap"/>,
/// which carries no colour, bearing or advance.
/// BearingX is the horizontal distance from the pen position to the left edge of the glyph (FreeType bitmap_left).
/// BearingY is the distance from the baseline to the top of the glyph (FreeType bitmap_top).
/// IsColored is true for COLR/CBDT/SVG color glyphs; these have embedded colors, so a foreground tint is wrong for them; GlyphTint redraws them in a palette of one hue instead.
/// </summary>
public readonly record struct RgbaGlyphBitmap(byte[] Rgba, int Width, int Height, int BearingX, int BearingY, float AdvanceX, bool IsColored = false);
