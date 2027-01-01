using System.Numerics;
using SharpAstro.Fonts.Outlines;
using SharpAstro.Fonts.Rasterizer;

namespace SharpAstro.Fonts.Type1;

/// <summary>
/// Loaded Adobe Type 1 / Type 42 / CID Type 0 font. Separate from
/// <see cref="OpenTypeFont"/> because Type 1 is a fundamentally different
/// container format (PostScript dict, eexec-encrypted Private DICT,
/// charstring-named glyph table).
///
/// <para>Use <see cref="LoadPfb"/> for binary .pfb files; .pfa (ASCII)
/// would need a small wrapper that splits on the eexec / cleartomark
/// boundary — not implemented yet.</para>
///
/// <para>Immutable post-construction; safe for concurrent reads.</para>
/// </summary>
public sealed class Type1Font
{
    private readonly Dictionary<string, byte[]> _charStrings;
    private readonly byte[][] _localSubrs;
    private readonly int _lenIV;
    private readonly string[] _encoding;
    private readonly GlyphMatrix? _matrix;

    /// <summary>FontMatrix (6 floats, default = identity scaled by 0.001). <see cref="DrawGlyph(string, IGlyphSink)"/> has
    /// it applied already.</summary>
    public float[] FontMatrix { get; }

    /// <summary>
    /// Design-units-per-em derived from <see cref="FontMatrix"/>[0]
    /// (typically 1000, as is the standard for Type 1, and where that number leads to no size a font can have).
    /// </summary>
    public int UnitsPerEm { get; }

    /// <summary>charCode (0..255) → glyph name.</summary>
    public IReadOnlyList<string> Encoding => _encoding;

    /// <summary>All glyph names in this font.</summary>
    public IReadOnlyCollection<string> GlyphNames => _charStrings.Keys;

    private Type1Font(Dictionary<string, byte[]> charStrings, byte[][] localSubrs,
        int lenIV, string[] encoding, float[] fontMatrix)
    {
        _charStrings = charStrings;
        _localSubrs = localSubrs;
        _lenIV = lenIV;
        _encoding = encoding;
        FontMatrix = fontMatrix;
        double[] matrix = [.. fontMatrix];
        UnitsPerEm = GlyphMatrix.UnitsPerEm(matrix) ?? 1000;
        _matrix = GlyphMatrix.Of(matrix, UnitsPerEm);
    }

    /// <summary>True if this font has a glyph for <paramref name="name"/>.</summary>
    public bool HasGlyph(string name) => _charStrings.ContainsKey(name);

    /// <summary>
    /// Emit a glyph's outline to <paramref name="sink"/>, in units of which <see cref="UnitsPerEm"/> make an em, leaned,
    /// turned or widened as <see cref="FontMatrix"/> says. Returns false if the glyph name doesn't exist.
    /// </summary>
    public bool DrawGlyph(string name, IGlyphSink sink) => DrawGlyph(name, _matrix?.Before(sink) ?? sink, composite: true);

    // A composite's base and accent are drawn as plain glyphs, as CffTable draws them: refusing to nest composites keeps
    // a malformed font (a composite naming itself) from recursing without end.
    private bool DrawGlyph(string name, IGlyphSink sink, bool composite)
    {
        if (!_charStrings.TryGetValue(name, out var encrypted)) return false;
        var plain = Decrypt(encrypted);

        // Decrypt + run, with a seac-resolver that paints the base
        // outline + accent glyph at an offset.
        Type1CharstringInterpreter.Execute(plain, DecryptSubrs(), sink,
            seac: !composite ? null : (adx, ady, baseChar, accentChar) =>
            {
                // Draw base directly.
                if (HasGlyph(baseChar)) DrawGlyph(baseChar, sink, composite: false);
                // Draw the accent moved by the composite's offset (the interpreter has already taken the
                // accent's sidebearing out of it).
                if (accentChar != baseChar && HasGlyph(accentChar))
                {
                    var translated = new TranslatingGlyphSink(sink, adx, ady);
                    DrawGlyph(accentChar, translated, composite: false);
                }
            });
        return true;
    }

    /// <summary>Look up a glyph by char code (via <see cref="Encoding"/>) and emit it.</summary>
    public bool DrawGlyphByCharCode(int charCode, IGlyphSink sink)
    {
        if ((uint)charCode >= (uint)_encoding.Length) return false;
        return DrawGlyph(_encoding[charCode], sink);
    }

    /// <summary>
    /// Rasterize a glyph by name to an 8-bit grayscale alpha bitmap at
    /// <paramref name="pixelsPerEm"/>. Returns <see cref="GlyphBitmap.Empty"/>
    /// if the name doesn't exist.
    /// </summary>
    public GlyphBitmap RenderGlyph(string name, float pixelsPerEm,
        int subSamples = SmoothRasterizer.DefaultSubSamples)
    {
        if (!_charStrings.ContainsKey(name)) return GlyphBitmap.Empty;
        return SmoothRasterizer.Rasterize(
            sink => DrawGlyph(name, sink),
            pixelsPerEm, UnitsPerEm, subSamples);
    }

    // A /lenIV below zero says that the programs are as they are, which the specification does not have and some converters
    // write. FreeType reads it so.
    private byte[] Decrypt(byte[] program) => _lenIV < 0 ? program : EexecCipher.Decrypt(program, EexecCipher.CharStringSeed, _lenIV);

    private byte[][] _decryptedSubrsCache = [];
    private byte[][] DecryptSubrs()
    {
        if (_decryptedSubrsCache.Length != _localSubrs.Length)
        {
            // One-time decrypt; cache is set atomically so concurrent callers
            // either see the empty array (and re-decrypt) or the full result
            // (and use it). Decryption is pure; redundant runs are
            // wasteful but never wrong.
            var arr = new byte[_localSubrs.Length][];
            for (var i = 0; i < arr.Length; i++)
            {
                var enc = _localSubrs[i];
                if (enc is null) continue;
                arr[i] = Decrypt(enc);
            }
            _decryptedSubrsCache = arr;
        }
        return _decryptedSubrsCache;
    }

    /// <summary>
    /// Cheap magic-byte test: does <paramref name="data"/> look like a Type 1 font program —
    /// either a .pfb wrapper (<c>0x80</c> segment marker) or a raw Type 1 / .pfa stream (the form a
    /// PDF <c>/FontFile</c> carries, starting with the <c>%!</c> PostScript comment)?
    /// </summary>
    public static bool IsType1(ReadOnlySpan<byte> data)
        => data.Length >= 2
           && ((data[0] == 0x80 && data[1] is 1 or 2 or 3)   // .pfb segment marker
               || (data[0] == (byte)'%' && data[1] == (byte)'!')); // raw "%!PS-AdobeFont" / "%!FontType1"

    /// <summary>
    /// Load a Type 1 font from either a .pfb wrapper or a raw Type 1 program. A PDF <c>/FontFile</c>
    /// stream is the raw form: clear-text PostScript up to the <c>eexec</c> token, then the
    /// (binary or ASCII-hex) eexec-encrypted Private dict. We split on <c>eexec</c> rather than the
    /// stream's <c>/Length1</c>/<c>/Length2</c> (which we don't have here) and let the shared tail
    /// decrypt + parse, exactly like the .pfb path.
    /// </summary>
    public static Type1Font LoadType1(byte[] data)
    {
        if (PfbReader.IsPfb(data))
            return LoadPfb(data);

        var eexec = data.AsSpan().IndexOf("eexec"u8);
        if (eexec < 0)
            throw new InvalidDataException("Not a Type 1 font (no .pfb marker and no eexec token).");

        var asciiEnd = eexec + 5;
        var binStart = asciiEnd;
        // The spec puts exactly one whitespace between "eexec" and the encrypted body; be lenient
        // and skip a run (some producers emit CR LF).
        while (binStart < data.Length && data[binStart] is 0x20 or 0x09 or 0x0D or 0x0A) binStart++;

        return FromAsciiAndEexec(data.AsSpan(0, asciiEnd), data.AsSpan(binStart));
    }

    /// <summary>Load from a .pfb byte stream.</summary>
    public static Type1Font LoadPfb(byte[] pfbData)
    {
        if (!PfbReader.IsPfb(pfbData))
            throw new InvalidDataException("Not a .pfb file (missing 0x80 marker).");
        var (asciiHeader, eexecBinary) = PfbReader.Read(pfbData);
        return FromAsciiAndEexec(asciiHeader, eexecBinary);
    }

    // Decrypt the eexec section and parse the combined (clear header + decrypted Private dict)
    // buffer. The /CharStrings + /Subrs live inside the decrypted block; /Encoding + /FontMatrix
    // are in the clear header — concatenating gives the reader both in one pass.
    private static Type1Font FromAsciiAndEexec(ReadOnlySpan<byte> asciiHeader, ReadOnlySpan<byte> eexecBinary)
    {
        var decrypted = EexecCipher.DecryptEexec(eexecBinary);
        var combined = new byte[asciiHeader.Length + decrypted.Length];
        asciiHeader.CopyTo(combined);
        decrypted.CopyTo(combined.AsSpan(asciiHeader.Length));

        var reader = new PostScriptDictReader(combined);
        reader.Parse();

        return new Type1Font(reader.CharStrings, reader.Subrs,
            reader.LenIV, reader.Encoding, reader.FontMatrix);
    }

    /// <summary>Convenience: load a .pfb from disk.</summary>
    public static Type1Font LoadPfbFromFile(string path) => LoadPfb(File.ReadAllBytes(path));
}
