using System.Buffers;
using SharpAstro.Fonts.Outlines;
using SharpAstro.Raster;

namespace SharpAstro.Fonts.Rasterizer;

/// <summary>
/// Anti-aliased scanline rasterizer. Converts an <see cref="Outline"/> in
/// design units into an 8-bit grayscale alpha bitmap.
///
/// <para>Algorithm: recursive midpoint subdivision of quadratic and cubic
/// Béziers into line segments at sub-pixel flatness; then SharpAstro.Raster's
/// <see cref="PolygonRasterizer"/>, the org's one scan converter: per-output-row
/// vertical supersampling (default 4×) combined with exact sub-pixel-X coverage
/// at edge crossings, its active edges carried from row to row. Fill rule:
/// non-zero winding.</para>
///
/// <para>Safe to invoke concurrently from any thread. Each thread keeps its own
/// sweep, which a call takes up only once its path has been
/// collected, so a path producer may itself rasterize.</para>
/// </summary>
public static class SmoothRasterizer
{
    /// <summary>Default vertical supersampling factor — 4 gives 17 alpha levels.</summary>
    public const int DefaultSubSamples = 4;

    /// <summary>
    /// Rasterize <paramref name="outline"/> at <paramref name="pixelsPerEm"/>.
    /// </summary>
    public static GlyphBitmap Rasterize(Outline outline, float pixelsPerEm,
        int unitsPerEm, int subSamples = DefaultSubSamples)
        => Rasterize(sink => BezierFlattener.Walk(outline, sink),
            pixelsPerEm, unitsPerEm, subSamples);

    /// <summary>
    /// Rasterize an arbitrary path producer (TrueType outline walker, CFF
    /// charstring interpreter, custom path source) at <paramref name="pixelsPerEm"/>.
    /// </summary>
    public static GlyphBitmap Rasterize(Action<IGlyphSink> drawTo, float pixelsPerEm,
        int unitsPerEm, int subSamples = DefaultSubSamples)
    {
        if (drawTo is null || pixelsPerEm <= 0 || unitsPerEm <= 0)
            return GlyphBitmap.Empty;
        if (subSamples < 1) subSamples = 1;

        var scale = pixelsPerEm / (float)unitsPerEm;

        // Collect the path in world pixel space with the baseline at y=0:
        //   pixel_x = font_x * scale
        //   pixel_y = -font_y * scale   (font Y-up → bitmap Y-down)
        var path = new ContourCollector(scale, offsetX: 0f, offsetY: 0f);
        drawTo(path);

        if (path.EdgeCount == 0) return GlyphBitmap.Empty;

        // Bitmap covers the actual edge bbox (which may extend slightly past
        // the font-recorded bounds for high-curvature beziers).
        var pxMinW = (int)MathF.Floor(path.MinX);
        var pyMinW = (int)MathF.Floor(path.MinY);
        var pxMaxW = (int)MathF.Ceiling(path.MaxX);
        var pyMaxW = (int)MathF.Ceiling(path.MaxY);
        var width = pxMaxW - pxMinW;
        var height = pyMaxW - pyMinW;
        if (width <= 0 || height <= 0) return GlyphBitmap.Empty;

        // Shift the path so the bitmap top-left corresponds to (pxMinW, pyMinW).
        path.Offset(-pxMinW, -pyMinW);

        var area = width * height;
        // Rented, cleared before use, and returned in a finally, as every per-glyph scratch here is: a throw leaves
        // nothing behind on the thread, and a huge glyph's buffer goes back to the pool rather than staying.
        var coverage = ArrayPool<float>.Shared.Rent(area);
        var alpha = new byte[area];
        try
        {
            Array.Clear(coverage, 0, area);
            Fill(path, new CoverageMask(coverage, start: 0, stride: width, width, height), evenOdd: false, subSamples);
            for (var i = 0; i < area; i++)
            {
                var c = coverage[i];
                if (c < 0f) c = 0f; else if (c > 1f) c = 1f;
                alpha[i] = (byte)(c * 255f + 0.5f);
            }
        }
        finally
        {
            ArrayPool<float>.Shared.Return(coverage);
        }

        // Left = pixel offset from pen X to bitmap left edge.
        // Top  = pixel offset from baseline (Y=0 in world) to bitmap top edge,
        //        positive when bitmap is above the baseline (FreeType convention).
        return new GlyphBitmap(alpha, width, height, left: pxMinW, top: -pyMinW);
    }

    /// <summary>How far a scene's curve may be from the straight pieces it is cut into, in pixels.</summary>
    private const float SceneFlatness = 0.05f;

    /// <summary>
    /// Coverage of a path that is ALREADY in device pixels with y down, on a fixed canvas, under either fill rule.
    /// The glyph entry points above place a glyph at its own bounding box, flip y and fill non-zero; a vector scene
    /// needs none of that, but the same edges, the same sub-scanlines and the same span arithmetic.
    /// </summary>
    /// <param name="coverage">Row-major, <paramref name="width"/> x <paramref name="height"/>; each pixel in the returned box is SET to 0..1, and no other is touched.</param>
    /// <returns>False when the path covers nothing on the canvas. Otherwise the half-open box of pixels that were written.</returns>
    internal static bool CoverageInto(Action<IGlyphSink> drawTo, int width, int height, bool evenOdd, float[] coverage,
        out int x0, out int y0, out int x1, out int y1, int subSamples = DefaultSubSamples)
    {
        x0 = y0 = x1 = y1 = 0;
        var path = new ContourCollector(scale: 1f, offsetX: 0f, offsetY: 0f, flipY: false, flatness: SceneFlatness);
        drawTo(path);
        if (path.EdgeCount == 0) return false;

        x0 = Math.Max(0, (int)MathF.Floor(path.MinX));
        y0 = Math.Max(0, (int)MathF.Floor(path.MinY));
        x1 = Math.Min(width, (int)MathF.Ceiling(path.MaxX));
        y1 = Math.Min(height, (int)MathF.Ceiling(path.MaxY));
        if (x0 >= x1 || y0 >= y1) return false;

        // The sweep fills a window onto the caller's canvas that is the box itself, with the path moved to the
        // window's corner as a glyph is moved to its bitmap's: the window's edges clip whatever the sweep would
        // write past the box (a crossing that rounds a hair beyond the path's last column), so no pixel outside
        // the box is touched. The sweep only raises a pixel, so the box is cleared first; that is the SET.
        if (subSamples < 1) subSamples = 1;
        for (var py = y0; py < y1; py++)
            Array.Clear(coverage, py * width + x0, x1 - x0);
        path.Offset(-x0, -y0);
        Fill(path, new CoverageMask(coverage, start: y0 * width + x0, stride: width, x1 - x0, y1 - y0), evenOdd, subSamples);

        for (var py = y0; py < y1; py++)
        {
            var row = coverage.AsSpan(py * width + x0, x1 - x0);
            for (var px = 0; px < row.Length; px++)
                if (row[px] > 1f) row[px] = 1f;
        }
        return true;
    }

    // ---- The sweep ----------------------------------------------------------

    /// <summary>This thread's sweep at the default sub-sample count; another count gets a sweep of its own.</summary>
    [ThreadStatic] private static PolygonRasterizer? _sweep;

    /// <summary>
    /// A sweep starts every fill from clean edges and an empty active list; only its row buffer relies on being zero
    /// between calls, which a throw inside the fill would break. So a fill that throws drops this thread's sweep and
    /// the next call makes a new one.
    /// </summary>
    private static void Fill(ContourCollector path, CoverageMask target, bool evenOdd, int subSamples)
    {
        if (subSamples != DefaultSubSamples)
        {
            new PolygonRasterizer(subSamples).FillInto(target, path.Points, path.ContourStarts, evenOdd);
            return;
        }
        var sweep = _sweep ??= new PolygonRasterizer(DefaultSubSamples);
        try
        {
            sweep.FillInto(target, path.Points, path.ContourStarts, evenOdd);
        }
        catch
        {
            _sweep = null;
            throw;
        }
    }

    // ---- Contour collector (IGlyphSink) ------------------------------------

    /// <summary>
    /// The path as straight contours in pixels: curves cut at the flatness, each contour's points in order, as
    /// <see cref="PolygonRasterizer"/> takes them. A contour is closed by the sweep, from its last point to its first;
    /// one that ends at its start gains only an edge of no length, which crosses no scanline.
    /// </summary>
    private sealed class ContourCollector : IGlyphSink
    {
        // Flat x,y pairs, and where each contour starts in pairs.
        private float[] _points = new float[128];
        private int _pointCount;
        private int[] _starts = new int[8];
        private int _contourCount;

        /// <summary>The straight pieces the path was cut into; none means there is nothing to fill.</summary>
        public int EdgeCount { get; private set; }

        public ReadOnlySpan<float> Points => _points.AsSpan(0, _pointCount * 2);
        public ReadOnlySpan<int> ContourStarts => _starts.AsSpan(0, _contourCount);

        // The box of the pieces, which a lone MoveTo does not widen.
        public float MinX { get; private set; } = float.PositiveInfinity;
        public float MinY { get; private set; } = float.PositiveInfinity;
        public float MaxX { get; private set; } = float.NegativeInfinity;
        public float MaxY { get; private set; } = float.NegativeInfinity;

        private readonly float _scale;
        private readonly float _offsetX;
        // _offsetY is the bitmap-y of font's y=0; with the y-flip the
        // transformed pixel-y is (offsetY - fontY * scale).
        private readonly float _offsetY;
        private float _curX, _curY;

        // -1 for a font outline (y up, so it is flipped onto the bitmap), +1 for a path that is already y down.
        private readonly float _ySign;

        // A curve is cut until its control points are within this of the chord, squared: 0.25 px for a glyph, which
        // has always been the value, and finer for a scene, whose shapes are large and are compared with exact ones.
        private readonly float _flatnessSq;

        public ContourCollector(float scale, float offsetX, float offsetY, bool flipY = true, float flatness = 0.25f)
        {
            _scale = scale;
            _offsetX = offsetX;
            _offsetY = offsetY;
            _ySign = flipY ? -1f : 1f;
            _flatnessSq = flatness * flatness;
        }

        public void MoveTo(float x, float y)
            => StartContour(x * _scale + _offsetX, _offsetY + _ySign * (y * _scale));

        public void LineTo(float x, float y)
        {
            var nx = x * _scale + _offsetX;
            var ny = _offsetY + _ySign * (y * _scale);
            AddEdge(_curX, _curY, nx, ny);
            _curX = nx;
            _curY = ny;
        }

        public void QuadTo(float cx, float cy, float x, float y)
        {
            var ncx = cx * _scale + _offsetX;
            var ncy = _offsetY + _ySign * (cy * _scale);
            var nx = x * _scale + _offsetX;
            var ny = _offsetY + _ySign * (y * _scale);
            Subdivide(_curX, _curY, ncx, ncy, nx, ny, depth: 0);
            _curX = nx;
            _curY = ny;
        }

        public void CubicTo(float c1x, float c1y, float c2x, float c2y, float x, float y)
        {
            var nc1x = c1x * _scale + _offsetX;
            var nc1y = _offsetY + _ySign * (c1y * _scale);
            var nc2x = c2x * _scale + _offsetX;
            var nc2y = _offsetY + _ySign * (c2y * _scale);
            var nx = x * _scale + _offsetX;
            var ny = _offsetY + _ySign * (y * _scale);
            SubdivideCubic(_curX, _curY, nc1x, nc1y, nc2x, nc2y, nx, ny, depth: 0);
            _curX = nx;
            _curY = ny;
        }

        /// <summary>
        /// Ends the contour, which the sweep closes. A path that draws on without a MoveTo carries on from where this
        /// contour began, as a contour of its own: that is what drawing after a close means.
        /// </summary>
        public void Close()
        {
            if (_contourCount == 0) return;
            var start = _starts[_contourCount - 1];
            StartContour(_points[start * 2], _points[start * 2 + 1]);
        }

        /// <summary>
        /// A contour from (px, py), in pixels. The contour before it ends there, closed by the sweep even when the
        /// path did not close it: a fill closes every contour. One that got no piece is replaced, as it fills nothing.
        /// </summary>
        private void StartContour(float px, float py)
        {
            if (_contourCount > 0 && _pointCount - _starts[_contourCount - 1] == 1)
            {
                _pointCount--;
            }
            else
            {
                if (_contourCount == _starts.Length) Array.Resize(ref _starts, _starts.Length * 2);
                _starts[_contourCount++] = _pointCount;
            }
            AddPoint(px, py);
            _curX = px;
            _curY = py;
        }

        private void Subdivide(float x0, float y0, float cx, float cy,
            float x1, float y1, int depth)
        {
            // Flatness: control point's perpendicular squared distance to chord.
            var dx = x1 - x0;
            var dy = y1 - y0;
            var cross = (cx - x0) * dy - (cy - y0) * dx;
            var lenSq = dx * dx + dy * dy;
            // Threshold ~ 0.25 pixel² perpendicular distance.
            if (depth >= 16 || cross * cross <= _flatnessSq * lenSq + 0.16f * _flatnessSq)
            {
                AddEdge(x0, y0, x1, y1);
                return;
            }
            var mx0 = (x0 + cx) * 0.5f;
            var my0 = (y0 + cy) * 0.5f;
            var mx1 = (cx + x1) * 0.5f;
            var my1 = (cy + y1) * 0.5f;
            var mx = (mx0 + mx1) * 0.5f;
            var my = (my0 + my1) * 0.5f;
            Subdivide(x0, y0, mx0, my0, mx, my, depth + 1);
            Subdivide(mx, my, mx1, my1, x1, y1, depth + 1);
        }

        // Recursive midpoint subdivision of a cubic Bézier into line segments.
        // Same flatness threshold as the quadratic path.
        private void SubdivideCubic(float x0, float y0,
            float c1x, float c1y, float c2x, float c2y,
            float x1, float y1, int depth)
        {
            var dx = x1 - x0;
            var dy = y1 - y0;
            var cross1 = (c1x - x0) * dy - (c1y - y0) * dx;
            var cross2 = (c2x - x0) * dy - (c2y - y0) * dx;
            var lenSq = dx * dx + dy * dy;
            var maxCrossSq = MathF.Max(cross1 * cross1, cross2 * cross2);
            if (depth >= 18 || maxCrossSq <= _flatnessSq * lenSq + 0.16f * _flatnessSq)
            {
                AddEdge(x0, y0, x1, y1);
                return;
            }
            // de Casteljau split at t = 0.5
            var p01x = (x0 + c1x) * 0.5f;
            var p01y = (y0 + c1y) * 0.5f;
            var p12x = (c1x + c2x) * 0.5f;
            var p12y = (c1y + c2y) * 0.5f;
            var p23x = (c2x + x1) * 0.5f;
            var p23y = (c2y + y1) * 0.5f;
            var p012x = (p01x + p12x) * 0.5f;
            var p012y = (p01y + p12y) * 0.5f;
            var p123x = (p12x + p23x) * 0.5f;
            var p123y = (p12y + p23y) * 0.5f;
            var midx = (p012x + p123x) * 0.5f;
            var midy = (p012y + p123y) * 0.5f;
            SubdivideCubic(x0, y0, p01x, p01y, p012x, p012y, midx, midy, depth + 1);
            SubdivideCubic(midx, midy, p123x, p123y, p23x, p23y, x1, y1, depth + 1);
        }

        /// <summary>A piece from the current point, which the contour already ends at, to (x1, y1).</summary>
        private void AddEdge(float x0, float y0, float x1, float y1)
        {
            // Drawing with no MoveTo starts a contour where the pen is, at the origin.
            if (_contourCount == 0) StartContour(x0, y0);
            AddPoint(x1, y1);
            EdgeCount++;

            if (x0 < MinX) MinX = x0;
            if (x1 < MinX) MinX = x1;
            if (x0 > MaxX) MaxX = x0;
            if (x1 > MaxX) MaxX = x1;
            if (y0 < MinY) MinY = y0;
            if (y1 < MinY) MinY = y1;
            if (y0 > MaxY) MaxY = y0;
            if (y1 > MaxY) MaxY = y1;
        }

        private void AddPoint(float x, float y)
        {
            if (_pointCount * 2 == _points.Length) Array.Resize(ref _points, _points.Length * 2);
            _points[_pointCount * 2] = x;
            _points[_pointCount * 2 + 1] = y;
            _pointCount++;
        }

        public void Offset(float dx, float dy)
        {
            var points = _points.AsSpan(0, _pointCount * 2);
            for (var i = 0; i < points.Length; i += 2)
            {
                points[i] += dx;
                points[i + 1] += dy;
            }
            MinX += dx; MaxX += dx;
            MinY += dy; MaxY += dy;
        }
    }
}
