using System.Runtime.CompilerServices;

namespace SharpAstro.Fonts.Rendering;

/// <summary>
/// The two colours a colour glyph (COLR, SVG or CBDT, <see cref="RgbaGlyphBitmap.IsColored"/>) is redrawn between, for a palette of one hue such
/// as a night view in reds only. Each pixel's luma (<see cref="RGBAColor32.Luminance"/>: <c>0.299 R + 0.587 G + 0.114 B</c> of the stored sRGB
/// bytes), stretched up to the brightest of the glyph's own solid pixels (alpha <see cref="SolidAlpha"/> or more), places it between
/// <see cref="Dark"/> and <see cref="Bright"/>. Its alpha is the glyph's, times the tint colour's own.
/// </summary>
/// <remarks>
/// The stretch is what keeps a glyph readable on the dark ground of such a palette: without it a dark emoji comes out murky, and a silhouette in one
/// colour loses what is inside the outline (the arrows on a tile, a clock's hands). Three limits keep it from doing the opposite:
/// <list type="bullet">
/// <item>All but <see cref="DarkShare"/> of the solid pixels come out <see cref="DarkFrom"/> of the way to <see cref="Bright"/> or further, or as far as they
/// are bright beside the brightest one where that is less, so black stays <see cref="Dark"/>. Else the red roof of a white house and the outer ring of a
/// target are drawn in <see cref="Dark"/> for being the darkest there is, and that is not seen at all: the glyph loses its outline.</item>
/// <item>A range counts as <see cref="LeastRange"/> of the whole at least. Else the shades of a snowflake or a sun, which lie close together, are drawn far
/// apart, and the darker of them are hard to see.</item>
/// <item><see cref="BrightShare"/> of the solid pixels come out <see cref="BrightFrom"/> of the way to <see cref="Bright"/> or further. Else a dark glyph
/// with a highlight, a battery or a drop of water, is seen as its highlight. They are raised with all that is darker, which keeps its distance from
/// them, and what is brighter shares the rest of the way: no two pixels come to lie further apart than the stretch alone would have them.</item>
/// </list>
/// The last limit has a cost. A symbol that covers less than <see cref="BrightShare"/> of its tile (⏸, ▶, ⛔, 🚺, 🆔) leaves the tile as the part that is
/// raised to <see cref="BrightFrom"/>, so the symbol hardly stands off it: a white one has 1.5:1 on the tile in pilot's night and 1.9:1 in tianwen's. Pilot's
/// brightest is 4.7:1 on black, so no rule can give such a tile 3:1 on black and the symbol more than 1.6:1 on the tile; the tile is kept.
///
/// A glyph whose solid pixels are all about as bright (a range under <see cref="FlatRange"/> of the whole) is drawn in <see cref="Bright"/>; so is one
/// with no solid pixel at all (a hairline glyph at a small size, every alpha under <see cref="SolidAlpha"/>), which has no range to stretch. Hue says
/// nothing in a tinted glyph: a red and a green disc come out alike, which is the point of a one-hue palette.
/// </remarks>
/// <param name="Dark">The colour of what is black in the glyph, if a quarter of it is bright.</param>
/// <param name="Bright">The colour of the glyph's brightest solid pixels.</param>
public readonly record struct GlyphTint(RGBAColor32 Dark, RGBAColor32 Bright)
{
    /// <summary>The alpha from which a pixel counts towards the glyph's range of brightness: its antialiased edge does not.</summary>
    public const byte SolidAlpha = 128;

    /// <summary>A range of luma, as a part of the whole, below which a glyph counts as flat and is drawn in <see cref="Bright"/>.</summary>
    public const float FlatRange = 0.05f;

    /// <summary>
    /// The part of a glyph's solid pixels, its darkest, that may be drawn below <see cref="DarkFrom"/>. Were it none, the shade along the lower edge of a light
    /// tile (🔄) would bring the whole tile up to the white symbol on it. Noto draws one under every tile, about an eighth of the glyph.
    /// </summary>
    public const float DarkShare = 0.15f;

    /// <summary>
    /// How far from <see cref="Dark"/> to <see cref="Bright"/> the others begin, unless they are less bright than this beside the glyph's brightest one: then
    /// they lie as far as that, so black stays <see cref="Dark"/>. At 0.4 a pixel is told apart (1.5:1) from the lightest ground an icon rests on in the night
    /// palettes in use, a chosen control in pilot's (<c>#4d0000</c>) and the selected row in tianwen's (<c>#3a1000</c>).
    /// </summary>
    public const float DarkFrom = 0.4f;

    /// <summary>The least range of luma, as a part of the whole, that is stretched from <see cref="Dark"/> to <see cref="Bright"/>: a smaller one ends at Bright and begins that much short of Dark.</summary>
    public const float LeastRange = 0.6f;

    /// <summary>The part of a glyph's solid pixels, its brightest, that is drawn at <see cref="BrightFrom"/> or brighter.</summary>
    public const float BrightShare = 0.25f;

    /// <summary>
    /// How far from <see cref="Dark"/> to <see cref="Bright"/> that part begins. At 0.7 it has 3:1 against black in the reds of pilot's night (<c>#400000</c> to
    /// <c>#f00000</c>), whose brightest is 4.7:1 itself, and 3.9:1 in tianwen's (black to <c>#ff6a00</c>). Icons also rest on rows lighter than black: on
    /// tianwen's selected row (<c>#3a1000</c>) it still has 3.1:1, where the least part that has 3:1 on black (about 0.59) would have 2.4:1.
    /// </summary>
    public const float BrightFrom = 0.7f;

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

        // How many of the solid pixels have each luma.
        Span<int> solid = stackalloc int[256];
        solid.Clear();
        for (var i = 0; i < rgba.Length; i += 4)
        {
            if (rgba[i + 3] >= SolidAlpha)
            {
                solid[Luma(rgba[i], rgba[i + 1], rgba[i + 2])]++;
            }
        }

        // Each luma's colour, once: a glyph has far more pixels than there are lumas.
        Span<float> along = stackalloc float[256];
        Stretch(solid, along);
        Span<RGBAColor32> ramp = stackalloc RGBAColor32[256];
        for (var l = 0; l < 256; l++)
        {
            ramp[l] = RGBAColor32.Lerp(Dark, Bright, along[l]);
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

    // How far from Dark (0) to Bright (1) each luma lies, from how many of the solid pixels have it.
    private static void Stretch(ReadOnlySpan<int> solid, Span<float> along)
    {
        var lo = solid.IndexOfAnyExcept(0);
        var hi = solid.LastIndexOfAnyExcept(0);
        if (hi - lo < FlatRange * 255f)
        {
            // About one luma, or no solid pixel at all.
            along.Fill(1f);
            return;
        }

        var count = 0;
        foreach (var pixels in solid)
        {
            count += pixels;
        }

        // The luma that BrightShare of the solid pixels have or exceed.
        var share = hi;
        for (var above = solid[hi]; above < BrightShare * count; above += solid[share])
        {
            share--;
        }

        // The luma that all but DarkShare of the solid pixels have or exceed.
        var foot = lo;
        for (var below = solid[lo]; below <= DarkShare * count; below += solid[foot])
        {
            foot++;
        }

        // The range ends at the brightest solid pixel. It begins where foot comes to lie at DarkFrom, but not below black, and not above the darkest one, or
        // those below it would all be cut off at Dark.
        var range = Math.Max(hi - lo, Math.Min(hi, (hi - foot) / (1f - DarkFrom)));
        var perLevel = 1f / Math.Max(range, LeastRange * 255f);
        var isBright = 1f - (hi - share) * perLevel >= BrightFrom;
        for (var l = 0; l < along.Length; l++)
        {
            var t = isBright ? 1f - (hi - l) * perLevel
                : l < share ? BrightFrom - (share - l) * perLevel
                : BrightFrom + (1f - BrightFrom) * (l - share) / (hi - share);
            along[l] = Math.Clamp(t, 0f, 1f);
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
