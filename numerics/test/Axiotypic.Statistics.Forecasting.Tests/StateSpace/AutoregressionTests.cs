// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using static Axiotypic.Statistics.Forecasting.StateSpace.FilterChecks;

namespace Axiotypic.Statistics.Forecasting.StateSpace;

// The autoregression check in docs/bayesian-compendium-plan.md. A stationary first-order autoregression sampled at equal
// steps has covariance v exp(−|i − j| / range) between steps i and j, the exponential covariance of a Gaussian process.
// The reference uses that formula for every pair of readings and has no recursion.
public sealed class AutoregressionTests
{
    private const int Count = 31;
    private const double Tolerance = 1e-10;

    private readonly record struct Component(double Variance, double Range)
    {
        internal double Factor => Math.Exp(-1 / Range);

        internal double ChangeVariance => Variance * (1 - Factor * Factor);

        internal double Covariance(int i, int j) => Variance * Math.Exp(-Math.Abs(i - j) / Range);
    }

    private static readonly Component s_slow = new(2, 6);
    private static readonly Component s_fast = new(0.5, 1.5);

    // Irregular values from −2 to 2. Any would do, because each comparison holds for all of them.
    private static double[] Innovations() => [.. Enumerable.Range(1, Count).Select(i => 2 * Math.Sin(i * i))];

    private static CholeskyFactorization Factor(int order, Func<int, int, double> covariance)
    {
        var values = new double[order * order];
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = covariance(i / order, i % order);
        }

        return CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>(values, [order, order]));
    }

    private static double[] GaussianProcessPath(double[] innovations)
    {
        var lower = Factor(Count, s_slow.Covariance).GetL();
        return [.. innovations.Select((_, i) => innovations.Take(i + 1).Select((z, j) => lower[i, j] * z).Sum())];
    }

    [Fact]
    public void TheSameInnovationsGiveTheSamePath()
    {
        var innovations = Innovations();
        var expected = GaussianProcessPath(innovations);
        var scale = Math.Sqrt(s_slow.ChangeVariance);
        var state = Start(Math.Sqrt(s_slow.Variance) * innovations[0], 0);
        for (var i = 0; i < Count; i++)
        {
            if (i > 0)
            {
                state = state.Predict(Transition(s_slow.Factor, 0, scale * innovations[i]));
            }

            Assert.Equal(expected[i], state.Mean[0], Tolerance);
            Assert.Equal(0, state.Covariance[0, 0]);
        }
    }

    [Fact]
    public void ExactReadingsRecoverTheInnovationsAndTheDensity()
    {
        var innovations = Innovations();
        var path = GaussianProcessPath(innovations);
        var move = Transition(s_slow.Factor, s_slow.ChangeVariance);
        var exact = Measurement(1, 0);
        var history = KalmanFilter.RunWithHistory(Start(0, s_slow.Variance), StartingTime.FirstPeriod,
            [.. path.Select(value => new FilterPeriod(move, exact, [value]))]);
        for (var i = 0; i < Count; i++)
        {
            Check([path[i]], [[0]], history[i], Tolerance);
            var deviation = Math.Sqrt(history[i].Prediction.Covariance[0, 0]);
            Assert.Equal(innovations[i], history[i].Residual[0] / deviation, Tolerance);

            // The innovations whiten the path, so their squares sum to the quadratic form of the joint density.
            var determinant = Factor(i + 1, s_slow.Covariance).LogDeterminant();
            var squares = innovations.Take(i + 1).Sum(z => z * z);
            Assert.Equal(-0.5 * ((i + 1) * Math.Log(2 * Math.PI) + determinant + squares), history[i].LogLikelihood,
                Tolerance);
        }
    }

    [Fact]
    public void AnAverageWithMissingReadingsMatchesTheGaussianProcess()
    {
        // The state holds two components. One reading is of their average and one is of the first alone, and the errors
        // are correlated. Some periods lack a reading and some lack both.
        double[][] design = [[0.5, 0.5], [1, 0]];
        double[][] error = [[0.3, 0.1], [0.1, 0.4]];
        Component[] components = [s_slow, s_fast];
        var move = Transition([[s_slow.Factor, 0], [0, s_fast.Factor]], [0, 0],
            [[s_slow.ChangeVariance, 0], [0, s_fast.ChangeVariance]]);
        var sensors = Measurement(design, [0, 0], error);

        var readings = Innovations().Select((value, i) => new[]
        {
            i % 5 == 2 || i % 7 == 3 ? double.NaN : value,
            i % 4 == 1 || i % 7 == 3 ? double.NaN : 1 - value,
        }).ToArray();
        Assert.Contains(readings, pair => pair.All(double.IsNaN));
        Assert.Contains(readings, pair => double.IsNaN(pair[0]) && !double.IsNaN(pair[1]));
        Assert.Contains(readings, pair => !double.IsNaN(pair[0]) && double.IsNaN(pair[1]));

        var history = KalmanFilter.RunWithHistory(
            Start([0, 0], [[s_slow.Variance, 0], [0, s_fast.Variance]]), StartingTime.FirstPeriod,
            [.. readings.Select(pair => new FilterPeriod(move, sensors, pair))]);

        var known = new List<(int Time, int Sensor)>();
        for (var time = 0; time < Count; time++)
        {
            known.AddRange(from sensor in Enumerable.Range(0, 2) where !double.IsNaN(readings[time][sensor]) select (time, sensor));
            var factor = Factor(known.Count, (i, j) =>
            {
                var (left, right) = (known[i], known[j]);
                var signal = components.Select((component, c) => design[left.Sensor][c] * design[right.Sensor][c]
                    * component.Covariance(left.Time, right.Time)).Sum();
                return signal + (left.Time == right.Time ? error[left.Sensor][right.Sensor] : 0);
            });

            double[] values = [.. known.Select(place => readings[place.Time][place.Sensor])];
            var weights = factor.Solve(values);
            double[][] cross =
            [
                .. components.Select((component, c) => known.Select(place =>
                    design[place.Sensor][c] * component.Covariance(place.Time, time)).ToArray()),
            ];
            var mean = cross.Select(row => Dot(row, weights)).ToArray();
            double[][] covariance =
            [
                .. cross.Select((row, i) => cross.Select((other, j) =>
                    (i == j ? components[i].Variance : 0) - Dot(factor.Solve(row), other)).ToArray()),
            ];

            Check(mean, covariance, history[time], Tolerance);
            Assert.Equal(-0.5 * (values.Length * Math.Log(2 * Math.PI) + factor.LogDeterminant() + Dot(values, weights)),
                history[time].LogLikelihood, Tolerance);
        }
    }

    private static double Dot(double[] left, double[] right) => left.Zip(right, (a, b) => a * b).Sum();
}
