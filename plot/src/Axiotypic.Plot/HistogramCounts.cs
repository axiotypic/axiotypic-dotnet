// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Plot;

/// <summary>Which rows are in each bin of a histogram.</summary>
/// <param name="Counts">The number of rows in each bin.</param>
/// <param name="Source">The rows of each bin, from the lowest row to the highest.</param>
/// <param name="Below">The number of values below the first edge.</param>
/// <param name="Above">The number of values above the last edge.</param>
internal sealed record HistogramCounts(ImmutableArray<int> Counts, RowSetSource Source, int Below, int Above)
{
    /// <summary>Puts the values of some rows in their bins. None of those values can be missing.</summary>
    /// <remarks>
    /// The values can have another type than the edges, and comparing two types exactly is slow. Sort the values in their own type
    /// first. Then each edge needs only a few exact comparisons to find its place among them.
    /// </remarks>
    public static HistogramCounts Create<T>(
        ImmutableArray<T> values, IEnumerable<int> included, NumberReader<T> reader, ImmutableArray<ExactNumber> edges)
        where T : notnull
    {
        int[] rows = [.. included];
        var sorted = Array.ConvertAll(rows, row => values[row]);
        Array.Sort(sorted, rows);

        // The place of the first value that is not before each edge. A value on the last edge is before it.
        var starts = new int[edges.Length];
        for (var i = 0; i < starts.Length; i++)
        {
            var limit = i == starts.Length - 1 ? 0 : -1;
            starts[i] = FindEnd(i == 0 ? 0 : starts[i - 1], place => reader.ToExact(sorted[place]).CompareTo(edges[i]) <= limit);
        }

        var counts = ImmutableArray.CreateBuilder<int>(edges.Length - 1);
        for (var i = 1; i < starts.Length; i++)
        {
            counts.Add(starts[i] - starts[i - 1]);
            Array.Sort(rows, starts[i - 1], starts[i] - starts[i - 1]);
        }

        return new(
            counts.MoveToImmutable(),
            new([.. starts.Select(start => start - starts[0])], [.. rows.AsSpan(starts[0]..starts[^1])]),
            starts[0],
            rows.Length - starts[^1]);

        // Finds where a run of places that starts at a place ends. Doubling the step first makes many edges cheap.
        int FindEnd(int start, Func<int, bool> isIn)
        {
            var (low, high, step) = (start, sorted.Length, 1);
            while (step < high - low && isIn(low + step))
            {
                low += step + 1;
                step *= 2;
            }

            high = step < high - low ? low + step : high;
            while (low < high)
            {
                var middle = low + ((high - low) / 2);
                (low, high) = isIn(middle) ? (middle + 1, high) : (low, middle);
            }

            return low;
        }
    }

    /// <summary>Returns empty bins, for a layer with a fault.</summary>
    public static HistogramCounts Empty(int count)
    {
        return new([.. new int[count]], new([.. new int[count + 1]], []), 0, 0);
    }

    /// <summary>Returns the density of each bin, rounded once. It is missing, as NaN, when no value is in any bin.</summary>
    public ImmutableArray<double> FindDensities(ImmutableArray<ExactNumber> edges)
    {
        var total = ExactNumber.FromInteger(Source.Rows.Length);
        return ImmutableArray.CreateRange(Counts.Select((count, bin) => total.IsZero
            ? double.NaN
            : (ExactNumber.FromInteger(count) / (total * (edges[bin + 1] - edges[bin]))).ToDouble()));
    }
}
