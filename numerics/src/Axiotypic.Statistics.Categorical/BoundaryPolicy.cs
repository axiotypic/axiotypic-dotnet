// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical;

/// <summary>How to handle a likelihood whose maximum requires a zero mean.</summary>
public enum BoundaryPolicy
{
    /// <summary>Request a finite fit on the original support.</summary>
    Reject,

    /// <summary>Check the support and refit on a smaller face only with a verified certificate.</summary>
    Extend
}
