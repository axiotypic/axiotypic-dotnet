// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.MachineLearning.Explainability;
using Axiotypic.Statistics;

namespace Axiotypic.MachineLearning.Bayesian;

/// <summary>A weighted posterior mean and a central credible interval for one quantity.</summary>
/// <remarks>
/// Both endpoints use the inverse weighted empirical cumulative distribution. The quantile at probability p
/// is the first sorted value whose cumulative weight reaches p. There is no interpolation between draws.
/// </remarks>
public sealed class PosteriorShapSummary
{
    private PosteriorShapSummary(double mean, double level, double lower, double upper, double probabilityPositive)
    {
        Mean = mean;
        Level = level;
        Lower = lower;
        Upper = upper;
        ProbabilityPositive = probabilityPositive;
    }

    /// <summary>The mean over joint draws, using their normalized weights.</summary>
    public double Mean { get; }

    /// <summary>The requested central probability, such as 0.95. A discrete interval can cover more mass.</summary>
    public double Level { get; }

    /// <summary>The inverse cumulative distribution rule, applied with normalized draw weights.</summary>
    public QuantileMethod QuantileMethod { get; } = QuantileMethod.InvertedCdf;

    /// <summary>The weighted empirical quantile at (1 − level) / 2.</summary>
    public double Lower { get; }

    /// <summary>The weighted empirical quantile at (1 + level) / 2.</summary>
    public double Upper { get; }

    /// <summary>The fraction of posterior weight on values strictly greater than zero.</summary>
    public double ProbabilityPositive { get; }

    internal static PosteriorShapSummary Calculate(double[] values, int first, int stride, double[] weights, double level)
    {
        if (level is not (> 0 and < 1))
        {
            throw new ArgumentOutOfRangeException(nameof(level), "The credible level must lie strictly between zero and one.");
        }

        // Work on copies so sorting one input never changes the pairing of other inputs or queries.
        var sorted = new double[weights.Length];
        var mass = new double[weights.Length];
        var count = 0;
        var total = new CompensatedTotal();
        var positive = new CompensatedTotal();
        for (var i = 0; i < weights.Length; i++)
        {
            if (weights[i] > 0)
            {
                var value = values[first + i * stride];
                sorted[count] = value;
                mass[count++] = weights[i];
                total.Add(weights[i]);
                if (value > 0)
                {
                    positive.Add(weights[i]);
                }
            }
        }

        var weight = total.DivideBy(1);
        var probabilityPositive = positive.DivideBy(1) / weight;
        Array.Sort(sorted, mass, 0, count);
        if (sorted[0] == sorted[count - 1])
        {
            return new PosteriorShapSummary(sorted[0], level, sorted[0], sorted[0], probabilityPositive);
        }

        // A power of two preserves the gap between adjacent values when opposing draws cancel.
        // Scale tiny draws up before weighting. Halving the largest doubles leaves room for
        // the normalized weights to add up to slightly more than one.
        var largest = Math.Max(Math.Abs(sorted[0]), Math.Abs(sorted[count - 1]));
        var scale = largest > double.MaxValue / 2 ? 2 : Math.ScaleB(1, Math.Min(0, Math.ILogB(largest)));
        var sum = new CompensatedTotal();
        for (var i = 0; i < count; i++)
        {
            var value = sorted[i] / scale;
            var product = mass[i] * value;
            sum.Add(product);
            sum.Add(Math.FusedMultiplyAdd(mass[i], value, -product));
        }

        var mean = Math.Clamp(scale * (sum.DivideBy(1) / weight), sorted[0], sorted[count - 1]);
        var lower = Quantile(sorted, mass, count, weight * ((1 - level) / 2));
        var upper = Quantile(sorted, mass, count, weight * ((1 + level) / 2));
        return new PosteriorShapSummary(mean, level, lower, upper, probabilityPositive);
    }

    private static double Quantile(double[] sorted, double[] mass, int count, double target)
    {
        var cumulative = new CompensatedTotal();
        for (var i = 0; i < count - 1; i++)
        {
            cumulative.Add(mass[i]);
            // As in Bayesian's weighted summaries, allow one unit in the last place for rounded weights.
            if (Math.BitIncrement(cumulative.DivideBy(1)) >= target)
            {
                return sorted[i];
            }
        }

        return sorted[count - 1];
    }
}
