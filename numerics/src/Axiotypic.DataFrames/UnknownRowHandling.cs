// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

/// <summary>How a filter handles an unknown predicate result.</summary>
public enum UnknownRowHandling
{
    /// <summary>Fail at the first unknown result.</summary>
    Reject,
    /// <summary>Include the row.</summary>
    Keep,
    /// <summary>Leave out the row.</summary>
    Discard,
}
