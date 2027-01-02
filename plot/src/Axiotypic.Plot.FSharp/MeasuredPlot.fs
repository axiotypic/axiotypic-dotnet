// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot.FSharp

open System
open Axiotypic
open Axiotypic.Plot

// Setting an axis on a panel replaces the one that was there. Keep the limits, the titles and the margins apart until the panel
// is finished, so that they can come in any order.
type MeasuredPanel<[<Measure>] 'X, [<Measure>] 'Y> =
    {
        Panel: Panel
        X: Axis voption
        Y: Axis voption
        Titles: struct (string * string) voption
        Margins: struct (float * float) voption
    }

[<RequireQualifiedAccess>]
module MeasuredPlot =
    // Units exist only while the program compiles, so the array is already an ordinary one.
    let private plain (values: float<'U> array) = unbox<float array>(box values)

    let private plainDecimal (values: decimal<'U> array) = unbox<decimal array>(box values)

    let private start (panel: Panel) : MeasuredPanel<'X, 'Y> =
        { Panel = panel; X = ValueNone; Y = ValueNone; Titles = ValueNone; Margins = ValueNone }

    let points (x: float<'X> array) (y: float<'Y> array) : MeasuredPanel<'X, 'Y> =
        Plots.points (plain x) (plain y) |> start

    let line (x: float<'X> array) (y: float<'Y> array) : MeasuredPanel<'X, 'Y> = Plots.line (plain x) (plain y) |> start

    let pointsDecimal (x: decimal<'X> array) (y: decimal<'Y> array) : MeasuredPanel<'X, 'Y> =
        Plots.points (plainDecimal x) (plainDecimal y) |> start

    let lineDecimal (x: decimal<'X> array) (y: decimal<'Y> array) : MeasuredPanel<'X, 'Y> =
        Plots.line (plainDecimal x) (plainDecimal y) |> start

    let private range (lower: 'T) (upper: 'T) : Range<'T> =
        // Keep the checks in the order of Range and Axis, but name the arguments of the measured functions.
        if 'T.IsNaN lower then raise (ArgumentOutOfRangeException(nameof lower, lower, "A limit cannot be NaN."))
        if 'T.IsNaN upper then raise (ArgumentOutOfRangeException(nameof upper, upper, "A limit cannot be NaN."))
        ArgumentOutOfRangeException.ThrowIfGreaterThan(lower, upper, nameof lower)
        if not ('T.IsFinite lower) then invalidArg (nameof lower) "A limit must be finite."
        if not ('T.IsFinite upper) then invalidArg (nameof upper) "A limit must be finite."

        Range<'T>(lower, upper)

    let private limits previous lower upper =
        let axis = Axis.linearBetween (range lower upper)

        match previous with
        | ValueNone -> ValueSome axis
        | ValueSome source -> ValueSome(axis.WithTicksFrom source)

    let withXLimits (lower: float<'X>) (upper: float<'X>) (panel: MeasuredPanel<'X, 'Y>) : MeasuredPanel<'X, 'Y> =
        { panel with X = limits panel.X (float lower) (float upper) }

    let withYLimits (lower: float<'Y>) (upper: float<'Y>) (panel: MeasuredPanel<'X, 'Y>) : MeasuredPanel<'X, 'Y> =
        { panel with Y = limits panel.Y (float lower) (float upper) }

    let withXLimitsDecimal
        (lower: decimal<'X>)
        (upper: decimal<'X>)
        (panel: MeasuredPanel<'X, 'Y>)
        : MeasuredPanel<'X, 'Y> =
        { panel with X = limits panel.X (decimal lower) (decimal upper) }

    let withYLimitsDecimal
        (lower: decimal<'Y>)
        (upper: decimal<'Y>)
        (panel: MeasuredPanel<'X, 'Y>)
        : MeasuredPanel<'X, 'Y> =
        { panel with Y = limits panel.Y (decimal lower) (decimal upper) }

    let private change setting axis = ValueSome(setting (ValueOption.defaultValue Axis.linear axis))

    let withXTicks (values: float<'X> array) (panel: MeasuredPanel<'X, 'Y>) =
        { panel with X = change (Axis.withTicks (plain values)) panel.X }

    let withYTicks (values: float<'Y> array) (panel: MeasuredPanel<'X, 'Y>) =
        { panel with Y = change (Axis.withTicks (plain values)) panel.Y }

    let withXTickLabels (values: float<'X> array) labels (panel: MeasuredPanel<'X, 'Y>) =
        { panel with X = change (Axis.withTickLabels (plain values) labels) panel.X }

    let withYTickLabels (values: float<'Y> array) labels (panel: MeasuredPanel<'X, 'Y>) =
        { panel with Y = change (Axis.withTickLabels (plain values) labels) panel.Y }

    let withXTicksDecimal (values: decimal<'X> array) (panel: MeasuredPanel<'X, 'Y>) =
        { panel with X = change (Axis.withTicks (plainDecimal values)) panel.X }

    let withYTicksDecimal (values: decimal<'Y> array) (panel: MeasuredPanel<'X, 'Y>) =
        { panel with Y = change (Axis.withTicks (plainDecimal values)) panel.Y }

    let withXTickLabelsDecimal (values: decimal<'X> array) labels (panel: MeasuredPanel<'X, 'Y>) =
        { panel with X = change (Axis.withTickLabels (plainDecimal values) labels) panel.X }

    let withYTickLabelsDecimal (values: decimal<'Y> array) labels (panel: MeasuredPanel<'X, 'Y>) =
        { panel with Y = change (Axis.withTickLabels (plainDecimal values) labels) panel.Y }

    // An axis with neither limits nor ticks must still be able to inherit a shared scale.
    let private unlessDefault axis = axis |> ValueOption.filter ((<>) Axis.linear)

    let private minor values axis = change (Axis.withMinorTicks values) axis |> unlessDefault

    let withXMinorTicks (values: float<'X> array) (panel: MeasuredPanel<'X, 'Y>) =
        { panel with X = minor (plain values) panel.X }

    let withYMinorTicks (values: float<'Y> array) (panel: MeasuredPanel<'X, 'Y>) =
        { panel with Y = minor (plain values) panel.Y }

    let withXMinorTicksDecimal (values: decimal<'X> array) (panel: MeasuredPanel<'X, 'Y>) =
        { panel with X = minor (plainDecimal values) panel.X }

    let withYMinorTicksDecimal (values: decimal<'Y> array) (panel: MeasuredPanel<'X, 'Y>) =
        { panel with Y = minor (plainDecimal values) panel.Y }

    let private automatic axis = axis |> ValueOption.map Axis.withAutomaticTicks |> unlessDefault

    let withAutomaticXTicks (panel: MeasuredPanel<'X, 'Y>) = { panel with X = automatic panel.X }

    let withAutomaticYTicks (panel: MeasuredPanel<'X, 'Y>) = { panel with Y = automatic panel.Y }

    let withTitles (x: string) (y: string) (panel: MeasuredPanel<'X, 'Y>) : MeasuredPanel<'X, 'Y> =
        ArgumentNullException.ThrowIfNull(x, nameof x)
        ArgumentNullException.ThrowIfNull(y, nameof y)

        { panel with Titles = ValueSome(struct (x, y)) }

    let withMargins (x: float) (y: float) (panel: MeasuredPanel<'X, 'Y>) : MeasuredPanel<'X, 'Y> =
        // Check here and not in toPanel, so that the call with the bad argument fails.
        let check name margin =
            if not (margin >= 0. && margin <= 1.) then
                raise (ArgumentOutOfRangeException(name, margin, "The margin of an axis must be from 0 to 1."))

        check (nameof x) x
        check (nameof y) y

        { panel with Margins = ValueSome(struct (x, y)) }

    let withEqualUnits (equal: bool) (panel: MeasuredPanel<'U, 'U>) : MeasuredPanel<'U, 'U> =
        { panel with Panel = Panel.withEqualUnits equal panel.Panel }

    let toPanel (panel: MeasuredPanel<'X, 'Y>) : Panel =
        // An axis that nobody set stays unset, as it does with the ordinary functions.
        let set axis title margin withAxis (target: Panel) =
            match axis, title, margin with
            | ValueNone, ValueNone, ValueNone -> target
            | _ ->
                let titled =
                    match title with
                    | ValueSome title -> Axis.withTitle title
                    | ValueNone -> id

                let spaced =
                    match margin with
                    | ValueSome margin -> Axis.withMargin margin
                    | ValueNone -> id

                withAxis (axis |> ValueOption.defaultValue Axis.linear |> titled |> spaced) target

        let xTitle = panel.Titles |> ValueOption.map (fun struct (x, _) -> x)
        let yTitle = panel.Titles |> ValueOption.map (fun struct (_, y) -> y)
        let xMargin = panel.Margins |> ValueOption.map (fun struct (x, _) -> x)
        let yMargin = panel.Margins |> ValueOption.map (fun struct (_, y) -> y)
        panel.Panel |> set panel.X xTitle xMargin Panel.withX |> set panel.Y yTitle yMargin Panel.withY
