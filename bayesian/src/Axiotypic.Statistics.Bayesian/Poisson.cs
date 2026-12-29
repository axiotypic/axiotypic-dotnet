// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Counts events in a fixed exposure, such as calls in an hour, with equal mean and variance.</summary>
/// <remarks>
/// For example, at three calls per hour use <c>new Poisson(6)</c> for a two-hour count.
/// The rate λ is the expected count of a row, including any exposure. The mean and the variance are both λ. If you have
/// the logarithm of the rate, pass <see cref="Functions.Exp"/> of it. The counts then use the logarithm itself. It has no
/// limits, and it still tells rates apart where they are too small for a double. To add an exposure, add its logarithm.
/// </remarks>
public sealed class Poisson : CountDistribution
{
    private readonly Expr? _log;

    /// <summary>Specifies the rate, common to all rows or with one value per row.</summary>
    /// <remarks>
    /// The log probability of a count is minus infinity where the rate is exactly 0 and the count is not. If the
    /// expression gives a negative value, a fit rejects the position. An update or a prediction throws
    /// <see cref="ArithmeticException"/>. If the expression is <see cref="Functions.Exp"/>, an inverse logit or one minus an
    /// inverse logit, this uses its argument, also through <see cref="Functions.Gather"/>. Any other calculation on the
    /// result, such as a product with an exposure, uses the rounded rate. A fit then also rejects a rate so small that
    /// the count divided by it overflows.
    /// </remarks>
    /// <param name="rate">A value of 0 or more. A constant that is negative throws.</param>
    /// <exception cref="ArgumentOutOfRangeException">A number is not finite or a constant is negative.</exception>
    /// <exception cref="ArgumentNullException">The rate is a null expression.</exception>
    public Poisson(DistributionInput rate) : this(Resolve(rate.AsExpression(nameof(rate))))
    {
    }

    private Poisson((Expr Rate, Expr? Log) inputs) : base(("rate", inputs.Rate)) => _log = inputs.Log;

    // Finds the logarithm that the rate was calculated from, before it rounds.
    private static (Expr Rate, Expr? Log) Resolve(Expr rate)
    {
        DistributionInputs.CheckNotNegative(rate, nameof(rate), "The rate must be 0 or more.");
        var (logit, logarithm) = Functions.ProbabilityInputs(rate);
        var log = logit is null ? logarithm : Functions.LogLogistic(logit);

        // A lookup can leave out rows whose exponential overflows, so take the exponential after it.
        return log is null || rate.Operation == Operation.Exp ? (rate, log) : (Functions.Exp(log), log);
    }

    internal override string Name => "Poisson";
    internal override Expr Mean => Inputs[0];
    internal override string InputName => "rate";

    internal override Expr LogTerms(PoissonResponse counts, int[]? upper = null, string? parameter = null)
    {
        var rows = counts.Count;
        var data = new double[checked((upper is null ? 2 : 3) * rows)];
        for (var i = 0; i < rows; i++)
        {
            data[i] = counts.Counts[i];
            data[rows + i] = counts.LogFactorial(i);
            if (upper is not null)
            {
                data[(2 * rows) + i] = upper[i];
            }
        }

        return new Expr(upper is null ? Operation.Poisson : Operation.PoissonRange, rows, Inputs[0], _log, data);
    }

    internal override bool Accepts(ReadOnlySpan<double> inputs) => inputs[0] >= 0;

    internal override int Draw(ReadOnlySpan<double> inputs, IRandomSource rng) => rng.NextPoisson(inputs[0]);
}

/// <summary>Evaluates counts of events from their expected number, and from its logarithm if there is one.</summary>
/// <remarks>A negative rate gives NaN and so rejects the position.</remarks>
internal static class PoissonKernels
{
    internal static void LogProbability(ReadOnlySpan<double> counts, ReadOnlySpan<double> logFactorials,
        ReadOnlySpan<double> rates, Span<double> output)
    {
        // A common rate needs just one logarithm.
        var logs = output[..rates.Length];
        PinnedPrimitives.Log(rates, logs);
        var common = logs[0];
        for (var i = 0; i < output.Length; i++)
        {
            var rate = rates[rates.Length == 1 ? 0 : i];
            var log = rates.Length == 1 ? common : logs[i];
            output[i] = !(rate >= 0) ? double.NaN
                // A count of zero adds no logarithm, which is minus infinity at a rate of zero.
                : counts[i] == 0 ? 0 - rate
                // Only an update gets here with a rate that overflowed. No count is possible at such a rate.
                : double.IsPositiveInfinity(rate) ? double.NegativeInfinity
                : (counts[i] * log) - rate - logFactorials[i];
        }
    }

    internal static void LogProbabilityOfLog(ReadOnlySpan<double> counts, ReadOnlySpan<double> logFactorials,
        ReadOnlySpan<double> rates, ReadOnlySpan<double> logs, Span<double> output)
    {
        VectorKernels.Multiply(counts, logs, output);
        VectorKernels.Subtract(output, rates, output);
        VectorKernels.Subtract(output, logFactorials, output);
        if (Numerics.VectorKernels.AllFinite(output))
        {
            return;
        }

        for (var i = 0; i < output.Length; i++)
        {
            var rate = rates[rates.Length == 1 ? 0 : i];
            if (counts[i] == 0 || double.IsPositiveInfinity(rate))
            {
                // The product can overflow like the rate, or be zero times infinity, and the difference is then NaN.
                output[i] = 0 - rate;
            }
        }
    }

    /// <summary>Adds the derivatives of <see cref="LogProbability"/>. At a rate of 0 they are one-sided.</summary>
    internal static void AccumulateDerivatives(ReadOnlySpan<double> upstream, ReadOnlySpan<double> counts,
        ReadOnlySpan<double> rates, Span<double> target)
    {
        for (var i = 0; i < upstream.Length; i++)
        {
            if (upstream[i] == 0)
            {
                // A log-sum gives no weight to an impossible count, whose own derivative is infinite.
                continue;
            }

            var row = rates.Length == 1 ? 0 : i;
            target[row] += WeightedSlope(upstream[i], counts[i], rates[row]);
        }
    }

    internal static double WeightedSlope(double weight, double count, double rate)
    {
        // The slope at a tiny rate can overflow even when its weighted contribution fits.
        var change = weight * ((count == 0 ? 0 : count / rate) - 1);
        return double.IsFinite(change) ? change : (weight * count / rate) - weight;
    }
}
