using System.Runtime.CompilerServices;

namespace SharpAstro.Fonts.Rasterizer.Msdf;

/// <summary>
/// A cubic Bézier edge (the CFF / Type2 outline primitive used by OpenType-CFF
/// fonts). The closest point has no closed form, so the signed distance uses
/// msdfgen's Newton-refined multi-start search.
/// </summary>
internal sealed class CubicSegment : EdgeSegment
{
    private const int SearchStarts = 4;
    private const int SearchSteps = 4;

    private readonly Vector2D _p0;
    private readonly Vector2D _p1;
    private readonly Vector2D _p2;
    private readonly Vector2D _p3;

    // What SignedDistanceTo needs that does not depend on the point asking, worked out once: it is asked at every
    // texel. Each is the expression the search would evaluate, on the same operands and grouped the same way, so the
    // distances keep their bits: (3 * t) * ab is not always t * (3 * ab).
    // Filled by the first distance asked, so an edge that is reversed, and so built anew, pays for them only once asked.
    private bool _hasTerms;
    private Vector2D _ab, _br, _as, _threeAb, _sixBr;
    private Vector2D _startTangent, _endTangent, _startUnit, _endUnit;
    private double _startDot, _endDot;
    private Starts _starts;

    public CubicSegment(Vector2D p0, Vector2D p1, Vector2D p2, Vector2D p3)
    {
        _p0 = p0;
        _p1 = p1;
        _p2 = p2;
        _p3 = p3;
    }

    private void WorkOutTerms()
    {
        _hasTerms = true;
        _ab = _p1 - _p0;
        _br = _p2 - _p1 - _ab;
        _as = (_p3 - _p2) - (_p2 - _p1) - _br;
        _threeAb = 3 * _ab;
        _sixBr = 6 * _br;
        _startTangent = Direction(0);
        _endTangent = Direction(1);
        _startUnit = _startTangent.Normalize();
        _endUnit = _endTangent.Normalize();
        _startDot = Vector2D.Dot(_startTangent, _startTangent);
        _endDot = Vector2D.Dot(_endTangent, _endTangent);

        // The terms of the point and the derivatives where each search starts, which its first step uses.
        for (var i = 0; i <= SearchStarts; i++)
        {
            var t = (double)i / SearchStarts;
            var d1 = _threeAb + 6 * t * _br + 3 * t * t * _as;
            _starts[i] = new Start(
                3 * t * _ab, 3 * t * t * _br, t * t * t * _as, d1, _sixBr + 6 * t * _as, Vector2D.Dot(d1, d1));
        }
    }

    private readonly record struct Start(
        Vector2D First, Vector2D Second, Vector2D Third, Vector2D D1, Vector2D D2, double D1Squared);

    [InlineArray(SearchStarts + 1)]
    private struct Starts
    {
        private Start _element;
    }

    public override Vector2D Point(double t)
    {
        var p12 = Vector2D.Mix(_p1, _p2, t);
        return Vector2D.Mix(
            Vector2D.Mix(Vector2D.Mix(_p0, _p1, t), p12, t),
            Vector2D.Mix(p12, Vector2D.Mix(_p2, _p3, t), t),
            t);
    }

    public override Vector2D Direction(double t)
    {
        var tangent = Vector2D.Mix(Vector2D.Mix(_p1 - _p0, _p2 - _p1, t), Vector2D.Mix(_p2 - _p1, _p3 - _p2, t), t);
        if (tangent.X == 0 && tangent.Y == 0)
        {
            if (t == 0) return _p2 - _p0;
            if (t == 1) return _p3 - _p1;
        }

        return tangent;
    }

    public override SignedDistance SignedDistanceTo(Vector2D origin, out double param)
    {
        if (!_hasTerms)
            WorkOutTerms();

        var qa = _p0 - origin;
        var ab = _ab;
        var br = _br;
        var as_ = _as;

        var epDir = _startTangent;
        var minDistance = Vector2D.NonZeroSign(Vector2D.Cross(epDir, qa)) * qa.Length;
        param = -Vector2D.Dot(qa, epDir) / _startDot;
        {
            epDir = _endTangent;
            var distance = (_p3 - origin).Length;
            if (distance < Math.Abs(minDistance))
            {
                minDistance = Vector2D.NonZeroSign(Vector2D.Cross(epDir, _p3 - origin)) * distance;
                param = 1 + Vector2D.Dot(origin - _p3, epDir) / _endDot;
            }
        }

        for (var i = 0; i <= SearchStarts; i++)
        {
            ref readonly var start = ref _starts[i];
            var t = (double)i / SearchStarts;
            var qe = qa + start.First + start.Second + start.Third;

            // The first step, from derivatives worked out once.
            t -= Vector2D.Dot(qe, start.D1) / (start.D1Squared + Vector2D.Dot(qe, start.D2));
            for (var step = 1; !(t <= 0 || t >= 1); step++)
            {
                qe = qa + 3 * t * ab + 3 * t * t * br + t * t * t * as_;
                if (step == SearchSteps)
                    break;
                var d1 = _threeAb + 6 * t * br + 3 * t * t * as_;
                var d2 = _sixBr + 6 * t * as_;
                t -= Vector2D.Dot(qe, d1) / (Vector2D.Dot(d1, d1) + Vector2D.Dot(qe, d2));
            }

            if (t > 0 && t < 1)
            {
                var distance = qe.Length;
                if (distance < Math.Abs(minDistance))
                {
                    var d1 = _threeAb + 6 * t * br + 3 * t * t * as_;
                    minDistance = Vector2D.NonZeroSign(Vector2D.Cross(d1, qe)) * distance;
                    param = t;
                }
            }
        }

        if (param >= 0 && param <= 1)
            return new SignedDistance(minDistance, 0);
        if (param < 0.5)
            return new SignedDistance(minDistance, Math.Abs(Vector2D.Dot(_startUnit, qa.Normalize())));
        return new SignedDistance(minDistance, Math.Abs(Vector2D.Dot(_endUnit, (_p3 - origin).Normalize())));
    }

    public override void SplitInThirds(out EdgeSegment a, out EdgeSegment b, out EdgeSegment c)
    {
        a = new CubicSegment(
            _p0,
            (_p0.X == _p1.X && _p0.Y == _p1.Y) ? _p0 : Vector2D.Mix(_p0, _p1, 1.0 / 3.0),
            Vector2D.Mix(Vector2D.Mix(_p0, _p1, 1.0 / 3.0), Vector2D.Mix(_p1, _p2, 1.0 / 3.0), 1.0 / 3.0),
            Point(1.0 / 3.0)) { Color = Color };
        b = new CubicSegment(
            Point(1.0 / 3.0),
            Vector2D.Mix(
                Vector2D.Mix(Vector2D.Mix(_p0, _p1, 1.0 / 3.0), Vector2D.Mix(_p1, _p2, 1.0 / 3.0), 1.0 / 3.0),
                Vector2D.Mix(Vector2D.Mix(_p1, _p2, 1.0 / 3.0), Vector2D.Mix(_p2, _p3, 1.0 / 3.0), 1.0 / 3.0),
                2.0 / 3.0),
            Vector2D.Mix(
                Vector2D.Mix(Vector2D.Mix(_p0, _p1, 2.0 / 3.0), Vector2D.Mix(_p1, _p2, 2.0 / 3.0), 2.0 / 3.0),
                Vector2D.Mix(Vector2D.Mix(_p1, _p2, 2.0 / 3.0), Vector2D.Mix(_p2, _p3, 2.0 / 3.0), 2.0 / 3.0),
                1.0 / 3.0),
            Point(2.0 / 3.0)) { Color = Color };
        c = new CubicSegment(
            Point(2.0 / 3.0),
            Vector2D.Mix(Vector2D.Mix(_p1, _p2, 2.0 / 3.0), Vector2D.Mix(_p2, _p3, 2.0 / 3.0), 2.0 / 3.0),
            (_p2.X == _p3.X && _p2.Y == _p3.Y) ? _p3 : Vector2D.Mix(_p2, _p3, 2.0 / 3.0),
            _p3) { Color = Color };
    }

    public override EdgeSegment Reversed() => new CubicSegment(_p3, _p2, _p1, _p0) { Color = Color };

    public override void ExtendBounds(ref double left, ref double bottom, ref double right, ref double top)
    {
        LinearSegment.Include(_p0, ref left, ref bottom, ref right, ref top);
        LinearSegment.Include(_p3, ref left, ref bottom, ref right, ref top);
        var a0 = _p1 - _p0;
        var a1 = 2 * (_p2 - _p1 - a0);
        var a2 = _p3 - 3 * _p2 + 3 * _p1 - _p0;
        Span<double> t = stackalloc double[2];
        var n = EquationSolver.SolveQuadratic(t, a2.X, a1.X, a0.X);
        for (var i = 0; i < n; i++)
            if (t[i] > 0 && t[i] < 1)
                LinearSegment.Include(Point(t[i]), ref left, ref bottom, ref right, ref top);
        n = EquationSolver.SolveQuadratic(t, a2.Y, a1.Y, a0.Y);
        for (var i = 0; i < n; i++)
            if (t[i] > 0 && t[i] < 1)
                LinearSegment.Include(Point(t[i]), ref left, ref bottom, ref right, ref top);
    }

    public override int RayCrossings(double y, Span<RayCrossing> into)
    {
        // Up to two interior y-extrema where dY/dt = 3c3·t² + 2c2·t + c1 (Y components) = 0.
        var c3 = _p3 - 3 * _p2 + 3 * _p1 - _p0;
        var c2 = 3 * (_p2 - 2 * _p1 + _p0);
        var c1 = 3 * (_p1 - _p0);
        Span<double> ext = stackalloc double[2];
        var n = EquationSolver.SolveQuadratic(ext, 3 * c3.Y, 2 * c2.Y, c1.Y);
        if (n < 0)
            n = 0;
        return MonotoneCrossings(_p0.Y, _p3.Y, ext, n, y, into);
    }
}
