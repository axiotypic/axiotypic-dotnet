// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>
/// The spread of ability that a score starts from. It is a normal curve, a mix of several, or the shape that a fit with
/// <see cref="AbilityShape.Estimated"/> found.
/// </summary>
public sealed class AbilityPrior
{
    internal const double MaximumMean = 1_000;
    internal const double MinimumDeviation = 0.01;
    internal const double MaximumDeviation = 10;

    private readonly double[] _weights;
    private readonly double[] _logWeights;
    private readonly double[] _means;
    private readonly double[] _deviations;

    /// <summary>Creates a prior from numbers that are already checked and scaled.</summary>
    internal AbilityPrior(double[] weights, double[] logWeights, double[] means, double[] deviations)
    {
        _weights = weights;
        _logWeights = logWeights;
        _means = means;
        _deviations = deviations;
        if (weights.Length == 1)
        {
            Mean = means[0];
            StandardDeviation = deviations[0];
            return;
        }

        for (var i = 0; i < weights.Length; i++)
        {
            Mean += weights[i] * means[i];
        }

        var variance = 0.0;
        for (var i = 0; i < weights.Length; i++)
        {
            var distance = means[i] - Mean;
            variance += weights[i] * (deviations[i] * deviations[i] + distance * distance);
        }

        StandardDeviation = Math.Sqrt(variance);
    }

    /// <summary>
    /// Gets a normal curve with a mean of 0 and a standard deviation of 1. A new <see cref="ItemBank"/> starts with it.
    /// </summary>
    public static AbilityPrior StandardNormal { get; } = new([1], [0], [0], [1]);

    /// <summary>Creates a prior from a shape, and the zero and the unit that put it on the scale of a bank.</summary>
    internal AbilityPrior(BentNormal bend, double location, double scale)
        : this([1], [0], [location], [scale])
    {
        Bend = bend;
        Mean = location + scale * bend.Mean;
        StandardDeviation = scale * bend.Deviation;
    }

    /// <summary>Gets the mean ability.</summary>
    public double Mean { get; }

    /// <summary>Gets the standard deviation of ability.</summary>
    public double StandardDeviation { get; }

    /// <summary>Gets the weights, which add up to one. A weight that is far smaller than another can be zero.</summary>
    internal ReadOnlySpan<double> Weights => _weights;

    /// <summary>
    /// Gets the logarithms of the weights. They are always finite, because answers can favor a curve by more than the
    /// largest ratio of two doubles.
    /// </summary>
    internal ReadOnlySpan<double> LogWeights => _logWeights;

    internal ReadOnlySpan<double> Means => _means;

    internal ReadOnlySpan<double> Deviations => _deviations;

    /// <summary>
    /// Gets the shape that bends the only curve, or null. It applies to the distance from the mean of that curve in its
    /// standard deviations.
    /// </summary>
    internal BentNormal? Bend { get; }

    /// <summary>Creates a normal curve, such as the curve of one group of people.</summary>
    /// <param name="mean">The mean, from −1,000 to 1,000.</param>
    /// <param name="standardDeviation">The standard deviation, from 0.01 to 10.</param>
    /// <returns>The prior.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A value is outside its limits.</exception>
    public static AbilityPrior Normal(double mean, double standardDeviation)
    {
        CheckMean(mean, nameof(mean));
        CheckDeviation(standardDeviation, nameof(standardDeviation));

        return new AbilityPrior([1], [0], [mean], [standardDeviation]);
    }

    /// <summary>Mixes normal curves, such as one for each group of people.</summary>
    /// <param name="weights">
    /// The weight of each curve, such as the number of people in each group. They need not add up to one.
    /// </param>
    /// <param name="means">The mean of each curve, from −1,000 to 1,000.</param>
    /// <param name="standardDeviations">The standard deviation of each curve, from 0.01 to 10.</param>
    /// <returns>The prior. It holds copies of the numbers.</returns>
    /// <exception cref="ArgumentException">There are no curves, or the lists differ in length.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A weight is not finite and greater than zero, or a mean or standard deviation is outside its limits.
    /// </exception>
    public static AbilityPrior Mixture(
        IEnumerable<double> weights, IEnumerable<double> means, IEnumerable<double> standardDeviations)
    {
        ArgumentNullException.ThrowIfNull(weights);
        ArgumentNullException.ThrowIfNull(means);
        ArgumentNullException.ThrowIfNull(standardDeviations);
        double[] weight = [.. weights];
        double[] mean = [.. means];
        double[] deviation = [.. standardDeviations];
        if (weight.Length == 0)
        {
            throw new ArgumentException("A mixture needs at least one curve.", nameof(weights));
        }

        if (mean.Length != weight.Length)
        {
            throw new ArgumentException($"There are {weight.Length} weights and {mean.Length} means.", nameof(means));
        }

        if (deviation.Length != weight.Length)
        {
            throw new ArgumentException(
                $"There are {weight.Length} weights and {deviation.Length} standard deviations.", nameof(standardDeviations));
        }

        var largest = 0.0;
        for (var i = 0; i < weight.Length; i++)
        {
            if (!double.IsFinite(weight[i]) || weight[i] <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(weights), weight[i], "Each weight must be finite and greater than zero.");
            }

            CheckMean(mean[i], nameof(means));
            CheckDeviation(deviation[i], nameof(standardDeviations));
            largest = Math.Max(largest, weight[i]);
        }

        // Dividing by the largest weight first keeps the sum from overflowing.
        double[] logWeight = [.. weight.Select(value => Math.Log(value) - Math.Log(largest))];
        var total = 0.0;
        for (var i = 0; i < weight.Length; i++)
        {
            weight[i] /= largest;
            total += weight[i];
        }

        for (var i = 0; i < weight.Length; i++)
        {
            weight[i] /= total;
            logWeight[i] -= Math.Log(total);
        }

        return new AbilityPrior(weight, logWeight, mean, deviation);
    }

    /// <summary>Creates a prior from an estimated shape, with a mean of 0 and a standard deviation of 1.</summary>
    internal static AbilityPrior Bent(BentNormal shape) => new(shape, -shape.Mean / shape.Deviation, 1 / shape.Deviation);

    /// <summary>Describes the curves in the invariant culture.</summary>
    public override string ToString() => Bend is not null
        ? "a curve with an estimated shape, a mean of 0 and a standard deviation of 1"
        : _weights.Length == 1
        ? FormattableString.Invariant(
            $"a normal curve with a mean of {Mean:G4} and a standard deviation of {StandardDeviation:G4}")
        : FormattableString.Invariant(
            $"a mix of {_weights.Length} normal curves with a mean of {Mean:G4} and a standard deviation of {StandardDeviation:G4}");

    internal static bool IsMean(double value) => Math.Abs(value) <= MaximumMean;

    internal static bool IsDeviation(double value) => value is >= MinimumDeviation and <= MaximumDeviation;

    private static void CheckMean(double mean, string parameter)
    {
        if (!IsMean(mean))
        {
            throw new ArgumentOutOfRangeException(parameter, mean, "A mean must be from -1,000 to 1,000.");
        }
    }

    private static void CheckDeviation(double deviation, string parameter)
    {
        if (!IsDeviation(deviation))
        {
            throw new ArgumentOutOfRangeException(parameter, deviation, "A standard deviation must be from 0.01 to 10.");
        }
    }
}
