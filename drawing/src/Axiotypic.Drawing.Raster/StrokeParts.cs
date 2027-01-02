// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

namespace Axiotypic.Drawing.Raster;

/// <summary>Keeps the segments, joins and caps of a long stroke, and finds their edges only while it paints them.</summary>
/// <remarks>
/// A list of edges often needs about 24 for a segment and a sharp round join. Every part winds the same way, so the stroke covers
/// a sample when any part does, whatever the order.
/// </remarks>
internal sealed class StrokeParts
{
    /// <summary>The fewest points of a path for which this is used. Shorter paths keep a list of edges.</summary>
    internal const int MinimumPoints = 256;

    // Every part with any height has at least two nonhorizontal edges when it is drawn as edges. It takes no more memory than they do.
    private const int EdgesPerPart = 2;

    // Turning the radius and making an edge takes about as long as finding this many crossings.
    private const int WorkPerStep = 4;

    // A power of two.
    private const int Passes = 64;

    // Far below the magnitude at which a double loses the position inside a pixel.
    private const double FarthestCoordinate = 1L << 32;

    // Rounding moves a corner by less than this when no coordinate is farther away than that.
    private const double Slack = 1.0 / 1024;

    private readonly Affine2D _transform;
    private readonly WorkLimit _limit;
    private readonly VectorD _reach;
    private readonly List<Bar> _bars = [];
    private readonly List<Arc> _arcs = [];

    private StrokeParts(Affine2D transform, VectorD reach, WorkLimit limit)
    {
        _transform = transform;
        _reach = reach;
        _limit = limit;
    }

    /// <summary>Makes an empty list for a stroke that has many points and no extreme coordinates.</summary>
    internal static StrokeParts? TryCreate(Path2D path, Affine2D transform, Pen pen, int minimumPoints, WorkLimit limit)
    {
        if (path.Points.Length < minimumPoints)
        {
            return null;
        }

        if (transform is { M12: 0, M22: 0 })
        {
            // Everything is level. There are no edges, so there is nothing to keep either.
            return null;
        }

        // The pen covers an ellipse on the page. These are half its width and half its height.
        var radius = pen.Width / 2;
        var reach = new VectorD(
            radius * double.Hypot(transform.M11, transform.M21), radius * double.Hypot(transform.M12, transform.M22));
        var miter = pen.Join == LineJoin.Miter ? pen.MiterLimit : 1;

        // The sum of the sizes also bounds what is lost when two large terms cancel. The square root of two allows for
        // the corner of a square cap.
        var farthest = (Math.Sqrt(2) * miter * (reach.X + reach.Y)) + Math.Abs(transform.OffsetX) + Math.Abs(transform.OffsetY);
        foreach (var point in path.Points)
        {
            limit.Step();
            var x = Math.Abs(point.X * transform.M11) + Math.Abs(point.Y * transform.M21);
            var y = Math.Abs(point.X * transform.M12) + Math.Abs(point.Y * transform.M22);
            if (!(farthest + x + y < FarthestCoordinate))
            {
                return null;
            }
        }

        return new(transform, reach, limit);
    }

    internal void AddBar(PointD a, PointD b, VectorD normal)
    {
        Count();
        var (from, to) = (_transform.Transform(a).Y, _transform.Transform(b).Y);
        var margin = _reach.Y + Slack;
        _bars.Add(new(a, b, normal, Math.Min(from, to) - margin, Math.Max(from, to) + margin));
    }

    /// <summary>Adds the sector of a round join or cap, or the triangle of a bevel if there are no steps.</summary>
    internal void AddFan(PointD center, VectorD start, VectorD end, double angle, int steps)
    {
        var y = _transform.Transform(center).Y;
        if (steps < 2 && y == _transform.Transform(center + start).Y && y == _transform.Transform(center + end).Y)
        {
            // The corners of this triangle are level, for example where an upright line turns straight back. It covers
            // nothing and has no edges to count.
            return;
        }

        Count();
        var margin = _reach.Y + Slack;
        _arcs.Add(new(center, start, end, angle, steps, y - margin, y + margin));
    }

    internal void AddMiter(PointD center, VectorD start, VectorD end, double length)
    {
        Count();
        var y = _transform.Transform(center).Y;
        var tip = _transform.Transform(center + ((start + end) * length)).Y;
        var margin = _reach.Y + Slack;
        _arcs.Add(new(center, start, end, length, Arc.Miter, Math.Min(y, tip) - margin, Math.Max(y, tip) + margin));
    }

    internal void Paint(SampleMask mask)
    {
        // The mask skips what is covered already, so cover as much as possible early. Segments come before the joins that
        // they hide. Each pass is spread over the whole path. If the segments of a dense line came in the order of the path,
        // one side of each would always face a part of the page that none has reached.
        var bars = CollectionsMarshal.AsSpan(_bars);
        for (var pass = 0; pass < Passes; pass++)
        {
            for (var i = Reverse(pass); i < bars.Length; i += Passes)
            {
                Paint(bars[i], mask);
            }
        }

        foreach (ref readonly var arc in CollectionsMarshal.AsSpan(_arcs))
        {
            Paint(arc, mask);
        }

        static int Reverse(int pass)
        {
            // Turning round the six bits of the pass puts each one halfway between two that came before it.
            var result = 0;
            for (var bit = 1; bit < Passes; bit <<= 1)
            {
                result = (result << 1) | ((pass & bit) == 0 ? 0 : 1);
            }

            return result;
        }
    }

    private void Paint(in Bar bar, SampleMask mask)
    {
        mask.Work(1);
        if (mask.IsInBand(bar.Top, bar.Bottom))
        {
            mask.Bar(
                _transform.Transform(bar.A - bar.Normal), _transform.Transform(bar.B - bar.Normal),
                _transform.Transform(bar.B), _transform.Transform(bar.B + bar.Normal),
                _transform.Transform(bar.A + bar.Normal), _transform.Transform(bar.A));
        }
    }

    private void Paint(in Arc arc, SampleMask mask)
    {
        mask.Work(1);
        if (!mask.IsInBand(arc.Top, arc.Bottom))
        {
            return;
        }

        var outline = new Outline(mask, _transform);
        if (arc.Steps == Arc.Miter)
        {
            Stroke.Miter(outline, arc.Center, arc.Start, arc.End, arc.Angle);
            mask.Close();
            return;
        }

        var x = _transform.Transform(arc.Center).X;
        if (!mask.IsCovered(x - _reach.X - Slack, x + _reach.X + Slack, arc.Top, arc.Bottom))
        {
            mask.Work(WorkPerStep * arc.Steps);
            Stroke.Fan(outline, arc.Center, arc.Start, arc.End, arc.Angle, arc.Steps);
            mask.Close();
        }
    }

    private void Count()
    {
        _limit.Step();
        for (var i = 0; i < EdgesPerPart; i++)
        {
            _limit.Edge();
        }
    }

    private readonly record struct Bar(PointD A, PointD B, VectorD Normal, double Top, double Bottom);

    // For a miter, the angle holds the length of the spike instead.
    private readonly record struct Arc(PointD Center, VectorD Start, VectorD End, double Angle, int Steps, double Top, double Bottom)
    {
        internal const int Miter = -1;
    }

    private readonly struct Outline(SampleMask mask, Affine2D transform) : IOutline
    {
        public void Add(PointD a, PointD b)
        {
            mask.Add(transform.Transform(a), transform.Transform(b));
        }
    }
}
