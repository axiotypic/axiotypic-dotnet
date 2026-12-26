// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Learning;

/// <summary>A plan for which rows each fold holds out. Create one with <see cref="Splits"/>.</summary>
/// <remarks>
/// No row is held out by more than one fold. A split does not change, and any number of runs can use it at the same time.
/// </remarks>
public sealed class KFoldSplit
{
    private readonly Func<int, Philox?, int[]> _assign;

    internal KFoldSplit(int folds, bool shuffle, int? rowCount, Func<int, Philox?, int[]> assign)
    {
        Folds = folds;
        Shuffle = shuffle;
        RowCount = rowCount;
        _assign = assign;
    }

    /// <summary>Gets the number of folds, which is the number of times that a model is fitted. A holdout has one.</summary>
    public int Folds { get; }

    /// <summary>Gets whether the run seed affects which rows are held out together.</summary>
    public bool Shuffle { get; }

    // The number of labels, or null for a split that suits any number of rows.
    internal int? RowCount { get; }

    // A new array with the fold that holds out each row, or NotHeldOut.
    internal int[] Assign(int rows, ulong seed) =>
        _assign(rows, Shuffle ? PhiloxStreams.Create(seed, RandomStreamOperation.LearningSplit) : null);
}
