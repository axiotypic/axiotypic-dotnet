// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Integration;

public sealed class FixedIntegrationTests
{
    [Fact]
    public void AllLegendreRulesAreSymmetricAndHaveUnitIntervalMass()
    {
        for (var order = 1; order <= 256; order++)
        {
            var rule = GaussLegendreRule.Create(order);
            var mass = 0.0;
            for (var i = 0; i < order; i++)
            {
                Assert.True(rule.Nodes[i] > -1 && rule.Nodes[i] < 1);
                Assert.True(i == 0 || rule.Nodes[i] > rule.Nodes[i - 1]);
                Assert.Equal(-rule.Nodes[i], rule.Nodes[order - 1 - i]);
                Assert.True(rule.Weights[i] > 0);
                Assert.Equal(rule.Weights[i], rule.Weights[order - 1 - i]);
                mass += rule.Weights[i];
            }

            Assert.Equal(2, mass, 7e-15);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(5)]
    [InlineData(8)]
    [InlineData(17)]
    [InlineData(32)]
    public void LegendreIntegratesAllMonomialsThroughDegreeTwiceTheOrderMinusOne(int order)
    {
        for (var power = 0; power < 2 * order; power++)
        {
            var integral = Integrate.GaussLegendre(x => Math.Pow(x, power), 0, 1, order);
            Assert.Equal(1.0 / (power + 1), integral, 2e-15);
        }
    }

    [Fact]
    public void LegendrePreservesATinySampleWhenTheOuterTermsCancel()
    {
        var tiny = Math.ScaleB(1, -400);
        var expected = GaussLegendreRule.Create(3).Weights[1] * tiny;
        double Function(double x) => x == 0 ? tiny : Math.CopySign(double.MaxValue, x);

        Assert.Equal(expected, Integrate.GaussLegendre(Function, -1, 1, 3));
        Assert.Equal(-expected, Integrate.GaussLegendre(Function, 1, -1, 3));

        // The midpoint weight is 8/9. Apply the half-width before rounding the product.
        Assert.Equal(8 * double.Epsilon,
            Integrate.GaussLegendre(x => x == 0 ? double.Epsilon : Math.Sign(x), -9, 9, 3));
    }

    [Fact]
    public void FixedAndPairedGaussianRulesAccountForDifferentWork()
    {
        var evaluations = 0;
        var value = Integrate.GaussLegendre(Integrand, -1, 2, 9);
        Assert.Equal(9, evaluations);
        Assert.Equal(Math.Exp(2) - Math.Exp(-1), value, 1e-14);
        evaluations = 0;
        var result = Integrate.EstimateGaussLegendre(Integrand, -1, 2, 9);
        Assert.Equal(13, result.Evaluations);
        Assert.Equal(evaluations, result.Evaluations);
        Assert.Equal(value, result.Value);
        Assert.Equal(Math.Abs(value - Integrate.GaussLegendre(Math.Exp, -1, 2, 4)), result.EstimatedAbsoluteError);
        Assert.True(result.EstimatedAbsoluteError > 0);
        Assert.Equal(-value, Integrate.GaussLegendre(Math.Exp, 2, -1, 9), 1e-14);

        double Integrand(double x)
        {
            evaluations++;
            Assert.InRange(x, -1, 2);
            return Math.Exp(x);
        }
    }

    [Theory]
    [InlineData(4)]
    [InlineData(8)]
    [InlineData(64)]
    public void RichardsonErrorsAreExactForQuadraticAndQuarticPolynomials(int intervals)
    {
        var calls = 0;
        var trapezoid = Integrate.Trapezoid(Square, 0, 1, intervals);
        Assert.Equal(intervals + 1, calls);
        Assert.Equal(calls, trapezoid.Evaluations);
        Assert.Equal(1.0 / (6 * intervals * intervals), trapezoid.EstimatedAbsoluteError, 2e-16);
        Assert.Equal(1.0 / 3, trapezoid.Value - trapezoid.EstimatedAbsoluteError, 2e-16);

        calls = 0;
        var simpson = Integrate.Simpson(Fourth, 0, 1, intervals);
        Assert.Equal(intervals + 1, calls);
        Assert.Equal(calls, simpson.Evaluations);
        Assert.Equal(2.0 / (15 * Math.Pow(intervals, 4)), simpson.EstimatedAbsoluteError, 2e-16);
        Assert.Equal(0.2, simpson.Value - simpson.EstimatedAbsoluteError, 2e-16);
        var reverse = Integrate.Simpson(Fourth, 1, 0, intervals);
        Assert.Equal(-simpson.Value, reverse.Value, 2e-16);
        Assert.Equal(simpson.EstimatedAbsoluteError, reverse.EstimatedAbsoluteError, 2e-16);

        double Square(double x)
        {
            calls++;
            return x * x;
        }

        double Fourth(double x)
        {
            calls++;
            return x * x * x * x;
        }
    }

    [Fact]
    public void SimpsonKeepsAFiniteErrorWhenTheGridDifferenceOverflows()
    {
        // The fine grid gives height / 3 and the coarse grid gives -height. Their difference
        // exceeds double.MaxValue, but the error estimate divides that difference by 15.
        const double height = 1.5e308;
        var estimate = Integrate.Simpson(x => x is 0.25 or 0.75 ? height : -height, 0, 1, 4);
        Assert.Equal(5, estimate.Evaluations);
        Assert.Equal(height / 3, estimate.Value, 1e292);
        Assert.Equal(height * (4.0 / 45), estimate.EstimatedAbsoluteError, 3e291);
    }

    [Fact]
    public void SmootherGridsReduceTruncationErrorAtTheExpectedOrders()
    {
        var coarse = Integrate.Trapezoid(Math.Sin, 0, Math.PI, 32);
        var fine = Integrate.Trapezoid(Math.Sin, 0, Math.PI, 64);
        Assert.InRange((2 - coarse.Value) / (2 - fine.Value), 3.99, 4.01);
        Assert.InRange(fine.EstimatedAbsoluteError / (2 - fine.Value), 0.99, 1.01);
        coarse = Integrate.Simpson(Math.Sin, 0, Math.PI, 32);
        fine = Integrate.Simpson(Math.Sin, 0, Math.PI, 64);
        Assert.InRange((coarse.Value - 2) / (fine.Value - 2), 15.9, 16.1);
        Assert.InRange(fine.EstimatedAbsoluteError / (fine.Value - 2), 0.99, 1.01);
    }

    [Fact]
    public void RoundedLegendreNodesStayInsideAdjacentBoundsInEitherDirection()
    {
        var upper = Math.BitIncrement(1.0);
        Assert.Equal(upper - 1, Integrate.GaussLegendre(Constant, 1, upper), 1e-30);
        Assert.Equal(1 - upper, Integrate.GaussLegendre(Constant, upper, 1), 1e-30);

        double Constant(double x)
        {
            Assert.InRange(x, 1, upper);
            return 1;
        }
    }

    [Fact]
    public void EqualBoundsNeverEvaluateTheIntegrand()
    {
        static double Never(double _) => throw new InvalidOperationException();
        Assert.Equal(0, Integrate.GaussLegendre(Never, 2, 2));
        Assert.Equal(new QuadratureEstimate(0, 0, 0), Integrate.EstimateGaussLegendre(Never, 2, 2));
        Assert.Equal(new QuadratureEstimate(0, 0, 0), Integrate.Trapezoid(Never, 2, 2));
        Assert.Equal(new QuadratureEstimate(0, 0, 0), Integrate.Simpson(Never, 2, 2));
        Assert.Equal(new IntegrationResult(0, 0, 0, 0, IntegrationStatus.Converged), Integrate.GaussKronrod(Never, 2, 2));
    }

    [Fact]
    public void BadArgumentsFailBeforeEvaluation()
    {
        static double Never(double _) => throw new InvalidOperationException();
        Assert.Throws<ArgumentNullException>(() => Integrate.GaussLegendre(null!, 0, 1));
        Assert.Throws<ArgumentNullException>(() => Integrate.Simpson(null!, 0, 1));
        Assert.Throws<ArgumentNullException>(() => Integrate.Trapezoid(null!, 0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Integrate.GaussLegendre(Never, 0, 1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => Integrate.GaussLegendre(Never, 0, 1, 257));
        Assert.Throws<ArgumentOutOfRangeException>(() => Integrate.EstimateGaussLegendre(Never, 0, 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Integrate.Simpson(Never, double.NaN, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Integrate.Trapezoid(Never, 0, double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => Integrate.Simpson(Never, 0, 1, 6));
        Assert.Throws<ArgumentOutOfRangeException>(() => Integrate.Trapezoid(Never, 0, 1, 3));
        Assert.Throws<ArgumentOutOfRangeException>(() => Integrate.Trapezoid(Never, 0, 1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => Integrate.Simpson(Never, 0, 1, -4));
    }

    [Fact]
    public void FixedRuleOverflowInvalidatesTheValueAndErrorAfterAllEvaluations()
    {
        Check(Integrate.Simpson(_ => 1e308, 0, 10), 65);
        Check(Integrate.Trapezoid(_ => 1e308, 10, 0), 65);
        // The fine estimate cancels but the coarse-grid difference overflows.
        Check(Integrate.Trapezoid(x => x == 4 ? 1e308 : -1e308, 0, 8, 2), 3);
        Check(Integrate.EstimateGaussLegendre(x => x == 0 ? -1e308 : 1e308, -0.5, 0.5, 2), 3);

        static void Check(QuadratureEstimate estimate, int evaluations)
        {
            Assert.Equal(evaluations, estimate.Evaluations);
            Assert.True(double.IsNaN(estimate.Value));
            Assert.True(double.IsNaN(estimate.EstimatedAbsoluteError));
        }
    }

    [Fact]
    public void NonFiniteSamplesStopFixedIntegration()
    {
        var bad = Integrate.Simpson(x => x == 0.5 ? double.NaN : 1, 0, 1, 4);
        Assert.Equal(3, bad.Evaluations);
        Assert.True(double.IsNaN(bad.Value));
        Assert.True(double.IsNaN(bad.EstimatedAbsoluteError));
        Assert.True(double.IsNaN(Integrate.GaussLegendre(_ => double.PositiveInfinity, -1, 1)));
        Assert.Equal(1, Integrate.EstimateGaussLegendre(_ => double.NaN, -1, 1).Evaluations);
    }

    [Fact]
    public void AllHermiteRulesAreSymmetricAndHaveUnitMassAndVariance()
    {
        for (var order = 1; order <= 256; order++)
        {
            var rule = GaussHermiteRule.Create(order);
            var mass = 0.0;
            var variance = 0.0;
            for (var i = 0; i < order; i++)
            {
                Assert.True(i == 0 || rule.Nodes[i] > rule.Nodes[i - 1]);
                Assert.Equal(-rule.Nodes[i], rule.Nodes[order - 1 - i]);
                Assert.True(rule.Weights[i] > 0);
                Assert.Equal(rule.Weights[i], rule.Weights[order - 1 - i]);
                mass += rule.Weights[i];
                variance += rule.Weights[i] * rule.Nodes[i] * rule.Nodes[i];
            }

            Assert.Equal(1, mass, 5e-15);
            Assert.Equal(order == 1 ? 0 : 1, variance, 1e-14);
            Assert.Same(rule, GaussHermiteRule.Create(order));
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(5)]
    [InlineData(8)]
    [InlineData(17)]
    [InlineData(32)]
    public void HermiteAveragesAllMonomialsThroughDegreeTwiceTheOrderMinusOne(int order)
    {
        // The mean of Z^k is (k - 1)!! for even k, and 0 for odd k.
        var moment = 1.0;
        for (var power = 0; power < 2 * order; power += 2)
        {
            Assert.Equal(1, Integrate.GaussHermite(z => Math.Pow(z, power) / moment, order: order), 2e-13);
            Assert.Equal(0, Integrate.GaussHermite(z => Math.Pow(z, power + 1) / moment, order: order), 2e-13);
            moment *= power + 1;
        }

        // The rule gives 0 for the square of the monic Hermite polynomial, whose mean is n!. The next moment is short by that.
        var factorial = Enumerable.Range(1, order).Aggregate(1.0, (product, k) => product * k);
        Assert.Equal(1 - factorial / moment, Integrate.GaussHermite(z => Math.Pow(z, 2 * order) / moment, order: order), 2e-13);
    }

    [Fact]
    public void NormalAveragesMatchTheirClosedForms()
    {
        // For X normal with mean m and variance v, E exp(X) = exp(m + v/2) and E cos(X) = exp(-v/2) cos(m).
        Assert.Equal(Math.Exp(1.5 + 0.32), Integrate.GaussHermite(Math.Exp, 1.5, 0.8), 1e-13);
        Assert.Equal(Math.Exp(-0.32) * Math.Cos(1.5), Integrate.GaussHermite(Math.Cos, 1.5, 0.8), 1e-14);
        // The logistic mean is one half by symmetry, and F(a) + F(-a) = 1.
        Assert.Equal(0.5, Integrate.GaussHermite(Logistic, 0, 3), 1e-15);
        Assert.Equal(1, Integrate.GaussHermite(Logistic, 0.7, 2) + Integrate.GaussHermite(Logistic, -0.7, 2), 1e-15);

        static double Logistic(double x) => 1 / (1 + Math.Exp(-x));
    }

    [Fact]
    public void HermitePreservesASubnormalMeanAcrossSymmetricNodes()
    {
        // E[Z²] = 1. The two outer nodes of the three-point rule contribute half a unit each.
        static double Square(double z) => z * z * double.Epsilon;
        Assert.Equal(double.Epsilon, Integrate.GaussHermite(Square, order: 3));
        Assert.Equal(new QuadratureEstimate(double.Epsilon, double.Epsilon, 4),
            Integrate.EstimateGaussHermite(Square, order: 3));
    }

    [Fact]
    public void FixedAndPairedHermiteRulesAccountForDifferentWork()
    {
        var evaluations = 0;
        var value = Integrate.GaussHermite(Integrand, 0.5, 2, 9);
        Assert.Equal(9, evaluations);
        evaluations = 0;
        var result = Integrate.EstimateGaussHermite(Integrand, 0.5, 2, 9);
        Assert.Equal(13, result.Evaluations);
        Assert.Equal(evaluations, result.Evaluations);
        Assert.Equal(value, result.Value);
        Assert.Equal(Math.Abs(value - Integrate.GaussHermite(Math.Cos, 0.5, 2, 4)), result.EstimatedAbsoluteError);
        Assert.InRange(Math.Abs(value - Math.Exp(-2) * Math.Cos(0.5)), 1e-9, result.EstimatedAbsoluteError);

        double Integrand(double x)
        {
            evaluations++;
            return Math.Cos(x);
        }
    }

    [Fact]
    public void ZeroStandardDeviationEvaluatesOnlyTheMean()
    {
        var evaluations = 0;
        Assert.Equal(9, Integrate.GaussHermite(Square, 3, 0));
        Assert.Equal(1, evaluations);
        Assert.Equal(new QuadratureEstimate(9, 0, 1), Integrate.EstimateGaussHermite(Square, 3, 0));
        Assert.Equal(2, evaluations);

        double Square(double x)
        {
            evaluations++;
            return x * x;
        }
    }

    [Fact]
    public void BadHermiteArgumentsFailBeforeEvaluation()
    {
        Assert.Throws<ArgumentNullException>("function", () => Integrate.GaussHermite(null!));
        Assert.Throws<ArgumentNullException>("function", () => Integrate.EstimateGaussHermite(null!));
        foreach (var mean in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            Assert.Throws<ArgumentOutOfRangeException>("mean", () => Integrate.GaussHermite(Fail, mean));
            Assert.Throws<ArgumentOutOfRangeException>("mean", () => Integrate.EstimateGaussHermite(Fail, mean));
        }

        foreach (var deviation in new[] { double.NaN, double.PositiveInfinity, -double.Epsilon })
        {
            Assert.Throws<ArgumentOutOfRangeException>("standardDeviation", () => Integrate.GaussHermite(Fail, 0, deviation));
            Assert.Throws<ArgumentOutOfRangeException>("standardDeviation", () => Integrate.EstimateGaussHermite(Fail, 0, deviation));
        }

        foreach (var order in new[] { -1, 0, 257 })
        {
            Assert.Throws<ArgumentOutOfRangeException>("order", () => GaussHermiteRule.Create(order));
            Assert.Throws<ArgumentOutOfRangeException>("order", () => Integrate.GaussHermite(Fail, order: order));
            Assert.Throws<ArgumentOutOfRangeException>("order", () => Integrate.EstimateGaussHermite(Fail, order: order));
        }

        Assert.Throws<ArgumentOutOfRangeException>("order", () => Integrate.EstimateGaussHermite(Fail, order: 1));
        Assert.Throws<ArgumentOutOfRangeException>("order", () => Integrate.GaussHermite(Fail, 0, 0, 257));

        static double Fail(double x) => throw new InvalidOperationException();
    }

    [Fact]
    public void HermiteAveragesStayInTheRangeOfTheSamples()
    {
        // The weights add up to 1 only to within rounding, so their sum times the largest double can overflow.
        foreach (var value in new[] { 1, 0.1, double.MaxValue, -double.MaxValue, 1e-300, double.Epsilon, 0 })
        {
            for (var order = 1; order <= 256; order++)
            {
                Assert.Equal(value, Integrate.GaussHermite(_ => value, order: order));
            }
        }

        // The upper half of the samples is a value and the others are the next double below it.
        foreach (var value in new[] { 1, double.MaxValue, 1e-300, 2 * double.Epsilon })
        {
            for (var order = 2; order <= 256; order++)
            {
                var average = Integrate.GaussHermite(x => x > 0 ? value : Math.BitDecrement(value), order: order);
                Assert.InRange(average, Math.BitDecrement(value), value);
            }
        }

        // Large samples of both signs cancel.
        Assert.InRange(Math.Abs(Integrate.GaussHermite(x => x > 0 ? double.MaxValue : -double.MaxValue, order: 256)), 0, 1e293);

        // Scaling by a power of two is exact, so an average near either end of the range keeps every digit.
        var middle = Integrate.GaussHermite(x => 1 + Math.Sin(x), 0.3, 1);
        Assert.Equal(Math.ScaleB(middle, 1022), Integrate.GaussHermite(x => Math.ScaleB(1 + Math.Sin(x), 1022), 0.3, 1));
        Assert.Equal(Math.ScaleB(middle, -900), Integrate.GaussHermite(x => Math.ScaleB(1 + Math.Sin(x), -900), 0.3, 1));
    }

    [Fact]
    public void NonFiniteNodesAndSamplesStopTheAverage()
    {
        foreach (var bad in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            var evaluations = 0;
            var result = Integrate.EstimateGaussHermite(x => ++evaluations == 3 ? bad : x, order: 6);
            Assert.Equal(3, evaluations);
            Assert.Equal(new QuadratureEstimate(double.NaN, double.NaN, 3), result);
            Assert.Equal(double.NaN, Integrate.GaussHermite(_ => bad));
        }

        // The outer nodes are beyond the largest double.
        Assert.Equal(double.NaN, Integrate.GaussHermite(_ => 1, 0, double.MaxValue));
    }
}
