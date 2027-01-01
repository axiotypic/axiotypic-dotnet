// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Plot;

/// <summary>Builds a table with one row per complete observation, in the same order as the drawing.</summary>
/// <remarks>A complete row has a position. Another number of the row, such as the one for its color, can still be missing.</remarks>
internal readonly struct CompleteRows(ImmutableArray<RowRun> runs, int length)
{
    private int Count { get; } = runs.Sum(run => run.Length);

    public PreparedColumn<T> Keep<T>(string name, Column<T> column, PreparationCancellation cancellation = default)
        where T : notnull
    {
        cancellation.Check();

        // A missing value can be stored as an ordinary number such as zero, which only its flag tells apart.
        return new(name, Count == length ? column : column.WithValues(Keep(column.Values, cancellation), Present(column, cancellation)));
    }

    public ImmutableArray<T> Keep<T>(ImmutableArray<T> values, PreparationCancellation cancellation = default)
    {
        if (Count == length)
        {
            return values;
        }

        var kept = ImmutableArray.CreateBuilder<T>(Count);
        foreach (var run in runs)
        {
            cancellation.Check();
            kept.AddRange(values.AsSpan(run.Start, run.Length));
        }

        return kept.MoveToImmutable();
    }

    // Returns no flags when every kept row has a value.
    private bool[] Present<T>(Column<T> column, PreparationCancellation cancellation)
        where T : notnull
    {
        bool[] present = [];
        var next = 0;
        foreach (var run in runs)
        {
            for (var row = run.Start; row < run.Start + run.Length; row++, next++)
            {
                cancellation.Check();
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

    public ImmutableArray<int> Omitted(PreparationCancellation cancellation = default)
    {
        if (Count == length)
        {
            return [];
        }

        var rows = ImmutableArray.CreateBuilder<int>(length - Count);
        var next = 0;
        foreach (var run in runs)
        {
            cancellation.Check();
            while (next < run.Start)
            {
                cancellation.Check();
                rows.Add(next++);
            }

            next = run.Start + run.Length;
        }

        while (next < length)
        {
            cancellation.Check();
            rows.Add(next++);
        }

        return rows.MoveToImmutable();
    }

    /// <summary>Lists the source row of each kept row. A reader can ask for this long after preparation, so nothing cancels it.</summary>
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
