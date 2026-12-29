// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace Axiotypic.MachineLearning.Explainability;

/// <summary>Accumulates the signed subset means for each input and each possible position in an order.</summary>
internal sealed class ExactContributions(int inputs)
{
    private readonly CompensatedTotal[] _totals = new CompensatedTotal[inputs * inputs];

    internal static int Bytes(int inputs) => inputs * inputs * Unsafe.SizeOf<CompensatedTotal>();

    internal void Add(int mask, (double Center, double Remainder) mean)
    {
        // A mixed subset of size k is the score before each absent input in position k,
        // and the score after each present input in position k - 1 (both zero-based).
        var start = BitOperations.PopCount((uint)mask) * inputs;
        for (var input = 0; input < inputs; input++)
        {
            if ((mask & (1 << input)) == 0)
            {
                _totals[start + input].Subtract(mean);
            }
            else
            {
                _totals[start - inputs + input].Add(mean);
            }
        }
    }

    // In a uniform order the number of inputs before j is uniform on 0 through p - 1. Given that count k,
    // each of the binomial(p - 1, k) sets is equally likely. See https://doi.org/10.1515/9781400881970-018.
    internal void Finish((double Center, double Remainder) baseline, double prediction,
        Span<double> contributions, int row)
    {
        for (var input = 0; input < inputs; input++)
        {
            _totals[input].Subtract(baseline);
            _totals[_totals.Length - inputs + input].Add(prediction);
            var total = new CompensatedTotal();
            long choices = 1;
            for (var k = 0; k < inputs; k++)
            {
                // Cancel common scores before dividing. Weighting individual scores can also underflow.
                ref var changes = ref _totals[k * inputs + input];
                var mean = changes.Mean((int)choices);
                if (!double.IsFinite(mean.Center))
                {
                    // Opposite extremes can differ by twice double.MaxValue. Two half changes still fit.
                    mean = changes.Mean((int)(2 * choices));
                    total.Add(mean);
                }

                total.Add(mean);
                choices = choices * (inputs - 1 - k) / (k + 1);
            }

            contributions[input] = Shap.CheckFinite(total.DivideBy(inputs), row, input);
        }

        Array.Clear(_totals);
    }

    // Formula and posterior adapters supply a completed table of subset means.
    internal void Calculate(ReadOnlySpan<double> means, Span<double> contributions, int row, CancellationToken token,
        ReadOnlySpan<double> remainders = default)
    {
        for (var mask = 1; mask < means.Length - 1; mask++)
        {
            token.ThrowIfCancellationRequested();
            Add(mask, (means[mask], remainders.IsEmpty ? 0 : remainders[mask]));
        }

        // The complete subset scores the query once, so only the baseline can have a remainder here.
        Finish((means[0], remainders.IsEmpty ? 0 : remainders[0]), means[^1], contributions, row);
    }
}
