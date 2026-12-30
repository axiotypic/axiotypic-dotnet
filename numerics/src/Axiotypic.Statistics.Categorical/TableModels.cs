// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Rebuilds a model for other cells, and finds the groups of cells that share a total.</summary>
internal static class TableModels
{
    /// <summary>Gets the same model and sampling plan with some more cells made impossible. Their counts must be zero.</summary>
    internal static LogLinearSpec WithoutCells(LogLinearSpec spec, ReadOnlySpan<int> cells)
    {
        var table = CountTable.Create([.. spec.Table.Axes], spec.Table.Counts.ToArray(), Exclude(spec.Table.Support, cells),
            spec.Table.Counts.Length);
        return LogLinearSpec.Create(table, Generators(spec.Terms), Plan(spec.Sample), spec.Offset, spec.MaxTerms, spec.MaxColumns);
    }

    /// <summary>Gets a mask that also excludes the given cells.</summary>
    internal static CellMask Exclude(CellMask support, ReadOnlySpan<int> cells)
    {
        var mask = new bool[support.Length];
        for (var cell = 0; cell < mask.Length; cell++)
            mask[cell] = support[cell];
        foreach (var cell in cells)
            mask[cell] = false;
        return CellMask.Create(mask, mask.Length);
    }

    /// <summary>Gets the position of each cell's total, in the order of <see cref="CountTable.Margin"/> for the kept axes.
    /// </summary>
    internal static int[] MarginMap(CountTable table, IEnumerable<TableAxis> kept)
    {
        var map = new int[table.Counts.Length];
        foreach (var axis in kept)
        {
            var stride = 1;
            for (var i = table.Axes.Count - 1; table.Axes[i] != axis; i--)
                stride *= table.Axes[i].LevelCount;
            for (var cell = 0; cell < map.Length; cell++)
                map[cell] = (map[cell] * axis.LevelCount) + (cell / stride % axis.LevelCount);
        }

        return map;
    }

    private static GeneratorSet Generators(IEnumerable<TableTerm> terms) =>
        GeneratorSet.Maximal([.. terms.Where(term => !term.IsIntercept).Select(term => Generator.Of([.. term.Axes]))]);

    private static SamplingPlan Plan(TableSample sample) => sample.Kind switch
    {
        SamplingKind.Poisson => SamplingPlan.Poisson,
        SamplingKind.Multinomial => SamplingPlan.FixedTotal,
        _ => SamplingPlan.FixedBy([.. sample.FixedAxes]),
    };
}
