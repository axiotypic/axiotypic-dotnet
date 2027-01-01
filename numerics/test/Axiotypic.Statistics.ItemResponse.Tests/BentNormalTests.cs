// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.Integration;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.ItemResponse;

public sealed class BentNormalTests
{
    // The corners of the limits of a fit, and some curves between them.
    public static TheoryData<double, double> Shapes => new()
    {
        { 0, 0 }, { -1.2, 2.5 }, { 0.5, -1.5 }, { 10, 6 }, { -10, 6 }, { 10, -10 }, { -10, -10 }, { 0, 6 }, { 0, -10 },
    };

    [Fact]
    public void WithoutABendItIsTheNormalCurve()
    {
        var shape = new BentNormal(0, 0);

        Assert.Equal(0, shape.Mean, 1e-15);
        Assert.Equal(1, shape.Deviation, 1e-14);
        for (var z = -6.0; z <= 6; z += 0.5)
        {
            Assert.Equal(-0.5 * z * z - 0.5 * Math.Log(2 * Math.PI), shape.GetLogDensity(z), 1e-14);
        }
    }

    [Theory]
    [MemberData(nameof(Shapes))]
    public void TheAreaAndTheMomentsMatchAnotherIntegral(double tilt, double split)
    {
        const double Tolerance = 1e-10;
        var shape = new BentNormal(tilt, split);
        var mean = GetMean(z => z);
        var (tanh, logCosh) = (GetMean(Math.Tanh), GetMean(z => Math.Log(Math.Cosh(z))));

        Assert.Equal(1, GetMean(_ => 1), Tolerance);
        Assert.Equal(mean, shape.Mean, Tolerance);
        Assert.Equal(Math.Sqrt(GetMean(z => (z - mean) * (z - mean))), shape.Deviation, Tolerance);
        Assert.Equal(tanh, shape.TanhMean, Tolerance);
        Assert.Equal(logCosh, shape.LogCoshMean, Tolerance);
        Assert.Equal(GetMean(z => Math.Pow(Math.Tanh(z) - tanh, 2)), shape.Information.First, Tolerance);
        Assert.Equal(GetMean(z => (Math.Tanh(z) - tanh) * (Math.Log(Math.Cosh(z)) - logCosh)), shape.Information.Cross, Tolerance);
        Assert.Equal(GetMean(z => Math.Pow(Math.Log(Math.Cosh(z)) - logCosh, 2)), shape.Information.Second, Tolerance);

        double GetMean(Func<double, double> function)
        {
            // Short parts, so that no part has a hump that the rule can miss.
            var sum = 0.0;
            for (var start = -20; start < 20; start++)
            {
                sum += Integrate.EstimateGaussLegendre(z => function(z) * Math.Exp(shape.GetLogDensity(z)), start, start + 1, 32)
                    .Value;
            }

            return sum;
        }
    }

    [Theory]
    [MemberData(nameof(Shapes))]
    public void TheDerivativesMatchDifferencesAndStayWithinTheirBounds(double tilt, double split)
    {
        const double Step = 1e-4;
        var shape = new BentNormal(tilt, split);
        for (var z = -8.0; z <= 8; z += 0.05)
        {
            var (value, slope, curvature) = shape.GetBendDerivatives(z);
            var (above, below) = (shape.GetBendDerivatives(z + Step), shape.GetBendDerivatives(z - Step));

            Assert.Equal(shape.GetBend(z), value);
            Assert.Equal((above.Value - below.Value) / (2 * Step), slope, 1e-6);
            Assert.Equal((above.Slope - below.Slope) / (2 * Step), curvature, 1e-6);
            Assert.True(Math.Abs(slope) <= shape.LargestSlope + 1e-12);
            Assert.True(Math.Abs(curvature - 1) <= shape.LargestCurvature + 1e-12);
            Assert.True(Math.Abs(above.Curvature - below.Curvature) / (2 * Step) <= shape.LargestThirdDerivative + 1e-6);
        }
    }

    [Fact]
    public void LogCoshDoesNotOverflow()
    {
        Assert.Equal(Math.Log(Math.Cosh(0.3)), BentNormal.LogCosh(0.3), 1e-15);
        Assert.Equal(5_000 - Math.Log(2), BentNormal.LogCosh(-5_000), 1e-12);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(-2, 3)]
    [InlineData(8, -9)]
    public void TheShareBelowAnAbilityMatchesASum(double tilt, double split)
    {
        // Add up small steps of the curve after it moves to a mean of 0 and a standard deviation of 1.
        const double Step = 1e-4;
        var shape = new BentNormal(tilt, split);
        var below = 0.0;
        for (var i = -80_000; i < 30_000; i++)
        {
            if (i % 5_000 == 0)
            {
                Assert.Equal(below, shape.GetShareBelow(i * Step), 1e-8);
            }

            below += Step * shape.Deviation * Math.Exp(shape.GetLogDensity(shape.Mean + shape.Deviation * (i + 0.5) * Step));
        }

        Assert.Equal((0, 1), (shape.GetShareBelow(double.NegativeInfinity), shape.GetShareBelow(double.PositiveInfinity)));
    }

    [Theory]
    [MemberData(nameof(Shapes))]
    public void DrawsFollowTheCurve(double tilt, double split)
    {
        // The largest distance between the two cumulative curves is above x / √n with a chance of about 2 exp(−2x²)
        // (Kolmogorov). For x = 1.95 that is 0.001.
        const int Draws = 4_000;
        var shape = new BentNormal(tilt, split);
        var random = new Philox(20261230);

        double[] draws = [.. Enumerable.Range(0, Draws).Select(_ => shape.Sample(random)).Order()];

        var (area, from, distance) = (0.0, -20.0, 0.0);
        for (var i = 0; i < Draws; i++)
        {
            var parts = Math.Max(1, (int)Math.Ceiling(draws[i] - from));
            for (var part = 0; part < parts; part++)
            {
                var width = (draws[i] - from) / parts;
                area += Integrate.EstimateGaussLegendre(z => Math.Exp(shape.GetLogDensity(z)), from + part * width,
                    from + (part + 1) * width, 16).Value;
            }

            from = draws[i];
            distance = Math.Max(distance, Math.Max((i + 1.0) / Draws - area, area - (double)i / Draws));
        }

        Assert.True(distance < 1.95 / Math.Sqrt(Draws), $"The largest distance is {distance}.");
    }
}
