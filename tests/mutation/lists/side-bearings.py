# Deliberate bugs for tests/mutation/mutate.py (in the Codecs repository), one at a time.
# Where a TrueType outline stands: with its left edge at the left side bearing of 'hmtx', which for a composite is the one
# of the part that lends its metrics.
# An entry: (what the bug is, the file, which tests must see it, the text to find exactly once, what to put there).
# When the code under a bug changes, the run says NOT APPLIED and fails: update the entry, do not delete it.
FONTS_FILTER = 'FullyQualifiedName~SideBearingTests'
F = 'src/SharpAstro.Fonts/OpenTypeFont.cs'
O = 'src/SharpAstro.Fonts/Outlines/Outline.cs'
T = 'src/SharpAstro.Fonts/Tables/Glyf/GlyfTable.cs'
M = [
 ('an outline stands where it is written', F, 'fonts', 'by == 0 ? outline : outline.MovedBy(by)', 'outline'),
 ('it is moved the other way', F, 'fonts',
  'Hmtx.GetLeftSideBearing(placedBy) - xMin', 'xMin - Hmtx.GetLeftSideBearing(placedBy)'),
 ('a composite stands at its own bearing', F, 'fonts', 'Hmtx.GetLeftSideBearing(placedBy)', 'Hmtx.GetLeftSideBearing(glyphId)'),
 ('a plain outline that is varied stays', F, 'fonts',
  'AtItsBearing(OutlineVariation.Apply(baseOutline, Gvar, glyphId, _normalizedCoords), glyphId)',
  'OutlineVariation.Apply(baseOutline, Gvar, glyphId, _normalizedCoords)'),
 ('a composite that is varied stays', F, 'fonts',
  'AtItsBearing(Glyf.LoadGlyphWithVariation(glyphId, deltas), glyphId)', 'Glyf.LoadGlyphWithVariation(glyphId, deltas)'),
 ('no part lends its metrics', T, 'fonts', '(flags & UseMyMetrics) != 0', '(flags & UseMyMetrics) > UseMyMetrics'),
 ('every part lends its metrics', T, 'fonts', '(flags & UseMyMetrics) != 0', '(flags & UseMyMetrics) >= 0'),
 ('the first part that lends them counts', T, 'fonts', ') lends = part;', ') lends ??= part;'),
 ('a part that is a composite has nothing lent', T, 'fonts',
  '            glyphId = lending;\n', '            if (depth == 1) return (glyphId, xMin);\n            glyphId = lending;\n'),
 ('the edge of the composite is taken for that of the part', T, 'fonts',
  '            glyphId = lending;\n', '            glyphId = lending;\n            if (!IsComposite(glyphId)) return (glyphId, xMin);\n'),
 ('a part without an outline begins where the composite does', T, 'fonts',
  'if (span.Length < HeaderBytes) return (glyphId, 0); // no outline', 'if (span.Length < HeaderBytes) return (glyphId, (short)depth); // no outline'),
 ("a glyph's program is read as one more part", T, 'fonts', '(flags & MoreComponents) == 0)', '(flags & MoreComponents) > MoreComponents)'),
 ('the parts are counted one short', T, 'fonts', 'out _, out _)) count++;', 'out var more, out _) && (more & 0x20) != 0) count++;'),
 ('the box stays behind', O, 'fonts',
  '(Moved(Bounds.XMin), Bounds.YMin, Moved(Bounds.XMax), Bounds.YMax)', 'Bounds'),
 ('the program is lost', O, 'fonts', 'Bounds.YMax), Instructions);', 'Bounds.YMax));'),
 ('what leaves the 16 bits comes in on the other side', O, 'fonts',
  '(short)Math.Clamp(at + dx, short.MinValue, short.MaxValue)', 'unchecked((short)(at + dx))'),
]
