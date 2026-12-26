// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using Axiotypic.Numerics;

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

    /// <summary>Combines projections of an already aligned source population.</summary>
    /// <remarks>Establish matching cases and attempts before projecting. Equal indices alone cannot establish identity.</remarks>
    /// <exception cref="ArgumentException">A column is null, a name repeats or the row maps differ.</exception>
    public static MeasuredFrame Create(params ColumnProjection[] columns)
    {
        ArgumentNullException.ThrowIfNull(columns);
        var snapshot = (ColumnProjection[])columns.Clone();
        var names = new HashSet<string>(StringComparer.Ordinal);
        var series = new List<ReadOnlySeries>(columns.Length);
        foreach (var column in snapshot)
        {
            if (column is null)
            {
                throw new ArgumentException("A projected column is missing.", nameof(columns));
            }

            if (!column.HasSameRowsAs(snapshot[0]))
            {
                throw new ArgumentException("Columns must select the same source rows in the same order.", nameof(columns));
            }

            Add(column.Output);
            if (column.Present is { } present) Add(present);
        }

        return new MeasuredFrame(snapshot, ReadOnlyDataFrame.Create([.. series]));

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
