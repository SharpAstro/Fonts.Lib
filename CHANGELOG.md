# Changelog

Release notes for SharpAstro.Fonts and SharpAstro.Fonts.Shaping, one entry per `Major.Minor`, newest first.

The version NUMBER is not here: it lives in the repo-root `Directory.Build.props` (`VersionMajorMinor`), and the
build job reads that property back rather than restating it, so a package can never declare a version
this file disagrees with. Bump it there and add the entry here, in the same commit.

## 3.13

**Fonts that are whole and unusually written are drawn as FreeType draws them.** PDF producers write many of these when they take a few letters out
of a font.

- **A font's matrix is applied whole.** A Type 1 or CFF font states six numbers that make ems of its units, and only the first was read. So a font
  that is leaned by them stood upright (the slanted Times of TeX: `[0.001 0 0.000167 0.001 0 0]`), one that is narrower by them was lower instead, and
  what a part of a CID-keyed font states (`FDArray`) did not count at all: letters were twice as large. `Type1Font.DrawGlyph` and
  `ManagedFontRasterizer.TryDrawGlyphOutline` hand on an outline that has been through the matrix. **Who applied `Type1Font.FontMatrix` to it has to
  leave that**; `UnitsPerEm` still says how many of the units make an em. A matrix that only scales, which nearly all are, changes nothing.
- **Glyph 0 can be asked for by its number.** Some producers number the letters of a subset from 0 on, and the first of them was missing.
  `ResolveGlyphIdentity` with `GlyphMapHint.CharCodeIsGID` and the code 0 answers with the name `.notdef`, and what draws a glyph by its name draws it.
  A `Gid` of 0 without a name still says that nothing was found, and no other hint leads to glyph 0.
- **A Type 1 font whose programs have no random bytes before them** (`/lenIV 0`) or are not encrypted (below 0) is read. Every letter lost its
  beginning.
- **One wrong number in a table no longer keeps the whole font from being read**: more widths in 'hmtx' (or 'vmtx') than glyphs, a real number without a
  digit in a CFF, places in 'loca' for fewer glyphs than there are. Nor does it keep a letter from being drawn: one whose next one begins before it in
  'loca' takes what its own header says.
- Checked on the 54 files of a public set of test PDFs that have such fonts, against PDFium's pictures: 21 pages are closer, 32 the same. One is further,
  by 0.2 of 255 levels: its letters come from the font itself now, and came from another one that stood in for it.
- **A baked `.sdfg` keeps the letters as they were**: bake it again if the font is one of these.

## 3.12

**A part of a composite glyph that is turned by a quarter is turned the right way.** No API change.

- A font gives such a part four numbers: what x gives to x, what x gives to y, what y gives to x and what y gives to y. The two in the middle were taken
  for one another. A part that is mirrored, larger or upside down is the same either way, so letters were right. One that is turned by a quarter was
  turned the other way, and its offset, meant for the right way, put it beside its place: the arrows up and down and the pointing hands of Wingdings, 60
  arrows and triangles of Wingdings 3, 8 signs of Wingdings 2, 17 glyphs of Bahnschrift and 380 of Segoe UI Emoji.
- A font also states the box of each composite glyph. In 502 installed fonts these 486 did not fit theirs for this reason, and now all of them do.
- **A baked `.sdfg` keeps such a glyph the old way**: bake it again if the font has one.

## 3.11

**A damaged font can no longer end the program, keep it busy for ever or take all of its memory**, and a symbol font's letters are found by their
code and stand at their place. No API change.

- **What a font names inside itself is followed to a limit.** A composite glyph that is part of itself, a subroutine that calls itself or a paint
  that leads back to itself overflowed the stack, which ends a .NET process and cannot be caught; parts that double at every level went on for years.
  Such a glyph is now refused with an `InvalidDataException`, as other damage is, and a colour glyph is drawn without what lies past the limit. The
  limits are far above what real fonts need: 550 faces with three million glyphs were surveyed (`NestingLimits`).
- **A count of 32 bits is held against the size of the font** before anything of that length is made: colour layers and glyphs, bitmap sizes,
  variation maps, the newer CFF index, and the subroutines and glyphs of a Type 1 font. A number of too many digits in a Type 1 font no longer keeps
  the whole font from being read.
- **A Type 1 composite draws its parts as plain glyphs**, as a CFF one does: a composite is not drawn as a part of another.
- **A TrueType letter stands where its left side bearing puts it.** An outline is moved so that its left edge is at the bearing 'hmtx' states (for a
  composite, that of the part which lends its metrics), as FreeType does it; it was drawn where it is written. The two differ in few letters, but
  Symbol is among them: its bullet stood 0.05 em too far left, and the pieces of its large brackets did not meet, the upright one a third of an em
  beside the corners. In 333 documents, 552 of 535,831 letters move, 475 of them by two thousandths of an em or less. In the seven documents where
  one moves visibly, 76 of the 87 places that changed are closer to PDFium's picture, 8 the same and 3 further, by less than a pixel. **A baked `.sdfg`
  keeps such a letter at the old place**: bake it again if the font has one.
- **A codepoint of 0 is no codepoint.** `GetGlyphId(0, code, hint)` says that only the code is known, and it looked up U+0000 first. Windows' Symbol
  has an empty glyph there, so its bullet (code 0xB7) was not drawn.

Going through all glyphs of a font takes as long as before (65,535 of NotoSansSC: 44.9 ms and 45.0 ms).

## 3.10

**Distance field (MTSDF) pictures cost less, and their bytes are unchanged**, so a baked `.sdfg` stays valid. No API
change.

- **An edge too far to change a texel is no longer solved**, the outline crossings of the fill check are worked out once
  per row, and each curve keeps the terms of its distance solve that do not depend on the texel.
- **Measured on a desktop** (x64), CPU time per glyph at 64 px, before (every edge asked at every texel) and after:

  | Glyphs, NotoSansSC and DejaVuSans | Before | After |
  | --- | ---: | ---: |
  | a to z | 5.11 ms | 2.44 ms |
  | U+4E00 on, cubics | 30.94 ms | 15.16 ms |
  | U+4E00 on, quadratics | 34.96 ms | 17.19 ms |
  | U+9F00 on, cubics | 51.11 ms | 28.48 ms |
  | U+9F00 on, quadratics | 62.66 ms | 30.60 ms |

  In a browser this is still to be measured, in TianWen.

## 3.9

**Small hinted letters keep their shape in fonts made for black and white screens**, Arial, Times New Roman, Georgia, Verdana and Courier New among
them. No API change; hinted bitmaps change.

- **Nothing moves once a glyph program has run IUP along both axes**, as in FreeType's v40. What such programs do after it turns single pixels on or
  off for black and white, and drawn smoothly it dents the outline: Arial's D had no shoulders from 9 to 17 px.
- **DELTAP and SHPIX move a glyph's point only where it was already touched along y, or belongs to a composite.** This is Microsoft's rule for such
  fonts, and FreeType's.
- **`GETINFO` tells a font that its letters are smoothed as ClearType's are**: on, placed on parts of a pixel, smoothed along y as well, in grey. It
  said no before, and Arial, Times New Roman, Georgia, Trebuchet and Tahoma then ran the program they have for black and white.
- **`INSTCTRL` is honoured.** A font can turn its glyph programs off at a size, as ttfautohint's do above 200 px, and can say that it is made for
  ClearType, in which case the first two rules do not apply to it.
- **`MIRP` looks at the CVT cut-in only where it rounds**, as the spec has it.

Measured against FreeType 2.14.1 over the printable ASCII letters of the 208 hinted fonts of a Windows machine at 10, 13, 17 and 24 px, 77,971 letters: the
difference to FreeType's letter, over its ink, is 0.051 on average where it was 0.071, and 1,103 letters are off by more than half their ink where it
was 1,971. 5,139 letters are nearer to FreeType's by 0.05 or more, 15 are further from it, and no font is.

## 3.8

**Hinting no longer tears letters apart** in fonts hinted by ttfautohint (#62, seen in Patrick Hand). No API change; hinted bitmaps change.

- **`DIV` truncates toward zero**, as TrueType has it. Rounding to nearest ran a loop of ttfautohint's font program once too often, so n, f, g, b, D,
  T, L, A and 5 among others came apart. Such letters are whole again.
- **The hinting scale is held in 16.16**, not in 1/4096ths, and a negative value is rounded to nearest instead of down. Hinted text in fonts with 1000
  units per em may shift by up to a pixel row.
- **A glyph hinted far from its plain height is drawn unhinted.** Where the top or the bottom of the hinted outline is more than 5 px from that of the
  plain one, `LoadHintedOutline` returns null and `RenderGlyphHinted` and the snapped rendering draw the plain outline, so a font whose program the
  interpreter gets wrong looks unhinted instead of torn. It does not catch every torn glyph: a small one can stay inside the limit.
  Above 200 px per em some fonts (Noto Sans and Patrick Hand among them) have many glyphs drawn unhinted by this.

## 3.7

**A font file on disk is mapped into memory and opened once in a process.** Additive; no bitmap changes.

- **`OpenTypeFont.LoadShared(path, faceIndex)`** and **`LoadSharedById(faceId)`** return the one face of a file and face
  index in the process, to every caller on any thread. The file is mapped rather than read (a UNC path and a network or
  removable drive are still read, judged by where links lead, and so is a file whose links cannot be followed), and the
  faces of a collection share the mapping. A drive .NET reports as fixed counts as fixed, a USB hard disk on Windows
  among them.
- **`ManagedFontRasterizer` draws a font given by path from that face**, so two rasterizers and a direct caller hold one
  object, and `Dispose` only lets go of it. Fonts registered from memory are unchanged.
- **Why:** a lookup through one object and a drawing through another read the file twice. With NotoSansSC-Regular.otf
  (8.3 MB) both together now allocate less than a quarter of the file. The new names are for DIR.Lib's
  `FontFallbackResolver.LoadFace` and `SceneFonts.Load`, which load such faces today.
- **What a mapped file means:** it stays mapped as long as the process runs, so on Windows a file the rasterizer has
  drawn from, or has tried to load, cannot be overwritten in place (it can be deleted or renamed away and written anew), and on Linux and macOS
  one cut short ends the process. The rasterizer may hold a font file this way because it draws from installed fonts,
  which are replaced by new files. `LoadFromFile` and `LoadAllFromFile` still read the file and close it, so they are
  the way to load a file an app rewrites, as is `RegisterFontFromMemory` for the rasterizer.

## 3.6

**A glyph's size, place and advance without its pixels.** Additive; no bitmap changes.

- **`ManagedFontRasterizer.MeasureGlyphMtsdfByGid`**, and `MeasureGlyphMtsdfByType1Name` for a Type 1 glyph, return an `MtsdfGlyphMetrics`: width,
  height, bearings, advance and spread as the `MtsdfGlyphBitmap` of `RasterizeGlyphMtsdfByGid` has them, to the bit. Under them are
  `OpenTypeFont.MeasureMtsdf` and `MsdfRasterizer.MeasureAuto`, which return an `MtsdfExtent`.
- **Why:** laying text out takes the width of every glyph, and the only way to have it was to compute the field: 8 ms for a Chinese character at
  64 pixels per em, so an answer with 40 new ones held pilot's window for a third of a second (SharpAstro/SdlVulkan.Renderer#256). A measure
  reads the outline and takes 5 to 10 microseconds.
- One function works out where the bitmap goes, and the rasterizer and the measure both call it. Compared once over whole faces at 64 pixels per em:
  the 224,342 glyphs of the test fonts, Microsoft YaHei and Malgun Gothic measure as 3.5 drew them.

## 3.5

**A tinted colour glyph keeps its outline.** `GlyphTint` began its stretch at a glyph's darkest solid pixels, whatever they were, and drew them in the
tint's `Dark`. Those are often the outline: a white house lost its red roof, a target its outer ring, a fire its outer flames, on black and more so on a
lit row. Up to 3.2 the dark rim round every COLR glyph took that place and hid it; 3.4, which was judged by averages, brought it out.

- **All but 0.15 of the solid pixels** (`DarkShare`), **its darkest, are drawn 0.4 of the way to `Bright` or further** (`DarkFrom`), or as far as they are
  bright beside the glyph's brightest one where that is less, so black stays `Dark`. At 0.4 a pixel has 1.5:1 on the lightest ground an icon rests on
  in the nights of pilot (`#4d0000`) and of tianwen (`#3a1000`).
- **Nothing is drawn darker than with 3.4**, so what that version says of a glyph's brightest quarter holds as it did.

Over 1,372 emoji of each kind at 20 and 48 pixels per em: 90 to 92 % of a glyph's solid pixels have those 1.5:1, where it was 84 to 86 % with 3.4 and 65 to
75 % with 3.2. Of the COLR ones 76 to 110 had more than 3 % of their pixels fewer there with 3.4 than with 3.2, and up to 18 more than 20 % fewer; it is
3 to 20 now, and none by 20 %. As in 3.4 the figures are of each pixel's colour at full strength.

**The cost:** the parts inside a glyph lie a little closer together. From the white arrows of 🔄 to their tile there is 3.1:1 in tianwen's night and 2.1:1 in
pilot's, where 3.4 had 3.4:1 and 2.2:1 and 3.2 had 2.7:1 and 1.9:1; from the sign of ♿ to its tile 3.3:1 and 2.1:1, where 3.4 had 4.2:1 and 2.5:1. The light of all
emoji together is 4 % more than with 3.4. Additive: two constants. A glyph drawn without a tint is as it was; a consumer that compares tinted ones with
stored pictures has to renew them.

## 3.4

**A tinted colour glyph is readable at night, whatever its colours.** `GlyphTint` stretched a glyph from its darkest to its brightest solid
pixel. A glyph of a few shades had its darker half in the tint's `Dark`, which on a dark page is not seen: the sun lost its rays, the
snowflake its arms. A dark one with a highlight was seen as the highlight: a battery as three marks, a drop of water as a speck. The rim
that 3.3 took away was darker than either and had hidden some of it, in COLR glyphs only.

- **A range counts as 0.6 of the whole at least** (`GlyphTint.LeastRange`), so shades that lie close together stay close together.
- **A quarter of the solid pixels** (`BrightShare`) **is drawn 0.7 of the way to `Bright` or further** (`BrightFrom`). What is darker is raised with
  them and keeps its distance, what is brighter shares the rest of the way. It is a quarter and not half, for the pictures on a dark tile:
  the Milky Way is read by its galaxy, and a sky raised to where a flat glyph is drowns it.
- **No two pixels lie further apart than before,** so the grain of a dark body does not turn into specks.

**The cost: a small symbol on a tile hardly stands off it.** Where the symbol covers less than a quarter of the tile (⏸, ▶, ⛔, 🚺, 🆔), the
tile is what is raised to 0.7. From the symbol to its tile at 20 pixels per em, in the COLR font, there was 2.0:1 (⏸) to 2.9:1 (🚺) in
pilot's night with 3.2, and there is 1.5:1 now; in tianwen's there was 2.9:1 to 5.5:1, and there is 1.9:1. In pilot's tint both cannot be
had: its brightest is 4.7:1 on black, so a tile with 3:1 leaves 1.6:1 at most for a brighter symbol.

Over 1,372 emoji of each kind at 20 and 48 pixels per em, in tianwen's night (black to `#ff6a00`) and pilot's (`#400000` to `#f00000`):
the brightest quarter of a glyph had less than 3:1 on black, which an icon needs, in 21 to 38 % of them with 3.2 and in 30 to 39 % with
3.3. It has it in all of them now. These figures are of each solid pixel's colour at full strength; its coverage (alpha) is not counted,
so a glyph as drawn, its partly covered pixels mixed with the black, can have less. The light of all of them together is 11 to 26 % more
than with 3.2. Additive: three constants. A glyph drawn without a tint is as it was; a consumer that compares tinted ones with stored
pictures has to renew them.

## 3.3

**A colour glyph's soft edge has the glyph's own colour** (#56). Every colour bitmap of this library is straight alpha: a partly
covered pixel holds the colour and the coverage, and whoever draws it multiplies the two. Two places did not keep to that, and
nearly every emoji had a rim, which showed on a light page.

- **COLR:** a layer put on an empty pixel was written as its colour times its alpha, so the edge was darkened twice.
  `ColorBitmap.BlendOver` divides by the resulting alpha now, and a `PaintComposite` ends in it too, where it had a copy of the same sum.
- **CBDT:** a glyph drawn at another size than its picture's mixes each pixel from four, and the empty ones counted with the colour
  their PNG holds (a dark green in Noto's). Each counts by its coverage now.

What changes, over 1,372 emoji of each kind at 20 and 48 pixels per em: no size and no position; the coverage of 8 pixels, by a level;
1 full pixel in 350 or fewer, by a level. Of the partly covered pixels, drawn on white, 94 % of COLR's and 43 % of CBDT's change by more
than two levels, the most by 64. A consumer that compares colour glyphs with stored pictures has to renew them.

## 3.2

`SmoothRasterizer` is an adapter over SharpAstro.Raster's `PolygonRasterizer`, so the org has one scan converter. It
keeps its API, its flattening and the placement of every bitmap; the sweep under it is the one the vector pages draw
with, which carries its active edges from row to row where the old one tested every edge on every sub-scanline.

- **Pixels:** held to the old scan converter (kept in the tests as `LegacySmoothRasterizer`) by `RasterizerComparisonTests`,
  on glyphs, colour glyph outlines and DIR.Lib's icons, whole and cut off by the canvas: no pixel differs by more than
  one level and fewer than 100 in a million differ at all (6 of 708,861 covered pixels on whole paths, 5 of 456,367 cut
  off, 8 of 654,468 in glyph bitmaps), the bitmaps and boxes are the same.
- **Time:** `RasterizerSwitchBenchmarks` times the two on the same recorded glyph paths, Latin and Japanese: the adapter
  takes 0.92 of the old time at 12 pixels per em, 0.82 at 24, 0.74 at 48 and 0.66 at 96, and allocates 20 to 42% less.
  For a glyph over 512 by 512 pixels (a `--job short` run, so wide error bars): 0.62 of the old time at 512 pixels per
  em and 0.64 at 1024, but allocation is no longer lower, 0.97 and 0.99 of the old (10,247 against 10,565 KB and
  40,315 against 40,847 KB per run). At these sizes the output `byte[area]` is nearly everything either converter
  allocates, so what the adapter saves at text sizes (the old edge lists and row buffer) is lost in it. The adapter's
  float coverage is rented from `ArrayPool<float>.Shared`, so it does not show in Allocated: it stays resident in the
  pool, a float a pixel rounded up to a power of two (up to 8 bytes a pixel). The shared pool keeps arrays far past a
  glyph of 1024 by 1024 pixels: on .NET 10.0.15 it handed the same array back after a return at every size tried, up
  to 536,870,912 elements, so a large glyph does not get a fresh array on each back-to-back call. (The pool does trim:
  an array that has sat idle for some seconds is dropped at a gen 2 collection, so a rare huge glyph is allocated
  afresh again after a pause; a forced collection right after a return does not drop it.) The gain in time holds at large
  sizes; the gain in allocation is for text sizes only.
- **A contour the path leaves open is closed,** as a fill closes every contour. The old scan converter left out the
  closing edge of a contour that was not closed before the next MoveTo; every producer here closes its contours.
- **Dependency:** SharpAstro.Fonts takes SharpAstro.Raster 4.7, which raises the Codecs floor for its consumers from
  4.0 to 4.7. Not every consumer is there yet: Console.Lib and WebGl.Renderer pin Raster 4.1.* and DIR.Lib 4.4.*, so
  each raises its SharpAstro.Raster pin to 4.7 in the same change as its Fonts 3.2 bump, or restore fails on a
  package downgrade (NU1605 for a direct pin, NU1109 under transitive pinning).
- **Build:** the repo carries a `nuget.config` that restores from nuget.org alone, so a machine with a second package
  source no longer fails restore on NU1507.

## 3.1

`GlyphTint` (namespace `SharpAstro.Fonts.Rendering`) redraws a colour glyph in a palette of one hue, such as a night view
in reds only (SharpAstro/.github#33). Each pixel's luma, stretched over the range of the glyph's own solid pixels, places it
between the tint's `Dark` and `Bright`; its alpha stays the glyph's. `Apply(in RgbaGlyphBitmap)` returns a glyph that is not a
colour glyph as it is, and keeps the result per glyph bitmap and tint, so a renderer can call it on every draw; at most
`GlyphTint.MaxKeptPerGlyph` (4) tints are kept per bitmap, the oldest dropped first (first in, first out: a hit does not
refresh a tint) and made again on its next use.
`Apply(ReadOnlySpan<byte>, Span<byte>)` is the step alone. Additive: nothing draws differently unless a renderer asks for it.

## 3.0

The colour type is `RGBAColor32` (SharpAstro.Codecs.Abstractions, namespace `SharpAstro.Raster`), the stack's one
colour type since Codecs 4.0, which removed the scene's `Rgba32`. Breaking for a binary: every member that took or
gave an `Rgba32` (`CpalTable.GetColor` and `GetPalette`, `SvgGlyphRenderer`'s foreground, the COLR renderer) takes
or gives an `RGBAColor32`. A caller that passed DIR.Lib's `RGBAColor32` through the old implicit conversion compiles
unchanged; one that named `Rgba32` or its `.R`/`.G`/`.B`/`.A` renames them (`.Red`/`.Green`/`.Blue`/`.Alpha`).

Nothing draws differently: a COLR gradient interpolates with `RGBAColor32.LerpTruncated`, which is `Rgba32.Lerp`
moved (t held to 0..1, channels rounded toward zero), and `Transparent`, `Black` and `WithMultipliedAlpha` give the
values they gave. `ColrGradientStopTests` pins that rounding: with the interpolation switched to round to nearest,
every other test here still passed. Takes SharpAstro.Png, .Vector and .Svg 4.0.

## 2.1

The managed glyph rasterizer moves here from DIR.Lib. Additive: a new namespace and new types, nothing existing is
removed or changed.

New, all in `SharpAstro.Fonts.Rendering` (in this package because they need nothing it does not already carry):
  * `ManagedFontRasterizer` and its `RasterizerFootprint`: registers fonts from a path or from memory, resolves and
    rasterizes glyphs (smooth, SDF, MTSDF), by code point, glyph id, Type 1 glyph name or PDF char code.
  * `GlyphIdentity`, `FontFaceId` and `BoundedCache<TKey, TValue>`.
  * `RgbaGlyphBitmap`, `SdfGlyphBitmap` and `MtsdfGlyphBitmap`, the results of the rasterizer.

Which was which in DIR.Lib:
  * DIR.Lib's `GlyphMapHint` is merged into `SharpAstro.Fonts.Tables.Cmap.GlyphMapHint`, with the same values.
  * DIR.Lib's `GlyphBitmap` is renamed `RgbaGlyphBitmap`, so it cannot be mistaken for
    `SharpAstro.Fonts.Rasterizer.GlyphBitmap`, which is a different type.
  * `SdfGlyphBitmap` and `MtsdfGlyphBitmap` keep their names, beside `SdfBitmap` and `MtsdfBitmap`.

Made public here, internal in DIR.Lib: `TopSnap`, `RasterizeGlyphTopSnapped`, the `snapTop` overload of
`RasterizeStretchyVertical`, `RasterizeStretchyDelimiterPair`, `DelimiterCovers`, `ClearRasterCaches`, the
`ManagedFontRasterizer(bool cacheRasters)` constructor, and the constants `GlyphRastersKept`, `GlyphRasterBytesKept`,
`StretchyRastersKept` and `StretchyRasterBytesKept`. Everything else DIR.Lib's math layout calls (the math constants,
construction and stretch queries, kerning, italics correction, accent attachment, `GetVerticalMetrics`,
`TryGetMathStyledRune`, `TryDrawGlyphOutline`, `TryGetOpenTypeFont`) was already public there.

The internals that DIR.Lib's test assembly reaches stay internal, and `InternalsVisibleTo` shows them to
`DIR.Lib.Tests`: `BypassRasterCaches`, `RasterCacheSize`, `RasterizeStretchyVerticalWithParts`, `AssemblyPart`,
`RasterizeStretchyDelimiter`, `StretchyBound` and `TopEdgeSink`. Its math tests need DIR.Lib's `MathLayout`, so they
cannot move here.

Behaviour is unchanged: glyph selection, hinting, pixels, glyph identities and face ids are what DIR.Lib gave, and
DIR.Lib's rasterizer tests are ported with it.

**To migrate** (DIR.Lib#432 and its consumers): add `using SharpAstro.Fonts.Rendering;` and
`using SharpAstro.Fonts.Tables.Cmap;` where DIR.Lib's rasterizer types were used, rename `GlyphBitmap` to
`RgbaGlyphBitmap`, and delete DIR.Lib's own copies of the moved types. `Footprint` was already public and is unchanged;
`RasterCacheSize` stays internal here, visible to `DIR.Lib.Tests` only, so any other caller reads `Footprint`.

## 2.0

One colour type for the stack, and the blend modes and filters of a vector scene are drawn.

**Breaking** (the reason for the major number):
  * **`SharpAstro.Fonts.Color.Rgba32` is gone.** Every API that took or gave one (`CpalTable`, `ColrRenderer`,
    `SvgGlyphRenderer`, the COLR paint data) now uses `SharpAstro.VectorGraphics.Rgba32` from the `SharpAstro.Vector`
    package this one already depends on: the same four bytes, the same `Black`, `Transparent`, `Lerp` and
    `WithMultipliedAlpha`. **To migrate**: where a file names `Rgba32` and imports `SharpAstro.Fonts.Color`, add
    `using SharpAstro.VectorGraphics;`, or, where that clashes with `SharpAstro.Fonts.Tables.Colr.GradientExtend`,
    `using Rgba32 = SharpAstro.VectorGraphics.Rgba32;`. Code that never names the type needs nothing (DIR.Lib needed
    nothing). A compiled consumer must be rebuilt.
  * Its constructor's alpha now has a default of 255 (`new Rgba32(r, g, b)` is opaque), which the old type did not have.

Not breaking:
  * **`IGlyphSink` now derives from `SharpAstro.VectorGraphics.IPathSink`** and declares nothing of its own: the five
    commands are that interface's. A class that implemented `IGlyphSink` still does, with no change, and can now be
    handed to anything that writes a path (`VectorPath.Replay`).

Drawn:
  * **Blend modes.** `SceneRasterizer` mixes a group with what is below it by its `VectorGroup.Blend`: normal and the
    fifteen modes of the W3C Compositing and Blending specification, the four that are not channel by channel (hue,
    saturation, color, luminosity) included. Needs `SharpAstro.Vector` / `SharpAstro.Svg` 3.40.
  * **Filters.** A group's `VectorFilter` is worked out on its layer before the clip, the mask and the opacity: blur,
    offset, flood, composite (arithmetic included), merge, colour matrix, blend and component transfer, each in linear
    light or on the values as they are, each kept to its own area. `SceneFilters` is the engine.
    - A blur is three box blurs from a deviation of 0.8 pixels on (below that, the Gaussian itself), which is what
      Chrome and Edge draw; the Filter Effects specification allows the boxes from 2.
    - The layer is drawn into a buffer along the filter's own axes, wider than the filter's area by as far as its
      blurs and offsets reach, so that what is outside the area or off the picture is there to be blurred or moved in.
      Where the axes are the picture's, the buffer's pixels are the picture's and nothing is resampled.
    - A filter is worked out on at most 2^24 pixels; one that would need more (a blur of a hundred thousand pixels)
      is worked out coarser and stretched.
    - A step's area is rounded to whole pixels. Where an area lies between pixels a browser may differ by that pixel.
  * **`Compositing`** (internal): Porter and Duff's operators and the blend modes in one place, for the scene
    rasteriser, the filters and COLR.

Fixed:
  * **Hinting moved a glyph's ink sideways off its advance.** v40 hinting (FreeType's backward-compatibility mode) lets
    a glyph program move no point along x; the interpreter dropped only a move along x alone, so a diagonal hint (and
    any SHPIX) still moved points sideways. DejaVu Sans hints its diagonal stems that way: its `w` drew a pixel left at
    12, 13 and 16 px, as did `v`, `x`, `y`, `z`, `f`, `Z`, `I`, `J`, `U` and some digits at other sizes, so a space
    before a `w` came out a third narrower than any other ("Land itwithout the notes", SharpAstro/pilot#1628). Every
    move now keeps its point's x in a glyph program; ISECT still writes x, as FreeType's does.
    `AGlyphProgram_MovesNoPointAlongX` holds every point of DejaVu Sans's and Noto Sans's letters and digits at 9 to
    24 px to the scaled outline. One small-size baseline changed: the Arial subset's two-tick glyph at 16 px now keeps
    the gap between its ticks, which the x hint had closed.
  * **COLR `PaintComposite` drew wrong colours.** The code had colours on a scale of 0 to 255 against alphas of 0 to 1,
    so every channel that was not zero came out as 255; and the four HSL modes were plain source-over. No test drew a
    composite. It now uses `Compositing`; `ColrRenderer.CompositePixel` is the byte step, with a test. Two glyphs of
    the Noto COLRv1 fixture now hold it on a real font: its paint graphs use `SrcIn` (296 glyphs) and `SoftLight` (262),
    and the laptop and a flag were drawn, looked at and pinned (`ColrTests`).

Tests:
  * `SceneEffectsTests` (50 cases, no browser): every blend mode at chosen colours against values worked out apart from
    the code, and filters on pictures whose pixels are known (an offset to the pixel, a blur that loses no ink and is
    the same on both sides, a blur of 1 as boxes of 2, 2 and 3, linear light against plain values, what is off the
    picture brought onto it, a turned filter, an absurd blur within a memory bound).
  * `SceneRasterizerBrowserTests`: six more documents. Measured against Edge on Windows, mean difference of 255:
    `blend-modes` 0.14, `blend-layers` 0.25, `filter-blur` 0.28 (no pixel more than 8 levels off), `filter-shadow`
    0.15, `filter-colour` 0.25, `filter-edges` 0.05. **`filter-edges` is also the oracle for how `SharpAstro.Svg`
    resolves a filter.** Not yet run on Linux Chrome, where text came out a pixel apart; a blur may too.
  * Mutation-checked, in CI: `tests/mutation/lists/scene-effects.py` was 46 deliberate bugs in the compositing, the
    filters and the rasteriser, one at a time. 42 were caught at once. Three were not, each for want of a test, now
    written: `SourceAlpha` keeping the layer's colour, a blend step with its two pictures changed over, and a turned
    filter losing the layer outside its area. The fourth was not a bug (a filter with no steps let past the first test:
    the steps answer the same) and is off the list, which leaves 45. The six browser documents pass on Chrome on Linux
    as they are: no committed capture was needed, as it was for text.

## 1.21

The text of a vector scene is laid out and drawn.
  * **`SceneText`**: `ToShapes(VectorText, shaper)` lays out one text node of a scene (what `SharpAstro.Svg` 3.39 reads
    `text`, `tspan` and `textPath` into) and gives it back as the outlines of its glyphs, one path a span, with the
    span's paints. `WithTextAsShapes(scene, shaper)` does that for every text in a scene, in groups, masks and pattern
    tiles too, so that what is left needs no font.
  * **The placing is SVG's**: spans follow one another on a line; a character may have a place of its own, a shift
    and a turn; the characters from one absolute place to the next are a chunk, anchored at its start, middle or end;
    letter and word spacing; a length the text is to have, by wider gaps or by stretching; the baseline asked for
    (alphabetic, middle, central, hanging, mathematical, ideographic, the two edges), shifts, superscripts and
    subscripts; text along a path, turned to it, cut off where the path ends; underline, overline and line-through,
    broken where a glyph crosses them; a gradient in the units of the text's box put on the box of the characters'
    cells.
  * **The fonts and the shaping are the caller's.** A `SceneTextShaper` turns a string and a `VectorFont` (family names,
    size, weight, slant, stretch) into glyphs with advances, and nothing here chooses a face. `SceneText.ShaperFor` makes
    a plain shaper from a font lookup (`SceneFontResolver`, asked by character so that it can fall back) or from one
    face: one glyph a character and pair kerning, right for Latin, Greek and Cyrillic labels and not for scripts that
    need joining or reordering. A caller with a real shaper passes that.
  * **`SceneRasterizer`** draws text when it is given a shaper: new `SceneRenderOptions` (`DecodeImage`, `ShapeText`)
    and `Rasterize` / `RasterizeCoverage` overloads that take it. With no shaper text is left out, as a picture nobody
    decodes is: 1.20 refused a scene with a node it did not know, and a text node is no longer one of those.
  * **Source change:** `Rasterize(scene, w, h, matrix, null)` with a literal `null` is now ambiguous between the
    decoder overload and the options overload. Leave the argument out, or say which (`(SceneImageDecoder?)null`).
  * Glyph outlines are drawn, so a colour font's glyphs come out in the text's paint, not their own.
  * Pins: `SharpAstro.Vector` and `SharpAstro.Svg` 3.39.
  * Tests: nineteen documents are drawn here and by headless Chrome or Edge with DejaVu Sans as the page's own web font
    (`SceneTextBrowserTests`): mean difference 0.3 to 1.9 of 255, no pixel outside its neighbourhood. The page is
    captured at four times the size and averaged down, because a browser fits small text to the pixel grid and darkens
    it. Ten things were settled by it (listed in the Codecs repository's `roadmap/svg.md`, "What rung 5 settled"),
    among them where a browser puts the three lines and that it breaks them at descenders. Two things it does are not
    copied: it measures curved paths along coarse chords, and it does not set text along a basic shape or on a path's
    right side. `SceneTextTests` holds the layout in numbers worked out from the font's own tables, with no browser.
  * The browser's capture is committed (`Baselines/svg-text-chromium-windows.png`), so those nineteen comparisons run
    everywhere with nothing installed; on Windows with a browser a further test holds the committed picture to a live
    capture. Windows only, because Chrome is not the same on every platform: on the Ubuntu runner four of the nineteen
    documents come out a pixel apart (baselines other than alphabetic, thin lines under small text), from how the font's
    ascent, descent and x-height are rounded there.
  * Mutation-checked, in CI on demand (`.github/workflows/mutation.yml`, the label `mutation` on a pull request):
    `tests/mutation/lists/scene-text.py` is 43 deliberate bugs in the layout, one at a time. 42 were caught at once; the
    one that was not (a `y` moving a character that is set along a path) needed a scene the reader never makes, and has
    a test now.

## 1.20

The glyphs of an OpenType 'SVG ' table are drawn.
  * **`SvgTable`** (`OpenTypeFont.Svg`, `HasSvgGlyphs`): which glyphs have an SVG description and where each one's
    document lies, plain or gzip. Several records may share a document. Every offset and length is checked against the
    table, and a record whose document is not in it is dropped. Parsed on first use.
  * **`SvgGlyphRenderer`**: `TryReadScene` gives the glyph as a `VectorScene` in font units (y down, the origin on the
    baseline: the specification's coordinates), `TryRender` draws it with `SceneRasterizer` into a `ColorBitmap` placed
    like every other glyph bitmap. Both take the text colour, which is what `currentColor` is in a glyph, and the index of
    a 'CPAL' palette, whose entries a glyph reads as `var(--color0)` and on, each with its alpha. `TryRender` also takes
    a decoder for pictures embedded in a glyph (PNG is read without one).
  * **`OpenTypeFont.RenderColor`** tries COLR, then SVG, then bitmap strikes. Nothing changes for a font that has COLR:
    it stays first. A glyph whose SVG document is unreadable, or holds no element for it, is not a colour glyph, and
    the caller draws its outline as before.
  * The document is read by `SharpAstro.Svg`, which this package now references (it referenced the scene model only).
    The reader is asked for one element of a document, the em square as the viewport, the colour and the palette, all
    through general options; nothing about fonts was added to it.
  * A glyph that claims to be enormous is drawn no further than three ems from its origin, and a document over the
    reader's limits is no glyph, not an exception.
  * **Cost:** a document is read again for every glyph drawn from it, and one document may describe many glyphs. Keep
    what you render, as a glyph atlas does. Measured with a stopwatch over 2,000 runs (arm64, not a benchmark): about
    20 us to read a glyph of a few shapes, 100 to 140 us to read it and draw it at 64 pixels.
  * Pins: `SharpAstro.Vector` and `SharpAstro.Svg` 3.38.
  * Tests: a font is built in memory (DejaVu Sans with a table and a palette written in the tests, eighteen cases).
    Fifteen are held against **Firefox** drawing that font (the capture is committed, and checked against a live Firefox
    where there is one); all eighteen, in two text colours and two palettes, against headless **Chrome or Edge** drawing
    the document the specification says a glyph's picture is, since they do not draw SVG glyphs themselves. Firefox 160
    was measured to have no palette, a black `currentColor` and no strokes in a glyph, and to let a nested glyph inherit
    from the groups around it; in each of these the specification is followed here.

## 1.19

`SceneRasterizer` draws what `SharpAstro.Svg` 3.37 added to the scene: clips, masks, images and patterns.
  * **Clips and masks.** A `VectorGroup` is cut to its `Clip` and multiplied by its `Mask` before it is blended. 1.18
    drew such a group as if it had neither. A clip is coverage: each outline is rasterised like a fill and the
    outlines of one clip are added up and cut off at 1, which is exact where they lie side by side or one inside
    another.
  * **Images.** A `VectorImage` is decoded once a call, fitted into its box (stretch, meet or slice, with its
    alignment) and sampled between its four nearest pixels. An embedded PNG is decoded here; for anything else pass a
    `SceneImageDecoder` to the new `Rasterize` / `RasterizeCoverage` overloads (it can fall back to
    `SceneRasterizer.DecodePng`). A picture nobody decodes is not drawn. **Nothing is fetched.**
    `SceneRasterizer.DecodeWith(ImageFileDecoder)` makes that decoder from a file decoder in the shape of
    `ImageCodecs.TryDecode`, so a caller with the `SharpAstro.Codecs` facade passes the method as it is and gets every
    format the facade reads; what it declines still goes to `DecodePng`. This package does not reference the facade.
  * **Patterns.** A `PatternPaint`'s tile is drawn once into pixels at the size it has on the canvas (at most 1,024 a
    side) and repeated, on fills and strokes, with patterns inside patterns.
  * 1.18 refused a scene with an image or a pattern (`NotSupportedException`). It still refuses a node or a paint it
    does not know.
  * Pins: `SharpAstro.Vector` and `SharpAstro.Svg` 3.37.
  * Tests: the nine rung 3 documents of the reader's own browser oracle are drawn by this rasteriser and held against
    headless Chrome or Edge; every one matched on its first run. Tests that need no browser pin the arithmetic.

## 1.18

`SceneRasterizer` draws a vector scene, which is how an SVG document reaches pixels. Two bugs it exposed are fixed.
  * **New: `SharpAstro.Fonts.Scenes.SceneRasterizer`** draws a `SharpAstro.VectorGraphics.VectorScene` (what `SharpAstro.Svg`
    reads SVG into, in the new dependency `SharpAstro.Vector`) to an RGBA `ColorBitmap`, or to coverage alone for a
    single-colour mark: fills under either rule, strokes with caps, joins, miter limit and dashes, linear and two-circle
    radial gradients, and groups faded as one layer. It is not a second rasteriser: coverage is `SmoothRasterizer`'s (through a
    new device-space entry that takes either fill rule and flattens curves to 0.05 px), strokes are `OutlineStroker`'s, and
    gradients are projected by the functions COLR uses. Held against a headless browser on ten documents, strokes included
    (`SceneRasterizerBrowserTests`, skipped where there is no Chrome or Edge), and against areas worked out by hand.
    This library takes the scene model only; the SVG reader is a test dependency.
    Measured (`SceneRasterizerBenchmarks`, `--job short`, arm64): an outline icon's coverage in 29 us at 20 px and 157 us at
    64 px (28 KB and 114 KB allocated), a colour drawing with two gradients in 1.4 ms at 256 px, 1,000 filled curves in 31 ms
    at 512 px. A call allocates its canvas, so it is for once a size, not once a frame.
  * **Fixed: `OutlineStroker` drew round caps and every join INTO the stroke.** A round cap bulged inward and was cut out of
    the line's end, and the inside of every corner was cut short, in either orientation. It had only ever stroked SHX pen
    fonts, thin enough to hide it, and had no test on its geometry. It now emits the stroke as a union of convex pieces (a
    rectangle a segment, a piece a corner, a piece an open end), all wound the same way, which has no inside-of-corner case
    to get wrong; arcs are cut to 0.05 units, where they were 24 pieces a turn. **SHX glyphs change slightly**: their round
    caps and joins are now drawn. A subpath that goes nowhere now shows its cap (a dot, or a square).
  * **Fixed: a COLR radial gradient whose circles do not share a centre was mirrored.** `ProjectRadialGradient` had the sign
    of one term wrong, which is nothing when the centres coincide (every plain radial gradient) and puts the focal point on
    the opposite side when they do not. Found by holding an SVG focal gradient against a browser.

## 1.17

Three CFF fixes that together decide whether an embedded Type1C subset draws the right glyphs at all.
  * The Type 2 two-byte operators are drawn instead of skipped. `flex`, `hflex`, `hflex1` and `flex1` (Adobe TN #5177
    §4.1) are two curves that move the pen; skipped as "vanishingly rare", which they are not in any CFF converted
    from Type 1, they drew the rest of the glyph displaced by their travel: a Manning book's NewBaskerville subsets
    drew their capitals and half their lowercase as smears. The arithmetic, logic, stack and transient-array
    operators (§4.3-4.4) now leave their results on the stack, where they cleared it. `random` returns a fixed 0.5,
    so a glyph draws the same every time.
  * Accented composites draw. A Type 2 `endchar` with four operands (`adx ady bchar achar`, Appendix C) is the Type 1
    `seac`: the base glyph and the accent, named by StandardEncoding codes, the accent moved by (adx, ady). The
    operands were dropped, so a German subset's ä, ö and ü drew nothing. The Type 1 interpreter's own `seac` named
    letters only, so every accent was `.notdef`; both now share one complete StandardEncoding table, and the Type 1
    accent is placed at `adx - asb` as the spec and FreeType place it.
  * New `CffTable.GidForCode`: the glyph a name-keyed CFF's built-in encoding (Top DICT `Encoding`: StandardEncoding
    by default, or a custom format 0 or 1 with supplements) gives a one-byte code. `OpenTypeFont.GetGlyphId` asks it
    for a bare CFF under `GlyphMapHint.EmbeddedSubset` before taking the code as the glyph index. A PDF symbolic font
    with no `/Encoding` selects through it (ISO 32000 §9.6.5); a TeX math subset's codes are not indices, and a
    homework sheet drew `bardbl` for every bullet and nothing for `(`, `=` or `∈`.
  * Outlines and glyph choices change for the fonts affected, so a consumer that caches rendered glyphs should
    invalidate them.

## 1.16

An 'OTTO' face with no 'head' or 'maxp' loads, with both derived from its CFF.
  * PDF producers embed a simple font's `/FontFile3 /OpenType` program as a wrapper holding only 'CFF ' and 'cmap'.
    `OpenTypeFont.Load` threw `Missing required 'head' table.` for it, so a reader sent every glyph to a substitute
    face: on a Toronto visitors' map all 33 such subsets drew as unrelated characters.
  * The CFF already says what those tables would (units per em, bounding box, glyph count), exactly as for a bare
    CFF program; the wrapper's own 'cmap', 'hhea' and 'hmtx' are kept when present.
  * A TrueType face missing either table is still refused: its outlines cannot be read without them.

## 1.15

A font with no outlines renders an empty glyph instead of throwing, and CBDT glyphs stored as sub-byte PNGs decode.
  * New `OpenTypeFont.HasOutlines`: whether the font has 'glyf' or 'CFF '. A bitmap-only colour font (Noto Color Emoji
    is CBDT and nothing else) has none.
  * `RenderGlyph`, `RenderGlyphHinted`, `RenderSdf` and `RenderMtsdf` return their empty bitmap for such a font. They threw
    `NotSupportedException` from `DrawGlyph`, so a caller that fell back to the outline for a glyph whose bitmap it
    could not use lost the whole frame (pilot's GUI on Linux, 2026-10-25). `DrawGlyph` itself still throws.
  * The `SharpAstro.Png` floor moves from 3.17 to 3.23, which decodes 1-, 2- and 4-bit indexed PNGs
    (SharpAstro/Codecs#44). Noto Color Emoji's U+1F6D1 is one, and it now renders in colour.

## 1.14

A CBDT colour glyph is decoded through SharpAstro.Png 3.17's `PngImageDecoder.TryDecodeRgba8`
(SharpAstro/Codecs#32).
  * An RGBA8 glyph bitmap (what CBDT fonts carry) is no longer copied once more after decoding:
    the decoded samples are already RGBA8 and are used as they are.
  * A glyph the decoder rejects is skipped as before, now through a false return instead of a
    caught exception.
  * The `SharpAstro.Png` floor moves from 3.14 to 3.17.

## 1.13

A CFF or Type 1 glyph with a counter (a, e, o, d, ...) no longer draws thinner than its
outline from its MTSDF.
  * The generator's overlapping-contour combiner (msdfgen's) tells a glyph's outer outline
    from its counters by each contour's winding, and it read them as TrueType's: outer
    contours clockwise. CFF and Type 1 wind them the other way, so every texel OUTSIDE such a
    glyph measured its distance to the counter, across the stroke, instead of to the nearest
    edge. The field fell from the edge straight to 0 where it should ramp down over four
    texels, and the polarity pass that flipped the finished field could only correct its
    sign, not which contour it had measured.
  * On screen every outer edge of those glyphs sat about half a texel inside the outline.
    Stems survived that; a hairline one texel thick did not. The top of a Times 'a' in an
    arXiv paper read 149 beside 0 where it should read 149 beside 117, and drew with a gap
    at reading size. A glyph with one contour (n, l, v) was never affected, nor was any
    TrueType glyph.
  * The shape is now reoriented to TrueType's winding before edge colouring, which is what
    msdf-atlas-gen does: a point well outside the glyph must measure outside to its nearest
    edge, and when it measures inside every contour is reversed. The polarity pass stays as
    a safety net that should no longer fire.
  * The test checks the geometry rather than a second rasterizer: the true-distance channel
    of a distance field cannot change faster than the point moves, so neighbouring texels
    may differ by one texel of distance. SourceSans3 (CFF) and cmr10 (Type 1) broke that by
    156-159 levels against an allowed 33; DejaVu Sans (TrueType) held it throughout.
  * Anything that caches these fields must re-rasterize them, or it keeps serving the thin
    ones.

## 1.12

A hint program that calls itself is abandoned instead of taking the process down.
  * TrueType's CALL and LOOPCALL run a function body by recursing the interpreter's own
    `Execute`, and nothing bounded the nesting. A font may define a function that calls
    itself, and one in the wild does -- a face embedded in a PDF recursed about 600 frames
    deep and exhausted the machine stack.
  * That is worse than the instruction budget's runaway loop, which this already caught. A
    .NET stack overflow is NOT a catchable exception: the process dies with no exception,
    no stack trace beyond a repeat count, and no chance for the caller to fall back. No
    amount of defensive catching outside this library helps, so the bound has to be here.
  * CALL nesting is now capped at 128 frames, and exceeding it throws the same abort this
    library already uses for a non-terminating program -- so the glyph falls back to its
    unhinted outline, or the whole face does when it happens in `fpgm` or `prep`. That is
    FreeType's behaviour too: it bounds its own call stack and raises `Stack_Overflow`,
    abandoning the glyph program. 128 separates the two cases cleanly, since well-behaved
    fonts nest a handful deep. LOOPCALL costs one frame for the whole loop rather than one
    per iteration, its iterations being sequential.
  * The test for it cannot fail in the ordinary way: without the cap the test host dies
    outright, so a process that vanishes IS the failure signal. The three well-behaved
    faces still hint, which is what rules out a cap set too low.

## 1.11

Embedded PDF subsets carrying ONLY a Mac Roman (1,0) cmap now
select glyphs through it instead of guessing.
  * GlyphMapHint.EmbeddedSubset skipped the (1,0) subtable outright. The skip was added for
    Tahoma/ISOCPEUR-style subsets, where (1,0) only duplicates the (3,0) symbol cmap that
    already answers first -- but macOS Quartz writes simple-TrueType subsets whose ONLY
    subtable is (1,0), and there the skip left nothing except the direct-GID fallback:
    the char code used as a glyph index. Korean body text came out as unrelated glyphs in
    codepoint-sorted order (the subset's own glyph order, which is what made it look like
    plausible-but-wrong Hangul), while the same file's Latin and punctuation subsets -- 2
    to 20 glyphs against char codes like 44 and 52 -- indexed past the end of the glyph
    array and rendered as nothing at all, so commas, periods and page numbers vanished.
  * (1,0) now ranks last among the real subtables and ahead of the guess. Measured against
    the bundled subsets, that changes the answer for zero char codes in XXTIIT+Arial,
    Tahoma and ISOCPEUR: their (3,0) table answers first for every code it covers.
Behaviour change is confined to lookups that previously reached the direct-GID fallback --
i.e. only where the answer was already a guess.

## 1.10

Hinting and RTL mark-attachment fixes, plus one additive API.
  * THREE compounding TrueType interpreter defects, each masking the next. Zone's
    constructor never set PointCount, so the twilight zone -- which nothing else ever
    sizes, unlike the glyph zone -- reported 0 points forever and every twilight
    operation was a silent no-op. ExecAlignRp's out-of-range-rp0 guard returned WITHOUT
    popping its operands; fonts drive ALIGNRP from a LOOPCALL'd helper, so the surplus
    accumulated until the enclosing "call until the stack drains" loop could never reach
    its exit depth, which is what hung 'g' and 'x' outright. And 'cvt ' was read as
    ushort when FWORD is SIGNED int16, turning 26 of NotoSans-Regular's 150 control
    values into huge positives -- hidden entirely by the dead twilight zone, and invisible
    in DejaVuSans, which has no negative entries at all. Fixing any one alone made things
    WORSE (24 and 139 newly malformed glyphs respectively); all three give 0 of 1580
    glyph-size pairs out of proportion, down from 139 with the worst 80x too tall. Also
    fixed alongside: the FDEF/IDEF skip scanned raw bytes for ENDF (0x2D = 45, a perfectly
    ordinary push operand) instead of stepping whole instructions.
  * GPOS mark-attachment offsets propagate the RTL way in RTL runs. Only HarfBuzz's
    forward branch was implemented and it was applied in both directions, so every
    attached mark in Arabic sat exactly one base-glyph advance from where it belongs.
  * Additive API: NameId.License / NameId.LicenseUrl (name IDs 13/14) and the matching
    NameTable.License / .LicenseUrl. The parser already retained every name ID; this
    names what was already reachable, so a caller can read a face's own licensing terms.
Behaviour changes for any TrueType face whose hint programs touch the twilight zone or a
negative control value, and for RTL text with marks -- in every case from wrong to right.

## 1.8

PDF subset fonts that used to be rejected outright now load,
and glyphs can be selected by PostScript name. Two independent fixes, both driven by
real PDF-embedded subsets:
  * cmap parsing is tolerant. A subsetter that overstates a subtable's length (Canon's
    2008-era Distiller declares its (3,1) format-4 six bytes past the physical table)
    used to throw, and one bad subtable rejected the entire font -- every glyph in it
    fell back to a system face, or to nothing at all for a symbol font with no system
    equivalent. Format 4 now clamps glyphIdArray to the physical table, and each format
    parser validates its declared counts up front (TryParse, no exceptions as control
    flow) so a malformed subtable is dropped while the rest of the font stands. The
    count checks double as allocation guards for the uint32-counted formats 12 and 14.
  * OpenTypeFont.GetGlyphIdByName resolves a PostScript glyph name through the CFF
    charset (391 standard strings + the font's String INDEX, which was parsed and then
    discarded). This is the lookup a PDF simple font's /Encoding designates -- char code
    to glyph name to glyph -- and for a bare name-keyed CFF carrying no Encoding operator
    it is the only route that exists. Name-keyed fonts now parse their charset too, not
    just CID-keyed ones; a predefined charset keeps SID == GID. CID-keyed fonts and
    TrueType outlines return 0 (no name authority) so callers fall back to cmap lookups.
Purely additive; no existing behaviour changes for a well-formed font.

## 1.7

Faces can now report who they are. OpenTypeFont.Name
and .Os2 parse the 'name' / 'OS/2' tables lazily (rendering never reads
them), IsSymbolEncoded flags the legacy (3,0)-cmap fonts, and FontFaceReader
lists a file's faces — family, subfamily, PostScript name, weight, style,
and the collection index needed to reach any face past the first in a .ttc —
by seeking to those two tables instead of loading the font. Purely additive.

## 1.4

'cmap' table is now optional. PDF Identity-H subset
fonts routinely strip the cmap (CID maps directly to GID; Unicode lookup
lives in the PDF's /ToUnicode CMap instead) and previously failed to load
with "Missing required 'cmap' table". OpenTypeFont.Cmap is now nullable;
GetGlyphId handles the null case for CharCodeIsGID / EmbeddedSubset hints.
Source-compatible for callers that always go through GetGlyphId — direct
readers of the Cmap property must accommodate nullability.
The NUMBER is deliberately not here any more: it lives in the repo-root
Directory.Build.props (VersionMajorMinor) and the build job reads it back, so it
cannot drift from what the two packages declare. Add the release note above when
you bump it there. (The notes stay in this file because several contain a double
hyphen, which is illegal inside an XML comment.)
Within 1.7, no X.Y bump and NO value change: that props file now STATES
AssemblyVersion = $(VersionMajorMinor).0.0 rather than leaving it to the SDK
default. The default resolved to the same 1.7.0.0, so both packages ship
identically -- the point is that a default is fragile. The moment any csproj here
sets its own AssemblyVersion it wins silently, and CI stamps -p:Version and
-p:FileVersion but never -p:AssemblyVersion, so nothing would correct it. That is
how DIR.Lib shipped 6.4.0.0 for two majors and SdlVulkan.Renderer shipped
6.11.0.0. All seven sibling repos now state the rule once, in the props file.
