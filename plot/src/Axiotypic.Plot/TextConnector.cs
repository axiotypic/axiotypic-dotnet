// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

/// <summary>The line from a text label to its position.</summary>
public enum TextConnector
{
    /// <summary>Do not draw a connector.</summary>
    None,

    /// <summary>Draw a straight line.</summary>
    Line,

    /// <summary>Draw a straight line with an arrowhead at the position.</summary>
    Arrow,
}
