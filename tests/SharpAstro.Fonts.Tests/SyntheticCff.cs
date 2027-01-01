using System.Globalization;

namespace SharpAstro.Fonts.Tests;

/// <summary>Writes a bare CFF font program in memory, for the shapes no font at hand has.</summary>
internal static class SyntheticCff
{
    /// <summary>A font whose glyphs go by names, with this FontMatrix or none.</summary>
    public static byte[] Program(double[]? matrix, params byte[][] glyphs) => Write(matrix, null, [.. glyphs.Select(g => (0, g))]);

    /// <summary>A CID-keyed font, of parts with a FontMatrix each or none, and each glyph in one of them.</summary>
    public static byte[] InParts(double[]? matrix, double[]?[] parts, params (int Part, byte[] Program)[] glyphs) => Write(matrix, parts, glyphs);

    private static byte[] Write(double[]? matrix, double[]?[]? parts, (int Part, byte[] Program)[] glyphs)
    {
        byte[] header = [1, 0, 4, 4, .. Index("T"u8.ToArray())];
        var strings = parts is null ? Index() : Index("Adobe"u8.ToArray(), "Identity"u8.ToArray());
        byte[] charStrings = Index([.. glyphs.Select(g => g.Program)]);
        byte[] select = parts is null ? [] : [0, .. glyphs.Select(g => (byte)g.Part)];

        // Every offset takes five bytes, so the dictionary is as long with the right ones as it is with zeros.
        byte[] Top(int start) =>
        [
            .. parts is null ? [] : (byte[])[.. Number(391), .. Number(392), .. Number(0), 12, 30],
            .. Matrix(matrix),
            .. Number(start), 17,
            .. parts is null
                ? (byte[])[.. Number(0), .. Number(start + charStrings.Length), 18]
                : [.. Number(start + charStrings.Length), 12, 37, .. Number(start + charStrings.Length + select.Length), 12, 36],
        ];
        byte[] Font(int start) => [.. header, .. Index(Top(start)), .. strings, .. Index(), .. charStrings, .. select, .. PartsFrom(start)];
        byte[] PartsFrom(int start) => parts is null ? [] : Index([.. parts.Select(p => (byte[])[.. Matrix(p), .. Number(0), .. Number(start), 18])]);

        var before = header.Length + Index(Top(0)).Length + strings.Length + Index().Length;
        return Font(before);
    }

    private static byte[] Matrix(double[]? matrix) => matrix is null ? [] : [.. matrix.SelectMany(Real), 12, 7];

    private static byte[] Number(int value) => [29, (byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value];

    /// <summary>A real number as a CFF dictionary has it: two characters a byte, and a nibble of 15 behind the last.</summary>
    public static byte[] Real(double value) => Real(value.ToString("0.0###########", CultureInfo.InvariantCulture));

    /// <summary>The same of a text, which need not be a number.</summary>
    public static byte[] Real(string text)
    {
        var nibbles = text.Select(c => c switch { '.' => 10, 'E' => 11, '-' => 14, _ => c - '0' }).Append(15).ToList();
        if (nibbles.Count % 2 != 0) nibbles.Add(15);
        return [30, .. nibbles.Chunk(2).Select(pair => (byte)((pair[0] << 4) | pair[1]))];
    }

    private static byte[] Index(params byte[][] objects)
    {
        if (objects.Length == 0) return [0, 0];
        var bytes = new List<byte> { (byte)(objects.Length >> 8), (byte)objects.Length, 2 };
        var at = 1;
        foreach (var length in objects.Select(o => o.Length).Prepend(0))
        {
            at += length;
            bytes.AddRange([(byte)(at >> 8), (byte)at]);
        }
        return [.. bytes, .. objects.SelectMany(o => o)];
    }
}
