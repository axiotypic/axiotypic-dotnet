// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using Axiotypic.Collections.Generic;
using Axiotypic.DataFrames;

namespace Axiotypic.Measurements.Numerics;

/// <summary>A frame of aligned output columns accompanied by their source schemas and row maps.</summary>
public sealed class MeasuredFrame
{
    private MeasuredFrame(ColumnProjection[] columns, ReadOnlyDataFrame data)
    {
        Columns = ImmutableCollectionsMarshal.AsImmutableArray(columns);
        Data = data;
    }

    /// <summary>One projection per variable, in input order.</summary>
    public IReadOnlyList<ColumnProjection> Columns { get; }

    /// <summary>Value series, each followed by its validity series when present.</summary>
    public ReadOnlyDataFrame Data { get; }

    /// <summary>Combines aligned projections, keeping only source rows present in every column.</summary>
    /// <remarks>
    /// Match cases and attempts before projecting. Equal source lengths cannot establish identity.
    /// A row excluded or missing in any input is unselected in every output. The new projections use
    /// <see cref="MissingRowHandling.Reject"/> and retain original source indices. Complete series can share storage.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The array is null.</exception>
    /// <exception cref="ArgumentException">A column is null, a name repeats or the source lengths differ.</exception>
    public static MeasuredFrame CreateCompleteCases(params ColumnProjection[] columns)
    {
        ArgumentNullException.ThrowIfNull(columns);
        if (columns.Length == 0) return FromSnapshot([]);

        ColumnProjection[] snapshot = [.. columns];
        int count = snapshot[0]?.SourceCount ?? 0;
        Span<bool> selected = [];
        foreach (var column in snapshot)
        {
            if (column is null || column.SourceCount != count)
            {
                throw new ArgumentException("Provide columns of the same source length.", nameof(columns));
            }

            // A complete set of inputs can reuse every series without visiting any row.
            if (column.Exclusions.Count == 0 && column.MissingCount == 0) continue;
            if (selected.IsEmpty)
            {
                selected = new bool[count];
                selected.Fill(true);
            }

            foreach (var exclusion in column.Exclusions) selected[exclusion.SourceIndex] = false;
            if (column.Present is not { } present || column.MissingCount == 0) continue;
            for (int i = 0; i < present.Length; i++)
            {
                if (!present[i]) selected[column.SourceIndices[i]] = false;
            }
        }

        var excluded = new List<ProjectionExclusion>();
        for (int i = 0; i < selected.Length; i++)
        {
            if (!selected[i]) excluded.Add(new(i, ExclusionReason.NotSelected));
        }

        var rows = new ProjectionRows(count, excluded, null, MissingRowHandling.Reject, 0);
        for (int i = 0; i < snapshot.Length; i++)
        {
            snapshot[i] = snapshot[i].SelectCompleteCases(selected, rows);
        }

        return FromSnapshot(snapshot);
    }

    /// <summary>Combines projections of an already aligned source population.</summary>
    /// <remarks>Establish matching cases and attempts before projecting. Equal indices alone cannot establish identity.</remarks>
    /// <exception cref="ArgumentNullException">The array is null.</exception>
    /// <exception cref="ArgumentException">A column is null, a name repeats or the row maps differ.</exception>
    public static MeasuredFrame Create(params ColumnProjection[] columns)
    {
        ArgumentNullException.ThrowIfNull(columns);
        return FromSnapshot([.. columns]);
    }

    private static MeasuredFrame FromSnapshot(ColumnProjection[] columns)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        var series = new List<ReadOnlySeries>(columns.Length);
        foreach (var column in columns)
        {
            if (column is null)
            {
                throw new ArgumentException("A projected column is missing.", nameof(columns));
            }

            if (!column.HasSameRowsAs(columns[0]))
            {
                throw new ArgumentException("Columns must select the same source rows in the same order.", nameof(columns));
            }

            Add(column.Output);
            if (column.Present is { } present) Add(present);
        }

        return new MeasuredFrame(columns, new ReadOnlyDataFrame(ReadOnlyListCollection.CreateUnsafe(series)));

        void Add(ReadOnlySeries column)
        {
            if (!names.Add(column.Name!))
            {
                throw new ArgumentException(FormattableString.Invariant($"Output column {series.Count} repeats a name."), nameof(columns));
            }

            series.Add(column);
        }
    }
}
