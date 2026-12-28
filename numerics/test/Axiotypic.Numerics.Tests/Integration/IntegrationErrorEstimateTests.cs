// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Integration;

public sealed class IntegrationErrorEstimateTests
{
    private const double Infinity = double.PositiveInfinity;

    [Theory]
    [InlineData(-0.91, 1e-10)]
    [InlineData(-0.95, 1e-2)]
    [InlineData(-0.95, 1e-6)]
    [InlineData(-0.97, 1e-3)]
    [InlineData(-0.99, 1e-2)]
    [InlineData(-0.99, 1e-3)]
    public void APowerCloseToMinusOneMeetsTheTolerance(double power, double tolerance)
    {
        var expected = 1 / (power + 1);
        AssertAccurate(expected, tolerance, x => Math.Pow(x, power), 0, 1);
        AssertAccurate(expected, tolerance, x => Math.Pow(-x, power), -1, 0);
        AssertAccurate(-expected, tolerance, x => Math.Pow(x, power), 1, 0);
        // The same integrals, as tails.
        AssertAccurate(expected, tolerance, x => Math.Pow(x, -2 - power), 1, Infinity);
        AssertAccurate(expected, tolerance, x => Math.Pow(-x, -2 - power), -Infinity, -1);
    }

    [Theory]
    [InlineData(1e-2)]
    [InlineData(1e-3)]
    public void ALargeConstantDoesNotHideTheError(double tolerance) =>
        AssertAccurate(1100, tolerance, x => 1000 + Math.Pow(x, -0.99), 0, 1);

    [Fact]
    public void APowerTimesAnotherFunctionMeetsTheTolerance()
    {
        AssertAccurate(0.2 / 0.01 - 1 / 1.01, 1e-3, x => (0.2 - x) * Math.Pow(x, -0.99), 0, 1);
        AssertAccurate(-1 / (0.05 * 0.05), 1e-4, x => Math.Log(x) * Math.Pow(x, -0.95), 0, 1);
    }

    [Fact]
    public void ATailThatStartsFarFromZeroMeetsTheTolerance()
    {
        const double lower = 1e12;
        var expected = 20 * Math.Pow(lower, -0.05);
        AssertAccurate(expected, 1e-2, x => Math.Pow(x, -1.05), lower, Infinity);
        AssertAccurate(expected, 1e-2, x => Math.Pow(-x, -1.05), -Infinity, -lower);
    }

    // The first nodes reach only about 230 past the lower limit and see almost none of the integral.
    [Theory]
    [InlineData(1e7)]
    [InlineData(1e12)]
    public void AnInverseSquareTailFarFromZeroNeedsARelativeToleranceOrARescaledVariable(double lower)
    {
        AssertAccurate(1 / lower, 1e-10, x => 1 / (x * x), lower, Infinity);
        var rescaled = Integrate.GaussKronrod(u => 1 / (lower * u * u), 1, Infinity);
        Assert.True(rescaled.Converged, rescaled.ToString());
        Assert.Equal(1 / lower, rescaled.Value, 1e-10 / lower);
    }

    [Fact]
    public void AnIntegralThatStopsEarlyReportsItsError()
    {
        // With more intervals, the solver extrapolates and converges.
        var options = new IntegrationOptions { MaxIntervals = 200 };
        var result = Integrate.GaussKronrod(x => Math.Pow(x, -0.99), 0, 1, options);
        Assert.Equal(IntegrationStatus.IntervalLimit, result.Status);
        var error = 100 - result.Value;
        Assert.InRange(result.EstimatedAbsoluteError, 0.99 * error, 1.01 * error);
    }

    [Theory]
    [InlineData(1, -0.95, 0.1)]
    [InlineData(1, -0.98, 0.2)]
    [InlineData(0.3, -0.97, 0.2)]
    [InlineData(10, -0.97, 0.2)]
    [InlineData(100, -0.95, 0.1)]
    public void RoundingBesideTheLimitDoesNotHideTheError(double limit, double power, double tolerance)
    {
        var upper = limit + 1;
        var expected = Math.Pow(upper - limit, power + 1) / (power + 1);
        AssertAccurate(expected, tolerance, x => Math.Pow(x - limit, power), limit, upper);
    }

    [Fact]
    public void TheSolverDoesNotConvergeIfRoundingHidesTooMuch()
    {
        // The exact integral is 50. Doubles near 0.3 are too coarse to reach enough of it.
        var options = new IntegrationOptions { RelativeTolerance = 0.2 };
        var result = Integrate.GaussKronrod(x => Math.Pow(x - 0.3, -0.98), 0.3, 1.3, options);
        Assert.Equal(IntegrationStatus.RoundoffLimit, result.Status);
    }

    [Fact]
    public void ALargeConstantDoesNotHideADivergentIntegral()
    {
        var options = new IntegrationOptions { RelativeTolerance = 1e-3 };
        Assert.False(Integrate.GaussKronrod(x => 1e6 + 1 / x, 0, 1, options).Converged);
    }

    [Theory]
    [InlineData(-0.5, 1965)]
    [InlineData(-0.8, 4935)]
    public void AnEstimateThatIsAlreadyLargeEnoughTakesNoMoreCalls(double power, int evaluations)
    {
        var options = new IntegrationOptions { AbsoluteTolerance = 0 };
        var result = Integrate.GaussKronrod(x => Math.Pow(x, power), 0, 1, options);
        Assert.True(result.Converged, result.ToString());
        Assert.Equal(evaluations, result.Evaluations);
    }

    [Fact]
    public void RoundingInASmoothIntegrandTakesNoMoreCalls()
    {
        // Doubles near a million are about 1e-10 apart, so the two rules differ by more than their error.
        const double shift = 1e6;
        var options = new IntegrationOptions { AbsoluteTolerance = 1e-12, RelativeTolerance = 1e-12 };
        var result = Integrate.GaussKronrod(x => Math.Cos(5 * (x - shift)), shift, shift + 1, options);
        Assert.True(result.Converged, result.ToString());
        Assert.Equal(45, result.Evaluations);
    }

    [Fact]
    public void AnErrorTooLargeForADoubleDoesNotStopTheSolver()
    {
        // Next to 1/x, the deviations of successive intervals differ only by rounding, so the sum of the later changes is
        // near 1e316.
        const double scale = 1e300;
        var options = new IntegrationOptions { RelativeTolerance = 1e-3 };
        var result = Integrate.GaussKronrod(x => scale * (1e6 + 1 / (x + 1e-200)), 0, 1, options);
        Assert.True(result.Converged, result.ToString());
        Assert.Equal(1e6 + 200 * Math.Log(10), result.Value / scale, 1e3);
    }

    private static void AssertAccurate(double expected, double tolerance, Func<double, double> function, double a, double b)
    {
        var options = new IntegrationOptions { AbsoluteTolerance = 0, RelativeTolerance = tolerance };
        var result = Integrate.GaussKronrod(function, a, b, options);
        Assert.True(result.Converged, result.ToString());
        Assert.Equal(expected, result.Value, tolerance * Math.Abs(expected));
        Assert.InRange(Math.Abs(expected - result.Value), 0, 1.02 * result.EstimatedAbsoluteError);
    }
}
