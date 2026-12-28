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
            for (var mask = 0; mask < means.Length; mask++)
            {
                if ((mask & 4095) == 0)
                {
                    token.ThrowIfCancellationRequested();
                }

                if ((mask & bit) == 0)
                {
                    var weight = weights[BitOperations.PopCount((uint)mask)];
                    var before = means[mask];
                    var after = means[mask | bit];
                    var change = after - before;
                    // Opposite extremes may overflow before weighting even when their contribution fits.
                    if (double.IsFinite(change))
                    {
                        total.Add(change * weight);
                    }
                    else
                    {
                        total.Add(after * weight);
                        total.Add(-before * weight);
                    }

                    // Nearby means can round to the same double. Subtract the low parts separately
                    // so a small change (including its sign) survives that rounding.
                    if (!remainders.IsEmpty)
                    {
                        total.Add((remainders[mask | bit] - remainders[mask]) * weight);
                    }
                }
            }

            contributions[input] = total.DivideBy(contributions.Length);
            if (!double.IsFinite(contributions[input]))
            {
                throw new OverflowException($"Contribution outside the double range for query row {row}, input {input}.");
            }
        }
    }
}
