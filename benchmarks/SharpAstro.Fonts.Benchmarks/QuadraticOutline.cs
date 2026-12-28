using SharpAstro.Fonts.Outlines;

namespace SharpAstro.Fonts.Benchmarks;

/// <summary>
/// Passes an outline on with each cubic split at its middle into two quadratics. The browser draws TrueType, where the
/// MTSDF generator's time goes into the quadratic solve, and the Chinese fixture is CFF, so this makes its glyphs into
/// outlines of that kind.
/// </summary>
internal sealed class QuadraticOutline(IGlyphSink sink) : IGlyphSink
{
    private float _x, _y, _startX, _startY;

    public static Action<IGlyphSink> Of(Action<IGlyphSink> cubics) => sink => cubics(new QuadraticOutline(sink));

    public void MoveTo(float x, float y)
    {
        sink.MoveTo(x, y);
        (_x, _y) = (_startX, _startY) = (x, y);
    }

    public void LineTo(float x, float y)
    {
        sink.LineTo(x, y);
        (_x, _y) = (x, y);
    }

    public void QuadTo(float cx, float cy, float x, float y)
    {
        sink.QuadTo(cx, cy, x, y);
        (_x, _y) = (x, y);
    }

    public void CubicTo(float c1x, float c1y, float c2x, float c2y, float x, float y)
    {
        // De Casteljau at t = 0.5.
        float ax = (_x + c1x) / 2, ay = (_y + c1y) / 2;
        float bx = (c1x + c2x) / 2, by = (c1y + c2y) / 2;
        float cx = (c2x + x) / 2, cy = (c2y + y) / 2;
        float abx = (ax + bx) / 2, aby = (ay + by) / 2;
        float bcx = (bx + cx) / 2, bcy = (by + cy) / 2;
        float mx = (abx + bcx) / 2, my = (aby + bcy) / 2;

        Half(_x, _y, ax, ay, abx, aby, mx, my);
        Half(mx, my, bcx, bcy, cx, cy, x, y);
    }

    public void Close()
    {
        sink.Close();
        (_x, _y) = (_startX, _startY);
    }

    // The quadratic nearest a cubic has the control point (3(c1 + c2) - p0 - p3) / 4.
    private void Half(float x0, float y0, float x1, float y1, float x2, float y2, float x3, float y3)
        => QuadTo((3 * (x1 + x2) - x0 - x3) / 4, (3 * (y1 + y2) - y0 - y3) / 4, x3, y3);
}
