// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

/// <summary>Summaries over rows, independent of any particular column.</summary>
public static class Rows
{
    /// <summary>Counts all rows in each group, including rows with missing entries. Returns integers named count.</summary>
    public static GroupSummary Count() => new("count", static (groups, name) =>
    {
        var counts = new int[groups.Count];
        for (int i = 0; i < counts.Length; i++)
        {
            counts[i] = groups.Positions(i).Length;
        }

        return new ReadOnlySeries<int>(counts, name);
    });
}
