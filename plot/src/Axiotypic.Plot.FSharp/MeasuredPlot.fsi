// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot.FSharp

open Axiotypic.Plot

/// A panel that still knows the F# units of its two axes. MeasuredPlot.toPanel turns it into an ordinary panel.
type MeasuredPanel<[<Measure>] 'X, [<Measure>] 'Y>

/// Makes a panel from values with F# units. A limit in another unit than its axis does not compile.
///
/// Units exist only while the program compiles. A finished panel has none, so nothing checks the units of a layer or an
/// axis that is added to it.
[<RequireQualifiedAccess>]
module MeasuredPlot =
    /// A point for each pair of values. Raises ArgumentException for different lengths.
    val points: x: float<'X> array -> y: float<'Y> array -> MeasuredPanel<'X, 'Y>

    /// A line through the pairs of values, in order. Raises ArgumentException for different lengths.
    val line: x: float<'X> array -> y: float<'Y> array -> MeasuredPanel<'X, 'Y>

    /// A point for each pair of decimal values. Raises ArgumentException for different lengths.
    val pointsDecimal: x: decimal<'X> array -> y: decimal<'Y> array -> MeasuredPanel<'X, 'Y>

    /// A line through the pairs of decimal values, in order. Raises ArgumentException for different lengths.
    val lineDecimal: x: decimal<'X> array -> y: decimal<'Y> array -> MeasuredPanel<'X, 'Y>

    /// Sets the horizontal limits and keeps the title and ticks. Raises ArgumentException for a nonfinite limit
    /// or a lower limit above the upper one.
    val withXLimits: lower: float<'X> -> upper: float<'X> -> panel: MeasuredPanel<'X, 'Y> -> MeasuredPanel<'X, 'Y>

    /// Sets the vertical limits and keeps the title and ticks. Raises ArgumentException for a nonfinite limit
    /// or a lower limit above the upper one.
    val withYLimits: lower: float<'Y> -> upper: float<'Y> -> panel: MeasuredPanel<'X, 'Y> -> MeasuredPanel<'X, 'Y>

    /// Sets decimal limits for the horizontal axis and keeps its title and ticks.
    /// Raises ArgumentOutOfRangeException if the lower limit exceeds the upper one.
    val withXLimitsDecimal:
        lower: decimal<'X> -> upper: decimal<'X> -> panel: MeasuredPanel<'X, 'Y> -> MeasuredPanel<'X, 'Y>

    /// Sets decimal limits for the vertical axis and keeps its title and ticks.
    /// Raises ArgumentOutOfRangeException if the lower limit exceeds the upper one.
    val withYLimitsDecimal:
        lower: decimal<'Y> -> upper: decimal<'Y> -> panel: MeasuredPanel<'X, 'Y> -> MeasuredPanel<'X, 'Y>

    /// Sets tick positions in the horizontal axis's units.
    val withXTicks: values: float<'X> array -> panel: MeasuredPanel<'X, 'Y> -> MeasuredPanel<'X, 'Y>

    /// Sets tick positions in the vertical axis's units.
    val withYTicks: values: float<'Y> array -> panel: MeasuredPanel<'X, 'Y> -> MeasuredPanel<'X, 'Y>

    /// Sets tick positions in the horizontal axis's units with one literal label per position.
    val withXTickLabels:
        values: float<'X> array -> labels: string array -> panel: MeasuredPanel<'X, 'Y> -> MeasuredPanel<'X, 'Y>

    /// Sets tick positions in the vertical axis's units with one literal label per position.
    val withYTickLabels:
        values: float<'Y> array -> labels: string array -> panel: MeasuredPanel<'X, 'Y> -> MeasuredPanel<'X, 'Y>

    /// Sets decimal tick positions in the horizontal axis's units.
    val withXTicksDecimal: values: decimal<'X> array -> panel: MeasuredPanel<'X, 'Y> -> MeasuredPanel<'X, 'Y>

    /// Sets decimal tick positions in the vertical axis's units.
    val withYTicksDecimal: values: decimal<'Y> array -> panel: MeasuredPanel<'X, 'Y> -> MeasuredPanel<'X, 'Y>

    /// Sets decimal tick positions in the horizontal axis's units with one literal label per position.
    val withXTickLabelsDecimal:
        values: decimal<'X> array -> labels: string array -> panel: MeasuredPanel<'X, 'Y> -> MeasuredPanel<'X, 'Y>

    /// Sets decimal tick positions in the vertical axis's units with one literal label per position.
    val withYTickLabelsDecimal:
        values: decimal<'Y> array -> labels: string array -> panel: MeasuredPanel<'X, 'Y> -> MeasuredPanel<'X, 'Y>

    /// Sets minor tick positions in the horizontal axis's units, as Axis.withMinorTicks does. An empty array removes them.
    val withXMinorTicks: values: float<'X> array -> panel: MeasuredPanel<'X, 'Y> -> MeasuredPanel<'X, 'Y>

    /// Sets minor tick positions in the vertical axis's units. An empty array removes them.
    val withYMinorTicks: values: float<'Y> array -> panel: MeasuredPanel<'X, 'Y> -> MeasuredPanel<'X, 'Y>

    /// Sets decimal minor tick positions in the horizontal axis's units. An empty array removes them.
    val withXMinorTicksDecimal: values: decimal<'X> array -> panel: MeasuredPanel<'X, 'Y> -> MeasuredPanel<'X, 'Y>

    /// Sets decimal minor tick positions in the vertical axis's units. An empty array removes them.
    val withYMinorTicksDecimal: values: decimal<'Y> array -> panel: MeasuredPanel<'X, 'Y> -> MeasuredPanel<'X, 'Y>

    /// Clears the horizontal request for major ticks and keeps any minor ones.
    val withAutomaticXTicks: panel: MeasuredPanel<'X, 'Y> -> MeasuredPanel<'X, 'Y>

    /// Clears the vertical request for major ticks and keeps any minor ones.
    val withAutomaticYTicks: panel: MeasuredPanel<'X, 'Y> -> MeasuredPanel<'X, 'Y>

    /// Sets the titles of the horizontal and the vertical axis and keeps their limits. The text is shown as it is, so write
    /// the units in it.
    val withTitles: x: string -> y: string -> panel: MeasuredPanel<'X, 'Y> -> MeasuredPanel<'X, 'Y>

    /// Sets the margins at each end of the horizontal and the vertical axis, as Axis.withMargin does. An axis with fixed limits
    /// keeps them. Raises ArgumentOutOfRangeException for NaN or a number outside 0 to 1.
    val withMargins: x: float -> y: float -> panel: MeasuredPanel<'X, 'Y> -> MeasuredPanel<'X, 'Y>

    /// Gives one unit of each axis the same length on the page, as Panel.withEqualUnits does. Both axes must have the same F#
    /// unit. Pass false to let each axis fill the space again.
    val withEqualUnits: equal: bool -> panel: MeasuredPanel<'U, 'U> -> MeasuredPanel<'U, 'U>

    /// The finished panel. Its values and limits have no units.
    val toPanel: panel: MeasuredPanel<'X, 'Y> -> Panel
