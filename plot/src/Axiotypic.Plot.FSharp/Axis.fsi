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

    /// A base-10 logarithmic axis with fixed limits. Preparation checks that both limits and the data are positive.
    val log10Between: domain: Range<'T> -> Axis when 'T :> INumber<'T> and 'T :> IMinMaxValue<'T>

    /// A square-root axis for nonnegative data.
    val squareRoot: Axis

    /// A square-root axis with fixed limits. Preparation checks that both limits and the data are nonnegative.
    val squareRootBetween: domain: Range<'T> -> Axis when 'T :> INumber<'T> and 'T :> IMinMaxValue<'T>

    /// A UTC time axis for DateTimeOffset, UTC DateTime or DateTime64 observations.
    val utc: Axis

    /// A UTC time axis with two increasing instants as its limits. Raises ArgumentException for an unsupported
    /// instant or a finish that does not follow the start.
    val utcBetween:
        start: 'Start -> finish: 'End -> Axis
            when 'Start: struct
            and 'Start: (new: unit -> 'Start)
            and 'Start :> System.ValueType
            and 'End: struct
            and 'End: (new: unit -> 'End)
            and 'End :> System.ValueType

    /// Sets the axis title. Use an empty string to hide a title inferred from the columns.
    val withTitle: title: string -> axis: Axis -> Axis

    /// Sets the margin as a share of the data range on the drawn scale. The default is 0.05 at each end.
    /// Fixed limits, categories and single values ignore this setting. A baseline at either end gets no margin.
    /// Raises ArgumentOutOfRangeException for NaN or a number outside 0 to 1.
    val withMargin: margin: float -> axis: Axis -> Axis

    /// Copies increasing numeric positions in the original units. Use an empty array to hide ticks.
    /// Positions outside the final limits do not appear. The layout culture sets the number labels.
    val withTicks: values: 'T array -> axis: Axis -> Axis when 'T :> INumber<'T>

    /// Copies the positions and a distinct, nonblank literal label for each one.
    val withTickLabels: values: 'T array -> labels: string array -> axis: Axis -> Axis when 'T :> INumber<'T>

    /// Copies DateTimeOffset, UTC DateTime or DateTime64 positions. They must increase in UTC.
    /// The axis shows calendar labels at the visible positions. An empty array hides ticks.
    val withUtcTicks:
        values: 'T array -> axis: Axis -> Axis when 'T: struct and 'T: (new: unit -> 'T) and 'T :> System.ValueType

    /// Copies the UTC positions and a distinct, nonblank literal label for each one.
    val withUtcTickLabels:
        values: 'T array -> labels: string array -> axis: Axis -> Axis
            when 'T: struct and 'T: (new: unit -> 'T) and 'T :> System.ValueType

    /// Clears this axis's request for major ticks and keeps any minor ones. A shared axis can still take its ticks from
    /// another panel.
    val withAutomaticTicks: axis: Axis -> Axis

    /// Copies increasing numeric positions for minor ticks, which are shorter marks without labels. Use an empty array to
    /// remove them. They change no limits, labels or margins. Preparation rejects a position that withTicks also places.
    /// Where a minor tick meets an automatic major tick, only the major tick shows.
    val withMinorTicks: values: 'T array -> axis: Axis -> Axis when 'T :> INumber<'T>

    /// Writes generated tick labels in a format such as TickFormat.Percent 0 or TickFormat.Date. TickFormat.Automatic
    /// restores the default. Automatic ticks go only where the format does not round a number or cut a date short.
    /// Preparation rejects a number format on a UTC axis, a date or time format on any other axis, and a format on a
    /// category axis or beside literal labels. Panels that share an axis must agree on any format they set.
    val withTickFormat: format: TickFormat -> axis: Axis -> Axis

    /// Pass true to draw a faint line across the plot area at each major tick, or false to hide the lines.
    /// An axis has none by default. Panels that share an axis choose separately.
    val withGridLines: show: bool -> axis: Axis -> Axis

    /// Pass true to draw a faint line across the plot area at each minor tick, or false to hide the lines.
    /// Combine it with withGridLines to draw a line at every tick.
    val withMinorGridLines: show: bool -> axis: Axis -> Axis

    /// Makes an axis with one position per category.
    /// A number without a value label or a declared category shows no trailing zeros after the decimal point and no
    /// sign on a zero. To choose the text, give the series value labels.
    val category: Axis

    /// Returns an axis with the reverse direction.
    val reverse: axis: Axis -> Axis
