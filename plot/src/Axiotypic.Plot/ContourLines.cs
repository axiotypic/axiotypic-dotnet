// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Plot;

/// <summary>Lines along which the values of a grid equal a level. It does not depend on an axis or a page.</summary>
/// <remarks>
/// <para>
/// A line goes from one side of a grid cell to another. It crosses a side where linear interpolation between the two values gives
/// the level. The values to the left of a line, in the direction of its points, are at or above its level. The exception is a
/// ridge at the level, which has lower values on both sides and is drawn once. A line that returns to its start ends with the same
/// point again. Two crossings that are very close can round to the same doubles, and both are kept.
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
    /// <summary>Gets the x positions without rounding, or null when doubles are fine enough for every cell.</summary>
    public ImmutableArray<ExactNumber>? ExactX { get; private init; }

    /// <summary>Gets the y positions without rounding, or null when doubles are fine enough for every cell.</summary>
    public ImmutableArray<ExactNumber>? ExactY { get; private init; }

    /// <summary>Finds the lines of each level.</summary>
    /// <param name="grid">The values. A cell with a missing corner has no line.</param>
    /// <param name="levels">The levels from <see cref="ContourLevels"/>.</param>
    /// <param name="cancellation">Stops the search.</param>
    public static ContourLines Trace(ContourGrid grid, ImmutableArray<double> levels, PreparationCancellation cancellation = default)
    {
        var candidates = CrossingLevels(grid, levels.AsSpan());
        if (candidates.IsEmpty)
        {
            return new([], [], [], levels);
        }

        var tracer = new Tracer(grid, cancellation);
        var empty = ImmutableArray.CreateBuilder<double>();
        foreach (var level in levels)
        {
            if (level < candidates[0] || level > candidates[^1] || !tracer.Trace(level))
            {
                empty.Add(level);
            }
        }

        return tracer.Finish(empty.DrainToImmutable());
    }

    // A crossing needs a value strictly below the level and one at or above it.
    private static ReadOnlySpan<double> CrossingLevels(ContourGrid grid, ReadOnlySpan<double> levels)
    {
        if (levels.IsEmpty || grid.Lowest is not { } lowest || grid.Highest is not { } highest)
        {
            return [];
        }

        return levels[FirstAbove(levels, grid.Values.Values[lowest])..FirstAbove(levels, grid.Values.Values[highest])];

        static int FirstAbove(ReadOnlySpan<double> sorted, double value)
        {
            var index = sorted.BinarySearch(value);
            return index < 0 ? ~index : index + 1;
        }
    }

    /// <summary>Makes a table with a row for each point. Lines are numbered from one, across all levels.</summary>
    /// <param name="grid">The grid that gave the lines. Its missing positions become the omitted rows of the table.</param>
    /// <param name="cancellation">Stops the work.</param>
    public PreparedTable CreateTable(ContourGrid grid, PreparationCancellation cancellation = default)
    {
        var levels = ImmutableArray.CreateBuilder<double>(X.Length);
        var numbers = ImmutableArray.CreateBuilder<int>(X.Length);
        for (var i = 0; i < Lines.Length; i++)
        {
            cancellation.Check();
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
            OmittedRows = grid.FindMissing(cancellation),
            EmptyLevels = EmptyLevels,
        };
    }

    /// <summary>Finds where the value reaches a level on the way from one grid position to the next.</summary>
    /// <remarks>
    /// The error is at most 2⁻⁴⁹ times the absolute value of the result, plus the smallest subnormal number. A level equal to the
    /// value at an end gives that end without rounding.
    /// </remarks>
    /// <param name="level">A level between the two values, or equal to one.</param>
    /// <param name="start">The first position.</param>
    /// <param name="end">The next position.</param>
    /// <param name="startValue">The value at the first position.</param>
    /// <param name="endValue">The value at the next position, which is different.</param>
    internal static double Interpolate(double level, double start, double end, double startValue, double endValue)
    {
        // Measure from the end with the nearer value, so that the share is at most a half.
        if (Math.Abs(level - endValue) < Math.Abs(level - startValue))
        {
            (start, end, startValue, endValue) = (end, start, endValue, startValue);
        }

        // Three differences, a division and a product each round once, so the distance is off by about five roundings. That is small
        // beside the result unless the two terms of the sum nearly cancel. A share that underflows, or a difference that is too large
        // for a double, loses more.
        var share = (level - startValue) / (endValue - startValue);
        var distance = (end - start) * share;
        var result = start + distance;
        return double.IsNormal(share) && double.IsFinite(distance) && Math.Abs(distance) <= 2 * Math.Abs(result)
            ? result
            : InterpolateExactly(level, start, end, startValue, endValue).ToDouble();
    }

    /// <summary>Finds the same position as <see cref="Interpolate"/>, without rounding.</summary>
    internal static ExactNumber InterpolateExactly(double level, double start, double end, double startValue, double endValue)
    {
        var (from, low) = (ExactNumber.FromDouble(start), ExactNumber.FromDouble(startValue));
        var share = (ExactNumber.FromDouble(level) - low) / (ExactNumber.FromDouble(endValue) - low);
        return from + ((ExactNumber.FromDouble(end) - from) * share);
    }

    /// <summary>Says whether two levels cross a side of a cell at different places that share a position on the page.</summary>
    /// <remarks>
    /// Crossings of one side are in the order of their levels, so it compares neighboring levels. Crossings of different sides can
    /// agree for a good reason, as on a vertical line, and can then differ by a rounding error.
    /// </remarks>
    /// <param name="grid">The values.</param>
    /// <param name="levels">The levels, in increasing order.</param>
    /// <param name="across">True for the sides along x, and false for those along y.</param>
    /// <param name="scale">The axis of the same direction.</param>
    /// <param name="cancellationToken">Stops the search.</param>
    internal static bool HaveLevelsSharingAPosition(
        ContourGrid grid, ImmutableArray<double> levels, bool across, PlotScale scale, CancellationToken cancellationToken)
    {
        var candidates = CrossingLevels(grid, levels.AsSpan());
        if (candidates.Length < 2)
        {
            return false;
        }

        var (positions, values, columns) = ((across ? grid.X : grid.Y).Values, grid.Values.Values, grid.X.Values.Length);
        var isNarrow = HasNarrowCell(positions);
        for (var from = 0; from < values.Length; from++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (row, column) = (from / columns, from % columns);
            var to = from + (across ? 1 : columns);
            if (across ? column == columns - 1 : to >= values.Length)
            {
                continue;
            }

            // A level crosses the side when it is above the lower value and not above the higher one. A missing value fails both.
            var (low, high) = values[from] < values[to] ? (values[from], values[to]) : (values[to], values[from]);
            var k = 0;
            while (k < candidates.Length && !(candidates[k] > low))
            {
                k++;
            }

            var offset = across ? columns : 1;
            if (k + 1 >= candidates.Length || !(candidates[k + 1] <= high)
                || !(HasCompleteCell(from) || HasCompleteCell(from - offset)))
            {
                continue;
            }

            var (start, end) = across ? (positions[column], positions[column + 1]) : (positions[row], positions[row + 1]);
            for (; k + 1 < candidates.Length && candidates[k + 1] <= high; k++)
            {
                if (Share(candidates[k], candidates[k + 1]) && (candidates[k + 1] < high || HasLineAt(values[from] == high ? from : to)))
                {
                    return true;
                }
            }

            bool Share(double first, double second)
            {
                // Almost every pair is far apart, and doubles are enough to see that.
                if (!isNarrow
                    && scale.TryToShare(new(Interpolate(first, start, end, values[from], values[to]), null), out var left, out _)
                    && scale.TryToShare(new(Interpolate(second, start, end, values[from], values[to]), null), out var right, out _)
                    && Math.Abs(left - right) > 1e-9)
                {
                    return false;
                }

                var x = InterpolateExactly(first, start, end, values[from], values[to]);
                var y = InterpolateExactly(second, start, end, values[from], values[to]);
                return IsInside(x) && IsInside(y) && scale.ToPosition(x) == scale.ToPosition(y);
            }
        }

        return false;

        bool IsInside(ExactNumber value) => value.CompareTo(scale.Domain.Start) >= 0 && value.CompareTo(scale.Domain.End) <= 0;

        // The tracer drops an isolated point, but a line can leave the vertex through any of its four cells.
        bool HasLineAt(int vertex)
        {
            var level = values[vertex];
            return LeavesThrough(1, columns) || LeavesThrough(-1, columns) || LeavesThrough(1, -columns) || LeavesThrough(-1, -columns);

            bool LeavesThrough(int dx, int dy)
            {
                if (!HasCompleteCell(vertex + Math.Min(0, dx) + Math.Min(0, dy)))
                {
                    return false;
                }

                // Each lower neighbor gives a crossing at the vertex. With two, only a saddle can
                // connect them to other sides of the cell. Use the same rule as JoinSides.
                var (x, y) = (values[vertex + dx], values[vertex + dy]);
                if ((x < level) != (y < level))
                {
                    return true;
                }

                var opposite = values[vertex + dx + dy];
                return x < level && opposite >= level && IsMeanAbove([level, x, opposite, y], level);
            }
        }

        // Takes the corner with the lowest row and column, which can be outside the grid.
        bool HasCompleteCell(int corner) =>
            corner >= 0 && corner < values.Length - columns && corner % columns != columns - 1
            && !double.IsNaN(values[corner] + values[corner + 1]) && !double.IsNaN(values[corner + columns] + values[corner + columns + 1]);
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

    /// <summary>Says whether a cell is so narrow that a crossing rounded to a double can visibly move inside it.</summary>
    private static bool HasNarrowCell(ImmutableArray<double> positions)
    {
        for (var i = 1; i < positions.Length; i++)
        {
            // Interpolate is off by at most 2^-49 of the larger position. In a wider cell that is below a millionth of its width.
            var size = Math.Max(Math.Abs(positions[i - 1]), Math.Abs(positions[i]));
            if (positions[i] - positions[i - 1] < (1 << 24) * (size - Math.BitDecrement(size)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Joins the crossings of each level into lines, and collects the lines of all levels.</summary>
    /// <remarks>
    /// Each position has the sides to the next column and to the next row, so side 2i goes across from position i and side 2i + 1
    /// goes up. Inside a cell, a line enters at a side and leaves at another. Because the higher values are always on the left, the
    /// cells on the two sides of a crossing agree on its direction. A side therefore has one next side at most.
    /// </remarks>
    private sealed class Tracer(ContourGrid grid, PreparationCancellation cancellation)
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
        private readonly ImmutableArray<ExactNumber>.Builder? _exactX =
            HasNarrowCell(grid.X.Values) ? ImmutableArray.CreateBuilder<ExactNumber>() : null;
        private readonly ImmutableArray<ExactNumber>.Builder? _exactY =
            HasNarrowCell(grid.Y.Values) ? ImmutableArray.CreateBuilder<ExactNumber>() : null;
        private readonly ImmutableArray<ContourLine>.Builder _lines = ImmutableArray.CreateBuilder<ContourLine>();

        // The pieces of line between two grid positions so far. A position has only one value, so no two levels share a piece.
        private readonly HashSet<(int, int)> _drawn = [];

        public ContourLines Finish(ImmutableArray<double> emptyLevels) =>
            new(_x.DrainToImmutable(), _y.DrainToImmutable(), _lines.DrainToImmutable(), emptyLevels)
            {
                ExactX = _exactX?.DrainToImmutable(),
                ExactY = _exactY?.DrainToImmutable(),
            };

        /// <summary>Adds the lines of a level, and says whether there is one.</summary>
        public bool Trace(double level)
        {
            Array.Fill(_next, None);
            Array.Clear(_hasPrevious);
            for (var corner = 0; corner < _values.Length - _columns; corner++)
            {
                cancellation.Check();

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
                cancellation.Check();
                if (_next[side] != None && !_hasPrevious[side])
                {
                    Follow(level, side);
                }
            }

            for (var side = 0; side < _next.Length; side++)
            {
                cancellation.Check();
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

        /// <summary>Adds the line that starts at a side, and takes its sides away.</summary>
        private void Follow(double level, int side)
        {
            var start = _x.Count;
            int? previous = null;
            while (side != None)
            {
                cancellation.Check();

                // A line through a grid position with the value of the level crosses several sides at that one point.
                var point = FindPoint(level, side);
                if (point != previous)
                {
                    // Along a ridge at the level both cells have lower values, and each gives the same piece of line. Leave out the
                    // second one. The line then ends here, and another starts on the far side.
                    if (previous < 0 && point < 0 && !_drawn.Add((Math.Min(previous.Value, point), Math.Max(previous.Value, point))))
                    {
                        EndLine(level, start);
                        start = _x.Count;
                    }

                    AddPoint(level, point);
                    previous = point;
                }

                (side, _next[side]) = (_next[side], None);
            }

            EndLine(level, start);
        }

        private void EndLine(double level, int start)
        {
            // A single highest value that equals the level gives one point, which is no line.
            if (_x.Count - start == 1)
            {
                _x.Count = _y.Count = start;
                _exactX?.Count = start;
                _exactY?.Count = start;
                return;
            }

            _lines.Add(new(level, new(start, _x.Count - start)));
        }

        // Two crossings can round to the same doubles, so tell them apart by where they are on the grid. The result is the side, or
        // the complement of a position when the crossing is at that position. Of the two ends, only the higher one can equal the level.
        private int FindPoint(double level, int side)
        {
            var (from, to) = FindEnds(side);
            return _values[from] == level ? ~from : _values[to] == level ? ~to : side;
        }

        private (int From, int To) FindEnds(int side) => (side / 2, (side / 2) + (side % 2 == 0 ? 1 : _columns));

        private void AddPoint(double level, int point)
        {
            var (from, to) = point < 0 ? (~point, ~point) : FindEnds(point);
            Add(_x, _exactX, _across[from % _columns], _across[to % _columns]);
            Add(_y, _exactY, _up[from / _columns], _up[to / _columns]);

            void Add(
                ImmutableArray<double>.Builder rounded, ImmutableArray<ExactNumber>.Builder? exact, double start, double end)
            {
                rounded.Add(start == end ? start : Interpolate(level, start, end, _values[from], _values[to]));
                exact?.Add(start == end
                    ? ExactNumber.FromDouble(start)
                    : InterpolateExactly(level, start, end, _values[from], _values[to]));
            }
        }
    }
}

/// <summary>One line.</summary>
/// <param name="Level">The value along the line.</param>
/// <param name="Points">Which points belong to the line, in order. There are at least two.</param>
internal readonly record struct ContourLine(double Level, RowRun Points);
