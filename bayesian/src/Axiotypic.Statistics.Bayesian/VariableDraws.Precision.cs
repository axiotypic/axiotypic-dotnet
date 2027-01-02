// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class VariableDraws
{
    // Require observations on both sides before using the local normal approximation.
    private const int MinimumTailCount = 5;

    /// <summary>Estimates an event probability and its Monte Carlo error for a scalar.</summary>
    /// <remarks>Follows the same rules as <see cref="ProbabilityPrecision(Func{double, bool}, int)"/>.</remarks>
    /// <exception cref="ArgumentNullException">The predicate is null.</exception>
    /// <exception cref="InvalidOperationException">The variable has more than one element.</exception>
    public MonteCarloPrecision ProbabilityPrecision(Func<double, bool> predicate) =>
        ProbabilityPrecision(predicate, OnlyElement());

    /// <summary>Estimates an event probability and its Monte Carlo error from chains of zeros and ones.</summary>
    /// <remarks>
    /// A draw contributes one when the predicate is true and zero otherwise. The average estimates the probability.
    /// Needs two or more unweighted chains of at least twelve ordered draws. Both outcomes need at least five
    /// observations and five effective observations. A missing outcome does not imply zero uncertainty. The error is
    /// that of a mean in <see href="https://doi.org/10.1214/20-BA1221">Vehtari et al. (2021)</see>, section 3.2 of the
    /// <see href="https://arxiv.org/abs/1903.08008v5">arXiv version</see>.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The predicate is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">There is no such element.</exception>
    public MonteCarloPrecision ProbabilityPrecision(Func<double, bool> predicate, int element)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        if (PrecisionInput(element, out var values) is { } failure)
        {
            return new(failure);
        }

        var count = 0;
        for (var i = 0; i < values.Length; i++)
        {
            var hit = predicate(values[i]);
            values[i] = hit ? 1 : 0;
            if (hit)
            {
                count++;
            }
        }

        var estimate = count / (double)values.Length;
        var smaller = Math.Min(count, values.Length - count);
        if (smaller < MinimumTailCount)
        {
            return new(PrecisionFailure.InsufficientEvents, estimate);
        }

        var size = PrecisionSize(values);
        if (!double.IsFinite(size))
        {
            return new(PrecisionFailure.NoVariation, estimate);
        }

        if (size * smaller / values.Length < MinimumTailCount)
        {
            return new(PrecisionFailure.InsufficientEvents, estimate);
        }

        return MonteCarloPrecision.Create(estimate, size, Stats.StandardDeviation<double>(values) / Math.Sqrt(size));
    }

    /// <summary>Estimates a quantile of a scalar and its Monte Carlo error. Use 0.5 for the median.</summary>
    /// <remarks>Follows the same rules as <see cref="QuantilePrecision(double, int)"/>.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The probability is outside [0, 1] or NaN.</exception>
    /// <exception cref="InvalidOperationException">The variable has more than one element.</exception>
    public MonteCarloPrecision QuantilePrecision(double probability) => QuantilePrecision(probability, OnlyElement());

    /// <summary>Estimates a quantile of one element and its Monte Carlo error. Use 0.5 for the median.</summary>
    /// <remarks>
    /// Follows <see href="https://doi.org/10.1214/20-BA1221">Vehtari et al. (2021)</see>, section 4.4 of the
    /// <see href="https://arxiv.org/abs/1903.08008v5">arXiv version</see>.
    /// Needs two or more unweighted chains of at least twelve ordered draws. Effective sample size uses the
    /// indicator at or below the quantile. Both tails need at least five observations on the raw and effective
    /// scales. The error uses nearby order statistics and assumes a locally continuous distribution.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The probability is outside [0, 1] or NaN, or there is no such element.</exception>
    public MonteCarloPrecision QuantilePrecision(double probability, int element)
    {
        if (probability is not (>= 0 and <= 1))
        {
            throw new ArgumentOutOfRangeException(nameof(probability));
        }

        if (PrecisionInput(element, out var values) is { } failure)
        {
            return new(failure);
        }

        var estimate = Stats.Quantile<double>(values, probability);
        if (!HasBothTails(probability, values.Length))
        {
            return new(PrecisionFailure.UnresolvedQuantile, estimate);
        }

        var indicator = new double[values.Length];
        for (var i = 0; i < values.Length; i++)
        {
            indicator[i] = values[i] <= estimate ? 1 : 0;
        }

        var size = PrecisionSize(indicator);
        if (!double.IsFinite(size) || !HasBothTails(probability, size))
        {
            return new(PrecisionFailure.UnresolvedQuantile, estimate);
        }

        // Map the two one-standard-error probability limits back to the scale of the draws.
        // Use the same outward rounding of ranks as ArviZ Stats.
        var beta = new BetaDistribution((size * probability) + 1, (size * (1 - probability)) + 1);
        var lower = Math.Max(0, (int)Math.Floor(beta.Quantile(0.1586553) * values.Length) - 1);
        var upper = Math.Min(values.Length - 1, (int)Math.Ceiling(beta.Quantile(0.8413447) * values.Length) - 1);
        Array.Sort(values);
        if (values[lower] >= estimate || values[upper] <= estimate
            || !HasInteriorValue(values.AsSpan(lower, upper - lower + 1)))
        {
            return new(PrecisionFailure.UnresolvedQuantile, estimate);
        }

        var width = values[upper] - values[lower];
        var error = double.IsFinite(width) ? width / 2 : (values[upper] / 2) - (values[lower] / 2);
        return MonteCarloPrecision.Create(estimate, size, error);
    }

    /// <summary>Estimates the sample standard deviation of a scalar and its Monte Carlo error.</summary>
    /// <remarks>Follows the same rules as <see cref="StandardDeviationPrecision(int)"/>.</remarks>
    /// <exception cref="InvalidOperationException">The variable has more than one element.</exception>
    public MonteCarloPrecision StandardDeviationPrecision() => StandardDeviationPrecision(OnlyElement());

    /// <summary>Estimates the sample standard deviation of one element and its Monte Carlo error.</summary>
    /// <remarks>
    /// Needs two or more unweighted chains of at least twelve ordered draws. Uses the effective sample size of
    /// squared deviations from the pooled mean and a first-order approximation for the square root, like
    /// <see href="https://mc-stan.org/posterior/reference/mcse_sd.html">mcse_sd</see> in the posterior package for R.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">There is no such element.</exception>
    public MonteCarloPrecision StandardDeviationPrecision(int element)
    {
        if (PrecisionInput(element, out var values) is { } failure)
        {
            return new(failure);
        }

        // Scale before forming squared deviations and center before taking the mean. An unscaled fourth
        // moment can overflow even when both the deviation and its error are representable.
        var maximum = Numerics.VectorKernels.MaxAbs(values);
        var shift = maximum == 0 ? 0 : -Math.ILogB(maximum);
        var origin = Math.ScaleB(values[0], shift);
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = Math.ScaleB(values[i], shift) - origin;
        }

        var estimate = Math.ScaleB(Stats.StandardDeviation<double>(values), -shift);
        var mean = Stats.Mean<double>(values);
        for (var i = 0; i < values.Length; i++)
        {
            var residual = values[i] - mean;
            values[i] = residual * residual;
        }

        var size = PrecisionSize(values);
        if (!double.IsFinite(size))
        {
            return new(PrecisionFailure.NoVariation, estimate);
        }

        var error = Stats.PopulationStandardDeviation<double>(values) / (2 * Math.Sqrt(Stats.Mean<double>(values) * size));
        return MonteCarloPrecision.Create(estimate, size, Math.ScaleB(error, -shift));
    }

    // Compare probability limits directly. With 50 draws, (1 - 0.9) * 50 rounds below five.
    private static bool HasBothTails(double probability, double size)
    {
        var minimum = MinimumTailCount / size;
        return probability >= minimum && probability <= 1 - minimum;
    }

    // Two tied masses can straddle an interpolated median without any draws between them.
    private static bool HasInteriorValue(ReadOnlySpan<double> sorted)
    {
        foreach (var value in sorted)
        {
            if (value > sorted[0] && value < sorted[^1])
            {
                return true;
            }
        }

        return false;
    }

    private PrecisionFailure? PrecisionInput(int element, out double[] values)
    {
        CheckElement(element);
        values = [];
        if (_weights is not null)
        {
            return PrecisionFailure.WeightedDraws;
        }

        if (_order != RowOrder.Steps)
        {
            return PrecisionFailure.UnorderedDraws;
        }

        if (Chains < 2 || DrawsPerChain < 12)
        {
            return PrecisionFailure.InsufficientDraws;
        }

        values = ToArray(element);
        return Numerics.VectorKernels.AllFinite(values) ? null : PrecisionFailure.NumericalFailure;
    }

    private double PrecisionSize(double[] values) =>
        ChainDiagnostics.PrecisionSize(new ReadOnlyTensorSpan<double>(values, [Chains, DrawsPerChain]));
}
