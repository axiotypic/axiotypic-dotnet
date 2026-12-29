// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.MachineLearning;

// Gives each row the number of the fold that holds it out. The order of the random draws is part of the replay format,
// because a seed must give the same folds in a later version. No generator means no shuffling.
internal static class FoldAssignment
{
    internal const int NotHeldOut = -1;

    internal static int[] KFold(int folds, int rows, Philox? random)
    {
        var order = Order(rows, random);
        var assignments = new int[rows];
        var offset = 0;
        for (var fold = 0; fold < folds; fold++)
        {
            var end = offset + rows / folds + (fold < rows % folds ? 1 : 0);
            while (offset < end)
            {
                assignments[order[offset++]] = fold;
            }
        }

        return assignments;
    }

    internal static int[] GroupKFold(int folds, RowLabels groups, Philox? random)
    {
        // The fold with the fewest rows comes first, and the lowest number decides a tie. There are at least as many groups
        // as folds, so every fold gets one.
        var smallest = new PriorityQueue<int, (int Rows, int Fold)>(folds);
        for (var fold = 0; fold < folds; fold++)
        {
            smallest.Enqueue(fold, (0, fold));
        }

        // This sort is stable, so groups of the same size stay in their shuffled order.
        var foldOfGroup = new int[groups.Sizes.Length];
        foreach (var group in Order(groups.Sizes.Length, random).OrderByDescending(group => groups.Sizes[group]))
        {
            _ = smallest.TryDequeue(out var fold, out var size);
            foldOfGroup[group] = fold;
            smallest.Enqueue(fold, (size.Rows + groups.Sizes[group], fold));
        }

        return Array.ConvertAll(groups.Codes, group => foldOfGroup[group]);
    }

    internal static int[] StratifiedKFold(int folds, RowLabels classes, Philox? random)
    {
        // One class follows another, so dealing the rows in turn also keeps the folds the same size.
        var order = OrderByClass(classes, random);
        var assignments = new int[order.Length];
        for (var i = 0; i < order.Length; i++)
        {
            assignments[order[i]] = i % folds;
        }

        return assignments;
    }

    internal static int[] Holdout(double share, int rows, Philox? random) =>
        HoldOutFirst(share, [rows], Order(rows, random));

    internal static int[] StratifiedHoldout(double share, RowLabels classes, Philox? random) =>
        HoldOutFirst(share, classes.Sizes, OrderByClass(classes, random));

    internal static int[] GroupHoldout(double share, RowLabels groups, Philox? random)
    {
        var target = share * groups.Codes.Length;
        var order = Order(groups.Sizes.Length, random);
        var isHeldOut = new bool[order.Length];
        var rows = 0;

        // The last group in this order is not taken if all the others are, so that one is left to train on.
        var remaining = order.Length - 1;
        foreach (var group in order)
        {
            var size = groups.Sizes[group];
            if (remaining > 0 && rows + size - target < target - rows)
            {
                isHeldOut[group] = true;
                rows += size;
                remaining--;
            }
        }

        if (rows == 0)
        {
            var smallest = order.MinBy(group => groups.Sizes[group]);
            isHeldOut[smallest] = true;
            rows = groups.Sizes[smallest];
        }

        // A small group taken first can leave a better holdout on the training side.
        var swap = Math.Abs(groups.Codes.Length - rows - target) < Math.Abs(rows - target);
        return Array.ConvertAll(groups.Codes, group => isHeldOut[group] != swap ? 0 : NotHeldOut);
    }

    // Counts the rows that each fold holds out.
    internal static int[] CountHeldOut(int[] assignments, int folds)
    {
        var counts = new int[folds];
        foreach (var fold in assignments)
        {
            if (fold != NotHeldOut)
            {
                counts[fold]++;
            }
        }

        return counts;
    }

    private static int HoldoutSize(double share, int rows) => Math.Clamp(RoundShare(share, rows), 1, rows - 1);

    // Gets a share of the rows, from 0 to 1, to the nearest row.
    // Compare shares at the midpoint. The product 0.7 × 45 falls just below 31.5, but increasing
    // every product would also round up shares just below a midpoint.
    internal static int RoundShare(double share, int rows)
    {
        var whole = (int)(share * rows);
        return share >= (whole + 0.5) / rows ? whole + 1 : whole;
    }

    // Holds out the first rows of each consecutive part of the order.
    private static int[] HoldOutFirst(double share, int[] sizes, int[] order)
    {
        var assignments = new int[order.Length];
        Array.Fill(assignments, NotHeldOut);
        var start = 0;
        foreach (var size in sizes)
        {
            foreach (var row in order.AsSpan(start, HoldoutSize(share, size)))
            {
                assignments[row] = 0;
            }

            start += size;
        }

        return assignments;
    }

    internal static int[] Order(int count, Philox? random)
    {
        var order = Enumerable.Range(0, count).ToArray();
        random?.Shuffle<int>(order.AsSpan());
        return order;
    }

    // Lists the rows of the first class, then those of the second, and shuffles only within a class.
    private static int[] OrderByClass(RowLabels classes, Philox? random)
    {
        var next = new int[classes.Sizes.Length];
        for (var i = 1; i < next.Length; i++)
        {
            next[i] = next[i - 1] + classes.Sizes[i - 1];
        }

        var order = new int[classes.Codes.Length];
        for (var row = 0; row < order.Length; row++)
        {
            order[next[classes.Codes[row]]++] = row;
        }

        var start = 0;
        foreach (var size in classes.Sizes)
        {
            random?.Shuffle(order.AsSpan(start, size));
            start += size;
        }

        return order;
    }
}
