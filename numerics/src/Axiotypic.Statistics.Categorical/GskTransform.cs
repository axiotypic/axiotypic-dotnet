// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Functions of observed counts, with the covariance that the sampling plan gives them.</summary>
/// <remarks>
/// <para>
/// No model is involved. The observed counts take the place of their means in the variances, so a count of zero adds nothing
/// to a variance. If the plan fixes a total, the counts within it have a multinomial covariance. Counts within different
/// fixed totals are independent.
/// </para>
/// <para>
/// Within a fixed total, a constant added to every score does not change a variance. A function that is constant there adds
/// nothing to the variance. A spread of at most 1e-14 of the largest score counts as rounding of a constant.
/// </para>
/// <para>
/// Use <see cref="CategoricalWls.FitCorrelated"/> to fit correlated functions. For independent functions use
/// <see cref="CategoricalWls.Fit(TableEstimate, Modeling.DesignMatrix)"/>. See
/// <see href="https://doi.org/10.2307/2528901">Grizzle, Starmer and Koch (1969)</see>.
/// </para>
/// </remarks>
public static class GskTransform
{
    /// <summary>Forms weighted sums of the logs of observed counts, such as log odds.</summary>
    /// <param name="sample">The table under its sampling plan, from <see cref="SamplingPlan.Apply"/>.</param>
    /// <param name="cells">Positions in the full table, with the last axis varying fastest. A position can repeat.</param>
    /// <param name="weights">One weight for each position. For more than one sum, give all the weights of the first sum, then
    /// all the weights of the second, and so on.</param>
    /// <exception cref="ArgumentOutOfRangeException">A position is outside the table.</exception>
    /// <exception cref="ArgumentException">
    /// There are no positions, a cell has a count of zero, or the weights are not finite or have the wrong length.
    /// </exception>
    /// <exception cref="OverflowException">A sum or a variance is outside the range of a double.</exception>
    public static TableEstimate LogCounts(TableSample sample, ReadOnlySpan<int> cells, ReadOnlySpan<double> weights)
    {
        CheckCells(sample, cells, MeanScale.Log);
        CheckWeights(cells, weights, nameof(weights));
        return Combine(sample, cells, weights, MeanScale.Log);
    }

    /// <summary>Forms weighted sums of observed proportions, such as a mean score. Each count is divided by the fixed total to
    /// which it belongs.</summary>
    /// <param name="sample">The table under a plan that fixes at least one total, from <see cref="SamplingPlan.Apply"/>.</param>
    /// <param name="cells">Positions in the full table, with the last axis varying fastest. A position can repeat.</param>
    /// <param name="weights">One weight for each position. For more than one sum, give all the weights of the first sum, then
    /// all the weights of the second, and so on.</param>
    /// <remarks>A cell can have a count of zero, and an impossible cell has a proportion of zero. A sum over cells that are all
    /// empty has a variance of zero.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">A position is outside the table.</exception>
    /// <exception cref="ArgumentException">
    /// The plan fixes no total. Or there are no positions, a cell belongs to a total of zero, or the weights are not finite or
    /// have the wrong length.
    /// </exception>
    /// <exception cref="OverflowException">A sum or a variance is outside the range of a double.</exception>
    public static TableEstimate Proportions(TableSample sample, ReadOnlySpan<int> cells, ReadOnlySpan<double> weights)
    {
        CheckCells(sample, cells, MeanScale.Count);
        if (sample.Kind == SamplingKind.Poisson)
            throw new ArgumentException("A Poisson plan fixes no total, so a count has no proportion.", nameof(sample));
        CheckWeights(cells, weights, nameof(weights));

        foreach (var cell in cells)
        {
            var stratum = sample.StratumByCell[cell];
            if (stratum >= 0 && sample.FixedTotals[stratum] == 0)
                throw new ArgumentException($"Cell {cell} belongs to a total of zero, so it has no proportion.", nameof(cells));
        }

        return Combine(sample, cells, weights, MeanScale.Count);
    }

    /// <summary>Gives the covariance of smooth functions of the observed counts, from their values and their derivatives.</summary>
    /// <param name="sample">The table under its sampling plan, from <see cref="SamplingPlan.Apply"/>.</param>
    /// <param name="cells">Positions in the full table, with the last axis varying fastest.</param>
    /// <param name="values">The value of each function at the observed counts.</param>
    /// <param name="derivatives">The derivative of the first function by the count of each position, then those of the second
    /// function, and so on. Take them at the observed counts.</param>
    /// <param name="scale">The scale of the counts by which the derivatives were taken.</param>
    /// <remarks>
    /// This is the delta method. It treats each function as a straight line near the observed counts. The caller supplies the
    /// values and the derivatives, and this method cannot check that they belong together.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">A position is outside the table, or the scale is not defined.</exception>
    /// <exception cref="ArgumentException">
    /// There are no positions or values, a number is not finite, the number of derivatives is wrong, or the scale is
    /// <see cref="MeanScale.Log"/> and a cell has a count of zero.
    /// </exception>
    /// <exception cref="OverflowException">A variance is outside the range of a double.</exception>
    public static TableEstimate Delta(TableSample sample, ReadOnlySpan<int> cells, ReadOnlySpan<double> values,
        ReadOnlySpan<double> derivatives, MeanScale scale = MeanScale.Count)
    {
        CheckCells(sample, cells, scale);
        if (values.IsEmpty)
            throw new ArgumentException("Expected at least one value.", nameof(values));
        if (derivatives.Length != (long)values.Length * cells.Length)
            throw new ArgumentException($"Expected {cells.Length} derivatives for each value.", nameof(derivatives));
        if (!TensorPrimitives.IsFiniteAll(values))
            throw new ArgumentException("Expected only finite numbers.", nameof(values));
        if (!TensorPrimitives.IsFiniteAll(derivatives))
            throw new ArgumentException("Expected only finite numbers.", nameof(derivatives));

        return Combine(sample, cells, derivatives, scale, values.ToArray());
    }

    // Without supplied values the weights define sums of log counts or shares. With values they are derivatives.
    private static TableEstimate Combine(TableSample sample, ReadOnlySpan<int> cells, ReadOnlySpan<double> weights,
        MeanScale scale, double[]? values = null)
    {
        var selected = new CellWeights(cells, sample.Table.Counts);
        var distinct = selected.Cells;
        var counts = new DoubleDouble[distinct.Length];
        var groups = new int[distinct.Length];
        var profiles = new Dictionary<int, int>();
        for (var i = 0; i < distinct.Length; i++)
        {
            var cell = distinct[i];
            counts[i] = DoubleDouble.FromInt64(sample.Table.Counts[cell]);
            var stratum = sample.StratumByCell[cell];
            if (stratum >= 0)
                profiles.TryAdd(stratum, profiles.Count);
            groups[i] = stratum < 0 ? -1 : profiles[stratum];
        }

        // A profile outside the request contributes no covariance. Within a selected profile we need the full total.
        var totals = new DoubleDouble[profiles.Count];
        foreach (var (stratum, index) in profiles)
            totals[index] = DoubleDouble.FromInt64(sample.FixedTotals[stratum]);
        var variance = new FixedTotals(counts, groups, totals);
        var calculate = values is null;
        // Group equal counts for the value only. The derivatives still belong to distinct cells.
        var length = calculate && scale == MeanScale.Log ? distinct.Length : 0;
        Span<(long Count, int Cell, int Index)> ordered = length <= 256
            ? stackalloc (long, int, int)[length] : new (long, int, int)[length];
        for (var i = 0; i < length; i++)
            ordered[i] = (sample.Table.Counts[distinct[i]], distinct[i], i);
        ordered.Sort();

        values ??= new double[weights.Length / cells.Length];
        var directions = new double[checked(values.Length * variance.Width)];
        var slopes = new DoubleDouble[distinct.Length];
        for (var i = 0; i < values.Length; i++)
        {
            selected.Sum(weights.Slice(i * cells.Length, cells.Length), slopes);
            if (scale == MeanScale.Log)
            {
                if (calculate)
                    values[i] = LogSum(ordered, slopes);
                for (var j = 0; j < slopes.Length; j++)
                    slopes[j] /= counts[j];
            }
            else if (calculate)
            {
                DoubleDouble sum = 0;
                for (var j = 0; j < slopes.Length; j++)
                {
                    var total = totals[groups[j]];
                    sum += slopes[j] * (counts[j] / total);
                    slopes[j] /= total;
                }
                values[i] = sum.High;
            }

            variance.Write(slopes, directions.AsSpan(i * variance.Width, variance.Width));
        }

        return new TableEstimate(values, directions, []);
    }

    private static double LogSum(ReadOnlySpan<(long Count, int Cell, int Index)> ordered, ReadOnlySpan<DoubleDouble> weights)
    {
        // Write each log as a sum of log ratios between successive counts, starting at one.
        // The weight of a step is the sum of the weights at and above its upper count.
        DoubleDouble sum = 0, above = 0;
        long high = 1;
        for (var i = ordered.Length - 1; i >= 0;)
        {
            var low = ordered[i].Count;
            DoubleDouble weight = 0;
            while (i >= 0 && ordered[i].Count == low)
                weight += weights[ordered[i--].Index];
            if (weight == default)
                continue;

            if (above != default)
            {
                // Even adjacent counts above 2^53 can have a nonzero log ratio.
                var difference = high - low;
                var ratio = difference <= low / 2
                    ? 2 * Math.Atanh(difference / ((double)high + low))
                    : Math.Log((double)high / low);
                sum += above * ratio;
            }
            high = low;
            above += weight;
        }
        if (above != default && high > 1)
            sum += above * Math.Log(high);
        return sum.High;
    }

    private static void CheckCells(TableSample sample, ReadOnlySpan<int> cells, MeanScale scale)
    {
        ArgumentNullException.ThrowIfNull(sample);
        if (!Enum.IsDefined(scale))
            throw new ArgumentOutOfRangeException(nameof(scale), scale, "Expected a defined scale.");
        if (cells.IsEmpty)
            throw new ArgumentException("Expected at least one position.", nameof(cells));

        var counts = sample.Table.Counts;
        foreach (var cell in cells)
        {
            if ((uint)cell >= (uint)counts.Length)
                throw new ArgumentOutOfRangeException(nameof(cells), cell, $"Expected a position from 0 to {counts.Length - 1}.");
            if (scale == MeanScale.Log && counts[cell] == 0)
                throw new ArgumentException($"Cell {cell} has a count of zero, so it has no log.", nameof(cells));
        }
    }

    private static void CheckWeights(ReadOnlySpan<int> cells, ReadOnlySpan<double> weights, string parameter)
    {
        if (weights.IsEmpty || weights.Length % cells.Length != 0)
            throw new ArgumentException($"Expected {cells.Length} weights for each sum.", parameter);
        if (!TensorPrimitives.IsFiniteAll(weights))
            throw new ArgumentException("Expected only finite numbers.", parameter);
    }
}
