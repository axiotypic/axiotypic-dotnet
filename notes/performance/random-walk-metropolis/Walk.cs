// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;

namespace MetropolisTrial;

// Return log density in the supplied coordinates, including any change of variables.
// Negative infinity means zero mass. All other nonfinite results are errors.
internal delegate double LogDensity(ReadOnlySpan<double> position);

internal sealed record Walk(double[][] Coordinates, int Accepted, int Outside)
{
    internal static Walk Run(LogDensity target, ReadOnlySpan<double> start, double scale, int warmup, int draws,
        ulong seed, uint chain, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentOutOfRangeException.ThrowIfNegative(warmup);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(draws);
        if (!double.IsFinite(scale) || scale <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(scale));
        }

        token.ThrowIfCancellationRequested();
        var current = start.ToArray();
        if (current.Length == 0 || Array.Exists(current, x => !double.IsFinite(x)))
        {
            throw new ArgumentException("Supply finite starting coordinates.", nameof(start));
        }

        var logDensity = target(current);
        if (!double.IsFinite(logDensity))
        {
            throw new ArgumentException("Start at a finite log density.", nameof(start));
        }

        var random = new Philox(seed, chain);
        var proposal = new double[current.Length];
        var values = new double[current.Length][];
        for (var j = 0; j < values.Length; j++)
        {
            values[j] = new double[draws];
        }

        var accepted = 0;
        var outside = 0;
        for (var i = -warmup; i < draws; i++)
        {
            token.ThrowIfCancellationRequested();
            for (var j = 0; j < proposal.Length; j++)
            {
                proposal[j] = current[j] + scale * NormalDistribution.Standard.Sample(random);
                if (!double.IsFinite(proposal[j]))
                {
                    throw new ArithmeticException("The proposed coordinate overflowed.");
                }
            }

            var candidate = target(proposal);
            token.ThrowIfCancellationRequested();
            // Draw even for an uphill move or a support rejection to keep replay aligned.
            double uniform;
            do
            {
                uniform = random.NextDouble();
            }
            while (uniform == 0);

            if (Accept(logDensity, candidate, uniform))
            {
                (current, proposal) = (proposal, current);
                logDensity = candidate;
                if (i >= 0)
                {
                    accepted++;
                }
            }
            else if (i >= 0 && double.IsNegativeInfinity(candidate))
            {
                outside++;
            }

            if (i >= 0)
            {
                for (var j = 0; j < current.Length; j++)
                {
                    values[j][i] = current[j];
                }
            }
        }

        return new Walk(values, accepted, outside);
    }

    // For a symmetric proposal the two proposal densities cancel. The current log density is finite.
    internal static bool Accept(double current, double candidate, double uniform)
    {
        if (double.IsNaN(candidate) || double.IsPositiveInfinity(candidate))
        {
            throw new ArithmeticException("The proposed log density is NaN or positive infinity.");
        }

        return Math.Log(uniform) < candidate - current;
    }
}
