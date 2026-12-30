// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics;

namespace Axiotypic.Plot;

/// <summary>The scale of the widths in a violin plot, and how to estimate each density.</summary>
public sealed record ViolinOptions
{
    /// <summary>Gets how the widths of the shapes relate. Defaults to <see cref="ViolinScale.EqualArea"/>.</summary>
    /// <remarks>The scale covers one layer. Do not compare widths between layers or panels.</remarks>
    public ViolinScale Scale { get; init; } = ViolinScale.EqualArea;

    /// <summary>Gets the bandwidth, limits and number of points for the density of each category.</summary>
    /// <remarks>
    /// By default a rule chooses a bandwidth for each category from its own values. Set <see cref="KernelDensityOptions.Bandwidth"/>
    /// to use one for all. Set the limits when the quantity has them, such as 0 and 1 for a share. No shape goes beyond them, and
    /// a value outside them fails preparation.
    /// </remarks>
    public KernelDensityOptions Density { get; init; } = new();
}
