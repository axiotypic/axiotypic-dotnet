// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Rows predicted jointly under one training fit, for example all visits of a new participant.</summary>
/// <remarks>
/// The score averages the joint likelihood over parameter draws and takes its logarithm.
/// For visits that share an uncertain participant effect, averaging each visit's likelihood
/// separately and multiplying the averages would lose the dependence between visits.
/// </remarks>
public sealed class ValidationUnit
{
    private readonly IReadOnlyList<double>? _observations;

    internal ValidationUnit(int unit, int fold, int[] rows, double[] data, int[] positions, ValueRange[]? ranges = null)
    {
        Unit = unit;
        Fold = fold;
        Rows = Array.AsReadOnly(rows);
        if (ranges is not null && Array.Exists(rows, i => ranges[i].Lower != ranges[i].Upper))
        {
            ValueRanges = Array.AsReadOnly(Array.ConvertAll(rows, i => ranges[i]));
        }
        else
        {
            _observations = Array.AsReadOnly(Array.ConvertAll(rows, i => data[i]));
        }

        Positions = Array.ConvertAll(rows, row => positions[row]);
    }

    internal int[] Positions { get; }

    /// <summary>Gets the supplied unit key, or the original row index when scoring rows separately.</summary>
    public int Unit { get; }
    /// <summary>Gets the fold that excluded every row in this unit.</summary>
    public int Fold { get; }
    /// <summary>Gets the original zero-based row indices in observation order.</summary>
    public IReadOnlyList<int> Rows { get; }
    /// <summary>Gets the held-out responses in the same order as the rows.</summary>
    /// <exception cref="InvalidOperationException">A value is censored. Use <see cref="ValueRanges"/> instead.</exception>
    public IReadOnlyList<double> Observations => _observations
        ?? throw new InvalidOperationException("This unit contains censored values. Use ValueRanges for the reports.");
    /// <summary>Gets every report in row order if any value in this unit is censored, otherwise null.</summary>
    public IReadOnlyList<ValueRange>? ValueRanges { get; }
    /// <summary>Gets the joint log predictive density only after the whole fold succeeds.</summary>
    public double? Elpd { get; internal set; }

    /// <summary>Integrates a single fresh normal intercept shared by all observations in this unit.</summary>
    /// <remarks>
    /// At one population draw, the intercept has the supplied mean and group standard deviation.
    /// Conditional on it, observations are independent normals with the supplied residual standard deviation.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">A parameter is non-finite or a scale is invalid.</exception>
    /// <exception cref="InvalidOperationException">A value in this unit is censored.</exception>
    public double NormalLogDensity(double mean, double standardDeviation, double groupStandardDeviation)
    {
        if (!double.IsFinite(mean))
        {
            throw new ArgumentOutOfRangeException(nameof(mean));
        }

        return JointNormal(mean, [], standardDeviation, groupStandardDeviation);
    }

    /// <summary>Integrates one fresh normal intercept across visits with different expected responses.</summary>
    /// <remarks>
    /// Supply one mean per visit in <see cref="Rows"/> order, before adding the new participant's effect.
    /// Conditional on that shared zero-mean effect, visit errors are independent with the same standard deviation.
    /// The calculation reads the means during this call and does not retain them.
    /// </remarks>
    /// <exception cref="ArgumentException">There is not one mean per visit.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A mean is non-finite or a scale is invalid.</exception>
    /// <exception cref="InvalidOperationException">A value in this unit is censored.</exception>
    public double NormalLogDensity(ReadOnlySpan<double> means, double standardDeviation, double groupStandardDeviation)
    {
        if (means.Length != Rows.Count)
        {
            throw new ArgumentException("Supply one expected response per visit in the unit's row order.", nameof(means));
        }

        if (!Numerics.VectorKernels.AllFinite(means))
        {
            throw new ArgumentOutOfRangeException(nameof(means));
        }

        return JointNormal(means[0], means, standardDeviation, groupStandardDeviation);
    }

    private double JointNormal(double firstMean, ReadOnlySpan<double> means, double standardDeviation, double groupStandardDeviation)
    {
        if (!double.IsFinite(standardDeviation) || standardDeviation <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(standardDeviation));
        }

        if (!double.IsFinite(groupStandardDeviation) || groupStandardDeviation < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(groupStandardDeviation));
        }

        // The common effect cancels from contrasts. Center the residuals at the first one before
        // updating the mean, so a rounded group average cannot erase a small difference between visits.
        var n = Observations.Count;
        var first = Observations[0];
        var average = 0.0;
        var penalty = 0.0;
        for (var i = 1; i < n; i++)
        {
            var mean = means.IsEmpty ? firstMean : means[i];
            var difference = Contrast(Observations[i], first, mean, firstMean);
            var offset = double.IsFinite(difference) ? difference / standardDeviation
                : Contrast(Observations[i] / 4, first / 4, mean / 4, firstMean / 4) / standardDeviation * 4;
            var delta = offset - average;
            average += delta / (i + 1);
            penalty += (0.5 * i / (i + 1)) * delta * delta;
            if (double.IsPositiveInfinity(penalty))
            {
                return double.NegativeInfinity;
            }
        }

        // The all-ones direction has variance sigma² + n * tau². Factor out the larger scale
        // before taking the norm, so finite log densities survive even at the limits of double.
        var scale = Math.Max(standardDeviation, groupStandardDeviation);
        var noise = standardDeviation / scale;
        var root = Math.Sqrt(n);
        var width = double.Hypot(noise, root * (groupStandardDeviation / scale));
        var residual = first - firstMean;
        var start = double.IsFinite(residual) ? residual / scale : first / scale - firstMean / scale;
        var z = (start + average * noise) * (root / width);
        return -0.5 * n * Math.Log(2 * Math.PI) - (n - 1) * Math.Log(standardDeviation)
            - Math.Log(scale) - Math.Log(width) - penalty - 0.5 * z * z;
    }

    // (value - mean) - (first - firstMean), retaining low bits when the two large differences cancel.
    private static double Contrast(double value, double first, double mean, double firstMean)
    {
        if (mean == firstMean)
        {
            return value - first;
        }

        var difference = new CompensatedSum(value);
        difference.Add(-first);
        difference.Add(-mean);
        difference.Add(firstMean);
        return difference.Value;
    }
}
