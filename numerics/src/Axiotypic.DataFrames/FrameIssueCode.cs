// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

/// <summary>How a frame differs from its schema.</summary>
public enum FrameIssueCode
{
    /// <summary>No column has the required name.</summary>
    Missing,
    /// <summary>Two or more columns have the required name.</summary>
    Ambiguous,
    /// <summary>The column cannot supply the requested element type.</summary>
    WrongType,
    /// <summary>An exact check found a column outside the schema.</summary>
    Unexpected,
}
