// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

/// <summary>Which rows of the left frame to keep.</summary>
public enum JoinKind
{
    /// <summary>Keep only matching pairs.</summary>
    Inner,
    /// <summary>Also keep each unmatched left row once, with missing right values.</summary>
    Left,
}
