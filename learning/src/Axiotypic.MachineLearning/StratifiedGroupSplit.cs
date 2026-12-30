// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.MachineLearning;

/// <summary>A split that balances classes subject to keeping whole groups together.</summary>
/// <remarks>
/// Groups with a larger share of any one class come first, then larger groups. Ties follow shuffled order or,
/// without shuffling, first appearance. The split tries to minimize the sum of squared differences between the
/// fraction of each class held out and the requested fraction. It need not find an exact balance.
/// </remarks>
public sealed class StratifiedGroupSplit : ValidationSplit
{
    private readonly StratifiedGroups _data;

    internal StratifiedGroupSplit(int folds, double? share, bool shuffle, RowLabels groups, RowLabels classes)
        : this(new StratifiedGroups(folds, share, shuffle, groups, classes, nameof(groups)))
    {
    }

    private StratifiedGroupSplit(StratifiedGroups data)
        : base(data.Folds, data.Shuffle, data.Rows, (_, random) => data.Draw(random).Assignments,
            rows => new StratifiedGroupSplit(data.ForRows(rows)), variableTestCount: data.Folds == 1 && data.Shuffle)
    {
        _data = data;
        Groups = data.Groups;
    }

    /// <summary>Gets whether the seed decides the order of otherwise tied groups.</summary>
    public bool Shuffle => UsesSeed;

    /// <summary>Returns the assignments and counts that validation uses with this seed, without fitting a model.</summary>
    /// <remarks>Pass the run's seed to inspect the same split again. Neither the split nor its report keeps labels.</remarks>
    /// <param name="seed">Seed of the whole run. Reuse it to reproduce the draw.</param>
    public StratifiedGroupAssignment Draw(ulong seed) => _data.Draw(RandomFor(seed));

    /// <summary>Rebuilds this rule using only the group and class codes of the given training rows.</summary>
    /// <remarks>Pass this method as the inner split builder to <c>Validation.EvaluateSelection</c>.
    /// The new split numbers its rows from zero in the supplied order. It retains no reference to the input list.</remarks>
    /// <param name="rows">Source row indices for the new split, in the desired order.</param>
    /// <exception cref="ArgumentException">An index is out of range or repeated, or too few groups remain.</exception>
    public StratifiedGroupSplit ForRows(IReadOnlyList<int> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        int[] copy = [.. rows];
        var seen = new HashSet<int>(SeededEqualityComparer<int>.Instance);
        foreach (var row in copy)
        {
            if (row < 0 || row >= _data.Rows || !seen.Add(row))
            {
                throw new ArgumentException($"Row {row} is outside the split or occurs more than once.", nameof(rows));
            }
        }

        return new StratifiedGroupSplit(_data.ForRows(copy));
    }
}
