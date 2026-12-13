# SharpAstro.Fonts.Shaping

OpenType text shaping in pure managed C#: it turns a run of text into the glyphs a font wants drawn, applying the
font's GSUB substitutions (ligatures, contextual forms, Arabic joining) and GPOS positioning (kerning, mark
placement), with no HarfBuzz or other native library. It works over fonts loaded by
[SharpAstro.Fonts](https://www.nuget.org/packages/SharpAstro.Fonts) and is AOT compatible. The scope is the OpenType
layout core, ligatures, kerning, marks and Arabic; the Indic and Universal Shaping Engine scripts are not covered.

```bash
dotnet add package SharpAstro.Fonts.Shaping
```

## Usage

```csharp
using SharpAstro.Fonts;
using SharpAstro.Fonts.IO;
using SharpAstro.Fonts.Shaping;

var font = ShapingFont.Create(OpenTypeFont.LoadFromFile("DejaVuSans.ttf"));
var buffer = new ShapeBuffer { Direction = ShapeDirection.LeftToRight };
buffer.AddText("office");
Shaper.Shape(font, buffer, Tag.Parse("latn"));

for (var i = 0; i < buffer.Length; i++)
{
    Console.WriteLine($"glyph {buffer.GlyphIds[i]}, cluster {buffer.Clusters[i]}, advance delta {buffer.XAdvanceDeltas[i]}");
}
```

With DejaVu Sans that prints four glyphs for six letters: `ffi` is one ligature, and its cluster says which
characters it came from. Positions come back in font units (`XAdvanceDeltas`, `XOffsets`, `YOffsets`).

`Shaper.Shape` shapes one run of one script in one direction. For mixed text, `BidiScriptItemizer.Itemize` applies
the Unicode bidi algorithm and splits a paragraph into `ScriptRun`s in visual order, each with its script and
direction, to shape one after another (`ScriptItemizer.Itemize` splits by script alone, without reordering). Reuse the `ShapeBuffer` across runs: steady-state shaping allocates nothing, and
each font caches its shape plans.

More on the fonts themselves, the formats and the rasterizer in the
[Fonts.Lib repository](https://github.com/SharpAstro/Fonts.Lib).
