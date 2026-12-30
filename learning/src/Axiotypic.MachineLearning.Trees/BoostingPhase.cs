// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Trees;

/// <summary>Identifies the most recent step reported by a boosted tree fit.</summary>
/// <remarks>A phase describes progress. The training call itself reports success, cancellation or failure.</remarks>
public enum BoostingPhase
{
    /// <summary>The fit has not started.</summary>
    Waiting,

    /// <summary>The fit is preparing the data or computing the starting prediction and any initial scores.</summary>
    Preparing,

    /// <summary>The starting prediction and any initial scores are ready. No tree has completed.</summary>
    InitialPrediction,

    /// <summary>One more tree has finished updating predictions and any held-out scores.
    /// The fit may continue or later discard this tree.</summary>
    TreeCompleted,
}
