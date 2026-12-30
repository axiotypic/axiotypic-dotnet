// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical;

/// <summary>What the margins of a table say about the fitted count of one cell.</summary>
public enum CellSupport
{
    /// <summary>The cell is impossible, or it belongs to a profile whose fixed total is zero. No question arises.</summary>
    Inactive,
    /// <summary>The margins allow a positive number here, so the fitted count is positive.</summary>
    Supported,
    /// <summary>The margins allow only zero here, although the cell is possible.</summary>
    ForcedZero,
    /// <summary>The search ended before it could prove either.</summary>
    Unresolved,
}
