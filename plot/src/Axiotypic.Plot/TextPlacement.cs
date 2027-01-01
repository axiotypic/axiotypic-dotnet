// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

/// <summary>Where a label sits on the page, seen from the position that it names.</summary>
/// <remarks>The sides are those of the page. Reversing an axis moves the position and leaves the label on the same side of it.</remarks>
public enum TextPlacement
{
    /// <summary>Above the position and centered on it. This is the default.</summary>
    Above,

    /// <summary>Below the position and centered on it.</summary>
    Below,

    /// <summary>To the left of the position, at the same height.</summary>
    Left,

    /// <summary>To the right of the position, at the same height.</summary>
    Right,

    /// <summary>In the middle of the position, whatever the distance is.</summary>
    Center,
}
