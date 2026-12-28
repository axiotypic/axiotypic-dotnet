// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

/// <summary>How the category bar and count layers of one panel share each category.</summary>
public enum BarLayout
{
    /// <summary>Draw each series at the center, in paint order. This is the default.</summary>
    Overlay,

    /// <summary>Give each bar layer a place beside the others, in paint order along the category axis.</summary>
    Grouped,

    /// <summary>Add positive and negative contributions separately, starting at zero in each category.</summary>
    Stacked,
}
