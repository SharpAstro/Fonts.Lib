using System.Text;

namespace SharpAstro.Fonts.Tests;

/// <summary>Writes a Type 1 font program in memory, for the shapes no font at hand has.</summary>
internal static class SyntheticType1
{
    /// <summary>A font program with these glyphs, its private part encrypted as eexec wants it.</summary>
    public static byte[] Program(params (string Name, byte[] Program)[] glyphs)
        => Program("", [.. glyphs.Select(g => (g.Name, g.Program, (long?)null))]);

    /// <summary>
    /// The same with a /FontMatrix of its own, with subroutines, and with <paramref name="lenIV"/> random bytes before each
    /// program, which are not encrypted at all where that is below zero.
    /// </summary>
    public static byte[] Program(string matrix, int lenIV, byte[][] subroutines, params (string Name, byte[] Program)[] glyphs)
    {
        var inPrivate = new List<byte>();
        if (subroutines.Length > 0) inPrivate.AddRange(Encoding.ASCII.GetBytes($"/Subrs {subroutines.Length} array\n"));
        for (var i = 0; i < subroutines.Length; i++)
        {
            var program = Encrypted(subroutines[i], lenIV);
            inPrivate.AddRange([.. Encoding.ASCII.GetBytes($"dup {i} {program.Length} RD "), .. program, .. " NP\n"u8]);
        }
        return Write(matrix, lenIV, [.. inPrivate], [.. glyphs.Select(g => (g.Name, g.Program, (long?)null))]);
    }

    /// <summary>
    /// The same with <paramref name="inPrivate"/> before the glyphs, and with a length stated for a glyph's program that
    /// need not be its own.
    /// </summary>
    public static byte[] Program(string inPrivate, params (string Name, byte[] Program, long? StatedLength)[] glyphs)
        => Write("0.001 0 0 0.001 0 0", 4, Encoding.ASCII.GetBytes(inPrivate), glyphs);

    private static byte[] Write(string matrix, int lenIV, byte[] inPrivate, (string Name, byte[] Program, long? StatedLength)[] glyphs)
    {
        var secret = new List<byte> { 0, 0, 0, 0 };
        secret.AddRange([.. Encoding.ASCII.GetBytes($"/lenIV {lenIV} def "), .. inPrivate, .. Encoding.ASCII.GetBytes($" /CharStrings {glyphs.Length} dict dup begin\n")]);
        foreach (var (name, program, statedLength) in glyphs)
        {
            var written = Encrypted(program, lenIV);
            secret.AddRange(Encoding.ASCII.GetBytes($"/{name} {statedLength ?? written.Length} RD "));
            secret.AddRange(written);
            secret.AddRange(" ND\n"u8);
        }
        secret.AddRange("end\n"u8);
        return
        [
            .. Encoding.ASCII.GetBytes($"%!PS-AdobeFont-1.0: Test\n/FontMatrix [{matrix}] def\n/Encoding StandardEncoding def\ncurrentfile eexec\n"),
            .. Encrypt([.. secret], 55665),
        ];
    }

    private static byte[] Encrypted(byte[] program, int lenIV) => lenIV < 0 ? program : Encrypt([.. new byte[lenIV], .. program], 4330);

    private static byte[] Encrypt(byte[] plain, ushort key)
    {
        var cipher = new byte[plain.Length];
        for (var i = 0; i < plain.Length; i++)
        {
            cipher[i] = (byte)(plain[i] ^ (key >> 8));
            key = (ushort)((cipher[i] + key) * 52845 + 22719);
        }
        return cipher;
    }
}
