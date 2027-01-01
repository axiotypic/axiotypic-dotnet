// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Drawing;
using Axiotypic.Drawing.Raster;

namespace Axiotypic.Plot.Tests;

/// <summary>Compares the painted surface with a direct search along the line of sight, which knows nothing about the paint order.</summary>
public class SurfaceTests
{
    private const double Missing = double.NaN;

    // On a box this wide, the lines are so thin that a sampled position is either on one or clear of it.
    private const double VeryWide = 1e7;

    private static readonly Rgba32 _color = Rgba32.FromRgb(100, 150, 200);

    public static TheoryData<string, double, double> Views { get; } = [.. ListViews()];

    [Fact]
    public void ACornerOfTheBoxIsWhereTheDesignPutsIt()
    {
        // By hand, with cos 30° = 0.8660254 and sin 30° = 0.5. The corner is at u = v = w = 0.5.
        var seen = new SurfaceView(30, 30).See(new(0.5, 0.5, 0.5));
        Assert.Equal(0.6830127, seen.Right, 1e-7);
        Assert.Equal(-0.3080127, seen.Down, 1e-7);
        Assert.Equal(0.0334936, seen.Depth, 1e-7);

        var page = new SurfaceProjection(new(30, 30), 100, new(320, 240)).ToPage(new BoxPoint(0.5, 0.5, 0.5));
        Assert.Equal(388.30127, page.X, 1e-5);
        Assert.Equal(209.19873, page.Y, 1e-5);
    }

    [Theory]
    [InlineData(30)]
    [InlineData(120)]
    [InlineData(210)]
    [InlineData(300)]
    public void EqualStepsAlongAnAxisAreEqualOnThePage(double turn)
    {
        var projection = new SurfaceProjection(new(turn, 30), 400, new(320, 240));
        foreach (var place in (Func<double, BoxPoint>[])[u => new(u, -0.5, -0.5), v => new(-0.5, v, -0.5), w => new(-0.5, -0.5, w)])
        {
            var positions = Enumerable.Range(0, 6).Select(i => projection.ToPage(place((i / 5.0) - 0.5))).ToArray();
            var step = positions[1] - positions[0];
            Assert.True(Math.Abs(step.X) + Math.Abs(step.Y) > 10);
            for (var i = 1; i < positions.Length; i++)
            {
                Assert.Equal(step.X, (positions[i] - positions[i - 1]).X, 1e-9);
                Assert.Equal(step.Y, (positions[i] - positions[i - 1]).Y, 1e-9);
            }
        }
    }

    [Theory]
    [InlineData(0, 0.5, 0)]
    [InlineData(90, 0, 0.5)]
    [InlineData(180, -0.5, 0)]
    [InlineData(270, 0, -0.5)]
    [InlineData(-90, 0, -0.5)]
    [InlineData(360e15, 0.5, 0)]
    public void AQuarterTurnIsExact(double turn, double endOfX, double endOfY)
    {
        var view = new SurfaceView(turn, 30);
        Assert.Equal(endOfX, view.See(new(0.5, 0, 0)).Right);
        Assert.Equal(endOfY, view.See(new(0, 0.5, 0)).Right);
    }

    [Fact]
    public void AnyFiniteTurnAndAnyElevationBelowTheZenithAreValid()
    {
        var point = new BoxPoint(0.1, 0.2, 0.3);
        Assert.Equal(new SurfaceView(30, 30).See(point), new SurfaceView(390, 30).See(point));
        Assert.Equal(new SurfaceView(30, 30).See(point).Right, new SurfaceView(-330, 30).See(point).Right, 1e-12);
        _ = new SurfaceView(double.MaxValue, 0);
        _ = new SurfaceView(0, Math.BitDecrement(90));

        Assert.Equal("turn", Assert.Throws<ArgumentOutOfRangeException>(() => new SurfaceView(double.NaN, 30)).ParamName);
        Assert.Equal("turn", Assert.Throws<ArgumentOutOfRangeException>(() => new SurfaceView(double.PositiveInfinity, 30)).ParamName);
        foreach (var elevation in new[] { -1e-9, 90, double.NaN })
        {
            Assert.Equal("elevation", Assert.Throws<ArgumentOutOfRangeException>(() => new SurfaceView(30, elevation)).ParamName);
        }
    }

    [Theory]
    [InlineData(0, -0.5, 0.5)]
    [InlineData(30, -0.5, 0.5)]
    [InlineData(90, -0.5, -0.5)]
    [InlineData(120, -0.5, -0.5)]
    [InlineData(180, 0.5, -0.5)]
    [InlineData(210, 0.5, -0.5)]
    [InlineData(270, 0.5, 0.5)]
    [InlineData(300, 0.5, 0.5)]
    public void TheWallsAreBehindTheBox(double turn, double farU, double farV)
    {
        var view = new SurfaceView(turn, 30);
        Assert.Equal((farU, farV), (view.FarU, view.FarV));
        Assert.True(view.See(new(farU, 0, 0)).Depth >= view.See(new(-farU, 0, 0)).Depth);
        Assert.True(view.See(new(0, farV, 0)).Depth >= view.See(new(0, -farV, 0)).Depth);
    }

    [Theory]
    [MemberData(nameof(Views))]
    public void TheNearestCellIsOnTop(string name, double turn, double elevation)
    {
        ArgumentNullException.ThrowIfNull(name);
        var scene = Scene.Create(name, turn, elevation, 500);
        var (found, severalDeep) = (0, 0);
        foreach (var share in Shares(5, 2000).Chunk(2))
        {
            var (right, down) = ((share[0] * 1.5) - 0.75, (share[1] * 1.2) - 0.6);
            var hits = scene.Search(right, down);
            var painted = scene.Marks.FindLast(mark => mark.IsFill && mark.Covers(scene.ToPage(right, down)));
            if (hits.Count == 0)
            {
                Assert.Null(painted);
                continue;
            }

            found++;
            severalDeep += hits.Select(hit => hit.Cell).Distinct().Count() > 1 ? 1 : 0;
            Assert.NotNull(painted);
            if (!scene.IsCut)
            {
                // No other cell has the same four corners.
                var nearest = hits.MinBy(hit => hit.Depth).Cell;
                Assert.All(scene.CornersOf(nearest), corner => Assert.Contains(painted.Points, point => IsSame(point, corner)));
            }
        }

        Assert.True(found > 100);

        // A surface that never hides itself would pass with any order.
        Assert.True(severalDeep > 10 || elevation > 45 || name.StartsWith("bowl", StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(Views))]
    public void ALineShowsWhereNothingIsInFrontOfIt(string name, double turn, double elevation)
    {
        ArgumentNullException.ThrowIfNull(name);

        // At a quarter turn many cells are seen end on and share their edges on the page, so no search can tell them apart.
        var scene = Scene.Create(name, turn % 90 == 0 ? turn + 1 : turn, elevation, VeryWide);
        var (shown, hidden) = (0, 0);
        foreach (var ((from, to), shares) in scene.Edges.Zip(Shares(7, 2 * scene.Edges.Count()).Chunk(2)))
        {
            foreach (var share in shares)
            {
                var at = Scene.Mix(from, to, 0.03 + (0.94 * share));
                if (!Scene.IsInside(at))
                {
                    continue;
                }

                var (right, down, depth) = scene.See(at);
                var isHidden = scene.Search(right, down).Exists(hit => hit.Depth < depth - 1e-7);
                var top = scene.Marks.FindLast(mark => mark.Covers(scene.ToPage(right, down)));
                Assert.NotNull(top);
                Assert.Equal(isHidden, top.Color == _color);
                (shown, hidden) = (shown + (isHidden ? 0 : 1), hidden + (isHidden ? 1 : 0));
            }
        }

        Assert.True(shown > 100);
        Assert.True(hidden > 20 || elevation > 45 || name.StartsWith("bowl", StringComparison.Ordinal));
    }

    [Fact]
    public void AFoldedCellHidesPartOfItsOwnFarEdge()
    {
        var scene = new Scene([0, 1], [0, 1], [1, 0, 0, 1], 0, Math.Atan(0.25) * 180 / Math.PI, VeryWide);

        // The far edge is at y = 1, where z = x. Nearer parts of the cell are in front of it up to some x below 0.5.
        Assert.Equal(_color, TopAt(0.3));
        Assert.Equal(SurfacePainter.Shade(_color), TopAt(0.7));

        Rgba32 TopAt(double x)
        {
            var (right, down, _) = scene.See([x - 0.5, 0.5, x - 0.5]);
            return scene.Marks.FindLast(mark => mark.Covers(scene.ToPage(right, down)))!.Color;
        }
    }

    [Fact]
    public void OneMissingValueLeavesAHoleOfFourCells()
    {
        double[] positions = [0, 1, 2, 3, 4];
        var values = new double[25];
        Assert.Equal(16, Count(values));

        values[12] = Missing;
        Assert.Equal(12, Count(values));

        // A missing corner belongs to one cell only.
        values[12] = 0;
        values[0] = Missing;
        Assert.Equal(15, Count(values));

        int Count(double[] values) => new Scene(positions, positions, values, 30, 60, 300).Marks.Count(mark => mark.IsFill);
    }

    [Fact]
    public void FixedLimitsKeepEveryMarkInTheBox()
    {
        // The root mean squared error of a line through (-1, -1), (0, 1) and (1, 0). It runs from 0.7071 to 2.6300.
        double[] slopes = [.. Enumerable.Range(0, 51).Select(i => (i - 20) / 10.0)];
        double[] intercepts = [.. Enumerable.Range(0, 31).Select(i => (i - 15) / 10.0)];
        double[] errors = [.. intercepts.SelectMany(b => slopes.Select(a => Math.Sqrt(0.5 + (2 * (a - 0.5) * (a - 0.5) / 3) + (b * b))))];
        foreach (var turn in new[] { 30, 120, 210, 300 })
        {
            var whole = new Scene(slopes, intercepts, errors, turn, 30, 400, z: (0.5, 3));
            var cut = new Scene(slopes, intercepts, errors, turn, 30, 400, z: (0.5, 2.5));
            Assert.Equal(1500, whole.Marks.Count(mark => mark.IsFill));
            Assert.InRange(cut.Marks.Count(mark => mark.IsFill), 1000, 1499);
            Assert.All(cut.Marks, mark => Assert.All(mark.Points, point => Assert.True(cut.IsInBox(point))));
        }
    }

    [Fact]
    public void ValuesFarOutsideTheLimitsAreCutToo()
    {
        // The positions are too large for a double.
        var scene = new Scene([0, 1, 2], [0, 1, 2], [0, 1e308, 0, -1e308, 0, 1e308, 0, -1e308, 0], 30, 30, 400, z: (-1e-9, 1e-9));
        Assert.NotEmpty(scene.Marks);
        Assert.All(scene.Marks, mark => Assert.All(mark.Points, point => Assert.True(scene.IsInBox(point))));
    }

    /// <summary>Cells that are far larger than the box, or that cross a limit by less than a position can show.</summary>
    public static TheoryData<double[], double[], double, double, double, double, double> Extremes { get; } = new()
    {
        // The values of x and of z at their two ends, the limits of z, where the surface enters and leaves the box as shares of the
        // width of x, and the limit of x.
        { [0, 1], [-1e-18, 1e-18], 0, 1, 0.5, 1, 1 },
        { [0, 1], [1e308, -5e307], -1, 1, 2.0 / 3, 2.0 / 3, 1 },
        { [0, 1], [4e15, -1e15], -0.5, 0.5, 0.8, 0.8, 1 },
        { [0, 1], [1e20, -1e20], -0.5, 0.5, 0.5, 0.5, 1 },
        { [0, 1], [1e308, -1e308], -1e-300, 1e-300, 0.5, 0.5, 1 },

        // The surface rises along the diagonal of the box, which is a tiny part of the cell.
        { [-1e20, 1e20], [-1e20, 1e20], -0.5, 0.5, 0, 1, 0.5 },
    };

    [Theory]
    [MemberData(nameof(Extremes))]
    public void AnExtremeCellIsCutAtTheRightPlace(
        double[] x, double[] row, double bottom, double top, double enter, double leave, double limitOfX)
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(row);
        var limits = limitOfX == 1 ? (x[0], x[1]) : (-limitOfX, limitOfX);
        var scene = new Scene(x, [0, 1], [.. row, .. row], 30, 30, 400, (bottom, top), limits);
        var fill = Assert.Single(scene.Marks, mark => mark.IsFill);

        // The surface does not change along y, so its edge at each end is a line across the box.
        var (first, last) = row[0] < row[1] ? (-0.5, 0.5) : (0.5, -0.5);
        last = top == 1 && row[1] == 1e-18 ? -0.5 : last;
        double[][] corners = [[enter - 0.5, -0.5, first], [enter - 0.5, 0.5, first], [leave - 0.5, -0.5, last], [leave - 0.5, 0.5, last]];
        Assert.All(corners, corner => Assert.Contains(fill.Points, point => IsSame(point, At(corner))));
        var (left, right) = (corners.Min(corner => At(corner).X), corners.Max(corner => At(corner).X));
        Assert.All(fill.Points, point => Assert.InRange(point.X, left - 1e-6, right + 1e-6));

        // Both edges along x show in full, so each has a stroke and a line from end to end.
        foreach (var v in new[] { -0.5, 0.5 })
        {
            var (from, to) = (At([enter - 0.5, v, first]), At([leave - 0.5, v, last]));
            Assert.Equal(2, scene.Marks.SelectMany(mark => mark.IsFill ? [] : mark.Contours).Count(contour =>
                contour.Exists(point => IsSame(point, from)) && contour.Exists(point => IsSame(point, to))));
        }

        PointD At(double[] corner)
        {
            var (toRight, down, _) = scene.See(corner);
            return scene.ToPage(toRight, down);
        }
    }

    [Fact]
    public void AnAxisPlacesTheGridInTheBox()
    {
        var grid = Grid([1, 10, 100], [0, 1], [5, 5, 5, 5, 5, 5]);
        var (y, z) = (SurfaceBox.Scale(Domain(0, 1), ScaleKind.Linear, false), SurfaceBox.Scale(Domain(0, 20), ScaleKind.Linear, false));

        // The second position is halfway on the logarithmic axis and an eleventh of the way on the linear one.
        Check(0, ScaleKind.Log10, false);
        Check(0, ScaleKind.Log10, true);
        Check((1.0 / 11) - 0.5, ScaleKind.Linear, false);

        void Check(double second, ScaleKind kind, bool reversed)
        {
            var shape = new SurfaceShape(grid, new(SurfaceBox.Scale(Domain(1, 100), kind, reversed), y, z));
            Assert.Equal(!reversed, shape.ColumnsIncrease);

            // From straight ahead at the floor, the distance to the right is the position along x.
            var projection = new SurfaceProjection(new(0, 0), 1, new(0, 0));
            var points = shape.GetCell(0, 0, projection.View)!.Outline(projection)!.Points;
            Assert.Equal(reversed ? 0.5 : -0.5, points[0].X);
            Assert.Equal(second, points[1].X, 1e-12);
        }
    }

    [Fact]
    public void TheBackgroundDoesNotShowBetweenCells()
    {
        const double width = 300;
        double[] positions = [.. Enumerable.Range(0, 31).Select(i => (double)i)];
        var projection = new SurfaceProjection(new(37, 50), width, new(160, 160));
        var shape = Shape(positions, positions, new double[positions.Length * positions.Length], (-1, 1));
        using var onBlack = Render(Colors.Black);
        using var onWhite = Render(Colors.White);

        var (sinTurn, cosTurn) = Math.SinCos(37 * Math.PI / 180);
        var sinElevation = Math.Sin(50 * Math.PI / 180);
        var (count, largest) = (0, 0);
        for (var row = 0; row < onBlack.Height; row++)
        {
            var dark = onBlack.GetRowSpan(row);
            var light = onWhite.GetRowSpan(row);
            for (var column = 0; column < onBlack.Width; column++)
            {
                // The surface is level, so each pixel has one position on it.
                var right = (column + 0.5 - 160) / width;
                var away = (160 - row - 0.5) / width / sinElevation;
                var (u, v) = ((right * cosTurn) - (away * sinTurn), (right * sinTurn) + (away * cosTurn));
                if (Math.Abs(u) < 0.48 && Math.Abs(v) < 0.48)
                {
                    count++;
                    largest = Math.Max(largest, light[column * 4] - dark[column * 4]);
                }
            }
        }

        // Only the background differs, so any difference between the two comes through the surface. An edge 0.33 units from the middle
        // of a pixel leaves the most. The two fills cover 83% and 17% of the pixel, and a line 1 unit wide covers 83%. The grid line
        // covers part of the rest, which leaves 7 of 255 levels, and rounding can add 1. Without the wide line, 32 would be left.
        Assert.True(count > 50_000);
        Assert.InRange(largest, 0, 8);

        RasterBitmap Render(Rgba32 background)
        {
            var builder = new PictureBuilder(new(320, 320));
            SurfacePainter.PaintSurface(builder, shape, projection, _color, TestContext.Current.CancellationToken);
            return Rasterizer.Render(builder.Build(), background: background, cancellationToken: TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public void TheBoxHasALineAtEachTickOnTheFloorAndTheFarWalls()
    {
        // At a turn of zero the walls are at the left and at the back.
        var projection = new SurfaceProjection(new(0, 30), 100, new(0, 0));
        var builder = new PictureBuilder(new(100, 100));
        SurfacePainter.PaintBox(builder, projection, [0.1], [0.2], [0.3], PlotTheme.Light);
        var mark = Assert.Single(MarkSink.Read(builder.Build()));
        Assert.Equal(42, mark.Color.A);

        Assert.Equal(8, mark.Contours.Count);
        AssertHas(new(0.1, -0.5, -0.5), new(0.1, 0.5, -0.5), new(0.1, 0.5, 0.5));
        AssertHas(new(0.5, 0.2, -0.5), new(-0.5, 0.2, -0.5), new(-0.5, 0.2, 0.5));
        AssertHas(new(0.5, 0.5, 0.3), new(-0.5, 0.5, 0.3), new(-0.5, -0.5, 0.3));

        void AssertHas(params BoxPoint[] line) =>
            Assert.Contains(mark.Contours, contour => contour.Zip(line, (point, at) => IsSame(point, projection.ToPage(at))).All(same => same));
    }

    [Fact]
    public void DrawingStopsWhenItIsCanceled()
    {
        var shape = Shape([0, 1], [0, 1], [0, 0, 0, 0], (0, 1));
        var projection = new SurfaceProjection(new(30, 30), 100, new(0, 0));
        Assert.Throws<OperationCanceledException>(
            () => SurfacePainter.PaintSurface(new(new(10, 10)), shape, projection, _color, new(canceled: true)));
    }

    private static IEnumerable<TheoryDataRow<string, double, double>> ListViews()
    {
        foreach (var turn in new[] { 30.0, 120, 210, 300 })
        {
            yield return new("ridge", turn, 30);
            yield return new("rough", turn, 30);
            yield return new("rough, reversed", turn, 30);
            yield return new("rough, hole", turn, 30);
            yield return new("rough, cut", turn, 30);
        }

        foreach (var turn in new[] { 0, 90, 180, 359.5 })
        {
            yield return new("ridge", turn, 20.5);
            yield return new("rough, cut", turn, 60);
        }

        yield return new("bowl", 30, 20.5);
        yield return new("rough", 200, 0.5);
        yield return new("rough, hole", 75, 85);
    }

    private static double[] Shares(int seed, int count)
    {
#pragma warning disable CA5394 // These numbers protect nothing. A fixed seed repeats the test.
        var random = new Random(seed);
        return [.. Enumerable.Range(0, count).Select(_ => random.NextDouble())];
#pragma warning restore CA5394
    }

    private static bool IsSame(PointD a, PointD b) => Math.Abs(a.X - b.X) < 1e-6 && Math.Abs(a.Y - b.Y) < 1e-6;

    private static ContourGrid Grid(double[] x, double[] y, double[] values) =>
        ContourGrid.Copy(x, y, new ReadOnlyTensorSpan<double>(values, [y.Length, x.Length]));

    private static PreparedDomain Domain(double start, double end) => new(ExactNumber.FromDouble(start), ExactNumber.FromDouble(end));

    private static SurfaceShape Shape(
        double[] x, double[] y, double[] values, (double Start, double End) z, (double Start, double End)? limitsOfX = null,
        bool reversed = false)
    {
        var (start, end) = limitsOfX ?? (x[0], x[^1]);
        return new(Grid(x, y, values), new(
            SurfaceBox.Scale(Domain(start, end), ScaleKind.Linear, reversed),
            SurfaceBox.Scale(Domain(y[0], y[^1]), ScaleKind.Linear, reversed),
            SurfaceBox.Scale(Domain(z.Start, z.End), ScaleKind.Linear, false)));
    }

    /// <summary>A painted surface, and the same surface for a direct search. The search follows the formulas of the design.</summary>
    private sealed class Scene
    {
        private readonly double _sinTurn;
        private readonly double _cosTurn;
        private readonly double _sinElevation;
        private readonly double _cosElevation;
        private readonly double _width;
        private readonly List<double[][]> _cells = [];
        private readonly List<Triangle> _triangles;

        public Scene(
            double[] x, double[] y, double[] values, double turn, double elevation, double width, (double Start, double End)? z = null,
            (double Start, double End)? limitsOfX = null, bool reversed = false)
        {
            (_sinTurn, _cosTurn) = Math.SinCos(turn * Math.PI / 180);
            (_sinElevation, _cosElevation) = Math.SinCos(elevation * Math.PI / 180);
            _width = width;
            var height = z ?? (0, 1);
            var across = limitsOfX ?? (x[0], x[^1]);
            IsCut = z is not null || limitsOfX is not null;
            for (var row = 0; row < y.Length - 1; row++)
            {
                for (var column = 0; column < x.Length - 1; column++)
                {
                    double[][] corners = [At(column, row), At(column + 1, row), At(column + 1, row + 1), At(column, row + 1)];
                    if (corners.All(corner => double.IsFinite(corner[2])))
                    {
                        _cells.Add(corners);
                    }
                }
            }

            _triangles = [.. _cells.SelectMany((corners, cell) => Split(corners, cell))];
            var builder = new PictureBuilder(new(1000, 1000));
            SurfacePainter.PaintSurface(
                builder, Shape(x, y, values, height, limitsOfX, reversed), new(new(turn, elevation), width, new(0, 0)), _color,
                CancellationToken.None);
            Marks = MarkSink.Read(builder.Build());

            double[] At(int column, int row)
            {
                var (u, v) = (Share(x[column], across), Share(y[row], (y[0], y[^1])));
                return [reversed ? -u : u, reversed ? -v : v, Share(values[(row * x.Length) + column], height)];
            }

            static double Share(double value, (double Start, double End) limits) => ((value - limits.Start) / (limits.End - limits.Start)) - 0.5;
        }

        public List<Mark> Marks { get; }

        public bool IsCut { get; }

        public IEnumerable<(double[] From, double[] To)> Edges =>
            _cells.SelectMany(cell => Enumerable.Range(0, 4).Select(i => (cell[i], cell[(i + 1) % 4])));

        public static Scene Create(string name, double turn, double elevation, double width)
        {
            double[] x = [.. Enumerable.Range(0, 15).Select(i => (i / 7.0) - 1)];
            double[] y = [.. Enumerable.Range(0, 13).Select(i => (i / 6.0) - 1)];
            var heights = Shares(11, x.Length * y.Length);
            double[] values = [.. y.SelectMany((b, row) => x.Select((a, column) => name.Split(',')[0] switch
            {
                // It runs at about 45° to the line of sight at each of the four turns, so it hides the ground behind it in all of them.
                "ridge" => 0.1 + (0.8 * Math.Exp(-40 * Math.Pow(a - (0.27 * b), 2))) + (0.05 * Math.Sin(5 * b)),
                "bowl" => (a * a / 2) + (b * b / 2),
                _ => heights[(row * x.Length) + column],
            }))];
            if (name.EndsWith("hole", StringComparison.Ordinal))
            {
                values[(6 * x.Length) + 7] = Missing;
            }

            return name.EndsWith("cut", StringComparison.Ordinal)
                ? new(x, y, values, turn, elevation, width, (0.2, 0.7), (-0.8, 0.9))
                : new(x, y, values, turn, elevation, width, reversed: name.EndsWith("reversed", StringComparison.Ordinal));
        }

        public static double[] Mix(double[] from, double[] to, double share) =>
            [.. from.Zip(to, (first, last) => first + (share * (last - first)))];

        public static bool IsInside(double[] point) => point.All(coordinate => Math.Abs(coordinate) <= 0.5);

        public (double Right, double Down, double Depth) See(double[] at)
        {
            var away = (at[1] * _cosTurn) - (at[0] * _sinTurn);
            var up = at[2] / 2;
            return ((at[0] * _cosTurn) + (at[1] * _sinTurn), -(up * _cosElevation) - (away * _sinElevation),
                (away * _cosElevation) - (up * _sinElevation));
        }

        public PointD ToPage(double right, double down) => new(_width * right, _width * down);

        public IEnumerable<PointD> CornersOf(int cell) => _cells[cell].Select(See).Select(seen => ToPage(seen.Right, seen.Down));

        /// <summary>Finds every place where the line of sight through a position on the page meets the surface inside the box.</summary>
        public List<(int Cell, double Depth)> Search(double right, double down)
        {
            var hits = new List<(int Cell, double Depth)>();
            foreach (var (cell, corners, (a, b, c), area) in _triangles)
            {
                if (right < Math.Min(a.Right, Math.Min(b.Right, c.Right)) || right > Math.Max(a.Right, Math.Max(b.Right, c.Right)))
                {
                    continue;
                }

                var (pX, pY) = (right - a.Right, down - a.Down);
                var toB = ((pX * (c.Down - a.Down)) - (pY * (c.Right - a.Right))) / area;
                var toC = (((b.Right - a.Right) * pY) - ((b.Down - a.Down) * pX)) / area;
                if (toB < 0 || toC < 0 || toB + toC > 1)
                {
                    continue;
                }

                double[] at = [At(0), At(1), At(2)];
                if (IsInside(at))
                {
                    hits.Add((cell, See(at).Depth));
                }

                double At(int axis) =>
                    corners[0][axis] + (toB * (corners[1][axis] - corners[0][axis])) + (toC * (corners[2][axis] - corners[0][axis]));
            }

            return hits;
        }

        /// <summary>Says whether a position is inside the outline of the box, which is the sum of three lines.</summary>
        public bool IsInBox(PointD point)
        {
            (double X, double Y)[] sides = [.. new double[][] { [0.5, 0, 0], [0, 0.5, 0], [0, 0, 0.5] }.Select(See)
                .Select(seen => (_width * seen.Right, _width * seen.Down))];
            return sides.All(side => Math.Abs((side.X * point.Y) - (side.Y * point.X))
                <= sides.Sum(other => Math.Abs((side.X * other.Y) - (side.Y * other.X))) + 1e-6);
        }

        /// <summary>Splits a cell into the triangles that are not seen end on.</summary>
        private IEnumerable<Triangle> Split(double[][] corners, int cell)
        {
            double[] middle = [.. Enumerable.Range(0, 3).Select(axis => corners.Average(corner => corner[axis]))];
            for (var i = 0; i < 4; i++)
            {
                double[][] triangle = [corners[i], corners[(i + 1) % 4], middle];
                var (a, b, c) = (See(triangle[0]), See(triangle[1]), See(triangle[2]));
                var area = ((b.Right - a.Right) * (c.Down - a.Down)) - ((b.Down - a.Down) * (c.Right - a.Right));
                if (Math.Abs(area) > 1e-14)
                {
                    yield return new(cell, triangle, (a, b, c), area);
                }
            }
        }

        private sealed record Triangle(
            int Cell, double[][] Corners,
            ((double Right, double Down, double Depth) A, (double Right, double Down, double Depth) B, (double Right, double Down, double Depth) C) Seen,
            double Area);
    }

    /// <summary>A filled area or a line, in the order of painting.</summary>
    private sealed record Mark(List<List<PointD>> Contours, RectD Bounds, Rgba32 Color, double? LineWidth)
    {
        public bool IsFill => LineWidth is null;

        public IEnumerable<PointD> Points => Contours.SelectMany(contour => contour);

        public bool Covers(PointD point)
        {
            var reach = (LineWidth ?? 0) / 2;
            if (point.X < Bounds.X - reach || point.X > Bounds.Right + reach || point.Y < Bounds.Y - reach || point.Y > Bounds.Bottom + reach)
            {
                return false;
            }

            return IsFill ? Winding(point) != 0 : Contours.Exists(contour => contour.Zip(contour.Skip(1)).Any(
                line => Distance(point, line.First, line.Second) <= reach));
        }

        private int Winding(PointD point)
        {
            var winding = 0;
            foreach (var contour in Contours)
            {
                for (var i = 0; i < contour.Count; i++)
                {
                    var (a, b) = (contour[i], contour[(i + 1) % contour.Count]);
                    var side = ((b.X - a.X) * (point.Y - a.Y)) - ((b.Y - a.Y) * (point.X - a.X));
                    winding += a.Y <= point.Y && b.Y > point.Y && side > 0 ? 1 : a.Y > point.Y && b.Y <= point.Y && side < 0 ? -1 : 0;
                }
            }

            return winding;
        }

        private static double Distance(PointD point, PointD from, PointD to)
        {
            var (dx, dy) = (to.X - from.X, to.Y - from.Y);
            var length = (dx * dx) + (dy * dy);
            var share = length == 0 ? 0 : Math.Clamp((((point.X - from.X) * dx) + ((point.Y - from.Y) * dy)) / length, 0, 1);
            return double.Hypot(point.X - from.X - (share * dx), point.Y - from.Y - (share * dy));
        }
    }

    private sealed class MarkSink : PictureSink
    {
        private readonly List<Mark> _marks = [];

        public static List<Mark> Read(Picture picture)
        {
            var sink = new MarkSink();
            picture.Replay(sink);
            return sink._marks;
        }

        public override void FillPath(Path2D path, Rgba32 color) => _marks.Add(new(Split(path), path.Bounds!.Value, color, null));

        public override void DrawPath(Path2D path, Pen pen) => _marks.Add(new(Split(path), path.Bounds!.Value, pen.Color, pen.Width));

        public override void DrawSymbols(Path2D symbol, ReadOnlySpan<PointD> positions, Rgba32? fill, Pen? outline) =>
            throw new InvalidOperationException("A surface has no symbols.");

        public override bool BeginPicture(Picture picture, Affine2D transform, RectD? clip) =>
            throw new InvalidOperationException("A surface has no nested pictures.");

        public override void EndPicture()
        {
        }

        private static List<List<PointD>> Split(Path2D path)
        {
            var contours = new List<List<PointD>>();
            var next = 0;
            foreach (var command in path.Commands)
            {
                if (command == PathCommand.Move)
                {
                    contours.Add([]);
                }

                if (command != PathCommand.Close)
                {
                    contours[^1].Add(path.Points[next++]);
                }
            }

            return contours;
        }
    }
}
