using SharpAstro.Fonts.Hinting;

namespace SharpAstro.Fonts.Tests;

/// <summary>
/// What v40 passes over in the programs of fonts made for black and white letters, what a font is told about the way its
/// letters are drawn (GETINFO), and what it can say about itself (INSTCTRL). Small programs, run on a glyph of four points.
/// </summary>
public class HintingCompatibilityTests
{
    private const int Ppem = 12;

    // The opcodes the programs below are made of.
    private const byte SvtcaY = 0x00, Srp0 = 0x10, Szp0 = 0x13, Szps = 0x16, Utp = 0x29, MdapPlain = 0x2E, MdapRound = 0x2F, IupY = 0x30, IupX = 0x31,
        Shpix = 0x38, Ws = 0x42, Wcvtp = 0x44, Deltap1 = 0x5D, Flippt = 0x80, Fliprgon = 0x81, Getinfo = 0x88, Instctrl = 0x8E,
        MirpPlain = 0xE0, MirpRound = 0xE4;

    private static byte[] Push(params byte[] values) => [(byte)(0xB0 + values.Length - 1), .. values];

    private static readonly byte[] NativeClearType = [.. Push(4, 3), Instctrl];
    private static readonly byte[] BothIups = [IupY, IupX];
    private static readonly byte[] Touched = [SvtcaY, .. Push(1), MdapPlain];

    /// <summary>Point 1 up by a pixel at 12 px: 8 steps of an eighth, 3 px above the delta base of 9.</summary>
    private static readonly byte[] ByDeltap = [SvtcaY, .. Push(0x3F, 1, 1), Deltap1];
    private static readonly byte[] ByShpix = [SvtcaY, .. Push(1, 64), Shpix];

    private static Interpreter At12Px(params byte[] prep)
    {
        var interpreter = new Interpreter(64, 16, 8, 4, [0, 0, 0, 0]);
        interpreter.ResetInstructionBudget();
        interpreter.OnSizeChange(Ppem, 1000, prep);
        interpreter.SetGlyphContours([3]);
        return interpreter;
    }

    /// <summary>A box of 6 by 8 px whose points are a third of a pixel off the grid, all of them on the curve.</summary>
    private static Zone Box()
    {
        var zone = new Zone(8);
        (int X, int Y)[] corners = [(0, 20), (0, 532), (384, 532), (384, 20)];
        for (var i = 0; i < corners.Length; i++)
        {
            (zone.OrgX[i], zone.OrgY[i]) = corners[i];
            (zone.CurX[i], zone.CurY[i]) = corners[i];
            zone.Flags[i] = Zone.FlagOnCurve;
        }
        return zone;
    }

    private static Zone Run(byte[] program, byte[]? prep = null, bool composite = false)
    {
        var zone = Box();
        At12Px(prep ?? []).RunGlyphProgram(program, zone, composite);
        return zone;
    }

    /// <summary>A point's nudge by DELTAP or SHPIX counts where it moves a stroke, and is passed over where it would only
    /// dent the outline to turn a pixel on or off.</summary>
    [Theory]
    [InlineData(true, "before", false, false, true)]
    [InlineData(false, "before", false, false, false)]   // a point nothing has touched
    [InlineData(false, "before", true, false, true)]     // a composite's, touched by its part's program
    [InlineData(true, "after one", false, false, true)]  // IUP along y alone finishes nothing
    [InlineData(true, "after", false, false, false)]
    [InlineData(true, "after", true, false, false)]
    [InlineData(false, "before", false, true, true)]     // a font made for ClearType means what it says
    [InlineData(false, "after", false, true, true)]
    public void ANudge_MovesAStroke_AndDentsNone(bool touched, string when, bool composite, bool native, bool moves)
    {
        byte[] iups = when switch { "after" => BothIups, "after one" => [IupY], _ => [] };
        byte[] before = [.. touched ? Touched : [], .. iups];
        var still = Run(before, native ? NativeClearType : null, composite).CurY[1];

        Run([.. before, .. ByDeltap], native ? NativeClearType : null, composite).CurY[1].ShouldBe(moves ? still + 64 : still, "DELTAP");
        Run([.. before, .. ByShpix], native ? NativeClearType : null, composite).CurY[1].ShouldBe(moves ? still + 64 : still, "SHPIX");
    }

    /// <summary>Fonts keep heights in the twilight zone and set them by SHPIX at any time.</summary>
    [Fact]
    public void SHPIX_AlwaysMovesATwilightPoint()
    {
        var interpreter = At12Px();
        interpreter.RunGlyphProgram([.. BothIups, .. Push(0), Szps, .. ByShpix], Box());
        interpreter.TakeSnapshot().Twilight.CurY[1].ShouldBe(64);
    }

    /// <summary>IUP along both axes finishes the outline: no rounding, no other curve and no second IUP after it.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AfterBothIups_TheOutlineIsFinished_UnlessTheFontIsMadeForClearType(bool native)
    {
        byte[] first = [.. native ? NativeClearType : [], .. BothIups];

        var rounded = Run([.. first, SvtcaY, .. Push(1), MdapRound]);
        rounded.CurY[1].ShouldBe(native ? 512 : 532);

        var flipped = Run([.. first, .. Push(2), Flippt]);
        (flipped.Flags[2] & Zone.FlagOnCurve).ShouldBe(native ? 0 : Zone.FlagOnCurve);

        var range = Box();
        range.Flags[1] = range.Flags[2] = 0;
        At12Px().RunGlyphProgram([.. first, .. Push(1, 2), Fliprgon], range);
        range.Flags.AsSpan(1, 2).ToArray().ShouldAllBe(f => (f & Zone.FlagOnCurve) == (native ? Zone.FlagOnCurve : 0));

        // Point 1 is moved between the two pairs of IUPs. In a finished outline neither it nor what lies beside it follows.
        var again = Run([.. first, SvtcaY, .. Push(1), MdapRound, .. BothIups]);
        again.CurY[2].ShouldBe(native ? 512 : 532);

        // Points 0, 1 and 2 are set, and 1 is let go of again: a second pair of IUPs would put it back level with 2.
        var letGo = Run([.. native ? NativeClearType : [], SvtcaY, .. Push(0), MdapPlain, .. Push(2), MdapPlain, .. Push(1), MdapRound,
            .. BothIups, .. Push(1), Utp, .. BothIups]);
        letGo.CurY[1].ShouldBe(native ? 532 : 512);
    }

    /// <summary>The next glyph is a glyph like any other: what one has finished or said of itself is its own.</summary>
    [Fact]
    public void WhatOneGlyphProgramSays_IsNotTheNextOnes()
    {
        var interpreter = At12Px();
        interpreter.RunGlyphProgram([.. NativeClearType, .. BothIups], Box());
        var second = Box();

        interpreter.RunGlyphProgram([.. Touched, .. ByDeltap, .. BothIups, .. ByDeltap], second);

        second.CurY[1].ShouldBe(532 + 64, "once before the IUPs and not again after them");
    }

    [Theory]
    [InlineData(1, 40)]                  // the version
    [InlineData(1 << 5, 0)]              // font smoothing as it was before ClearType
    [InlineData(1 << 6, 1 << 13)]        // ClearType
    [InlineData(1 << 7, 0)]              // widths of black and white letters
    [InlineData(1 << 8, 0)]              // stripes one above the other
    [InlineData(1 << 9, 0)]              // stripes from blue to red
    [InlineData(1 << 10, 1 << 17)]       // letters on parts of a pixel
    [InlineData(1 << 11, 1 << 18)]       // smoothed along y as well
    [InlineData(1 << 12, 1 << 19)]       // in grey
    [InlineData(1 | 1 << 6, 40 | 1 << 13)]
    [InlineData(2 | 4, 0)]               // turned or stretched
    public void AFontIsToldHowItsLettersAreDrawn(int asked, int told)
    {
        // PUSHB 0, PUSHW asked, GETINFO, WS: the answer in storage 0.
        byte[] ask = [.. Push(0), 0xB8, (byte)(asked >> 8), (byte)asked, Getinfo, Ws];
        At12Px(ask).TakeSnapshot().Storage[0].ShouldBe(told);
    }

    /// <summary>INSTCTRL selector 1: ttfautohint's fonts turn their programs off above a size this way.</summary>
    [Theory]
    [InlineData(new byte[] { 1, 1 }, true)]
    [InlineData(new byte[] { 0, 1 }, false)]
    [InlineData(new byte[] { 2, 1 }, false)]   // no value of selector 1's
    [InlineData(new byte[] { 2, 2 }, false)]
    [InlineData(new byte[] { 4, 3 }, false)]
    public void PrepCanTurnGlyphProgramsOff(byte[] valueAndSelector, bool off)
    {
        byte[] prep = [.. Push(valueAndSelector), Instctrl];
        Run([SvtcaY, .. Push(1), MdapRound], prep).CurY[1].ShouldBe(off ? 532 : 512);

        // On and off again.
        byte[] both = [.. prep, .. Push(0, 1), Instctrl];
        Run([SvtcaY, .. Push(1), MdapRound], both).CurY[1].ShouldBe(512);
    }

    /// <summary>Each selector has one value that turns it on. Another's must not turn that one on in its place.</summary>
    [Fact]
    public void AValueThatIsNotTheSelectorsOwn_MeansNothing()
    {
        // 1 is the value that turns glyph programs off, and 4 the one of a font made for ClearType.
        Run([SvtcaY, .. Push(1), MdapRound], [.. Push(1, 3), Instctrl]).CurY[1].ShouldBe(512);
        Run([.. BothIups, SvtcaY, .. Push(1), MdapRound], [.. Push(4, 1), Instctrl]).CurY[1].ShouldBe(532);
    }

    [Fact]
    public void AGlyphProgramCannotTurnItselfOff()
    {
        var interpreter = At12Px();
        interpreter.RunGlyphProgram([.. Push(1, 1), Instctrl], Box());
        var next = Box();

        interpreter.RunGlyphProgram([SvtcaY, .. Push(1), MdapRound], next);

        next.CurY[1].ShouldBe(512);
    }

    /// <summary>MIRP looks at the CVT cut-in only where it rounds: without, the distance is the CVT's however far off.</summary>
    [Fact]
    public void MIRP_TakesTheOutlinesOwnDistance_OnlyWhereItRounds()
    {
        // CVT 2 is 3 px, and points 0 and 1 are 8 apart.
        byte[] set = [SvtcaY, .. Push(2, 192), Wcvtp, .. Push(0), Srp0, .. Push(1, 2)];

        Run([.. set, MirpPlain]).CurY[1].ShouldBe(20 + 192);
        Run([.. set, MirpRound]).CurY[1].ShouldBe(20 + 512);

        // From point 0 of the twilight zone, at 0, the outline has no distance to compare with.
        Run([SvtcaY, .. Push(2, 192), Wcvtp, .. Push(0), Szp0, .. Push(0), Srp0, .. Push(1, 2), MirpRound]).CurY[1].ShouldBe(192);
    }

    /// <summary>The pipeline says which glyphs are composites: DejaVu Sans's A with circumflex, its program replaced by one that
    /// moves a point nothing has touched.</summary>
    [Fact]
    public void ACompositesPoints_CountAsTouched_ThroughThePipeline()
    {
        var bytes = File.ReadAllBytes(Fixtures.Path(Fixtures.DejaVuSans));
        var font = OpenTypeFont.Load(bytes);
        var gid = font.GetGlyphId(0xC2);
        font.Glyf.ShouldNotBeNull().IsComposite(gid).ShouldBeTrue();
        var program = font.LoadGlyphOutline(gid).Instructions.ShouldNotBeNull();
        var at = bytes.AsSpan().IndexOf(program);
        at.ShouldBeGreaterThan(0);

        // Zeros are SVTCA[y] over and over.
        bytes.AsSpan(at, program.Length).Clear();
        var still = OpenTypeFont.Load([.. bytes]).LoadHintedOutline(gid, Ppem).ShouldNotBeNull().Y[1];
        ByDeltap.CopyTo(bytes.AsSpan(at));

        OpenTypeFont.Load(bytes).LoadHintedOutline(gid, Ppem).ShouldNotBeNull().Y[1].ShouldBe(still + 64);
    }

    /// <summary>
    /// Arial's D, which lost its shoulders from 9 to 17 px: its program lowers their points after the IUPs, for black and
    /// white. Its top and bottom are set to the grid and all between them is interpolated, so no point is moved further than
    /// they are.
    /// </summary>
    [Fact]
    public void ArialsD_KeepsItsShoulders()
    {
        var font = OpenTypeFont.LoadFromFile(Fixtures.Path(Fixtures.XXTIIT_Arial_Subset));
        const uint d = 39;
        var plain = font.LoadGlyphOutline(d);
        plain.PointCount.ShouldBe(30, "the glyph is not the D");
        for (var ppem = 9; ppem <= 24; ppem++)
        {
            var hinted = font.LoadHintedOutline(d, ppem).ShouldNotBeNull();
            var scale = ppem * 64.0 / font.UnitsPerEm;
            var moves = Enumerable.Range(0, plain.PointCount).Select(i => (hinted.Y[i] - plain.Y[i] * scale) / 64).ToArray();
            var ends = Enumerable.Range(0, plain.PointCount).Where(i => plain.Y[i] is 0 or 1466 or 173 or 1293).Select(i => moves[i]).ToArray();

            moves.Min().ShouldBeGreaterThan(ends.Min() - 0.02, $"at {ppem} px");
            moves.Max().ShouldBeLessThan(ends.Max() + 0.02, $"at {ppem} px");
        }
    }
}
