using SharpAstro.Fonts.Tables.Colr;

namespace SharpAstro.Fonts.Tests;

/// <summary>
/// How a COLR gradient colours a point between two stops. The rounding is pinned because nothing else here notices it:
/// with the interpolation switched to round to nearest, every other test still passed (3.0, when the colour type became
/// RGBAColor32 and its truncating interpolation <see cref="RGBAColor32.LerpTruncated"/> moved over from the scene's Rgba32).
/// </summary>
public sealed class ColrGradientStopTests
{
    private static readonly RGBAColor32[] BlackAndWhite = [new(0, 0, 0), new(255, 255, 255)];
    private static readonly ColorStop[] Stops = [new(0f, 0, 1f), new(1f, 1, 1f)];

    [Theory]
    // 255 * 0.25 = 63.75: rounded toward zero, so 63, where rounding to nearest gives 64.
    [InlineData(0.25f, 63)]
    [InlineData(0.5f, 127)]
    [InlineData(0.75f, 191)]
    [InlineData(0f, 0)]
    [InlineData(1f, 255)]
    public void BetweenTwoStops_EachChannelIsInterpolatedAndRoundedTowardZero(float t, byte expected)
    {
        ColrRenderer.SampleStops(Stops, t, BlackAndWhite, GradientExtend.Pad)
            .ShouldBe(new RGBAColor32(expected, expected, expected, 255));
    }

    [Fact]
    public void PastTheLastStop_PadHoldsItsColour()
    {
        ColrRenderer.SampleStops(Stops, 1.5f, BlackAndWhite, GradientExtend.Pad).ShouldBe(new RGBAColor32(255, 255, 255, 255));
    }
}
