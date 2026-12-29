// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Trees;

/// <summary>Identifies the last step reported by a boosted tree fit.</summary>
public enum BoostingPhase
{
    /// <summary>The fit has not started.</summary>
    Waiting,

    /// <summary>The fit is preparing the data or computing the starting prediction and any initial scores.</summary>
    Preparing,

    /// <summary>The starting prediction and any initial scores are ready. No tree has completed.</summary>
    InitialPrediction,

    /// <summary>A tree and its prediction updates and any held-out scores are complete.</summary>
    TreeCompleted,
}
