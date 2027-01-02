// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

/// <summary>Says what kind of problem a <see cref="PlotDiagnostic"/> reports. Test this and never the message.</summary>
public enum PlotDiagnosticCode
{
    /// <summary>Invalid data, such as a nonfinite value, a repeated bar category, equal axis limits or a tick format that makes
    /// two labels alike.</summary>
    InvalidData,

    /// <summary>An axis cannot place the type of a layer's values or of its own limits, such as text or categories on a linear
    /// axis, or cannot use its tick format, such as dates on a linear axis.</summary>
    AxisTypeMismatch,

    /// <summary>The page is too small for the titles, axis labels, legend or plot area, or a label of a text layer
    /// goes past its edge. A contour without room for its label has this code too, and does not stop the layout.</summary>
    NotEnoughSpace,

    /// <summary>Typography declined or replaced part of a label.</summary>
    UnsupportedLabel,

    /// <summary>Different values on an axis have rounded to the same position.</summary>
    PrecisionLoss,

    /// <summary>Two titled series use the same kinds of marks and the same dashes, markers or fill patterns.</summary>
    IndistinctSeries,

    /// <summary>The fixed limits of the vertical axis cut a surface, because they leave out at least one of its values.</summary>
    OutsideLimits,

    /// <summary>A label of a text layer overlaps another one or the label of a tick. Both are drawn where they are.</summary>
    OverlappingLabels,

    /// <summary>A connector from a text label to its position cannot be drawn. The label is still drawn.</summary>
    OmittedConnector,
}
