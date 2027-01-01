# Deliberate bugs for tests/mutation/mutate.py (in the Codecs repository), one at a time.
# Fonts whose letters are whole while something around them is unusual or wrong: the matrix of a Type 1 or CFF font, the
# bytes before a Type 1 program, a real number that is none, 'hmtx' and 'loca' with another number of entries than glyphs,
# and glyph 0 where it is a letter.
# An entry: (what the bug is, the file, which tests must see it, the text to find exactly once, what to put there).
# When the code under a bug changes, the run says NOT APPLIED and fails: update the entry, do not delete it.
FONTS_FILTER = 'FullyQualifiedName~FontMatrixTests|FullyQualifiedName~OddTableTests'
S = 'src/SharpAstro.Fonts/'
MATRIX, TYPE1, READER = S + 'Outlines/GlyphMatrix.cs', S + 'Type1/Type1Font.cs', S + 'Type1/PostScriptDictReader.cs'
CFF, DICT = S + 'Tables/Cff/CffTable.cs', S + 'Tables/Cff/CffDict.cs'
METRICS, LOCA, GLYF = S + 'Tables/LongMetrics.cs', S + 'Tables/Loca/LocaTable.cs', S + 'Tables/Glyf/GlyfTable.cs'
RASTERIZER = S + 'Rendering/ManagedFontRasterizer.cs'
M = [
 # The matrix.
 ('x takes nothing from y', MATRIX, 'fonts', '(_xx * x + _xy * y + _dx, ', '(_xx * x + _dx, '),
 ('y takes nothing from x', MATRIX, 'fonts', '_yx * x + _yy * y + _dy)', '_yy * y + _dy)'),
 ('the two numbers in the middle are taken for one another', MATRIX, 'fonts',
  '_yx = (float)(matrix[1] * unitsPerEm);\n        _xy = (float)(matrix[2] * unitsPerEm);',
  '_yx = (float)(matrix[2] * unitsPerEm);\n        _xy = (float)(matrix[1] * unitsPerEm);'),
 ('nothing is moved across', MATRIX, 'fonts', '_dx = (float)(matrix[4] * unitsPerEm);', '_dx = 0;'),
 ('nothing is moved up', MATRIX, 'fonts', '_dy = (float)(matrix[5] * unitsPerEm);', '_dy = 0;'),
 ('a font that is only leaned is taken for an even one', MATRIX, 'fonts', ' && Math.Abs(matrix[2] * unitsPerEm) < Negligible', ''),
 ('a font that is only higher is taken for an even one', MATRIX, 'fonts', ' && Math.Abs(matrix[3] * unitsPerEm - 1) < Negligible', ''),
 ('a matrix that makes a line of each letter is one', MATRIX, 'fonts', 'is > 0 and < double.PositiveInfinity', 'is >= 0 and < double.PositiveInfinity'),
 ('a size that no font has is one', MATRIX, 'fonts', 'is >= 16 and <= 16384 and var units', 'is >= 1 and <= 16384 and var units'),
 ('the second of two matrices comes first', MATRIX, 'fonts', 'Join(ReadOnlySpan<double> first, ReadOnlySpan<double> second)',
  'Join(ReadOnlySpan<double> second, ReadOnlySpan<double> first)'),
 ('the first of two moves nothing', MATRIX, 'fonts', 'second[0] * first[4] + second[2] * first[5] + second[4]', 'second[4]'),
 ('the first of two moves nothing up', MATRIX, 'fonts', 'second[1] * first[4] + second[3] * first[5] + second[5]', 'second[5]'),
 ('the second of two moves nothing', MATRIX, 'fonts', 'second[2] * first[5] + second[4]', 'second[2] * first[5]'),
 ('a Type 1 letter is drawn as it is written', TYPE1, 'fonts', '_matrix?.Before(sink) ?? sink, composite: true', 'sink, composite: true'),
 ('each part of an accented letter is leaned once more', TYPE1, 'fonts', 'if (HasGlyph(baseChar)) DrawGlyph(baseChar, sink, composite: false);',
  'if (HasGlyph(baseChar)) DrawGlyph(baseChar, _matrix?.Before(sink) ?? sink, composite: false);'),
 ('a CFF letter is drawn as it is written', CFF, 'fonts', '_matrices[PartOf(gid)]?.Before(sink) ?? sink', 'sink'),
 ('every letter has the matrix of the first part', CFF, 'fonts', '_matrices[PartOf(gid)]', '_matrices[0]'),
 ('a part that states a matrix has that of the font alone', CFF, 'fonts', 'stated[i] = part is null ? whole : whole is null ? part : GlyphMatrix.Join(part, whole);',
  'stated[i] = whole ?? part;'),
 ('a part that states a matrix has its own alone', CFF, 'fonts', 'stated[i] = part is null ? whole : whole is null ? part : GlyphMatrix.Join(part, whole);',
  'stated[i] = part ?? whole;'),
 ('a part that states none has none', CFF, 'fonts', 'stated[i] = part is null ? whole : ', 'stated[i] = part is null ? null : '),
 ("the em of the first part does not count", CFF, 'fonts', ' ?? GlyphMatrix.UnitsPerEm(stated.Length > 0 ? stated[0] : null) ?? 1000', ' ?? 1000'),
 ("the em of 'head' does not count", CFF, 'fonts', 'var upem = whole is null && unitsPerEm != 0 ? unitsPerEm', 'var upem = whole is null && unitsPerEm > 16384 ? unitsPerEm'),
 ("the em of 'head' counts where the font states a matrix", CFF, 'fonts', 'whole is null && unitsPerEm != 0', 'unitsPerEm != 0'),
 ('a font of parts that has none is read', CFF, 'fonts', 'if (fdArray.Count == 0) throw', 'if (fdArray.Count < 0) throw'),
 # The bytes before a Type 1 program.
 ('no random bytes at all are taken for four', READER, 'fonts', 'LenIV = ScanInt("/lenIV") ?? LenIV;', 'if (ScanInt("/lenIV") is { } n && n != 0) LenIV = n;'),
 ('the number of random bytes is not read', READER, 'fonts', 'LenIV = ScanInt("/lenIV") ?? LenIV;', ''),
 ('a program that is not encrypted is decrypted', TYPE1, 'fonts', '_lenIV < 0 ? program : ', '_lenIV < -1 ? program : '),
 ('a subroutine is taken as it is written', TYPE1, 'fonts', 'arr[i] = Decrypt(enc);', 'arr[i] = enc;'),
 # A real number.
 ('a real number that is none is an error', DICT, 'fonts', 'double.TryParse(buf[..len], System.Globalization.CultureInfo.InvariantCulture, out var value) ? value : 0',
  'double.Parse(buf[..len], System.Globalization.CultureInfo.InvariantCulture)'),
 ('a long real number is an error', DICT, 'fonts', 'if (len <= buf.Length - 2) len +=', 'len +='),
 ('a real number that does not end is an error', DICT, 'fonts', 'while (i < data.Length)\n        {\n            var b = data[i++];\n            for (var nibIdx', 'while (true)\n        {\n            var b = data[i++];\n            for (var nibIdx'),
 # 'hmtx' and 'vmtx'.
 ('a width behind the last glyph is an error', METRICS, 'fonts', 'for (var i = 0; i < numGlyphs; i++)', 'for (var i = 0; i < Math.Max(stated, numGlyphs); i++)'),
 ('a list that is cut short is an error', METRICS, 'fonts', 'if (r.Remaining < 4) break;', ''),
 ('what is left of a cut list is a bearing', METRICS, 'fonts', 'if (r.Remaining < 4) break;\n                advance = r.ReadUInt16();', 'advance = r.Remaining < 4 ? (ushort)0 : r.ReadUInt16();'),
 ('a glyph without a width of its own has none', METRICS, 'fonts', 'advances[i] = advance;', 'advances[i] = i < stated ? advance : (ushort)0;'),
 ('a list of bearings that is one short is an error', METRICS, 'fonts', 'r.Remaining >= 2 ? r.ReadInt16() : (short)0', 'r.ReadInt16()'),
 # 'loca'.
 ('a glyph is as long as the next one is away, also backwards', GLYF, 'fonts', 'end < start ? length : Math.Min(end, length)', 'Math.Min(end, length)'),
 ('a glyph whose next one begins before it is none', GLYF, 'fonts', 'if (start > length || ', 'if (start > length || end < start || '),
 ('a glyph past the end is an error', GLYF, 'fonts', 'if (start > length || ', 'if ('),
 ('any glyph that ends past the end has what is there', GLYF, 'fonts', ' || (end > length && glyphId + 1 != _loca.Count)', ''),
 ('the last glyph, cut short, is none', GLYF, 'fonts', '(end > length && glyphId + 1 != _loca.Count)', 'end > length'),
 ('too few places are an error', LOCA, 'fonts', 'if (r.Remaining >= (isShort ? 2 : 4)) last', 'last'),
 ('a glyph without a place is the whole table', LOCA, 'fonts', 'offsets[i] = last;', 'offsets[i] = i > 0 && r.Remaining == 0 && offsets[i - 1] == last ? 0 : last;'),
 # Glyph 0.
 ('glyph 0 is never found', RASTERIZER, 'fonts', 'gid == 0 && charCode == 0 && hint == GlyphMapHint.CharCodeIsGID', 'gid == 0 && charCode < 0 && hint == GlyphMapHint.CharCodeIsGID'),
 ('glyph 0 is found whatever is asked for', RASTERIZER, 'fonts', 'gid == 0 && charCode == 0 && hint == GlyphMapHint.CharCodeIsGID', 'gid == 0'),
 ('glyph 0 is found for a code of 0 in any table', RASTERIZER, 'fonts', 'gid == 0 && charCode == 0 && hint == GlyphMapHint.CharCodeIsGID', 'gid == 0 && charCode == 0'),
 ('any name asks for glyph 0', RASTERIZER, 'fonts', 'return glyphName == GlyphIdentity.Notdef && TryGet', 'return TryGet'),
 ('any name asks for the outline of glyph 0', RASTERIZER, 'fonts', 'if (identity.Type1Name is not (null or GlyphIdentity.Notdef) || ', 'if ('),
 ('glyph 0 has no outline', RASTERIZER, 'fonts', 'identity.Type1Name is not (null or GlyphIdentity.Notdef)', 'identity.IsType1'),
]
