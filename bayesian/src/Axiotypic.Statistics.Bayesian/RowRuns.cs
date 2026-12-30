// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The runs of consecutive rows that look up the same element, as in data sorted by group.</summary>
/// <remarks>
/// The derivative of an element is a sum over the rows that look it up. Added one row at a time to its place in memory,
/// each addition waits for the one before. A run can add its rows several at a time.
/// </remarks>
internal sealed class RowRuns
{
    /// <summary>The fewest rows in a run, on average, that repay a separate sum.</summary>
    internal const int MinimumAverage = 4;

    // The first row of each run, and then the number of rows.
    private readonly int[] _starts;

    private RowRuns(int[] starts) => _starts = starts;

    /// <summary>Returns the runs, or null if they are too short to help.</summary>
    internal static RowRuns? Find(ReadOnlySpan<int> indices)
    {
        var count = 1;
        for (var i = 1; i < indices.Length; i++)
        {
            count += indices[i] == indices[i - 1] ? 0 : 1;
        }

        if (indices.Length < (long)MinimumAverage * count)
        {
            return null;
        }

        var starts = new int[count + 1];
        var next = 1;
        for (var i = 1; i < indices.Length; i++)
        {
            if (indices[i] != indices[i - 1])
            {
                starts[next++] = i;
            }
        }

        starts[^1] = indices.Length;
        return new RowRuns(starts);
    }

    /// <summary>Adds the derivative of each row to the element that it looks up.</summary>
    /// <param name="target">One derivative for each element.</param>
    /// <param name="indices">The element of every row.</param>
    /// <param name="upstream">The derivatives of consecutive rows.</param>
    /// <param name="first">The first of those rows.</param>
    internal void Accumulate(Span<double> target, ReadOnlySpan<int> indices, ReadOnlySpan<double> upstream, int first)
    {
        // Without an exact match the search gives the complement of the next run.
        var run = Array.BinarySearch(_starts, first);
        run = run < 0 ? ~run - 1 : run;
        for (var row = 0; row < upstream.Length; run++)
        {
            var end = Math.Min(_starts[run + 1] - first, upstream.Length);
            target[indices[first + row]] += InterleavedSums.Sum(upstream[row..end]);
            row = end;
        }
    }
}
