namespace SharpAstro.Fonts.Tests;

/// <summary>
/// Regression cover for three interpreter defects that compounded into visibly broken hinting,
/// and that nothing in the suite detected because each one masked the next:
///
/// <list type="number">
/// <item><c>Zone</c>'s constructor never set <c>PointCount</c>. The glyph zone gets its count
/// assigned by <c>HintingPipeline</c>, but the twilight zone is only ever constructed — so it
/// reported 0 points and every twilight bounds-check failed, silently turning zone 0 into a
/// no-op. Fonts stage reference positions there, so a whole class of hinting did nothing.</item>
/// <item><c>ALIGNRP</c> returned on that failed bounds-check <em>without popping</em> its
/// operands. Fonts drive ALIGNRP from a LOOPCALL'd helper, so the surplus accumulated until the
/// enclosing "call until the stack drains" loop could never reach its exit depth — an outright
/// hang on NotoSans-Regular's <c>g</c> and <c>x</c>.</item>
/// <item>The <c>cvt </c> table was read as <c>ushort</c>, but it is an array of FWORD —
/// <em>signed</em> int16. 26 of NotoSans-Regular's 150 control values are negative, and each
/// became a huge positive. Defect 1 hid this: with twilight dead, the corrupt values never
/// reached a point position.</item>
/// </list>
///
/// <para>The sweep in <see cref="HintedGlyphs_StayInProportionToUnhinted"/> is the general guard.
/// Grid-fitting moves outlines by a pixel or two; anything further apart is corruption, and that
/// single assertion would have caught all three. The pipeline now draws a glyph moved far up or down unhinted
/// (<see cref="HintingFallbackTests"/>), so these tests also fail when a glyph of a real font comes back unhinted.</para>
/// </summary>
public class HintingCorrectnessTests
{
    /// <summary>The catch-all. Hinting nudges an outline onto the pixel grid — it never changes
    /// its size materially. Before the fixes this found 139 blown-up (glyph, ppem) pairs in
    /// NotoSans-Regular, the worst 80x taller than the unhinted glyph.</summary>
    [Theory]
    [InlineData(Fixtures.NotoSans)]
    [InlineData(Fixtures.DejaVuSans)]
    [InlineData(Fixtures.PatrickHand_Subset)]
    public void HintedGlyphs_StayInProportionToUnhinted(string face)
    {
        var font = OpenTypeFont.LoadFromFile(Fixtures.Path(face));
        if (!font.HasHinting) { Assert.Skip($"{face} has no hinting tables"); return; }

        var offenders = new List<string>();
        var compared = 0;

        foreach (var ppem in new[] { 12f, 24f, 32f, 72f })
        {
            for (uint gid = 1; gid < Math.Min((int)font.NumGlyphs, 400); gid++)
            {
                var hinted = font.RenderGlyphHinted(gid, ppem);
                var plain = font.RenderGlyph(gid, ppem);
                if (plain.IsEmpty) continue;
                compared++;

                // A glyph the pipeline gave up on is drawn unhinted, and would pass the comparison below.
                if (font.Glyf is not null && font.LoadGlyphOutline(gid).Instructions is { Length: > 0 }
                    && font.LoadHintedOutline(gid, ppem) is null)
                    offenders.Add($"gid {gid} @{ppem}px: not hinted");

                // 3px of slack: enough for grid-fitting plus a rounded edge either side, far
                // tighter than any of the corruption modes above.
                if (Math.Abs(hinted.Width - plain.Width) > 3 || Math.Abs(hinted.Height - plain.Height) > 3)
                    offenders.Add($"gid {gid} @{ppem}px: hinted {hinted.Width}x{hinted.Height}, "
                                + $"unhinted {plain.Width}x{plain.Height}");
            }
        }

        compared.ShouldBeGreaterThan(0);
        offenders.ShouldBeEmpty($"{face}: {offenders.Count} of {compared} hinted glyphs are out "
                              + $"of proportion:\n  {string.Join("\n  ", offenders.Take(10))}");
    }

    /// <summary>
    /// Grid-fitting moves the top or the bottom of a glyph by a pixel or so, not more. Patrick Hand's letters came
    /// apart well inside <see cref="HintedGlyphs_StayInProportionToUnhinted"/>'s 3 px (issue #62): DIV rounded where
    /// it truncates, and the scale was 0.1 percent off at 20 px. A glyph that runs out of its instruction budget
    /// would be drawn unhinted and pass unseen, so every glyph has to come back hinted.
    ///
    /// <para>The glyphs named below are moved further on purpose, by the font. Each is held instead to the pixel rows
    /// FreeType 2.14.3 gives it (Pillow's <c>getbbox</c>, basic layout, anchor <c>ls</c>), whose box always takes in
    /// the baseline.</para>
    /// </summary>
    [Fact]
    public void PatrickHand_HintingMovesNoTopOrBottomFar()
    {
        var font = OpenTypeFont.LoadFromFile(Fixtures.Path(Fixtures.PatrickHand_Subset));
        // Character and size to FreeType's lowest and highest pixel row, y up.
        var movedFar = new Dictionary<(uint Gid, int Ppem), (int Bottom, int Top)>
        {
            [(font.GetGlyphId('_'), 40)] = (-2, 2),           // unhinted -2.44..-0.04
            [(font.GetGlyphId('\u015f'), 40)] = (-10, 19),    // s with cedilla: unhinted -7.68..18.76
            [(font.GetGlyphId('\u1ea2'), 20)] = (0, 15),      // A with hook above: unhinted -0.02..17.16
        };
        var offenders = new List<string>();
        var compared = 0;
        var named = 0;

        foreach (var ppem in new[] { 12, 20, 40, 100 })
        {
            for (uint gid = 1; gid < font.NumGlyphs; gid++)
            {
                var outline = font.LoadGlyphOutline(gid);
                if (outline.IsEmpty) continue;
                var hinted = font.LoadHintedOutline(gid, ppem);
                if (hinted is null)
                {
                    offenders.Add($"gid {gid} @{ppem}px: not hinted");
                    continue;
                }
                if (font.Glyf!.IsComposite(gid)) continue;
                compared++;

                var plainScale = (double)ppem / font.UnitsPerEm;
                var (bottom, top) = VerticalExtent(hinted.Y);
                if (movedFar.TryGetValue((gid, ppem), out var rows))
                {
                    named++;
                    (Math.Min(0, (int)Math.Floor(bottom / 64.0)), Math.Max(0, (int)Math.Ceiling(top / 64.0)))
                        .ShouldBe(rows, $"gid {gid} @{ppem}px is not where FreeType puts it");
                    continue;
                }
                var plainBottom = Enumerable.Range(0, outline.PointCount).Min(i => outline.Y[i]) * plainScale;
                var plainTop = Enumerable.Range(0, outline.PointCount).Max(i => outline.Y[i]) * plainScale;
                if (Math.Abs(top / 64.0 - plainTop) > 1.6 || Math.Abs(bottom / 64.0 - plainBottom) > 1.6)
                    offenders.Add($"gid {gid} @{ppem}px: hinted {bottom / 64.0:0.##}..{top / 64.0:0.##}, "
                                + $"unhinted {plainBottom:0.##}..{plainTop:0.##}");
            }
        }

        compared.ShouldBeGreaterThan(0);
        named.ShouldBe(movedFar.Count);
        offenders.ShouldBeEmpty($"{offenders.Count} hinted glyphs:\n  {string.Join("\n  ", offenders.Take(30))}");
    }

    /// <summary>The lowest and highest point of an outline, in F26.6.</summary>
    private static (int Bottom, int Top) VerticalExtent(ReadOnlySpan<int> y)
    {
        var (bottom, top) = (int.MaxValue, int.MinValue);
        foreach (var v in y) (bottom, top) = (Math.Min(bottom, v), Math.Max(top, v));
        return (bottom, top);
    }

    /// <summary>
    /// v40's backward-compatibility rule (FreeType's Direct_Move, Move_Zp2_Point and SHPIX): a glyph
    /// program moves no point along x, whatever its freedom vector, so a hinted glyph's ink stays where
    /// its unhinted advance puts it. Only a move along x alone used to be dropped, so DejaVu Sans's
    /// diagonal hints moved its w a pixel left at 12 and 13 px, its z at 11 and 12 and its x at 16: a
    /// space before a w drew a third narrower than any other (pilot #1628, "Land it without the notes").
    /// Every point's x is held to the scaled outline's, to within the 1/64 px of scaling's own rounding.
    /// The one exception is a point ISECT places, which FreeType also writes in x (Ins_ISECT): DejaVu
    /// Sans's X puts its four inner corners where its strokes cross once y hinting has moved them, a
    /// few 1/64 px off (a run with ISECT's x write blocked passed with no other change).
    /// </summary>
    [Theory]
    [InlineData(Fixtures.DejaVuSans)]
    [InlineData(Fixtures.NotoSans)]
    public void AGlyphProgram_MovesNoPointAlongX(string face)
    {
        var font = OpenTypeFont.LoadFromFile(Fixtures.Path(face));
        if (!font.HasHinting) { Assert.Skip($"{face} has no hinting tables"); return; }

        // How far, in 1/64 px, a glyph's points may move along x: scaling's rounding, or a crossing ISECT placed.
        int Slack(char ch) => face == Fixtures.DejaVuSans && ch == 'X' ? 8 : 1;
        var offenders = new List<string>();
        var compared = 0;
        for (var ppem = 9; ppem <= 24; ppem++)
        {
            // The interpreter's own 16.16 scale (Interpreter.OnSizeChange), so only hinting can differ.
            var scale = (long)Math.Round(ppem * 64.0 * 65536.0 / font.UnitsPerEm, MidpointRounding.AwayFromZero);
            foreach (var ch in "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789")
            {
                var gid = font.GetGlyphId(ch);
                var outline = font.LoadGlyphOutline(gid);
                var hinted = font.LoadHintedOutline(gid, ppem);
                if (outline.IsEmpty) continue;
                if (hinted is null)
                {
                    offenders.Add($"'{ch}' @{ppem}px: not hinted");
                    continue;
                }
                compared++;
                var moved = Enumerable.Range(0, outline.PointCount)
                    .Select(i => (Point: i, By: hinted.X[i] - (int)Math.Round(outline.X[i] * scale / 65536.0, MidpointRounding.AwayFromZero)))
                    .Where(m => Math.Abs(m.By) > Slack(ch))
                    .ToList();
                if (moved.Count > 0)
                    offenders.Add($"'{ch}' @{ppem}px: {moved.Count} points moved along x, point {moved[0].Point} by {moved[0].By / 64f:0.##} px");
            }
        }

        compared.ShouldBeGreaterThan(0);
        offenders.ShouldBeEmpty($"{face}: {offenders.Count} hinted glyphs are unhinted or move points along x:\n  {string.Join("\n  ", offenders.Take(10))}");
    }

    /// <summary>Defect 3, pinned at the source. Reading these unsigned is silent — the values
    /// stay in range and only go wrong once something scales them.</summary>
    [Fact]
    public void CvtTable_IsReadAsSignedFwords()
    {
        var font = OpenTypeFont.LoadFromFile(Fixtures.Path(Fixtures.NotoSans));
        var cvt = font.CvtFunits;
        cvt.ShouldNotBeNull();

        cvt.Count(v => v < 0).ShouldBe(26, "NotoSans-Regular has 26 negative control values");
        cvt[111].ShouldBe((short)-240);

        // A control value is a distance in font units, so |v| stays well inside one em.
        // Read unsigned, the negatives came back as ~65000 — dozens of ems.
        foreach (var v in cvt)
            Math.Abs((int)v).ShouldBeLessThanOrEqualTo(2 * font.UnitsPerEm);
    }

    /// <summary>Defect 2. These two glyphs hung the process outright; the instruction budget
    /// contained that into a silent fallback to unhinted. Now they simply hint.</summary>
    [Theory]
    [InlineData('g')]
    [InlineData('x')]
    public void NotoSans_GlyphsThatUsedToSpinForever_NowHint(char ch)
    {
        var font = OpenTypeFont.LoadFromFile(Fixtures.Path(Fixtures.NotoSans));
        var gid = font.GetGlyphId(ch);

        for (var ppem = 8f; ppem <= 128f; ppem++)
        {
            font.RenderGlyphHinted(gid, ppem);
            font.HintingFallbacks.ContainsKey((gid, ppem)).ShouldBeFalse(
                $"'{ch}' still exhausts the instruction budget at {ppem}ppem");
        }
    }

    /// <summary>Defect 1's most visible symptom: <c>t</c> hinted to a 1-pixel sliver at 87, 90
    /// and 91 ppem while 86, 88, 89 and 92 were fine, so the letter vanished mid-word. The
    /// program terminated and returned a valid-but-degenerate outline, so nothing fell back.</summary>
    [Fact]
    public void NotoSans_LowercaseT_DoesNotCollapse()
    {
        var font = OpenTypeFont.LoadFromFile(Fixtures.Path(Fixtures.NotoSans));
        var gid = font.GetGlyphId('t');

        for (var ppem = 84f; ppem <= 94f; ppem++)
        {
            font.LoadHintedOutline(gid, ppem).ShouldNotBeNull($"'t' is not hinted at {ppem}ppem");
            var hinted = font.RenderGlyphHinted(gid, ppem);
            var plain = font.RenderGlyph(gid, ppem);
            hinted.Height.ShouldBeGreaterThan(plain.Height - 3,
                $"'t' collapsed at {ppem}ppem: hinted {hinted.Height}px vs unhinted {plain.Height}px");
        }
    }
}
