// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>
/// Evaluates the probability that a standard normal value is below x, its logarithm, and counts of successes with that
/// probability. Each uses x itself, so a probability that rounds to 0 or 1 keeps its logarithm and its slope.
/// </summary>
internal static class NormalKernels
{
    // Above this, the logarithm of the probability rounds to minus the other tail, which is below 1e-23.
    private const double FarTail = 10;

    internal static void Probability(ReadOnlySpan<double> x, Span<double> output)
    {
        for (var i = 0; i < output.Length; i++)
        {
            output[i] = x[i] < 0 ? NormalFunctions.Tail(-x[i]) : 1 - NormalFunctions.Tail(x[i]);
        }
    }

    internal static void AccumulateProbabilityDerivative(Span<double> target, ReadOnlySpan<double> upstream,
        ReadOnlySpan<double> x)
    {
        for (var i = 0; i < target.Length; i++)
        {
            target[i] += WeightedDensity(x[i], upstream[i], 1);
        }
    }

    internal static void LogProbability(ReadOnlySpan<double> x, Span<double> output)
    {
        for (var i = 0; i < output.Length; i++)
        {
            output[i] = LogProbability(x[i]);
        }
    }

    internal static void AccumulateLogProbabilityDerivative(Span<double> target, ReadOnlySpan<double> upstream,
        ReadOnlySpan<double> x)
    {
        for (var i = 0; i < target.Length; i++)
        {
            target[i] += WeightedLogSlope(x[i], upstream[i]);
        }
    }

    /// <summary>Writes the log probability of each count. One x is common to every row.</summary>
    internal static void LogCounts(ReadOnlySpan<double> x, ReadOnlySpan<double> hits, ReadOnlySpan<double> failures,
        ReadOnlySpan<double> constants, Span<double> output)
    {
        var isCommon = x.Length == 1;
        double? success = isCommon ? LogProbability(x[0]) : null;
        double? failure = isCommon ? LogProbability(-x[0]) : null;
        for (var i = 0; i < output.Length; i++)
        {
            var row = x[isCommon ? 0 : i];
            // A row without trials adds nothing, but still needs a probability.
            output[i] = double.IsNaN(row) ? double.NaN
                : constants[i] + CountTerm(hits[i], row, success) + CountTerm(failures[i], -row, failure);
        }
    }

    internal static void AccumulateCountDerivatives(ReadOnlySpan<double> x, ReadOnlySpan<double> hits,
        ReadOnlySpan<double> failures, ReadOnlySpan<double> upstream, Span<double> target)
    {
        if (x.Length == 1)
        {
            // Add counts before multiplying by a possibly tiny density.
            double successes = 0, misses = 0;
            for (var i = 0; i < upstream.Length; i++)
            {
                successes += upstream[i] * hits[i];
                misses += upstream[i] * failures[i];
            }

            target[0] += CountSlope(x[0], successes, misses);
            return;
        }

        for (var i = 0; i < upstream.Length; i++)
        {
            target[i] += CountSlope(x[i], upstream[i] * hits[i], upstream[i] * failures[i]);
        }
    }

    // A single trial has one count of zero, which needs no logarithm. A large count can bring a tail that is too small
    // for a double back into range.
    private static double CountTerm(double count, double x, double? logProbability) => count == 0 ? 0
        : x > FarTail ? -NormalFunctions.Tail(x, weight: count)
        : count * (logProbability ?? LogProbability(x));

    // The counts already have the weight of their row.
    private static double CountSlope(double x, double hits, double failures) =>
        (hits == 0 ? 0 : WeightedLogSlope(x, hits)) - (failures == 0 ? 0 : WeightedLogSlope(-x, failures));

    /// <summary>Gets the standard normal quantile of the probability with these log odds.</summary>
    internal static double QuantileAtLogOdds(double logOdds)
    {
        // The two tails have the same shape, so work below the median. There the probability keeps its digits.
        if (logOdds > 0)
        {
            return -QuantileAtLogOdds(-logOdds);
        }

        if (logOdds > -700 || double.IsNegativeInfinity(logOdds))
        {
            return NormalFunctions.Quantile(VariableDraws.Logistic(logOdds));
        }

        // The probability is too small for a double, but its logarithm rounds to the log odds. Solve for that logarithm.
        // Its curve bends down, so each step of Newton's method moves up and stops short of the root.
        // Start at −√(−2t) for log odds t. Doubling t before taking the square root can overflow.
        var x = -2 * Math.Sqrt(-0.5 * logOdds);
        for (var i = 0; i < 4; i++)
        {
            x += (logOdds - LogProbability(x)) / WeightedLogSlope(x, 1);
        }

        return x;
    }

    /// <summary>Gets the slope of the log probability.</summary>
    internal static double LogSlope(double x) => WeightedLogSlope(x, 1);

    // Below zero, take exp(-x² / 2) out of the tail before the logarithm. The tail alone rounds to zero near -38.5.
    // Halve x before multiplying, because its square can overflow when half of it does not.
    internal static double LogProbability(double x) => x < 0
        ? Math.Log(NormalFunctions.ScaledTail(-x)) - (0.5 * x * x)
        : VectorFunctions.LogOnePlus(-NormalFunctions.Tail(x));

    // The density divided by the probability. Below zero both have the factor exp(-x² / 2), which cancels.
    internal static double WeightedLogSlope(double x, double weight) => x < 0
        ? weight / (NormalFunctions.SqrtTwoPi * NormalFunctions.ScaledTail(-x))
        : WeightedDensity(x, weight, 1 - NormalFunctions.Tail(x));

    // The weight can bring a density that is too small for a double back into range. Far from zero, Density returns
    // zero without reading the weight. One that has overflowed must still reject the position.
    private static double WeightedDensity(double x, double weight, double divisor) =>
        double.IsFinite(weight) ? NormalFunctions.Density(x, divisor, weight) : double.NaN;
}
