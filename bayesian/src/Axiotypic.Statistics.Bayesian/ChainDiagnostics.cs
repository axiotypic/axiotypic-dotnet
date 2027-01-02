// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.ComponentModel;
using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.Numerics;
using Axiotypic.Numerics.SignalProcessing;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Split-chain diagnostics for one scalar quantity, indexed by [chain, draw].</summary>
/// <remarks>
/// Keep draws in sampling order. Splitting each chain into early and late halves helps detect a drift in
/// the values. R-hat compares the variation across all halves with the variation within each half. Values
/// well above one suggest disagreement. Values near one cannot rule out a region missed by every chain.
/// <para>
/// Effective sample size (ESS) estimates how many independent draws would give similar precision. For
/// example, with standard deviation 2 and an ESS of 400 for the mean, the estimated standard error of the
/// mean is 2 / √400 = 0.1. Consecutive draws that move together tend to reduce ESS.
/// </para>
/// Follows <see href="https://doi.org/10.1214/20-BA1221">Vehtari et al. (2021)</see>. Locators are for the
/// <see href="https://arxiv.org/abs/1903.08008v5">arXiv version</see>. ClassicSplitRHat and MeanEffectiveSampleSize use the
/// original scale. <see href="https://doi.org/10.1214/ss/1177011136">Gelman and Rubin (1992)</see> introduced R-hat, and
/// <see href="https://doi.org/10.1201/b16018">Gelman et al. (2013)</see>, section 11.4, split the chains.
/// <para>
/// A method that takes a list of arrays throws <see cref="ArgumentNullException"/> for a null list,
/// <see cref="ArgumentOutOfRangeException"/> for an empty one and <see cref="ArgumentException"/> if an array is null or
/// the arrays have unequal lengths. A method that takes a tensor throws <see cref="ArgumentException"/> unless it is a
/// matrix with at least one chain. Weights must have the shape of the chains, or the method throws
/// <see cref="ArgumentException"/>. It throws <see cref="ArgumentOutOfRangeException"/> for a weight that is negative or
/// NaN. Each of these exceptions names the argument at fault.
/// </para>
/// <para>
/// Chains of valid shape throw <see cref="OverflowException"/> if they hold more than 2,147,483,647 values in total.
/// </para>
/// </remarks>
public static partial class ChainDiagnostics
{
    // Chains that mix well need few lags. Past this many, one transform costs less than summing each lag.
    private const int DirectLags = 64;

    /// <summary>Compares between- and within-chain variation after splitting each chain in half.</summary>
    /// <remarks>
    /// Returns the square root of the ratio of the estimated overall variance to the within-half variance.
    /// See <see href="https://doi.org/10.1214/20-BA1221">Vehtari et al. (2021)</see>, section 3.1.
    /// For sensitivity to differences in spread as well as location, see
    /// <see cref="RankNormalizedRHat(ReadOnlyTensorSpan{double})"/>.
    /// </remarks>
    public static double ClassicSplitRHat(ReadOnlyTensorSpan<double> chains) => Calculate(chains, false).RHat;

    /// <summary>Estimates the effective number of draws for the mean of one quantity.</summary>
    /// <remarks>See <see href="https://doi.org/10.1214/20-BA1221">Vehtari et al. (2021)</see>, section 3.2.</remarks>
    public static double MeanEffectiveSampleSize(ReadOnlyTensorSpan<double> chains) => Evaluate(chains).EffectiveSampleSize;

    /// <inheritdoc cref="ClassicSplitRHat(ReadOnlyTensorSpan{double})"/>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static double SplitRHat(ReadOnlyTensorSpan<double> chains) => ClassicSplitRHat(chains);

    /// <inheritdoc cref="MeanEffectiveSampleSize(ReadOnlyTensorSpan{double})"/>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static double EffectiveSampleSize(ReadOnlyTensorSpan<double> chains) => MeanEffectiveSampleSize(chains);

    // Between-chain differences alone cannot establish precision when no split chain varies.
    internal static double PrecisionSize(ReadOnlyTensorSpan<double> chains)
    {
        var (rHat, size) = Calculate(chains, true, Truncation.ArviZ);
        return double.IsFinite(rHat) ? size : double.NaN;
    }

    /// <summary>Computes classic split R-hat and ESS for the mean, dropping the middle draw of odd-length chains after checking finiteness.</summary>
    public static (double RHat, double EffectiveSampleSize) Evaluate(ReadOnlyTensorSpan<double> chains)
        => Calculate(chains, true);

    internal static (double RHat, double EffectiveSampleSize) Evaluate(ReadOnlyTensorSpan<double> chains, RankWorkspace? workspace)
        => Calculate(chains, true, centered: workspace?.Centered);

    /// <summary>Computes classic split R-hat on the original scale for equally long chains.</summary>
    public static double ClassicSplitRHat(IReadOnlyList<double[]> chains) => ClassicSplitRHat(Pack(chains));

    /// <summary>Computes the effective sample size for the mean for equally long chains.</summary>
    public static double MeanEffectiveSampleSize(IReadOnlyList<double[]> chains) => MeanEffectiveSampleSize(Pack(chains));

    /// <inheritdoc cref="ClassicSplitRHat(IReadOnlyList{double[]})"/>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static double SplitRHat(IReadOnlyList<double[]> chains) => ClassicSplitRHat(chains);

    /// <inheritdoc cref="MeanEffectiveSampleSize(IReadOnlyList{double[]})"/>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static double EffectiveSampleSize(IReadOnlyList<double[]> chains) => MeanEffectiveSampleSize(chains);

    // The compiler fills in the name, so an error names the public method's own argument: its chains or its weights.
    private static ReadOnlyTensorSpan<double> Pack(IReadOnlyList<double[]> chains,
        [CallerArgumentExpression(nameof(chains))] string? name = null)
    {
        ArgumentNullException.ThrowIfNull(chains, name);
        if (chains.Count == 0)
        {
            throw new ArgumentOutOfRangeException(name, chains.Count, "Supply values for at least one chain.");
        }

        // Check every length before multiplying, so that unequal lengths cannot overflow.
        for (var c = 0; c < chains.Count; c++)
        {
            if (chains[c] is null)
            {
                throw new ArgumentException("The values of a chain cannot be null.", name);
            }

            if (chains[c].Length != chains[0].Length)
            {
                throw new ArgumentException("Supply the same number of values for each chain.", name);
            }
        }

        var draws = chains[0].Length;
        var flat = new double[checked(chains.Count * draws)];
        for (var c = 0; c < chains.Count; c++)
        {
            chains[c].CopyTo(flat, c * draws);
        }

        return new ReadOnlyTensorSpan<double>(flat, [chains.Count, draws]);
    }

    private static (int Chains, int Draws, int Total) Shape(ReadOnlyTensorSpan<double> chains)
    {
        if (chains.Rank != 2 || chains.Lengths[0] == 0)
        {
            throw new ArgumentException("Supply a [chain, draw] matrix with at least one chain.", nameof(chains));
        }

        // A view can repeat a short chain. Check the total before returning early or scanning the weights.
        var count = checked((int)chains.Lengths[0]);
        var draws = checked((int)chains.Lengths[1]);
        return (count, draws, checked(count * draws));
    }

    private enum Truncation { Classic, Posterior, ArviZ }

    // Writes the centered halves of the chains to the buffer, or to a new one.
    private static (double RHat, double EffectiveSampleSize) Calculate(ReadOnlyTensorSpan<double> chains, bool includeSize,
        Truncation truncation = Truncation.Classic, double[]? centered = null)
    {
        var (count, draws, total) = Shape(chains);
        var n = draws / 2;
        if (n < 2)
        {
            return (double.NaN, double.NaN);
        }

        var values = Flatten(chains, total);
        if (!Numerics.VectorKernels.AllFinite(values))
        {
            return (double.NaN, double.NaN);
        }

        // Scale by an exact power of two before subtracting or squaring. This keeps
        // both very small and very large coordinates in range without changing ratios.
        var halves = checked(2 * count);
        var maximum = 0.0;
        for (var h = 0; h < halves; h++)
        {
            maximum = Math.Max(maximum, Numerics.VectorKernels.MaxAbs(Half(values, count, h)));
        }

        if (maximum == 0)
        {
            return (double.NaN, double.NaN);
        }

        // A double cannot hold a factor above 2^1023. That is enough for the smallest subnormal draws too.
        var shift = Math.Min(1023, -Math.ILogB(maximum));
        var origin = Math.ScaleB(values[0], shift);
        var data = centered ?? new double[checked(n * halves)];
        var means = new double[halves];
        var sumSquares = 0.0;
        for (var h = 0; h < halves; h++)
        {
            var row = data.AsSpan(h * n, n);
            Scale(Half(values, count, h), shift, row);
            var first = row[0];
            PinnedPrimitives.Subtract(row, first, row);
            var mean = Stats.Mean<double>(row);
            means[h] = first - origin + mean;
            PinnedPrimitives.Subtract(row, mean, row);
            sumSquares += PinnedPrimitives.Dot(row, row);
        }

        var w = sumSquares / halves / (n - 1);
        var variance = sumSquares / data.Length + Stats.Variance<double>(means);
        // Even after scaling, one half can vary very little while another stays far away. The squares can
        // underflow or their ratio can overflow. In that case divide the standard deviations instead.
        var rHat = sumSquares < DenseMatrix.SmallProductSum && variance > 0
            ? Math.Sqrt(variance * halves * (n - 1)) / DenseMatrix.Norm(data)
            : Math.Sqrt(variance / w);
        return (rHat, includeSize && variance > 0 ? Size(data, n, w, variance, truncation) : double.NaN);
    }

    // Borrows the draws with one chain after the other, or copies them if the tensor has another layout.
    private static ReadOnlySpan<double> Flatten(ReadOnlyTensorSpan<double> chains, int length)
    {
        if (chains.TryGetSpan([0, 0], length, out var values))
        {
            return values;
        }

        var copy = new double[length];
        chains.FlattenTo(copy);
        return copy;
    }

    // The first halves of all chains come before the second halves. An odd chain leaves out its middle draw.
    private static ReadOnlySpan<double> Half(ReadOnlySpan<double> values, int count, int index)
    {
        var draws = values.Length / count;
        var chain = values.Slice(index % count * draws, draws);
        return index < count ? chain[..(draws / 2)] : chain[^(draws / 2)..];
    }

    // Writes each value times 2^shift, rounded once as in Math.ScaleB.
    private static void Scale(ReadOnlySpan<double> values, int shift, Span<double> destination)
    {
        PinnedPrimitives.Multiply(values, Math.ScaleB(1, shift), destination);
    }

    private static double Size(double[] data, int n, double within, double variance, Truncation truncation)
    {
        // Truncate at the first non-positive pair and monotonize the retained
        // sequence. Keep one positive even lag at the truncation boundary.
        double[]? all = null;
        double Rho(int lag)
        {
            if (lag == 0)
            {
                return 1;
            }

            var products = 0.0;
            if (lag >= DirectLags)
            {
                products = (all ??= LagProducts(data, n))[lag];
            }
            else
            {
                for (var i = 0; i < data.Length; i += n)
                {
                    products += PinnedPrimitives.Dot(data.AsSpan(i, n - lag), data.AsSpan(i + lag, n - lag));
                }
            }

            return 1 - (within - products / data.Length) / variance;
        }

        if (truncation != Truncation.Classic && n < 3)
        {
            return double.NaN;
        }

        // With odd half-chain lengths and positive pairs throughout, ArviZ Stats 1.4.0 keeps one more
        // pair than R posterior. Bulk and tail ESS follow R's posterior here.
        var last = n - (truncation == Truncation.ArviZ ? 4 : 5);
        var tau = -1.0;
        var bound = double.PositiveInfinity;
        for (var lag = 0; lag < n - 1; lag += 2)
        {
            var rho = Rho(lag);
            var pair = rho + Rho(lag + 1);
            // Leave the last pair out of the monotone sequence and count its
            // even lag once. With no complete pairs the estimate uses tau = 2.
            if (truncation != Truncation.Classic && (lag >= last || pair <= 0))
            {
                tau = lag == 0 ? 2 : tau + (pair >= 0 ? rho : Math.Max(0, rho));
                break;
            }

            if (pair <= 0)
            {
                tau += Math.Max(0, rho);
                break;
            }

            bound = Math.Min(bound, pair);
            tau += 2 * bound;
        }

        return data.Length / Math.Max(tau, 1 / Math.Log10(data.Length));
    }

    // Sums the products of each row with itself at every lag. Chains that disagree keep the autocorrelation
    // positive to the last lag, where direct sums would take quadratic time.
    private static double[] LagProducts(double[] data, int n)
    {
        // Zeros after each row keep the ends from wrapping around.
        var plan = RealFourierPlan.Create(checked((int)BitOperations.RoundUpToPowerOf2(2 * (uint)n)));
        var padded = new double[plan.Length];
        var spectrum = new Complex[plan.SpectrumLength];
        var power = new Complex[plan.SpectrumLength];
        for (var i = 0; i < data.Length; i += n)
        {
            data.AsSpan(i, n).CopyTo(padded);
            plan.Forward(padded, spectrum);
            for (var k = 0; k < power.Length; k++)
            {
                var (real, imaginary) = (spectrum[k].Real, spectrum[k].Imaginary);
                power[k] += real * real + imaginary * imaginary;
            }
        }

        plan.Inverse(power, padded);
        return padded;
    }

    /// <summary>Estimates effective sample size for a weighted mean using one weight per draw.</summary>
    /// <remarks>Use nonnegative weights. A common scaling factor cancels. Keep each weight with its draw.</remarks>
    public static double MeanEffectiveSampleSize(IReadOnlyList<double[]> chains, IReadOnlyList<double[]> weights)
        => MeanEffectiveSampleSize(Pack(chains), Pack(weights));

    /// <summary>Estimates ESS for the weighted mean of one quantity. Both tensors have axes [chain, draw].</summary>
    /// <remarks>Uses the ratio-estimator variance in <see href="https://artowen.su.domains/mc/">Owen (2013)</see>, equation
    /// 9.9, with the serial correlation of the linearized weighted residuals.</remarks>
    public static double MeanEffectiveSampleSize(ReadOnlyTensorSpan<double> chains, ReadOnlyTensorSpan<double> weights)
        => WeightedSize(chains, weights, null);

    /// <inheritdoc cref="MeanEffectiveSampleSize(IReadOnlyList{double[]}, IReadOnlyList{double[]})"/>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static double EffectiveSampleSize(IReadOnlyList<double[]> chains, IReadOnlyList<double[]> weights)
        => MeanEffectiveSampleSize(chains, weights);

    /// <inheritdoc cref="MeanEffectiveSampleSize(ReadOnlyTensorSpan{double}, ReadOnlyTensorSpan{double})"/>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static double EffectiveSampleSize(ReadOnlyTensorSpan<double> chains, ReadOnlyTensorSpan<double> weights)
        => MeanEffectiveSampleSize(chains, weights);

    internal static double WeightedSize(ReadOnlyTensorSpan<double> chains, ReadOnlyTensorSpan<double> weights,
        double[]? workspace)
    {
        var (count, draws, total) = Shape(chains);
        if (!chains.Lengths.SequenceEqual(weights.Lengths))
        {
            throw new ArgumentException("Supply one weight per draw.", nameof(weights));
        }

        var minimum = double.PositiveInfinity;
        var maximum = 0.0;
        var magnitude = 0.0;
        var anchor = 0.0;
        for (var c = 0; c < count; c++)
        {
            for (var d = 0; d < draws; d++)
            {
                var w = weights[c, d];
                if (w < 0 || double.IsNaN(w))
                {
                    throw new ArgumentOutOfRangeException(nameof(weights), "Weights must be non-negative.");
                }

                minimum = Math.Min(minimum, w);
                if (w > 0)
                {
                    magnitude = Math.Max(magnitude, Math.Abs(chains[c, d]));
                    if (w > maximum)
                    {
                        maximum = w;
                        anchor = chains[c, d];
                    }
                }
            }
        }

        if (maximum == 0 || !double.IsFinite(maximum) || !double.IsFinite(magnitude))
        {
            return double.NaN;
        }

        // With equal positive weights the usual split estimate applies. Centering before the split can
        // hide all variation if the middle draw of an odd chain is extreme.
        if (draws >= 4 && minimum == maximum)
        {
            return MeanEffectiveSampleSize(chains);
        }

        // Precompute the power of two unless the multiplier itself would overflow.
        var shift = magnitude == 0 ? 0 : -Math.ILogB(magnitude);
        var scale = Math.ScaleB(1, shift);
        anchor = Math.ScaleB(anchor, shift);
        var centered = workspace ?? new double[total];
        var mass = 0.0;
        var sum = 0.0;
        for (var c = 0; c < count; c++)
        {
            for (var d = 0; d < draws; d++)
            {
                var w = weights[c, d] / maximum;
                if (w == 0)
                {
                    centered[c * draws + d] = 0;
                    continue;
                }

                var value = chains[c, d];
                var delta = (shift <= 1023 ? value * scale : Math.ScaleB(value, shift)) - anchor;
                centered[c * draws + d] = delta;
                sum += w * delta;
                mass += w;
            }
        }

        if (mass == 1)
        {
            return 1;
        }

        var mean = sum / mass;
        var variance = 0.0;
        for (var c = 0; c < count; c++)
        {
            for (var d = 0; d < draws; d++)
            {
                var i = c * draws + d;
                var residual = centered[i] - mean;
                var probability = weights[c, d] / maximum / mass;
                centered[i] = probability * residual;
                variance += centered[i] * residual;
            }
        }

        // A heavy draw close to the mean barely affects the ratio. The Kish size 1 / Σp² is at most
        // 1 / max(p)², which is mass² here, so use that as a limit.
        var independent = Math.Min(mass * mass, variance / PinnedPrimitives.Dot(centered, centered));
        var size = MeanEffectiveSampleSize(new ReadOnlyTensorSpan<double>(centered, [count, draws]));
        return independent * (size / centered.Length);
    }
}
