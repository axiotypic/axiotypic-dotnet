// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text.Json;

namespace Axiotypic.Drawing.Tests;

public class RectangleTests
{
    private const double Large = double.MaxValue;

    private static readonly RectD s_box = new(-10, -20, 30, 40);

    [Fact]
    public void EdgesCornerSizeAndCenterDescribeTheSameRectangle()
    {
        Assert.Equal((-10, -20, 20, 20), (s_box.Left, s_box.Top, s_box.Right, s_box.Bottom));
        Assert.Equal(new PointD(-10, -20), s_box.Location);
        Assert.Equal(new SizeD(30, 40), s_box.Size);
        Assert.Equal(new PointD(5, 0), s_box.Center);
    }

    [Fact]
    public void ALocationAndASizeGiveTheSameRectangleAsFourNumbers()
    {
        var rectangle = new RectD(new PointD(-10, -20), new SizeD(30, 40));

        Assert.Equal(s_box, rectangle);
        Assert.Equal(s_box.GetHashCode(), rectangle.GetHashCode());
        Assert.NotEqual(s_box, new RectD(s_box.Location, new SizeD(40, 30)));
        Assert.Equal(default, new RectD(default, default));
    }

    [Fact]
    public void ReversedCornersGiveTheSameEdges()
    {
        var rectangle = RectD.FromCorners(new(20, 20), new(-10, -20));

        Assert.Equal((-10, -20, 20, 20), (rectangle.Left, rectangle.Top, rectangle.Right, rectangle.Bottom));
        Assert.Equal(new PointD(5, 0), rectangle.Center);
    }

    [Fact]
    public void AnEdgeThatOverflowsReportsTheSuppliedSize()
    {
        var wide = new SizeD(Large, 1);
        var tall = new SizeD(1, Large);

        var width = Assert.Throws<ArgumentOutOfRangeException>("size", () => new RectD(new PointD(Large, 0), wide));
        var height = Assert.Throws<ArgumentOutOfRangeException>("size", () => new RectD(new PointD(0, Large), tall));

        Assert.Equal(wide, width.ActualValue);
        Assert.Equal(tall, height.ActualValue);
        Assert.Contains("edge", width.Message, StringComparison.Ordinal);
        Assert.Contains("edge", height.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TheCenterOfALargeRectangleIsFinite()
    {
        // The sum of the two edges is 1.5 times the largest double.
        var far = new RectD(Large / 2, -Large, Large / 2, Large / 2);

        Assert.Equal(new PointD(Large * 0.75, -Large * 0.75), far.Center);
        Assert.Equal(new PointD(0, 0), new RectD(-Large / 2, -Large / 2, Large, Large).Center);
    }

    [Fact]
    public void TheCenterOfARectangleWithoutASizeIsItsLocation()
    {
        Assert.Equal(new PointD(-3, 7), new RectD(-3, 7, 0, 0).Center);
        Assert.Equal(new PointD(-3, 9), new RectD(-3, 7, 0, 4).Center);
    }

    [Fact]
    public void TheCenterUsesTheWidthAndNotARoundedEdge()
    {
        var far = Math.ScaleB(1, 53);
        var box = new RectD(1 - far, 0, 2 * far, 1);

        // The right edge would be far + 1, which is not a double.
        Assert.Equal(far, box.Right);
        Assert.Equal(1, box.Center.X);
    }

    [Theory]
    [InlineData(-10, -20, true)] // The top-left corner
    [InlineData(-10, 0, true)] // The left edge
    [InlineData(5, -20, true)] // The top edge
    [InlineData(5, 0, true)]
    [InlineData(20, 0, false)] // The right edge
    [InlineData(5, 20, false)] // The bottom edge
    [InlineData(20, -20, false)]
    [InlineData(-10, 20, false)]
    [InlineData(20, 20, false)]
    [InlineData(-11, 0, false)]
    [InlineData(21, 0, false)]
    [InlineData(5, -21, false)]
    [InlineData(5, 21, false)]
    public void APointOnTheLeftOrTopEdgeIsInsideAndOneOnTheRightOrBottomIsNot(double x, double y, bool expected)
    {
        Assert.Equal(expected, s_box.Contains(new PointD(x, y)));
    }

    [Fact]
    public void ThePointsNextToTheRightAndBottomEdgesAreInside()
    {
        Assert.True(s_box.Contains(new PointD(Math.BitDecrement(20), Math.BitDecrement(20))));
        Assert.False(s_box.Contains(new PointD(Math.BitDecrement(-10), 0)));
        Assert.False(s_box.Contains(new PointD(0, Math.BitDecrement(-20))));
    }

    [Fact]
    public void EachPointOfAGridIsInOneCell()
    {
        RectD[] cells = [new(0, 0, 5, 5), new(5, 0, 5, 5), new(0, 5, 5, 5), new(5, 5, 5, 5)];
        for (var x = 0; x < 10; x++)
        {
            for (var y = 0; y < 10; y++)
            {
                var point = new PointD(x, y);
                _ = Assert.Single(cells, cell => cell.Contains(point));
            }
        }
    }

    [Fact]
    public void RoundingCanMakeCellsOverlapOrLeaveAGap()
    {
        // 12 * 0.1 + 0.1 is 1.3000000000000003, and 13 * 0.1 is 1.3.
        Assert.True(Cell(12).IntersectsWith(Cell(13)));
        Assert.True(Cell(12).Contains(new PointD(1.3, 0)) && Cell(13).Contains(new PointD(1.3, 0)));

        // 5 * 0.1 + 0.1 is 0.6, and 6 * 0.1 is 0.6000000000000001.
        Assert.False(Cell(5).IntersectsWith(Cell(6)));
        Assert.False(Cell(5).Contains(new PointD(0.6, 0)) || Cell(6).Contains(new PointD(0.6, 0)));

        static RectD Cell(int column) => new(column * 0.1, 0, 0.1, 1);
    }

    [Theory]
    [InlineData(-10, -20, 30, 40, true)] // Itself
    [InlineData(0, 0, 5, 5, true)]
    [InlineData(-10, 0, 5, 5, true)]
    [InlineData(0, -20, 5, 5, true)]
    [InlineData(15, 15, 5, 5, true)]
    [InlineData(20, 20, 0, 0, true)] // A point at the bottom right
    [InlineData(-11, 0, 5, 5, false)]
    [InlineData(0, -21, 5, 5, false)]
    [InlineData(16, 0, 5, 5, false)]
    [InlineData(0, 16, 5, 5, false)]
    [InlineData(-11, -21, 32, 42, false)] // Around it
    [InlineData(21, 0, 0, 0, false)]
    public void ARectangleInsideAnotherCanTouchItsEdges(double x, double y, double width, double height, bool expected)
    {
        Assert.Equal(expected, s_box.Contains(new RectD(x, y, width, height)));
    }

    [Fact]
    public void OverlappingRectanglesShareTheirMiddle()
    {
        var other = new RectD(10, -30, 30, 20);

        Assert.True(s_box.IntersectsWith(other));
        Assert.Equal(new RectD(10, -20, 10, 10), RectD.Intersect(s_box, other));
        Assert.Equal(new RectD(-10, -30, 50, 50), RectD.Union(s_box, other));
    }

    [Theory]
    [InlineData(20, -20, 5, 40)] // Touches on the right
    [InlineData(-15, -20, 5, 40)]
    [InlineData(-10, 20, 30, 5)]
    [InlineData(-10, -25, 30, 5)]
    [InlineData(20, 20, 5, 5)] // Touches at a corner
    [InlineData(30, 0, 5, 5)] // Apart
    [InlineData(0, 30, 5, 5)]
    [InlineData(0, 0, 0, 5)] // Inside, but with no area
    [InlineData(0, 0, 5, 0)]
    [InlineData(0, 0, 0, 0)]
    public void RectanglesThatShareNoAreaHaveNoIntersection(double x, double y, double width, double height)
    {
        var other = new RectD(x, y, width, height);

        Assert.False(s_box.IntersectsWith(other));
        Assert.False(other.IntersectsWith(s_box));
        Assert.Null(RectD.Intersect(s_box, other));
        Assert.Null(RectD.Intersect(other, s_box));
    }

    [Fact]
    public void ARectangleTooThinToMoveItsEdgeHasNoArea()
    {
        // Doubles near 1e16 are 2 apart, so the right edge is also 1e16.
        var thin = new RectD(1e16, 0, 0.5, 1);

        Assert.False(thin.IntersectsWith(thin));
        Assert.Null(RectD.Intersect(thin, thin));
    }

    [Fact]
    public void AUnionCoversRectanglesWithoutAnArea()
    {
        Assert.Equal(new RectD(-10, -20, 40, 40), RectD.Union(s_box, new RectD(30, 0, 0, 0)));
        Assert.Equal(new RectD(0, 0, 15, 10), RectD.Union(default, new RectD(5, 5, 10, 5)));
        Assert.Equal(new RectD(1, 2, 3, 0), RectD.Union(new RectD(1, 2, 0, 0), new RectD(4, 2, 0, 0)));
    }

    [Fact]
    public void ARectangleInsideAnotherKeepsItsExactSize()
    {
        // Measured from its edges, the width of each would be different: 0.30000000000000004 - 0.1 is not 0.2.
        var inner = new RectD(0.1, 0.1, 0.2, 0.2);
        var outer = new RectD(0.1, 0.1, 0.3, 0.3);
        Assert.NotEqual(inner.Width, inner.Right - inner.Left);
        Assert.NotEqual(outer.Width, outer.Right - outer.Left);

        Assert.Equal(inner, RectD.Intersect(inner, inner));
        Assert.Equal(inner, RectD.Intersect(inner, outer));
        Assert.Equal(inner, RectD.Intersect(outer, inner));
        Assert.Equal(inner, RectD.Union(inner, inner));
        Assert.Equal(outer, RectD.Union(inner, outer));
        Assert.Equal(outer, RectD.Union(outer, inner));
    }

    [Fact]
    public void OperationsAgreeWithACountOfUnitSquares()
    {
        // Every rectangle with whole edges from 0 to 3, including those without an area.
        var rectangles = (
            from left in Enumerable.Range(0, 4)
            from top in Enumerable.Range(0, 4)
            from right in Enumerable.Range(left, 4 - left)
            from bottom in Enumerable.Range(top, 4 - top)
            select (Box: new RectD(left, top, right - left, bottom - top), Squares: Squares(left, top, right, bottom))).ToArray();
        Assert.Equal(100, rectangles.Length);

        foreach (var (first, firstSquares) in rectangles)
        {
            foreach (var (second, secondSquares) in rectangles)
            {
                var shared = firstSquares & secondSquares;
                var intersection = RectD.Intersect(first, second);

                Assert.Equal(shared != 0, first.IntersectsWith(second));
                Assert.Equal(shared, intersection is { } area ? SquaresOf(area) : 0);
                Assert.Equal(shared != 0, intersection.HasValue);

                var union = RectD.Union(first, second);
                Assert.Equal(union, RectD.Union(second, first));
                Assert.True(union.Contains(first) && union.Contains(second));
                Assert.Equal(
                    (Math.Min(first.X, second.X), Math.Min(first.Y, second.Y)),
                    (union.X, union.Y));
                Assert.Equal(
                    (Math.Max(first.Right, second.Right), Math.Max(first.Bottom, second.Bottom)),
                    (union.Right, union.Bottom));
            }
        }

        static int SquaresOf(RectD box) => Squares((int)box.X, (int)box.Y, (int)box.Right, (int)box.Bottom);

        // One bit for each of the nine squares.
        static int Squares(int left, int top, int right, int bottom)
        {
            var squares = 0;
            for (var x = left; x < right; x++)
            {
                for (var y = top; y < bottom; y++)
                {
                    squares |= 1 << ((3 * y) + x);
                }
            }

            return squares;
        }
    }

    [Theory]
    [InlineData(1000, 1e-12)]
    [InlineData(1e300, 1e285)]
    public void RoundingNeverLosesAnEdge(double scale, double tolerance)
    {
        var numbers = new GeneratedNumbers(20270101);
        var overlaps = 0;
        for (var i = 0; i < 20_000; i++)
        {
            var (first, second) = (Next(), Next());
            var union = RectD.Union(first, second);

            Assert.True(union.Contains(first) && union.Contains(second));
            Assert.InRange(union.Right - Math.Max(first.Right, second.Right), 0, tolerance);
            Assert.InRange(union.Bottom - Math.Max(first.Bottom, second.Bottom), 0, tolerance);
            if (RectD.Intersect(first, second) is not { } shared)
            {
                continue;
            }

            overlaps++;
            Assert.Equal((Math.Max(first.X, second.X), Math.Max(first.Y, second.Y)), (shared.X, shared.Y));
            Assert.InRange(shared.Right - Math.Min(first.Right, second.Right), 0, tolerance);
            Assert.InRange(shared.Bottom - Math.Min(first.Bottom, second.Bottom), 0, tolerance);
        }

        Assert.InRange(overlaps, 1000, 19_000);

        RectD Next()
        {
            return new(
                numbers.Next(-scale, scale), numbers.Next(-scale, scale), numbers.Next(0, scale), numbers.Next(0, scale));
        }
    }

    [Fact]
    public void AnOverlapThatStartsFarFromZeroCanReachPastTheRectanglesItCameFrom()
    {
        // The exact width is far + 1, and the next double that covers it is far + 2.
        var far = Math.ScaleB(1, 53);
        var first = new RectD(-far, 0, far + 2, 1);
        var second = new RectD(1 - far, 0, far + 4, 1);
        var neighbor = new RectD(2, 0, 1, 1);

        var shared = RectD.Intersect(first, second)!.Value;

        Assert.Equal((2, 5, 3), (first.Right, second.Right, shared.Right));
        Assert.False(first.Contains(shared));
        Assert.False(first.IntersectsWith(neighbor));
        Assert.True(shared.IntersectsWith(neighbor));
    }

    [Fact]
    public void AUnionThatStartsFarFromZeroCanReachPastTheExactBoundingBox()
    {
        // The exact width is far + 1, and the next double that covers it is far + 2.
        var far = Math.ScaleB(1, 53);
        var first = new RectD(-far, 0, far, 1);
        var second = new RectD(0, 0, 1, 1);
        var neighbor = new RectD(1, 0, 1, 1);

        var union = RectD.Union(first, second);

        Assert.Equal(2, union.Right);
        Assert.False(first.IntersectsWith(neighbor) || second.IntersectsWith(neighbor));
        Assert.True(union.IntersectsWith(neighbor));
    }

    [Fact]
    public void AWidthThatDiffersFromItsRoundedEdgesIsKept()
    {
        // Doubles near 1e16 are 2 apart.
        var box = new RectD(1e16, 0, 2.5, 1);
        Assert.Equal(2, box.Right - box.Left);

        Assert.Equal(box, RectD.Union(box, box));
        Assert.Equal(box, RectD.Intersect(box, box));
    }

    [Fact]
    public void LargeRectanglesCanBeComparedAndShared()
    {
        var left = new RectD(-Large, -Large, Large, Large);
        var right = new RectD(-Large / 2, -Large / 2, Large, Large);

        Assert.Equal(new RectD(-Large / 2, -Large / 2, Large / 2, Large / 2), RectD.Intersect(left, right));
        Assert.True(left.Contains(new PointD(-Large, -Large)));
        Assert.False(left.Contains(right));
        Assert.Null(RectD.Intersect(left, new RectD(0, 0, Large, Large)));
        _ = Assert.Throws<OverflowException>(() => RectD.Union(left, right));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASharedWidthOrHeightIsKeptEvenWhenItsEdgesAreTooFarApartToSubtract(bool isTall)
    {
        // The right edge rounds up, so the distance back to the left edge rounds to infinity.
        var start = -3 * Math.ScaleB(1, 970);
        var (first, second) = (Create(0, 2), Create(1, 2));
        Assert.Equal(double.PositiveInfinity, isTall ? first.Bottom - first.Top : first.Right - first.Left);

        Assert.Equal(Create(1, 1), RectD.Intersect(first, second));
        Assert.Equal(Create(1, 1), RectD.Intersect(second, first));
        Assert.Equal(Create(0, 3), RectD.Union(first, second));
        Assert.Equal(Create(0, 3), RectD.Union(second, first));

        RectD Create(double position, double length)
        {
            return isTall ? new(position, start, length, Large) : new(start, position, Large, length);
        }
    }

    [Fact]
    public void AUnionThatOnlyTheLargestWidthCoversDoesNotOverflow()
    {
        var left = new RectD(-3 * Math.ScaleB(1, 970), 0, 5, 1);
        var right = new RectD(0, 0, Math.BitDecrement(Large), 1);
        var expected = new RectD(left.X, 0, Large, 1);

        Assert.Equal(right.Right, expected.Right);
        Assert.Equal(expected, RectD.Union(left, right));
        Assert.Equal(expected, RectD.Union(right, left));
        Assert.Equal(expected, RectD.FromCorners(left.Location, new(right.Right, right.Bottom)));
    }

    [Theory]
    [InlineData(0.1, 0.2, 0.20000000000000004)]
    [InlineData(1e16, 1.5, 2.5)]
    public void RectanglesWithTheSameEdgesGiveTheSameResultInEitherOrder(double start, double small, double large)
    {
        Assert.Equal(start + small, start + large);

        // Each rectangle has one of the two smaller sizes, so the order cannot decide both.
        var wide = new RectD(start, start, large, small);
        var tall = new RectD(start, start, small, large);

        Assert.Equal(new RectD(start, start, small, small), RectD.Intersect(wide, tall));
        Assert.Equal(new RectD(start, start, small, small), RectD.Intersect(tall, wide));
        Assert.Equal(new RectD(start, start, large, large), RectD.Union(wide, tall));
        Assert.Equal(new RectD(start, start, large, large), RectD.Union(tall, wide));
    }

    [Fact]
    public void TheOrderOfRectanglesNeverMatters()
    {
        // Measuring a rectangle again from its corners can change its size but not its edges.
        double[] starts = [0.1, 0.2, 0.3];
        double[] lengths = [0.1, 0.2];
        var boxes = (
            from x in starts
            from y in starts
            from width in lengths
            from height in lengths
            select new RectD(x, y, width, height)).ToArray();
        var measured = boxes.Select(box => RectD.FromCorners(box.Location, new(box.Right, box.Bottom))).ToArray();
        Assert.Contains(boxes.Zip(measured), pair => pair.First != pair.Second);

        RectD[] all = [.. boxes, .. measured];
        foreach (var first in all)
        {
            foreach (var second in all)
            {
                Assert.Equal(RectD.Union(first, second), RectD.Union(second, first));
                Assert.Equal(RectD.Intersect(first, second), RectD.Intersect(second, first));
            }
        }
    }

    [Fact]
    public void AnOverlapNearTheLimitOfADoubleNeverOverflows()
    {
        // The step between the largest doubles is 2^971. Parts of it decide how the far edges round.
        var step = Math.ScaleB(1, 971);
        double[] starts = [.. Enumerable.Range(-12, 25).Select(i => i * step / 4), -Large, -Large / 2, Large / 2];
        double[] lengths = [1, Large / 2, Large - (2 * step), Large - step, Large];
        var spans = (
            from start in starts
            from length in lengths
            where double.IsFinite(start + length)
            select (Start: start, Length: length)).ToArray();
        foreach (var (start, length) in spans)
        {
            foreach (var (otherStart, otherLength) in spans)
            {
                var (first, second) = (new RectD(start, 0, length, 1), new RectD(otherStart, 0, otherLength, 1));
                var shared = RectD.Intersect(first, second);

                Assert.Equal(first.IntersectsWith(second), shared.HasValue);
                Assert.True(shared is null || shared.Value.Right >= Math.Min(first.Right, second.Right));
            }
        }
    }

    [Fact]
    public void TextAndEqualityLeaveOutTheAddedMembers()
    {
        // The records generated this text before they had Left, Top, Location, Size and Center. No number is negative,
        // because the minus sign depends on the culture.
        Assert.Equal(
            "RectD { X = 1, Y = 2, Width = 3, Height = 4, Right = 4, Bottom = 6 }",
            new RectD(1, 2, 3, 4).ToString());
        _ = Assert.Single(new HashSet<RectD> { s_box, new(s_box.Location, s_box.Size), new(-10, -20, 30, 40) });
    }

    [Fact]
    public void TextUsesTheCurrentCulture()
    {
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NumberDecimalSeparator = ",";
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = culture;
        try
        {
            Assert.Equal(
                "RectD { X = 0,5, Y = 0, Width = 1, Height = 2, Right = 1,5, Bottom = 2 }",
                new RectD(0.5, 0, 1, 2).ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void JsonKeepsTheValuesItHad()
    {
        using var json = JsonDocument.Parse(JsonSerializer.Serialize(s_box));

        (string Name, double Value)[] expected =
            [("X", -10), ("Y", -20), ("Width", 30), ("Height", 40), ("Right", 20), ("Bottom", 20)];
        Assert.All(expected, item => Assert.Equal(item.Value, json.RootElement.GetProperty(item.Name).GetDouble()));
    }

    [Fact]
    public void TheReadmeLayoutPlacesItsLabels()
    {
        var page = new RectD(new PointD(0, 0), new SizeD(200, 100));
        var panel = new RectD(20, 10, 120, 60);
        RectD[] labels = [new(25, 15, 40, 12), new(60, 20, 40, 12), new(130, 15, 40, 12)];

        var shown = new List<RectD>();
        foreach (var label in labels)
        {
            if (page.Contains(label) && !shown.Exists(label.IntersectsWith))
            {
                shown.Add(label);
            }
        }

        Assert.Equal([labels[0], labels[2]], shown);
        Assert.Equal(new RectD(20, 10, 150, 60), shown.Aggregate(panel, RectD.Union));
        Assert.Equal(new RectD(130, 15, 10, 12), RectD.Intersect(labels[2], panel));
        Assert.Equal(new PointD(80, 40), panel.Center);
        Assert.Equal(new RectD(60, 30, 40, 20), new RectD(panel.Center - new VectorD(20, 10), new SizeD(40, 20)));
    }
}
