// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.RandomNumbers;

public static partial class RandomSourceExtensions
{
    /// <summary>Draws the number of successes in independent trials with a common probability.</summary>
    /// <remarks>
    /// If the expected number of the rarer outcome is at least 10, this follows Algorithm BTRS of
    /// <see href="https://doi.org/10.1080/00949659308811496">Hörmann (1993)</see>. Otherwise it adds up waiting times.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The trial count is negative, or the probability is not between 0
    /// and 1.</exception>
    public static int NextBinomial(this IRandomSource rng, int trials, double probability)
    {
        ArgumentNullException.ThrowIfNull(rng);
        ArgumentOutOfRangeException.ThrowIfNegative(trials);
        if (probability is not (>= 0 and <= 1))
        {
            throw new ArgumentOutOfRangeException(
                nameof(probability), probability, "The probability must be between 0 and 1.");
        }

        if (trials == 0 || probability == 0 || probability == 1)
        {
            return probability == 1 ? trials : 0;
        }

        if (trials == 1)
        {
            return rng.NextDouble() < probability ? 1 : 0;
        }

        // Generate the rarer outcome. Geometric waiting times avoid a loop over every trial.
        var p = Math.Min(probability, 1 - probability);
        var mean = trials * p;
        var count = 0;
        if (mean < 10)
        {
            var logFailure = GammaFunctions.LogOnePlus(-p);
            var remaining = trials;
            while (remaining > 0)
            {
                var skip = Math.Floor(Math.Log(rng.NextOpenDouble()) / logFailure);
                if (skip >= remaining)
                {
                    break;
                }

                remaining -= 1 + (int)skip;
                count++;
            }
        }
        else
        {
            // Hörmann (1993), BTRS, https://doi.org/10.1080/00949659308811496.
            var sd = Math.Sqrt(mean * (1 - p));
            var b = 1.15 + 2.53 * sd;
            var a = -0.0873 + 0.0248 * b + 0.01 * p;
            count = TransformedRejection(rng, mean, a, b, mean + 0.5, (2.83 + 5.1 / b) * sd,
                0.92 - 4.2 / b, trials, Math.Floor((trials + 1.0) * p));
        }

        return probability > 0.5 ? trials - count : count;
    }

    /// <summary>Draws an event count with a mean between zero and <see cref="int.MaxValue"/>.</summary>
    /// <remarks>
    /// For a mean of at least 10, this follows Algorithm PTRS of
    /// <see href="https://doi.org/10.1016/0167-6687(93)90997-4">Hörmann (1993)</see>. Otherwise it adds up waiting times.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The mean is not between zero and <see cref="int.MaxValue"/>.</exception>
    /// <exception cref="OverflowException">The generated count exceeds <see cref="int.MaxValue"/>.</exception>
    public static int NextPoisson(this IRandomSource rng, double mean)
    {
        ArgumentNullException.ThrowIfNull(rng);
        if (mean is not (>= 0 and <= int.MaxValue))
        {
            throw new ArgumentOutOfRangeException(
                nameof(mean), mean, $"The mean must be between 0 and {int.MaxValue}.");
        }

        if (mean < 10)
        {
            // Count arrivals before the end of a unit-rate Poisson process of duration mean.
            var count = 0;
            while (mean > 0 && (mean += Math.Log(rng.NextOpenDouble())) > 0)
            {
                count = checked(count + 1);
            }

            return count;
        }

        // Hörmann (1993), PTRS, https://doi.org/10.1016/0167-6687(93)90997-4.
        var b = 0.931 + 2.53 * Math.Sqrt(mean);
        var a = -0.059 + 0.02483 * b;
        return TransformedRejection(rng, mean, a, b, mean + 0.43, 1.1239 + 1.1328 / (b - 3.4),
            0.9277 - 3.6224 / (b - 2));
    }

    private static int TransformedRejection(IRandomSource rng, double mean, double a, double b,
        double center, double scale, double squeeze, int trials = 0, double mode = 0)
    {
        while (true)
        {
            var u = rng.NextOpenDouble() - 0.5;
            var v = rng.NextOpenDouble();
            var width = 0.5 - Math.Abs(u);
            var k = Math.Floor((2 * a / width + b) * u + center);
            if (k < 0 || (trials != 0 && k > trials))
            {
                continue;
            }

            if (width >= 0.07 && v <= squeeze)
            {
                return checked((int)k);
            }

            var logMass = PoissonLogMass(k, mean);
            if (trials != 0)
            {
                // Two Poisson counts conditional on their sum are binomial. The normalizing
                // constant cancels in the ratio to the mode used by BTRS.
                logMass += PoissonLogMass(trials - k, trials - mean)
                    - PoissonLogMass(mode, mean) - PoissonLogMass(trials - mode, trials - mean);
            }

            if (Math.Log(v * scale / (a / (width * width) + b)) <= logMass)
            {
                return checked((int)k);
            }
        }
    }

    private static double PoissonLogMass(double k, double mean)
        => k == 0 ? -mean : -k * GammaFunctions.Deviance((mean - k) / k, mean / k)
            - 0.5 * Math.Log(2 * Math.PI * k) - GammaFunctions.StirlingError(k);
}
