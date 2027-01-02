// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.InteropServices;

namespace Axiotypic.Drawing.Raster;

/// <summary>Fills one band using eight equally spaced scanlines and eight samples across each pixel.</summary>
internal sealed class Scanlines(int width, WorkLimit limit, CancellationToken cancellationToken)
{
    internal const int Samples = 8;

    private readonly List<Shape.Edge> _active = [];
    private readonly List<Crossing> _crossings = [];
    private readonly int[] _delta = new int[width + 2];

    // The change in winding at each sample of a row, and a bit for each sample that has one. Most pictures need neither.
    private int[]? _turns;
    private ulong[]? _turned;
    private int _left;
    private int _right;

    /// <summary>Gets the number of edges on a scanline from which counting the crossings beats sorting them.</summary>
    /// <remarks>A wide row needs more, because counting looks along all of it. The result is the same either way.</remarks>
    internal int ManyCrossings { get; init; } = Math.Max(64, width / 128);

    internal void Paint(Span<Vector4> pixels, int top, Shape shape, PointD offset, Clip? clip, Vector4 source)
    {
        var edges = shape.Edges;
        var bottom = top + (pixels.Length / width);
        if (edges.Count == 0 || shape.Bottom + offset.Y <= top || edges[0].Top + offset.Y >= bottom)
        {
            return;
        }

        _active.Clear();
        limit.Scan(edges.Count);
        var next = 0;
        var start = (int)Math.Max(top, Math.Floor(edges[0].Top + offset.Y));
        var stop = (int)Math.Min(bottom, Math.Ceiling(shape.Bottom + offset.Y));
        // Vertical edges starting and ending on row boundaries give identical spans on every subrow.
        var repeats = shape.ConstantAcrossRow && double.IsInteger(offset.Y) && clip is null ? Samples : 1;
        // Move distant origins to the page before sampling. Leave a small offset on the other
        // axis for the sample calculation, since adding it to a distant endpoint can erase it.
        var moveX = Shape.Edge.IsDistant(offset.X);
        var moveY = Shape.Edge.IsDistant(offset.Y);
        var translate = moveX || moveY;
        PointD move = default;
        if (translate)
        {
            move = new(moveX ? offset.X : 0, moveY ? offset.Y : 0);
            offset = new(moveX ? 0 : offset.X, moveY ? 0 : offset.Y);
        }

        var nextTop = edges[0].Top + move.Y;
        for (var row = start; row < stop; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _left = width;
            _right = 0;
            for (var sample = 0; sample < Samples; sample += repeats)
            {
                var y = row + ((sample + 0.5) / Samples);
                var local = y - offset.Y;
                while (nextTop <= local)
                {
                    var edge = edges[next++];
                    nextTop = next < edges.Count ? edges[next].Top + move.Y : double.PositiveInfinity;
                    if (translate)
                    {
                        edge = edge.Translate(move);
                    }

                    if (edge.Bottom > local)
                    {
                        _active.Add(edge);
                    }
                }

                var (left, right) = Window(clip, y, width, limit);
                if (left < right)
                {
                    Accumulate(local, offset.X, left, right, shape.Rule);
                }
            }

            Blend(pixels.Slice((row - top) * width, width), source, repeats);
        }
    }

    internal static Vector4 Color(Rgba32 color)
    {
        var opacity = color.A / 255f;
        return new(color.R / 255f * opacity, color.G / 255f * opacity, color.B / 255f * opacity, opacity);
    }

    internal static int Index(double x, int left, int right, bool exclusive = false)
    {
        // Clamp in floating point before converting a distant intersection to an integer.
        var scaled = (x * Samples) - 0.5;
        var index = exclusive ? Math.Floor(scaled) + 1 : Math.Ceiling(scaled);
        return (int)Math.Clamp(index, left, right);
    }

    /// <summary>Finds the samples of a scanline that a clip and all its parents let through.</summary>
    internal static (int Left, int Right) Window(Clip? clip, double y, int width, WorkLimit limit)
    {
        var left = 0;
        var right = width * Samples;
        for (var current = clip; current is not null && left < right; current = current.Parent)
        {
            limit.Scan(1);
            var inverse = current.Inverse;
            var area = current.Area;
            Intersect(inverse.M11, (inverse.M21 * y) + inverse.OffsetX, area.X, area.Right, ref left, ref right);
            Intersect(inverse.M12, (inverse.M22 * y) + inverse.OffsetY, area.Y, area.Bottom, ref left, ref right);
        }

        return (left, right);
    }

    /// <summary>Paints over a pixel that has some of its 64 samples covered.</summary>
    internal static void Blend(ref Vector4 pixel, Vector4 source, int covered)
    {
        if (covered > 0)
        {
            var paint = source * (covered * (1f / (Samples * Samples)));
            pixel = paint + (pixel * (1 - paint.W));
        }
    }

    private static void Intersect(double slope, double intercept, double min, double max, ref int left, ref int right)
    {
        // Solve min <= slope * x + intercept < max for the centers of samples along this row.
        if (slope > 0)
        {
            left = Index((min - intercept) / slope, left, right);
            right = Index((max - intercept) / slope, left, right);
        }
        else if (slope < 0)
        {
            left = Index((max - intercept) / slope, left, right, true);
            right = Index((min - intercept) / slope, left, right, true);
        }
        else if (intercept < min || intercept >= max)
        {
            right = left;
        }
    }

    private void Accumulate(double y, double offset, int left, int right, FillRule rule)
    {
        _crossings.Clear();
        limit.Scan(_active.Count + 1);
        if (_active.Count >= ManyCrossings && _turns is null)
        {
            // The list can still hold edges that ended above this scanline. Do not create the counters for those.
            RemoveEnded(y);
        }

        if (_active.Count >= ManyCrossings)
        {
            Count(y, offset, left, right, rule);
            return;
        }

        for (var i = _active.Count - 1; i >= 0; i--)
        {
            var edge = _active[i];
            if (edge.Bottom <= y)
            {
                _active[i] = _active[^1];
                _active.RemoveAt(_active.Count - 1);
                continue;
            }

            _crossings.Add(new(Index(edge.At(y) + offset, left, right), edge.Direction));
        }

        var crossings = CollectionsMarshal.AsSpan(_crossings);
        crossings.Sort(static (a, b) => a.X.CompareTo(b.X));
        var winding = 0;
        var start = 0;
        foreach (var crossing in crossings)
        {
            var inside = winding != 0;
            winding = rule == FillRule.NonZero ? winding + crossing.Direction : winding ^ 1;
            if (!inside)
            {
                start = crossing.X;
            }
            else if (winding == 0 && crossing.X > start)
            {
                Cover(start, crossing.X);
            }
        }
    }

    private void RemoveEnded(double y)
    {
        for (var i = _active.Count - 1; i >= 0; i--)
        {
            if (_active[i].Bottom <= y)
            {
                _active[i] = _active[^1];
                _active.RemoveAt(_active.Count - 1);
            }
        }
    }

    /// <summary>Finds the same spans as sorting the crossings, in a time that grows only in proportion to their number.</summary>
    /// <remarks>
    /// Crossings at the same sample can be added up. A span that ends there and another that starts there cover the same
    /// samples as one that carries on.
    /// </remarks>
    private void Count(double y, double offset, int left, int right, FillRule rule)
    {
        var turns = _turns ??= new int[(width * Samples) + 1];
        var turned = _turned ??= new ulong[(turns.Length + 63) / 64];
        for (var i = _active.Count - 1; i >= 0; i--)
        {
            var edge = _active[i];
            if (edge.Bottom <= y)
            {
                _active[i] = _active[^1];
                _active.RemoveAt(_active.Count - 1);
                continue;
            }

            var x = Index(edge.At(y) + offset, left, right);
            turns[x] += edge.Direction;
            turned[x / 64] |= 1UL << (x % 64);
        }

        var winding = 0;
        var start = 0;
        for (var word = left / 64; word <= right / 64; word++)
        {
            var bits = turned[word];
            turned[word] = 0;
            for (; bits != 0; bits &= bits - 1)
            {
                var x = (word * 64) + BitOperations.TrailingZeroCount(bits);
                var inside = winding != 0;

                // Each crossing adds or subtracts one, so their sum is odd exactly when their number is.
                winding += turns[x];
                turns[x] = 0;
                if (rule == FillRule.EvenOdd)
                {
                    winding &= 1;
                }

                if (!inside)
                {
                    start = x;
                }
                else if (winding == 0)
                {
                    Cover(start, x);
                }
            }
        }
    }

    private void Cover(int start, int end)
    {
        Change(start, 1);
        Change(end, -1);
        _left = Math.Min(_left, start / Samples);
        _right = Math.Max(_right, (end + Samples - 1) / Samples);
    }

    private void Change(int x, int sign)
    {
        // A span adds eight samples to each whole pixel. Split the change at each end over two pixels.
        var pixel = x / Samples;
        var part = x % Samples;
        _delta[pixel] += sign * (Samples - part);
        _delta[pixel + 1] += sign * part;
    }

    private void Blend(Span<Vector4> row, Vector4 source, int repeats)
    {
        if (_left >= _right)
        {
            return;
        }

        limit.Scan(_right - _left);
        var covered = 0;
        for (var x = _left; x < _right; x++)
        {
            covered += _delta[x];
            Blend(ref row[x], source, covered * repeats);
        }

        _delta.AsSpan(_left, _right - _left + 2).Clear();
    }

    private readonly record struct Crossing(int X, int Direction);
}

internal sealed record Clip(RectD Area, Affine2D Inverse, Clip? Parent);
