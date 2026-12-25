using SharpAstro.Fonts.Tables.Cbdt;
using SharpAstro.Fonts.Tables.Cblc;
using SharpAstro.Png;

namespace SharpAstro.Fonts.Color;

/// <summary>
/// Decode a CBDT PNG-bitmap glyph into a <see cref="ColorBitmap"/>.
///
/// <para>If the requested PPEM differs from the strike PPEM, the image is
/// resampled with bilinear filtering so the output matches the caller's
/// expected size. Stateless / per-call — safe for concurrent use.</para>
/// </summary>
internal static class CbdtRenderer
{
    public static ColorBitmap? TryRender(OpenTypeFont font, uint glyphId, float pixelsPerEm)
    {
        if (font.Cblc is null || font.Cbdt is null) return null;
        var strike = font.Cblc.PickStrike(pixelsPerEm);
        if (strike is null) return null;

        var img = font.Cbdt.GetImage(strike, glyphId);
        if (img is null) return null;

        // Decode PNG -> RGBA8 via the dedicated SharpAstro.Png codec. TryDecodeRgba8
        // expands every color type (greyscale / RGB / indexed / +alpha / RGBA) at
        // 8/16-bit; a variant it can't expand (or a malformed glyph) is false -> null
        // (skip). CBDT color glyphs are RGBA8 (type 6) here, which it returns without
        // an expansion copy.
        if (!PngImageDecoder.TryDecodeRgba8(img.Value.Png.Span, out var srcPixels, out var srcW, out var srcH))
            return null;

        // Scale so srcH (≈ strike.PpemY) → pixelsPerEm.
        var scale = pixelsPerEm / strike.PpemY;
        var dstW = Math.Max(1, (int)MathF.Round(srcW * scale));
        var dstH = Math.Max(1, (int)MathF.Round(srcH * scale));

        byte[] pixels;
        if (dstW == srcW && dstH == srcH)
        {
            pixels = srcPixels;
        }
        else
        {
            pixels = ResampleBilinear(srcPixels, srcW, srcH, dstW, dstH);
        }

        // Bearings: provided by the format (for 17/18) or by const metrics
        // (format 19 / index format 2). Scale to requested PPEM.
        var left = (int)MathF.Round(img.Value.BearingX * scale);
        var top = (int)MathF.Round(img.Value.BearingY * scale);
        return new ColorBitmap(pixels, dstW, dstH, left, top);
    }

    private static byte[] ResampleBilinear(byte[] src, int sw, int sh, int dw, int dh)
    {
        var dst = new byte[dw * dh * 4];
        var fx = (sw - 1f) / Math.Max(1, dw - 1);
        var fy = (sh - 1f) / Math.Max(1, dh - 1);

        for (var y = 0; y < dh; y++)
        {
            var sy = y * fy;
            var y0 = (int)sy;
            var y1 = Math.Min(sh - 1, y0 + 1);
            var ty = sy - y0;
            for (var x = 0; x < dw; x++)
            {
                var sx = x * fx;
                var x0 = (int)sx;
                var x1 = Math.Min(sw - 1, x0 + 1);
                var tx = sx - x0;

                var i00 = (y0 * sw + x0) * 4;
                var i10 = (y0 * sw + x1) * 4;
                var i01 = (y1 * sw + x0) * 4;
                var i11 = (y1 * sw + x1) * 4;
                var di = (y * dw + x) * 4;

                // Each of the four gives its colour by its share of the pixel times its own alpha. An empty one has none to
                // give, whatever the PNG holds there: Noto's hold a dark green, which was a rim round every glyph (#56).
                var w00 = (1f - tx) * (1f - ty) * src[i00 + 3];
                var w10 = tx * (1f - ty) * src[i10 + 3];
                var w01 = (1f - tx) * ty * src[i01 + 3];
                var w11 = tx * ty * src[i11 + 3];
                var alpha = w00 + w10 + w01 + w11;
                if (alpha < 0.5f) continue;   // comes out as 0: left empty

                for (var c = 0; c < 3; c++)
                {
                    var mixed = (src[i00 + c] * w00 + src[i10 + c] * w10 + src[i01 + c] * w01 + src[i11 + c] * w11) / alpha;
                    dst[di + c] = (byte)Math.Clamp((int)(mixed + 0.5f), 0, 255);
                }
                dst[di + 3] = (byte)Math.Clamp((int)(alpha + 0.5f), 0, 255);
            }
        }
        return dst;
    }
}
