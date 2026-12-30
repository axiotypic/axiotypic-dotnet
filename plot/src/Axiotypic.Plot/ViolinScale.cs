// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

/// <summary>How the widths of the shapes in one violin plot relate to each other.</summary>
public enum ViolinScale
{
    /// <summary>Gives every shape the same area, so the same width means the same density in each category.</summary>
    /// <remarks>The highest density in the layer fills four fifths of its category. A narrow sample makes the others look thin.</remarks>
    EqualArea,

    /// <summary>Gives every shape the same greatest width. Widths in different categories are not comparable.</summary>
    EqualWidth,
}
