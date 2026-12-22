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
}
