// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Statistics.Modeling.Tables;

/// <summary>A hierarchical count model with an explicit sampling design and optional fixed offset.</summary>
public sealed partial class LogLinearSpec
{
    /// <summary>Default limit on distinct terms, including the intercept and the fixed margin.</summary>
    public const int DefaultMaxTerms = 4096;

    /// <summary>Default limit on candidate columns including the intercept, before removing aliases.</summary>
    public const int DefaultMaxColumns = 1024;

    private LogLinearSpec(TableSample sample, Offset? offset, ImmutableArray<TableTerm> terms, int maxTerms, int maxColumns)
    {
        Sample = sample;
        Offset = offset;
        Terms = terms;
        CandidateColumnCount = terms.Sum(term => term.ColumnCount);
        MaxTerms = maxTerms;
        MaxColumns = maxColumns;
    }

    /// <summary>Gets the full table, including excluded cells and empty profiles.</summary>
    public CountTable Table => Sample.Table;

    /// <summary>Gets the bound sampling choice and active cell positions.</summary>
    public TableSample Sample { get; }

    /// <summary>Gets the fixed contributions in full table order, or null for no offset.</summary>
    public Offset? Offset { get; }

    /// <summary>Gets the intercept and all implied terms, by order and then by table position.</summary>
    public IReadOnlyList<TableTerm> Terms { get; }

    /// <summary>Gets the width before rank selection, including any all-zero or dependent columns.</summary>
    public int CandidateColumnCount { get; }

    /// <summary>Gets the term budget for this specification.</summary>
    public int MaxTerms { get; }

    /// <summary>Gets the candidate column budget for this specification.</summary>
    public int MaxColumns { get; }

    /// <summary>Compiles all candidate recipes. With no coding choice the first level is the reference.</summary>
    /// <remarks>Dependent columns remain available. A consumer can obtain one active column at a time.</remarks>
    public TableDesign Compile(CodingOptions? coding = null) => new(this, coding ?? CodingOptions.Treatment);

    /// <summary>Removes one unprotected maximal interaction and retains every proper subset.</summary>
    /// <exception cref="ArgumentException">The term is absent, protected or still implied by a higher interaction.</exception>
    public LogLinearSpec Reduce(Generator term)
    {
        ArgumentNullException.ThrowIfNull(term);
        var positions = Table.Layout.Resolve(term.Axes, nameof(term));
        Array.Sort(positions);
        var selected = Terms.FirstOrDefault(candidate => candidate.AxisIndices.SequenceEqual(positions));
        if (selected is null)
            throw new ArgumentException("The requested term is absent from this model.", nameof(term));
        if (selected.IsProtected)
            throw new ArgumentException("The requested term is required by the fixed sampling margin.", nameof(term));

        // In a closed hierarchy a strict superset implies an immediate parent of size k + 1.
        if (Terms.Any(candidate => candidate.AxisIndices.Count == positions.Length + 1
            && positions.All(candidate.AxisIndices.Contains)))
        {
            throw new ArgumentException("Remove higher interactions that contain this term first.", nameof(term));
        }

        var retained = Terms.Where(candidate => candidate != selected).ToImmutableArray();
        return new LogLinearSpec(Sample, Offset, retained, MaxTerms, MaxColumns);
    }

    /// <summary>Forms the union of the requested hierarchy and every subset of the fixed margin.</summary>
    /// <remarks>Each limit includes the intercept. No numerical design or basis is formed here.</remarks>
    public static LogLinearSpec Create(CountTable table, GeneratorSet terms, SamplingPlan sampling,
        Offset? offset = null, int maxTerms = DefaultMaxTerms, int maxColumns = DefaultMaxColumns)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(terms);
        ArgumentNullException.ThrowIfNull(sampling);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxTerms);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxColumns);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maxTerms, Array.MaxLength);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maxColumns, Array.MaxLength);
        if (offset is not null)
        {
            ArgumentOutOfRangeException.ThrowIfNotEqual(offset.Count, table.Counts.Length, nameof(offset));
            for (var i = 0; i < offset.Count; i++)
            {
                if (!double.IsFinite(offset.Values[i]))
                    throw new ArgumentException($"Expected a finite offset at cell {i}.", nameof(offset));
            }
        }

        var closure = new TableHierarchy(table, maxTerms, maxColumns);
        var fixedAxes = closure.Add(sampling.FixedAxes, nameof(sampling));
        foreach (var generator in terms.Generators)
            closure.Add(generator.Axes, nameof(terms));

        return new LogLinearSpec(sampling.Apply(table), offset, closure.Bind(fixedAxes), maxTerms, maxColumns);
    }
}
