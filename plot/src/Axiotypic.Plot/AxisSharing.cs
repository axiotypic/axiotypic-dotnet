// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

/// <summary>Which occupied cells compare positions on a common axis.</summary>
public enum AxisSharing
{
    /// <summary>Each panel chooses its own limits, ticks and margins.</summary>
    Independent,

    /// <summary>Panels in the same row share an axis.</summary>
    Row,

    /// <summary>Panels in the same column share an axis.</summary>
    Column,

    /// <summary>All panels share an axis.</summary>
    Grid,
}
