// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.Distributions;

namespace Axiotypic.Numerics.RandomNumbers;

public static partial class RandomSourceExtensions
{
    /// <summary>Draws the log odds of a beta variable without first rounding it to 0 or 1.</summary>
    /// <remarks>
    /// The odds are the ratio of two independent gamma variables. The first shape's variable comes first. The caller
    /// checks that both shapes are positive and finite. The log odds themselves can overflow for tiny shapes.
    /// </remarks>
    internal static double NextBetaLogit(this IRandomSource rng, double alpha, double beta)
    {
        // For shapes this small, adding one rounds to one. Subtract the two log powers of
        // uniforms separately, before division can overflow or hide the gamma deviations.
        if (1.0 + alpha == 1.0 && 1.0 + beta == 1.0)
        {
            var left = NextLogGamma(rng, 1.0);
            var u = rng.NextOpenDouble();
            var right = NextLogGamma(rng, 1.0);
            var v = rng.NextOpenDouble();
            return (left.Deviation - right.Deviation) + LogPowerRatio(u, alpha, v, beta);
        }

        var first = NextLogGamma(rng, alpha);
        var second = NextLogGamma(rng, beta);

        // For large shapes the random parts are smaller than the rounding of either center's logarithm.
        return BetaDensity.LogRatio(second.Center, first.Center - second.Center, first.Center)
            + (first.Deviation - second.Deviation);
    }

    // Compute log(u) / alpha - log(v) / beta with a scale factor no larger than one.
    private static double LogPowerRatio(double u, double alpha, double v, double beta)
    {
        var larger = Math.Max(alpha, beta);
        var smaller = Math.Min(alpha, beta);
        if (smaller > 0.5 * larger)
        {
            // Keep the differences of nearby uniforms and nearby shapes. For alpha <= beta
            // the numerator is log(u / v) + (beta - alpha) / beta * log(v).
            var logRatio = BetaDensity.LogRatio(v, u - v, u);
            var correction = ((beta - alpha) / larger) * Math.Log(alpha <= beta ? v : u);
            return (logRatio + correction) / smaller;
        }

        return alpha < beta
            ? (Math.Log(u) - ((alpha / beta) * Math.Log(v))) / alpha
            : (((beta / alpha) * Math.Log(u)) - Math.Log(v)) / beta;
    }

    /// <summary>
    /// Draws the logarithm of a gamma variable with a positive, finite shape and a scale of one. It is the logarithm
    /// of the center, which is fixed, plus the deviation, which is random.
    /// </summary>
    /// <remarks>
    /// Marsaglia and Tsang (2000), https://doi.org/10.1145/358407.358414. Each try takes a normal value and then a
    /// uniform one. A shape below one takes a further uniform value after the accepted try. The logarithm keeps a
    /// value that is too small for a <see cref="double"/> unless the logarithm itself overflows.
    /// </remarks>
    internal static (double Center, double Deviation) NextLogGamma(this IRandomSource rng, double shape)
    {
        var d = (shape < 1.0 ? shape + 1.0 : shape) - (1.0 / 3.0);
        var c = 1.0 / (3.0 * Math.Sqrt(d));
        while (true)
        {
            var x = NormalDistribution.Standard.Sample(rng);
            var step = c * x;
            var root = 1.0 + step;
            var logUniform = Math.Log(rng.NextOpenDouble());
            if (root <= 0.0)
            {
                continue;
            }

            // The cube less one. Deviance avoids the difference of two numbers close to d.
            var excess = step * (3.0 + (step * (3.0 + step)));
            if (logUniform < (0.5 * x * x) - (d * GammaFunctions.Deviance(excess, root * root * root)))
            {
                var deviation = 3.0 * GammaFunctions.LogOnePlus(step);
                return (d, shape < 1.0 ? deviation + (Math.Log(rng.NextOpenDouble()) / shape) : deviation);
            }
        }
    }
}
