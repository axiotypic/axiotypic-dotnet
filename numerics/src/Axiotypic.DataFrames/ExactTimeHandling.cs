// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

/// <summary>Whether an as-of join can match two rows at the same instant.</summary>
public enum ExactTimeHandling
{
    /// <summary>A right row at the same instant as the left row can match it.</summary>
    Include,
    /// <summary>Only a right row at an earlier instant can match.</summary>
    Exclude,
}
