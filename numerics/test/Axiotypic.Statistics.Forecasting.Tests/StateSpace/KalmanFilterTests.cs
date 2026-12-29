// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using static Axiotypic.Statistics.Forecasting.StateSpace.FilterChecks;

namespace Axiotypic.Statistics.Forecasting.StateSpace;

public sealed class KalmanFilterTests
{
    // Absolute limits for the small examples in docs/bayesian-compendium-plan.md.
    private const double Tolerance = 1e-12;
    private const double NaN = double.NaN;

    private sealed record Move(double[][] Matrix, double[] Offset, double[][] Covariance);

    private sealed record Reading(double[][] Design, double[] Offset, double[][] Covariance, double[] Values);

    private static readonly double[] s_mean = [1, -0.5];
    private static readonly double[][] s_covariance = [[2, 0.5], [0.5, 1]];

    // Every setting differs between periods. The number of readings does too, and errors in one period are correlated.
    // Period 2 lacks a reading, period 3 lacks both, period 4 has no measurement, and period 6 lacks its middle reading.
    private static readonly (Move Move, Reading? Reading)[] s_history =
    [
        (new([[0.9, 0.2], [-0.1, 0.8]], [0.3, -0.2], [[0.4, 0.1], [0.1, 0.3]]),
            new([[1, 0], [0.5, 0.5]], [0.1, -0.3], [[0.5, 0.2], [0.2, 0.7]], [1.4, 0.2])),
        (new([[1, 0.5], [0, 1]], [0, 0.25], [[0.2, 0], [0, 0]]),
            new([[0, 1], [1, -1]], [0, 0.5], [[0.3, -0.1], [-0.1, 0.6]], [NaN, 2.5])),
        (new([[0.7, 0], [0.3, 0.6]], [-0.4, 0], [[0.1, 0.05], [0.05, 0.2]]),
            new([[1, 1], [2, 0]], [0, 0], [[1, 0], [0, 1]], [NaN, NaN])),
        (new([[0, 1], [1, 0]], [0.1, 0.1], [[0.3, 0.3], [0.3, 0.3]]), null),
        (new([[1.1, -0.2], [0.2, 0.9]], [0, 0], [[0, 0], [0, 0]]),
            new([[0.5, 0.5]], [1], [[0.25]], [0.8])),
        (new([[0.8, 0.1], [0.1, 0.8]], [0.2, -0.1], [[0.5, -0.2], [-0.2, 0.4]]),
            new([[1, 0], [0, 1], [1, 1]], [0, 0.2, -0.2],
                [[0.6, 0.1, 0.2], [0.1, 0.5, 0.1], [0.2, 0.1, 0.9]], [-0.7, NaN, 1.9])),
    ];

    private static FilterPeriod[] Periods() =>
    [
        .. s_history.Select(period =>
        {
            var transition = Transition(period.Move.Matrix, period.Move.Offset, period.Move.Covariance);
            return period.Reading is not { } reading
                ? new FilterPeriod(transition)
                : new FilterPeriod(transition, Measurement(reading.Design, reading.Offset, reading.Covariance), reading.Values);
        }),
    ];

    [Theory]
    [InlineData(StartingTime.FirstPeriod)]
    [InlineData(StartingTime.PeriodBefore)]
    public void EveryPrefixMatchesOneJointSolve(StartingTime startingTime)
    {
        var history = KalmanFilter.RunWithHistory(Start(s_mean, s_covariance), startingTime, Periods());
        Assert.Equal(s_history.Length, history.Count);

        // Two entries for the start and for each move, and at most three for the readings of a period.
        var stacked = new StackedHistory(s_mean, s_covariance, size: 5 * s_history.Length + 2);
        var before = 0.0;
        for (var i = 0; i < history.Count; i++)
        {
            var (move, reading) = s_history[i];
            if (i > 0 || startingTime == StartingTime.PeriodBefore)
            {
                stacked.Move(move.Matrix, move.Offset, move.Covariance);
            }

            var (mean, covariance, _) = stacked.Solve();
            var prediction = history[i].Prediction;
            Check(mean, covariance, prediction, Tolerance);
            Assert.Equal(before, prediction.LogLikelihood);

            if (reading is not null)
            {
                stacked.Read(reading.Design, reading.Offset, reading.Covariance, reading.Values);
            }

            (mean, covariance, var logDensity) = stacked.Solve();
            Check(mean, covariance, history[i], Tolerance);
            Assert.Equal(logDensity, history[i].LogLikelihood, Tolerance);
            Assert.Equal(logDensity - before, history[i].LogDensity, Tolerance);

            Assert.Equal(reading?.Values.Length ?? 0, history[i].Residual.Length);
            for (var j = 0; j < history[i].Residual.Length; j++)
            {
                var predicted = reading!.Offset[j] + reading.Design[j][0] * prediction.Mean[0]
                    + reading.Design[j][1] * prediction.Mean[1];
                Assert.Equal(reading.Values[j] - predicted, history[i].Residual[j], Tolerance);
            }

            before = history[i].LogLikelihood;
        }
    }

    [Fact]
    public void TheTwoStartingTimesDiffer()
    {
        var start = Start(s_mean, s_covariance);
        var first = KalmanFilter.Run(start, StartingTime.FirstPeriod, Periods());
        var before = KalmanFilter.Run(start, StartingTime.PeriodBefore, Periods());
        Assert.True(Math.Abs(first.LogLikelihood - before.LogLikelihood) > 0.01);

        // Moving the start by hand is the same as declaring that it is one period early.
        CheckSame(before, KalmanFilter.Run(start.Predict(Periods()[0].Transition!), StartingTime.FirstPeriod, Periods()));
    }

    [Theory]
    [InlineData(StartingTime.FirstPeriod)]
    [InlineData(StartingTime.PeriodBefore)]
    public void SeparateStepsAndTheLastResultMatchTheHistory(StartingTime startingTime)
    {
        var periods = Periods();
        var history = KalmanFilter.RunWithHistory(Start(s_mean, s_covariance), startingTime, periods);
        CheckSame(history[^1], KalmanFilter.Run(Start(s_mean, s_covariance), startingTime, periods));

        var state = Start(s_mean, s_covariance);
        for (var i = 0; i < periods.Length; i++)
        {
            if (i > 0 || startingTime == StartingTime.PeriodBefore)
            {
                state = state.Predict(periods[i].Transition!);
            }

            if (periods[i].Measurement is { } measurement)
            {
                var update = state.Observe(measurement, periods[i].Observation);
                CheckSame(history[i], update);
                state = update;
            }
        }
    }

    [Fact]
    public void AChangeToAPeriodLeavesEveryEarlierResultUnchanged()
    {
        var periods = Periods();
        var start = Start(s_mean, s_covariance);
        var before = KalmanFilter.RunWithHistory(start, StartingTime.PeriodBefore, periods);
        for (var changed = 0; changed < periods.Length; changed++)
        {
            var others = Periods();
            others[changed] = new FilterPeriod(periods[changed].Transition, Measurement([[1, 0]], [0],
                [[1]]), [1000]);
            var after = KalmanFilter.RunWithHistory(start, StartingTime.PeriodBefore, others);
            for (var i = 0; i < changed; i++)
            {
                CheckSame(before[i], after[i]);
            }

            for (var i = changed; i < periods.Length; i++)
            {
                Assert.True(Math.Abs(after[i].Mean[0] - before[i].Mean[0]) > 1);
            }
        }
    }

    [Fact]
    public void AFilterCanContinueWhenMorePeriodsArrive()
    {
        var periods = Periods();
        var start = Start(s_mean, s_covariance);
        var whole = KalmanFilter.RunWithHistory(start, StartingTime.FirstPeriod, periods);
        for (var split = 1; split < periods.Length; split++)
        {
            var first = KalmanFilter.Run(start, StartingTime.FirstPeriod, periods[..split]);
            CheckSame(whole[^1], KalmanFilter.Run(first, StartingTime.PeriodBefore, periods[split..]));
        }
    }

    [Fact]
    public void AStateThatDoesNotMoveGivesTheRegressionOnAllReadings()
    {
        // The line through three points in docs/bayesian-compendium-plan.md. The posterior precision is
        // [[1.0001, 20], [20, 1400/3 + 0.0001]], so each result is a fraction of this divisor.
        const double Divisor = 20_014_030_003;
        const double Intercept = 79_000_255_600 / Divisor;
        const double Slope = 4_575_569_000 / Divisor;
        double[] x = [10, 20, 30];
        double[] y = [6.09, 8.81, 10.66];
        var still = Transition([[1, 0], [0, 1]], [0, 0], [[0, 0], [0, 0]]);
        var start = Start([0, 0], [[10_000.0, 0], [0, 10_000]]);
        var line = KalmanFilter.Run(start, StartingTime.FirstPeriod,
            [.. x.Select((value, i) => new FilterPeriod(still, Measurement([[1, value]], [0], [[3]]), [y[i]]))]);
        Assert.Equal(3.947243788, line.Mean[0], 1e-8);
        Assert.Equal(0.2286180744, line.Mean[1], 1e-8);

        // Each step rounds, starting from variances of 10,000.
        const double Rounding = 1e-10;
        Check([Intercept, Slope], [
            [140_000_030_000 / Divisor, -6_000_000_000 / Divisor],
            [-6_000_000_000 / Divisor, 300_030_000 / Divisor],
        ], line, Rounding);

        // The readings have a covariance with determinant 9 × Divisor.
        var squares = x.Zip(y, (a, b) => Math.Pow(b - Intercept - Slope * a, 2)).Sum() / 3
            + (Intercept * Intercept + Slope * Slope) / 10_000;
        Assert.Equal(-0.5 * (3 * Math.Log(2 * Math.PI) + Math.Log(9 * Divisor) + squares), line.LogLikelihood, Rounding);
    }

    [Fact]
    public void ASingleNumberMatchesTheChangingLevel()
    {
        double[] readings = [NaN, 10, 12, NaN, NaN, 11, 13, NaN];
        var move = Transition(1, 0.5);
        var sensor = Measurement(1, 1);
        var history = KalmanFilter.RunWithHistory(Start(10, 2), StartingTime.FirstPeriod,
            [.. readings.Select(reading => new FilterPeriod(move, sensor, [reading]))]);
        for (var i = 0; i < readings.Length; i++)
        {
            var level = Assert.IsType<LocalLevelModel>(Forecasters.LocalLevel(0.5, 1, 10, 2).Fit(readings.AsSpan(0, i + 1)));
            Check([level.Level], [[level.Variance]], history[i], Tolerance);
            Assert.Equal(level.LogLikelihood, history[i].LogLikelihood, Tolerance);
        }
    }
}
