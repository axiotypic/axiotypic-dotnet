// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

/// <summary>The pattern over a filled bar, bin or rectangle.</summary>
/// <remarks>The values are in the order in which Plot gives them to the titled layers of a panel.</remarks>
public enum FillPattern
{
    /// <summary>No pattern.</summary>
    Plain,

    /// <summary>Diagonal lines that rise to the right.</summary>
    RisingLines,

    /// <summary>Diagonal lines that fall to the right.</summary>
    FallingLines,

    /// <summary>Rows of dots.</summary>
    Dots,

    /// <summary>Diagonal lines in both directions.</summary>
    CrossedLines,

    /// <summary>Level lines.</summary>
    HorizontalLines,
}
