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
                Operation.LogCloglogSurvival => -rate,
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
            target[i] += operation switch
            {
                Operation.LogInverseCloglog => LogSlope(x[i], rate, upstream[i], 1),
                Operation.LogCloglogSurvival => -GammaFunctions.ScaledExp(x[i], upstream[i], 1),
                Operation.CloglogSurvival => -GammaFunctions.ScaledExp(x[i] - rate, upstream[i], 1),
                _ => GammaFunctions.ScaledExp(x[i] - rate, upstream[i], 1),
            };
        }
    }

    internal static void BetaShape(Operation operation, ReadOnlySpan<double> x, ReadOnlySpan<double> scales, Span<double> output)
    {
        for (var i = 0; i < output.Length; i++)
        {
            var value = x[x.Length == 1 ? 0 : i];
            output[i] = ScaleProbability(operation, value, Math.Exp(value), scales[scales.Length == 1 ? 0 : i]);
        }
    }

    internal static void AccumulateShapeDerivatives(Operation operation, ReadOnlySpan<double> x, ReadOnlySpan<double> scales,
        ReadOnlySpan<double> upstream, Span<double> dx, Span<double> ds)
    {
        for (var i = 0; i < upstream.Length; i++)
        {
            var j = x.Length == 1 ? 0 : i;
            var k = scales.Length == 1 ? 0 : i;
            var rate = Math.Exp(x[j]);
            if (!dx.IsEmpty)
            {
                var slope = WeightedExp(x[j] - rate, upstream[i], scales[k]);
                dx[j] += operation == Operation.BetaShapeFromCloglogSurvival ? -slope : slope;
            }

            if (!ds.IsEmpty)
            {
                ds[k] += ScaleProbability(operation, x[j], rate, upstream[i]);
            }
        }
    }

    // Below −37, 1 − exp(−r) agrees with r to double precision. Either tail can underflow before scaling.
    private static double ScaleProbability(Operation operation, double x, double rate, double scale) =>
        operation == Operation.BetaShapeFromCloglogSurvival ? GammaFunctions.ScaledExp(-rate, scale, 1)
        : x < -37 ? GammaFunctions.ScaledExp(x, scale, 1) : -scale * BinomialKernels.ExpMinusOne(-rate);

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
        if (x.Length == 1 && upstream.Length > 1)
        {
            // A shared slope can round to zero on every row even when the sum fits. Combine the weights first.
            var successes = new CompensatedSum();
            var misses = new CompensatedSum();
            for (var i = 0; i < upstream.Length; i++)
            {
                successes.Add(upstream[i] * hits[i]);
                misses.Add(upstream[i] * failures[i]);
            }

            // If a weighted count overflows, the individual rows can still give a finite derivative.
            if (double.IsFinite(successes.Value) && double.IsFinite(misses.Value))
            {
                var success = successes.Value == 0 ? 0 : LogSlope(x[0], Math.Exp(x[0]), successes.Value, 1);
                var failure = misses.Value == 0 ? 0 : GammaFunctions.ScaledExp(x[0], misses.Value, 1);
                if (double.IsFinite(success - failure))
                {
                    target[0] += success - failure;
                    return;
                }
            }
        }

        for (var i = 0; i < upstream.Length; i++)
        {
            var j = x.Length == 1 ? 0 : i;
            var rate = Math.Exp(x[j]);
            var success = hits[i] == 0 ? 0 : LogSlope(x[j], rate, upstream[i], hits[i]);
            var failure = failures[i] == 0 ? 0 : WeightedExp(x[j], upstream[i], failures[i]);
            var slope = success - failure;
            if (!double.IsFinite(slope) && hits[i] > 0 && failures[i] > 0)
            {
                // The two terms can cancel enough for their weighted difference to fit even if either term overflows.
                slope = (LogSlope(x[j], rate, 1, hits[i]) - (failures[i] * rate)) * upstream[i];
            }

            target[j] += slope;
        }
    }

    /// <summary>Gets the predictor x at which the probability has these log odds t. Then r = ln(1 + exp(t)).</summary>
    internal static double PredictorAtLogOdds(double logOdds) => logOdds switch
    {
        // Here r agrees with exp(t) to double precision.
        < -37 => logOdds,
        <= 0 => Math.Log(VectorFunctions.LogOnePlus(Math.Exp(logOdds))),
        _ => Math.Log(logOdds + VectorFunctions.LogOnePlus(Math.Exp(-logOdds))),
    };

    // Below −37 the correction to ln(r) is about −r/2, smaller than a rounding error even before r underflows.
    internal static double LogSuccess(double x, double rate) => x < -37 ? x : BinomialKernels.LogOneMinusExp(-rate);

    /// <summary>Gets the slope of the log probability of success.</summary>
    internal static double LogSlope(double x, double rate) => LogSlope(x, rate, 1, 1);

    // r / (exp(r) − 1). For large r the denominator can overflow while the weighted slope still fits.
    private static double LogSlope(double x, double rate, double weight, double count)
    {
        if (rate > 37)
        {
            return WeightedExp(x - rate, weight, count);
        }

        var product = weight * count;
        if (x < -37)
        {
            return product;
        }

        var slope = rate / BinomialKernels.ExpMinusOne(rate);
        return double.IsInfinity(product) ? weight * slope * count : product * slope;
    }

    // If the weight times the count or concentration overflows, give each factor half of the exponent first.
    private static double WeightedExp(double exponent, double weight, double scale)
    {
        var product = weight * scale;
        return double.IsInfinity(product)
            ? GammaFunctions.ScaledExp(exponent / 2, weight, 1) * GammaFunctions.ScaledExp(exponent / 2, scale, 1)
            : GammaFunctions.ScaledExp(exponent, product, 1);
    }
}
