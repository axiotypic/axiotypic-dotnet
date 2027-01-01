// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Plot;

/// <summary>Lines along which the values of a grid equal a level. It does not depend on an axis or a page.</summary>
/// <remarks>
/// <para>
/// A line goes from one side of a grid cell to another. It crosses a side where linear interpolation between the two values gives
/// the level. The values to the left of a line, in the direction of its points, are at or above its level. A line that
/// returns to its start ends with the same point again.
/// </para>
/// <para>
/// The lines of a level follow those of the level before it. Within a level, the lines that start at the edge of the grid or
/// beside a cell with a missing corner come first.
/// </para>
/// </remarks>
/// <param name="X">The x position of each point, line after line.</param>
/// <param name="Y">The y position of each point.</param>
/// <param name="Lines">The level and the points of each line.</param>
/// <param name="EmptyLevels">The levels without a line, in increasing order.</param>
internal sealed record ContourLines(
    ImmutableArray<double> X, ImmutableArray<double> Y, ImmutableArray<ContourLine> Lines, ImmutableArray<double> EmptyLevels)
{
    /// <summary>Finds the lines of each level.</summary>
    /// <param name="grid">The values. A cell with a missing corner has no line.</param>
    /// <param name="levels">The levels from <see cref="ContourLevels"/>.</param>
    public static ContourLines Trace(ContourGrid grid, ImmutableArray<double> levels)
    {
        var tracer = new Tracer(grid);
        var empty = ImmutableArray.CreateBuilder<double>();
        foreach (var level in levels)
        {
            if (!tracer.Trace(level))
            {
                empty.Add(level);
            }
        }

        return tracer.Finish(empty.DrainToImmutable());
    }

    /// <summary>Makes a table with a row for each point. Lines are numbered from one, across all levels.</summary>
    /// <param name="grid">The grid that gave the lines. Its missing positions become the omitted rows of the table.</param>
    public PreparedTable CreateTable(ContourGrid grid)
    {
        var levels = ImmutableArray.CreateBuilder<double>(X.Length);
        var numbers = ImmutableArray.CreateBuilder<int>(X.Length);
        for (var i = 0; i < Lines.Length; i++)
        {
            levels.AddRange(Enumerable.Repeat(Lines[i].Level, Lines[i].Points.Length));
            numbers.AddRange(Enumerable.Repeat(i + 1, Lines[i].Points.Length));
        }

        return new([
            new PreparedColumn<double>("level", Column.Share(levels.MoveToImmutable())),
            new PreparedColumn<int>("line", Column.Share(numbers.MoveToImmutable())),
            new PreparedColumn<double>("x", Column.Share(X)),
            new PreparedColumn<double>("y", Column.Share(Y)),
        ])
        {
            OmittedRows = grid.FindMissing(),
            EmptyLevels = EmptyLevels,
        };
    }

    /// <summary>Finds where the value reaches a level on the way from one grid position to the next.</summary>
    /// <remarks>
    /// The error is at most 2⁻⁵⁰ times the larger absolute value of the two positions, plus the smallest subnormal number. A level
    /// equal to the value at an end gives that end without rounding.
    /// </remarks>
    /// <param name="level">A level between the two values, or equal to one.</param>
    /// <param name="start">The first position.</param>
    /// <param name="end">The next position.</param>
    /// <param name="startValue">The value at the first position.</param>
    /// <param name="endValue">The value at the next position, which is different.</param>
    internal static double Interpolate(double level, double start, double end, double startValue, double endValue)
    {
        // The difference of two finite numbers can be too large for a double. The difference of their halves cannot.
        if (!double.IsFinite(endValue - startValue))
        {
            (level, startValue, endValue) = (level / 2, startValue / 2, endValue / 2);
        }

        // Measure from the end with the nearer value, so that the rounding stays small at both ends.
        if (Math.Abs(level - endValue) < Math.Abs(level - startValue))
        {
            (start, end, startValue, endValue) = (end, start, endValue, startValue);
        }

        // The share is at most a half.
        var share = (level - startValue) / (endValue - startValue);
        var width = end - start;
        return double.IsFinite(width) ? start + (width * share) : start + (((end / 2) - (start / 2)) * (2 * share));
    }

    /// <summary>Joins the crossings of each level into lines, and collects the lines of all levels.</summary>
    /// <remarks>
    /// Each position has the sides to the next column and to the next row, so side 2i goes across from position i and side 2i + 1
    /// goes up. Inside a cell, a line enters at a side and leaves at another. Because the higher values are always on the left, the
    /// cells on the two sides of a crossing agree on its direction. A side therefore has one next side at most.
    /// </remarks>
    private sealed class Tracer(ContourGrid grid)
    {
        private const int None = -1;

        private readonly ImmutableArray<double> _across = grid.X.Values;
        private readonly ImmutableArray<double> _up = grid.Y.Values;
        private readonly ImmutableArray<double> _values = grid.Values.Values;
        private readonly int _columns = grid.X.Values.Length;

        private readonly int[] _next = new int[2 * grid.Values.Values.Length];
        private readonly bool[] _hasPrevious = new bool[2 * grid.Values.Values.Length];

        private readonly ImmutableArray<double>.Builder _x = ImmutableArray.CreateBuilder<double>();
        private readonly ImmutableArray<double>.Builder _y = ImmutableArray.CreateBuilder<double>();
        private readonly ImmutableArray<ContourLine>.Builder _lines = ImmutableArray.CreateBuilder<ContourLine>();

        public ContourLines Finish(ImmutableArray<double> emptyLevels) =>
            new(_x.DrainToImmutable(), _y.DrainToImmutable(), _lines.DrainToImmutable(), emptyLevels);

        /// <summary>Adds the lines of a level, and says whether there is one.</summary>
        public bool Trace(double level)
        {
            Array.Fill(_next, None);
            Array.Clear(_hasPrevious);
            for (var corner = 0; corner < _values.Length - _columns; corner++)
            {
                // The last position of a row starts no cell.
                if (corner % _columns != _columns - 1)
                {
                    JoinSides(level, corner);
                }
            }

            // Once the open lines are gone, every side that is left belongs to a closed line.
            var before = _lines.Count;
            for (var side = 0; side < _next.Length; side++)
            {
                if (_next[side] != None && !_hasPrevious[side])
                {
                    Follow(level, side);
                }
            }

            for (var side = 0; side < _next.Length; side++)
            {
                if (_next[side] != None)
                {
                    Follow(level, side);
                }
            }

            return _lines.Count > before;
        }

        /// <summary>Records where the lines through a cell go.</summary>
        /// <param name="level">The level.</param>
        /// <param name="corner">The index of the corner with the lowest row and column.</param>
        private void JoinSides(double level, int corner)
        {
            // Go around the cell counterclockwise, as on axes that increase to the right and upward. Side k joins corner k to the
            // next one.
            ReadOnlySpan<double> corners =
                [_values[corner], _values[corner + 1], _values[corner + _columns + 1], _values[corner + _columns]];
            var above = 0;
            var missing = false;
            for (var k = 0; k < 4; k++)
            {
                above |= corners[k] >= level ? 1 << k : 0;
                missing |= double.IsNaN(corners[k]);
            }

            if (above is 0 or 0b1111 || missing)
            {
                return;
            }

            ReadOnlySpan<int> sides =
                [2 * corner, (2 * (corner + 1)) + 1, 2 * (corner + _columns), (2 * corner) + 1];

            // With only two opposite corners above, the lines cut off either the other two corners or these two.
            var opposite = above is 0b0101 or 0b1010;
            var turn = opposite && !IsMeanAbove(corners, level) ? 3 : 1;
            for (var k = 0; k < 4; k++)
            {
                if (!IsAbove(k) || IsAbove(k + 1))
                {
                    continue;
                }

                // A line enters where the values fall, and leaves where they rise again.
                var exit = k + turn;
                while (!opposite && (IsAbove(exit) || !IsAbove(exit + 1)))
                {
                    exit++;
                }

                _next[sides[k]] = sides[exit % 4];
                _hasPrevious[sides[exit % 4]] = true;
            }

            bool IsAbove(int k) => (above & (1 << (k % 4))) != 0;
        }

        // Compare without rounding, so that the order of the corners cannot change the result.
        private static bool IsMeanAbove(ReadOnlySpan<double> corners, double level)
        {
            var sum = ExactNumber.FromInteger(0);
            foreach (var value in corners)
            {
                sum += ExactNumber.FromDouble(value);
            }

            return sum.CompareTo(ExactNumber.FromDouble(level) * ExactNumber.FromInteger(4)) >= 0;
        }

        /// <summary>Adds the line that starts at a side, and takes its sides away.</summary>
        private void Follow(double level, int side)
        {
            var start = _x.Count;
            while (side != None)
            {
                var (x, y) = FindCrossing(level, side);

                // A line through a grid position with the value of the level crosses several sides at that one point.
                if (_x.Count == start || x != _x[^1] || y != _y[^1])
                {
                    _x.Add(x);
                    _y.Add(y);
                }

                (side, _next[side]) = (_next[side], None);
            }

            // A single highest value that equals the level gives one point, which is no line.
            if (_x.Count - start == 1)
            {
                _x.Count = _y.Count = start;
                return;
            }

            _lines.Add(new(level, new(start, _x.Count - start)));
        }

        private (double X, double Y) FindCrossing(double level, int side)
        {
            var position = side / 2;
            var (row, column) = (position / _columns, position % _columns);
            return side % 2 == 0
                ? (Interpolate(level, _across[column], _across[column + 1], _values[position], _values[position + 1]), _up[row])
                : (_across[column], Interpolate(level, _up[row], _up[row + 1], _values[position], _values[position + _columns]));
        }
    }
}

/// <summary>One line.</summary>
/// <param name="Level">The value along the line.</param>
/// <param name="Points">Which points belong to the line, in order. There are at least two.</param>
internal readonly record struct ContourLine(double Level, RowRun Points);
