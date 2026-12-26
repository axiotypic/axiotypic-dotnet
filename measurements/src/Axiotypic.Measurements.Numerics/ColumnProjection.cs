// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using Axiotypic.Collections.Generic;
using Axiotypic.Numerics;

namespace Axiotypic.Measurements.Numerics;

/// <summary>How a selected row without a stored value affects a projection.</summary>
public enum MissingPolicy
{
    /// <summary>Fail at the first missing row.</summary>
    Reject,
    /// <summary>Exclude missing rows and report their original indices.</summary>
    Omit,
    /// <summary>Keep the row with a separate validity bit and a domain-valid default placeholder.</summary>
    Preserve,
}

/// <summary>Whether the output uses the original representation.</summary>
public enum ProjectionPrecision
{
    /// <summary>Every present value retains its stored representation.</summary>
    Exact,
    /// <summary>The caller requested conversion to binary floating point, even if all values happen to fit.</summary>
    Approximate,
}

/// <summary>Why an input row was excluded from the output.</summary>
public enum ExclusionReason
{
    /// <summary>The caller did not select the row.</summary>
    NotSelected,
    /// <summary>The selected row lacked a value and the caller chose to omit it.</summary>
    Missing,
}

/// <summary>An excluded source row. Its original record can carry a more specific missing reason.</summary>
public readonly record struct ProjectionExclusion(int SourceIndex, ExclusionReason Reason);

/// <summary>Companion schema and row mapping for one projected variable.</summary>
public abstract class ColumnProjection
{
    private readonly RowIndices indices;

    internal ColumnProjection(IVariableDefinition definition, ReadOnlySeries output, ProjectionRows rows,
        ProjectionPrecision precision)
    {
        SourceDefinition = definition;
        Output = output;
        Precision = precision;
        MissingPolicy = rows.Policy;
        MissingCount = rows.MissingCount;
        indices = new RowIndices(output.Length, rows.Exclusions);
        // Only this projection owns the list and it never changes after construction.
        Exclusions = ReadOnlyListCollection.CreateUnsafe(rows.Exclusions);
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
    public MissingPolicy MissingPolicy { get; }

    /// <summary>The requested numeric representation.</summary>
    public ProjectionPrecision Precision { get; }

    internal bool HasSameRowsAs(ColumnProjection other) => SourceCount == other.SourceCount && indices.Match(other.indices);

    private sealed class RowIndices : IReadOnlyList<int>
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

        public bool Match(RowIndices other) => Count == other.Count && selected.AsSpan().SequenceEqual(other.selected);

        public IEnumerator<int> GetEnumerator() => (selected ?? Enumerable.Range(0, Count)).GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}

/// <summary>A projected column whose type parameter describes its output values.</summary>
public class ColumnProjection<T> : ColumnProjection where T : notnull, IEquatable<T>
{
    internal ColumnProjection(IVariableDefinition definition, ReadOnlySeries<T> values, ProjectionRows rows,
        ProjectionPrecision precision) : base(definition, values, rows, precision) => Values = values;

    /// <summary>The typed values in output order. Apply the validity mask before reducing a preserved column.</summary>
    public IReadOnlySeries<T> Values { get; }
}

/// <summary>A complete exact series with its typed definition.</summary>
public sealed class MeasuredColumn<T> : ColumnProjection<T> where T : notnull, IEquatable<T>
{
    internal MeasuredColumn(VariableDefinition<T> definition, ReadOnlySeries<T> series)
        : base(definition, series, new ProjectionRows([], null, MissingPolicy.Reject, 0), ProjectionPrecision.Exact) =>
        Definition = definition;

    /// <summary>The definition used to validate every value.</summary>
    public VariableDefinition<T> Definition { get; }

    /// <summary>The validated snapshot, with any declared categories and representable value labels.</summary>
    public IReadOnlySeries<T> Series => Values;
}

internal sealed record ProjectionRows(List<ProjectionExclusion> Exclusions, bool[]? Present,
    MissingPolicy Policy, int MissingCount);
