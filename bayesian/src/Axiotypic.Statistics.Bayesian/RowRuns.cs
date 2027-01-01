// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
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

    /// <summary>Adds sign × element × factor to the value of each row, as in <see cref="LookupKernels.Add"/>.</summary>
    /// <param name="elements">The values to look up.</param>
    /// <param name="sign">1 or −1.</param>
    /// <param name="indices">The element of every row.</param>
    /// <param name="factor">One factor for each row of the output, one for all of them, or none.</param>
    /// <param name="first">The first row of the output.</param>
    /// <param name="output">The values of consecutive rows.</param>
    internal void Add(ReadOnlySpan<double> elements, double sign, ReadOnlySpan<int> indices, ReadOnlySpan<double> factor,
        int first, Span<double> output)
    {
        var byRow = factor.Length == output.Length;
        var scale = byRow || factor.IsEmpty ? sign : sign * factor[0];
        var run = RunOf(first);
        for (var row = 0; row < output.Length; run++)
        {
            var end = Math.Min(_starts[run + 1] - first, output.Length);
            var value = scale * elements[indices[first + row]];
            var common = new Vector<double>(value);
            if (byRow)
            {
                for (; row <= end - Vector<double>.Count; row += Vector<double>.Count)
                {
                    (new Vector<double>(output[row..]) + (common * new Vector<double>(factor[row..]))).CopyTo(output[row..]);
                }

                for (; row < end; row++)
                {
                    output[row] += value * factor[row];
                }
            }
            else
            {
                for (; row <= end - Vector<double>.Count; row += Vector<double>.Count)
                {
                    (new Vector<double>(output[row..]) + common).CopyTo(output[row..]);
                }

                for (; row < end; row++)
                {
                    output[row] += value;
                }
            }
        }
    }

    /// <summary>Adds the derivative of each row, times the sign and the factor, to the element that it looks up.</summary>
    /// <param name="target">One derivative for each element.</param>
    /// <param name="sign">1 or −1.</param>
    /// <param name="indices">The element of every row.</param>
    /// <param name="upstream">The derivatives of consecutive rows.</param>
    /// <param name="factor">One factor for each of those rows, one for all of them, or none.</param>
    /// <param name="first">The first of those rows.</param>
    internal void Accumulate(Span<double> target, double sign, ReadOnlySpan<int> indices, ReadOnlySpan<double> upstream,
        ReadOnlySpan<double> factor, int first)
    {
        var byRow = factor.Length == upstream.Length;
        var run = RunOf(first);
        for (var row = 0; row < upstream.Length; run++)
        {
            var end = Math.Min(_starts[run + 1] - first, upstream.Length);
            var rows = upstream[row..end];
            // Multiply before the sum. A common factor can bring rows back into range, and can take them out of it.
            target[indices[first + row]] += sign * (factor.IsEmpty ? InterleavedSums.Sum(rows)
                : VectorKernels.SumOfProducts(rows, byRow ? factor[row..end] : factor));
            row = end;
        }
    }

    // Without an exact match the search gives the complement of the next run.
    private int RunOf(int row)
    {
        var run = Array.BinarySearch(_starts, row);
        return run < 0 ? ~run - 1 : run;
    }
}
