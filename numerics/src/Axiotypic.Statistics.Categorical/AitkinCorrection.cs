// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical;

/// <summary>How to turn a probability for one term into a probability for all the optional terms of an order.</summary>
public enum AitkinCorrection
{
    /// <summary>Use the same probability at every order.</summary>
    None,
    /// <summary>Use 1 − (1 − probability)ᵏ at an order with k optional terms, as for k independent tests.</summary>
    TermCount
}
