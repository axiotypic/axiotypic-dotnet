// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Checks integrals over the plane against answers that have a formula.</summary>
public sealed class PlaneIntegralTests
{
    private static readonly double s_logTwoPi = Math.Log(2 * Math.PI);

    private static double LogLogistic(double x) => x > 0 ? -double.LogP1(Math.Exp(-x)) : x - double.LogP1(Math.Exp(x));

    private static PlaneIntegral Integrate(Func<double, double, double> log, double x = 0, double y = 0, double widthX = 1,
        double widthY = 1, double correlation = 0)
    {
        var integral = new PlaneIntegral();
        integral.Start(x, y, widthX, widthY, correlation);
        while (integral.IsActive)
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
        });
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

    [Fact]
    public void OneInstanceCanIntegrateAgain()
    {
        var integral = new PlaneIntegral();
        double[] values = new double[3];
        for (var i = 0; i < values.Length; i++)
        {
            // The middle integral needs many more points, and so a larger table.
            var scale = i == 1 ? 50.0 : 1;
            integral.Start(0, 0, 1, 1, 0);
            while (integral.IsActive)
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
