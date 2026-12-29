// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.MachineLearning;

// The rows or groups that exchange outcomes, and the numbered ways to do it.
internal sealed class ExchangeUnits(int[] unitOfRow, int[] firstRows, int[] units, int[] blockEnds)
{
    // The number of ways to order the units within their blocks, or null if it exceeds the budget. Orders that give
    // equal outcomes to the same rows count separately.
    internal int? Count(int budget, OutcomeCancellation cancellation)
    {
        var count = 1;
        var start = 0;
        for (var block = 0; block < blockEnds.Length; block++)
        {
            cancellation.Check(block);
            var size = blockEnds[block] - start;
            start = blockEnds[block];
            for (var i = 2; i <= size; i++)
            {
                // Divide the budget before multiplying so the count never overflows.
                if (count > budget / i)
                {
                    return null;
                }

                count *= i;
            }
        }

        return count;
    }

    internal int[] SourceRows(int permutation, bool exact, ulong seed)
    {
        var sources = Shuffle(permutation, exact, seed, default);
        return Array.ConvertAll(unitOfRow, unit => sources[unit]);
    }

    internal double[] Permute(double[] original, int permutation, bool exact, ulong seed, OutcomeCancellation cancellation)
    {
        var sources = Shuffle(permutation, exact, seed, cancellation);
        cancellation.Check();
        var outcomes = new double[unitOfRow.Length];
        for (var row = 0; row < outcomes.Length; row++)
        {
            cancellation.Visit(OutcomeStep.ExpandRow, row);
            outcomes[row] = original[sources[unitOfRow[row]]];
        }

        return outcomes;
    }

    // The digits of an exact permutation's number stand in for the random draws, so number 0 leaves every
    // outcome in place and each order has one number.
    private int[] Shuffle(int permutation, bool exact, ulong seed, OutcomeCancellation cancellation)
    {
        var random = exact ? null : PhiloxStreams.Create(seed, RandomStreamOperation.LearningOutcomePermutation, job: permutation);
        var rank = permutation;
        cancellation.Check();
        int[] sources = [.. firstRows];
        // Count swaps across blocks. Singletons make no swaps, so also count the blocks themselves.
        var swaps = 0;
        var start = 0;
        for (var block = 0; block < blockEnds.Length; block++)
        {
            cancellation.Visit(OutcomeStep.ShuffleBlock, block);
            var end = blockEnds[block];
            for (var i = start + 1; i < end; i++)
            {
                cancellation.Visit(OutcomeStep.Swap, swaps++);
                var choices = i - start + 1;
                var offset = random?.NextInt32(choices) ?? rank % choices;
                rank /= choices;
                var (a, b) = (units[i], units[i - offset]);
                (sources[a], sources[b]) = (sources[b], sources[a]);
            }

            start = end;
        }

        return sources;
    }
}
