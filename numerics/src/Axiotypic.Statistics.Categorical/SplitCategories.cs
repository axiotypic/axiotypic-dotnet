// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Recodes nested categories and separates the deviance within groups from that of the pooled counts.</summary>
public static class SplitCategories
{
    /// <summary>Replaces one axis in place by two. Each old level identifies a distinct pair of new levels.
    /// Other pairs are impossible. The table copies the counts and support and retains no map to the source rows.</summary>
    /// <exception cref="ArgumentException">The axis, pairs, names or resulting size are invalid.</exception>
    public static CountTable Recode(CountTable table, TableAxis category, TableAxis parent, TableAxis child,
        ReadOnlySpan<(int Parent, int Child)> levels, int maxCells = CountTable.DefaultMaxCells)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(category);
        ArgumentNullException.ThrowIfNull(parent);
        ArgumentNullException.ThrowIfNull(child);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxCells);
        var axes = table.Axes.ToList();
        var index = axes.IndexOf(category);
        if (index < 0)
            throw new ArgumentException("Use an axis of the source table.", nameof(category));
        if (levels.Length != category.LevelCount)
            throw new ArgumentException("Supply one pair per original level.", nameof(levels));
        axes[index] = parent;
        axes.Insert(index + 1, child);
        var pairs = (long)parent.LevelCount * child.LevelCount;
        var profiles = table.Counts.Length / category.LevelCount;
        if (pairs > Math.Min(maxCells, Array.MaxLength) / profiles)
            throw new ArgumentOutOfRangeException(nameof(maxCells), $"The split needs {pairs} pairs for each of {profiles} profiles.");
        var seen = new bool[pairs];
        foreach (var (p, c) in levels)
        {
            if ((uint)p >= (uint)parent.LevelCount || (uint)c >= (uint)child.LevelCount || seen[p * child.LevelCount + c])
                throw new ArgumentException("Expected distinct pairs of valid level indices.", nameof(levels));
            seen[p * child.LevelCount + c] = true;
        }

        var stride = axes.Skip(index + 2).Aggregate(1, (size, axis) => size * axis.LevelCount);
        var counts = new long[pairs * profiles];
        var support = new bool[counts.Length];
        for (var i = 0; i < table.Counts.Length; i++)
        {
            var (p, c) = levels[i / stride % levels.Length];
            var target = (i / stride / levels.Length * (int)pairs + p * child.LevelCount + c) * stride + i % stride;
            counts[target] = table.Counts[i];
            support[target] = table.Support[i];
        }

        return CountTable.Create([.. axes], counts, CellMask.Create(support, maxCells), maxCells);
    }

    /// <summary>Partitions a regular fit's deviance by pooling over a child axis. The pooled means are sums
    /// of fitted counts. No model is refitted and no reference distribution is assumed.</summary>
    /// <exception cref="ArgumentException">The child is not an axis of this fit.</exception>
    public static (double Pooled, double Within) Partition(TableFit fit, TableAxis child)
    {
        ArgumentNullException.ThrowIfNull(fit);
        var table = fit.Spec.Table;
        if (!table.Axes.Contains(child))
            throw new ArgumentException("Use an axis of the fitted table.", nameof(child));
        var axes = table.Axes.Where(axis => axis != child).ToArray();
        var map = TableModels.MarginMap(table, axes);
        var counts = table.Margin(axes);
        var means = new double[counts.Length];
        foreach (var cell in fit.Spec.Sample.ActiveCells)
            means[map[cell]] += fit.FittedCounts[cell];
        double pooled = 0, within = 0;
        for (var i = 0; i < counts.Length; i++)
            pooled += Deviance(counts[i], means[i]);
        foreach (var cell in fit.Spec.Sample.ActiveCells)
        {
            var i = map[cell];
            within += Deviance(table.Counts[cell], counts[i] * (fit.FittedCounts[cell] / means[i]));
        }

        return (pooled, within);

        static double Deviance(long count, double mean)
        {
            if (count == 0)
                return 2 * mean;
            var relative = (mean - count) / count;
            var loss = Math.Abs(relative) < 1e-5 ? relative * relative * (0.5 - relative / 3 + relative * relative / 4)
                : relative - Math.Log(mean / count);
            return 2.0 * count * loss;
        }
    }
}
