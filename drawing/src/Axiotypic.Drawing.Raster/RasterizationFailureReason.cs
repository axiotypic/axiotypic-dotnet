// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Drawing.Raster;

/// <summary>Says why a <see cref="RasterizationException"/> stopped a picture. Test this and never the message.</summary>
/// <remarks>
/// The README has a table of what to change for each reason. A later version can add reasons, so handle the ones you do not
/// know as a picture that cannot be rendered.
/// </remarks>
public enum RasterizationFailureReason
{
    /// <summary>
    /// Preparing and painting the picture takes too many steps. Draw fewer points or marks. A lower scale can help.
    /// </summary>
    TooManySteps,

    /// <summary>
    /// The outlines have too many edges in total. Draw fewer points, or use longer dashes. A lower scale can help if the
    /// outlines have curves or rounded corners.
    /// </summary>
    TooManyEdges,

    /// <summary>
    /// Filling the pixels takes too much work in total. Draw fewer marks over each other, use simpler outlines or lower the
    /// scale.
    /// </summary>
    TooMuchScanlineWork,

    /// <summary>The picture paints too many marks, counting every copy. Draw fewer. A lower scale does not help.</summary>
    TooManyMarks,

    /// <summary>
    /// One contour of a stroke has too many vertices. Draw it as several contours or with fewer points. A lower scale can
    /// help if the contour has curves.
    /// </summary>
    TooManyVertices,

    /// <summary>Pictures are nested too deep. Put fewer levels inside each other. A lower scale does not help.</summary>
    NestingTooDeep,

    /// <summary>
    /// A curve is too large in pixels to follow closely. Look for a control point far outside the page. A lower scale helps
    /// once the curve is small enough in pixels.
    /// </summary>
    CurveTooLarge,

    /// <summary>
    /// A pen is too wide in pixels to draw its rounded corners or caps. Use a narrower pen. A lower scale helps once the
    /// pen is narrow enough in pixels.
    /// </summary>
    PenTooWide,

    /// <summary>
    /// One contour has too many ends of dashes and gaps, counting those passed to find where the pattern starts. Use longer
    /// dashes or a solid pen. If the pattern itself has very many entries, use an equivalent
    /// <see cref="Pen.DashPhase"/> closer to zero or a shorter pattern that repeats the same way. A lower scale rarely helps.
    /// </summary>
    TooManyDashBoundaries,

    /// <summary>
    /// A dash or gap is so short that adding it to the distance along the line changes nothing. Use longer dashes and gaps or
    /// a solid pen. A lower scale rarely helps. It can on a curve, because the length of the curve's pieces can change.
    /// </summary>
    DashesTooShort,

    /// <summary>
    /// The combined length of a dash pattern does not fit in a <see cref="double"/>. Use shorter dashes and gaps or a solid
    /// pen. A lower scale does not help.
    /// </summary>
    DashPatternTooLong,

    /// <summary>
    /// The combined transform from the inside of a clip to the pixels has no usable inverse. Look for nested pictures that
    /// are made extremely small, large or flat.
    /// </summary>
    ClipNotInvertible,
}
