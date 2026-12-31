// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.Conditioning;
using static Axiotypic.Statistics.Forecasting.StateSpace.FilterChecks;

namespace Axiotypic.Statistics.Forecasting.StateSpace;

public sealed class FilterFailureTests
{
    private static readonly StateTransition s_still = Transition(1, 0);
    private static readonly StateMeasurement s_exact = Measurement(1, 0);

    private static void CheckFailed(FilterState state, GaussianConditioningStatus status)
    {
        Assert.False(state.Succeeded);
        Assert.Equal(status, state.Status);
        Assert.Throws<InvalidOperationException>(() => state.Mean.Length);
        Assert.Throws<InvalidOperationException>(() => state.Covariance.Rank);
        Assert.Throws<InvalidOperationException>(() => state.LogLikelihood);
        Assert.Throws<InvalidOperationException>(() => state.Predict(s_still));
        Assert.Throws<InvalidOperationException>(() => state.Observe(s_exact, [1]));
        Assert.Throws<InvalidOperationException>(() =>
            KalmanFilter.Run(state, StartingTime.FirstPeriod, [new FilterPeriod(s_still)]));
        if (state is FilterUpdate update)
        {
            Assert.Throws<InvalidOperationException>(() => update.Residual.Length);
            Assert.Throws<InvalidOperationException>(() => update.LogDensity);
        }
    }

    [Fact]
    public void ASecondExactReadingOfAStateThatDoesNotMoveIsSingular()
    {
        FilterPeriod[] periods =
        [
            new(null, s_exact, [2]), new(s_still, s_exact, [double.NaN]), new(s_still, s_exact, [2]), new(s_still),
        ];
        var history = KalmanFilter.RunWithHistory(Start(0, 1), StartingTime.FirstPeriod, periods);

        // The list ends with the period that failed. The results before it stay available.
        Assert.Equal(3, history.Count);
        Check([2], [[0]], history[1], 0);
        CheckFailed(history[2], GaussianConditioningStatus.SingularInnovation);
        Check([2], [[0]], history[2].Prediction, 0);
        CheckFailed(KalmanFilter.Run(Start(0, 1), StartingTime.FirstPeriod, periods),
            GaussianConditioningStatus.SingularInnovation);
    }

    [Theory]
    [InlineData(1e200, 0, 1)] // The variance is 1e400.
    [InlineData(1e200, 1e200, 0)] // The mean is 1e400.
    public void APredictionThatDoesNotFitFails(double factor, double mean, double variance)
    {
        var start = Start(mean, variance);
        CheckFailed(start.Predict(Transition(factor, 0)), GaussianConditioningStatus.LossOfPrecision);

        var history = KalmanFilter.RunWithHistory(start, StartingTime.FirstPeriod,
            [new(null), new(Transition(factor, 0), s_exact, [1]), new(s_still)]);
        Assert.Equal(2, history.Count);
        CheckFailed(history[1], GaussianConditioningStatus.LossOfPrecision);
        CheckFailed(history[1].Prediction, GaussianConditioningStatus.LossOfPrecision);
    }

    [Fact]
    public void ALogLikelihoodThatDoesNotFitFails()
    {
        // Each reading is 1.8e154 standard deviations out, so each log density is about −1.6e308.
        var known = Start(0, 0);
        var sensor = Measurement(1, 1);
        var first = known.Observe(sensor, [1.8e154]);
        Assert.InRange(first.LogDensity, -1.63e308, -1.61e308);
        CheckFailed(first.Observe(sensor, [1.8e154]), GaussianConditioningStatus.LossOfPrecision);
    }

    [Fact]
    public void AnErrorCovarianceAtTheLimitOfRoundingCanFailWithoutOneReading()
    {
        // The bound on a negative eigenvalue grows with the number of readings. The first two errors have a correlation
        // just above one, within the bound for three readings and outside the bound for two.
        var correlation = 1 + 300 * Math.ScaleB(1, -53);
        var sensor = Measurement([[1, 0, 0], [0, 1, 0], [0, 0, 1]], [0, 0, 0],
            [[1, correlation, 0], [correlation, 1, 0], [0, 0, 1]]);
        var start = Start([0, 0, 0], [[1e6, 0, 0], [0, 1e6, 0], [0, 0, 1e6]]);
        Assert.True(start.Observe(sensor, [1, 2, 3]).Succeeded);
        var update = start.Observe(sensor, [1, 2, double.NaN]);
        Assert.Equal(GaussianConditioningStatus.InvalidCovariance, update.Status);
        Assert.Throws<InvalidOperationException>(() => update.LogDensity);
    }

    [Fact]
    public void LargeCoefficientsThatCancelLeaveAPossibleCovariance()
    {
        // Every entry of the state is the same standard normal variable z, so the first entry of the next state is
        // (1e16 + 6) z + z/3 − 1e16 z = (6 + 1/3) z. Rounding FP, or rounding each term of (FP)Fᵀ, changes its variance.
        const double Third = 1.0 / 3;
        const double Kept = 6 + Third;
        var start = Start([1, 1, 1], [[1, 1, 1], [1, 1, 1], [1, 1, 1]]);
        var next = start.Predict(Transition([[1e16 + 6, Third, -1e16], [0, 1, 0], [0, 0, 1]], [0, 0, 0],
            [[0, 0, 0], [0, 0, 0], [0, 0, 0]]));
        Check([Kept, 1, 1], [[361.0 / 9, Kept, Kept], [Kept, 1, 1], [Kept, 1, 1]], next, 0);
    }

    [Fact]
    public void LaterChangesToTheInputsHaveNoEffect()
    {
        double[][] one = [[1]];
        double[] zero = [0];
        double[] reading = [3];
        var state = Start(zero, one);
        var move = Transition(one, zero, one);
        var sensor = Measurement(one, zero, one);
        var period = new FilterPeriod(move, sensor, reading);
        one[0][0] = 5;
        zero[0] = 7;
        reading[0] = 9;

        // The prediction has variance 2 and the reading has variance 1.
        Check([2], [[2.0 / 3]], KalmanFilter.Run(state, StartingTime.PeriodBefore, [period]), 1e-15);
        Assert.Equal((1.0, 0.0, 1.0), (move.Matrix[0, 0], move.Offset[0], move.ProcessCovariance[0, 0]));
        Assert.Equal((1.0, 0.0, 1.0), (sensor.Design[0, 0], sensor.Offset[0], sensor.ErrorCovariance[0, 0]));
        Assert.Equal((1, 1, 1), (move.StateLength, sensor.StateLength, sensor.ObservationLength));
        Assert.Equal(3, period.Observation[0]);
    }

    [Fact]
    public void ACovarianceMustBePossible()
    {
        double[][][] impossible =
        [
            [[1, 2], [2, 1]], [[1, 0.5], [0.4, 1]], [[-1, 0], [0, 1]],
            [[1, 0], [0, double.NaN]], [[double.PositiveInfinity, 0], [0, 1]],
            [[1]], [[1, 0]], [],
        ];
        double[][] identity = [[1, 0], [0, 1]];
        foreach (var matrix in impossible)
        {
            Throws("covariance", () => Start([0, 0], matrix));
            Throws("processCovariance", () => Transition(identity, [0, 0], matrix));
            Throws("errorCovariance", () => Measurement(identity, [0, 0], matrix));
        }
    }

    [Fact]
    public void AStateMatrixMustFitInAnArray()
    {
        // The views repeat one entry. Neither the state nor the readings can have a covariance of this size.
        const int Order = 65_536;
        double[] one = [1];
        var zeros = new double[Order];

        Throws("covariance", () => FilterState.Create(zeros, new(one, [Order, Order], [0, 0])));
        Throws("matrix", () => new StateTransition(new(one, [Order, Order], [0, 0]), zeros, default));
        Throws("design", () => new StateMeasurement(new(one, [1, Order], [0, 0]), [0], new(one, [1, 1])));
        Throws("design", () => new StateMeasurement(new(one, [Order, 1], [0, 0]), zeros, new(one, [Order, Order], [0, 0])));
    }

    [Fact]
    public void EveryOtherInputIsChecked()
    {
        double[][] one = [[1]];
        double[][] identity = [[1, 0], [0, 1]];
        Throws("mean", () => Start([], []));
        Throws("mean", () => Start([double.NaN], one));
        Throws("matrix", () => Transition([[1, 0]], [0], one));
        Throws("matrix", () => Transition([[double.PositiveInfinity]], [0], one));
        Throws("offset", () => Transition(one, [0, 0], one));
        Throws("offset", () => Transition(one, [double.NaN], one));
        Throws("design", () => Measurement([[]], [0], one));
        Throws("design", () => Measurement([[double.NaN]], [0], one));
        Throws("offset", () => Measurement(one, [], one));

        var state = Start(0, 1);
        var wide = Measurement([[1, 0]], [0], one);
        Throws("transition", () => state.Predict(Transition(identity, [0, 0], identity)));
        Throws("measurement", () => state.Observe(wide, [1]));
        Throws("observation", () => state.Observe(s_exact, [1, 2]));
        Throws("observation", () => state.Observe(s_exact, [double.NegativeInfinity]));
        Throws("transition", () => state.Predict(null!));
        Throws("measurement", () => state.Observe(null!, [1]));

        Throws("measurement", () => new FilterPeriod(s_still, wide, [1]));
        Throws("measurement", () => new FilterPeriod(s_still, null!, [1]));
        Throws("observation", () => new FilterPeriod(s_still, s_exact, []));
        Throws("observation", () => new FilterPeriod(s_still, s_exact, [double.PositiveInfinity]));

        FilterPeriod[] good = [new(null, s_exact, [1])];
        Throws("start", () => KalmanFilter.Run(null!, StartingTime.FirstPeriod, good));
        Throws("startingTime", () => KalmanFilter.Run(state, (StartingTime)2, good));
        Throws("periods", () => KalmanFilter.Run(state, StartingTime.FirstPeriod, null!));
        Throws("periods", () => KalmanFilter.Run(state, StartingTime.FirstPeriod, []));
        Throws("periods", () => KalmanFilter.RunWithHistory(state, StartingTime.FirstPeriod, [null!]));

        // Only a filter that starts in the first period can do without its transition.
        Throws("periods", () => KalmanFilter.Run(state, StartingTime.PeriodBefore, good));
        Throws("periods", () => KalmanFilter.Run(state, StartingTime.FirstPeriod, [.. good, .. good]));
        Throws("periods", () => KalmanFilter.Run(state, StartingTime.FirstPeriod, [.. good, new(null)]));
        Throws("periods", () => KalmanFilter.Run(state, StartingTime.FirstPeriod, [new(null, wide, [1])]));
        Throws("periods", () => KalmanFilter.Run(state, StartingTime.PeriodBefore, [new(Transition(identity, [0, 0], identity))]));
    }

    private static void Throws(string parameter, Func<object> action) =>
        Assert.Equal(parameter, Assert.ThrowsAny<ArgumentException>(action).ParamName);
}
