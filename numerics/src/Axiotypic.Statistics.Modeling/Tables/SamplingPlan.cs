// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Statistics.Modeling.Tables;

/// <summary>An explicit sampling choice, independent of the observed cell counts.</summary>
/// <remarks>
/// Choose the totals that the study design holds fixed. For example, if each site recruits a
/// set number of participants, the counts of successes and failures must add up to that site's
/// total. Use <see cref="FixedBy"/> with the site axis. With <see cref="FixedTotal"/> only the
/// overall sample size is fixed. With <see cref="Poisson"/> even the grand total can vary.
/// </remarks>
/// <example>
/// Site A has no failures in five trials, so both outcomes are active. Site B has no trials.
/// Site C can only record successes. The three active cells have indices 0, 1 and 5.
/// <code language="csharp">
/// using Axiotypic.Statistics.Modeling.Tables;
///
/// var site = TableAxis.Create("site", new[] { "A", "B", "C" });
/// var result = TableAxis.Create("result", new[] { "fail", "pass" });
/// var mask = CellMask.Create([true, true, true, true, false, true]);
/// var table = CountTable.Create([site, result], [0, 5, 0, 0, 0, 2], mask);
/// var sample = SamplingPlan.FixedBy(site).Apply(table);
/// bool empty = sample.IsEmptyStratum(1);  // true
/// int[] cells = sample.ActiveCells.ToArray();  // [0, 1, 5]
/// </code>
/// <code language="fsharp">
/// open Axiotypic.Statistics.Modeling.Tables
///
/// let site = TableAxis.Create("site", [| "A"; "B"; "C" |])
/// let result = TableAxis.Create("result", [| "fail"; "pass" |])
/// let mask = CellMask.Create([| true; true; true; true; false; true |])
/// let table = CountTable.Create([| site; result |], [| 0L; 5L; 0L; 0L; 0L; 2L |], mask)
/// let sample = SamplingPlan.FixedBy(site).Apply(table)
/// let empty = sample.IsEmptyStratum(1)  // true
/// let cells = sample.ActiveCells.ToArray()  // [| 0; 1; 5 |]
/// </code>
/// </example>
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

    /// <summary>Fixes a separate total for each combination of levels of the selected axes.</summary>
    /// <remarks>A profile is one such combination. Even a single profile may have zero observations.</remarks>
    public static SamplingPlan FixedBy(params TableAxis[] axes) =>
        new(SamplingKind.ProductMultinomial, TableLayout.CopyAxes(axes));

    /// <summary>Computes fixed totals and the active cells in the table's own order.</summary>
    /// <exception cref="ArgumentException">The axes do not match the table, or the grand total
    /// is zero for <see cref="FixedTotal"/>.</exception>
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
