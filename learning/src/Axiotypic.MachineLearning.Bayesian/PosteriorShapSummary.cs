// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.MachineLearning.Explainability;
using Axiotypic.Statistics;
using Axiotypic.Statistics.Bayesian;

namespace Axiotypic.MachineLearning.Bayesian;

/// <summary>Summarizes how a starting value, prediction or contribution varies across posterior draws.</summary>
/// <remarks>
/// <para>
/// Use <see cref="PosteriorShapResult.SummarizeBaseValue"/> for the reference mean,
/// <see cref="PosteriorShapResult.SummarizePrediction"/> for a query prediction or
/// <see cref="PosteriorShapResult.SummarizeContribution"/> for one input's signed change. Use
/// <see cref="PosteriorShapResult.SummarizeMeanAbsoluteContribution"/> for the average size of its changes.
/// Each summary uses the same output scale as the explanation.
/// </para>
/// <para>
/// Each draw supplies one value and a weight. A central credible interval aims to leave the same
/// probability below and above the interval. For example, a 90% interval targets
/// 5% below and 5% above, so its endpoints are the 5th and 95th percentiles. The interval describes
/// uncertainty given the data, model and prior. With discrete draws the actual tails can be smaller.
/// </para>
/// <para>
/// To find a percentile, ignore zero weights, sort the values from smallest to largest and add their
/// weights in that order. Take the first value where the running fraction reaches the desired probability.
/// There is no interpolation between draws. The calculation allows one step to the next larger
/// <see cref="double"/> for rounding in the cumulative weight. If the upper probability rounds to one,
/// the upper endpoint is the largest value with positive weight.
/// </para>
/// <para>
/// For example, suppose a contribution is −2 in a draw with weight 0.25 and 4 in a draw with weight
/// 0.75. The mean is 0.25 × (−2) + 0.75 × 4 = 2.5. The cumulative weight reaches 0.25 at −2 and 1 at 4.
/// The central 50% interval therefore runs from −2 to 4 and includes all the weight. Only the second
/// draw is positive, so <see cref="ProbabilityPositive"/> is 0.75. See
/// <see cref="PosteriorShap.ExactFromCoefficients"/> for the code that produces these values.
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
    /// <remarks>
    /// A mean contribution near zero can reflect small changes or large changes of opposite signs.
    /// Read <see cref="Lower"/> and <see cref="Upper"/> to see how widely the draws vary.
    /// </remarks>
    public double Mean { get; }

    /// <summary>The requested central probability, such as 0.95 for 95%. Because the distribution
    /// consists of individual draws, the interval can include more weight than requested.</summary>
    public double Level { get; }

    /// <summary>Always <see cref="SummaryInterval.Central"/>.</summary>
    public SummaryInterval IntervalKind { get; } = SummaryInterval.Central;

    /// <summary>Always <see cref="QuantileMethod.InvertedCdf"/>. The cumulative distribution function
    /// (CDF) gives the fraction of weight at or below a value. Inverting it finds the first value that
    /// reaches a given fraction.</summary>
    /// <remarks>
    /// A summary from <see cref="VariableDraws.Summary(int, double)"/> interpolates between draws that carry no weights, so its
    /// endpoints can differ at the same level. For draws that carry weights, even equal ones, it uses the same rule as here.
    /// </remarks>
    public QuantileMethod QuantileMethod { get; } = QuantileMethod.InvertedCdf;

    /// <summary>The lower endpoint at probability (1 − <see cref="Level"/>) / 2.</summary>
    public double Lower { get; }

    /// <summary>The upper endpoint at probability (1 + <see cref="Level"/>) / 2.</summary>
    public double Upper { get; }

    /// <summary>The fraction of posterior weight on values strictly greater than zero. A value
    /// of zero contributes to the denominator only.</summary>
    /// <remarks>For a signed contribution, this measures how often the input raised the prediction, allowing
    /// for weights. For a mean absolute contribution, it measures how often that mean was above zero and says nothing
    /// about direction. Contributions of −1 and −2 in two draws give 0 for the signed contribution and 1 for the
    /// mean absolute contribution. For a predicted probability, it measures how often the probability itself was above
    /// zero. Use <see cref="Mean"/> on that scale to estimate the chance of success. For example,
    /// two equally weighted predictions of 0.2 and 0.6 give a mean of 0.4 and a probability of
    /// being positive of 1. Both predictions are above zero.</remarks>
    public double ProbabilityPositive { get; }

    // Read the same query (and input, for a contribution) in each draw. The stride skips all
    // other entries in that draw. Check the weight before reading a value that may be NaN.
    internal static PosteriorShapSummary Calculate(double[] values, int first, int stride, double[] weights, double level) =>
        Calculate(values, first, stride, weights, level, overwrite: false);

    // The values hold one entry per draw. This sorts them in place, because the storage limit has room for only two arrays
    // per summary, and the caller already holds one of them.
    internal static PosteriorShapSummary CalculateInPlace(double[] values, double[] weights, double level) =>
        Calculate(values, 0, 1, weights, level, overwrite: true);

    private static PosteriorShapSummary Calculate(double[] values, int first, int stride, double[] weights, double level,
        bool overwrite)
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

        // Moving the values with positive weight to the front never overwrites one that is still to be read.
        var sorted = overwrite ? values : new double[count];
        var mass = new double[count];
        var next = 0;
        var sum = new ExactTotal(stackalloc long[ExactTotal.Length]);
        for (var i = 0; i < weights.Length; i++)
        {
            if (weights[i] > 0)
            {
                var value = values[first + i * stride];
                sorted[next] = value;
                mass[next++] = weights[i];
                sum.Add(weights[i], value);
            }
        }

        var mean = Math.Clamp(sum.DivideBy(weight), minimum, maximum);
        Array.Sort(sorted, mass, 0, count);
        var (lower, upper) = Interval(sorted.AsSpan(0, count), mass, weight, level);
        return new PosteriorShapSummary(mean, level, lower, upper, probabilityPositive);
    }

    private static (double Lower, double Upper) Interval(ReadOnlySpan<double> sorted, double[] mass, double weight, double level)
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
