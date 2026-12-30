// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Success has probability 1 − exp(−r) and failure has log probability −r, where r = exp(x).</summary>
internal static class CloglogKernels
{
    internal static void Evaluate(Operation operation, ReadOnlySpan<double> x, Span<double> output)
    {
        for (var i = 0; i < output.Length; i++)
        {
            var rate = Math.Exp(x[i]);
            output[i] = operation switch
            {
                Operation.LogInverseCloglog => LogSuccess(x[i], rate),
                Operation.CloglogSurvival => Math.Exp(-rate),
                _ => -BinomialKernels.ExpMinusOne(-rate),
            };
        }
    }

    internal static void AccumulateDerivatives(Operation operation, ReadOnlySpan<double> x, ReadOnlySpan<double> upstream,
        Span<double> target)
    {
        for (var i = 0; i < target.Length; i++)
        {
            var rate = Math.Exp(x[i]);
            target[i] += operation == Operation.LogInverseCloglog
                ? LogSlope(x[i], rate, upstream[i])
                : GammaFunctions.ScaledExp(x[i] - rate, operation == Operation.CloglogSurvival ? -upstream[i] : upstream[i], 1);
        }
    }

    internal static void LogCounts(ReadOnlySpan<double> x, ReadOnlySpan<double> hits, ReadOnlySpan<double> failures,
        ReadOnlySpan<double> constants, Span<double> output)
    {
        for (var i = 0; i < output.Length; i++)
        {
            var value = x[x.Length == 1 ? 0 : i];
            var rate = Math.Exp(value);
            // A count can bring a tail that underflows back into range. Zero failures need no finite rate.
            var success = rate > 37 ? -GammaFunctions.ScaledExp(-rate, hits[i], 1) : hits[i] * LogSuccess(value, rate);
            var failure = failures[i] == 0 ? 0 : GammaFunctions.ScaledExp(value, failures[i], 1);
            output[i] = constants[i] + success - failure;
        }
    }

    internal static void AccumulateCountDerivatives(ReadOnlySpan<double> x, ReadOnlySpan<double> hits,
        ReadOnlySpan<double> failures, ReadOnlySpan<double> upstream, Span<double> target)
    {
        for (var i = 0; i < upstream.Length; i++)
        {
            var j = x.Length == 1 ? 0 : i;
            var rate = Math.Exp(x[j]);
            var success = hits[i] == 0 ? 0 : LogSlope(x[j], rate, hits[i] * upstream[i]);
            var failure = failures[i] == 0 ? 0 : GammaFunctions.ScaledExp(x[j], failures[i] * upstream[i], 1);
            target[j] += success - failure;
        }
    }

    // Below −37 the correction to ln(r) is about −r/2, smaller than a rounding error even before r underflows.
    private static double LogSuccess(double x, double rate) => x < -37 ? x : BinomialKernels.LogOneMinusExp(-rate);

    // r / (exp(r) − 1). For large r the denominator can overflow while the weighted slope still fits.
    private static double LogSlope(double x, double rate, double weight) => x < -37 ? weight
        : rate > 37 ? GammaFunctions.ScaledExp(x - rate, weight, 1)
        : weight * (rate / BinomialKernels.ExpMinusOne(rate));
}
