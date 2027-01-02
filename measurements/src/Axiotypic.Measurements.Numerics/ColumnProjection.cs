// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using Axiotypic.Collections.Generic;
using Axiotypic.DataFrames;

namespace Axiotypic.Measurements.Numerics;

/// <summary>Companion schema and row mapping for one projected variable.</summary>
public abstract class ColumnProjection
{
    private readonly ProjectionRows.RowIndices indices;

    internal ColumnProjection(IVariableDefinition definition, ReadOnlySeries output, ProjectionRows rows,
        ProjectionPrecision precision)
    {
        SourceDefinition = definition;
        Output = output;
        Precision = precision;
        MissingRowHandling = rows.Policy;
        MissingCount = rows.MissingCount;
        indices = rows.Indices;
        Exclusions = rows.Exclusions;
        if (rows.Present is not null)
        {
            Present = new ReadOnlySeries<bool>(rows.Present, output.Name + ".present");
        }
    }

    /// <summary>The original definition, including storage unit, category keys and all display labels.</summary>
    public IVariableDefinition SourceDefinition { get; }

    /// <summary>The value column, whose element type can differ from the source type.</summary>
    public ReadOnlySeries Output { get; }

    /// <summary>Validity bits for Preserve. Ignore every value whose bit is false.</summary>
    public ReadOnlySeries<bool>? Present { get; }

    /// <summary>Zero-based source row index for each output position, in source order.</summary>
    public IReadOnlyList<int> SourceIndices => indices;

    /// <summary>Excluded rows in source order, including rows outside the caller's selection.</summary>
    public IReadOnlyList<ProjectionExclusion> Exclusions { get; }

    /// <summary>Number of source rows before selection and omission.</summary>
    public int SourceCount => indices.Count + Exclusions.Count;

    /// <summary>Number of missing results among selected rows, whether omitted or retained.</summary>
    public int MissingCount { get; }

    /// <summary>The requested treatment of missing results.</summary>
    public MissingRowHandling MissingRowHandling { get; }

    /// <summary>The requested numeric representation.</summary>
    public ProjectionPrecision Precision { get; }

    internal bool HasSameRowsAs(ColumnProjection other) => SourceCount == other.SourceCount && indices.Match(other.indices);

    internal abstract ColumnProjection SelectCompleteCases(ReadOnlySpan<bool> selection, ProjectionRows rows);
}

// Complete cases share one source map across all columns. Take ownership of the exclusions after selection.
internal readonly struct ProjectionRows(int sourceCount, List<ProjectionExclusion> exclusions, bool[]? present,
    MissingRowHandling policy, int missingCount)
{
    public RowIndices Indices { get; } = new(sourceCount - exclusions.Count, exclusions);

    public IReadOnlyList<ProjectionExclusion> Exclusions { get; } = ReadOnlyListCollection.CreateUnsafe(exclusions);

    public bool[]? Present { get; } = present;

    public MissingRowHandling Policy { get; } = policy;

    public int MissingCount { get; } = missingCount;

    internal sealed class RowIndices : IReadOnlyList<int>
    {
        private readonly int[]? selected;

        public RowIndices(int count, List<ProjectionExclusion> exclusions)
        {
            Count = count;
            // Keeping a prefix, including all or none of the rows, leaves the indices unchanged.
            if (exclusions.Count == 0 || exclusions[0].SourceIndex == count) return;

            // Copy each retained run between consecutive exclusions in source order.
            selected = new int[count];
            int source = 0;
            int retained = 0;
            foreach (var exclusion in exclusions)
            {
                while (source < exclusion.SourceIndex) selected[retained++] = source++;
                source++;
            }

            while (retained < count) selected[retained++] = source++;
        }

        public int Count { get; }

        public int this[int index]
        {
            get
            {
                ArgumentOutOfRangeException.ThrowIfNegative(index);
                ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
                return selected is null ? index : selected[index];
            }
        }

        public bool Match(RowIndices other) => ReferenceEquals(this, other)
            || (Count == other.Count && selected.AsSpan().SequenceEqual(other.selected));

        public IEnumerator<int> GetEnumerator() => (selected ?? Enumerable.Range(0, Count)).GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
