// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

/// <summary>A total that two margins both determine, with different values.</summary>
public sealed class MarginConflict
{
    internal MarginConflict(int first, int second, IReadOnlyList<TableAxis> axes, IReadOnlyList<int> levels, long firstTotal,
        long secondTotal)
    {
        First = first;
        Second = second;
        Axes = axes;
        Levels = levels;
        FirstTotal = firstTotal;
        SecondTotal = secondTotal;
    }

    /// <summary>Gets the position of one margin in <see cref="MarginProblem.Margins"/>.</summary>
    public int First { get; }

    /// <summary>Gets the position of the other margin.</summary>
    public int Second { get; }

    /// <summary>Gets the axes that both margins have. If there are none, the grand totals differ.</summary>
    public IReadOnlyList<TableAxis> Axes { get; }

    /// <summary>Gets the zero-based level of each shared axis at which the totals differ.</summary>
    public IReadOnlyList<int> Levels { get; }

    /// <summary>Gets the sum from the first margin.</summary>
    public long FirstTotal { get; }

    /// <summary>Gets the sum from the second margin.</summary>
    public long SecondTotal { get; }
}
