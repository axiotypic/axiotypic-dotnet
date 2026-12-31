// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Drawing.Tests;

public class GeometryTests
{
    [Fact]
    public void SubtractingPointsGivesTheVectorBetweenThem()
    {
        var start = new PointD(1, 2);
        var end = new PointD(4, 6);
        var move = end - start;

        Assert.Equal(new VectorD(3, 4), move);
        Assert.Equal(5, move.Length);
        Assert.Equal(end, start + move);
        Assert.Equal(start, end - move);
    }

    [Fact]
    public void VectorsAddSubtractAndScale()
    {
        var vector = new VectorD(1, -2);

        Assert.Equal(new VectorD(4, 2), vector + new VectorD(3, 4));
        Assert.Equal(new VectorD(-2, -6), vector - new VectorD(3, 4));
        Assert.Equal(new VectorD(-1, 2), -vector);
        Assert.Equal(new VectorD(3, -6), vector * 3);
        Assert.Equal(new VectorD(3, -6), 3 * vector);
    }

    [Fact]
    public void NamedMethodsMatchTheOperators()
    {
        var point = new PointD(1, 2);
        var other = new PointD(-3, 5);
        var vector = new VectorD(7, 11);
        var second = new VectorD(-2, 3);

        Assert.Equal(point + vector, point.Add(vector));
        Assert.Equal(point - vector, point.Subtract(vector));
        Assert.Equal(point - other, point.Subtract(other));
        Assert.Equal(vector + second, vector.Add(second));
        Assert.Equal(vector - second, vector.Subtract(second));
        Assert.Equal(-vector, vector.Negate());
        Assert.Equal(vector * 3, vector.Multiply(3));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void NonFiniteNumbersAreRejectedByName(double bad)
    {
        (string Name, Action Create)[] cases =
        [
            ("x", () => _ = new PointD(bad, 0)),
            ("y", () => _ = new PointD(0, bad)),
            ("x", () => _ = new VectorD(bad, 0)),
            ("y", () => _ = new VectorD(0, bad)),
            ("factor", () => _ = new VectorD(1, 1) * bad),
            ("width", () => _ = new SizeD(bad, 0)),
            ("height", () => _ = new SizeD(0, bad)),
            ("x", () => _ = new RectD(bad, 0, 0, 0)),
            ("y", () => _ = new RectD(0, bad, 0, 0)),
            ("width", () => _ = new RectD(0, 0, bad, 0)),
            ("height", () => _ = new RectD(0, 0, 0, bad)),
        ];

        Assert.All(cases, test => Assert.Throws<ArgumentOutOfRangeException>(test.Name, test.Create));
    }

    [Fact]
    public void NegativeLengthsAreRejectedByName()
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>("width", () => new SizeD(-1, 1));
        _ = Assert.Throws<ArgumentOutOfRangeException>("height", () => new SizeD(1, -1));
        _ = Assert.Throws<ArgumentOutOfRangeException>("width", () => new RectD(0, 0, -1, 1));
        _ = Assert.Throws<ArgumentOutOfRangeException>("height", () => new RectD(0, 0, 1, -1));
    }

    [Fact]
    public void ZeroLengthsAreAcceptedWithEitherSign()
    {
        Assert.Equal(default, new SizeD(0, 0));
        Assert.Equal(default, new SizeD(-0.0, -0.0));
        Assert.Equal(default, new RectD(0, 0, -0.0, -0.0));
    }

    [Fact]
    public void ResultsTooLargeForADoubleOverflow()
    {
        var point = new PointD(double.MaxValue, 0);
        var vector = new VectorD(double.MaxValue, 0);

        _ = Assert.Throws<OverflowException>(() => point + vector);
        _ = Assert.Throws<OverflowException>(() => point - (-vector));
        _ = Assert.Throws<OverflowException>(() => point - new PointD(-double.MaxValue, 0));
        _ = Assert.Throws<OverflowException>(() => vector + vector);
        _ = Assert.Throws<OverflowException>(() => vector - (-vector));
        _ = Assert.Throws<OverflowException>(() => vector * 2);
    }

    [Fact]
    public void RectangleTakesPositionThenSize()
    {
        var rectangle = new RectD(10, 20, 30, 40);

        Assert.Equal((10, 20), (rectangle.X, rectangle.Y));
        Assert.Equal((30, 40), (rectangle.Width, rectangle.Height));
        Assert.Equal((40, 60), (rectangle.Right, rectangle.Bottom));
    }

    [Fact]
    public void RectangleRejectsAnEdgeThatIsNotFinite()
    {
        const double Large = double.MaxValue;

        _ = Assert.Throws<ArgumentOutOfRangeException>("width", () => new RectD(Large, 0, Large, 0));
        _ = Assert.Throws<ArgumentOutOfRangeException>("height", () => new RectD(0, Large, 0, Large));
    }

    [Fact]
    public void AnEdgeThatOverflowsReportsTheSuppliedLength()
    {
        // The two lengths differ, so that a report of the wrong one fails.
        const double Large = double.MaxValue;
        const double Half = Large / 2;

        var width = Assert.Throws<ArgumentOutOfRangeException>("width", () => new RectD(Large, 0, Half, 1));
        var height = Assert.Throws<ArgumentOutOfRangeException>("height", () => new RectD(0, Large, 1, Half));

        Assert.Equal(Half, width.ActualValue);
        Assert.Equal(Half, height.ActualValue);
        Assert.Contains("edge", width.Message, StringComparison.Ordinal);
        Assert.Contains("edge", height.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void ABadLengthIsReportedAsSuppliedEvenFarFromTheOrigin(double bad)
    {
        const double Large = double.MaxValue;

        var width = Assert.Throws<ArgumentOutOfRangeException>("width", () => new RectD(Large, 0, bad, 1));
        var height = Assert.Throws<ArgumentOutOfRangeException>("height", () => new RectD(0, Large, 1, bad));

        Assert.Equal(bad, width.ActualValue);
        Assert.Equal(bad, height.ActualValue);
        Assert.DoesNotContain("edge", width.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("edge", height.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ABadHeightIsReportedBeforeARightEdgeThatOverflows()
    {
        const double Large = double.MaxValue;

        var error = Assert.Throws<ArgumentOutOfRangeException>("height", () => new RectD(Large, 0, Large, -1));

        Assert.Equal(-1d, error.ActualValue);
    }

    [Fact]
    public void TheWidthIsReportedWhenBothEdgesOverflow()
    {
        const double Large = double.MaxValue;

        var error = Assert.Throws<ArgumentOutOfRangeException>("width", () => new RectD(Large, Large, Large, Large));

        Assert.Equal(Large, error.ActualValue);
    }

    [Fact]
    public void CornersCanComeInAnyOrder()
    {
        var expected = new RectD(-1, 2, 4, 5);

        Assert.Equal(expected, RectD.FromCorners(new(-1, 2), new(3, 7)));
        Assert.Equal(expected, RectD.FromCorners(new(3, 7), new(-1, 2)));
        Assert.Equal(expected, RectD.FromCorners(new(3, 2), new(-1, 7)));
        Assert.Equal(expected, RectD.FromCorners(new(-1, 7), new(3, 2)));
    }

    [Fact]
    public void RectangleFromCornersCoversBothCorners()
    {
        // Without a correction, -7.1 + (0.3 - -7.1) is 0.2999999999999998.
        Assert.True(RectD.FromCorners(new(-7.1, 0), new(0.3, 0)).Right >= 0.3);

        var numbers = new GeneratedNumbers(20261222);
        for (var i = 0; i < 20_000; i++)
        {
            var first = new PointD(Coordinate(), Coordinate());
            var second = new PointD(Coordinate(), Coordinate());
            var rectangle = RectD.FromCorners(first, second);

            Assert.Equal(Math.Min(first.X, second.X), rectangle.X);
            Assert.Equal(Math.Min(first.Y, second.Y), rectangle.Y);
            Assert.InRange(rectangle.Right - Math.Max(first.X, second.X), 0, 1e-12);
            Assert.InRange(rectangle.Bottom - Math.Max(first.Y, second.Y), 0, 1e-12);
        }

        double Coordinate()
        {
            return numbers.Next(-1000, 1000);
        }
    }

    [Fact]
    public void CornersTooFarApartOverflow()
    {
        var low = new PointD(-double.MaxValue, 0);
        var high = new PointD(double.MaxValue, 0);

        _ = Assert.Throws<OverflowException>(() => RectD.FromCorners(low, high));

        // This width fits in a double, but no width puts the right edge exactly on the corner. The next one up is infinite.
        var near = new PointD(Math.ScaleB(1, 970), 0);
        _ = Assert.Throws<OverflowException>(() => RectD.FromCorners(near, high));
        _ = Assert.Throws<OverflowException>(() => RectD.FromCorners(new(0, near.X), new(0, high.X)));
    }
}
