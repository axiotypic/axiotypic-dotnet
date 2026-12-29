// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot.FSharp

open System.Numerics
open Axiotypic
open Axiotypic.Plot

/// Makes and changes axes.
[<RequireQualifiedAccess>]
module Axis =
    /// A linear axis that takes its limits from the data.
    val linear: Axis

    /// A linear axis with fixed limits. Raises ArgumentException for an empty range or an infinite limit.
    val linearBetween: domain: Range<'T> -> Axis when 'T :> INumber<'T> and 'T :> IMinMaxValue<'T>

    /// A base-10 logarithmic axis for positive data.
    val log10: Axis

    /// A base-10 logarithmic axis with fixed positive limits.
    val log10Between: domain: Range<'T> -> Axis when 'T :> INumber<'T> and 'T :> IMinMaxValue<'T>

    /// A square-root axis for nonnegative data.
    val squareRoot: Axis

    /// A square-root axis with fixed nonnegative limits.
    val squareRootBetween: domain: Range<'T> -> Axis when 'T :> INumber<'T> and 'T :> IMinMaxValue<'T>

    /// A UTC time axis for DateTimeOffset, UTC DateTime or DateTime64 observations.
    val utc: Axis

    /// A UTC time axis with two increasing instants as its limits.
    val utcBetween:
        start: 'Start -> finish: 'End -> Axis
            when 'Start: struct
            and 'Start: (new: unit -> 'Start)
            and 'Start :> System.ValueType
            and 'End: struct
            and 'End: (new: unit -> 'End)
            and 'End :> System.ValueType

    /// The axis with a title.
    val withTitle: title: string -> axis: Axis -> Axis

    /// The axis with this margin at each end of limits that come from the data. It is a share of the distance between the outermost
    /// values, from 0 to 1, measured along the drawn scale. The default is 0.05, and 0 puts the limits on the outermost values.
    /// It has no effect on fixed limits or categories. Raises ArgumentOutOfRangeException for NaN or a number outside 0 to 1.
    val withMargin: margin: float -> axis: Axis -> Axis

    /// Copies increasing numeric positions in the original units. Use an empty array to hide ticks.
    /// Positions outside the final limits do not appear. The layout culture sets the number labels.
    val withTicks: values: 'T array -> axis: Axis -> Axis when 'T :> INumber<'T>

    /// Copies the positions and a distinct, nonblank literal label for each one.
    val withTickLabels: values: 'T array -> labels: string array -> axis: Axis -> Axis when 'T :> INumber<'T>

    /// Clears this axis's tick request. A shared axis can still take its ticks from another panel.
    val withAutomaticTicks: axis: Axis -> Axis

    /// Makes an axis with one position per category.
    val category: Axis

    /// Returns an axis with the reverse direction.
    val reverse: axis: Axis -> Axis
