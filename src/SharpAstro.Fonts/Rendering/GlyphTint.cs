using System.Runtime.CompilerServices;

namespace SharpAstro.Fonts.Rendering;

/// <summary>
/// The two colours a colour glyph (COLR, SVG or CBDT, <see cref="RgbaGlyphBitmap.IsColored"/>) is redrawn between, for a palette of one hue such
/// as a night view in reds only. Each pixel's luma (<see cref="RGBAColor32.Luminance"/>: <c>0.299 R + 0.587 G + 0.114 B</c> of the stored sRGB
/// bytes), stretched over the range of the glyph's own solid pixels (alpha <see cref="SolidAlpha"/> or more), places it between
/// <see cref="Dark"/> and <see cref="Bright"/>. Its alpha is the glyph's, times the tint colour's own.
/// </summary>
/// <remarks>
/// The stretch is what keeps a glyph readable: without it a dark emoji comes out murky, and a silhouette in one colour loses what is inside the
/// outline (the arrows on a tile, a clock's hands). A glyph whose solid pixels are all about as bright (a range under <see cref="FlatRange"/>
/// of the whole) is drawn in <see cref="Bright"/>; so is one with no solid pixel at all (a hairline glyph at a small size, every alpha under
/// <see cref="SolidAlpha"/>), which has no range to stretch. Hue says nothing in a tinted glyph: a red and a green disc come out alike, which is the point
/// of a one-hue palette.
/// </remarks>
/// <param name="Dark">The colour of the glyph's darkest solid pixels.</param>
/// <param name="Bright">The colour of its brightest.</param>
public readonly record struct GlyphTint(RGBAColor32 Dark, RGBAColor32 Bright)
{
    /// <summary>The alpha from which a pixel counts towards the glyph's range of brightness: its antialiased edge does not.</summary>
    public const byte SolidAlpha = 128;

    /// <summary>A range of luma, as a part of the whole, below which a glyph counts as flat and is drawn in <see cref="Bright"/>.</summary>
    public const float FlatRange = 0.05f;

    // The tinted pixels of each glyph bitmap drawn, per tint, kept while the bitmap is: a renderer's cache holds the bitmap, so drawing the
    // same glyph again costs a look-up, and a bitmap the cache let go takes its tinted pixels with it.
    private static readonly ConditionalWeakTable<byte[], Tinted> Kept = new();

    /// <summary>
    /// <paramref name="glyph"/> redrawn in this tint, still a colour glyph (a renderer draws it with its own colours, as before). A glyph that
    /// is not a colour glyph, or has no pixels, comes back as it is. The result is kept per glyph bitmap and tint, at most <see cref="MaxKeptPerGlyph"/> tints per bitmap (the oldest dropped first, and made again on its next use).
    /// </summary>
    public RgbaGlyphBitmap Apply(in RgbaGlyphBitmap glyph)
    {
        if (!glyph.IsColored || glyph.Rgba is not { Length: > 0 } rgba || glyph.Width == 0 || glyph.Height == 0)
        {
            return glyph;
        }
        return glyph with { Rgba = Kept.GetValue(rgba, _ => new Tinted()).For(this, rgba) };
    }

    /// <summary>
    /// The step itself: <paramref name="rgba"/> (R, G, B, A per pixel, straight alpha, not premultiplied, as a colour glyph's bitmap is) redrawn
    /// into <paramref name="into"/>, which is as long and may be the same span.
    /// </summary>
    public void Apply(ReadOnlySpan<byte> rgba, Span<byte> into)
    {
        if (into.Length < rgba.Length)
        {
            throw new ArgumentException($"The output holds {into.Length} bytes, the glyph {rgba.Length}.", nameof(into));
        }
        if (rgba.Length % 4 != 0)
        {
            throw new ArgumentException($"A glyph's bitmap is 4 bytes a pixel; {rgba.Length} is not a multiple of 4.", nameof(rgba));
        }

        // The glyph's range of luma, over its solid pixels.
        int lo = 255, hi = 0;
        for (var i = 0; i < rgba.Length; i += 4)
        {
            if (rgba[i + 3] >= SolidAlpha)
            {
                var l = Luma(rgba[i], rgba[i + 1], rgba[i + 2]);
                lo = Math.Min(lo, l);
                hi = Math.Max(hi, l);
            }
        }
        var flat = hi - lo < FlatRange * 255f;

        // Each luma's colour, once: a glyph has far more pixels than there are lumas.
        Span<RGBAColor32> ramp = stackalloc RGBAColor32[256];
        for (var l = 0; l < 256; l++)
        {
            var t = flat ? 1f : Math.Clamp((l - lo) / (float)(hi - lo), 0f, 1f);
            ramp[l] = RGBAColor32.Lerp(Dark, Bright, t);
        }

        for (var i = 0; i < rgba.Length; i += 4)
        {
            var c = ramp[Luma(rgba[i], rgba[i + 1], rgba[i + 2])];
            var a = rgba[i + 3];
            into[i] = c.Red;
            into[i + 1] = c.Green;
            into[i + 2] = c.Blue;
            into[i + 3] = (byte)((a * c.Alpha + 127) / 255);
        }
    }

    // RGBAColor32.Luminance in whole numbers: the same weights, rounded to nearest, without a colour made per pixel.
    private static int Luma(byte r, byte g, byte b) => (299 * r + 587 * g + 114 * b + 500) / 1000;

    /// <summary>
    /// How many tints' pixels are kept per glyph bitmap: the oldest is dropped past it, so a renderer that fades a tint colour costs a copy
    /// per frame only briefly, and the memory held beside a glyph cache's own budget stays bounded.
    /// </summary>
    public const int MaxKeptPerGlyph = 4;

    // The tinted pixels of one glyph bitmap: one tint at a time in practice (a window is in its night palette or not), at most MaxKeptPerGlyph.
    private sealed class Tinted
    {
        private readonly List<(GlyphTint Tint, byte[] Rgba)> _byTint = [];

        public byte[] For(GlyphTint tint, byte[] rgba)
        {
            lock (_byTint)
            {
                foreach (var (kept, pixels) in _byTint)
                {
                    if (kept == tint)
                    {
                        return pixels;
                    }
                }
                var made = new byte[rgba.Length];
                tint.Apply(rgba, made);
                if (_byTint.Count >= MaxKeptPerGlyph)
                {
                    _byTint.RemoveAt(0);
                }
                _byTint.Add((tint, made));
                return made;
            }
        }
    }
}
