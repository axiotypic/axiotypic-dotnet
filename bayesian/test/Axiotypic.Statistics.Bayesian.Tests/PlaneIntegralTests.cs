// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Checks integrals over the plane against answers that have a formula.</summary>
public sealed class PlaneIntegralTests
{
    private static readonly double s_logTwoPi = Math.Log(2 * Math.PI);
    private static readonly PlaneFrame s_standard = PlaneFrame.Normal(0, 0, 1, 1, 0);

    private static double LogLogistic(double x) => x > 0 ? -double.LogP1(Math.Exp(-x)) : x - double.LogP1(Math.Exp(x));

    private static PlaneIntegral Integrate(Func<double, double, double> log, double x = 0, double y = 0, double widthX = 1,
        double widthY = 1, double correlation = 0, PlaneFrame? prior = null)
    {
        var integral = new PlaneIntegral();
        integral.Start(PlaneFrame.Normal(x, y, widthX, widthY, correlation), prior ?? s_standard);
        // The calculation pauses twice, once after the search and once after the sum.
        while (integral.IsActive || integral.Continue())
        {
            integral.Add(log(integral.X, integral.Y));
        }

        return integral;
    }

    [Theory]
    [InlineData(-0.9999)]
    [InlineData(-0.9)]
    [InlineData(0)]
    [InlineData(0.9)]
    [InlineData(0.9999)]
    public void ANormalDensityHasTotalOne(double correlation)
    {
        // The start is far off, and its widths are wrong by large factors in opposite directions.
        const double WidthX = 200;
        const double WidthY = 0.001;
        var root = Math.Sqrt((1 - correlation) * (1 + correlation));
        var integral = Integrate((x, y) =>
        {
            var first = (x - 500) / WidthX;
            var second = (((y + 1) / WidthY) - (correlation * first)) / root;
            return (-0.5 * ((first * first) + (second * second))) - s_logTwoPi - Math.Log(WidthX * WidthY * root);
        }, prior: PlaneFrame.Normal(500, -1, WidthX, WidthY, correlation));
        Assert.True(integral.IsSettled);
        Assert.Equal(0, integral.Value, 1e-9);
    }

    // A yes and a no are equally likely, by symmetry, so the integral is one half. The function is rough only along x + y.
    // In that direction, leaving out every second diagonal of a lattice can change nothing, whatever the error. A check
    // that uses only the diagonals gives answers here that are wrong by up to 3e-4.
    [Theory]
    [InlineData(0.5)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(5)]
    [InlineData(10)]
    [InlineData(20)]
    [InlineData(50)]
    public void OneAnswerWithAWidePriorHasProbabilityOneHalf(double scale)
    {
        for (var turn = 0; turn < 12; turn++)
        {
            var (sine, cosine) = Math.SinCos(turn * Math.PI / 24);
            var integral = Integrate((x, y) => (-0.5 * ((x * x) + (y * y))) - s_logTwoPi
                + LogLogistic(scale * ((cosine * x) + (sine * y))));
            Assert.True(integral.IsSettled);
            Assert.Equal(Math.Log(0.5), integral.Value, 1e-8);
        }
    }

    [Fact]
    public void AProductOfGammaDensitiesHasTotalOne()
    {
        // In the logarithm of a gamma variable with shape a, the density is exp(a u - exp(u)) / Γ(a). It is skewed.
        // Γ(1/2) is the square root of π, and Γ(3) is 2.
        var constant = Math.Log(2 * Math.Sqrt(Math.PI));
        var integral = Integrate((u, v) => (0.5 * u) - Math.Exp(u) + (3 * v) - Math.Exp(v) - constant);
        Assert.True(integral.IsSettled);
        Assert.Equal(0, integral.Value, 1e-8);
    }

    [Fact]
    public void AValueFarAboveTheStartDoesNotOverflow()
    {
        // The search stops at the low peak. The high peak is part of the same region, and exp(1000) times as large.
        var low = Integrate((x, y) => -0.5 * ((x * x) + (y * y)));
        var both = Integrate((x, y) =>
        {
            var hill = -0.5 * ((x * x) + (y * y));
            var tower = 1000 - (50 * (((x - 6) * (x - 6)) + (y * y)));
            return Math.Max(hill, tower) + double.LogP1(Math.Exp(-Math.Abs(hill - tower)));
        });
        Assert.Equal(s_logTwoPi, low.Value, 1e-9);
        Assert.True(both.IsSettled);
        Assert.Equal(1000 + Math.Log(2 * Math.PI / 100), both.Value, 1e-9);
    }

    // A ripple of 1% with a wave of half a step or so. If it fits the lattice, every point is at the top of a wave, and so are
    // those of the three coarser lattices. All sums are then too high by 1%. The scan passes the wave that fits.
    [Fact]
    public void ARippleThatFitsTheLatticeIsNotMissed()
    {
        for (var wave = 0.265; wave < 0.28; wave += 0.0005)
        {
            var integral = Integrate((x, y) => (-0.5 * ((x * x) + (y * y))) - s_logTwoPi
                + double.LogP1(0.01 * Math.Cos(2 * Math.PI * x / wave)));
            Assert.True(integral.IsSettled);
            Assert.Equal(0, integral.Value, 1e-5);
        }
    }

    // A quarter of the integral is in a normal density with standard deviation 1, and the rest in a much narrower one on top
    // of it. The wide part is below the usual limit for a negligible value in all but the first case.
    [Theory]
    [InlineData(1e-2)]
    [InlineData(1e-6)]
    [InlineData(1e-9)]
    [InlineData(1e-12)]
    public void AWidePartFarBelowAPeakIsNotLeftOut(double width)
    {
        var integral = Integrate((x, y) =>
        {
            var squares = (x * x) + (y * y);
            var (narrow, wide) = (Math.Log(0.75) - (2 * Math.Log(width)) - (0.5 * squares / (width * width)), Math.Log(0.25) - (0.5 * squares));
            return Math.Max(narrow, wide) + double.LogP1(Math.Exp(-Math.Abs(narrow - wide))) - s_logTwoPi;
        }, widthX: width, widthY: width);
        // One lattice cannot cover both unless their widths are similar. The caller then gets no value.
        Assert.False(integral.IsSettled);
        Assert.True(double.IsNaN(integral.Value));
    }

    // The same with so little in the wide part that it does not matter.
    [Fact]
    public void AWidePartThatHoldsAlmostNothingIsLeftOut()
    {
        const double Width = 1e-4;
        var integral = Integrate((x, y) =>
        {
            var squares = (x * x) + (y * y);
            var (narrow, wide) = (-(2 * Math.Log(Width)) - (0.5 * squares / (Width * Width)), Math.Log(1e-9) - (0.5 * squares));
            return Math.Max(narrow, wide) + double.LogP1(Math.Exp(-Math.Abs(narrow - wide))) - s_logTwoPi;
        }, widthX: Width, widthY: Width);
        Assert.True(integral.IsSettled);
        Assert.Equal(0, integral.Value, 1e-6);
    }

    [Fact]
    public void OneInstanceCanIntegrateAgain()
    {
        var integral = new PlaneIntegral();
        double[] values = new double[3];
        for (var i = 0; i < values.Length; i++)
        {
            // The middle integral needs many more points, and so a larger table.
            var scale = i == 1 ? 50.0 : 1;
            integral.Start(s_standard, s_standard);
            while (integral.IsActive || integral.Continue())
            {
                integral.Add((-0.5 * ((integral.X * integral.X) + (integral.Y * integral.Y))) + LogLogistic(scale * integral.X));
            }

            values[i] = integral.Value;
        }

        Assert.Equal(values[0], values[2]);
        Assert.Throws<InvalidOperationException>(() => integral.Add(0));
    }

    [Theory]
    [InlineData("jump")]
    [InlineData("flat")]
    [InlineData("undefined")]
    [InlineData("infinite")]
    public void AFunctionThatCannotSettleFails(string kind)
    {
        var integral = Integrate((x, y) => kind switch
        {
            "jump" => (x * x) + (y * y) < 1 ? 0 : double.NegativeInfinity,
            "flat" => 0,
            "undefined" => double.NaN,
            _ => x > 3 ? double.PositiveInfinity : -0.5 * ((x * x) + (y * y)),
        });
        Assert.False(integral.IsSettled);
        Assert.True(double.IsNaN(integral.Value));
        Assert.InRange(integral.Evaluations, 1, 2 * PlaneIntegral.MaximumPoints);
    }
}
