// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Plot;

/// <summary>Builds a table with one row per complete observation, in the same order as the drawing.</summary>
internal readonly struct CompleteRows(ImmutableArray<RowRun> runs, int length)
{
    private int Count { get; } = runs.Sum(run => run.Length);

    public PreparedColumn<T> Keep<T>(string name, Column<T> column)
        where T : notnull
    {
        return new(name, Count == length ? column : column.WithValues(Keep(column.Values)));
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
