// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using static Axiotypic.Statistics.Forecasting.StateSpace.FilterChecks;

namespace Axiotypic.Statistics.Forecasting.StateSpace;

// The "Correlated errors" check in docs/bayesian-compendium-plan.md, as a single period. The state has mean 1 and
// variance 1. Two readings of it have known offsets 1 and -1 and correlated errors.
public sealed class CorrelatedReadingsTests
{
    private const double Tolerance = 1e-12;
    private static readonly StateMeasurement s_pair =
        Measurement([[1], [1]], [1, -1], [[4, 1], [1, 3]]);

    private static FilterUpdate Observe(params double[] readings) =>
        KalmanFilter.Run(Start(1, 1), StartingTime.FirstPeriod, [new FilterPeriod(null, s_pair, readings)]);

    [Fact]
    public void BothReadingsMatchTheHandCalculation()
    {
        var update = Observe(3, -1);
        Assert.Equal<double>([1, -1], update.Residual);
        Check([15.0 / 16], [[11.0 / 16]], update, Tolerance);
        Assert.Equal(-3.630421427529236, update.LogDensity, Tolerance);
        Assert.Equal(update.LogDensity, update.LogLikelihood);

        // Without the correlation the variance would be 12/19.
        Assert.True(Math.Abs(update.Covariance[0, 0] - 12.0 / 19) > 0.01);
    }

    [Fact]
    public void WhitenedReadingsMatchAfterTheChangeOfUnits()
    {
        // The error covariance is LLᵀ with L = [[2, 0], [1/2, √11/2]]. Solve with L by hand. Errors are then independent
        // with variance 1, so the readings can be used one at a time.
        var root = Math.Sqrt(11);
        double[] Whiten(double first, double second) => [first / 2, (2 * second - first / 2) / root];

        var y = Whiten(3, -1);
        var offset = Whiten(1, -1);
        var design = Whiten(1, 1);
        FilterState state = Start(1, 1);
        for (var i = 0; i < 2; i++)
        {
            state = state.Observe(Measurement([[design[i]]], [offset[i]], [[1]]), [y[i]]);
        }

        var update = Observe(3, -1);
        Check([update.Mean[0]], [[update.Covariance[0, 0]]], state, Tolerance);
        Assert.Equal(-2.431473791130051, state.LogLikelihood, Tolerance);

        // Whitening changes the units of the readings. Subtract the log determinant of L to change back.
        Assert.Equal(update.LogLikelihood, state.LogLikelihood - Math.Log(2) - Math.Log(root / 2), Tolerance);
    }

    [Fact]
    public void AMissingReadingLeavesTheOtherAsAScalarUpdate()
    {
        // With one reading of residual v and predicted variance S, the state moves by v/S and keeps variance 1 − 1/S.
        CheckScalar(Observe(3, double.NaN), present: 0, residual: 1, variance: 1 + 4, error: 4);
        CheckScalar(Observe(double.NaN, -1), present: 1, residual: -1, variance: 1 + 3, error: 3);

        static void CheckScalar(FilterUpdate update, int present, double residual, double variance, double error)
        {
            Assert.Equal(residual, update.Residual[present]);
            Assert.True(double.IsNaN(update.Residual[1 - present]));
            Check([1 + residual / variance], [[1 - 1 / variance]], update, Tolerance);
            Assert.Equal(-0.5 * (Math.Log(2 * Math.PI * variance) + 1 / variance), update.LogDensity, Tolerance);

            var scalar = Start(1, 1).Observe(Measurement(1, error), [1 + residual]);
            Check([scalar.Mean[0]], [[scalar.Covariance[0, 0]]], update, 0);
            Assert.Equal(scalar.LogDensity, update.LogDensity);
        }
    }

    [Fact]
    public void AMissingPeriodAddsNothing()
    {
        var update = Observe(double.NaN, double.NaN);
        Check([1], [[1]], update, 0);
        Assert.Equal(0, update.LogDensity);
        Assert.Equal(0, update.LogLikelihood);
        Assert.Equal(2, update.Residual.Length);
        Assert.All(update.Residual.ToArray(), value => Assert.True(double.IsNaN(value)));
    }

    [Fact]
    public void GroupsWithIndependentErrorsCanBeUsedInTurn()
    {
        var start = Start([1, 2], [[3, 1], [1, 2]]);
        var block = start.Observe(Measurement([[1, 1], [1, -1]], [2, -1], [[2, 0], [0, 4]]), [7, 3]);
        var first = start.Observe(Measurement([[1, 1]], [2], [[2]]), [7]);
        var second = first.Observe(Measurement([[1, -1]], [-1], [[4]]), [3]);

        // The predicted covariance of the readings has determinant 62. Solving the two normal equations gives the mean.
        Check([92.0 / 31, 54.0 / 31], [[27.0 / 31, -1.0 / 31], [-1.0 / 31, 23.0 / 31]], block, Tolerance);
        Check([92.0 / 31, 54.0 / 31], [[27.0 / 31, -1.0 / 31], [-1.0 / 31, 23.0 / 31]], second, Tolerance);
        Assert.Equal(-Math.Log(2 * Math.PI) - 0.5 * (Math.Log(62) + 233.0 / 62), block.LogLikelihood, Tolerance);
        Assert.Equal(block.LogLikelihood, second.LogLikelihood, Tolerance);

        // A chain of updates must not keep every earlier one in memory.
        Assert.Equal(typeof(FilterState), second.Prediction.GetType());
        Assert.Equal<double>(first.Mean, second.Prediction.Mean);
        Assert.Equal(first.LogLikelihood, second.Prediction.LogLikelihood);
    }
}
