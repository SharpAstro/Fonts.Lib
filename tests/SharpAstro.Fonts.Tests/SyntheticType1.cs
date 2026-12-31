using System.Text;

namespace SharpAstro.Fonts.Tests;

/// <summary>Writes a Type 1 font program in memory, for the shapes no font at hand has.</summary>
internal static class SyntheticType1
{
    /// <summary>A font program with these glyphs, its private part encrypted as eexec wants it.</summary>
    public static byte[] Program(params (string Name, byte[] Program)[] glyphs)
        => Program("", [.. glyphs.Select(g => (g.Name, g.Program, (long?)null))]);

    /// <summary>
    /// The same with <paramref name="inPrivate"/> before the glyphs, and with a length stated for a glyph's program that
    /// need not be its own.
    /// </summary>
    public static byte[] Program(string inPrivate, params (string Name, byte[] Program, long? StatedLength)[] glyphs)
    {
        var secret = new List<byte> { 0, 0, 0, 0 };
        secret.AddRange(Encoding.ASCII.GetBytes($"/lenIV 4 def {inPrivate} /CharStrings {glyphs.Length} dict dup begin\n"));
        foreach (var (name, program, statedLength) in glyphs)
        {
            secret.AddRange(Encoding.ASCII.GetBytes($"/{name} {statedLength ?? program.Length + 4} RD "));
            secret.AddRange(Encrypt([0, 0, 0, 0, .. program], 4330));
            secret.AddRange(" ND\n"u8);
        }
        secret.AddRange("end\n"u8);
        return
        [
            .. "%!PS-AdobeFont-1.0: Test\n/FontMatrix [0.001 0 0 0.001 0 0] def\n/Encoding StandardEncoding def\ncurrentfile eexec\n"u8,
            .. Encrypt([.. secret], 55665),
        ];
    }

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
