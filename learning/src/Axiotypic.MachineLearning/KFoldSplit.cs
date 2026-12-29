// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.MachineLearning;

/// <summary>A specification for holding out every row exactly once.</summary>
public sealed class KFoldSplit : ValidationSplit
{
    internal KFoldSplit(int folds, bool shuffle, int? rowCount, Func<int, Philox?, int[]> assign)
        : base(folds, shuffle, rowCount, assign)
    {
    }

    /// <summary>Gets whether the run seed decides which rows are held out together.</summary>
    public bool Shuffle => UsesSeed;
}
