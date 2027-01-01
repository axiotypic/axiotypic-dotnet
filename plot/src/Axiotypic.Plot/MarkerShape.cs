// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

/// <summary>The shape of a point. Every shape covers the same area at the same size.</summary>
/// <remarks>The values are in the order in which Plot gives them to the titled layers of a panel.</remarks>
public enum MarkerShape
{
    /// <summary>A disc.</summary>
    Disc,

    /// <summary>A square with level sides.</summary>
    Square,

    /// <summary>A triangle that points up.</summary>
    Triangle,

    /// <summary>A square that stands on a corner.</summary>
    Diamond,

    /// <summary>A triangle that points down.</summary>
    InvertedTriangle,

    /// <summary>An upright cross with thick arms.</summary>
    Cross,
}
