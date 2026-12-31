// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics.Tensors;

namespace LaplaceTrial;

/// <summary>Weights that correct draws from a fitted Gaussian toward the model.</summary>
/// <remarks>
/// A draw counts for more where the model has more density than the Gaussian. The largest weights are the least certain, so
/// they are replaced by the quantiles of a Pareto distribution fitted to them. The shape of that distribution, k, says
/// whether a few draws dominate. The library has its own version of this calculation, which a script cannot call. A test
/// compares the two. See <see href="https://jmlr.org/papers/v25/19-556.html">Vehtari et al. (2024)</see>, algorithm 1.
/// </remarks>
internal sealed class LaplaceWeights
{
    private const double RoundingError = 1e-9;
    private readonly double[] _weights;

    private LaplaceWeights(double[] weights, double k)
    {
        var sum = TensorPrimitives.Sum<double>(weights);
        TensorPrimitives.Divide(weights, sum, weights);
        _weights = weights;
        EffectiveDraws = 1 / TensorPrimitives.SumOfSquares<double>(weights);
        Check = new LaplaceCheck("Pareto k of the weights", k, Math.Min(0.7, 1 - (1 / Math.Log10(weights.Length))),
            string.Create(CultureInfo.InvariantCulture, $"worth {EffectiveDraws:F0} of {weights.Length} draws"));
    }

    /// <summary>Gets one weight per draw. They sum to one.</summary>
    internal ReadOnlySpan<double> Values => _weights;

    /// <summary>Gets the number of equally weighted draws that would give a mean about as precise.</summary>
    internal double EffectiveDraws { get; }

    /// <summary>Gets the shape of the largest weights. It cannot see a region that no draw reached.</summary>
    internal LaplaceCheck Check { get; }

    /// <summary>Smooths the weights. The input holds the log of each ratio of densities, up to a shared constant.</summary>
    /// <exception cref="InvalidOperationException">The model gives every draw a density of zero.</exception>
    internal static LaplaceWeights Create(ReadOnlySpan<double> logRatios)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(logRatios.Length, 25);
        var n = logRatios.Length;
        var order = Enumerable.Range(0, n).ToArray();
        var sorted = Array.ConvertAll(logRatios.ToArray(), x => -x);
        Array.Sort(sorted, order);
        if (!double.IsFinite(sorted[0]))
        {
            throw new InvalidOperationException("The model gives every draw a density of zero.");
        }

        // From here the largest log ratio is zero and the rest decrease from it.
        var peak = sorted[0];
        var weights = new double[n];
        for (var i = 0; i < n; i++)
        {
            sorted[i] = peak - sorted[i];
            weights[order[i]] = Math.Exp(sorted[i]);
        }

        // Smaller differences are the rounding errors of the two log densities, which depend on the processor. A tail fitted to
        // them would mean nothing.
        if (sorted[^1] > -RoundingError)
        {
            Array.Fill(weights, 1);
            return new LaplaceWeights(weights, double.NegativeInfinity);
        }

        var count = (int)Math.Min(n / 5.0, 3 * Math.Sqrt(n));
        var cutoff = sorted[count];
        while (count > 0 && sorted[count - 1] == cutoff)
        {
            count--;
        }

        // The fit needs five draws above the cutoff, with at least two different ratios among them.
        if (!double.IsFinite(cutoff) || count < 5 || sorted[0] == sorted[count - 1])
        {
            return new LaplaceWeights(weights, double.PositiveInfinity);
        }

        // Excesses over the cutoff in increasing order. Subtracting two weights would lose digits if they are almost equal.
        var excess = new double[count];
        for (var i = 0; i < count; i++)
        {
            excess[i] = Math.Exp(cutoff) * ExpMinusOne(sorted[count - 1 - i] - cutoff);
        }

        var (k, scale) = Fit(excess);
        if (!double.IsFinite(k) || !(scale > 0) || !double.IsFinite(scale))
        {
            return new LaplaceWeights(weights, double.PositiveInfinity);
        }

        // Draws with the same ratio share their part of the tail equally. The order of the sort says nothing about them.
        for (var first = 0; first < count;)
        {
            var end = first;
            var total = 0.0;
            for (; end < count && sorted[end] == sorted[first]; end++)
            {
                var t = -Math.Log((end + 0.5) / count);
                var quantile = k == 0 ? t : ExpMinusOne(k * t) / k;
                total += Math.Min(1, Math.Exp(cutoff) + (scale * quantile));
            }

            foreach (var draw in order.AsSpan(first, end - first))
            {
                weights[draw] = total / (end - first);
            }

            first = end;
        }

        return new LaplaceWeights(weights, k);
    }

    internal double Mean(ReadOnlySpan<double> values) => TensorPrimitives.Dot(_weights, values);

    /// <summary>Returns a function that finds the first value with at least a given share of the weight at or below it.</summary>
    internal Func<double, double> Quantiles(ReadOnlySpan<double> values)
    {
        var sorted = values.ToArray();
        var share = (double[])_weights.Clone();
        Array.Sort(sorted, share);
        // Keep only the draws that have weight, so that no other draw can be the answer. Carry the rounding error of each sum
        // into the next one, and allow for the last digit of the total, as the library does.
        var count = 0;
        var sum = 0.0;
        var error = 0.0;
        for (var i = 0; i < share.Length; i++)
        {
            if (share[i] > 0)
            {
                var term = share[i] - error;
                var next = sum + term;
                error = (next - sum) - term;
                sum = next;
                sorted[count] = sorted[i];
                share[count] = Math.BitIncrement(sum);
                count++;
            }
        }

        return probability =>
        {
            // Tiny weights can leave the sum unchanged, so look for the first draw that reaches the probability.
            var low = 0;
            var high = count - 1;
            while (low < high)
            {
                var middle = (low + high) / 2;
                if (share[middle] >= probability)
                {
                    high = middle;
                }
                else
                {
                    low = middle + 1;
                }
            }

            return sorted[low];
        };
    }

    // Zhang and Stephens (2009), section 4, https://doi.org/10.1198/tech.2009.08017. The last step pulls the shape toward
    // 0.5 with the weight of ten observations, as in appendix G of Vehtari et al.
    private static (double Shape, double Scale) Fit(double[] excess)
    {
        var n = excess.Length;
        var quartile = excess[((n + 2) / 4) - 1];
        if (!(quartile > 0))
        {
            return (double.NaN, double.NaN);
        }

        var theta = new double[30 + (int)Math.Sqrt(n)];
        var score = new double[theta.Length];
        for (var j = 0; j < theta.Length; j++)
        {
            theta[j] = (1 / excess[^1]) + ((1 - Math.Sqrt(theta.Length / (j + 0.5))) / (3 * quartile));
            var (shape, scale) = Profile(theta[j]);
            score[j] = -n * (Math.Log(scale) + shape);
        }

        var best = score.Max();
        var mass = Array.ConvertAll(score, s => Math.Exp(s - best));
        var (k, sigma) = Profile(TensorPrimitives.Dot<double>(mass, theta) / TensorPrimitives.Sum<double>(mass));
        return (((n * k) + 5) / (n + 10), sigma);

        (double Shape, double Scale) Profile(double value)
        {
            var shape = excess.Average(x => Math.Log(1 - (value * x)));
            return (shape, -shape / value);
        }
    }

    // Accurate near zero, where exp(x) − 1 is not.
    private static double ExpMinusOne(double x) => 2 * Math.Exp(x / 2) * Math.Sinh(x / 2);
}
