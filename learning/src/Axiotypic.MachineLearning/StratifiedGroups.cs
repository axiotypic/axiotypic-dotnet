// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.MachineLearning;

// All draws share this immutable summary. Each group stores only the classes it contains.
internal sealed class StratifiedGroups
{
    private readonly double? _share;
    private readonly RowLabels _groups;
    private readonly RowLabels _classes;
    private readonly Dictionary<int, int>[] _counts;
    private readonly double[] _largestShare;

    internal StratifiedGroups(int folds, double? share, bool shuffle, RowLabels groups, RowLabels classes,
        string groupParameter)
    {
        if (groups.Codes.Length != classes.Codes.Length)
        {
            throw new ArgumentException($"There are {groups.Codes.Length} group labels and {classes.Codes.Length} class "
                + "labels. Supply one of each per row.", nameof(classes));
        }

        var required = Math.Max(2, folds);
        if (groups.Sizes.Length < required)
        {
            var split = share.HasValue ? "A holdout needs" : $"{folds} folds need";
            throw new ArgumentException($"{split} at least {required} groups, but the rows have {groups.Sizes.Length}.",
                groupParameter);
        }

        Folds = folds;
        Shuffle = shuffle;
        _share = share;
        _groups = groups;
        _classes = classes;
        _counts = new Dictionary<int, int>[groups.Sizes.Length];
        _largestShare = new double[_counts.Length];
        for (var row = 0; row < Rows; row++)
        {
            var group = groups.Codes[row];
            var code = classes.Codes[row];
            var counts = _counts[group] ??= new Dictionary<int, int>(SeededEqualityComparer<int>.Instance);
            var count = counts[code] = counts.GetValueOrDefault(code) + 1;
            _largestShare[group] = Math.Max(_largestShare[group], (double)count / classes.Sizes[code]);
        }
    }

    internal int Rows => _groups.Codes.Length;
    internal RowLabels Groups => _groups;
    internal int Folds { get; }
    internal bool Shuffle { get; }

    internal StratifiedGroups ForRows(int[] rows) =>
        new(Folds, _share, Shuffle,
            RowLabels.Create(Array.ConvertAll(rows, row => _groups.Codes[row]), nameof(rows)),
            RowLabels.Create(Array.ConvertAll(rows, row => _classes.Codes[row]), nameof(rows)), nameof(rows));

    internal StratifiedGroupAssignment Draw(Philox? random)
    {
        // Both sorts are stable. Only groups tied on both keys depend on the shuffled order.
        var order = FoldAssignment.Order(_counts.Length, random)
            .OrderByDescending(group => _largestShare[group])
            .ThenByDescending(group => _groups.Sizes[group]);
        var folds = new StratifiedGroupCounts[Folds];
        for (var i = 0; i < folds.Length; i++)
        {
            folds[i] = new StratifiedGroupCounts(_counts.Length, Rows, _classes.Sizes);
        }

        var assignment = new int[_counts.Length];
        if (_share is { } share)
        {
            Holdout(order, share, folds[0], assignment);
        }
        else
        {
            Divide(order, folds, assignment);
        }

        return new StratifiedGroupAssignment(Array.ConvertAll(_groups.Codes, group => assignment[group]), folds);
    }

    private void Divide(IEnumerable<int> order, StratifiedGroupCounts[] folds, int[] assignment)
    {
        // A fold with no rows of these classes has the smallest possible cost. Visit the smallest
        // folds first to stop there, including when there are as many folds as groups.
        var smallest = new SortedSet<(int Rows, int Fold)>();
        for (var i = 0; i < folds.Length; i++)
        {
            smallest.Add((0, i));
        }

        foreach (var group in order)
        {
            var best = 0;
            var fewestLost = int.MaxValue;
            var leastOverlap = 0.0;
            foreach (var (_, index) in smallest)
            {
                var lost = 0;
                var overlap = 0.0;
                foreach (var (code, count) in _counts[group])
                {
                    var total = _classes.Sizes[code];
                    var heldOut = folds[index].HeldOut(code);
                    if (heldOut > 0 && heldOut + count == total)
                    {
                        lost++;
                    }

                    // For a class with fraction x already here and g in this group, the change
                    // in (x - 1/k)^2 is 2gx plus terms that are the same for every fold.
                    overlap += ((double)count / total) * ((double)heldOut / total);
                }

                // Keep the smaller fold, then the lower index, when the two sums agree to roundoff.
                var margin = Roundoff(_counts[group].Count, leastOverlap + overlap);
                if (lost < fewestLost || (lost == fewestLost && leastOverlap - overlap > margin))
                {
                    best = index;
                    fewestLost = lost;
                    leastOverlap = overlap;
                    if (overlap == 0)
                    {
                        break;
                    }
                }
            }

            if (fewestLost > 0 && Folds == 2 && _classes.Sizes.Length == 2)
            {
                // Each fold would take the last rows of a different class. This group must be
                // the last one and contain both classes. All earlier groups together also
                // contain both classes, so the two sides can each train a classifier.
                for (var i = 0; i < assignment.Length; i++)
                {
                    if (assignment[i] == 1)
                    {
                        assignment[i] = 0;
                        folds[0].AddGroup(_counts[i]);
                    }
                }

                assignment[group] = 1;
                folds[1] = new StratifiedGroupCounts(_counts.Length, Rows, _classes.Sizes);
                folds[1].AddGroup(_counts[group]);
                return;
            }

            assignment[group] = best;
            smallest.Remove((folds[best].TestRows, best));
            folds[best].AddGroup(_counts[group]);
            smallest.Add((folds[best].TestRows, best));
        }
    }

    private void Holdout(IEnumerable<int> order, double share, StratifiedGroupCounts fold, int[] assignment)
    {
        Array.Fill(assignment, FoldAssignment.NotHeldOut);
        var fallback = -1;
        var fewestLost = int.MaxValue;
        var bestChange = 0.0;
        var bestMargin = 0.0;
        foreach (var group in order)
        {
            var lost = 0;
            var change = 0.0;
            var scale = 0.0;
            var anyWorse = false;
            foreach (var (code, count) in _counts[group])
            {
                var total = _classes.Sizes[code];
                var heldOut = fold.HeldOut(code);
                if (heldOut + count == total)
                {
                    lost++;
                }

                // Half the change in squared distance from the requested share of this class.
                var fraction = (double)count / total;
                var midpoint = (heldOut + count * 0.5) / total;
                change += fraction * (midpoint - share);
                scale += fraction * (midpoint + share);
                anyWorse |= midpoint > share;
            }

            var margin = Roundoff(_counts[group].Count, scale);
            // Opposing changes can cancel. When no class gets worse, even a share one step
            // above the midpoint improves the score and needs no allowance for cancellation.
            if (lost == 0 && change < (anyWorse ? -margin : 0))
            {
                assignment[group] = 0;
                fold.AddGroup(_counts[group]);
            }
            else if (fold.TestGroups == 0 && (lost < fewestLost
                || (lost == fewestLost && bestChange - change > bestMargin + margin)))
            {
                // If no group qualifies, take the best single group, first minimizing classes lost.
                fallback = group;
                fewestLost = lost;
                bestChange = change;
                bestMargin = margin;
            }
        }

        if (fold.TestGroups == 0)
        {
            assignment[fallback] = 0;
            fold.AddGroup(_counts[fallback]);
        }
    }

    // Each term uses two divisions, at most one subtraction and a product. Summing n terms
    // adds n - 1 more rounding steps. Use the magnitudes before any cancellation.
    private static double Roundoff(int terms, double scale) =>
        (terms + 3.0) * (Math.BitIncrement(1.0) - 1.0) * scale;
}
