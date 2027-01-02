// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using System.Numerics.Tensors;

namespace Axiotypic.Plot.Tests;

public class ContourTests
{
    private const double Missing = double.NaN;

    [Fact]
    public void APlaneGivesOneOpenLineAndListsTheLevelThatItNeverReaches()
    {
        var table = Table(Plane(), 1.5, 9);

        Assert.Equal(["level", "line", "x", "y"], table.Names);
        Assert.Equal([1.5, 1.5, 1.5, 1.5], table.Values<double>("level"));
        Assert.Equal([1, 1, 1, 1], table.Values<int>("line"));
        Assert.Equal([0.0, 0.5, 1, 1.5], table.Values<double>("x"));
        Assert.Equal([1.5, 1, 0.5, 0], table.Values<double>("y"));
        Assert.Equal([9.0], table.EmptyLevels);
        Assert.Empty(table.OmittedRows);
        Assert.Empty(table.SourceRows);
    }

    [Fact]
    public void AMissingValueRemovesOnlyTheCellsThatTouchIt()
    {
        var corner = Table(Plane(missing: 8), 1.5);
        Assert.Equal([0.0, 0.5, 1, 1.5], corner.Values<double>("x"));
        Assert.Equal([1.5, 1, 0.5, 0], corner.Values<double>("y"));
        Assert.Equal([8], corner.OmittedRows);
        Assert.Empty(corner.EmptyLevels);

        // Every cell touches the middle.
        var middle = Table(Plane(missing: 4), 1.5);
        Assert.Empty(middle.Values<double>("x"));
        Assert.Equal([4], middle.OmittedRows);
        Assert.Equal([1.5], middle.EmptyLevels);
    }

    [Fact]
    public void AMissingValueSplitsALineInTwo()
    {
        // The line runs along y = 0.5 from right to left, because the higher values are below it.
        var grid = Grid([0, 1, 2, 3], [0, 1, 2], [1, 1, 1, 1, 0, 0, 0, 0, 0, 0, 0, 0]);
        Assert.Equal(["(3, 0.5) (2, 0.5) (1, 0.5) (0, 0.5)"], Describe(grid, 0.5));

        // Three cells in a row, where the one in the middle has no value at either lower corner.
        var split = Grid([0, 1, 2, 3, 4, 5], [0, 1], [1, 1, Missing, 1, 1, 1, 0, 0, 0, 0, 0, 0]);
        Assert.Equal(["(1, 0.5) (0, 0.5)", "(5, 0.5) (4, 0.5) (3, 0.5)"], Describe(split, 0.5));
    }

    [Theory]
    [InlineData(0.4, "(0.6, 0) (1, 0.4)", "(0.4, 1) (0, 0.6)")]
    [InlineData(0.6, "(0.4, 0) (0, 0.4)", "(0.6, 1) (1, 0.6)")]
    // The mean equals this level, which counts as above it.
    [InlineData(0.5, "(0.5, 0) (1, 0.5)", "(0.5, 1) (0, 0.5)")]
    public void TheMeanOfTheCornersDecidesHowTwoLinesJoin(double level, string first, string second)
    {
        Assert.Equal([first, second], Describe(Grid([0, 1], [0, 1], [1, 0, 0, 1]), level));
    }

    [Theory]
    [InlineData(0.4, "(0, 0.4) (0.4, 0)", "(1, 0.6) (0.6, 1)")]
    [InlineData(0.6, "(0, 0.6) (0.4, 1)", "(1, 0.4) (0.6, 0)")]
    public void TheOtherTwoCornersFollowTheSameRule(double level, string first, string second)
    {
        Assert.Equal([first, second], Describe(Grid([0, 1], [0, 1], [0, 1, 1, 0]), level));
    }

    [Theory]
    // The exact mean is just below the level. Adding the four values as doubles and dividing by four gives the level itself.
    [InlineData(0.3, 0.3000000000000002, 0.30000000000000004, 0.2999999999999998)]
    // Both the sum and four times the level are too large for a double. The mean is 5.5e307.
    [InlineData(1e308, 1.1e308, 1.1e308, 0)]
    public void TheMeanIsNotRounded(double level, double lowerLeft, double upperRight, double others)
    {
        var lines = ContourLines.Trace(Grid([0, 1], [0, 1], [lowerLeft, others, others, upperRight]), [level]);

        // The first line cuts off the lower left corner, so it goes from the bottom to the left side.
        Assert.Equal(2, lines.Lines.Length);
        Assert.Equal((0.0, 0.0), (lines.Y[0], lines.X[1]));
        Assert.Equal((1.0, 1.0), (lines.Y[2], lines.X[3]));
    }

    [Fact]
    public void TheErrorOfAFitGivesOneClosedLineAroundItsLowestValue()
    {
        var grid = ContourGrid.Sample(FitError, new(-2, 3), new(-2, 2), 101, 81);
        var lines = ContourLines.Trace(grid, [1]);

        var line = Assert.Single(lines.Lines);
        Assert.Equal((lines.X[0], lines.Y[0]), (lines.X[^1], lines.Y[^1]));
        Assert.Equal(new(0, lines.X.Length), line.Points);
        Assert.All(lines.X.Zip(lines.Y), point => Assert.Equal(1, FitError(point.First, point.Second), 0.001));

        // The ellipse is 2/3 (slope - 1/2)² + intercept² = 1/2, so it reaches these limits.
        Assert.Equal(0.5 - Math.Sqrt(0.75), lines.X.Min(), 0.002);
        Assert.Equal(0.5 + Math.Sqrt(0.75), lines.X.Max(), 0.002);
        Assert.Equal(-Math.Sqrt(0.5), lines.Y.Min(), 0.002);
        Assert.Equal(Math.Sqrt(0.5), lines.Y.Max(), 0.002);

        var lowest = grid.Lowest!.Value;
        Assert.Equal(0.7071, grid.Values.Values[lowest], 0.00005);
        Assert.Equal(0.5, grid.X.Values[lowest % 101], 1e-12);
        Assert.Equal(0, grid.Y.Values[lowest / 101], 1e-12);

        // The corner at a slope of -2 and an intercept of -2 or 2 is furthest from the middle. The first one counts.
        Assert.Equal(0, grid.Highest);
    }

    [Fact]
    public void EachLevelOfTheErrorsHasALine()
    {
        var grid = ContourGrid.Sample(FitError, new(-2, 3), new(-2, 2), 101, 81);
        var lines = ContourLines.Trace(grid, [1, 1.5, 2, 2.5]);

        Assert.Equal([1.0, 1.5, 2, 2.5], lines.Lines.Select(line => line.Level).Distinct());
        Assert.Empty(lines.EmptyLevels);
        foreach (var line in lines.Lines)
        {
            for (var i = line.Points.Start; i < line.Points.Start + line.Points.Length; i++)
            {
                Assert.Equal(line.Level, FitError(lines.X[i], lines.Y[i]), 0.001);
            }
        }
    }

    [Fact]
    public void AValueEqualToTheLevelIsAboveIt()
    {
        // The line passes through grid positions, and each of them appears once.
        Assert.Equal(["(0, 2) (1, 1) (2, 0)"], Describe(Plane(), 2));
        Assert.Equal(["(0, 1) (1, 0)"], Describe(Plane(), 1));

        // The lowest value is not below its own level.
        Assert.Equal([0.0], Table(Plane(), 0).EmptyLevels);

        // A flat part at the level has a line on its lower side only.
        var step = Grid([0, 1], [0, 1, 2, 3], [0, 0, 1, 1, 1, 1, 2, 2]);
        Assert.Equal(["(0, 1) (1, 1)"], Describe(step, 1));
    }

    [Fact]
    public void OnlyLevelsAboveTheMinimumAndUpToTheMaximumCanHaveLines()
    {
        var grid = Grid([0, 1], [0, 1], [0, 1, 0, 1]);
        var table = Table(grid, -1, 0, 0.5, 1, 2);
        Assert.Equal([-1.0, 0, 2], table.EmptyLevels);
        Assert.Equal([0.5, 0.5, 1, 1], table.Values<double>("level"));
        Assert.Equal([0.5, 0.5, 1, 1], table.Values<double>("x"));
        Assert.Equal([-1.0, 0, 2], Table(grid, -1, 0, 2).EmptyLevels);
    }

    [Fact]
    public void ASingleHighestValueAtTheLevelIsAPointAndNoLine()
    {
        Assert.Equal([4.0], Table(Plane(), 4).EmptyLevels);

        var peak = Grid([0, 1, 2], [0, 1, 2], [0, 0, 0, 0, 1, 0, 0, 0, 0]);
        Assert.Equal([1.0], Table(peak, 1).EmptyLevels);
        Assert.Equal(["(1, 0.5) (1.5, 1) (1, 1.5) (0.5, 1) (1, 0.5)"], Describe(peak, 0.5));
    }

    [Fact]
    public void ARidgeAtTheLevelIsOneLine()
    {
        // The cells on both sides of each ridge have lower values beyond it. This one goes from side to side.
        Assert.Equal(["(0, 1) (1, 1)"], Describe(Grid([0, 1], [0, 1, 2], [0, 0, 1, 1, 0, 0]), 1));

        // These two end inside the grid.
        Assert.Equal(
            ["(1, 1) (2, 1) (3, 1)"],
            Describe(Grid([0, 1, 2, 3, 4], [0, 1, 2], [0, 0, 0, 0, 0, 0, 1, 1, 1, 0, 0, 0, 0, 0, 0]), 1));
        Assert.Equal(
            ["(1, 1) (1, 2) (1, 3)"],
            Describe(Grid([0, 1, 2], [0, 1, 2, 3, 4], [0, 0, 0, 0, 1, 0, 0, 1, 0, 0, 1, 0, 0, 0, 0]), 1));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void RandomGridsHaveEachPieceOfLineOnce(int seed)
    {
        // The level is one of the three values, so there are ridges and flat parts.
#pragma warning disable CA5394 // These numbers protect nothing. A fixed seed repeats the test.
        var random = new Random(seed);
        const int Columns = 41, Rows = 31;
        double[] choices = [0, 0, 0, 0, 1, 1, 2];
        var values = new double[Rows * Columns];
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = random.Next(12) == 0 ? Missing : choices[random.Next(choices.Length)];
        }
#pragma warning restore CA5394

        var grid = Grid([.. Enumerable.Range(0, Columns).Select(i => (double)i)], [.. Enumerable.Range(0, Rows).Select(i => (double)i)], values);
        var lines = ContourLines.Trace(grid, [1]);
        var found = new HashSet<((double, double), (double, double))>();
        foreach (var line in lines.Lines)
        {
            Assert.True(line.Points.Length >= 2);
            for (var i = line.Points.Start; i < line.Points.Start + line.Points.Length - 1; i++)
            {
                var (first, second) = ((lines.X[i], lines.Y[i]), (lines.X[i + 1], lines.Y[i + 1]));
                Assert.NotEqual(first, second);
                Assert.True(found.Add(first.CompareTo(second) < 0 ? (first, second) : (second, first)), $"Seed {seed} gives {first} to {second} twice.");
            }
        }

        // A side between two values at the level is a piece of line when a complete cell beside it has lower values beyond it.
        var (single, ridges) = (0, 0);
        for (var row = 0; row < Rows; row++)
        {
            for (var column = 0; column < Columns; column++)
            {
                Check((row, column), (row, column + 1), (1, 0));
                Check((row, column), (row + 1, column), (0, 1));
            }
        }

        Assert.True(single > 3 && ridges > 3, $"Seed {seed} gives {single} edges and {ridges} ridges.");

        void Check((int Row, int Column) from, (int Row, int Column) to, (int Row, int Column) beyond)
        {
            if (Value(from) != 1 || Value(to) != 1)
            {
                return;
            }

            var cells = new[] { 1, -1 }.Count(sign =>
                Value((from.Row + (sign * beyond.Row), from.Column + (sign * beyond.Column))) < 1
                && Value((to.Row + (sign * beyond.Row), to.Column + (sign * beyond.Column))) < 1);
            Assert.Equal(cells > 0, found.Contains(((from.Column, from.Row), (to.Column, to.Row))));
            single += cells == 1 ? 1 : 0;
            ridges += cells == 2 ? 1 : 0;
        }

        double Value((int Row, int Column) at) =>
            at.Row is >= 0 and < Rows && at.Column is >= 0 and < Columns ? values[(at.Row * Columns) + at.Column] : Missing;
    }

    [Fact]
    public void CrossingsThatRoundToOnePointStillMakeALine()
    {
        // No double lies between the two positions. The crossings are a quarter of the way along the lower side and the left one.
        double[] axis = [1, Math.BitIncrement(1)];
        var lines = ContourLines.Trace(Grid(axis, axis, [1, 0, 0, 0]), [0.75]);

        Assert.Empty(lines.EmptyLevels);
        Assert.Equal(new(0, 2), Assert.Single(lines.Lines).Points);
        Assert.Equal([1.0, 1], lines.X);
        Assert.Equal([1.0, 1], lines.Y);
        var one = ExactNumber.FromInteger(1);
        var quarter = one + ExactNumber.FromDouble(Math.ScaleB(1, -54));
        Assert.Equal([quarter, one], lines.ExactX!.Value);
        Assert.Equal([one, quarter], lines.ExactY!.Value);

        // The line cuts off a corner by far less than the spacing of doubles there. The cells themselves are wide.
        var corner = ContourLines.Trace(Grid([1, 2], [1, 2], [1, 0, 0, 0]), [Math.BitDecrement(1)]);
        Assert.Empty(corner.EmptyLevels);
        Assert.Equal(2, Assert.Single(corner.Lines).Points.Length);
        Assert.Null(corner.ExactX);
    }

    [Fact]
    public void LinesAreNumberedAcrossLevelsWithOpenOnesFirst()
    {
        // A peak of 2 in the second column, and a side of 2 at the right.
        var grid = Grid([0, 1, 2, 3, 4], [0, 1, 2], [0, 0, 0, 0, 2, 0, 2, 0, 0, 2, 0, 0, 0, 0, 2]);
        var table = Table(grid, 0.5, 1);

        Assert.Equal(
            [
                "(3.25, 2) (3.25, 1) (3.25, 0)",
                "(1, 0.25) (1.75, 1) (1, 1.75) (0.25, 1) (1, 0.25)",
                "(3.5, 2) (3.5, 1) (3.5, 0)",
                "(1, 0.5) (1.5, 1) (1, 1.5) (0.5, 1) (1, 0.5)",
            ],
            Describe(grid, 0.5, 1));
        Assert.Equal([1, 1, 1, 2, 2, 2, 2, 2, 3, 3, 3, 4, 4, 4, 4, 4], table.Values<int>("line"));
        Assert.Equal([.. Enumerable.Repeat(0.5, 8), .. Enumerable.Repeat(1.0, 8)], table.Values<double>("level"));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void RandomGridsCrossEachSideOnceWithTheHigherValuesOnTheLeft(int seed)
    {
        // Few distinct values give many cells with opposite corners. The level lies between them, so no line passes through a grid
        // position and every crossing is at a point of its own.
#pragma warning disable CA5394 // These numbers protect nothing. A fixed seed repeats the test.
        var random = new Random(seed);
        const int Columns = 17, Rows = 13;
        var values = new double[Rows * Columns];
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = random.Next(12) == 0 ? Missing : random.Next(5);
        }
#pragma warning restore CA5394

        var grid = Grid([.. Enumerable.Range(0, Columns).Select(i => (double)i)], [.. Enumerable.Range(0, Rows).Select(i => (double)i)], values);
        const double Level = 1.5;
        var lines = ContourLines.Trace(grid, [Level]);

        var found = new HashSet<(double, double)>();
        foreach (var line in lines.Lines)
        {
            var (first, last) = (line.Points.Start, line.Points.Start + line.Points.Length - 1);
            var closed = lines.X[first] == lines.X[last] && lines.Y[first] == lines.Y[last];
            for (var i = first; i <= last; i++)
            {
                var (x, y) = (lines.X[i], lines.Y[i]);
                Assert.True(found.Add((x, y)) || (closed && i == last), $"Seed {seed} gives ({x}, {y}) twice.");
                if (i == last)
                {
                    continue;
                }

                // The two points are on the sides of one cell, whose corner is at or below their middle.
                var (nextX, nextY) = (lines.X[i + 1], lines.Y[i + 1]);
                var (column, row) = ((int)((x + nextX) / 2), (int)((y + nextY) / 2));
                Assert.True(Math.Abs(nextX - x) <= 1 && Math.Abs(nextY - y) <= 1);
                Assert.Equal(4, Corners(row, column).Count(corner => !double.IsNaN(Value(corner.Row, corner.Column))));

                // The side that holds the first point has its higher end on the left.
                var (low, high) = x == Math.Floor(x)
                    ? (((int)y, (int)x), ((int)y + 1, (int)x))
                    : (((int)y, (int)x), ((int)y, (int)x + 1));
                (low, high) = Value(low.Item1, low.Item2) < Value(high.Item1, high.Item2) ? (low, high) : (high, low);
                Assert.True(Value(low.Item1, low.Item2) < Level && Value(high.Item1, high.Item2) > Level);
                Assert.True(Turn(high) > 0, $"Seed {seed} has the lower value on the left of ({x}, {y}).");
                Assert.True(Turn(low) < 0);

                double Turn((int Row, int Column) corner) => ((nextX - x) * (corner.Row - y)) - ((nextY - y) * (corner.Column - x));
            }
        }

        // Every side of a complete cell between a value below the level and one above it has a crossing, and there are no others.
        var expected = new HashSet<(double, double)>();
        for (var row = 0; row < Rows - 1; row++)
        {
            for (var column = 0; column < Columns - 1; column++)
            {
                var corners = Corners(row, column);
                if (corners.Any(corner => double.IsNaN(Value(corner.Row, corner.Column))))
                {
                    continue;
                }

                for (var k = 0; k < 4; k++)
                {
                    var (from, to) = (corners[k], corners[(k + 1) % 4]);
                    if (k >= 2)
                    {
                        (from, to) = (to, from);
                    }

                    var (a, b) = (Value(from.Row, from.Column), Value(to.Row, to.Column));
                    if (a < Level != b < Level)
                    {
                        var share = (Level - a) / (b - a);
                        expected.Add((Math.Round(from.Column + ((to.Column - from.Column) * share), 9),
                            Math.Round(from.Row + ((to.Row - from.Row) * share), 9)));
                    }
                }
            }
        }

        Assert.True(expected.Count > 50);
        Assert.Equal(expected, [.. found.Select(point => (Math.Round(point.Item1, 9), Math.Round(point.Item2, 9)))]);

        double Value(int row, int column) => values[(row * Columns) + column];

        static (int Row, int Column)[] Corners(int row, int column) =>
            [(row, column), (row, column + 1), (row + 1, column + 1), (row + 1, column)];
    }

    [Theory]
    [InlineData(0.3, 0.1, 0.2, -1, 2)]
    [InlineData(0.1, 1e-300, 1e300, 0, 1)]
    [InlineData(1e307, -1.7e308, 1.7e308, -1.7e308, 1.7e308)]
    [InlineData(-1.6e308, 1e-3, 2e-3, -1.7e308, 1.7e308)]
    [InlineData(0.75, -1.7e308, 1.7e308, 1, 0)]
    [InlineData(5e-324, 1, 2, 0, 1e-323)]
    [InlineData(3, 1e15, 1e15 + 1, 2, 9)]
    [InlineData(1, -5e-324, 1e-322, 0, 3)]
    // The start and the distance from it nearly cancel.
    [InlineData(1, -1e16, 1e16, -1e16, 1e16)]
    [InlineData(0.49999999, -1, 1, 0, 1)]
    // The distance is far too small a share of the cell for a double.
    [InlineData(1e-150, 1e-200, 1e200, 1e-200, 1e200)]
    [InlineData(1e-320, 0, 1e300, 0, 1e300)]
    public void InterpolationIsWithinItsDocumentedError(double level, double start, double end, double startValue, double endValue)
    {
        // The exact position, as a fraction.
        var (from, low) = (ExactNumber.FromDouble(start), ExactNumber.FromDouble(startValue));
        var share = (ExactNumber.FromDouble(level) - low) / (ExactNumber.FromDouble(endValue) - low);
        var expected = from + ((ExactNumber.FromDouble(end) - from) * share);

        foreach (var found in new[]
        {
            ContourLines.Interpolate(level, start, end, startValue, endValue),
            ContourLines.Interpolate(level, end, start, endValue, startValue),
        })
        {
            Assert.InRange(found, start, end);
            var error = ExactNumber.FromDouble(found) - expected;
            var size = ExactNumber.FromDouble(Math.Abs(found));
            var allowed = (size * ExactNumber.FromDouble(Math.ScaleB(1, -49))) + ExactNumber.FromDouble(double.Epsilon);
            Assert.True((error.Sign < 0 ? ExactNumber.FromInteger(0) - error : error).CompareTo(allowed) <= 0);
        }
    }

    [Fact]
    public void ALevelAtAnEndGivesThatEnd()
    {
        Assert.Equal(0.1, ContourLines.Interpolate(0.7, 0.1, 0.3, 0.7, -0.2));
        Assert.Equal(0.3, ContourLines.Interpolate(-0.2, 0.1, 0.3, 0.7, -0.2));
    }

    [Fact]
    public void APaddedTensorGivesTheSameTableAsAPackedOne()
    {
        double[] x = [0, 1, 4];
        double[] y = [0, 3];
        double[] storage = [1, 0, 3, -99, 5, 6, Missing, -99];
        var padded = ContourGrid.Copy(x, y, new ReadOnlyTensorSpan<double>(storage, [2, 3], [4, 1]));
        var packed = Grid(x, y, [1, 0, 3, 5, 6, Missing]);

        Assert.Equal(packed, padded);
        Assert.Equal(packed.GetHashCode(), padded.GetHashCode());
        var (expected, actual) = (Table(packed, 2, 4), Table(padded, 2, 4));
        foreach (var name in expected.Names)
        {
            Assert.Equal(expected.ExactValues(name), actual.ExactValues(name));
        }

        Assert.Equal(["(0, 0.75) (1, 1)", "(0, 2.25) (1, 2)"], Describe(padded, 2, 4));
        Assert.Equal([5], actual.OmittedRows);

        // The grid keeps its own copy.
        x[0] = y[0] = storage[0] = -7;
        Assert.Equal(packed, padded);
    }

    [Fact]
    public void ARowOfTheTensorBelongsToAY()
    {
        // The value grows with y only, so the line is horizontal.
        Assert.Equal(["(0, 5) (1, 5) (2, 5)"], Describe(Grid([0, 1, 2], [0, 10], [0, 0, 0, 1, 1, 1]), 0.5));
    }

    [Fact]
    public void GridsWithDifferentDataDiffer()
    {
        var grid = Plane();
        Assert.Equal(grid, Plane());
        Assert.NotEqual(grid, Plane(missing: 4));
        Assert.NotEqual(grid, Grid([0, 1, 3], [0, 1, 2], [0, 1, 2, 1, 2, 3, 2, 3, 4]));
        Assert.NotEqual(grid, Grid([0, 1, 2], [0, 1, 3], [0, 1, 2, 1, 2, 3, 2, 3, 4]));
    }

    [Fact]
    public void AnInfiniteValueIsMissing()
    {
        var grid = Grid([0, 1], [0, 1], [1, double.PositiveInfinity, double.NegativeInfinity, 3]);

        Assert.Equal([1, 2], grid.FindMissing());
        Assert.Equal((0, 3), (grid.Lowest, grid.Highest));
    }

    [Fact]
    public void TheFirstOfEqualValuesIsTheLowestOrHighest()
    {
        var grid = Grid([0, 1, 2], [0, 1], [2, 1, 3, 3, 1, 2]);

        Assert.Equal((1, 2), (grid.Lowest, grid.Highest));
    }

    [Fact]
    public void WithoutAnyValueThereIsNoLowestOrHighest()
    {
        var grid = Grid([0, 1], [0, 1], [Missing, Missing, Missing, Missing]);

        Assert.Null(grid.Lowest);
        Assert.Null(grid.Highest);
        Assert.Empty(ContourLevels.Choose(grid));
        Assert.Equal([1.0], Table(grid, 1).EmptyLevels);
    }

    [Fact]
    public void InvalidGridsAreRejected()
    {
        Assert.Throws<ArgumentException>("values", () => Grid([0, 1, 2], [0, 1], [1, 2, 3, 4], rows: 2));
        Assert.Throws<ArgumentException>("values", () => Grid([0, 1], [0, 1, 2], [1, 2, 3, 4], rows: 2));

        // Two rows and three columns are not three rows and two columns.
        Assert.Throws<ArgumentException>("values", () => Grid([0, 1], [0, 1, 2], [1, 2, 3, 4, 5, 6], rows: 2));
        Assert.Throws<ArgumentException>("values", () => ContourGrid.Copy([0, 1], [0, 1], new ReadOnlyTensorSpan<double>([1, 2, 3, 4])));

        double[][] invalid = [[], [0], [0, 0], [1, 0], [0, Missing], [Missing, 0], [0, double.PositiveInfinity], [-0.0, 0.0]];
        foreach (var positions in invalid)
        {
            Assert.Throws<ArgumentException>("x", () => ContourGrid.Copy(positions, [0, 1], new ReadOnlyTensorSpan<double>([1, 2, 3, 4], [2, 2])));
            Assert.Throws<ArgumentException>("y", () => ContourGrid.Copy([0, 1], positions, new ReadOnlyTensorSpan<double>([1, 2, 3, 4], [2, 2])));
        }
    }

    [Fact]
    public void ATensorThatRepeatsItsStorageCannotAskForTooMuchMemory()
    {
        double[] positions = [.. Enumerable.Range(0, 40_000).Select(i => (double)i)];
        double[] one = [1];

        Assert.Throws<ArgumentException>(
            "values", () => ContourGrid.Copy(positions, positions, new ReadOnlyTensorSpan<double>(one, [40_000, 40_000], [0, 0])));
    }

    [Fact]
    public void AFunctionIsCalledOncePerPositionRowByRow()
    {
        var calls = new List<(double, double)>();
        var grid = ContourGrid.Sample((x, y) =>
        {
            calls.Add((x, y));
            return x == 1 ? 1 / (y - 2) : x + y;
        }, new(0, 2), new(2, 4), 3, 2);

        Assert.Equal([(0, 2), (1, 2), (2, 2), (0, 4), (1, 4), (2, 4)], calls);
        Assert.Equal(Grid([0, 1, 2], [2, 4], [2, Missing, 4, 4, 0.5, 6]), grid);
    }

    [Fact]
    public void InvalidSamplesFailBeforeTheFunctionRuns()
    {
        var calls = 0;
        double Count(double x, double y)
        {
            calls++;
            return x + y;
        }

        Assert.Throws<ArgumentNullException>("function", () => ContourGrid.Sample(null!, new(0, 1), new(0, 1), 2, 2));
        Assert.Throws<ArgumentException>("x", () => ContourGrid.Sample(Count, new(1, 1), new(0, 1), 2, 2));
        Assert.Throws<ArgumentException>("y", () => ContourGrid.Sample(Count, new(0, 1), new(0, double.PositiveInfinity), 2, 2));
        Assert.Throws<ArgumentOutOfRangeException>("xCount", () => ContourGrid.Sample(Count, new(0, 1), new(0, 1), 1, 2));
        Assert.Throws<ArgumentOutOfRangeException>("yCount", () => ContourGrid.Sample(Count, new(0, 1), new(0, 1), 2, 1));
        // Check both counts before building the first grid, where three positions would round to two.
        Assert.Throws<ArgumentOutOfRangeException>("yCount", () => ContourGrid.Sample(Count, new(1, Math.BitIncrement(1)), new(0, 1), 3, 0));
        Assert.Throws<ArgumentOutOfRangeException>("yCount", () => ContourGrid.Sample(Count, new(0, 1), new(0, 1), 40_000, 40_000));
        Assert.Throws<ArgumentOutOfRangeException>("yCount", () => ContourGrid.Sample(Count, new(0, 1), new(1, Math.BitIncrement(1)), 2, 3));
        Assert.Equal(0, calls);

        var failure = new ArithmeticException();
        Assert.Same(failure, Assert.Throws<ArithmeticException>(
            () => ContourGrid.Sample((_, _) => throw failure, new(0, 1), new(0, 1), 2, 2)));
    }

    [Fact]
    public void LevelsMustBeFiniteAndIncrease()
    {
        double[][] invalid = [[Missing], [double.PositiveInfinity], [1, 1], [2, 1], [0, double.NegativeInfinity]];
        foreach (var levels in invalid)
        {
            Assert.Throws<ArgumentException>("levels", () => ContourLevels.Copy(levels));
        }

        Assert.Empty(ContourLevels.Copy([]));
        Assert.Equal([-1.0, 0, 2], ContourLevels.Copy([-1, 0, 2]));
    }

    [Fact]
    public void AutomaticLevelsAreRoundAndInsideTheRange()
    {
        // The plane goes from 0 to 4. A half is the smallest round step that is at least an eighth of that.
        Assert.Equal([0.5, 1, 1.5, 2, 2.5, 3, 3.5], ContourLevels.Choose(Plane()));
        Assert.Equal([0.2, 0.4, 0.6, 0.8], ContourLevels.Choose(Grid([0, 1], [0, 1], [0, 1, 1, 0])));

        // The errors go from 0.707 to 3.606, and an eighth of the difference is 0.36.
        var errors = ContourGrid.Sample(FitError, new(-2, 3), new(-2, 2), 101, 81);
        Assert.Equal([1.0, 1.5, 2, 2.5], ContourLevels.Choose(errors).Take(4));
    }

    [Fact]
    public void AutomaticLevelsNeedTwoDifferentValuesWithRoomBetweenThem()
    {
        Assert.Empty(ContourLevels.Choose(Grid([0, 1], [0, 1], [3, 3, 3, Missing])));
        Assert.Empty(ContourLevels.Choose(Grid([0, 1], [0, 1], [1, 1, 1, Math.BitIncrement(1)])));

        var wide = ContourLevels.Choose(Grid([0, 1], [0, 1], [double.MinValue, 0, 0, double.MaxValue]));
        Assert.InRange(wide.Length, 4, 8);
        Assert.Equal(wide, ContourLevels.Copy(wide.AsSpan()));
    }

    [Fact]
    public void AutomaticLevelsNumberFromFourToEight()
    {
        for (var i = 0; i < 500; i++)
        {
            var (low, width) = (i * 0.37, Math.Pow(10, (i % 100) / 50.0));
            var levels = ContourLevels.Choose(Grid([0, 1], [0, 1], [low, low, low, low + width]));
            Assert.InRange(levels.Length, 4, 8);
        }
    }

    // Root mean squared error of the line slope · x + intercept at the points (-1, -1), (0, 1) and (1, 0). The best line has a slope
    // of 1/2 and an intercept of 0, with an error of √(1/2).
    private static double FitError(double slope, double intercept)
    {
        var (a, b, c) = (intercept - slope + 1, intercept - 1, intercept + slope);
        return Math.Sqrt(((a * a) + (b * b) + (c * c)) / 3);
    }

    // z = x + y for x and y from 0 to 2.
    private static ContourGrid Plane(int? missing = null)
    {
        double[] values = [0, 1, 2, 1, 2, 3, 2, 3, 4];
        if (missing is { } index)
        {
            values[index] = Missing;
        }

        return Grid([0, 1, 2], [0, 1, 2], values);
    }

    private static ContourGrid Grid(double[] x, double[] y, double[] values, int? rows = null)
    {
        var height = rows ?? y.Length;
        return ContourGrid.Copy(x, y, new ReadOnlyTensorSpan<double>(values, [height, values.Length / height]));
    }

    private static PreparedTable Table(ContourGrid grid, params ReadOnlySpan<double> levels) =>
        ContourLines.Trace(grid, ContourLevels.Copy(levels)).CreateTable(grid);

    private static ImmutableArray<string> Describe(ContourGrid grid, params ReadOnlySpan<double> levels)
    {
        var lines = ContourLines.Trace(grid, ContourLevels.Copy(levels));
        return [.. lines.Lines.Select(line => string.Join(" ", Enumerable.Range(line.Points.Start, line.Points.Length)
            .Select(i => string.Create(CultureInfo.InvariantCulture, $"({lines.X[i]}, {lines.Y[i]})"))))];
    }
}
