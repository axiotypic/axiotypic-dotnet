// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The different counts of a response, and which of them each row has.</summary>
/// <remarks>
/// Many rows usually share a few counts. A term that depends only on the count and on an input common to every row then
/// needs one calculation for each different count.
/// </remarks>
internal sealed class RepeatedCounts
{
    /// <summary>The most different counts, so that a table of them fits on the stack.</summary>
    internal const int MaximumLength = 256;

    /// <summary>The largest count. The rounding error of the terms that use the table grows with the count.</summary>
    internal const int MaximumCount = 1 << 16;

    // With fewer rows for each count, the table costs about as much as it saves.
    private const int MinimumRowsPerCount = 4;

    private const int MinimumRows = 32;

    private readonly double[] _values;
    private readonly double[] _logFactorials;
    private readonly int[] _places;

    private RepeatedCounts(double[] values, int[] places)
    {
        _values = values;
        _places = places;
        _logFactorials = Array.ConvertAll(values, k => GammaFunctions.LogGamma(k + 1));
    }

    /// <summary>Gets the different counts, from the smallest.</summary>
    internal ReadOnlySpan<double> Values => _values;

    /// <summary>Gets log(k!) for each of the different counts.</summary>
    internal ReadOnlySpan<double> LogFactorials => _logFactorials;

    /// <summary>Returns the different counts, or null if there are too many of them for a table to help.</summary>
    internal static RepeatedCounts? Find(ReadOnlySpan<int> counts)
    {
        if (counts.Length < MinimumRows)
        {
            return null;
        }

        var sorted = counts.ToArray();
        Array.Sort(sorted);
        var distinct = sorted.Distinct().ToArray();
        if (distinct.Length > MaximumLength || distinct.Length > counts.Length / MinimumRowsPerCount
            || distinct[^1] > MaximumCount)
        {
            return null;
        }

        var places = new int[counts.Length];
        for (var i = 0; i < places.Length; i++)
        {
            places[i] = Array.BinarySearch(distinct, counts[i]);
        }

        return new RepeatedCounts(Array.ConvertAll(distinct, k => (double)k), places);
    }

    /// <summary>Writes the entry of a table, with one value for each different count, for consecutive rows.</summary>
    internal void LookUp(ReadOnlySpan<double> table, int first, Span<double> output)
    {
        var places = _places.AsSpan(first, output.Length);
        for (var i = 0; i < places.Length; i++)
        {
            output[i] = table[places[i]];
        }
    }
}
