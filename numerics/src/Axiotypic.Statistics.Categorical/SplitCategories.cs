// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Builds tables of groups and the possible choices within each group.</summary>
/// <remarks>
/// For example, "none", "minor" and "severe" injury can become a first question, whether there was an injury, and a second one,
/// how bad it was. The second question does not arise for "none", so some combinations of the two answers are impossible.
/// </remarks>
public static class SplitCategories
{
    /// <summary>Builds the pair-by-winner table and fixes each pair's total for a Bradley-Terry fit.</summary>
    /// <param name="items">The winner axis. Declare at least two items.</param>
    /// <param name="pairs">One or more distinct unordered pairs. The table copies their counts in the supplied order.</param>
    /// <param name="maxCells">Limit on the number of pairs times the number of items, including impossible cells.</param>
    /// <param name="maxColumns">Limit on the number of pairs plus the number of items minus one.</param>
    /// <returns>A specification for <see cref="LogLinear.Fit(LogLinearSpec)"/>. The first axis has keys
    /// <c>(First, Second)</c> of type <c>(int, int)</c>. Only those two positions on the winner axis are possible.
    /// A zero total leaves the pair in the table but out of the fit.</returns>
    /// <remarks>The winner main effect gives the same odds as <see cref="PairedComparison.BradleyTerry"/>.
    /// This method builds the model even when no finite fit exists.</remarks>
    /// <exception cref="ArgumentException">Invalid or repeated pairs, negative counts or a pair total above
    /// <see cref="int.MaxValue"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An invalid or exceeded size limit.</exception>
    /// <exception cref="NotSupportedException">A pair has ties.</exception>
    public static LogLinearSpec PairWinner(TableAxis items, ReadOnlySpan<PairedComparison> pairs,
        int maxCells = CountTable.DefaultMaxCells, int maxColumns = LogLinearSpec.DefaultMaxColumns)
    {
        ArgumentNullException.ThrowIfNull(items);
        var width = items.LevelCount;
        TableLayout.CheckSize((long)pairs.Length * width, maxCells);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maxColumns, Array.MaxLength);
        if ((long)pairs.Length + width - 1 > maxColumns)
            throw new ArgumentOutOfRangeException(nameof(maxColumns), maxColumns, "The model exceeds the column limit.");
        PairedComparison.ValidateAndCountPlayed(items, pairs, CancellationToken.None);

        var keys = new (int First, int Second)[pairs.Length];
        var counts = new long[pairs.Length * width];
        var support = new bool[counts.Length];
        for (var row = 0; row < pairs.Length; row++)
        {
            var pair = pairs[row];
            keys[row] = (pair.First, pair.Second);
            var first = row * width + pair.First;
            var second = row * width + pair.Second;
            counts[first] = pair.FirstWins;
            counts[second] = pair.SecondWins;
            support[first] = support[second] = true;
        }

        var contests = TableAxis.Create(items.Name == "pair" ? "contest" : "pair", keys);
        var table = CountTable.Create([contests, items], counts, CellMask.Create(support, maxCells), maxCells);
        return LogLinearSpec.Create(table, GeneratorSet.Maximal(Generator.Of(items)), SamplingPlan.FixedBy(contests),
            maxColumns: maxColumns);
    }

    /// <summary>Replaces one axis by two, in the same place.</summary>
    /// <param name="table">The table that has the categories.</param>
    /// <param name="category">The axis to replace. Use the object from <see cref="CountTable.Axes"/>.</param>
    /// <param name="parent">The new axis for the groups. It comes first.</param>
    /// <param name="child">The new axis for the choice within a group. It comes second.</param>
    /// <param name="levels">For each level of <paramref name="category"/>, the zero-based levels of the two new axes. Every pair
    /// must be different.</param>
    /// <param name="maxCells">The largest table to make.</param>
    /// <returns>A new table with the same counts. A cell is impossible if its pair is not in <paramref name="levels"/>, or if it
    /// was impossible in the original.</returns>
    /// <remarks>
    /// The other axes stay the same objects, so a sampling plan that fixes their totals also applies to the new table. The new
    /// table has no map to the original cells or to the rows of a data frame.
    /// </remarks>
    /// <exception cref="ArgumentException">The table does not have the category axis, a new axis has the name of another axis, or
    /// the pairs are too few, too many, repeated or not levels of the new axes.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The new table is larger than the limit.</exception>
    public static CountTable Recode(CountTable table, TableAxis category, TableAxis parent, TableAxis child,
        ReadOnlySpan<(int Parent, int Child)> levels, int maxCells = CountTable.DefaultMaxCells)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(category);
        ArgumentNullException.ThrowIfNull(parent);
        ArgumentNullException.ThrowIfNull(child);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxCells);
        var axes = table.Axes.ToList();
        var position = axes.IndexOf(category);
        if (position < 0)
            throw new ArgumentException("Use an axis of the table.", nameof(category));
        axes.RemoveAt(position);
        if (axes.Exists(axis => axis.Name == parent.Name))
            throw new ArgumentException($"The table already has an axis with the name '{parent.Name}'.", nameof(parent));
        if (child.Name == parent.Name || axes.Exists(axis => axis.Name == child.Name))
            throw new ArgumentException($"The new table would have two axes with the name '{child.Name}'.", nameof(child));

        axes.InsertRange(position, [parent, child]);
        var pairs = (long)parent.LevelCount * child.LevelCount;
        var profiles = table.Counts.Length / category.LevelCount;
        var limit = Math.Min(maxCells, Array.MaxLength);
        if (pairs > limit / profiles)
        {
            throw new ArgumentOutOfRangeException(nameof(maxCells), maxCells,
                $"The new table has {pairs} cells for each of {profiles} combinations of the other axes. The limit is {limit} in all.");
        }

        var targets = FindTargets(category, parent, child, levels);
        var width = (int)pairs;
        var counts = new long[width * profiles];
        var support = new bool[counts.Length];
        var stride = axes.Skip(position + 2).Aggregate(1, (product, axis) => product * axis.LevelCount);
        for (var cell = 0; cell < table.Counts.Length; cell++)
        {
            var (rest, inner) = Math.DivRem(cell, stride);
            var (outer, level) = Math.DivRem(rest, targets.Length);
            var target = (((outer * width) + targets[level]) * stride) + inner;
            counts[target] = table.Counts[cell];
            support[target] = table.Support[cell];
        }

        return CountTable.Create([.. axes], counts, CellMask.Create(support, maxCells), maxCells);
    }

    /// <summary>Splits the deviance of a fit into a part between groups and a part within them.</summary>
    /// <param name="fit">A fit to a table that has the child axis.</param>
    /// <param name="child">The axis to add over. Use the object from the fitted table.</param>
    /// <returns>The deviance of the group totals from the sums of their fitted counts, and the deviance of the cells given their
    /// group totals. They add up to the deviance of the fit.</returns>
    /// <remarks>
    /// <para>
    /// The two parts add up for any fit. The first part is the deviance of a model for the group totals only if that model has
    /// these sums as its fitted counts. This holds, for example, if the model makes the other axes independent of the group and
    /// the choice within it together.
    /// </para>
    /// <para>
    /// This method fits no model and gives no degrees of freedom. To test a part, fit its model on its own table and use the
    /// degrees of freedom of that fit.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException">The fitted table does not have the child axis.</exception>
    public static (double Pooled, double Within) Partition(TableFit fit, TableAxis child)
    {
        ArgumentNullException.ThrowIfNull(fit);
        return Partition(fit.Spec, fit.FittedCounts, child);
    }

    /// <summary>Splits the deviance of a boundary fit into a part between groups and a part within them.</summary>
    /// <param name="fit">A fit to a table that has the child axis.</param>
    /// <param name="child">The axis to add over. Use the object from the fitted table.</param>
    /// <returns>The two parts. They add up to the deviance of the fit, and a forced zero adds nothing to either.</returns>
    /// <inheritdoc cref="Partition(TableFit, TableAxis)" path="/exception"/>
    public static (double Pooled, double Within) Partition(ExtendedTableFit fit, TableAxis child)
    {
        ArgumentNullException.ThrowIfNull(fit);
        return Partition(fit.Spec, fit.FittedCounts, child);
    }

    private static (double Pooled, double Within) Partition(LogLinearSpec spec, ReadOnlySpan<double> means, TableAxis child)
    {
        ArgumentNullException.ThrowIfNull(child);
        var table = spec.Table;
        if (!table.Axes.Contains(child))
            throw new ArgumentException("Use an axis of the fitted table.", nameof(child));

        TableAxis[] kept = [.. table.Axes.Where(axis => axis != child)];
        var groups = TableModels.MarginMap(table, kept);
        var totals = table.Margin(kept);
        var sums = new double[totals.Length];
        foreach (var cell in spec.Sample.ActiveCells)
            sums[groups[cell]] += means[cell];

        double pooled = 0, within = 0;
        for (var i = 0; i < totals.Length; i++)
            pooled += Deviance(totals[i], sums[i]);
        foreach (var cell in spec.Sample.ActiveCells)
        {
            // A fitted count of zero has an observed count of zero, so it adds nothing.
            if (means[cell] > 0)
                within += Deviance(table.Counts[cell], totals[groups[cell]] * (means[cell] / sums[groups[cell]]));
        }

        return (pooled, within);
    }

    private static double Deviance(long count, double mean)
    {
        if (count == 0)
            return 2 * mean;

        // The difference is exact for a mean near the count, and the ratio is better for a much smaller mean.
        var change = (mean - count) / count;
        return 2.0 * count * (change < -0.5 ? change - Math.Log(mean / count) : TableMargins.Loss(change));
    }

    // Gets the position of each original level among the pairs of new levels.
    private static int[] FindTargets(TableAxis category, TableAxis parent, TableAxis child,
        ReadOnlySpan<(int Parent, int Child)> levels)
    {
        if (levels.Length != category.LevelCount)
        {
            throw new ArgumentException($"Expected {category.LevelCount} pairs, one for each level of the category.",
                nameof(levels));
        }

        var targets = new int[levels.Length];
        var seen = new HashSet<int>();
        for (var i = 0; i < targets.Length; i++)
        {
            var (first, second) = levels[i];
            if ((uint)first >= (uint)parent.LevelCount || (uint)second >= (uint)child.LevelCount)
                throw new ArgumentException($"Pair {i} is not a pair of levels of the new axes.", nameof(levels));
            targets[i] = (first * child.LevelCount) + second;
            if (!seen.Add(targets[i]))
                throw new ArgumentException($"Pair {i} repeats an earlier pair.", nameof(levels));
        }

        return targets;
    }
}
