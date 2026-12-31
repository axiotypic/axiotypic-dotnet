// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

/// <summary>Says which edge belongs to an interval. A value equal to the other edge belongs to the next interval.</summary>
public enum ClosedSide
{
    /// <summary>An interval holds its lower edge and not its upper edge. With edges 15 and 25, it holds 15 but not 25.</summary>
    Left,

    /// <summary>An interval holds its upper edge and not its lower edge. With edges 15 and 25, it holds 25 but not 15.</summary>
    Right,
}
