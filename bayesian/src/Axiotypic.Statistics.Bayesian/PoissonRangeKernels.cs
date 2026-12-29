// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Bayesian;

internal static class PoissonRangeKernels
{
    internal static void LogProbability(ReadOnlySpan<double> lower, ReadOnlySpan<double> logFactorials,
        ReadOnlySpan<double> upper, ReadOnlySpan<double> rates, ReadOnlySpan<double> logs, Span<double> output)
    {
        // Keep the exact-count calculation for singleton rows and for rates too small to recover their logarithm.
        if (logs.IsEmpty)
        {
            PoissonKernels.LogProbability(lower, logFactorials, rates, output);
        }
        else
        {
            PoissonKernels.LogProbabilityOfLog(lower, logFactorials, rates, logs, output);
        }

        for (var i = 0; i < output.Length; i++)
        {
            var rate = rates[rates.Length == 1 ? 0 : i];
            var lo = lower[i];
            var hi = upper[i];
            if (lo == hi || !(rate > 0) || double.IsPositiveInfinity(rate))
            {
                continue;
            }

            if (UseTails(lo, hi, rate))
            {
                // P(X < lo) and P(X > hi) are the upper and lower gamma tails, respectively.
                var below = lo == 0 ? 0 : Tails(lo, rate).Upper;
                output[i] = VectorFunctions.LogOnePlus(-(below + Tails(hi + 1, rate).Lower));
                continue;
            }

            var mode = Math.Clamp(Math.Floor(rate), lo, hi);
            // Below one the mode is lo and the terms in its log probability all have the same sign.
            // The supplied logarithm also keeps its precision when the rate is subnormal.
            var peak = rate < 1 ? output[i] : LogMass(mode, rate);
            var (others, _) = RelativeWeights(lo, hi, mode, rate);
            output[i] = peak + VectorFunctions.LogOnePlus(others);
        }
    }

    internal static void AccumulateDerivatives(ReadOnlySpan<double> upstream, ReadOnlySpan<double> lower,
        ReadOnlySpan<double> upper, ReadOnlySpan<double> rates, ReadOnlySpan<double> output, bool isLog, Span<double> target)
    {
        for (var i = 0; i < upstream.Length; i++)
        {
            if (upstream[i] == 0)
            {
                continue;
            }

            var row = rates.Length == 1 ? 0 : i;
            var rate = rates[row];
            var lo = lower[i];
            var hi = upper[i];
            if (lo == hi)
            {
                target[row] += isLog ? upstream[i] * (lo - rate) : PoissonKernels.WeightedSlope(upstream[i], lo, rate);
            }
            else if (rate == 0)
            {
                // A range starting at zero includes one, so its right derivative is zero. A finite log rate
                // can round to zero even for a positive lower limit. Its log probability then has slope lo.
                target[row] += upstream[i] * lo;
            }
            else if (UseTails(lo, hi, rate))
            {
                // p'(k) = p(k - 1) - p(k), so the interior terms cancel. This keeps a tiny slope when
                // the conditional mean rounds to the rate.
                var change = (Mass(lo - 1, rate) - Mass(hi, rate)) / Math.Exp(output[i]);
                target[row] += upstream[i] * (isLog ? rate * change : change);
            }
            else
            {
                // For a log rate the slope is the conditional mean minus the rate. Center both at the mode
                // before subtracting, since two large counts can differ by a fraction of an event.
                var mode = Math.Clamp(Math.Floor(rate), lo, hi);
                var (others, moment) = RelativeWeights(lo, hi, mode, rate);
                var change = upstream[i] * ((mode - rate) + (moment / (1 + others)));
                target[row] += isLog ? change : change / rate;
            }
        }
    }

    // When the interval contains the mean and spans at least one standard deviation, its probability is far
    // from zero. Subtracting the two outside tails is then safe even for a range of billions of counts.
    private static bool UseTails(double lo, double hi, double rate) =>
        lo <= rate && rate <= hi && hi - lo >= Math.Sqrt(rate);

    // As in PoissonDistribution, the wait for event k has gamma shape k.
    private static (double Lower, double Upper) Tails(double k, double rate) =>
        GammaFunctions.Tails(2 * k, 2 * rate, GammaFunctions.StirlingError(k), 1);

    private static double Mass(double k, double rate) => k < 0 ? 0 : k == 0 ? Math.Exp(-rate)
        : GammaFunctions.Front(2 * k, 2 * rate, GammaFunctions.StirlingError(k), 1);

    // The deviance form used by PoissonDistribution avoids cancellation between k log(rate) and log(k!).
    // If doubling the rate would overflow, every other term is too small to change it.
    private static double LogMass(double k, double rate) => k == 0 || rate > double.MaxValue / 2 ? -rate
        : -GammaFunctions.HalfScaledDeviance(2 * rate, 2 * k) - GammaFunctions.StirlingError(k)
            - NormalFunctions.LogSqrtTwoPi - (0.5 * Math.Log(k));

    // Give the largest included mass weight one. Each step away multiplies by a ratio at most one, even
    // when every mass would round to zero. Beyond weight 1e-36, even 2^31 terms at distance 2^31 add less
    // than 5e-18 to the first moment. Double indices also allow stepping past int.MaxValue.
    private static (double Others, double Moment) RelativeWeights(double lo, double hi, double mode, double rate)
    {
        var others = new CompensatedSum(0);
        var moment = new CompensatedSum(0);
        var weight = 1.0;
        for (var k = mode; k > lo && weight > 1e-36; k--)
        {
            weight *= k / rate;
            others.Add(weight);
            moment.Add(((k - 1) - mode) * weight);
        }

        weight = 1;
        for (var k = mode + 1; k <= hi && weight > 1e-36; k++)
        {
            weight *= rate / k;
            others.Add(weight);
            moment.Add((k - mode) * weight);
        }

        return (others.Value, moment.Value);
    }
}
