// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

/// <summary>Says what kind of problem a <see cref="PlotDiagnostic"/> reports. Test this and never the message.</summary>
public enum PlotDiagnosticCode
{
    /// <summary>A value cannot be drawn. It is infinite, a fit is not finite, or an axis has two equal limits.</summary>
    InvalidData,

    /// <summary>An axis cannot place the type of a layer's values or of its own limits, such as text or categories on a linear
    /// axis.</summary>
    AxisTypeMismatch,

    /// <summary>The page is too small for a title, or for a plot area with at least two labels on each axis.</summary>
    NotEnoughSpace,

    /// <summary>
    /// Two rows of a layer have different values that share a position on the page, because a double cannot tell the positions apart.
    /// The figure is drawn all the same.
    /// </summary>
    PrecisionLoss,
}
