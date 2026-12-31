// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Plot;

/// <summary>Builds a table with one row per complete observation, in the same order as the drawing.</summary>
/// <remarks>A complete row has a position. Another number of the row, such as the one for its color, can still be missing.</remarks>
internal readonly struct CompleteRows(ImmutableArray<RowRun> runs, int length)
{
    private int Count { get; } = runs.Sum(run => run.Length);

    public PreparedColumn<T> Keep<T>(string name, Column<T> column)
        where T : notnull
    {
        // A missing value can be stored as an ordinary number such as zero, which only its flag tells apart.
        return new(name, Count == length ? column : column.WithValues(Keep(column.Values), Present(column)));
    }

    public ImmutableArray<T> Keep<T>(ImmutableArray<T> values)
    {
        if (Count == length)
        {
            return values;
        }

        var kept = ImmutableArray.CreateBuilder<T>(Count);
        foreach (var run in runs)
        {
            kept.AddRange(values.AsSpan(run.Start, run.Length));
        }

        return kept.MoveToImmutable();
    }

    // Returns no flags when every kept row has a value.
    private bool[] Present<T>(Column<T> column)
        where T : notnull
    {
        bool[] present = [];
        var next = 0;
        foreach (var run in runs)
        {
            for (var row = run.Start; row < run.Start + run.Length; row++, next++)
            {
                if (!column.IsValid(row))
                {
                    if (present.Length == 0)
                    {
                        present = new bool[Count];
                        present.AsSpan().Fill(true);
                    }

                    present[next] = false;
                }
            }
        }

        return present;
    }

    public ImmutableArray<int> Omitted()
    {
        if (Count == length)
        {
            return [];
        }

        var rows = ImmutableArray.CreateBuilder<int>(length - Count);
        var next = 0;
        foreach (var run in runs)
        {
            while (next < run.Start)
            {
                rows.Add(next++);
            }

            next = run.Start + run.Length;
        }

        while (next < length)
        {
            rows.Add(next++);
        }

        return rows.MoveToImmutable();
    }

    public ImmutableArray<ImmutableArray<int>> Sources()
    {
        var rows = ImmutableArray.CreateBuilder<ImmutableArray<int>>(Count);
        foreach (var run in runs)
        {
            for (var row = run.Start; row < run.Start + run.Length; row++)
            {
                rows.Add([row]);
            }
        }

        return rows.MoveToImmutable();
    }
}
