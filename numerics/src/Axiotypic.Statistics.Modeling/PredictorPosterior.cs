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

    /// <summary>Gets the positive weights with a sum of 1, or null if they are equal.</summary>
    public ReadOnlyMemory<double>? Weights { get; init; }

    public required PosteriorChecks Checks { get; init; }

    /// <summary>Gets the number of entries in the lower triangle of a matrix.</summary>
    public static int TriangleLength(int order) => order * (order + 1) / 2;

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
    public double Average(ReadOnlySpan<double> values)
    {
        if (Weights is not { } weights)
        {
            return Stats.Mean<double>(values);
        }

        // Large numbers of opposite signs can cancel, so keep the digits that each addition rounds away. The sum of the weights
        // is also only close to 1.
        var (sum, total) = (new NeumaierSum<double>(), new NeumaierSum<double>());
        var (smallest, largest) = (double.PositiveInfinity, double.NegativeInfinity);
        for (var draw = 0; draw < values.Length; draw++)
        {
            var (weight, value) = (weights.Span[draw], values[draw]);
            sum.Add(weight * value);
            total.Add(weight);
            (smallest, largest) = (Math.Min(smallest, value), Math.Max(largest, value));
        }

        return Math.Clamp(sum.GetSum() / total.GetSum(), smallest, largest);
    }
}
