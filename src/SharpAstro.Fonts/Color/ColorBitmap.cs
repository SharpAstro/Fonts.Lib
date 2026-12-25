namespace SharpAstro.Fonts.Color;

/// <summary>
/// 32-bit RGBA bitmap output for color glyphs (COLR / CBDT / sbix).
/// Same <see cref="Left"/> / <see cref="Top"/> conventions as
/// <see cref="Rasterizer.GlyphBitmap"/>: pixels right of pen, pixels above
/// baseline.
///
/// <para>Immutable. Pixels stored row-major as R,G,B,A (length = 4*W*H), and
/// the colour is straight, never premultiplied: a partly covered pixel holds
/// the glyph's colour and its coverage, and whoever draws it multiplies the
/// two.</para>
/// </summary>
public sealed class ColorBitmap
{
    public byte[] Pixels { get; }
    public int Width { get; }
    public int Height { get; }
    public int Left { get; }
    public int Top { get; }

    public ColorBitmap(byte[] pixels, int width, int height, int left, int top)
    {
        Pixels = pixels;
        Width = width;
        Height = height;
        Left = left;
        Top = top;
    }

    public static readonly ColorBitmap Empty = new([], 0, 0, 0, 0);
    public bool IsEmpty => Width == 0 || Height == 0;

    /// <summary>
    /// Source-over blend a single pixel with non-premultiplied color and a
    /// per-pixel coverage in [0,255]. Convenience for paint renderers.
    /// </summary>
    internal void BlendOver(int x, int y, RGBAColor32 color, byte coverage)
    {
        if ((uint)x >= (uint)Width || (uint)y >= (uint)Height || coverage == 0)
            return;

        var srcA = (color.Alpha * coverage + 127) / 255;
        if (srcA == 0) return;

        var i = (y * Width + x) * 4;

        // Standard SVG/CSS source-over with non-premultiplied alpha: each colour counts for its own alpha, the one below
        // for what the one above leaves of it, and their sum is divided out again. Without that a colour on an empty
        // pixel is the colour times its alpha, which whoever draws the bitmap multiplies once more: a dark rim round
        // every COLR glyph (#56). The weights are in 255ths of an alpha; on an opaque pixel they add up to 255 * 255.
        var above = srcA * 255;
        var below = Pixels[i + 3] * (255 - srcA);
        var both = above + below;
        Pixels[i]     = (byte)((color.Red * above + Pixels[i] * below + both / 2) / both);
        Pixels[i + 1] = (byte)((color.Green * above + Pixels[i + 1] * below + both / 2) / both);
        Pixels[i + 2] = (byte)((color.Blue * above + Pixels[i + 2] * below + both / 2) / both);
        Pixels[i + 3] = (byte)((both + 127) / 255);
    }
}
