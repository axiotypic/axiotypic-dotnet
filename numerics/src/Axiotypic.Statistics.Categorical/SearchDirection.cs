// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical;

/// <summary>Which hierarchical moves to consider.</summary>
public enum SearchDirection
{
    /// <summary>Add terms.</summary>
    Forward,
    /// <summary>Remove terms.</summary>
    Backward,
    /// <summary>Try an addition, then check for removals and repeat until both directions stop.</summary>
    Alternating
}
