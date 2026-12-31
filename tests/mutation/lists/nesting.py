# Deliberate bugs for tests/mutation/mutate.py (in the Codecs repository), one at a time.
# The limits on what a font names inside itself (NestingLimits): composite glyphs, subroutines, colour glyphs, shape
# files; the counts a font states beyond its own size; and the glyph a code stands for where no codepoint is known.
# An entry: (what the bug is, the file, which tests must see it, the text to find exactly once, what to put there).
# A bug that takes a limit away altogether is not here: it overflows the stack, which ends the test host, and that looks
# like a run that broke. The tests hold each limit from both sides instead, so one step off is seen.
# When the code under a bug changes, the run says NOT APPLIED and fails: update the entry, do not delete it.
FONTS_FILTER = 'FullyQualifiedName~NestingLimitTests|FullyQualifiedName~StatedCountTests|FullyQualifiedName~CmapHintOrderTests'
G = 'src/SharpAstro.Fonts/Outlines/GlyphParts.cs'
T = 'src/SharpAstro.Fonts/Tables/Glyf/GlyfTable.cs'
F = 'src/SharpAstro.Fonts/Type1/Type1Font.cs'
A = 'src/SharpAstro.Fonts/Outlines/Type1CharstringInterpreter.cs'
B = 'src/SharpAstro.Fonts/Outlines/Type2CharstringInterpreter.cs'
W = 'src/SharpAstro.Fonts/Color/PaintWalk.cs'
R = 'src/SharpAstro.Fonts/Color/ColrRenderer.cs'
S = 'src/SharpAstro.Fonts/Color/ColrSvgWriter.cs'
X = 'src/SharpAstro.Fonts/Shx/ShxShapeInterpreter.cs'
C = 'src/SharpAstro.Fonts/Tables/Cmap/CmapTable.cs'
E = 'src/SharpAstro.Fonts/IO/BigEndianReader.cs'
D = 'src/SharpAstro.Fonts/Type1/PostScriptDictReader.cs'
M = [
 ('composites: one level more than there may be', G, 'fonts', '_depth >= NestingLimits.MaxDepth', '_depth > NestingLimits.MaxDepth'),
 ('composites: one level less', G, 'fonts', '_depth >= NestingLimits.MaxDepth', '_depth >= NestingLimits.MaxDepth - 1'),
 ('composites: parts side by side are nested', G, 'fonts', '        _depth--;\n', ''),
 ('composites: one part more than there may be', G, 'fonts', '++_parts > NestingLimits.MaxParts', '++_parts > NestingLimits.MaxParts + 1'),
 ('composites: one part less', G, 'fonts', '++_parts > NestingLimits.MaxParts', '++_parts >= NestingLimits.MaxParts'),
 ('composites: one point more than there may be', G, 'fonts', '_points > NestingLimits.MaxParts', '_points > NestingLimits.MaxParts + 1'),
 ('composites: one point less', G, 'fonts', '_points > NestingLimits.MaxParts', '_points >= NestingLimits.MaxParts'),
 ('composites: a point is counted at every level', G, 'fonts',
  '        _depth--;\n', '        _depth--;\n        if (_depth > 0) CountPoints(outline.PointCount);\n'),
 ('composites: points are not counted', T, 'fonts', '            parts?.CountPoints(outline.PointCount);\n', ''),
 ('Type 1: a composite is drawn as the accent of another', F, 'fonts',
  'DrawGlyph(accentChar, translated, composite: false);', 'DrawGlyph(accentChar, translated, composite: true);'),
 ('Type 1: subroutines one level deeper than they may be', A, 'fonts', '_depth >= NestingLimits.MaxDepth', '_depth > NestingLimits.MaxDepth'),
 ('Type 1: subroutines one level less', A, 'fonts', '_depth >= NestingLimits.MaxDepth', '_depth >= NestingLimits.MaxDepth - 1'),
 ('Type 1: subroutines one after another are nested', A, 'fonts', '                        _depth--;\n', ''),
 ('Type 1: one byte more than there may be', A, 'fonts',
  'data.Length > NestingLimits.MaxProgramBytes - _bytes', 'data.Length > NestingLimits.MaxProgramBytes + 1 - _bytes'),
 ('Type 1: one byte less', A, 'fonts',
  'data.Length > NestingLimits.MaxProgramBytes - _bytes', 'data.Length >= NestingLimits.MaxProgramBytes - _bytes'),
 ('Type 2: subroutines one level deeper than they may be', B, 'fonts', '_depth >= NestingLimits.MaxDepth', '_depth > NestingLimits.MaxDepth'),
 ('Type 2: subroutines one level less', B, 'fonts', '_depth >= NestingLimits.MaxDepth', '_depth >= NestingLimits.MaxDepth - 1'),
 ('Type 2: subroutines one after another are nested', B, 'fonts', '        _depth--;\n', ''),
 ('Type 2: a subroutine that returns ends its caller too', B, 'fonts',
  '        _returnFromSubr = false; // pop the exit flag once we\'re back in caller\n', ''),
 ('Type 2: one byte more than there may be', B, 'fonts',
  'data.Length > NestingLimits.MaxProgramBytes - _bytes', 'data.Length > NestingLimits.MaxProgramBytes + 1 - _bytes'),
 ('Type 2: one byte less', B, 'fonts',
  'data.Length > NestingLimits.MaxProgramBytes - _bytes', 'data.Length >= NestingLimits.MaxProgramBytes - _bytes'),
 ('Type 2: global subroutines are looked for among the local ones', B, 'fonts', 'RunSubroutine(_globalSubrs, sn);', 'RunSubroutine(_localSubrs, sn);'),
 ('colour: paints one level deeper than they may be', W, 'fonts', '_depth >= NestingLimits.MaxDepth', '_depth > NestingLimits.MaxDepth'),
 ('colour: paints one level less', W, 'fonts', '_depth >= NestingLimits.MaxDepth', '_depth >= NestingLimits.MaxDepth - 1'),
 ('colour: layers side by side are nested', W, 'fonts', 'public void Leave() => _depth--;', 'public void Leave() => _depth += 0;'),
 ('colour: one paint more than there may be', W, 'fonts', '_paints < NestingLimits.MaxPaints', '_paints <= NestingLimits.MaxPaints'),
 ('colour: one paint less', W, 'fonts', '_paints < NestingLimits.MaxPaints', '_paints < NestingLimits.MaxPaints - 1'),
 ('colour: one composite more than there may be', W, 'fonts', '_composites < NestingLimits.MaxComposites', '_composites <= NestingLimits.MaxComposites'),
 ('colour: one composite less', W, 'fonts', '_composites < NestingLimits.MaxComposites', '_composites < NestingLimits.MaxComposites - 1'),
 ('colour: the renderer never leaves a paint', R, 'fonts', '        walk.Leave();\n', ''),
 ('colour: the writer never leaves a paint', S, 'fonts', '        ctx.Walk.Leave();\n', ''),
 ('colour: a letter filled with no paint is drawn grey', R, 'fonts', 'if (fill.IsNull || !walk.Next()) return;', 'if (!walk.Next()) return;'),
 ('colour: a letter filled with no paint is written grey', S, 'fonts', 'if (fill.IsNull || !ctx.Walk.Next()) return;', 'if (!ctx.Walk.Next()) return;'),
 ('shapes: ten times the bytes', X, 'fonts',
  'data.Length > NestingLimits.MaxProgramBytes - _bytes', 'data.Length > 10 * NestingLimits.MaxProgramBytes - _bytes'),
 ('letters: no codepoint is asked for as U+0000', C, 'fonts', 'codepoint == 0 || table is null', 'table is null'),
 ('counts: one record more than there is room for', E, 'fonts', 'count > (uint)(Remaining / recordSize)', 'count > (uint)(Remaining / recordSize) + 1'),
 ('counts: one record less', E, 'fonts', 'count > (uint)(Remaining / recordSize)', 'count >= (uint)(Remaining / recordSize)'),
 ('counts: sizes of bitmaps are taken for smaller than they are', 'src/SharpAstro.Fonts/Tables/Cblc/CblcTable.cs', 'fonts',
  'BitmapSizeRecordBytes = 48', 'BitmapSizeRecordBytes = 24'),
 ('counts: the ranges of a bitmap size are taken at their word', 'src/SharpAstro.Fonts/Tables/Cblc/CblcTable.cs', 'fonts',
  '        arr.ThrowIfPastTheEnd(numberOfIndexSubTables, IndexSubTableRecordBytes);\n', ''),
 ('counts: a map of variations is taken at its word', 'src/SharpAstro.Fonts/Tables/Hvar/HvarTable.cs', 'fonts',
  '        r.ThrowIfPastTheEnd(mapCount, entrySize);\n', ''),
 ('counts: an index is taken at its word', 'src/SharpAstro.Fonts/Tables/Cff/CffIndex.cs', 'fonts',
  '        r.ThrowIfPastTheEnd((uint)Math.Min(count + 1, uint.MaxValue), offSize);\n', ''),
 ('Type 1: an array for every subroutine that is stated', D, 'fonts', 'Math.Min(ReadNumber(ref pos), MaxSubrs)', 'ReadNumber(ref pos)'),
 ('Type 1: a number that no int holds starts over', D, 'fonts', "- '0'), int.MaxValue)", "- '0'), long.MaxValue / 100)"),
]
