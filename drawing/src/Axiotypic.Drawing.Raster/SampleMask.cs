// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.Intrinsics;

namespace Axiotypic.Drawing.Raster;

/// <summary>Holds one bit for each sample of a band, so that covering a sample again costs little and changes nothing.</summary>
/// <remarks>It takes the same samples as <see cref="Scanlines"/>. Each outline must be convex.</remarks>
internal sealed class SampleMask
{
    private const int Samples = Scanlines.Samples;

    // A block is 8 by 1 pixels. It has one word for each scanline, and the first sample is the lowest bit.
    private const int BlockWidth = 8;
    private const int BlockSamples = BlockWidth * Samples;
    private const byte Partial = 1;
    private const byte Full = 2;

    private readonly int _width;
    private readonly int _columns;
    private readonly WorkLimit _limit;
    private readonly CancellationToken _cancellationToken;
    private readonly ulong[] _blocks;

    // The samples of the last block that lie past the end of the row. They never need covering.
    private readonly ulong _beyond;

    // One state for each block. Blocks above each other are neighbors, so that a steep segment can pass many at once.
    private readonly byte[] _states;
    private readonly int _stride;

    // The columns from the first block to the last with a covered sample in each row.
    private readonly int[] _firstColumn;
    private readonly int[] _lastColumn;

    // The samples that the current outline covers on each scanline of the band.
    private readonly int[] _from;
    private readonly int[] _to;
    private int _firstLine = int.MaxValue;
    private int _lastLine;

    private int _top;
    private int _rows;
    private int _work;

    internal SampleMask(int width, int rows, WorkLimit limit, CancellationToken cancellationToken)
    {
        _width = width;
        _columns = (width + BlockWidth - 1) / BlockWidth;
        _limit = limit;
        _cancellationToken = cancellationToken;
        _beyond = ~Bits(_columns - 1, 0, width * Samples);
        _blocks = new ulong[_columns * rows * Samples];
        _states = new byte[_columns * rows];
        _stride = rows;
        _firstColumn = new int[rows];
        _lastColumn = new int[rows];
        _firstColumn.AsSpan().Fill(int.MaxValue);
        _from = new int[rows * Samples];
        _to = new int[rows * Samples];
        _from.AsSpan().Fill(int.MaxValue);
    }

    internal void Paint(Span<Vector4> pixels, int top, StrokeParts parts, Clip? clip, Vector4 source)
    {
        _top = top;
        _rows = pixels.Length / _width;
        parts.Paint(this);
        Blend(pixels, clip, source);
    }

    /// <summary>Counts work toward the limit, and lets the caller cancel however few parts that work belongs to.</summary>
    internal void Work(int count)
    {
        _limit.Scan(count);
        _work += count;
        if (_work >= 4096)
        {
            _work = 0;
            _cancellationToken.ThrowIfCancellationRequested();
        }
    }

    internal bool IsInBand(double top, double bottom)
    {
        return bottom > _top && top < _top + _rows;
    }

    /// <summary>Tests whether the part of a rectangle inside the band has every sample covered already.</summary>
    internal bool IsCovered(double left, double right, double top, double bottom)
    {
        if (right <= 0 || left >= _width)
        {
            return true;
        }

        var last = (int)Math.Min(_rows - 1, Math.Floor(bottom) - _top);
        for (var row = (int)Math.Max(0, Math.Floor(top) - _top); row <= last; row++)
        {
            if (!IsFull(row, left, right))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Adds a side of the current outline.</summary>
    internal void Add(PointD a, PointD b)
    {
        if (Shape.Edge.TryCreate(a, b) is { } edge)
        {
            Add(edge, 0, _rows * Samples);
        }
    }

    /// <summary>Covers the samples inside the current outline and starts another.</summary>
    internal void Close()
    {
        if (_firstLine >= _lastLine)
        {
            return;
        }

        Work(2 * (_lastLine - _firstLine));
        var end = (_lastLine + Samples - 1) / Samples;
        for (var row = _firstLine / Samples; row < end; row++)
        {
            Cover(row, _from.AsSpan(row * Samples, Samples), _to.AsSpan(row * Samples, Samples));
        }

        _from.AsSpan(_firstLine, _lastLine - _firstLine).Fill(int.MaxValue);
        _to.AsSpan(_firstLine, _lastLine - _firstLine).Clear();
        _firstLine = int.MaxValue;
        _lastLine = 0;
    }

    /// <summary>Covers a segment of a stroke. The corners follow its outline, with the ends of the center line.</summary>
    internal void Bar(PointD a0, PointD b0, PointD b, PointD b1, PointD a1, PointD a)
    {
        ReadOnlySpan<PointD> corners = [a0, b0, b, b1, a1, a];
        var (endTop, endBottom) = Range(a0.Y, a.Y, a1.Y);
        var (otherTop, otherBottom) = Range(b0.Y, b.Y, b1.Y);

        // Between its ends, a steep segment has only its two long sides.
        var middle = Math.Clamp(Math.Ceiling(Math.Min(endBottom, otherBottom)) - _top, 0, _rows);
        var stop = Math.Clamp(Math.Floor(Math.Max(endTop, otherTop)) - _top, 0, _rows);
        if (stop <= middle)
        {
            Trace(corners, 0, _rows);
            return;
        }

        Trace(corners, 0, (int)middle);
        Trace(corners, (int)stop, _rows);
        if (Shape.Edge.TryCreate(a0, b0) is { } first && Shape.Edge.TryCreate(b1, a1) is { } second)
        {
            CoverMiddle(first, second, (int)middle, (int)stop);
        }

        static (double Min, double Max) Range(double x, double y, double z)
        {
            return (Math.Min(Math.Min(x, y), z), Math.Max(Math.Max(x, y), z));
        }
    }

    private static int Line(double y, int top, int min, int max)
    {
        // The first scanline whose center is at or below y.
        return (int)Math.Clamp(Math.Ceiling((y * Samples) - 0.5) - ((double)top * Samples), min, max);
    }

    private static ulong Coverage(ReadOnlySpan<ulong> block)
    {
        // Count the bits of each byte in all eight words at once. A byte can hold the largest sum, 64.
        var bits = Vector512.Create<ulong>(block);
        var pairs = bits - ((bits >> 1) & Vector512.Create(0x5555555555555555UL));
        var fours = (pairs & Vector512.Create(0x3333333333333333UL)) + ((pairs >> 2) & Vector512.Create(0x3333333333333333UL));
        return Vector512.Sum((fours + (fours >> 4)) & Vector512.Create(0x0F0F0F0F0F0F0F0FUL));
    }

    private static ulong Bits(int column, int from, int to)
    {
        // The samples of a block from one position up to another, counted from the left of the page.
        var start = Math.Max(0, from - (column * BlockSamples));
        var end = Math.Min(BlockSamples, to - (column * BlockSamples));
        return start >= end ? 0 : (ulong.MaxValue << start) & (ulong.MaxValue >> (BlockSamples - end));
    }

    private double Center(int line)
    {
        return _top + ((line + 0.5) / Samples);
    }

    private bool IsFull(int row, double left, double right)
    {
        var first = (int)Math.Max(0, left) / BlockWidth;
        var last = (int)Math.Min(_width - 1, right) / BlockWidth;
        for (var column = first; column <= last; column++)
        {
            if (_states[(column * _stride) + row] != Full)
            {
                return false;
            }
        }

        return true;
    }

    private void Trace(ReadOnlySpan<PointD> corners, int row, int end)
    {
        var last = corners[^1];
        foreach (var corner in corners)
        {
            if (Shape.Edge.TryCreate(last, corner) is { } edge)
            {
                Add(edge, row * Samples, end * Samples);
            }

            last = corner;
        }

        Close();
    }

    private void Add(in Shape.Edge edge, int min, int max)
    {
        var first = Line(edge.Top, _top, min, max);
        var last = Line(edge.Bottom, _top, min, max);
        if (first >= last)
        {
            return;
        }

        _firstLine = Math.Min(_firstLine, first);
        _lastLine = Math.Max(_lastLine, last);
        var side = new Side(edge);
        for (var line = first; line < last; line++)
        {
            var x = side.Sample(Center(line), _width * Samples);
            _from[line] = Math.Min(_from[line], x);
            _to[line] = Math.Max(_to[line], x);
        }
    }

    private void CoverMiddle(in Shape.Edge first, in Shape.Edge second, int row, int end)
    {
        var (a, b) = (new Side(first), new Side(second));
        Work(end - row);
        while (row < end)
        {
            // The sides are straight, so their ends give the columns that a group of rows needs.
            var stop = Math.Min(end, row + 32);
            var (x0, x1, x2, x3) = (a.At(_top + row), a.At(_top + stop), b.At(_top + row), b.At(_top + stop));
            var left = Math.Min(Math.Min(x0, x1), Math.Min(x2, x3)) - Side.Slack;
            var right = Math.Max(Math.Max(x0, x1), Math.Max(x2, x3)) + Side.Slack;
            if (right > 0 && left < _width)
            {
                CoverRows(a, b, row, stop, (int)Math.Max(0, left) / BlockWidth, (int)Math.Min(_width - 1, right) / BlockWidth);
            }

            row = stop;
        }
    }

    private void CoverRows(in Side a, in Side b, int row, int end, int firstColumn, int lastColumn)
    {
        Span<int> from = stackalloc int[Samples];
        Span<int> to = stackalloc int[Samples];
        while (true)
        {
            // Skip the rows in which every block is full.
            var skipped = end - row;
            for (var column = firstColumn; column <= lastColumn && skipped > 0; column++)
            {
                var found = _states.AsSpan((column * _stride) + row, skipped).IndexOfAnyExcept(Full);
                skipped = found < 0 ? skipped : found;
            }

            row += skipped;
            if (row == end)
            {
                return;
            }

            Work(2 * Samples);
            for (var sample = 0; sample < Samples; sample++)
            {
                var center = Center((row * Samples) + sample);
                var x0 = a.Sample(center, _width * Samples);
                var x1 = b.Sample(center, _width * Samples);
                from[sample] = Math.Min(x0, x1);
                to[sample] = Math.Max(x0, x1);
            }

            Cover(row, from, to);
            row++;
        }
    }

    private void Cover(int row, ReadOnlySpan<int> from, ReadOnlySpan<int> to)
    {
        var (left, right) = (int.MaxValue, 0);
        for (var sample = 0; sample < Samples; sample++)
        {
            if (from[sample] < to[sample])
            {
                left = Math.Min(left, from[sample]);
                right = Math.Max(right, to[sample]);
            }
        }

        if (left >= right)
        {
            return;
        }

        var first = left / BlockSamples;
        var last = (right - 1) / BlockSamples;
        _firstColumn[row] = Math.Min(_firstColumn[row], first);
        _lastColumn[row] = Math.Max(_lastColumn[row], last);

        // A level segment crosses many blocks in which the same scanlines are covered from side to side.
        var inner = last - first >= 4 ? Inner.Create(from, to) : default;
        var changed = 0;
        for (var column = first; column <= last; column++)
        {
            ref var state = ref _states[(column * _stride) + row];
            if (state == Full)
            {
                continue;
            }

            changed++;
            var block = _blocks.AsSpan(((row * _columns) + column) * Samples, Samples);
            if (column >= inner.First && column < inner.End)
            {
                var covered = Vector512.Create<ulong>(block) | inner.Samples;
                covered.CopyTo(block);
                state = covered == Vector512<ulong>.AllBitsSet ? Full : Partial;
                continue;
            }

            var beyond = column == _columns - 1 ? _beyond : 0;
            var common = ulong.MaxValue;
            for (var sample = 0; sample < Samples; sample++)
            {
                common &= block[sample] |= Bits(column, from[sample], to[sample]);
            }

            state = (common | beyond) == ulong.MaxValue ? Full : Partial;
        }

        // Passing a full block takes far less time than adding to one.
        Work((2 * changed) + ((last - first) / 8));
    }

    private void Blend(Span<Vector4> pixels, Clip? clip, Vector4 source)
    {
        Span<int> from = stackalloc int[Samples];
        Span<int> to = stackalloc int[Samples];
        for (var row = 0; row < _rows; row++)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            var (column, last) = (_firstColumn[row], _lastColumn[row]);
            if (column > last)
            {
                continue;
            }

            (_firstColumn[row], _lastColumn[row]) = (int.MaxValue, 0);
            for (var sample = 0; clip is not null && sample < Samples; sample++)
            {
                (from[sample], to[sample]) = Scanlines.Window(clip, Center((row * Samples) + sample), _width, _limit);
            }

            var painted = pixels.Slice(row * _width, _width);
            for (; column <= last; column++)
            {
                ref var state = ref _states[(column * _stride) + row];
                if (state == 0)
                {
                    continue;
                }

                state = 0;
                var block = _blocks.AsSpan(((row * _columns) + column) * Samples, Samples);
                for (var sample = 0; clip is not null && sample < Samples; sample++)
                {
                    block[sample] &= Bits(column, from[sample], to[sample]);
                }

                var coverage = Coverage(block);
                block.Clear();
                var start = column * BlockWidth;
                var end = Math.Min(_width, start + BlockWidth);
                _limit.Scan(end - start);
                for (var x = start; x < end; x++, coverage >>= 8)
                {
                    Scanlines.Blend(ref painted[x], source, (int)(coverage & 0xFF));
                }
            }
        }
    }
    /// <summary>The blocks of a row in which each scanline is covered from side to side or not at all.</summary>
    private readonly record struct Inner(int First, int End, Vector512<ulong> Samples)
    {
        internal static Inner Create(ReadOnlySpan<int> from, ReadOnlySpan<int> to)
        {
            var (left, right) = (0, int.MaxValue);
            Span<ulong> samples = stackalloc ulong[SampleMask.Samples];
            for (var sample = 0; sample < samples.Length; sample++)
            {
                if (from[sample] < to[sample])
                {
                    left = Math.Max(left, from[sample]);
                    right = Math.Min(right, to[sample]);
                    samples[sample] = ulong.MaxValue;
                }
            }

            return new((left + BlockSamples - 1) / BlockSamples, right / BlockSamples, Vector512.Create<ulong>(samples));
        }
    }

    /// <summary>Finds samples along an edge with one division for the whole edge.</summary>
    private readonly struct Side(Shape.Edge edge)
    {
        /// <summary>More than the error of <see cref="At"/>, in pixels or samples, for the coordinates that a stroke can have here.</summary>
        internal const double Slack = 1.0 / 1024;

        private readonly double _slope = (edge.EndX - edge.X) / (edge.Bottom - edge.Top);

        internal double At(double y)
        {
            return edge.X + ((y - edge.Top) * _slope);
        }

        internal int Sample(double y, int end)
        {
            // Near the center of a sample, rounding could choose the other side from the scanlines. Ask the edge instead.
            var x = (At(y) * Samples) - 0.5;
            var next = Math.Ceiling(x);
            return next - x is > Slack and < 1 - Slack
                ? (int)Math.Clamp(next, 0, end)
                : Scanlines.Index(edge.At(y), 0, end);
        }
    }
}
