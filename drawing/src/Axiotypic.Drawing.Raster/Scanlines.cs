// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.InteropServices;

namespace Axiotypic.Drawing.Raster;

/// <summary>Fills one band using eight equally spaced scanlines and eight samples across each pixel.</summary>
internal sealed class Scanlines(int width, WorkLimit limit, CancellationToken cancellationToken)
{
    private const int Samples = 8;
    private readonly List<Shape.Edge> _active = [];
    private readonly List<Crossing> _crossings = [];
    private readonly int[] _delta = new int[width + 2];
    private readonly int[] _winding = new int[(width * Samples) + 1];
    private readonly ulong[] _touched = new ulong[((width * Samples) / 64) + 1];
    private ulong[]? _mask; private int _maskRow, _words;
    private int _left;
    private int _right;

    internal void Paint(Span<Vector4> pixels, int top, Shape shape, PointD offset, Clip? clip, Vector4 source)
    {
        var edges = shape.Edges;
        var bottom = top + (_mask is null ? pixels.Length / width : _maskRows);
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
        var repeats = _mask is null && shape.ConstantAcrossRow && double.IsInteger(offset.Y) && clip is null ? Samples : 1;
        for (var row = start; row < stop; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _left = width;
            _right = 0;
            for (var sample = 0; sample < Samples; sample += repeats)
            {
                var y = row + ((sample + 0.5) / Samples);
                var local = y - offset.Y; _maskRow = ((row - _maskTop) * Samples) + sample;
                while (next < edges.Count && edges[next].Top <= local)
                {
                    var edge = edges[next++];
                    if (edge.Bottom > local)
                    {
                        _active.Add(edge);
                    }
                }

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

                if (left < right)
                {
                    Accumulate(local, offset.X, left, right, shape.Rule);
                }
            }

            if (_mask is null) Blend(pixels.Slice((row - top) * width, width), source, repeats);
        }
    }

    internal static Vector4 Color(Rgba32 color)
    {
        var opacity = color.A / 255f;
        return new(color.R / 255f * opacity, color.G / 255f * opacity, color.B / 255f * opacity, opacity);
    }

    private static int Index(double x, int left, int right, bool exclusive = false)
    {
        // Clamp in floating point before converting a distant intersection to an integer.
        var scaled = (x * Samples) - 0.5;
        var index = exclusive ? Math.Floor(scaled) + 1 : Math.Ceiling(scaled);
        return (int)Math.Clamp(index, left, right);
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

        if (Flags.Bucket && _crossings.Count > 48) { Count(rule); return; }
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
                Span(start, crossing.X);
            }
        }
    }

    private void Count(FillRule rule)
    {
        foreach (ref readonly var c in CollectionsMarshal.AsSpan(_crossings)) { _winding[c.X] += rule == FillRule.NonZero ? c.Direction : 1; _touched[c.X >> 6] |= 1UL << c.X; }
        int winding = 0, start = 0;
        for (var w = 0; w < _touched.Length; w++)
        {
            var bits = _touched[w]; _touched[w] = 0;
            while (bits != 0)
            {
                var x = (w << 6) + BitOperations.TrailingZeroCount(bits); bits &= bits - 1;
                var inside = winding != 0; winding = rule == FillRule.NonZero ? winding + _winding[x] : (winding + _winding[x]) & 1; _winding[x] = 0;
                if (!inside) start = x; else if (winding == 0 && x > start) Span(start, x);
            }
        }
    }

    private void Span(int start, int end)
    {
        if (_mask is { } mask)
        {
            var row = mask.AsSpan(_maskRow * _words, _words); int a = start >> 6, b = (end - 1) >> 6; var first = ulong.MaxValue << start; var last = ulong.MaxValue >> (63 - ((end - 1) & 63));
            if (a == b) row[a] |= first & last; else { row[a] |= first; row[(a + 1)..b].Fill(ulong.MaxValue); row[b] |= last; }
            return;
        }
        Change(start, 1); Change(end, -1); _left = Math.Min(_left, start / Samples); _right = Math.Max(_right, (end + Samples - 1) / Samples);
    }

    // Coverage of one long stroke for as many rows as the cap allows, a bit for each sample.
    internal sealed class Tile { internal ulong[] Bits = []; internal int Top, Rows; }

    internal void PaintParts(Span<Vector4> pixels, int top, int height, Tile tile, Path2D path, Affine2D transform, Pen pen, Clip? clip, Vector4 source)
    {
        var rows = pixels.Length / width; _words = ((width * Samples) + 63) / 64;
        if (top >= tile.Top + tile.Rows)
        {
            var fit = (int)Math.Min(height - top, Flags.Cap / (_words * 8L * Samples));
            tile.Top = top; tile.Rows = fit >= height - top ? height - top : Math.Max(rows, fit / rows * rows); // whole bands
            var size = _words * tile.Rows * Samples; if (tile.Bits.Length < size) tile.Bits = new ulong[size]; else tile.Bits.AsSpan(0, size).Clear();
            (_mask, _maskTop, _maskRows) = (tile.Bits, tile.Top, tile.Rows); Flags.Passes++;
            try { Shape.Create(path, transform, pen, limit, part => { Flags.Peak = Math.Max(Flags.Peak, part.Edges.Count); Paint(default, tile.Top, part, default, clip, source); }, tile.Top, tile.Top + tile.Rows); }
            finally { _mask = null; }
        }
        var mask = tile.Bits; var first = (top - tile.Top) * Samples;
        for (var r = 0; r < rows; r++)
        {
            limit.Scan(width);
            var lines = mask.AsSpan((first + (r * Samples)) * _words, Samples * _words);
            for (var w = 0; w < _words; w++)
            {
                var any = 0UL; for (var k = 0; k < Samples; k++) any |= lines[(k * _words) + w];
                if (any == 0) continue;
                for (var x = w * 8; x < Math.Min(width, (w * 8) + 8); x++)
                {
                    var covered = 0; for (var k = 0; k < Samples; k++) covered += BitOperations.PopCount((byte)(lines[(k * _words) + w] >> ((x & 7) * 8)));
                    if (covered > 0) { var paint = source * (covered * (1f / 64)); ref var p = ref pixels[(r * width) + x]; p = paint + (p * (1 - paint.W)); }
                }
            }
        }
    }
    private int _maskTop, _maskRows;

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
            if (covered > 0)
            {
                var paint = source * (covered * repeats * (1f / (Samples * Samples)));
                row[x] = paint + (row[x] * (1 - paint.W));
            }
        }

        _delta.AsSpan(_left, _right - _left + 2).Clear();
    }

    private readonly record struct Crossing(int X, int Direction);
}

internal sealed record Clip(RectD Area, Affine2D Inverse, Clip? Parent);
