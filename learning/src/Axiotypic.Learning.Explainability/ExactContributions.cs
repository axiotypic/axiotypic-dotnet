// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Learning.Explainability;

internal static class ExactContributions
{
    // In a uniform order the number of inputs before j is uniform on 0 through p - 1. Given that count k,
    // each of the binomial(p - 1, k) sets is equally likely. See https://doi.org/10.1515/9781400881970-018.
    internal static double[] Weights(int inputs)
    {
        var weights = new double[inputs];
        long choices = 1;
        for (var k = 0; k < inputs; k++)
        {
            weights[k] = 1.0 / choices;
            choices = choices * (inputs - 1 - k) / (k + 1);
        }

        return weights;
    }

    internal static void Calculate(ReadOnlySpan<double> means, ReadOnlySpan<double> weights,
        Span<double> contributions, int row, CancellationToken token, ReadOnlySpan<double> remainders = default)
    {
        for (var input = 0; input < contributions.Length; input++)
        {
            var bit = 1 << input;
            var total = new CompensatedTotal();
            var correction = 0.0;
            // Set the input bit before incrementing to skip its block, then clear it for the next pair.
            for (var mask = 0; mask < means.Length; mask = ((mask | bit) + 1) & ~bit)
            {
                if ((mask & 4095) == 0)
                {
                    token.ThrowIfCancellationRequested();
                }

                var weight = weights[BitOperations.PopCount((uint)mask)];
                var before = means[mask];
                var after = means[mask | bit];
                var change = after - before;
                // TwoSum recovers the part of the endpoints lost to subtraction. The large changes
                // can cancel later, leaving only that part. See https://doi.org/10.1137/030601818.
                var difference = change - after;
                if (double.IsFinite(difference))
                {
                    total.Add(change * weight);
                    var error = (after - (change - difference)) - (before + difference);
                    correction += error * weight;
                }
                else
                {
                    // Either subtraction can overflow before weighting, even if the average fits.
                    total.Add(after * weight);
                    total.Add(-before * weight);
                }

                // Two nearby subset means can round to the same double before subtraction.
                if (!remainders.IsEmpty)
                {
                    total.Add((remainders[mask | bit] - remainders[mask]) * weight);
                }
            }

            total.Add(correction);
            contributions[input] = total.DivideBy(contributions.Length);
            if (!double.IsFinite(contributions[input]))
            {
                throw new OverflowException($"Contribution outside the double range for query row {row}, input {input}.");
            }
        }
    }
}
