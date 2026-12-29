// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Distributions;

/// <summary>
/// The distribution of category counts in a fixed number of independent trials with the same category
/// probabilities. Each trial contributes to exactly one category.
/// </summary>
/// <remarks>
/// For example, six counts record how often each face appeared in 20 rolls of a die. The counts must sum to 20.
/// More rolls in one category leave fewer for the others, so different counts can be negatively correlated.
/// Categories retain the input order. Each probability vector and each draw uses one entry per category.
/// </remarks>
public sealed class MultinomialDistribution
{
    private readonly double[] _probabilities;
    private readonly double[] _conditional;
    private readonly int _last;
    private readonly int _positiveCount;
    private readonly double _otherProbability;

    /// <summary>Copies a nonempty probability vector whose sum is within 10⁻¹² of one and normalizes it.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Trials are negative or a probability is outside [0, 1].</exception>
    /// <exception cref="ArgumentException">The vector is empty or its sum differs from one by more than 10⁻¹².</exception>
    public MultinomialDistribution(int trials, ReadOnlySpan<double> probabilities)
        : this(trials, probabilities, nameof(probabilities), normalizeWeights: false)
    {
    }

    private MultinomialDistribution(int trials, ReadOnlySpan<double> values, string parameter, bool normalizeWeights)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(trials);
        ArgumentOutOfRangeException.ThrowIfZero(values.Length, parameter);
        Trials = trials;
        _probabilities = values.ToArray();
        for (var i = 0; i < values.Length; i++)
        {
            var value = _probabilities[i];
            if (!double.IsFinite(value) || value < 0 || (!normalizeWeights && value > 1))
                throw new ArgumentOutOfRangeException(parameter, value, $"Invalid weight at category {i}.");
            if (value > 0)
                _positiveCount++;
            if (value > _probabilities[_last])
                _last = i;
        }

        if (_probabilities[_last] == 0)
            throw new ArgumentException("At least one category must have positive weight.", parameter);

        // Scale weights before summing, even when two of them are double.MaxValue.
        var scale = normalizeWeights ? _probabilities[_last] : 1;
        var sum = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        for (var i = 0; i < values.Length; i++)
        {
            if (i != _last)
                sum.Add(_probabilities[i] / scale);
        }

        var others = sum.GetSum();
        sum.Add(_probabilities[_last] / scale);
        var total = sum.GetSum();
        if (!normalizeWeights && Math.Abs(total - 1) > 1e-12)
            throw new ArgumentException("Probabilities must sum to one.", parameter);

        _otherProbability = others / total;
        for (var i = 0; i < values.Length; i++)
        {
            var probability = _probabilities[i] / scale / total;
            if (probability == 0 && _probabilities[i] > 0)
                throw new ArgumentOutOfRangeException(parameter, $"The probability at category {i} underflows.");
            _probabilities[i] = probability;
        }

        // Keep the largest category for the remainder. Every split then has probability
        // at most one half. Never recover a rare category by subtracting a rounded sum from one.
        _conditional = new double[values.Length];
        var remaining = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        remaining.Add(_probabilities[_last]);
        for (var i = values.Length - 1; i >= 0; i--)
        {
            if (i == _last)
                continue;

            remaining.Add(_probabilities[i]);
            _conditional[i] = _probabilities[i] / remaining.GetSum();
        }
    }

    /// <summary>Gets the fixed total, which may be zero.</summary>
    public int Trials { get; }

    /// <summary>Gets the normalized probabilities in category order.</summary>
    public ReadOnlySpan<double> Probabilities => _probabilities;

    /// <summary>Normalizes finite nonnegative weights, for example independent Poisson rates given their total.</summary>
    /// <remarks>The total weight must be positive and each positive normalized weight must be representable.</remarks>
    public static MultinomialDistribution FromWeights(int trials, ReadOnlySpan<double> weights) =>
        new(trials, weights, nameof(weights), normalizeWeights: true);

    /// <summary>Gets the expected count of a category.</summary>
    public double Mean(int category) => Trials * ProbabilityAt(category, nameof(category));

    /// <summary>Gets the covariance of two category counts, or the variance when the indices agree.</summary>
    public double Covariance(int first, int second)
    {
        var p = ProbabilityAt(first, nameof(first));
        var q = ProbabilityAt(second, nameof(second));
        if (first != second)
            return -(Trials * Math.Max(p, q)) * Math.Min(p, q);
        return Trials * p * (first == _last ? _otherProbability : 1 - p);
    }

    /// <summary>Returns the binomial distribution of one category count.</summary>
    public BinomialDistribution Marginal(int category) => new(Trials, ProbabilityAt(category, nameof(category)));

    /// <summary>
    /// Returns the binomial distribution of the total count in the selected categories. Indices must be distinct.
    /// </summary>
    public BinomialDistribution Marginal(ReadOnlySpan<int> categories)
    {
        var weights = Select(categories);
        if (PositiveCount(weights) == _positiveCount)
            return new BinomialDistribution(Trials, 1);

        var sum = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        foreach (var weight in weights)
            sum.Add(weight);
        return new BinomialDistribution(Trials, Math.Min(1, sum.GetSum()));
    }

    /// <summary>
    /// Returns the distribution of counts in the selected categories given their subtotal, in the supplied order.
    /// </summary>
    /// <remarks>The selected event must have positive probability. The subtotal must be possible.</remarks>
    public MultinomialDistribution Conditional(int subtotal, ReadOnlySpan<int> categories)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(subtotal);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(subtotal, Trials);
        var weights = Select(categories);
        if (subtotal < Trials && PositiveCount(weights) == _positiveCount)
            throw new ArgumentException("The selected categories contain the entire support.", nameof(subtotal));

        return new MultinomialDistribution(subtotal, weights, nameof(categories), normalizeWeights: true);
    }

    /// <summary>Returns the probability of exactly this combination of counts. Impossible counts give zero.</summary>
    public double Probability(ReadOnlySpan<int> counts) => Math.Exp(LogProbability(counts));

    /// <summary>Gets the natural log mass, including the multinomial coefficient. Impossible counts give minus infinity.</summary>
    /// <exception cref="ArgumentException">The number of counts differs from the number of categories.</exception>
    public double LogProbability(ReadOnlySpan<int> counts)
    {
        CheckLength(counts.Length, nameof(counts));
        var sum = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        var left = Trials;
        for (var i = 0; i < counts.Length; i++)
        {
            if (i == _last)
                continue;
            var count = counts[i];
            if (count < 0 || count > left || (count > 0 && _conditional[i] == 0))
                return double.NegativeInfinity;
            if (_conditional[i] > 0 && left > 0)
                sum.Add(new BinomialDistribution(left, _conditional[i]).LogProbability(count));
            left -= count;
        }

        return counts[_last] == left ? sum.GetSum() : double.NegativeInfinity;
    }

    /// <summary>Draws one vector in category order.</summary>
    public int[] Sample(IRandomSource rng)
    {
        var counts = new int[_probabilities.Length];
        Sample(counts, rng);
        return counts;
    }

    /// <summary>Fills one vector with successive conditional binomial draws, retaining the total exactly.</summary>
    public void Sample(Span<int> destination, IRandomSource rng)
    {
        ArgumentNullException.ThrowIfNull(rng);
        CheckLength(destination.Length, nameof(destination));
        var left = Trials;
        for (var i = 0; i < destination.Length; i++)
        {
            if (i == _last)
                continue;
            destination[i] = rng.NextBinomial(left, _conditional[i]);
            left -= destination[i];
        }

        destination[_last] = left;
    }

    private static int PositiveCount(ReadOnlySpan<double> values) => values.Length - values.Count(0.0);

    private double[] Select(ReadOnlySpan<int> categories)
    {
        ArgumentOutOfRangeException.ThrowIfZero(categories.Length, nameof(categories));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(categories.Length, _probabilities.Length, nameof(categories));
        var seen = new HashSet<int>();
        var weights = new double[categories.Length];
        for (var i = 0; i < categories.Length; i++)
        {
            var category = categories[i];
            if (!seen.Add(category))
                throw new ArgumentException("Each category can occur only once.", nameof(categories));
            weights[i] = ProbabilityAt(category, nameof(categories));
        }

        return weights;
    }

    private double ProbabilityAt(int index, string parameter)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index, parameter);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _probabilities.Length, parameter);
        return _probabilities[index];
    }

    private void CheckLength(int length, string parameter)
    {
        if (length != _probabilities.Length)
            throw new ArgumentException("Supply one count per category.", parameter);
    }
}
