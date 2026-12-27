namespace SharpAstro.Fonts.Rasterizer;

/// <summary>
/// What an <see cref="MtsdfBitmap"/> says of a glyph apart from its pixels: its size and its place, spread padding
/// included. <see cref="MsdfRasterizer.MeasureAuto"/> works it out without computing a pixel. All zero for an outline
/// with nothing to draw.
/// </summary>
/// <param name="Width">The bitmap's width in pixels.</param>
/// <param name="Height">The bitmap's height in pixels.</param>
/// <param name="Left">Pixels right of the pen X to the left edge of the bitmap (<see cref="MtsdfBitmap.Left"/>).</param>
/// <param name="Top">Pixels above the baseline to the top edge of the bitmap (<see cref="MtsdfBitmap.Top"/>).</param>
public readonly record struct MtsdfExtent(int Width, int Height, int Left, int Top)
{
    public bool IsEmpty => Width == 0 || Height == 0;
}
