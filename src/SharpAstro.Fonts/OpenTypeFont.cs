using SharpAstro.Fonts.Color;
using SharpAstro.Fonts.Hinting;
using SharpAstro.Fonts.IO;
using SharpAstro.Fonts.Outlines;
using SharpAstro.Fonts.Rasterizer;
using SharpAstro.Fonts.Tables.Cff;
using SharpAstro.Fonts.Tables.Cmap;
using SharpAstro.Fonts.Tables.Avar;
using SharpAstro.Fonts.Tables.Cbdt;
using SharpAstro.Fonts.Tables.Cblc;
using SharpAstro.Fonts.Tables.Colr;
using SharpAstro.Fonts.Tables.Cpal;
using SharpAstro.Fonts.Tables.Fvar;
using SharpAstro.Fonts.Tables.Gvar;
using SharpAstro.Fonts.Variations;
using SharpAstro.Fonts.Tables.Glyf;
using SharpAstro.Fonts.Tables.Head;
using SharpAstro.Fonts.Tables.Hhea;
using SharpAstro.Fonts.Tables.Hmtx;
using SharpAstro.Fonts.Tables.Gpos;
using SharpAstro.Fonts.Tables.Hvar;
using SharpAstro.Fonts.Tables.Mvar;
using SharpAstro.Fonts.Tables.Vvar;
using SharpAstro.Fonts.Tables.Cvar;
using SharpAstro.Fonts.Tables.Vhea;
using SharpAstro.Fonts.Tables.Vmtx;
using SharpAstro.Fonts.Tables.Kern;
using GposTable = SharpAstro.Fonts.Tables.Gpos.GposTable;
using HvarTable = SharpAstro.Fonts.Tables.Hvar.HvarTable;
using KernTable = SharpAstro.Fonts.Tables.Kern.KernTable;
using MvarTable = SharpAstro.Fonts.Tables.Mvar.MvarTable;
using SharpAstro.Fonts.Tables.Loca;
using SharpAstro.Fonts.Tables.Maxp;
using SharpAstro.Fonts.Tables.Sfnt;

namespace SharpAstro.Fonts;

/// <summary>
/// A loaded OpenType / TrueType font face.
///
/// <para><b>Thread-safety:</b> instances are safe for concurrent use from any
/// number of threads. All table data is immutable after construction. The only
/// mutable state is a per-(ppem) <see cref="System.Collections.Concurrent.ConcurrentDictionary{TKey,TValue}"/>
/// hinting snapshot cache that grows lazily on first hinted render at each size —
/// this is lock-free and race-safe (duplicate builds are harmless). Per-glyph
/// hinting interpreters clone mutable state from the snapshot, so concurrent
/// glyph renders never share writable buffers.</para>
///
/// <para><b>Memory:</b> the font's bytes are retained as
/// <see cref="ReadOnlyMemory{Byte}"/>; outline tables (glyf/loca) are parsed
/// on demand per <see cref="LoadGlyphOutline"/> call and not cached. Callers
/// that need repeated access should cache the returned <see cref="Outline"/>
/// themselves. A face from <see cref="LoadFromFile(string)"/> holds its own copy
/// of the file, which is closed again, so that is the way to load a file the app
/// wants to rewrite. A face from <see cref="LoadShared"/> is one per file and
/// face index in the process and lives while somebody holds it; its file is mapped
/// into memory for the life of the process, which on Windows refuses a rewrite in
/// place (renaming and deleting are allowed) and on Linux and macOS makes a file
/// cut short end the process. Replace such a font by a new file.</para>
/// </summary>
public sealed class OpenTypeFont
{
    public SfntDirectory Directory { get; }
    public HeadTable Head { get; }
    public MaxpTable Maxp { get; }
    /// <summary>'cmap' character-to-glyph map. Optional: PDF subset fonts that
    /// use Identity-H encoding may legitimately ship without a cmap, because the
    /// PDF caller already supplies CID→GID directly (CID == GID under Identity-H)
    /// and Unicode mapping comes from the PDF's separate /ToUnicode CMap. Callers
    /// that don't need cmap lookup (e.g. GID-driven rendering with
    /// <see cref="GlyphMapHint.CharCodeIsGID"/>) can still use such fonts.</summary>
    public CmapTable? Cmap { get; }
    public HheaTable? Hhea { get; }
    public HmtxTable? Hmtx { get; }
    public VheaTable? Vhea { get; }
    public VmtxTable? Vmtx { get; }
    public LocaTable? Loca { get; }
    public GlyfTable? Glyf { get; }
    internal CffTable? Cff { get; }
    public ColrTable? Colr { get; }
    public CpalTable? Cpal { get; }
    public CblcTable? Cblc { get; }
    public CbdtTable? Cbdt { get; }
    public FvarTable? Fvar { get; }
    public AvarTable? Avar { get; }
    public GvarTable? Gvar { get; }
    internal HvarTable? Hvar { get; }
    internal MvarTable? Mvar { get; }
    internal VvarTable? Vvar { get; }
    /// <summary>'cvar' CVT Variations — applied by the hinting pipeline when a
    /// variable font instance deviates from the default variation.</summary>
    internal CvarTable? Cvar { get; }
    internal KernTable? Kern { get; }
    internal GposTable? Gpos { get; }

    /// <summary>OpenType MATH table. Present only on math fonts (STIX Two
    /// Math, Latin Modern Math, Cambria Math, etc.); null on general-purpose
    /// fonts. When present, exposes per-glyph stretch recipes and the global
    /// math constants needed for proper TeX-style layout.</summary>
    public Tables.OpenTypeMath.MathTable? Math { get; }

    /// <summary>Normalized axis coordinates for the current variation instance.
    /// Empty for non-variable fonts; all-zeros for the default instance.</summary>
    internal ReadOnlySpan<float> NormalizedCoords => _normalizedCoords;

    /// <summary>'cvt ' Control Value Table (FUnit values used by hinting).</summary>
    internal short[]? CvtFunits { get; }
    /// <summary>'fpgm' Font Program — runs once at face load.</summary>
    internal byte[]? Fpgm { get; }
    /// <summary>'prep' CVT Program — runs each size change.</summary>
    internal byte[]? Prep { get; }

    /// <summary>True if this font ships hinting bytecode (cvt/fpgm/prep present).</summary>
    public bool HasHinting => Fpgm is not null || Prep is not null;

    /// <summary>Per-(ppem) cache of post-fpgm+prep interpreter snapshots.
    /// Lock-free; concurrent readers get a consistent snapshot per ppem.</summary>
    internal readonly System.Collections.Concurrent.ConcurrentDictionary<float, Hinting.HintingSnapshot>
        HintingSnapshots = new();

    /// <summary>(glyphId, ppem) pairs that are drawn unhinted: the hint program blew the instruction budget, or
    /// left the outline far above or below the plain one (<see cref="Hinting.HintingPipeline.MaxVerticalMovePx"/>).
    /// Without this, a glyph with a non-terminating program re-burns the whole budget on every single
    /// render: laying out "Handgloves quick brown fox" at 13ppem in NotoSans-Regular hits two
    /// such glyphs three times, which measured 147 ms against 3.6 ms unhinted. Memoizing the
    /// verdict makes it a one-off cost per glyph and size.</summary>
    internal readonly System.Collections.Concurrent.ConcurrentDictionary<(uint GlyphId, float Ppem), bool>
        HintingFallbacks = new();

    /// <summary>True if this font carries COLR + CPAL color glyph data.</summary>
    public bool HasColorGlyphs => Colr is not null && Cpal is not null;

    /// <summary>True if this font carries CBDT/CBLC color bitmap glyphs.</summary>
    public bool HasColorBitmaps => Cbdt is not null && Cblc is not null;

    /// <summary>
    /// Whether the font has glyph outlines ('glyf' or 'CFF '). A bitmap-only colour font (Noto Color Emoji is CBDT and
    /// nothing else) has none: its glyphs are only its bitmaps, and <see cref="RenderGlyph"/> and the distance fields
    /// render an empty glyph for it rather than throw, as a glyph with no outline does.
    /// </summary>
    public bool HasOutlines => Cff is not null || Glyf is not null;

    /// <summary>True if this font is variable (has an 'fvar' table).</summary>
    public bool IsVariable => Fvar is not null;

    /// <summary>
    /// Currently-active normalized axis coordinates (length = fvar.Axes.Length,
    /// each in [-1, 1]). All zero = the font's default instance. Empty for
    /// non-variable fonts.
    /// </summary>
    private readonly float[] _normalizedCoords;

    private readonly CmapSubtable? _preferredCmap;

    /// <summary>The raw font file data this face was loaded from (whole file for a
    /// TTC — <see cref="TableRecord.Offset"/> values are absolute file offsets).
    /// Retained so satellites can read tables the core doesn't parse
    /// (<see cref="TryGetTable"/>: GSUB/GDEF for the shaping engine, etc.).</summary>
    private readonly ReadOnlyMemory<byte> _data;

    /// <summary>
    /// Raw bytes of an SFNT table by tag, e.g. <c>TryGetTable(new Tag("GSUB"), out var gsub)</c>.
    /// This is the seam for satellite packages (text shaping) that parse tables outside the
    /// core's scope — the returned memory aliases the font's own buffer (zero-copy, immutable).
    /// Returns false for a missing table or a directory entry whose bounds exceed the data.
    /// </summary>
    public bool TryGetTable(Tag tag, out ReadOnlyMemory<byte> table)
    {
        if (Directory.TryGet(tag, out var rec)
            && (long)rec.Offset + rec.Length <= _data.Length)
        {
            table = _data.Slice((int)rec.Offset, (int)rec.Length);
            return true;
        }
        table = default;
        return false;
    }

    private OpenTypeFont(ReadOnlyMemory<byte> data, SfntDirectory directory,
        HeadTable head, MaxpTable maxp, CmapTable? cmap,
        HheaTable? hhea, HmtxTable? hmtx, LocaTable? loca, GlyfTable? glyf,
        CffTable? cff, ColrTable? colr, CpalTable? cpal,
        CblcTable? cblc, CbdtTable? cbdt,
        FvarTable? fvar, AvarTable? avar, GvarTable? gvar,
        HvarTable? hvar, MvarTable? mvar, VvarTable? vvar, CvarTable? cvar,
        KernTable? kern, GposTable? gpos,
        short[]? cvtFunits, byte[]? fpgm, byte[]? prep,
        float[] normalizedCoords,
        VheaTable? vhea, VmtxTable? vmtx,
        Tables.OpenTypeMath.MathTable? math)
    {
        _data = data;
        Directory = directory;
        Head = head;
        Maxp = maxp;
        Cmap = cmap;
        Hhea = hhea;
        Hmtx = hmtx;
        Vhea = vhea;
        Vmtx = vmtx;
        Loca = loca;
        Glyf = glyf;
        Cff = cff;
        Colr = colr;
        Cpal = cpal;
        Cblc = cblc;
        Cbdt = cbdt;
        Fvar = fvar;
        Avar = avar;
        Gvar = gvar;
        Hvar = hvar;
        Mvar = mvar;
        Vvar = vvar;
        Cvar = cvar;
        Kern = kern;
        Gpos = gpos;
        Math = math;
        CvtFunits = cvtFunits;
        Fpgm = fpgm;
        Prep = prep;
        _normalizedCoords = normalizedCoords;
        _preferredCmap = cmap?.PreferredUnicodeSubtable();
        // 'name' and 'OS/2' are parsed on demand: rendering never reads them, so the common path
        // shouldn't pay for them. Lazy<T> (not a plain cached field) because instances are
        // documented thread-safe and an unbarriered publish could hand another thread the null.
        _name = new Lazy<Tables.Name.NameTable?>(ParseName);
        _os2 = new Lazy<Tables.Os2.Os2Table?>(ParseOs2);
        // 'SVG ' likewise: only a colour render of a font that has the table ever reads it.
        _svg = new Lazy<Tables.Svg.SvgTable?>(ParseSvg);
    }

    private readonly Lazy<Tables.Name.NameTable?> _name;
    private readonly Lazy<Tables.Os2.Os2Table?> _os2;
    private readonly Lazy<Tables.Svg.SvgTable?> _svg;

    private Tables.Svg.SvgTable? ParseSvg()
    {
        if (!TryGetTable(Tags.Svg, out var table)) return null;
        try { return Tables.Svg.SvgTable.Parse(table); }
        catch (Exception) { return null; }
    }

    /// <summary>
    /// The font's 'SVG ' table: which glyphs have an SVG description and where each document lies. Null when the font
    /// has none, or nothing in it is usable. Parsed on first access.
    /// </summary>
    public Tables.Svg.SvgTable? Svg => _svg.Value;

    /// <summary>
    /// True if this font carries SVG glyph descriptions ('SVG '). Unlike COLR they need no 'CPAL': a palette only
    /// supplies the colours a glyph asks for by <c>var(--colorN)</c>.
    /// </summary>
    public bool HasSvgGlyphs => Svg is not null;

    private Tables.Name.NameTable? ParseName()
    {
        if (!TryGetTable(Tags.Name, out var table)) return null;
        try { return Tables.Name.NameTable.Parse(table.Span); }
        catch (Exception) { return null; }
    }

    private Tables.Os2.Os2Table? ParseOs2()
    {
        // Version 0 is 78 bytes; anything shorter is truncated past the point of use.
        if (!TryGetTable(Tags.OS2, out var table) || table.Length < 64) return null;
        try { return Tables.Os2.Os2Table.Parse(table.Span); }
        catch (Exception) { return null; }
    }

    /// <summary>
    /// The font's 'name' table — its own account of what family/style it is. Null when the font
    /// ships no 'name' table (bare CFF programs and some PDF subsets) or it fails to parse.
    /// Parsed on first access.
    /// </summary>
    public Tables.Name.NameTable? Name => _name.Value;

    /// <summary>
    /// The font's 'OS/2' classification table. Null when absent or truncated. Parsed on first access.
    /// </summary>
    public Tables.Os2.Os2Table? Os2 => _os2.Value;

    /// <summary>
    /// True if this is a legacy <b>symbol-encoded</b> font — Wingdings, ZapfDingbats, Adobe
    /// Symbol — whose glyphs are reached through a (3,0) cmap over the F000–F0FF private-use
    /// block rather than by real Unicode. This is the PDF font descriptor's /Symbolic sense,
    /// and it changes how a char code must be mapped.
    ///
    /// <para><b>It does not mean "contains symbols."</b> Modern symbol fonts are ordinary
    /// Unicode fonts: Noto Sans Symbols 2 reports PANOSE 0 / family class 0 and carries normal
    /// (3,1)/(3,10) cmaps, making it indistinguishable here from a text face — and Segoe UI
    /// Symbol is metadata-identical to Segoe UI. Choosing a face to draw "▴" is a coverage
    /// question (<see cref="GetGlyphId(uint)"/>), not a classification one.</para>
    /// </summary>
    public bool IsSymbolEncoded
    {
        get
        {
            // A (3,0) subtable with no genuine Unicode subtable alongside it is the definitive
            // signal — the font offers no other way in. The OS/2 declarations agree on every
            // legacy symbol font but are absent on some, so they widen rather than gate.
            if (Cmap is not null
                && Cmap.Find(3, 0) is not null
                && Cmap.Find(3, 1) is null && Cmap.Find(3, 10) is null)
                return true;
            var os2 = Os2;
            return os2 is not null
                && (os2.IsPictorialPanose || os2.IsSymbolicFamilyClass || os2.DeclaresSymbolCodePage);
        }
    }

    /// <summary>
    /// Build a fresh hinting interpreter for this face. fpgm is executed
    /// immediately so user code only needs to call <see cref="Interpreter.OnSizeChange"/>
    /// before per-glyph runs. Returns null for fonts without hinting tables.
    ///
    /// <para><b>Phase 8 status:</b> the interpreter foundation runs but most
    /// hinting opcodes are no-ops — output is currently equivalent to the
    /// unhinted path. See ROADMAP.md / TODO.md.</para>
    /// </summary>
    internal Interpreter? CreateHintingInterpreter()
    {
        if (!HasHinting) return null;
        var interp = new Interpreter(
            Maxp.MaxStackElements, Maxp.MaxStorage,
            Maxp.MaxFunctionDefs, Maxp.MaxTwilightPoints,
            CvtFunits ?? []);
        interp.RunFpgm(Fpgm ?? []);
        return interp;
    }

    /// <summary>
    /// Return a new <see cref="OpenTypeFont"/> instance with the variation
    /// axes set to <paramref name="userCoords"/> (axis tag → user-space value;
    /// e.g. <c>{ "wght": 700, "wdth": 100 }</c>). Unspecified axes keep their
    /// defaults. Throws on a non-variable font. The returned instance is
    /// fully immutable and shares the parsed tables with <c>this</c>.
    /// </summary>
    public OpenTypeFont WithVariation(IReadOnlyDictionary<string, float> userCoords)
    {
        if (Fvar is null)
            throw new InvalidOperationException("Font has no 'fvar' table — not a variable font.");

        var norm = new float[Fvar.Axes.Length];
        for (var i = 0; i < Fvar.Axes.Length; i++)
        {
            var axis = Fvar.Axes[i];
            var u = axis.Default;
            if (userCoords.TryGetValue(axis.Tag.ToString(), out var supplied))
                u = supplied;
            norm[i] = axis.Normalize(u);
        }
        Avar?.Apply(norm);

        return new OpenTypeFont(_data, Directory, Head, Maxp, Cmap, Hhea, Hmtx, Loca, Glyf,
            Cff, Colr, Cpal, Cblc, Cbdt, Fvar, Avar, Gvar, Hvar, Mvar, Vvar, Cvar,
            Kern, Gpos, CvtFunits, Fpgm, Prep, norm, Vhea, Vmtx, Math);
    }

    /// <summary>True when the active variation is non-default (any axis ≠ 0 normalized).</summary>
    public bool IsVariationActive
    {
        get
        {
            foreach (var c in _normalizedCoords)
                if (c != 0f) return true;
            return false;
        }
    }

    /// <summary>True if this font uses CFF/CFF2 outlines (rather than TrueType glyf).</summary>
    public bool HasCffOutlines => Cff is not null;

    public ushort NumGlyphs => Maxp.NumGlyphs;
    public ushort UnitsPerEm => Head.UnitsPerEm;

    /// <summary>
    /// Gate a cmap-derived glyph id against the font's glyph count, returning
    /// .notdef (0) for anything out of range. A malformed or subsetted cmap can
    /// map a codepoint to an index past <see cref="NumGlyphs"/> — e.g. an
    /// embedded PDF subset that retained the original font's char-code-keyed
    /// cmap after the referenced glyphs were dropped (the
    /// <see cref="Tables.Cmap.CmapTable.PreferredUnicodeSubtable"/> fallback).
    /// There is no outline/charstring data for such an index, so it cannot be
    /// rendered; returning 0 is the spec-correct fallback and, crucially, keeps
    /// an out-of-range id from reaching <see cref="DrawGlyph"/>, which throws.
    /// </summary>
    private uint ValidGid(uint gid) => gid < NumGlyphs ? gid : 0u;

    /// <summary>
    /// Look up a glyph id for a Unicode codepoint via the preferred Unicode
    /// cmap subtable. Returns 0 (.notdef) if not mapped.
    /// </summary>
    public uint GetGlyphId(uint codepoint)
        => ValidGid(_preferredCmap?.GetGlyphId(codepoint) ?? 0u);

    /// <summary>
    /// Look up a glyph id by PostScript glyph name — the authority a PDF simple font's
    /// <c>/Encoding</c> designates (char code → glyph name → glyph). Name-keyed CFF fonts
    /// resolve through the charset (standard strings + the font's String INDEX); fonts
    /// without glyph names of any kind — TrueType outlines, CID-keyed CFF — return 0 and
    /// callers fall back to cmap/char-code strategies. Returns 0 for an unknown name.
    /// </summary>
    public uint GetGlyphIdByName(string glyphName)
        => Cff is { IsCidKeyed: false } cff ? ValidGid(cff.GidForName(glyphName)) : 0u;

    /// <summary>
    /// Look up a glyph id for a (base codepoint, variation selector) pair via
    /// the cmap format 14 subtable. Used for Ideographic Variation Sequences
    /// (IVS) and emoji variation sequences. Returns 0 if not mapped.
    /// </summary>
    public uint GetGlyphId(uint codepoint, uint variationSelector)
        => ValidGid(Cmap?.GetVariationGlyphId(codepoint, variationSelector) ?? 0u);

    /// <summary>
    /// Look up a glyph id for a PDF char-code using the strategy in
    /// <paramref name="hint"/>. PDF embedded subset fonts often need
    /// non-Unicode lookup paths; see <see cref="GlyphMapHint"/>.
    /// </summary>
    public uint GetGlyphId(uint codepoint, uint charCode, GlyphMapHint hint)
    {
        // CID-keyed CFF (CIDFontType0): a charCode-as-index request IS a CID, and the
        // authoritative CID→GID map is the CFF charset — exact even when a subsetter
        // renumbered glyphs, and correct regardless of whether a (stripped) cmap survived.
        // Identity charsets collapse to charCode==GID, so this stays right for the common case.
        if (Cff is { IsCidKeyed: true } cidCff
            && hint is GlyphMapHint.CharCodeIsGID or GlyphMapHint.EmbeddedSubset
            && charCode > 0)
            return ValidGid(cidCff.CidToGid(charCode));

        if (Cmap is not null)
            // GetGlyphIdHinted already gates its synthetic direct-GID fallbacks on
            // numGlyphs, but its cmap-subtable returns are unchecked — re-gate here
            // so a bogus subset cmap can't surface an out-of-range id either.
            return ValidGid(Cmap.GetGlyphIdHinted(codepoint, charCode, hint, NumGlyphs));
        // A bare name-keyed CFF (a PDF /FontFile3 /Type1C) has no cmap: its own encoding is what maps a
        // subset's codes. Only where that misses is the code taken as the glyph index.
        if (Cff is { IsCidKeyed: false } nameCff && hint is GlyphMapHint.EmbeddedSubset
            && nameCff.GidForCode(charCode) is var encoded and not 0)
            return ValidGid(encoded);
        // PDF Identity-H subset whose cmap was stripped (CID==GID, Unicode lookup
        // comes from the PDF's /ToUnicode). Honour the hint without a cmap.
        return hint switch
        {
            GlyphMapHint.CharCodeIsGID or GlyphMapHint.EmbeddedSubset
                => charCode > 0 && charCode < NumGlyphs ? charCode : 0u,
            _ => 0u,
        };
    }

    /// <summary>
    /// Look up the glyph id for the styled variant of <paramref name="codepoint"/>
    /// — italic <c>F</c>, bold lower-case omega, double-struck N, etc. —
    /// via the Unicode "Mathematical Alphanumeric Symbols" block
    /// (U+1D400–U+1D7FF) and the letter-like-symbols holes at U+2100–U+214F.
    ///
    /// <para>The lookup is two stages: <see cref="MathAlphanumerics.MapCodepoint"/>
    /// produces the styled codepoint (or null if no Unicode mapping exists
    /// for the pair — italic digits, Fraktur Greek, and similar gaps),
    /// then this method consults the font's preferred Unicode cmap.
    /// Returns 0 when either stage misses, signalling the caller to fall
    /// back to <see cref="GetGlyphId(uint)"/> on the original codepoint.</para>
    ///
    /// <para>Practical coverage: most modern math fonts (STIX Two Math,
    /// Latin Modern Math, Cambria Math, Asana Math) have the entire
    /// alphanumerics block in their cmap. Body-text fonts (DejaVu,
    /// Roboto, Source Sans) typically don't, and this method returns 0
    /// for them — the consumer falls back to the upright glyph. This is
    /// the "fallback to U+1D4xx" path: no GSUB feature application is
    /// attempted, since math-font support is essentially universal at
    /// the cmap level for the alphanumerics block.</para>
    /// </summary>
    public uint GetMathVariantGlyphId(uint codepoint, MathStyle style)
    {
        var mapped = MathAlphanumerics.MapCodepoint(codepoint, style);
        if (mapped is null) return 0u;
        return GetGlyphId(mapped.Value);
    }

    /// <summary>
    /// Return the corner kern step function for <paramref name="codepoint"/>
    /// on the requested <paramref name="corner"/>; the caller evaluates it at
    /// the correction height (FUnits). Used to position sub/superscripts
    /// under a slanted base's actual slope — italic letters and especially
    /// big integrals — where the global italic correction is too coarse.
    /// Returns <see langword="null"/> when the font has no MATH table, no
    /// <c>MathGlyphInfo</c> subtable, no kern coverage for this glyph, or no
    /// data for this specific corner. Caller should treat <see langword="null"/>
    /// as "no corner adjustment" and fall back to <c>MathItalicsCorrection</c>
    /// (positive shift for the right corners) or zero (left corners) as appropriate.
    /// </summary>
    public Tables.OpenTypeMath.MathKern? GetMathCornerKern(uint codepoint, Tables.OpenTypeMath.MathKernCorner corner)
    {
        var info = Math?.GlyphInfo;
        if (info is null) return null;
        var gid = GetGlyphId(codepoint);
        if (gid == 0) return null;
        return info.GetKernInfo((ushort)gid)?.GetCorner(corner);
    }

    /// <summary>
    /// Decode a TrueType outline. Throws if this font is CFF-flavored — use
    /// <see cref="DrawGlyph"/> or <see cref="RenderGlyph"/> for format-agnostic
    /// rendering. Returns <see cref="Outline.Empty"/> for glyphs with no
    /// outline (e.g. space). The outline stands where its left side bearing
    /// puts it, which is not always where it is written.
    /// </summary>
    public Outline LoadGlyphOutline(uint glyphId)
    {
        if (Glyf is null)
            throw new NotSupportedException(
                "This font has no 'glyf' table — use DrawGlyph(uint, IGlyphSink) for CFF fonts.");
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(glyphId, (uint)NumGlyphs);

        // For composite glyphs with variation, apply gvar component-anchor offset
        // deltas *before* assembling the composite, because they adjust per-component
        // translations rather than assembled outline points.
        if (Gvar is not null && IsVariationActive && Glyf.IsComposite(glyphId))
        {
            var componentCount = Glyf.GetComponentCount(glyphId);
            var deltas = CompositeVariation.GetComponentDeltas(
                Gvar, glyphId, _normalizedCoords, componentCount);
            // No further OutlineVariation.Apply: composite glyphs have no outline-point
            // deltas in gvar, only component-anchor deltas applied above.
            return AtItsBearing(Glyf.LoadGlyphWithVariation(glyphId, deltas), glyphId);
        }

        var baseOutline = Glyf.LoadGlyph(glyphId);
        if (Gvar is not null && IsVariationActive)
            return AtItsBearing(OutlineVariation.Apply(baseOutline, Gvar, glyphId, _normalizedCoords), glyphId);
        return AtItsBearing(baseOutline, glyphId);
    }

    // An outline is written wherever its designer left it, and stands with its left edge (its header's xMin) at the left
    // side bearing that 'hmtx' states. The two are one and the same in nearly every glyph of nearly every font; among the
    // others are the bullet of Symbol and the pieces its large brackets are put together from, which otherwise do not meet.
    // FreeType moves them all, whatever bit 1 of head's flags says, and by that the programs people know.
    private Outline AtItsBearing(Outline outline, uint glyphId)
    {
        if (outline.IsEmpty || Glyf is null || Hmtx is null) return outline;
        var (placedBy, xMin) = Glyf.PlacedBy(glyphId);
        var by = Hmtx.GetLeftSideBearing(placedBy) - xMin;
        return by == 0 ? outline : outline.MovedBy(by);
    }

    /// <summary>
    /// Format-agnostic outline emission. Walks either the 'glyf' (TrueType)
    /// or 'CFF' (Type 2) data for <paramref name="glyphId"/> and emits path
    /// commands to <paramref name="sink"/>. Allocation-free past the sink's
    /// own bookkeeping.
    /// </summary>
    public void DrawGlyph(uint glyphId, IGlyphSink sink)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(glyphId, (uint)NumGlyphs);

        if (Cff is not null)
        {
            Cff.DrawGlyph(glyphId, sink);
            return;
        }
        if (Glyf is not null)
        {
            // Use LoadGlyphOutline (not Glyf.LoadGlyph directly) so gvar
            // deltas are applied when a variation is active.
            var outline = LoadGlyphOutline(glyphId);
            if (!outline.IsEmpty) BezierFlattener.Walk(outline, sink);
            return;
        }
        throw new NotSupportedException("Font has neither 'glyf' nor 'CFF ' outline data.");
    }

    /// <summary>
    /// Get the kerning value (in FUnits) for the glyph pair. Prefers GPOS pair
    /// adjustment (lookup type 2) when present; falls back to the legacy 'kern'
    /// table otherwise. Returns 0 if no kerning pair exists or the font has no
    /// kerning data.
    /// </summary>
    public int GetKerning(uint leftGlyphId, uint rightGlyphId)
    {
        if (Gpos is not null)
        {
            var gposAdj = Gpos.GetPairAdjustment(leftGlyphId, rightGlyphId);
            if (gposAdj != 0) return gposAdj;
        }
        return Kern?.GetKerning(leftGlyphId, rightGlyphId) ?? 0;
    }

    /// <summary>
    /// Rasterize a glyph to an 8-bit grayscale alpha bitmap at
    /// <paramref name="pixelsPerEm"/>. Works for both TrueType and CFF.
    /// </summary>
    /// <remarks>
    /// Empty for a font with no outlines (<see cref="HasOutlines"/>): a caller that asks a bitmap-only colour font for a
    /// glyph its bitmaps lack gets nothing to draw, not an exception that takes down the whole frame (pilot's GUI on Linux,
    /// 2026-10-25, on Noto Color Emoji's U+1F6D1, whose 4-bit PNG SharpAstro.Png could not decode).
    /// </remarks>
    public GlyphBitmap RenderGlyph(uint glyphId, float pixelsPerEm,
        int subSamples = SmoothRasterizer.DefaultSubSamples)
        => !HasOutlines ? GlyphBitmap.Empty : SmoothRasterizer.Rasterize(
            sink => DrawGlyph(glyphId, sink),
            pixelsPerEm, UnitsPerEm, subSamples);

    /// <summary>
    /// Load and hint a TrueType glyph outline at <paramref name="pixelsPerEm"/>.
    /// Returns null if the font has no hinting tables or no 'glyf' (use the
    /// unhinted <see cref="LoadGlyphOutline"/> path instead), and also for a glyph
    /// whose hint program does not terminate or moves its top or bottom more than
    /// 5 px from the plain one. For glyphs without
    /// a per-glyph instruction stream the returned outline is unhinted but
    /// still scaled to pixel coordinates.
    ///
    /// <para><b>Status:</b> the interpreter implements essentially the full
    /// TrueType instruction set (all push/arith/logic/round ops, MDRP/MIRP,
    /// IP/SHP/SHC/SHZ/SHPIX, MSIRP/ALIGNRP, IUP, MIAP/MDAP, DELTAP/DELTAC,
    /// SROUND/S45ROUND, CALL/LOOPCALL/FDEF/IDEF, GETINFO/INSTCTRL/SCANCTRL).
    /// Output may still differ from FreeType in a few subtle areas — engine
    /// compensation is not applied (immaterial in grayscale/v40 mode) and
    /// phantom-point touched-flag handling is approximate (see TODO.md).
    /// There is no FreeType conformance oracle yet, so accuracy is currently
    /// unverified against ground truth. NOTE: the SDF path (<see cref="RenderSdf"/>)
    /// is UNHINTED, so SDF-rendered text does not benefit from any of this.</para>
    /// </summary>
    public HintedOutline? LoadHintedOutline(uint glyphId, float pixelsPerEm)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(glyphId, (uint)NumGlyphs);
        return HintingPipeline.Run(this, glyphId, pixelsPerEm);
    }

    /// <summary>
    /// Rasterize a hinted TrueType glyph. Falls back to <see cref="RenderGlyph"/>
    /// when the font has no hinting tables, when the glyph is CFF-flavored, when
    /// the outline is empty, or when hinting is given up for this glyph (see
    /// <see cref="LoadHintedOutline"/>).
    /// </summary>
    public GlyphBitmap RenderGlyphHinted(uint glyphId, float pixelsPerEm,
        int subSamples = SmoothRasterizer.DefaultSubSamples)
    {
        var hinted = LoadHintedOutline(glyphId, pixelsPerEm);
        if (hinted is null || hinted.IsEmpty)
            return RenderGlyph(glyphId, pixelsPerEm, subSamples);

        // Hinted coords are already in pixel units; pass identity scale to
        // the rasterizer.
        return SmoothRasterizer.Rasterize(hinted.Walk, 1f, 1, subSamples);
    }

    /// <summary>
    /// Rasterize a glyph as a signed distance field. The SDF is computed from
    /// the unhinted outline at <paramref name="pixelsPerEm"/> with the given
    /// <paramref name="spread"/>. Returns <see cref="SdfBitmap.Empty"/> when
    /// the outline is empty.
    /// </summary>
    public SdfBitmap RenderSdf(uint glyphId, float pixelsPerEm, float spread = 4f)
        => !HasOutlines ? SdfBitmap.Empty : SdfRasterizer.RasterizeAuto(
            sink => DrawGlyph(glyphId, sink),
            pixelsPerEm, UnitsPerEm, spread);

    /// <summary>
    /// Rasterize a glyph as a multi-channel signed distance field (MTSDF). Like
    /// <see cref="RenderSdf"/> the field is computed from the unhinted outline at
    /// <paramref name="pixelsPerEm"/> with the given <paramref name="spread"/>,
    /// but corners stay sharp at any scale: RGB carry the per-channel signed
    /// pseudo-distance and A carries the plain true signed distance (matching the
    /// single-channel field, so A is a drop-in for <see cref="RenderSdf"/> and
    /// reserved for outline / glow / weight effects). Returns
    /// <see cref="MtsdfBitmap.Empty"/> when the outline is empty. TrueType and CFF
    /// outlines both go through it (see <see cref="MsdfRasterizer"/>).
    /// </summary>
    public MtsdfBitmap RenderMtsdf(uint glyphId, float pixelsPerEm, float spread = 4f)
        => !HasOutlines ? MtsdfBitmap.Empty : MsdfRasterizer.RasterizeAuto(
            sink => DrawGlyph(glyphId, sink),
            pixelsPerEm, UnitsPerEm, spread);

    /// <summary>
    /// The size and place of the bitmap <see cref="RenderMtsdf"/> returns for the same arguments, without computing
    /// its pixels (see <see cref="MsdfRasterizer.MeasureAuto"/>). Empty where that bitmap is.
    /// </summary>
    public MtsdfExtent MeasureMtsdf(uint glyphId, float pixelsPerEm, float spread = 4f)
        => !HasOutlines ? default : MsdfRasterizer.MeasureAuto(
            sink => DrawGlyph(glyphId, sink),
            pixelsPerEm, UnitsPerEm, spread);

    /// <summary>
    /// Render a color glyph to an RGBA bitmap. Tries COLR v0/v1 first
    /// (vector + paint tree), then the glyph's SVG description ('SVG '),
    /// then falls back to CBDT (PNG bitmap strikes).
    /// Returns null if this font / glyph has no color data — caller should
    /// fall back to <see cref="RenderGlyph"/>.
    /// </summary>
    /// <remarks>
    /// COLR stays first so that nothing changes for a font that has both (the build tools that write both make them
    /// the same picture). An SVG glyph is drawn with black for <c>currentColor</c> and the first palette;
    /// <see cref="SvgGlyphRenderer.TryRender"/> takes the text colour and a palette index.
    /// </remarks>
    public ColorBitmap? RenderColor(uint glyphId, float pixelsPerEm)
    {
        if (HasColorGlyphs)
        {
            var colr = ColrRenderer.TryRender(this, glyphId, pixelsPerEm);
            if (colr is not null) return colr;
        }
        if (HasSvgGlyphs)
        {
            var svg = SvgGlyphRenderer.TryRender(this, glyphId, pixelsPerEm);
            if (svg is not null) return svg;
        }
        if (HasColorBitmaps)
            return CbdtRenderer.TryRender(this, glyphId, pixelsPerEm);
        return null;
    }

    /// <summary>
    /// Load a single font from raw SFNT or TTC bytes. The byte array is
    /// wrapped as <see cref="ReadOnlyMemory{Byte}"/> and retained — do not
    /// mutate it after passing in.
    ///
    /// <para>If the buffer starts with the TTC 'ttcf' magic, the
    /// <paramref name="faceIndex"/>-th face from the collection is loaded
    /// (default: face 0). For a plain SFNT, <paramref name="faceIndex"/>
    /// must be 0.</para>
    /// </summary>
    public static OpenTypeFont Load(byte[] data, int faceIndex = 0)
        => Load(new ReadOnlyMemory<byte>(data), faceIndex);

    /// <summary>
    /// Load every face from a TTC, or wrap a plain SFNT as a single-element
    /// array. Faces share the underlying byte buffer (zero-copy) — they
    /// each parse their own table directory at their respective offsets.
    /// </summary>
    public static OpenTypeFont[] LoadAll(byte[] data)
        => LoadAll(new ReadOnlyMemory<byte>(data));

    /// <summary>
    /// Load every face from a TTC, or wrap a plain SFNT as a single-element
    /// array.
    /// </summary>
    public static OpenTypeFont[] LoadAll(ReadOnlyMemory<byte> data)
    {
        var span = data.Span;
        if (!Tables.Sfnt.TtcHeader.IsTtc(span))
            return [LoadAtOffset(data, 0)];

        var ttc = Tables.Sfnt.TtcHeader.Parse(span);
        var faces = new OpenTypeFont[ttc.NumFonts];
        for (var i = 0; i < ttc.NumFonts; i++)
            faces[i] = LoadAtOffset(data, (int)ttc.OffsetTable[i]);
        return faces;
    }

    public static OpenTypeFont Load(ReadOnlyMemory<byte> data, int faceIndex = 0)
    {
        var span = data.Span;
        // Bare CFF program (CIDFontType0 /FontFile3 in a PDF): no SFNT wrapper, so the
        // buffer opens with the CFF header — major version 1 in byte 0. No SFNT signature
        // (0x00010000 / 'OTTO' / 'true' / 'typ1' / 'ttcf') begins with 0x01, so this is
        // an unambiguous discriminator.
        if (span.Length >= 4 && span[0] == 0x01)
        {
            if (faceIndex != 0)
                throw new ArgumentOutOfRangeException(nameof(faceIndex),
                    $"Bare CFF has only one face (index 0); requested index {faceIndex}.");
            return LoadBareCff(data);
        }
        // TTC: dispatch to the right face's offset table. The face's tables are
        // referenced by offsets *from the start of the file* (not relative to
        // its own offset table) — same as standalone SFNT — so the existing
        // table parsers Just Work without any offset rebasing.
        if (Tables.Sfnt.TtcHeader.IsTtc(span))
        {
            var ttc = Tables.Sfnt.TtcHeader.Parse(span);
            if ((uint)faceIndex >= (uint)ttc.NumFonts)
                throw new ArgumentOutOfRangeException(nameof(faceIndex),
                    $"TTC has {ttc.NumFonts} face(s); requested index {faceIndex} is out of range.");
            return LoadAtOffset(data, (int)ttc.OffsetTable[faceIndex]);
        }

        if (faceIndex != 0)
            throw new ArgumentOutOfRangeException(nameof(faceIndex),
                $"Plain SFNT has only one face (index 0); requested index {faceIndex}.");
        return LoadAtOffset(data, 0);
    }

    /// <summary>
    /// Build a face from a bare CFF program (no SFNT wrapper). Everything the core
    /// needs comes from the CFF itself: glyph count = CharStrings INDEX count,
    /// units-per-em + bbox = FontMatrix / FontBBox, outlines = Type-2 charstrings.
    /// There is no cmap (CID fonts select glyphs by CID→GID through the charset — see
    /// <see cref="GetGlyphId(uint,uint,GlyphMapHint)"/>) and no hmtx (advance comes from
    /// the charstring width; a PDF consumer positions glyphs from the content stream, not
    /// the embedded metrics, so a null Hmtx is harmless for that path).
    /// </summary>
    private static OpenTypeFont LoadBareCff(ReadOnlyMemory<byte> data)
    {
        var cff = CffTable.Parse(data); // expectedNumGlyphs = -1 → derive from CharStrings
        var bb = cff.FontBBox;
        var head = HeadTable.ForCff(cff.UnitsPerEm, bb[0], bb[1], bb[2], bb[3]);
        var maxp = MaxpTable.ForCff((ushort)cff.NumGlyphs);
        var dir = SfntDirectory.Empty(0x4F54544F); // 'OTTO' — CFF-flavored
        return new OpenTypeFont(data, dir, head, maxp,
            cmap: null, hhea: null, hmtx: null, loca: null, glyf: null,
            cff: cff, colr: null, cpal: null, cblc: null, cbdt: null,
            fvar: null, avar: null, gvar: null, hvar: null, mvar: null, vvar: null, cvar: null,
            kern: null, gpos: null, cvtFunits: null, fpgm: null, prep: null,
            normalizedCoords: Array.Empty<float>(), vhea: null, vmtx: null, math: null);
    }

    /// <summary>
    /// An 'OTTO' face missing 'head' or 'maxp': both are derived from the CFF, as for a bare
    /// CFF program (<see cref="LoadBareCff"/>), and the wrapper's own 'cmap', 'hhea' and 'hmtx'
    /// are kept when it has them.
    /// </summary>
    private static OpenTypeFont LoadCffWrapperWithoutHead(ReadOnlyMemory<byte> data, SfntDirectory dir, TableRecord cffRec)
    {
        var span = data.Span;
        var cff = CffTable.Parse(data.Slice((int)cffRec.Offset, (int)cffRec.Length));
        var bb = cff.FontBBox;
        var head = HeadTable.ForCff(cff.UnitsPerEm, bb[0], bb[1], bb[2], bb[3]);
        var maxp = MaxpTable.ForCff((ushort)cff.NumGlyphs);
        CmapTable? cmap = dir.TryGet(Tags.Cmap, out var cmapRec) ? CmapTable.Parse(cmapRec.Slice(span)) : null;
        HheaTable? hhea = null;
        HmtxTable? hmtx = null;
        if (dir.TryGet(Tags.Hhea, out var hheaRec))
        {
            hhea = HheaTable.Parse(hheaRec.Slice(span));
            if (dir.TryGet(Tags.Hmtx, out var hmtxRec))
                hmtx = HmtxTable.Parse(hmtxRec.Slice(span), hhea.NumberOfHMetrics, maxp.NumGlyphs);
        }
        return new OpenTypeFont(data, dir, head, maxp,
            cmap: cmap, hhea: hhea, hmtx: hmtx, loca: null, glyf: null,
            cff: cff, colr: null, cpal: null, cblc: null, cbdt: null,
            fvar: null, avar: null, gvar: null, hvar: null, mvar: null, vvar: null, cvar: null,
            kern: null, gpos: null, cvtFunits: null, fpgm: null, prep: null,
            normalizedCoords: Array.Empty<float>(), vhea: null, vmtx: null, math: null);
    }

    private static OpenTypeFont LoadAtOffset(ReadOnlyMemory<byte> data, int faceOffset)
    {
        var span = data.Span;
        var dir = SfntDirectory.Parse(span, faceOffset);

        var hasHead = dir.TryGet(Tags.Head, out var headRec);
        var hasMaxp = dir.TryGet(Tags.Maxp, out var maxpRec);
        // A CFF-flavoured wrapper without 'head' or 'maxp' still carries a whole font: the CFF
        // holds everything those two say. PDF producers write such wrappers as the /FontFile3
        // /OpenType of a simple font, keeping only 'CFF ' and 'cmap' (a Toronto visitors' map
        // embeds 33 subsets that way), and refusing them dropped every glyph to a substitute.
        if (!(hasHead && hasMaxp) && dir.IsCff && dir.TryGet(Tags.Cff, out var wrappedCffRec))
            return LoadCffWrapperWithoutHead(data, dir, wrappedCffRec);
        if (!hasHead)
            throw new InvalidDataException("Missing required 'head' table.");
        if (!hasMaxp)
            throw new InvalidDataException("Missing required 'maxp' table.");
        // cmap is optional: PDF embedded subset fonts (Identity-H encoding)
        // routinely strip the cmap because CIDs map directly to GIDs and Unicode
        // lookup comes from the PDF's /ToUnicode CMap rather than the font program.
        // Such fonts are still usable via GlyphMapHint.CharCodeIsGID / EmbeddedSubset.
        var head = HeadTable.Parse(headRec.Slice(span));
        var maxp = MaxpTable.Parse(maxpRec.Slice(span));
        CmapTable? cmap = null;
        if (dir.TryGet(Tags.Cmap, out var cmapRec))
            cmap = CmapTable.Parse(cmapRec.Slice(span));

        HheaTable? hhea = null;
        HmtxTable? hmtx = null;
        if (dir.TryGet(Tags.Hhea, out var hheaRec))
        {
            hhea = HheaTable.Parse(hheaRec.Slice(span));
            if (dir.TryGet(Tags.Hmtx, out var hmtxRec))
                hmtx = HmtxTable.Parse(hmtxRec.Slice(span), hhea.NumberOfHMetrics, maxp.NumGlyphs);
        }

        LocaTable? loca = null;
        GlyfTable? glyf = null;
        if (dir.TryGet(Tags.Loca, out var locaRec)
            && dir.TryGet(Tags.Glyf, out var glyfRec))
        {
            loca = LocaTable.Parse(locaRec.Slice(span), head.IndexToLocFormat, maxp.NumGlyphs);
            // GlyfTable holds a ReadOnlyMemory slice so it can be parsed lazily
            // without re-resolving the table directory on every glyph lookup.
            glyf = new GlyfTable(data.Slice((int)glyfRec.Offset, (int)glyfRec.Length), loca);
        }

        CffTable? cff = null;
        if (dir.TryGet(Tags.Cff, out var cffRec))
        {
            cff = CffTable.Parse(data.Slice((int)cffRec.Offset, (int)cffRec.Length),
                maxp.NumGlyphs, isCff2: false, head.UnitsPerEm);
        }

        ColrTable? colr = null;
        CpalTable? cpal = null;
        if (dir.TryGet(Tags.Colr, out var colrRec))
            colr = ColrTable.Parse(data.Slice((int)colrRec.Offset, (int)colrRec.Length));
        if (dir.TryGet(Tags.Cpal, out var cpalRec))
            cpal = CpalTable.Parse(cpalRec.Slice(span));

        CblcTable? cblc = null;
        CbdtTable? cbdt = null;
        if (dir.TryGet(Tags.Cblc2, out var cblcRec))
            cblc = CblcTable.Parse(cblcRec.Slice(span));
        if (dir.TryGet(Tags.Cbdt2, out var cbdtRec))
            cbdt = new CbdtTable(data.Slice((int)cbdtRec.Offset, (int)cbdtRec.Length));

        FvarTable? fvar = null;
        AvarTable? avar = null;
        GvarTable? gvar = null;
        if (dir.TryGet(Tags.Fvar2, out var fvarRec))
            fvar = FvarTable.Parse(fvarRec.Slice(span));
        if (dir.TryGet(Tags.Avar2, out var avarRec))
            avar = AvarTable.Parse(avarRec.Slice(span));
        if (dir.TryGet(Tags.Gvar2, out var gvarRec))
            gvar = GvarTable.Parse(data.Slice((int)gvarRec.Offset, (int)gvarRec.Length));
        HvarTable? hvar = null;
        if (dir.TryGet(Tags.Hvar, out var hvarRec))
            hvar = HvarTable.Parse(hvarRec.Slice(span));

        MvarTable? mvar = null;
        if (dir.TryGet(Tags.Mvar, out var mvarRec))
            mvar = MvarTable.Parse(mvarRec.Slice(span));

        VvarTable? vvar = null;
        if (dir.TryGet(Tags.Vvar, out var vvarRec))
            vvar = VvarTable.Parse(vvarRec.Slice(span));

        // 'cvar' requires knowing the axis count; only parse when fvar was found.
        CvarTable? cvar = null;
        if (fvar is not null && dir.TryGet(Tags.Cvar, out var cvarRec))
            cvar = CvarTable.Parse(cvarRec.Slice(span), (ushort)fvar.Axes.Length);

        KernTable? kern = null;
        if (dir.TryGet(Tags.Kern, out var kernRec))
            kern = KernTable.Parse(kernRec.Slice(span));

        GposTable? gpos = null;
        if (dir.TryGet(Tags.Gpos, out var gposRec))
            gpos = GposTable.Parse(gposRec.Slice(span));

        Tables.OpenTypeMath.MathTable? math = null;
        if (dir.TryGet(Tags.Math, out var mathRec))
            math = Tables.OpenTypeMath.MathTable.Parse(mathRec.Slice(span));

        VheaTable? vhea = null;
        VmtxTable? vmtx = null;
        if (dir.TryGet(Tags.Vhea, out var vheaRec))
        {
            vhea = VheaTable.Parse(vheaRec.Slice(span));
            if (dir.TryGet(Tags.Vmtx, out var vmtxRec))
                vmtx = VmtxTable.Parse(vmtxRec.Slice(span), vhea.NumberOfVMetrics, maxp.NumGlyphs);
        }

        var normCoords = fvar is not null ? new float[fvar.Axes.Length] : Array.Empty<float>();

        short[]? cvtFunits = null;
        byte[]? fpgm = null;
        byte[]? prep = null;
        if (dir.TryGet(Tags.Cvt2, out var cvtRec))
        {
            var cvtBytes = cvtRec.Slice(span);
            // 'cvt ' is an array of FWORD — *signed* int16. Read unsigned, a negative control
            // value (26 of NotoSans-Regular's 150 entries) turns into a huge positive one, and
            // since CVT values position twilight points the resulting outline is destroyed.
            cvtFunits = new short[cvtBytes.Length / 2];
            for (var i = 0; i < cvtFunits.Length; i++)
                cvtFunits[i] = (short)((cvtBytes[i * 2] << 8) | cvtBytes[i * 2 + 1]);
        }
        if (dir.TryGet(Tags.Fpgm2, out var fpgmRec)) fpgm = fpgmRec.Slice(span).ToArray();
        if (dir.TryGet(Tags.Prep2, out var prepRec)) prep = prepRec.Slice(span).ToArray();

        return new OpenTypeFont(data, dir, head, maxp, cmap, hhea, hmtx, loca, glyf,
            cff, colr, cpal, cblc, cbdt, fvar, avar, gvar, hvar, mvar, vvar, cvar,
            kern, gpos, cvtFunits, fpgm, prep, normCoords, vhea, vmtx, math);
    }

    /// <summary>
    /// Convenience: load a single face from a file path. If the file is a
    /// TTC, picks face 0. Use <see cref="LoadFromFile(string, int)"/> to
    /// pick a specific face, or <see cref="LoadAllFromFile"/> to enumerate.
    /// </summary>
    public static OpenTypeFont LoadFromFile(string path)
        => Load(File.ReadAllBytes(path));

    /// <summary>
    /// Load a specific face from a TTC file (or a plain SFNT, in which case
    /// <paramref name="faceIndex"/> must be 0).
    /// </summary>
    public static OpenTypeFont LoadFromFile(string path, int faceIndex)
        => Load(File.ReadAllBytes(path), faceIndex);

    /// <summary>
    /// Load every face from a TTC file (or wrap a plain SFNT as a
    /// single-element array). Faces share the read-only byte buffer.
    /// </summary>
    public static OpenTypeFont[] LoadAllFromFile(string path)
        => LoadAll(File.ReadAllBytes(path));

    /// <summary>
    /// The one face <paramref name="faceIndex"/> of the font file at <paramref name="path"/> in this process: every
    /// caller, on any thread, gets the same object for as long as anyone holds it. The file is mapped into memory once
    /// rather than read, so only the pages that are used cost memory, and the faces of a collection share the mapping.
    ///
    /// <para><b>Which file:</b> the full path with its links followed, a linked folder's too (ignoring case on
    /// Windows), the length and the last write time. A file that was replaced gives a new face, and faces already handed out keep drawing the old one.</para>
    ///
    /// <para><b>How long:</b> the face, its parsed tables and the bytes of a file that was read live as long as
    /// somebody holds the face. A mapping lives as long as the process, also when the face was dropped and also when
    /// the file failed to load; the failure itself is not remembered, so the next call tries again.</para>
    ///
    /// <para><b>What a mapped file allows:</b> on Windows (measured on NTFS) overwriting it in place is refused with an
    /// <see cref="IOException"/> (800704C8), while renaming it away and deleting it are allowed. On Linux and macOS
    /// a rewrite in place is not refused, and reading past the end of a file that was cut short ends the process.
    /// So replace a font by a new file, never by rewriting it, and use <see cref="LoadFromFile(string, int)"/>, which
    /// reads the file and closes it, for a file the app wants to rewrite.</para>
    ///
    /// <para>A file is read, not mapped, where mapping is not supported or fails, when it is empty, and on a UNC path
    /// or a network or removable drive, judged by where its links lead, or where that cannot be told (a volume mounted
    /// into a folder on Windows). It is one face all the same. The drive goes by what .NET reports: a USB hard disk
    /// on Windows, or an ext4 or exFAT USB drive on Linux, counts as fixed and is mapped, and pulling it can end the
    /// process.</para>
    /// </summary>
    /// <remarks>Throws the exception types <see cref="LoadFromFile(string, int)"/> throws.</remarks>
    public static OpenTypeFont LoadShared(string path, int faceIndex = 0)
        => SharedFontFaces.Get(path, faceIndex);

    /// <summary>
    /// <see cref="LoadShared"/> for a face id (see <see cref="Rendering.FontFaceId"/>): an id with a <c>#index</c>
    /// suffix that is not itself a file names that face of a collection, anything else is a path and names its first
    /// face. Everything <see cref="LoadShared"/> says about lifetime and mapped files holds here.
    /// </summary>
    public static OpenTypeFont LoadSharedById(string faceId)
    {
        ArgumentNullException.ThrowIfNull(faceId);
        return Rendering.FontFaceId.TryParse(faceId, out var path, out var faceIndex) && !File.Exists(faceId)
            ? LoadShared(path, faceIndex)
            : LoadShared(faceId);
    }
}
