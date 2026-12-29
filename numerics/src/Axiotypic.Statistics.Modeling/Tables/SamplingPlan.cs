// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Statistics.Modeling.Tables;

/// <summary>An explicit sampling choice, independent of the observed cell counts.</summary>
public sealed class SamplingPlan
{
    private SamplingPlan(SamplingKind kind, ImmutableArray<TableAxis> axes)
    {
        Kind = kind;
        FixedAxes = axes;
    }

    /// <summary>Gets the sampling experiment.</summary>
    public SamplingKind Kind { get; }

    /// <summary>Gets the requested conditioning axes. Applying the plan orders them by table position.</summary>
    public IReadOnlyList<TableAxis> FixedAxes { get; }

    /// <summary>Gets the plan for independent Poisson counts.</summary>
    public static SamplingPlan Poisson { get; } = new(SamplingKind.Poisson, []);

    /// <summary>Gets the plan for one multinomial sample with a positive total.</summary>
    public static SamplingPlan FixedTotal { get; } = new(SamplingKind.Multinomial, []);

    /// <summary>Fixes the joint margin of one or more distinct axes, with one sample per profile.</summary>
    /// <remarks>Keep empty profiles even when there is only one profile. Their conditional probabilities are undefined.</remarks>
    public static SamplingPlan FixedBy(params TableAxis[] axes) =>
        new(SamplingKind.ProductMultinomial, TableLayout.CopyAxes(axes));

    /// <summary>Computes fixed totals and the active cells in the table's own order.</summary>
    /// <exception cref="ArgumentException">The conditioning axes disagree with the table or a single fixed total is zero.</exception>
    public TableSample Apply(CountTable table)
    {
        ArgumentNullException.ThrowIfNull(table);
        if (Kind == SamplingKind.Multinomial && table.Total == 0)
            throw new ArgumentException("A single multinomial sample requires a positive total.", nameof(table));

        var positions = table.Layout.Resolve(FixedAxes, nameof(table));
        Array.Sort(positions);
        return new TableSample(table, Kind, positions);
    }
}
