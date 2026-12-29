// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.MachineLearning;

/// <summary>A plan for which rows each fold holds out. Create one with <see cref="Splits"/>.</summary>
/// <remarks>
/// No row is held out by more than one fold. Some splits, such as a holdout, have rows that no fold holds out. A split does
/// not change, and any number of runs can use it at the same time.
/// </remarks>
public class ValidationSplit
{
    private readonly Func<int, Philox?, int[]> _assign;
    private readonly Func<int[], ValidationSplit>? _subset;

    internal ValidationSplit(int folds, bool usesSeed, int? rowCount, Func<int, Philox?, int[]> assign,
        Func<int[], ValidationSplit>? subset = null, bool variableTestCount = false)
    {
        Folds = folds;
        UsesSeed = usesSeed;
        VariableTestCount = variableTestCount;
        RowCount = rowCount;
        _assign = assign;
        _subset = subset;
    }

    /// <summary>Gets the number of folds, which is the number of times that a model is fitted. A holdout has one.</summary>
    public int Folds { get; }

    // Whether the run seed affects which rows are held out together.
    internal bool UsesSeed { get; }

    // A grouped holdout can test a different number of rows with each seed.
    internal bool VariableTestCount { get; }

    // The number of labels, or null for a split that suits any number of rows.
    internal int? RowCount { get; }

    // A learning curve must sample whole groups even after the rows have been assigned to folds.
    internal RowLabels? Groups { get; init; }

    // Group and class holdouts must be drawn afresh from the rows of the current fit.
    internal ValidationSplit HoldoutForRows(int sourceCount, int[] rows)
    {
        if (RowCount is { } expected && expected != sourceCount)
        {
            throw new ArgumentException($"The holdout is for {expected} rows, but the data have {sourceCount}.");
        }

        return _subset is null ? this : _subset(rows);
    }

    // A new array with the fold that holds out each row, or NotHeldOut.
    internal int[] Assign(int rows, ulong seed) => _assign(rows, RandomFor(seed));

    internal Philox? RandomFor(ulong seed) =>
        UsesSeed ? PhiloxStreams.Create(seed, RandomStreamOperation.LearningSplit) : null;
}
