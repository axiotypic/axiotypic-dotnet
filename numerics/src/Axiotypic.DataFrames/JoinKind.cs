// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

/// <summary>Which rows to keep when joining two frames.</summary>
public enum JoinKind
{
    /// <summary>Keep only matching pairs.</summary>
    Inner,
    /// <summary>Also keep each unmatched left row once, with missing right values.</summary>
    Left,
    /// <summary>Keep the left join rows, then each unmatched right row once in right input order.</summary>
    Full,
    /// <summary>Keep every right row in order, with matching left rows in left order or one gap if none match.</summary>
    Right,
}
