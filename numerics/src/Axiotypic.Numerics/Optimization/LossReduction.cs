// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Optimization;

/// <summary>How to combine per-observation losses and scale their derivatives.</summary>
public enum LossReduction
{
    /// <summary>Divide the loss and every derivative by the number of observations.</summary>
    Mean,

    /// <summary>Sum the losses without scaling the derivatives.</summary>
    Sum,
}
