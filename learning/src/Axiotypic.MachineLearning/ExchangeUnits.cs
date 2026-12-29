// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.MachineLearning;

// The rows or groups that exchange outcomes, and the numbered ways to do it.
internal sealed class ExchangeUnits(int[] unitOfRow, int[] firstRows, int[][] blocks)
{
    // The number of ways to order the units within their blocks, or null if it exceeds the budget. Orders that give
    // equal outcomes to the same rows count separately.
    internal int? Count(int budget)
    {
        var count = 1;
        foreach (var block in blocks)
        {
            for (var i = 2; i <= block.Length; i++)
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

    // The source row of the outcome that each row gets. The digits of an exact permutation's number stand in for the
    // random draws, so number 0 leaves every outcome in place and each order has one number.
    internal int[] SourceRows(int permutation, bool exact, ulong seed)
    {
        var random = exact ? null : PhiloxStreams.Create(seed, RandomStreamOperation.LearningOutcomePermutation, job: permutation);
        var rank = permutation;
        int[] sources = [.. firstRows];
        foreach (var block in blocks)
        {
            for (var i = 1; i < block.Length; i++)
            {
                var offset = random?.NextInt32(i + 1) ?? rank % (i + 1);
                rank /= i + 1;
                var (a, b) = (block[i], block[i - offset]);
                (sources[a], sources[b]) = (sources[b], sources[a]);
            }
        }

        return Array.ConvertAll(unitOfRow, unit => sources[unit]);
    }
}
