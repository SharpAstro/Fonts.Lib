# CLAUDE.md

## Cross-platform

This library targets `net10.0` and must work optimally on **all** platforms
.NET supports: x64 (Windows, Linux, macOS), ARM64 (Windows on ARM, Apple
Silicon, Linux ARM64). Do not use platform-specific intrinsics
(`Sse2`, `AdvSimd`) directly — use the portable `Vector<T>` or
`Vector128/256/512` with `IsHardwareAccelerated` guards.

## Build & test

```bash
dotnet build -c Release
dotnet test -c Release                              # whole solution (core + shaping)
dotnet test tests/SharpAstro.Fonts.Tests -c Release # just the core suite (fast iteration)
```

## One colour type, one path sink (2.0)

`Rgba32` is `SharpAstro.VectorGraphics.Rgba32`, from the `SharpAstro.Vector` package; this repository had its own of
the same shape until 2.0. `src/SharpAstro.Fonts/GlobalUsings.cs` and the test project's `GlobalUsings.cs` alias the
name, because importing the whole namespace clashes with `SharpAstro.Fonts.Tables.Colr.GradientExtend`. Do not add a
colour type here. `IGlyphSink` is `IPathSink` under its old name (an empty interface deriving from it): add commands to
neither.

## Font files on disk: mapped, and one face each (3.7)

`OpenTypeFont.LoadShared` (and `LoadSharedById`, which `ManagedFontRasterizer` draws every path through) is one face per
file and face index in the process. The rules, in `SharedFontFaces` and `IO/MappedFontFile`:

- **A mapping is never unmapped**: no finalizer, no `Dispose` that lets the view go. The parsers work on spans, which do
  not keep their `MemoryManager` alive, so nothing can know the last one is gone, and reading an unmapped page ends the
  process with nothing to catch.
- **The length is the file's**, not the view's capacity, which is rounded up to a whole page.
- **A file is read, not mapped**, where mapping is not supported or fails, when it is empty, and on a UNC path or a
  network or removable drive: a page that cannot be fetched there ends the process. The drive is the one the links lead
  to (`IO/LinkedPath` follows a linked folder as much as a linked file), and it is what .NET reports: a USB hard disk on
  Windows, or an ext4 or exFAT USB drive on Linux, counts as fixed, so pulling one is not guarded against. A file whose
  links cannot be followed (a volume mounted into a folder on Windows) is read too, and still shared, by its own path.
- **Mappings are held strongly, faces weakly.** A file is keyed by its full path with links followed, length and last write time, so a replaced
  file is a new face and the old one keeps drawing.
- **`LoadFromFile` and `LoadAllFromFile` keep reading the file and closing it**, for a file an app wants to rewrite.

## Blend modes and filters of a scene (2.0)

- **`Compositing` is the one place a pixel is put on another**: the scene rasteriser's blended groups, a filter's
  composite, merge and blend steps, and COLR's `PaintComposite` all call it. Colours in and out are premultiplied,
  0 to 1. COLR's surfaces hold bytes that are NOT premultiplied; `ColrRenderer.CompositePixel` converts, and the bug it
  replaced was exactly a mix of the two scales.
- **A filter is worked out in a buffer of its own** (`SceneRasterizer.Canvas.Filtered`, `SceneFilters.Apply`): along
  the filter's axes, wider than its area by `SceneFilters.Reach`. The layer is NOT cut to the filter's area before it
  is filtered, only each step's result is (`KeepTo`): measured in a browser, and `NothingIsDrawnOutsideTheFiltersArea_...`
  holds it. On the pixel grid the result is copied; turned, skewed, mirrored or made coarser, it is resampled.
- **The blur is the browser's, not the textbook's**: three boxes from a box width of 2 (`BoxWidth`), the Gaussian only
  below. `ABlurOfOne_IsThreeBoxes_AsABrowsersIs` pins the levels.
- **`SceneRasterizerBrowserTests`' `filter-*` documents are the oracle for the READER's filter rules too** (Codecs has
  no pictures to filter). Every edge in them is on a whole pixel on purpose.

## A colour bitmap is straight alpha (3.3)

`ColorBitmap` and a coloured `RgbaGlyphBitmap` hold a pixel's colour and its coverage, never the two multiplied; the
drawing side multiplies. What puts one layer on another divides by the resulting alpha (`ColorBitmap.BlendOver`, the one
place for COLR), and what mixes neighbouring pixels weights them by their alpha (`CbdtRenderer.ResampleBilinear`,
`SceneRasterizer`'s `Texel`): an empty pixel's colour means nothing. Held by `ColrTests`'
`..._ABitmapPutOnWhite_IsItsLayersPutOnWhite` and `CbdtTests`' `..._KeepsItsColourToTheEdge`.

## A distance field's bytes are held to the generator before it (3.10)

`MtsdfSameBytesTests` compares every MTSDF picture with `tests/SharpAstro.Fonts.Tests/Reference/LegacyMsdf`, a frozen
copy of the generator that asks every edge at every texel. A baked `.sdfg` stays valid only while the two agree, so do
not edit the copy and do not loosen the test. What the faster generator does is safe for these reasons:

- **An edge is left unsolved only when it cannot change anything** (`MultiDistanceSampler.AddEdge`): its box is strictly
  farther than what every channel it colours already has. An equal distance is still asked, because the Dot tiebreak and
  then the edge's place in the contour settle it. Its endpoint perpendiculars are still offered.
- **A texel starts from the last one's distances plus one step** (`ChannelReach`), which a distance cannot outgrow.
  It is a hint, not a proof: a channel that ends up farther than it was given (`MissedReach`)
  has the contour sampled again without one.
- **A curve's fixed terms are worked out once**, at its first distance, grouped as the solve grouped them: `(3 * t) * ab` and
  `t * (3 * ab)` can differ in the last bit.

Measure a change with `--mtsdf` (`MtsdfDiagnostic`: CPU time of this generator and the frozen one, and the glyphs
whose bytes differ, which must be 0), and run it with a count of some hundreds before a release. Asking the last
texel's nearest edges first was tried and dropped: the reach already does that work (1 point fewer edges solved, no
CPU time).

## A tinted glyph is judged by every emoji, not by one, nor by their average (3.4, 3.5)

`GlyphTint` places each pixel of a colour glyph between two colours by how bright it is within the glyph, inside three limits
(`DarkShare` at `DarkFrom`, `LeastRange`, `BrightShare` at `BrightFrom`; the why is in its remarks). A change to it is measured over
all emoji of the COLR and the CBDT fixture, in both night tints in use, on black (`EveryEmojiIsSeenOnBlackAtNight`) and on the
lightest ground an icon rests on (`EveryEmojiKeepsItsOutlineOnALitRowAtNight`), **and glyph by glyph against the version before**: 3.4
was better by every average, while a house lost its roof and a target its outer ring. It is looked at too: dark glyphs with a highlight
(battery, drop of water), glyphs of a few shades (sun, snowflake), pictures on a dark tile (Milky Way), light tiles with a white symbol
(🔄) and light glyphs with a darker outline (house, target, fire) pull it in different directions.
So does a change to the pixels it reads: 3.3 corrected the soft edges and by that took the sun its rays at night.

## A font is read as if it meant harm (3.11)

Fonts come out of documents and web pages. Whatever follows a number in the file can be led in a circle, and a .NET
stack overflow ends the process without an exception, so:

- **A walk from one part of a font into another takes its limits from `NestingLimits`**: one on the depth, and one on
  how much it goes through, because thirty levels that each lead on twice have no end either. Composite glyphs
  (`GlyphParts`), glyph programs of both types, colour glyphs (`PaintWalk`) and shape files do; a new kind does too.
- **The limits come from a survey, not from a guess.** The first one for colour glyphs, 4,096 paints, would have cut off
  an emoji of 6,665. Go through the fonts of a machine before one is lowered.
- **A count of 32 bits is read with `BigEndianReader.ReadCount32`** (or held by `ThrowIfPastTheEnd` where its records
  are elsewhere), before an array of that length is made.
- What is refused is refused as damage, with an `InvalidDataException`: callers draw nothing for that glyph.

Held by `NestingLimitTests` and `StatedCountTests` from both sides of each limit, and by the list `nesting.py`.

## An outline stands at its left side bearing (3.11)

`OpenTypeFont.LoadGlyphOutline` is the way to a TrueType outline from outside `GlyfTable`, and it moves the outline so that
its left edge (xMin in the glyph's own header) is at the bearing 'hmtx' states. FreeType does the same, whatever bit 1
of head's flags says. So `GlyfTable.LoadGlyph` is for what puts a glyph together, never for what draws one. Held by
`SideBearingTests` and the list `side-bearings.py`.

- **For a composite it is the bearing of the part flagged USE_MY_METRICS** (the last such, and of that one the same again;
  `GlyfTable.PlacedBy`). The parts of a composite are not moved inside it.
- An outline that already stands there is handed on as it is: nothing is copied for it.

## A turned part of a composite glyph (3.12)

The four numbers of a part are in the file as xscale, scale01, scale10, yscale, and `x' = xscale * x + scale10 * y`, `y' = scale01 * x + yscale * y`:
the second one is what x gives to y. None of the test fonts has a turned part, so `TurnedPartTests` makes them by hand (list `turned-parts.py`). To check a
change on real fonts, hold the points of each composite against the box in its own header; a few fonts state wrong boxes, and there FreeType has the
last word.

## A font's matrix, and tables with a wrong number (3.13)

- **`GlyphMatrix` is the one place a font's matrix is applied**, in `Type1Font.DrawGlyph` and `CffTable.DrawGlyph`, once, outside an accented letter's
  parts. An outline leaves both in units of which `UnitsPerEm` make an em, so nobody behind them may ask for the matrix again. It is null for a
  font that only scales, and nothing is put between the glyph's program and its sink.
- **In a CID-keyed CFF a glyph goes through the matrix of its part and then through that of the font**, where both state one; nearly all write a thousandth in the
  one and `[1 0 0 1 0 0]` in the other. In an OpenType font 'head' says how large an em is, and a matrix of the whole CFF only leans it, as in FreeType.
- **One odd number in a table is no reason to do without the font.** What FreeType makes of it is what is done here ('hmtx' and 'vmtx' in `LongMetrics`, 'loca' in
  `LocaTable` and `GlyfTable.BytesOf`). Before another such case is let through, look at what FreeType does with the same file: a font that is refused
  is replaced by another one, and one that is read wrongly is not.
- **A `GlyphIdentity` with a `Gid` of 0 and no name is a miss.** Glyph 0 itself, asked for by its number, has its name, `.notdef`.

Held by `FontMatrixTests` and `OddTableTests`, whose fonts are written by hand (`SyntheticType1`, `SyntheticCff`), and by the list `odd-programs.py`.

## Mutation checks run in CI, on demand

`tests/mutation/lists/*.py` are deliberate bugs, one at a time, for the `Mutation check` workflow
(`.github/workflows/mutation.yml`): started from the Actions tab or by the label `mutation` on a pull request, never
part of CI/CD. The runner is `tests/mutation/mutate.py` in the Codecs repository, which the workflow clones beside this
one (branch: the workflow's input, else `tests/mutation/siblings`, else its default). Every bug is a build and a test
run: never run a whole list on a working machine. A bug that says NOT APPLIED needs its entry updated.

## Versioning

`<VersionMajorMinor>` in the repo-root `Directory.Build.props` (not `src/`, unlike the other siblings)
is the one place the `X.Y` is written; CI reads it back and appends the run number. The matching release note goes in [CHANGELOG.md](CHANGELOG.md) at the
repo root, in the same commit — newest first, one `## Major.Minor` section each. (The notes used to
live in a comment block in `.github/workflows/dotnet.yml`; nothing ever read them there, and they had
grown to 90 of that file's 150 lines.)

## Benchmarks

```bash
# Quick iteration (seconds per benchmark):
dotnet run --project benchmarks/SharpAstro.Fonts.Benchmarks -c Release -- --filter '*ClassName*' --job short

# Full statistical run (minutes):
dotnet run --project benchmarks/SharpAstro.Fonts.Benchmarks -c Release -- --filter '*'
```

## Coding patterns

### Immutable data types — use `ImmutableArray<T>`, not `internal T[]` accessors

When a type is documented as immutable and thread-safe (e.g. `Outline`),
store backing data as `ImmutableArray<T>` rather than `T[]`. This gives
compile-time immutability guarantees without runtime overhead:

- **Construction:** use `ImmutableCollectionsMarshal.AsImmutableArray(array)`
  for zero-copy wrapping of a freshly-built `T[]` (caller gives up ownership).
- **Span access:** `immutableArray.AsSpan()` is JIT-inlined to identical
  codegen as raw `T[]` — the `ReadOnlySpan<T>` constructor is `[Intrinsic]`.
- **Sharing:** expose `public ImmutableArray<T> FooImmutable => _foo;`
  properties for zero-copy sharing between instances.
- **Interop with `T[]` APIs:** use `ImmutableCollectionsMarshal.AsArray()`
  to unwrap (zero-copy). Only do this when the consumer provably never
  mutates the array.

Do **not** use `internal T[] FooArray` accessors to expose backing arrays —
that relies on convention instead of the type system.

### Allocation-sensitive hot paths — use `ArrayPool<T>`

For scratch buffers in per-glyph pipelines (variation, hinting, rasterizer):

- Rent from `ArrayPool<T>.Shared.Rent(size)` in a `try` block.
- Return in the matching `finally` block.
- Always `Array.Clear(rented, 0, usedLength)` before use — rented arrays
  may contain stale data.
- Do not pool output arrays that escape the method (e.g. the `short[]`
  arrays that become part of a new `Outline`).

### SIMD — use `Vector<T>` for portable auto-scaling

Use `Vector<float>` / `Vector<int>` from `System.Numerics` for SIMD hot
paths. It auto-sizes to the best available width at runtime:

- **128-bit** on ARM64 (AdvSIMD) and x64 without AVX2
- **256-bit** on x64 with AVX2
- **512-bit** on x64 with AVX-512

Pattern:

- Guard with `Vector.IsHardwareAccelerated`.
- Use `Vector<T>.Count` for the lane count (not hardcoded).
- Main loop: `for (; i + Vector<float>.Count <= n; i += Vector<float>.Count)`.
- Scalar tail: `for (; i < n; i++)`.

Do **not** hardcode `Vector128<float>` — that leaves performance on the
table on AVX2/AVX-512 machines. Do **not** use platform-specific types
like `Sse2` or `AdvSimd` — `Vector<T>` handles the dispatch.
