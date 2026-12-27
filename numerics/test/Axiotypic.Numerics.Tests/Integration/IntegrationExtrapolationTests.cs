// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Integration;

public sealed class IntegrationExtrapolationTests
{
    private const double Infinity = double.PositiveInfinity;

    [Theory]
    [InlineData(1, 1, -0.5)]
    [InlineData(1, 1, -0.9)]
    [InlineData(-3, 1, -0.7)]
    [InlineData(1000, 1, -0.5)]
    [InlineData(1e4, 1, -0.3)]
    [InlineData(0.1, 0.7, -0.5)]
    [InlineData(777.7, 0.0123, -0.4)]
    public void ASingularityAtALimitOtherThanZeroConverges(double limit, double width, double power)
    {
        foreach (var other in new[] { limit + width, limit - width })
        {
            var result = Integrate.GaussKronrod(x => Math.Pow(Math.Abs(x - limit), power), limit, other);
            var expected = Math.Pow(Math.Abs(other - limit), power + 1) / (power + 1);
            Assert.True(result.Converged, result.ToString());
            Assert.Equal(expected, Math.Abs(result.Value), Math.Max(1e-10, 1e-10 * expected));
            Assert.Equal(other > limit, result.Value > 0);
            Assert.InRange(result.EstimatedAbsoluteError, 1e-16, Math.Max(1e-10, 1e-10 * expected));
            Assert.Equal(result with { Value = -result.Value },
                Integrate.GaussKronrod(x => Math.Pow(Math.Abs(x - limit), power), other, limit));
        }
    }

    [Theory]
    [InlineData(-0.3, -0.5)]
    [InlineData(-0.5, -0.3)]
    public void ALooserToleranceAlsoConverges(double lowerPower, double upperPower)
    {
        // At some tolerances, the interval beside each limit has an error within the tolerance, but the two together do
        // not. The solver must then extrapolate the one that it set aside first.
        const double expected = 2.505795576340679; // The beta function at 0.7 and 0.5, from mpmath with 30 digits.
        for (var i = 40; i <= 180; i++)
        {
            var tolerance = Math.Pow(10, -i / 20.0);
            var options = new IntegrationOptions { AbsoluteTolerance = 0, RelativeTolerance = tolerance };
            var result = Integrate.GaussKronrod(x => Math.Pow(x - 5000, lowerPower) * Math.Pow(5001 - x, upperPower),
                5000, 5001, options);
            Assert.True(result.Converged, $"{tolerance}: {result}");
            Assert.Equal(expected, result.Value, tolerance * expected);
        }
    }

    [Fact]
    public void ALogarithmTimesAPowerConverges()
    {
        var result = Integrate.GaussKronrod(x => Math.Log(x - 1) / Math.Sqrt(x - 1), 1, 2);
        Assert.True(result.Converged, result.ToString());
        Assert.Equal(-4, result.Value, 4e-10);
    }

    [Fact]
    public void ExtrapolationTakesNoCallsAndReplacesTheIntervalsBesideTheLimit()
    {
        // The interval beside the limit becomes too narrow after 45 splits.
        var result = Integrate.GaussKronrod(x => 1 / Math.Sqrt(x - 1), 1, 2);
        Assert.True(result.Converged, result.ToString());
        Assert.InRange(result.Evaluations, 15 * (2 * 45 + 1), 15 * (2 * 47 + 1));
        Assert.InRange(result.Subintervals, 2, 30);
    }

    [Fact]
    public void TermsThatGrowBeforeTheyShrinkConverge()
    {
        // The integrand is close to zero until x is within about 0.01 of the limit, so the first terms grow.
        var result = Integrate.GaussKronrod(x => Math.Exp(-1000 * (x - 1)) / Math.Sqrt(x - 1), 1, 2);
        Assert.True(result.Converged, result.ToString());
        Assert.Equal(Math.Sqrt(Math.PI / 1000), result.Value, 1e-10);
    }

    [Fact]
    public void TheEstimatedErrorAllowsForTermsThatShrinkSlowly()
    {
        // The integral of u^-0.95 log(1 + 1/u) from 0 to 1, from mpmath with 40 digits.
        const double expected = 400.7796418309904;
        var result = Integrate.GaussKronrod(x => Math.Pow(x - 0.1, -0.95) * Math.Log(1 + 1 / (x - 0.1)), 0.1, 1.1);
        Assert.Equal(IntegrationStatus.RoundoffLimit, result.Status);
        Assert.Equal(expected, result.Value, result.EstimatedAbsoluteError);
        Assert.Equal(expected, result.Value, 1e-3);
    }

    [Fact]
    public void RoundedSplitPointsDoNotSpoilTheExtrapolation()
    {
        // The width is not a multiple of a large power of two times the spacing of doubles, so the split points round.
        const double lower = 0.3;
        const double upper = 0.3123;
        const double width = upper - lower;
        var options = new IntegrationOptions { AbsoluteTolerance = 0 };
        var result = Integrate.GaussKronrod(x => Math.Pow(x - lower, -0.9) * (1 - (x - lower)), lower, upper, options);
        var expected = 10 * Math.Pow(width, 0.1) - Math.Pow(width, 1.1) / 1.1;
        Assert.True(result.Converged, result.ToString());
        Assert.Equal(expected, result.Value, 1e-10 * expected);
    }

    [Fact]
    public void ABreakpointHandlesASingularityInsideTheRange()
    {
        var options = new IntegrationOptions { Breakpoints = new double[] { 0.3 } };
        var result = Integrate.GaussKronrod(x => 1 / Math.Sqrt(Math.Abs(x - 0.3)), 0, 1, options);
        Assert.True(result.Converged, result.ToString());
        Assert.Equal(2 * (Math.Sqrt(0.3) + Math.Sqrt(0.7)), result.Value, 2e-10);
    }

    [Fact]
    public void TheTwoTailsAtABreakpointStaySeparate()
    {
        // Both tails use the same coordinates, so extrapolating one must not remove the other.
        var options = new IntegrationOptions { Breakpoints = new double[] { 1 } };
        var result = Integrate.GaussKronrod(x => (x < 1 ? 1 : 3) * Math.Exp(-Math.Abs(x - 1)) / Math.Sqrt(Math.Abs(x - 1)),
            -Infinity, Infinity, options);
        Assert.True(result.Converged, result.ToString());
        Assert.Equal(4 * Math.Sqrt(Math.PI), result.Value, 1e-9);
    }

    [Theory]
    [InlineData(1e-300)]
    [InlineData(1e300)]
    public void TheScaleOfTheIntegrandDoesNotMatter(double scale)
    {
        var options = new IntegrationOptions { AbsoluteTolerance = 0 };
        var result = Integrate.GaussKronrod(x => scale / Math.Sqrt(x - 1), 1, 2, options);
        Assert.True(result.Converged, result.ToString());
        Assert.Equal(2, result.Value / scale, 1e-12);
    }

    [Theory]
    [InlineData(1e-13, -0.8)]
    [InlineData(3e-14, -0.8)]
    [InlineData(2e-14, -0.5)]
    [InlineData(1e-14, -0.5)]
    [InlineData(3e-15, -0.8)]
    public void AShapeThatChangesBesideTheLimitIsNotExtrapolated(double shift, double power)
    {
        // Far from the limit, the shift hardly matters. The early terms predict the integral without it, which is wrong by
        // shift^(power + 1) / (power + 1).
        var result = Integrate.GaussKronrod(x => Math.Pow(x - 1 + shift, power), 1, 2);
        var missing = Math.Pow(shift, power + 1) / (power + 1);
        var expected = Math.Pow(1 + shift, power + 1) / (power + 1) - missing;
        Assert.Equal(IntegrationStatus.RoundoffLimit, result.Status);
        Assert.Equal(expected, result.Value, result.EstimatedAbsoluteError);
        Assert.Equal(expected, result.Value, 0.01 * missing);
    }

    [Theory]
    [InlineData(0, 1, -1)]
    [InlineData(0, 1, -1.5)]
    [InlineData(-2, 1, -1.5)]
    // The early terms follow the inverse square root, which converges.
    [InlineData(1, 1e-6, -1.5)]
    [InlineData(1, 1e-10, -1.5)]
    [InlineData(1, 1e-9, -1.2)]
    [InlineData(1, 1e-6, -1.05)]
    public void ADivergentIntegralDoesNotConverge(double root, double scale, double power)
    {
        var result = Integrate.GaussKronrod(x => root / Math.Sqrt(x - 1) + scale * Math.Pow(x - 1, power), 1, 2);
        Assert.Equal(IntegrationStatus.RoundoffLimit, result.Status);
        Assert.InRange(result.EstimatedAbsoluteError, 1e-7, Infinity);
    }

    [Fact]
    public void AnIntegralThatConvergesWithoutExtrapolationKeepsEveryInterval()
    {
        var options = new IntegrationOptions { AbsoluteTolerance = 1e-5 };
        var result = Integrate.GaussKronrod(x => 1 / Math.Sqrt(x - 1), 1, 2, options);
        Assert.True(result.Converged, result.ToString());
        Assert.Equal(2, result.Value, 1e-5);
        Assert.Equal(15 * (2 * result.Subintervals - 1), result.Evaluations);
    }

    [Theory]
    [InlineData(-0.97)]
    [InlineData(-0.98)]
    [InlineData(-0.99)]
    // From here on, the integrand on [0, 1] passes the largest double before the interval limit.
    [InlineData(-0.995)]
    [InlineData(-0.999)]
    public void APowerCloseToMinusOneConverges(double power)
    {
        var expected = 1 / (power + 1);
        AssertConverges(expected, x => Math.Pow(x, power), 0, 1);
        AssertConverges(expected, x => Math.Pow(-x, power), -1, 0);
        // The same integrals, as tails. There, x passes the largest double first.
        AssertConverges(expected, x => Math.Pow(x, -2 - power), 1, Infinity);
        AssertConverges(expected, x => Math.Pow(-x, -2 - power), -Infinity, -1);
    }

    [Fact]
    public void APowerCloseToMinusOneTimesAnotherFunctionConverges()
    {
        AssertConverges(99.76140644368662, x => Math.Pow(x, -0.99) * Math.Cos(x), 0, 1); // From mpmath with 40 digits.
        AssertConverges(-2500, x => Math.Log(x) * Math.Pow(x, -0.98), 0, 1);
        AssertConverges(102, x => Math.Pow(x, -0.99) + 1 / Math.Sqrt(x), 0, 1);
    }

    [Fact]
    public void ExtrapolationAtTheLimitLeavesRoomForTheRestOfTheRange()
    {
        // The splits near zero use up every interval, but those at the other singularity are still needed.
        AssertConverges(101.37951033504427, x => Math.Pow(x, -0.99) / Math.Sqrt(1 - x), 0, 1); // The beta function at 0.01 and 0.5.
        AssertConverges(Math.PI / Math.Sin(Math.PI / 100), x => Math.Pow(x, -0.99) / (1 + x), 0, Infinity);
        AssertConverges(200, x => Math.Pow(Math.Abs(x), -0.99), -1, 1, new() { Breakpoints = new double[] { 0 } });
    }

    [Theory]
    [InlineData(200, 100_000, IntegrationStatus.IntervalLimit)]
    [InlineData(201, 100_000, IntegrationStatus.Converged)]
    [InlineData(1024, 15 * (2 * 199 + 1), IntegrationStatus.EvaluationLimit)]
    [InlineData(1024, 15 * (2 * 200 + 1), IntegrationStatus.Converged)]
    public void ExtrapolationAtAWorkLimitNeeds200Splits(int intervals, int evaluations, IntegrationStatus status)
    {
        var options = new IntegrationOptions { MaxIntervals = intervals, MaxEvaluations = evaluations };
        var result = Integrate.GaussKronrod(x => Math.Pow(x, -0.99), 0, 1, options);
        Assert.Equal(status, result.Status);
        Assert.Equal(15 * (2 * Math.Min(intervals - 1, (evaluations - 15) / 30) + 1), result.Evaluations);
    }

    [Fact]
    public void APredictionOverTheToleranceIsNotUsed()
    {
        // The same solver and limits give a prediction with an estimated error near 1e-4.
        var options = new IntegrationOptions { MaxIntervals = 500 };
        var result = Integrate.GaussKronrod(x => Math.Pow(x, -0.9999), 0, 1, options);
        Assert.Equal(IntegrationStatus.IntervalLimit, result.Status);
        Assert.Equal(500, result.Subintervals);
        Assert.Equal(1e4, result.Value + result.EstimatedAbsoluteError, 1);
    }

    [Theory]
    [InlineData(1e-88, 300, true)]
    [InlineData(1e-92, 300, false)]
    [InlineData(1e-95, 300, false)]
    [InlineData(1e-120, 1024, true)]
    [InlineData(1e-300, 1024, true)]
    [InlineData(1e-310, 1024, false)]
    public void AShapeThatChangesBeforeTheWorkLimitIsNotExtrapolated(double shift, int intervals, bool converged)
    {
        var options = new IntegrationOptions { MaxIntervals = intervals };
        var result = Integrate.GaussKronrod(x => Math.Pow(x + shift, -0.99), 0, 1, options);
        var expected = 100 * (1 - Math.Pow(shift, 0.01));
        Assert.Equal(converged ? IntegrationStatus.Converged : IntegrationStatus.IntervalLimit, result.Status);
        Assert.Equal(expected, result.Value, Math.Max(1e-10 * expected, result.EstimatedAbsoluteError));
    }

    [Theory]
    [InlineData(1.9172876528777592, 1e-3)]
    [InlineData(2, 1e-4)]
    [InlineData(2.7892482608506683, 1e-6)]
    [InlineData(3, 1e-7)]
    public void TermsThatShrinkMoreAndMoreSlowlyAreNotExtrapolated(double power, double tolerance)
    {
        // The integral is 1 / (power - 1). Successive predictions differ by less than the tolerance, but each is wrong by
        // more.
        var options = new IntegrationOptions { AbsoluteTolerance = 0, RelativeTolerance = tolerance };
        var result = Integrate.GaussKronrod(x => Math.Pow(1 - Math.Log(x), -power) / x, 0, 1, options);
        Assert.False(result.Converged, result.ToString());
    }

    [Theory]
    [InlineData(0, 1, -1)]
    [InlineData(0, 1, -1.0001)]
    [InlineData(1, 1e-3, -1)]
    [InlineData(1, 1e-6, -1.01)]
    public void ADivergentIntegralDoesNotConvergeAtAWorkLimit(double root, double scale, double power)
    {
        foreach (var intervals in new[] { 300, 1024 })
        {
            var options = new IntegrationOptions { MaxIntervals = intervals, RelativeTolerance = 1e-6 };
            double Integrand(double x) => root * Math.Pow(x, -0.99) + scale * Math.Pow(x, power);
            Assert.False(Integrate.GaussKronrod(Integrand, 0, 1, options).Converged);
            Assert.False(Integrate.GaussKronrod(y => Integrand(1 / y) / y / y, 1, Infinity, options).Converged);
        }
    }

    [Fact]
    public void AnInfiniteValueBesideThePointIsExtrapolatedButNaNIsNot()
    {
        AssertConverges(100, x => x < 1e-160 ? Infinity : Math.Pow(x, -0.99), 0, 1);

        var undefined = Integrate.GaussKronrod(x => x < 1e-160 ? double.NaN : Math.Pow(x, -0.99), 0, 1);
        Assert.Equal(IntegrationStatus.NonFiniteValue, undefined.Status);
        Assert.Equal(double.NaN, undefined.Value);

        // Too few splits reach this point.
        var near = Integrate.GaussKronrod(x => x < 1e-30 ? Infinity : Math.Pow(x, -0.99), 0, 1);
        Assert.Equal(IntegrationStatus.NonFiniteValue, near.Status);
        Assert.Equal(double.NaN, near.Value);
    }

    private static void AssertConverges(double expected, Func<double, double> function, double a, double b,
        IntegrationOptions? options = null)
    {
        var result = Integrate.GaussKronrod(function, a, b, (options ?? new()) with { AbsoluteTolerance = 0 });
        Assert.True(result.Converged, result.ToString());
        Assert.Equal(expected, result.Value, 1e-10 * Math.Abs(expected));
        Assert.InRange(Math.Abs(expected - result.Value), 0, result.EstimatedAbsoluteError);
    }
}
