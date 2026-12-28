// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

/// <summary>What the limits of an uncertainty band describe.</summary>
public enum IntervalKind
{
    /// <summary>A confidence interval for the mean response.</summary>
    MeanConfidence,

    /// <summary>A prediction interval for a new observation.</summary>
    Prediction,

    /// <summary>A credible interval from a posterior distribution.</summary>
    Credible,
}
