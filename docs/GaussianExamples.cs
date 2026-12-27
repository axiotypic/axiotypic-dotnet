// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.Engineering;

// Small batch calculations for the examples in bayesian-compendium-plan.md.
internal static class GaussianExamples
{
    public static (double[] Mean, double[] Covariance, double LogDensity) TwoCoordinates()
    {
        // Complete the square. The observation adds 1 to the first diagonal of the prior precision.
        var precision = Factor([2.0 / 7 + 1, -1.0 / 7, -1.0 / 7, 4.0 / 7], 2);
        var mean = precision.Solve([5, 0]);
        var first = precision.Solve([1, 0]);
        var second = precision.Solve([0, 1]);
        // The observed coordinate has marginal distribution N(0, 5).
        return (mean, [first[0], second[0], first[1], second[1]], -0.5 * (Math.Log(10 * Math.PI) + 5));
    }

    public static (double[] Levels, double SquaredError, double[] Variances, double TotalVariance) ChangingLevel()
    {
        double[] observations = [10, 12, 11, 13];
        var levels = new double[observations.Length];
        var level = 10.0;
        var squaredError = 0.0;
        const double Gain = 0.5;
        for (var i = 0; i < observations.Length; i++)
        {
            var error = observations[i] - level;
            squaredError += error * error;
            level += Gain * error;
            levels[i] = level;
        }

        // Each future surprise enters its own month once and each later month with coefficient Gain.
        var variances = new double[3];
        var totalVariance = 0.0;
        for (var i = 0; i < variances.Length; i++)
        {
            variances[i] = 1 + i * Gain * Gain;
            var coefficient = 1 + (variances.Length - 1 - i) * Gain;
            totalVariance += coefficient * coefficient;
        }

        return (levels, squaredError, variances, totalVariance);
    }

    public static double FirstModelProbability()
    {
        // Equal odds. Integrating the two normal priors adds their variances to the measurement variance.
        var first = Math.Exp(-0.5 * 4 / (9 + 1)) / Math.Sqrt(9 + 1);
        var second = 1 / Math.Sqrt(9 + 16);
        return first / (first + second);
    }

    public static IEnumerable<(int[] Cells, double MeanVariance)> SensorChoices()
    {
        const int CellCount = 49;
        const int Steps = 8;
        var sites = new int[Steps];
        var variance = new double[Steps + 1];
        variance[0] = 80;
        for (var time = 1; time <= Steps; time++)
        {
            variance[time] = 0.81 * variance[time - 1] + 20;
            var scores = new double[CellCount];
            for (var candidate = 0; candidate < CellCount; candidate++)
            {
                sites[time - 1] = candidate;
                scores[candidate] = Score(time);
            }

            var best = scores.Min();
            var cells = Enumerable.Range(0, CellCount).Where(i => scores[i] - best <= 1e-10).ToArray();
            sites[time - 1] = cells[0];
            yield return (cells.Select(i => i + 1).ToArray(), best);
        }

        // Rebuild the joint covariance of all measurements for every candidate. No filter state is reused.
        double Score(int time)
        {
            var observations = new double[time * time];
            for (var i = 0; i < time; i++)
            {
                for (var j = 0; j < time; j++)
                {
                    observations[i * time + j] = Covariance(sites[i], i + 1, sites[j], j + 1) + (i == j ? 10 : 0);
                }
            }

            var factor = Factor(observations, time);
            var cross = new double[time];
            var weights = new double[time];
            var reduction = 0.0;
            for (var cell = 0; cell < CellCount; cell++)
            {
                for (var j = 0; j < time; j++)
                {
                    cross[j] = Covariance(cell, time, sites[j], j + 1);
                }

                factor.Solve(cross, weights);
                for (var j = 0; j < time; j++)
                {
                    reduction += cross[j] * weights[j];
                }
            }

            return variance[time] - reduction / CellCount;
        }

        double Covariance(int left, int t, int right, int s)
        {
            var row = left / 7 - right / 7;
            var column = left % 7 - right % 7;
            var distance = Math.Sqrt(row * row + column * column);
            return variance[Math.Min(t, s)] * Math.Pow(0.9, Math.Abs(t - s)) * Math.Pow(0.75, distance);
        }
    }

    private static CholeskyFactorization Factor(double[] values, int order) =>
        CholeskyFactorization.Create<double>(new ReadOnlyTensorSpan<double>(values, [order, order]));
}
