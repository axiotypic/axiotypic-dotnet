// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;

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

    public static (double Subtraction, double Joseph, double Precision) LargePrior()
    {
        const double Prior = 1e16;
        const double Noise = 1;
        var gain = Prior / (Prior + Noise);
        var remaining = 1 - gain;
        return (Prior - gain * Prior, remaining * remaining * Prior + gain * gain * Noise, 1 / (1 / Prior + 1 / Noise));
    }

    public static (double Mean, double Variance, double LogDensity) CorrelatedPair(double first, double second)
    {
        // Mean 1, variance 1, design [1, 1]ᵀ and offsets [1, -1]ᵀ. Include both error covariances.
        double[] residual = [first - 2, second];
        var factor = Factor([5, 2, 2, 4], 2);
        var weights = factor.Solve(residual);
        var gain = factor.Solve([1, 1]);
        var square = residual[0] * weights[0] + residual[1] * weights[1];
        var logDensity = -0.5 * (2 * Math.Log(2 * Math.PI) + factor.LogDeterminant() + square);
        return (1 + weights[0] + weights[1], 1 - gain[0] - gain[1], logDensity);
    }

    public static (double Mean, double Variance, double LogDensity, double LogJacobian) WhitenedPair()
    {
        // Solve L z = input for the Cholesky factor of [[4, 1], [1, 3]].
        static double[] Whiten(double first, double second) => [first / 2, (2 * second - first / 2) / Math.Sqrt(11)];

        var y = Whiten(3, -1);
        var offset = Whiten(1, -1);
        var design = Whiten(1, 1);
        var precision = 1.0;
        var information = 1.0;
        var logDensity = 0.0;
        for (var i = 0; i < 2; i++)
        {
            var value = y[i] - offset[i];
            var residual = value - design[i] * information / precision;
            var variance = 1 + design[i] * design[i] / precision;
            logDensity -= 0.5 * (Math.Log(2 * Math.PI * variance) + residual * residual / variance);
            precision += design[i] * design[i];
            information += design[i] * value;
        }

        return (information / precision, 1 / precision, logDensity, -Math.Log(2) - Math.Log(Math.Sqrt(11) / 2));
    }

    public static (double Mean, double Variance) UncertainTrend(double query)
    {
        // Section 15.3. Integrate the two independent coefficient priors into every block.
        static double Kernel(double x, double z) => 10000 * (1 + x * z) + 3 * Math.Exp(-Math.Abs(x - z) / 10);

        double[] x = [10, 20, 30];
        double[] y = [6.09, 8.81, 10.66];
        var training = x.SelectMany(left => x.Select(right => Kernel(left, right))).ToArray();
        var cross = x.Select(site => Kernel(site, query)).ToArray();
        var weights = Factor(training, 3).Solve(cross);
        return (Dot(weights, y), Kernel(query, query) - Dot(weights, cross));
    }

    public static (double Mean, double Variance) FourthSite()
    {
        // Section 16.9. Distances between the three observed sites are 5, 4 and 3.
        static double Kernel(double distance) => 1.47 * Math.Exp(-distance / 1.9115);

        var factor = Factor([
            Kernel(0), Kernel(5), Kernel(4),
            Kernel(5), Kernel(0), Kernel(3),
            Kernel(4), Kernel(3), Kernel(0),
        ], 3);
        double[] cross = [Kernel(3), Kernel(4), Kernel(5)];
        var weights = factor.Solve(cross);
        return (2 + Dot(weights, [0.7 - 2, 3.1 - 2, 2.2 - 2]), Kernel(0) - Dot(weights, cross));
    }

    private static double Dot(double[] left, double[] right) => left.Zip(right, (a, b) => a * b).Sum();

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

    public static IEnumerable<(int[] Cells, double MeanVariance, double[] Scores)> SensorChoices()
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
            yield return (cells.Select(i => i + 1).ToArray(), best, scores);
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
