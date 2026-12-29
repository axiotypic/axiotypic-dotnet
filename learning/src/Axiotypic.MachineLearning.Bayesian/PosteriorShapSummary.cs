// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.MachineLearning.Explainability;
using Axiotypic.Statistics;

namespace Axiotypic.MachineLearning.Bayesian;

/// <summary>Summarizes how a starting value, prediction or contribution varies across posterior draws.</summary>
/// <remarks>
/// <para>
/// Each draw supplies one value and a weight. A central credible interval uses two cutoffs that leave
/// the same target probability in each tail. For example, a 90% interval uses the 5th and 95th percentiles.
/// These estimates describe uncertainty given the data, model and prior.
/// </para>
/// <para>
/// To find a percentile, ignore zero weights, sort the values from smallest to largest and add their
/// weights in that order. Take the first value where the running fraction reaches the desired probability.
/// There is no interpolation between draws. The calculation allows one step to the next larger
/// <see cref="double"/> for rounding in the cumulative weight. If the upper probability rounds to one,
/// the upper endpoint is the largest value with positive weight.
/// </para>
/// <para>
/// For example, contributions of −2 and 4 with weights of 25% and 75% have mean 2.5. The 25th percentile
/// is −2 and the 75th is 4. This central 50% interval includes both draws, so it contains all the weight.
/// </para>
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

    /// <summary>The average across draws, weighted by their posterior weights. With equal weights
    /// this is the ordinary arithmetic mean.</summary>
    public double Mean { get; }

    /// <summary>The requested central probability, such as 0.95 for 95%. Because the distribution
    /// consists of individual draws, the interval can include more weight than requested.</summary>
    public double Level { get; }

    /// <summary>Always <see cref="QuantileMethod.InvertedCdf"/>. Each endpoint is an observed draw
    /// value selected by cumulative weight.</summary>
    public QuantileMethod QuantileMethod { get; } = QuantileMethod.InvertedCdf;

    /// <summary>The lower endpoint at probability (1 − <see cref="Level"/>) / 2.</summary>
    public double Lower { get; }

    /// <summary>The upper endpoint at probability (1 + <see cref="Level"/>) / 2.</summary>
    public double Upper { get; }

    /// <summary>The fraction of posterior weight on values strictly greater than zero. A value
    /// of zero contributes to the denominator only.</summary>
    public double ProbabilityPositive { get; }

    // Read the same query (and input, for a contribution) in each draw. The stride skips all
    // other entries in that draw. Check the weight before reading a value that may be NaN.
    internal static PosteriorShapSummary Calculate(double[] values, int first, int stride, double[] weights, double level)
    {
        if (level is not (> 0 and < 1))
        {
            throw new ArgumentOutOfRangeException(nameof(level), "The credible level must lie strictly between zero and one.");
        }

        var count = 0;
        var minimum = double.PositiveInfinity;
        var maximum = double.NegativeInfinity;
        var total = new CompensatedTotal();
        var positive = new CompensatedTotal();
        for (var i = 0; i < weights.Length; i++)
        {
            if (weights[i] > 0)
            {
                var value = values[first + i * stride];
                minimum = Math.Min(minimum, value);
                maximum = Math.Max(maximum, value);
                count++;
                total.Add(weights[i]);
                if (value > 0)
                {
                    positive.Add(weights[i]);
                }
            }
        }

        var weight = total.DivideBy(1);
        var probabilityPositive = positive.DivideBy(1) / weight;
        if (minimum == maximum)
        {
            return new PosteriorShapSummary(minimum, level, minimum, maximum, probabilityPositive);
        }

        // Scale up by a power of two to protect tiny products without changing the significands.
        // Scaling down can erase a subnormal draw even when the large draws cancel.
        var magnitude = Math.Max(Math.Abs(minimum), Math.Abs(maximum));
        var scale = Math.ScaleB(1, Math.Clamp(1022 - Math.ILogB(magnitude), 0, 1023));
        var sorted = new double[count];
        var mass = new double[count];
        var next = 0;
        var sum = new CompensatedTotal();
        var errors = new CompensatedTotal();
        for (var i = 0; i < weights.Length; i++)
        {
            if (weights[i] > 0)
            {
                var value = values[first + i * stride];
                sorted[next] = value;
                mass[next++] = weights[i];
                var scaled = value * scale;
                var product = weights[i] * scaled;
                sum.Add(product);
                errors.Add(Math.FusedMultiplyAdd(weights[i], scaled, -product));
            }
        }

        // The fused multiply-add recovered the part lost when each weighted product was rounded.
        // These errors can cancel the entire rounded sum. Keep both remainders until then.
        var (center, remainder) = sum.Mean(1);
        if (double.IsFinite(center))
        {
            var (error, tail) = errors.Mean(1);
            center = (center + error) + (remainder + tail);
        }

        var mean = Math.Clamp(center / weight / scale, minimum, maximum);
        Array.Sort(sorted, mass);
        var (lower, upper) = Interval(sorted, mass, weight, level);
        return new PosteriorShapSummary(mean, level, lower, upper, probabilityPositive);
    }

    private static (double Lower, double Upper) Interval(double[] sorted, double[] mass, double weight, double level)
    {
        var lower = weight * ((1 - level) / 2);
        var upperProbability = (1 + level) / 2;
        var upper = weight * upperProbability;
        var left = double.NaN;
        var cumulative = new CompensatedTotal();
        for (var i = 0; i < sorted.Length - 1; i++)
        {
            cumulative.Add(mass[i]);
            // Match Bayesian's one-ulp allowance at interior probabilities. At probability one
            // even a tiny final positive mass must be included.
            var boundary = Math.BitIncrement(cumulative.DivideBy(1));
            if (double.IsNaN(left) && boundary >= lower)
            {
                left = sorted[i];
            }

            if (upperProbability < 1 && boundary >= upper)
            {
                return (left, sorted[i]);
            }
        }

        return (double.IsNaN(left) ? sorted[^1] : left, sorted[^1]);
    }
}
