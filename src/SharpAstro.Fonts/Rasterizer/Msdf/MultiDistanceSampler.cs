namespace SharpAstro.Fonts.Rasterizer.Msdf;

/// <summary>
/// msdfgen's per-channel perpendicular-distance selector. Naïvely converting the
/// nearest edge to a pseudo-distance notches the field at convex vertices (the
/// extended edge line passes closer than the vertex itself). This guards the
/// perpendicular substitution with the bisector test at each endpoint — using
/// the previous/next edge directions — so the perpendicular is only used where
/// it is the genuine nearest feature.
/// </summary>
internal struct PerChannelSelector()
{
    private SignedDistance _minTrue = SignedDistance.Infinite;
    private double _minNegPerp = double.NegativeInfinity;
    private double _minPosPerp = double.PositiveInfinity;
    private EdgeSegment? _nearEdge = null;
    private double _nearParam = 0;

    /// <summary>How far the nearest edge so far is; <see cref="double.MaxValue"/> before there is one.</summary>
    public readonly double TrueMagnitude => Math.Abs(_minTrue.Distance);

    public void AddTrueDistance(EdgeSegment edge, SignedDistance distance, double param)
    {
        if (SignedDistance.IsCloser(distance, _minTrue))
        {
            _minTrue = distance;
            _nearEdge = edge;
            _nearParam = param;
        }
    }

    public void AddPerpendicularDistance(double d)
    {
        if (d <= 0 && d > _minNegPerp)
            _minNegPerp = d;
        if (d >= 0 && d < _minPosPerp)
            _minPosPerp = d;
    }

    /// <summary>Merge another contour's selector into this one, keeping the closer true edge and tighter perpendiculars.</summary>
    public void Merge(in PerChannelSelector other)
    {
        if (SignedDistance.IsCloser(other._minTrue, _minTrue))
        {
            _minTrue = other._minTrue;
            _nearEdge = other._nearEdge;
            _nearParam = other._nearParam;
        }

        if (other._minNegPerp > _minNegPerp)
            _minNegPerp = other._minNegPerp;
        if (other._minPosPerp < _minPosPerp)
            _minPosPerp = other._minPosPerp;
    }

    public readonly double Compute(Vector2D p)
    {
        var min = _minTrue.Distance < 0 ? _minNegPerp : _minPosPerp;
        if (_nearEdge is not null)
        {
            var sd = _minTrue;
            _nearEdge.DistanceToPseudoDistance(ref sd, p, _nearParam);
            if (Math.Abs(sd.Distance) < Math.Abs(min))
                min = sd.Distance;
        }

        return min;
    }
}

/// <summary>How far each channel's nearest edge is expected to be at most.</summary>
internal readonly record struct ChannelReach(double R, double G, double B)
{
    /// <summary>Nothing expected: every edge is asked until one has answered.</summary>
    public static ChannelReach Unknown => new(double.MaxValue, double.MaxValue, double.MaxValue);
}

/// <summary>
/// Accumulates the three colour channels (and a true-distance channel for MTSDF
/// alpha) over a glyph's edges at one sample point, then reconstructs the four
/// signed distances. Mirrors msdfgen's <c>MultiAndTrueDistanceSelector</c>.
/// An edge whose box is farther than everything it could change is not solved. A sampler given a
/// <see cref="ChannelReach"/> takes it as such a limit too, which is only good if <see cref="MissedReach"/> is false
/// afterwards.
/// </summary>
internal struct MultiDistanceSampler()
{
    private PerChannelSelector _r = new();
    private PerChannelSelector _g = new();
    private PerChannelSelector _b = new();
    private SignedDistance _trueDistance = SignedDistance.Infinite;
    private readonly ChannelReach _reach = ChannelReach.Unknown;

    public MultiDistanceSampler(ChannelReach reach) : this() => _reach = reach;

    /// <summary>
    /// A channel ended up farther than the reach it was given, so an edge may have been left out that was nearer: the
    /// texel has to be sampled again without one. False proves the result the same as with every edge asked.
    /// </summary>
    public readonly bool MissedReach =>
        _r.TrueMagnitude > _reach.R || _g.TrueMagnitude > _reach.G || _b.TrueMagnitude > _reach.B;

    /// <summary>The reach to give the texel <paramref name="step"/> away: a distance grows by no more than that.</summary>
    public readonly ChannelReach ReachAt(double step) =>
        new(_r.TrueMagnitude + step, _g.TrueMagnitude + step, _b.TrueMagnitude + step);

    public void AddEdge(EdgeSegment edge, Vector2D p)
    {
        // An edge strictly farther than what every channel it colours already has can win none of them, nor the true
        // distance, which is no farther than any channel. An equal distance is asked, since the Dot tiebreak settles
        // it, and a NaN bound fails the comparison and asks too.
        var lowerBound = edge.DistanceLowerBound(p);
        var skipped = lowerBound > Farthest(edge.Color);

        // Guarded devirtualization: the edge leaves are sealed, so testing the concrete type
        // binds SignedDistanceTo to a direct call the compiler can inline. Under NativeAOT
        // (no dynamic PGO to speculate the receiver) this is the only way the per-texel distance
        // call — the hot loop's dominant cost — devirtualizes at all.
        SignedDistance distance;
        if (skipped)
        {
            // A skipped edge still offers its endpoint perpendiculars below, which are taken only where they are
            // nearer than the edge itself. The bound stands in for its distance. A perpendicular at or above the
            // bound cannot win anyway: it is larger than the channel's true distance, and PerChannelSelector.Compute
            // then takes the smaller.
            distance = new SignedDistance(lowerBound, 0);
        }
        else
        {
            double param;
            if (edge is LinearSegment ls) distance = ls.SignedDistanceTo(p, out param);
            else if (edge is QuadraticSegment qs) distance = qs.SignedDistanceTo(p, out param);
            else distance = ((CubicSegment)edge).SignedDistanceTo(p, out param);

            if ((edge.Color & EdgeColor.Red) != 0)
                _r.AddTrueDistance(edge, distance, param);
            if ((edge.Color & EdgeColor.Green) != 0)
                _g.AddTrueDistance(edge, distance, param);
            if ((edge.Color & EdgeColor.Blue) != 0)
                _b.AddTrueDistance(edge, distance, param);
            if (SignedDistance.IsCloser(distance, _trueDistance))
                _trueDistance = distance;
        }

        var ap = p - edge.PA;
        var bp = p - edge.PB;

        // Bisector tests: only consider the start/end perpendicular when the point is on the outer side of the
        // vertex bisector, so the perpendicular never cuts across a convex corner.
        var add = Vector2D.Dot(ap, edge.BisectorA);
        var bdd = -Vector2D.Dot(bp, edge.BisectorB);

        if (add > 0)
        {
            var pd = distance.Distance;
            if (GetPerpendicularDistance(ref pd, ap, -edge.DirA))
            {
                pd = -pd;
                AddPerp(edge.Color, pd);
            }
        }

        if (bdd > 0)
        {
            var pd = distance.Distance;
            if (GetPerpendicularDistance(ref pd, bp, edge.DirB))
                AddPerp(edge.Color, pd);
        }
    }

    public readonly (float R, float G, float B, float A) Resolve(Vector2D p, double invRange)
    {
        return (
            (float)(_r.Compute(p) * invRange + 0.5),
            (float)(_g.Compute(p) * invRange + 0.5),
            (float)(_b.Compute(p) * invRange + 0.5),
            (float)(_trueDistance.Distance * invRange + 0.5));
    }

    /// <summary>The reconstructed (median) signed distance — the scalar the contour combiner resolves contours by.</summary>
    public readonly double MedianDistance(Vector2D p)
    {
        var r = _r.Compute(p);
        var g = _g.Compute(p);
        var b = _b.Compute(p);
        return Math.Max(Math.Min(r, g), Math.Min(Math.Max(r, g), b));
    }

    /// <summary>Merge another contour's per-channel selectors (and the true-distance channel) into this one.</summary>
    public void Merge(in MultiDistanceSampler other)
    {
        _r.Merge(other._r);
        _g.Merge(other._g);
        _b.Merge(other._b);
        if (SignedDistance.IsCloser(other._trueDistance, _trueDistance))
            _trueDistance = other._trueDistance;
    }

    // The farthest an edge of this colour may be and still change something. A channel no edge has coloured yet is
    // infinitely far, unless a reach was given; an edge with no channel at all can only change the true distance.
    private readonly double Farthest(EdgeColor color)
    {
        if ((color & EdgeColor.White) == 0)
            return Math.Abs(_trueDistance.Distance);

        var farthest = 0.0;
        if ((color & EdgeColor.Red) != 0)
            farthest = Math.Max(farthest, Math.Min(_r.TrueMagnitude, _reach.R));
        if ((color & EdgeColor.Green) != 0)
            farthest = Math.Max(farthest, Math.Min(_g.TrueMagnitude, _reach.G));
        if ((color & EdgeColor.Blue) != 0)
            farthest = Math.Max(farthest, Math.Min(_b.TrueMagnitude, _reach.B));
        return farthest;
    }

    private void AddPerp(EdgeColor color, double pd)
    {
        if ((color & EdgeColor.Red) != 0)
            _r.AddPerpendicularDistance(pd);
        if ((color & EdgeColor.Green) != 0)
            _g.AddPerpendicularDistance(pd);
        if ((color & EdgeColor.Blue) != 0)
            _b.AddPerpendicularDistance(pd);
    }

    private static bool GetPerpendicularDistance(ref double distance, Vector2D ep, Vector2D edgeDir)
    {
        var ts = Vector2D.Dot(ep, edgeDir);
        if (ts > 0)
        {
            var perpendicular = Vector2D.Cross(ep, edgeDir);
            if (Math.Abs(perpendicular) < Math.Abs(distance))
            {
                distance = perpendicular;
                return true;
            }
        }

        return false;
    }
}
