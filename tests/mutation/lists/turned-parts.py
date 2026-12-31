# Deliberate bugs for tests/mutation/mutate.py (in the Codecs repository), one at a time.
# The parts of a composite glyph: turned the way the font says, and with their offset or their point where it says.
# An entry: (what the bug is, the file, which tests must see it, the text to find exactly once, what to put there).
# When the code under a bug changes, the run says NOT APPLIED and fails: update the entry, do not delete it.
FONTS_FILTER = 'FullyQualifiedName~TurnedPartTests'
P = 'src/SharpAstro.Fonts/Outlines/CompositeGlyphParser.cs'
M = [
 ('the two numbers in the middle are taken for one another', P, 'fonts',
  'yx = r.ReadF2Dot14();\n                xy = r.ReadF2Dot14();', 'xy = r.ReadF2Dot14();\n                yx = r.ReadF2Dot14();'),
 ('x takes nothing from y', P, 'fonts', 'var nx = xx * sx + xy * sy + dx;', 'var nx = xx * sx + dx;'),
 ('y takes nothing from x', P, 'fonts', 'var ny = yx * sx + yy * sy + dy;', 'var ny = yy * sy + dy;'),
 ('an offset goes with every part', P, 'fonts', '(flag & ScaledComponentOffset) != 0', '(flag & ScaledComponentOffset) >= 0'),
 ('an offset goes with no part', P, 'fonts', '(flag & ScaledComponentOffset) != 0', '(flag & ScaledComponentOffset) > ScaledComponentOffset'),
 ('it goes with a part whose font says that it does not', P, 'fonts', '(flag & UnscaledComponentOffset) == 0', '(flag & UnscaledComponentOffset) >= 0'),
 ("the offset's x is not turned", P, 'fonts', 'var tx = xx * dx + xy * dy;', 'var tx = dx;'),
 ("the offset's y is not turned", P, 'fonts', 'var ty = yx * dx + yy * dy;', 'var ty = dy;'),
 ('a part is hung by the point where it was before its turn, across', P, 'fonts', 'var transformedSubX = xx * subX + xy * subY;', 'var transformedSubX = (float)subX;'),
 ('a part is hung by the point where it was before its turn, up', P, 'fonts', 'var transformedSubY = yx * subX + yy * subY;', 'var transformedSubY = (float)subY;'),
]
