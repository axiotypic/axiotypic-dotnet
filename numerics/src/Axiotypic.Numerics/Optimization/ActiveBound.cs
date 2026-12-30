// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Optimization;

/// <summary>Which endpoints a parameter equals at the returned point.</summary>
public enum ActiveBound
{
    /// <summary>The parameter is strictly between its bounds.</summary>
    None,

    /// <summary>The parameter equals its lower bound only.</summary>
    Lower,

    /// <summary>The parameter equals its upper bound only.</summary>
    Upper,

    /// <summary>Both bounds are equal and fix the parameter.</summary>
    Fixed,
}
