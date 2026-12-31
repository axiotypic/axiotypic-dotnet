// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using static Axiotypic.Statistics.Bayesian.Functions;

namespace Axiotypic.Statistics.Bayesian;

public sealed class ExpressionFunctionTests
{
    // mpmath 1.4.1 at 600 decimal digits, with each input taken as the exact value of its double.
    // This leaves over 150 digits after subtracting exp(-1000) from one. Round only the final results.
    [Theory]
    [InlineData(double.Epsilon, 2.2227587494850775e-162, 2.2494568972715982e161)]
    [InlineData(0.125, 0.3535533905932738, 1.4142135623730951)]
    [InlineData(2, 1.4142135623730951, 0.3535533905932738)]
    [InlineData(double.MaxValue, 1.3407807929942596e154, 3.7291703656001034e-155)]
    public void SquareRootAndItsSlopeMatch(double x, double value, double slope) => Check(Sqrt, x, value, slope);

    // exp(x) - 1 and exp(x). The slope can be nonzero where the value rounds to -1.
    [Theory]
    [InlineData(-800, -1, 0)]
    [InlineData(-744, -1, 1e-323)]
    [InlineData(-40, -1, 4.248354255291589e-18)]
    [InlineData(-1, -0.6321205588285577, 0.36787944117144233)]
    [InlineData(-1e-17, -1e-17, 1)]
    [InlineData(0, 0, 1)]
    [InlineData(double.Epsilon, double.Epsilon, 1)]
    [InlineData(1e-12, 1.0000000000005e-12, 1.000000000001)]
    [InlineData(0.75, 1.1170000166126746, 2.117000016612675)]
    [InlineData(709.78, 1.7928227943945155e308, 1.7928227943945155e308)]
    public void ExponentialMinusOneAndItsSlopeMatch(double x, double value, double slope) => Check(Expm1, x, value, slope);

    // ln(1 + exp(x)) and exp(x) / (1 + exp(x)).
    [Theory]
    [InlineData(-1000, 0, 0)]
    [InlineData(-744, 1e-323, 1e-323)]
    [InlineData(-40, 4.248354255291589e-18, 4.248354255291589e-18)]
    [InlineData(-0.5, 0.4740769841801067, 0.37754066879814546)]
    [InlineData(0, 0.6931471805599453, 0.5)]
    [InlineData(1e-12, 0.6931471805604453, 0.50000000000025)]
    [InlineData(3.5, 3.5297504182726205, 0.9706877692486436)]
    [InlineData(1000, 1000, 1)]
    public void SoftplusAndItsSlopeMatch(double x, double value, double slope) => Check(Softplus, x, value, slope);

    // ln(1 - exp(x)) and -exp(x) / (1 - exp(x)), including both sides of ln(1/2).
    [Theory]
    [InlineData(-1000, 0, 0)]
    [InlineData(-744, -1e-323, -1e-323)]
    [InlineData(-710, -4.47628622567513e-309, -4.47628622567513e-309)]
    [InlineData(-40, -4.248354255291589e-18, -4.248354255291589e-18)]
    [InlineData(-1, -0.4586751453870819, -0.5819767068693265)]
    [InlineData(-0.6931471805599454, -0.6931471805599452, -0.9999999999999998)]
    [InlineData(-0.6931471805599453, -0.6931471805599453, -1)]
    [InlineData(-0.1, -2.3521684610440907, -9.50833194477505)]
    [InlineData(-1e-12, -27.631021115929048, -999999999999.5)]
    [InlineData(-1e-17, -39.14394658089878, -1e17)]
    [InlineData(-1e-308, -709.1962086421661, -1e308)]
    public void LogOfTheComplementAndItsSlopeMatch(double x, double value, double slope) =>
        Check(Log1mExp, x, value, slope);

    [Fact]
    public void DifferentElementsKeepTheirOwnValuesAndSlopes()
    {
        // The same reference values as above, with a different input in the first row.
        Check(x => Gather(Expm1(Concat(1, x)), [1]), -1e-17, -1e-17, 1);
        Check(x => Gather(Softplus(Concat(1000, x)), [1]), -40, 4.248354255291589e-18, 4.248354255291589e-18);
        Check(x => Gather(Log1mExp(Concat(-710, x)), [1]), -1e-17, -39.14394658089878, -1e17);
        Check(x => Gather(Clip(Concat(-double.MaxValue, x), 0, double.Epsilon), [1]), double.MaxValue, double.Epsilon, 0);
    }

    [Fact]
    public void AWeightCanBringAnExtremeSlopeBackIntoRange()
    {
        // mpmath as above. The forward pass rounds exp(-800) to zero before it sees the multiplier.
        // The slopes of both logistic tails and the log probability near one agree with exp(-800) to this precision.
        const double Slope = 3.667874584177687e-48;
        Check(x => 1e300 * Exp(x), -800, 0, Slope);
        Check(x => 1e300 * Logistic(x), -800, 0, Slope);
        Check(x => 1e300 * Logistic(x), 800, 1e300, Slope);
        Check(x => 1e300 * LogLogistic(x), 800, 0, Slope);
        Check(x => 1e300 * Expm1(x), -800, -1e300, Slope);
        Check(x => 1e300 * Log1mExp(x), -800, 0, -Slope);
        Check(x => double.Epsilon * Log1mExp(x), -double.Epsilon, -3.676e-321, -1);

        // At the smallest positive x, ln Γ(x) rounds to −ln(x) and x ψ(x) rounds to −1.
        Check(x => double.Epsilon * LogGamma(x), double.Epsilon, -double.Epsilon * Math.Log(double.Epsilon), -1);
    }

    [Fact]
    public void ALogSumOfTheSameOperandKeepsTheSmallestWeight() =>
        Check(x => double.Epsilon * LogAddExp(x, x), 0, double.Epsilon, double.Epsilon);

    [Fact]
    public void ASubnormalSlopeKeepsItsDigitsAlongsideOrdinarySlopes()
    {
        var position = new double[257];
        position[255] = -744;
        // With no scaling the slope would round to just two multiples of the smallest positive double.
        var half = 1e150 * Math.Exp(-372);
        var expected = half * half;
        var (_, gradient) = Evaluate(x => Sum(1e300 * Exp(x)), position);
        Assert.Equal(expected, gradient[255], expected * 4e-15);
        Assert.Equal(1e300, gradient[254]);
        Assert.Equal(1e300, gradient[256]);
        (_, gradient) = Evaluate(x => Sum(-1e300 * Logistic(x)), position);
        Assert.Equal(-expected, gradient[255], expected * 4e-15);
        Assert.Equal(-0.25e300, gradient[254]);
        Assert.Equal(-0.25e300, gradient[256]);
    }

    [Fact]
    public void SquareRootAtZeroHasZeroSlopeEvenAtATie()
    {
        var (value, gradient) = Evaluate(x => Sum(Sqrt(Max(x, 0))), [-1, 0, 4]);
        Assert.Equal(2, value);
        Assert.Equal([0, 0, 0.25], gradient);
    }

    [Fact]
    public void ALogOfZeroCanContributeZeroWeightToASum()
    {
        Check(x => LogSumExp(Concat(Log1mExp(x), x)), 0, 0, 1);
        Rejects(x => LogAddExp(Log1mExp(x), 0), double.Epsilon);
        Rejects(Log1mExp, 0);
        Rejects(Sqrt, -double.Epsilon);
        Rejects(Expm1, 710);
    }

    [Fact]
    public void ASharedOperandCollectsItsShareOfEveryComparison()
    {
        var weights = Expr.Constant([2, 3, 5]);
        var (value, gradient) = Evaluate(x => Sum(weights * Max(Gather(x, [0]), Gather(x, [1, 2, 3]))), [1, -1e300, 1, 4]);
        Assert.Equal(25, value);
        Assert.Equal([3.5, 0, 1.5, 5], gradient);
        (value, gradient) = Evaluate(x => Sum(weights * Min(Gather(x, [1, 2, 3]), Gather(x, [0]))), [1, 0, 1, 1e300]);
        Assert.Equal(8, value);
        Assert.Equal([6.5, 2, 1.5, 0], gradient);
        Check(x => Max(x, x), double.MaxValue, double.MaxValue, 1);
        Check(x => Min(x, x), -double.Epsilon, -double.Epsilon, 1);
        Check(x => double.Epsilon * Max(x, x), 1, double.Epsilon, double.Epsilon);
    }

    [Fact]
    public void AClipSharesTheSlopeWithATiedLimitAndUsesOnlyTheLimitOutside()
    {
        var weights = Expr.Constant([1, 2, 3, 4, 5]);
        var (value, gradient) = Evaluate(x =>
            Sum(weights * Clip(Gather(x, [0, 1, 2, 3, 4]), Gather(x, [5]), Gather(x, [6]))), [-4, -1, 0, 1, 3, -1, 1]);
        Assert.Equal(6, value);
        Assert.Equal([0, 1, 3, 2, 0, 2, 7], gradient);
        Check(x => Sum(Clip(x, Expr.Constant([-1, 1, 2]), Expr.Constant([0, 2, 3]))), 1, 3, 0.5);
    }

    [Fact]
    public void AClipComparesTheLowerLimitFirstWhenTheLimitsMeetOrCross()
    {
        var (value, gradient) = Evaluate(x => Clip(Gather(x, [0]), Gather(x, [1]), Gather(x, [2])), [2, 2, 2]);
        Assert.Equal(2, value);
        Assert.Equal([0.25, 0.25, 0.5], gradient);
        Check(x => Clip(0, 2, x), 1, 1, 1);
    }

    [Fact]
    public void JoinsKeepTheOrderAndRunningTotalsPassEachWeightToEveryEarlierElement()
    {
        var (value, gradient) = Evaluate(x =>
        {
            Expr[] parts = [2, x, x, -1];
            var totals = CumulativeSum(Concat(parts));
            Array.Clear(parts);
            // Totals 2, 5, 0, 3, -2, -3. Each input occurs twice.
            return Sum(totals * Expr.Constant([1, 2, 3, 4, 5, 6]));
        }, [3, -5]);
        Assert.Equal(-4, value);
        Assert.Equal([35, 29], gradient);
        Check(x => CumulativeSum(Concat(x)), 1e300, 1e300, 1);
    }

    [Fact]
    public void RunningTotalsRetainSmallTermsBetweenLargeOnesInBothDirections()
    {
        var (value, gradient) = Evaluate(x => Gather(CumulativeSum(x), [2]), [1e300, 1e-300, -1e300]);
        Assert.Equal(1e-300, value);
        Assert.Equal([1, 1, 1], gradient);
        (_, gradient) = Evaluate(x => Sum(CumulativeSum(x) * Expr.Constant([-1e300, 1e-300, 1e300])), [0, 0, 0]);
        Assert.Equal([1e-300, 1e300, 1e300], gradient);
    }

    [Fact]
    public void InvalidOperandsFailWhenBuildingTheExpression()
    {
        var pair = Expr.Constant([1, 2]);
        var triple = Expr.Constant([1, 2, 3]);
        Assert.Throws<ArgumentException>(() => Max(pair, triple));
        Assert.Throws<ArgumentException>(() => Min(pair, triple));
        Assert.Throws<ArgumentException>(() => Clip(0, pair, triple));
        Assert.Throws<ArgumentException>(() => Concat());
        Assert.Throws<ArgumentNullException>(() => Concat(null!));
        Assert.Throws<ArgumentNullException>(() => Concat(pair, null!));
        Assert.Throws<ArgumentException>(() => Concat(new Model().FreeParameter("x"), new Model().FreeParameter("y")));
    }

    [Fact]
    public void OperationsThatKeepTheElementOrderKeepTheNames()
    {
        var model = new Model();
        var x = model.FreeParameter("x", new Dimension("site", ["a", "b"]));
        var reversed = new Dimension("site", ["b", "a"]);
        Expr[] results =
        [
            Max(0, x), Min(x, 1), Clip(0, -1, x), Sqrt(x), Expm1(x), Softplus(x), Log1mExp(x), CumulativeSum(x),
        ];
        foreach (var result in results)
        {
            Assert.Throws<ArgumentException>("dimension", () => model.Deterministic("result", result, reversed));
        }

        // A join makes a new order which the caller can name.
        model.Deterministic("result", Concat(x, 0), new Dimension("site", ["a", "b", "c"]));
    }

    // A final block of one row also has to add its share to the scalar gradient.
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void AClippedVectorCanRunInBlocks(int workers)
    {
        const int Rows = 4097;
        var model = new Model();
        var x = model.FreeParameter("x");
        var clipped = Clip(x, Expr.Constant(new double[Rows]), 2);
        model.AddLogDensity(Sum(Sqrt(1 + clipped) + Expm1(clipped) + Softplus(clipped) + Log1mExp(clipped - Math.Log(2))));
        var target = model.Compile();
        Assert.True(target.RepaysWorkers);
        var gradient = new double[1];
        var value = target.Evaluate([0], gradient, workers, out _);
        // At zero each row gives 1 + 0 + ln(2) - ln(2) and slope (1/2 + 1 + 1/2 - 1) / 2.
        Assert.Equal(Rows, value, 1e-10);
        Assert.Equal(Rows / 2.0, gradient[0], 1e-10);
    }

    private static (double Value, double[] Gradient) Evaluate(Func<Expr, Expr> density, double[] position)
    {
        var model = new Model();
        model.AddLogDensity(density(model.FreeParameter("x", new Dimension("row", position.Length))));
        var gradient = new double[position.Length];
        return (model.Compile().Evaluate(position, gradient), gradient);
    }

    private static void Check(Func<Expr, Expr> function, double input, double expected, double slope)
    {
        // Allow 16 roundings at the scale of each result, with no absolute floor to hide a lost tail.
        var tolerance = 16 * Math.ScaleB(1, -52);
        var (value, gradient) = Evaluate(function, [input]);
        Assert.Equal(expected, value, tolerance * Math.Abs(expected));
        Assert.Equal(slope, gradient[0], tolerance * Math.Abs(slope));
    }

    private static void Rejects(Func<Expr, Expr> function, double input)
    {
        var (value, gradient) = Evaluate(function, [input]);
        Assert.Equal(double.NegativeInfinity, value);
        Assert.True(double.IsNaN(gradient[0]));
    }
}
