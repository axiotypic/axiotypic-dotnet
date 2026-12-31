// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

/// <summary>The dashes of a line.</summary>
/// <remarks>The values are in the order in which Plot gives them to the titled layers of a panel.</remarks>
public enum LineDashes
{
    /// <summary>A line without gaps.</summary>
    Solid,

    /// <summary>Short dashes.</summary>
    Dashed,

    /// <summary>Dots.</summary>
    Dotted,

    /// <summary>Long dashes.</summary>
    LongDashed,

    /// <summary>A dash and a dot in turn.</summary>
    DashDot,

    /// <summary>A dash and two dots in turn.</summary>
    DashDotDot,
}
