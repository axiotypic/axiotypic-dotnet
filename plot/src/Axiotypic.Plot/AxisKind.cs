// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

/// <summary>What values an axis takes and how it spaces them. Each kind has the name of the <see cref="Axis"/> method that makes it.</summary>
public enum AxisKind
{
    /// <summary>Numbers, where equal differences are equally far apart.</summary>
    Linear,

    /// <summary>Positive numbers, where equal ratios are equally far apart.</summary>
    Log10,

    /// <summary>Nonnegative numbers, where equal differences between square roots are equally far apart.</summary>
    SquareRoot,

    /// <summary>Instants, where equal lengths of time are equally far apart.</summary>
    Utc,

    /// <summary>
    /// Ordered or unordered categories, one step apart. A position is a zero-based index in the declared order, or in the order of
    /// first appearance when the data declare none.
    /// </summary>
    Category,
}
