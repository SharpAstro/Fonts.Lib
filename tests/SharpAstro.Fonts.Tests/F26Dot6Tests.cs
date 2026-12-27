using SharpAstro.Fonts.Hinting;

namespace SharpAstro.Fonts.Tests;

/// <summary>
/// The interpreter's fixed-point arithmetic, held to FreeType's. Both faults below tore letters apart in
/// Patrick Hand, which ttfautohint 0.94 hinted (issue #62).
/// </summary>
public class F26Dot6Tests
{
    /// <summary>DIV truncates toward zero (FreeType's <c>FT_MulDiv_No_Round</c>). Rounding to nearest ran a
    /// loop of ttfautohint's font program, <c>(last - first) DIV 128</c> times plus one, once too often.</summary>
    [Theory]
    [InlineData(1, 128, 0)]      // 0.5
    [InlineData(3, 128, 1)]      // 1.5
    [InlineData(-1, 128, 0)]     // -0.5
    [InlineData(-3, 128, -1)]    // -1.5
    [InlineData(3, -128, -1)]
    [InlineData(-3, -128, 1)]
    [InlineData(127, 128, 63)]   // 63.5
    [InlineData(-127, 128, -63)]
    [InlineData(100, 64, 100)]
    [InlineData(1, 0, int.MaxValue)]
    [InlineData(0, 0, int.MaxValue)]
    [InlineData(-1, 0, int.MinValue)]
    public void Div_TruncatesTowardZero(int a, int b, int expected) => F26Dot6.Div(a, b).ShouldBe(expected);

    /// <summary>Font units to F26.6 pixels, through a 16.16 scale and rounded to nearest, halves away from zero
    /// (FreeType's <c>FT_DivFix</c> and <c>FT_MulFix</c>). A scale kept in 1/4096ths made 20 px at 1000 units per
    /// em 82 for 81.92.</summary>
    [Theory]
    [InlineData(20, 1000, 1000, 1280)]
    [InlineData(20, 1000, -1000, -1280)]
    [InlineData(20, 1000, 1, 1)]          // 1.28
    [InlineData(20, 1000, -1, -1)]
    [InlineData(20, 1000, 700, 896)]
    [InlineData(20, 1000, -200, -256)]
    [InlineData(8, 1024, 1, 1)]           // 0.5
    [InlineData(8, 1024, -1, -1)]
    [InlineData(8, 1024, 3, 2)]           // 1.5
    [InlineData(8, 1024, -3, -2)]
    [InlineData(65536, 16, 16, 4194304)]  // a 16.16 scale past an int: a large size on a font of few units per em
    [InlineData(65536, 16, -16, -4194304)]
    public void ScaleFunits_RoundsToNearest(int ppem, int unitsPerEm, int funits, int expected)
    {
        var interpreter = new Interpreter(256, 64, 64, 16, []);
        interpreter.OnSizeChange(ppem, unitsPerEm, []);

        interpreter.ScaleFunitsToPx(funits).ShouldBe(expected);
    }
}
