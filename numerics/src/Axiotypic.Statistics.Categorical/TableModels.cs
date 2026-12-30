// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

internal static class TableModels
{
    // CountTable.OriginalCellMap starts at the original table, which may itself have been projected.
    internal static int[] MarginMap(CountTable table, IReadOnlyList<TableAxis> axes)
    {
        var strides = new Dictionary<TableAxis, int>();
        var stride = 1;
        for (var i = table.Axes.Count - 1; i >= 0; i--)
        {
            strides.Add(table.Axes[i], stride);
            stride *= table.Axes[i].LevelCount;
        }

        var map = new int[table.Counts.Length];
        foreach (var axis in axes)
        {
            var step = strides[axis];
            for (var i = 0; i < map.Length; i++)
                map[i] = map[i] * axis.LevelCount + i / step % axis.LevelCount;
        }

        return map;
    }

    internal static SamplingPlan Plan(TableSample sample) => sample.Kind switch
    {
        SamplingKind.Poisson => SamplingPlan.Poisson,
        SamplingKind.Multinomial => SamplingPlan.FixedTotal,
        _ => SamplingPlan.FixedBy([.. sample.FixedAxes])
    };

    internal static GeneratorSet Generators(IEnumerable<TableTerm> terms) =>
        GeneratorSet.Maximal([.. terms.Where(term => !term.IsIntercept).Select(term => Generator.Of([.. term.Axes]))]);

    internal static LogLinearSpec WithTerms(LogLinearSpec spec, IEnumerable<TableTerm> terms) =>
        LogLinearSpec.Create(spec.Table, Generators(terms), Plan(spec.Sample), spec.Offset, spec.MaxTerms, spec.MaxColumns);

    internal static LogLinearSpec WithCells(LogLinearSpec spec, long[] counts, bool[] support)
    {
        var table = CountTable.Create([.. spec.Table.Axes], counts, CellMask.Create(support, counts.Length), counts.Length);
        return LogLinearSpec.Create(table, Generators(spec.Terms), Plan(spec.Sample), spec.Offset, spec.MaxTerms, spec.MaxColumns);
    }
}
