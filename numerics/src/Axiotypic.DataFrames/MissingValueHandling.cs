// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

/// <summary>How a group summary treats missing values. Neither choice removes rows from another summary.</summary>
public enum MissingValueHandling
{
    /// <summary>Return a missing result if any member is missing.</summary>
    Propagate,
    /// <summary>Use only present values. An all-missing group still has a missing result.</summary>
    Omit,
}
