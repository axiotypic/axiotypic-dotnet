// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Learning;

/// <summary>Creates reusable plans for partitioning observations.</summary>
public static class Splits
{
    /// <summary>
    /// Divides the rows into at least two folds, shuffling with the run seed by default.
    /// The first folds receive any extra rows. Without shuffling each fold is contiguous.
    /// </summary>
    public static KFoldSplit KFold(int folds, bool shuffle = true)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(folds, 2);
        return new(folds, shuffle);
    }
}

/// <summary>A specification for holding out every row exactly once.</summary>
public sealed class KFoldSplit
{
    internal KFoldSplit(int folds, bool shuffle)
    {
        Folds = folds;
        Shuffle = shuffle;
    }

    /// <summary>Gets the number of folds.</summary>
    public int Folds { get; }

    /// <summary>Gets whether to shuffle the row indices before assigning the folds.</summary>
    public bool Shuffle { get; }

    internal int HeldOutCount(int rows, int fold) => rows / Folds + (fold < rows % Folds ? 1 : 0);

    internal int[] Assignments(int rows, ulong seed)
    {
        var indices = Enumerable.Range(0, rows).ToArray();
        if (Shuffle)
        {
            PhiloxStreams.Create(seed, RandomStreamOperation.LearningSplit).Shuffle<int>(indices.AsSpan());
        }

        var assignments = new int[rows];
        var offset = 0;
        for (var fold = 0; fold < Folds; fold++)
        {
            var end = offset + HeldOutCount(rows, fold);
            while (offset < end)
            {
                assignments[indices[offset++]] = fold;
            }
        }

        return assignments;
    }
}
