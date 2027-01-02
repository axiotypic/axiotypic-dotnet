// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical;

/// <summary>The procedure that produced a <see cref="SearchTrace"/>.</summary>
public enum SearchMethod
{
    /// <summary>One term at a time, by <see cref="Selection.Stepwise"/>.</summary>
    Stepwise,
    /// <summary>Branches over adequate reductions, by <see cref="Selection.Aitkin"/>.</summary>
    Aitkin,
    /// <summary>Edge deletions that keep the model decomposable, by <see cref="GraphBackward.Wermuth"/>.</summary>
    Wermuth,
    /// <summary>Edge deletions that keep the model graphical, by <see cref="GraphBackward.EdwardsKreiner"/>.</summary>
    EdwardsKreiner
}
