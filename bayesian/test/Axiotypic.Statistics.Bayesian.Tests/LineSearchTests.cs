// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed class LineSearchTests
{
    private static (LineSearch Search, int Points) Run(Func<double, double> function, double limit = 100)
    {
        var search = new LineSearch();
        var points = 0;
        search.Start(limit);
        while (search.IsActive)
        {
            Assert.InRange(Math.Abs(search.Position), 0, 4 * limit);
            search.Add(function(search.Position));
            points++;
        }

        return (search, points);
    }

    [Theory]
    [InlineData(0.3, 0.7)]
    [InlineData(-14, 1e-3)]
    [InlineData(37, 1e-8)]
    [InlineData(-0.01, 5)]
    public void FindsTheTopAndWidthOfANormalDensity(double top, double deviation)
    {
        var (search, points) = Run(x => -0.5 * Math.Pow((x - top) / deviation, 2));
        Assert.True(search.IsFound);
        Assert.Equal(top, search.Position, 0.01 * deviation);
        Assert.Equal(deviation, search.Width, 0.01 * deviation);
        Assert.InRange(points, 3, 70);
    }

    // A tail of this kind has the same shape at every distance. The search must not stop there.
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(5)]
    public void FindsTheTopBeyondALongTail(double freedom)
    {
        foreach (var scale in (double[])[0.5, 1e-3, 1e-8])
        {
            for (var i = 0; i < 100; i++)
            {
                var top = -10 + (0.2063 * i);
                var (search, points) = Run(x => -(freedom + 1) / 2 * double.LogP1(Math.Pow((x - top) / scale, 2) / freedom));
                Assert.True(search.IsFound);
                Assert.Equal(top, search.Position, 0.5 * scale);
                Assert.Equal(scale * Math.Sqrt(freedom / (freedom + 1)), search.Width, 0.5 * scale);
                Assert.InRange(points, 3, 70);
            }
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void ATopBeyondTheLimitIsNotFound(double direction)
    {
        var (search, points) = Run(x => direction * x, limit: 20);
        Assert.False(search.IsFound);
        Assert.InRange(points, 2, 10);
    }

    // The steps are at 1, 3, 7 and 15, so the last one would pass the limit.
    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void ATopJustInsideTheLimitIsFound(double direction)
    {
        foreach (var top in (double[])[6.5, 8, 11, 14.6])
        {
            var (search, _) = Run(x => -Math.Abs(x - (direction * top)) / 1e-5, limit: 14.7);
            Assert.True(search.IsFound);
            Assert.Equal(direction * top, search.Position, 1e-4);
        }
    }

    [Fact]
    public void AFlatFunctionHasNoWidth()
    {
        var (search, _) = Run(_ => -3);
        Assert.True(search.IsFound);
        Assert.Equal(double.PositiveInfinity, search.Width);
    }

    // The function is not defined on one side of its top.
    [Fact]
    public void ImpossibleValuesCountAsZero()
    {
        var (search, _) = Run(x => x > 0.4 ? double.NaN : -Math.Abs(x - 0.4) / 1e-4);
        Assert.True(search.IsFound);
        Assert.Equal(0.4, search.Position, 1e-3);
    }
}
