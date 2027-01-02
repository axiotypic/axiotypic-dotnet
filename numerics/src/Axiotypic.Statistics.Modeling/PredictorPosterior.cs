// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Modeling;

/// <summary>The draws of a <see cref="RegressionPredictor"/>, one chain after another. Nothing changes them.</summary>
internal sealed record PredictorPosterior
{
    public required int DrawCount { get; init; }

    /// <summary>Gets whether each number takes 8 bytes instead of 4. The weights always do.</summary>
    public required bool UseDoublePrecision { get; init; }

    /// <summary>Gets the population coefficients, by draw and then by column.</summary>
    public required PredictorNumbers Coefficients { get; init; }

    /// <summary>Gets the residual standard deviation in each draw, or null for counts.</summary>
    public PredictorNumbers? ResidualScales { get; init; }

    /// <summary>Gets the group effects of each varying block, by draw, then by group and then by column.</summary>
    public IReadOnlyList<PredictorNumbers> Effects { get; init; } = [];

    /// <summary>Gets the spread of the group effects of each varying block.</summary>
    /// <remarks>
    /// Each draw has the lower triangle of a matrix T by rows. In that draw, a new group has the effects T z, where z holds
    /// independent standard normal numbers. So T times its transpose is the covariance.
    /// </remarks>
    public IReadOnlyList<PredictorNumbers> Factors { get; init; } = [];

    /// <summary>Gets the positive weights with a sum of 1, or null if the draws have none.</summary>
    /// <remarks>They can be equal. A quantile then still follows the rule for weights, as in the Bayesian package.</remarks>
    public ReadOnlyMemory<double>? Weights { get; init; }

    public required PosteriorChecks Checks { get; init; }

    /// <summary>Gets the number of entries in the lower triangle of a matrix.</summary>
    public static int TriangleLength(int order) => checked((int)(order * (order + 1L) / 2));

    /// <summary>Calculates the linear predictor of one row in consecutive draws, one for each element of the result.</summary>
    public void Evaluate(PredictorRow row, int firstDraw, Span<double> predictors)
    {
        predictors.Clear();
        Coefficients.AddProducts(row.Population, 0, row.Population.Length, firstDraw, predictors);
        for (var b = 0; b < Effects.Count; b++)
        {
            var columns = row.Blocks[b];
            Effects[b].AddProducts(columns, row.Groups[b] * columns.Length, Effects[b].Count / DrawCount, firstDraw, predictors);
        }

        if (row.Offset is { } offset)
        {
            PinnedPrimitives.Add(predictors, offset, predictors);
        }
    }

    /// <summary>Calculates the average over the draws of finite numbers.</summary>
    public double Average(ReadOnlySpan<double> values, PredictionScale scale)
    {
        var sum = new NeumaierSum<double>();
        if (Weights is not { } weights)
        {
            // Probabilities, rates and expected counts cannot cancel.
            if (scale is PredictionScale.Probability or PredictionScale.Rate or PredictionScale.ExpectedCount or PredictionScale.ExpectedSuccesses)
            {
                return Stats.Mean<double>(values);
            }

            // Keep the fast mean for long rows when cancellation can cost at most two bits.
            // The largest magnitude bounds the mean of the absolute values.
            if (values.Length >= VectorKernels.MinimumLength)
            {
                var mean = Stats.Mean<double>(values);
                if (Math.Abs(mean) >= 0.25 * VectorKernels.MaxAbs(values))
                {
                    return mean;
                }
            }

            // Opposite signs can cancel. Keep the digits that each addition rounds away.
            foreach (var value in values)
            {
                sum.Add(value);
            }

            var total = sum.GetSum();
            return double.IsFinite(total) ? total / values.Length
                : ExactDotProduct.Sum(values, CancellationToken.None).GetSum(values.Length);
        }

        var weightSum = new NeumaierSum<double>();
        var (smallest, largest) = (double.PositiveInfinity, double.NegativeInfinity);
        for (var draw = 0; draw < values.Length; draw++)
        {
            var (weight, value) = (weights.Span[draw], values[draw]);
            sum.Add(weight * value);
            weightSum.Add(weight);
            (smallest, largest) = (Math.Min(smallest, value), Math.Max(largest, value));
        }

        if (smallest == largest)
        {
            return smallest;
        }

        // The weights sum only approximately to 1. If a product overflowed or tiny products rounded to zero,
        // form the ratio before rounding either sum.
        var weighted = sum.GetSum();
        return double.IsNormal(weighted) ? Math.Clamp(weighted / weightSum.GetSum(), smallest, largest)
            : ExactDotProduct.Compute(values, weights.Span).GetSum(ExactDotProduct.Sum(weights.Span, CancellationToken.None));
    }
}
