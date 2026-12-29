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

    let withXLimits (lower: float<'X>) (upper: float<'X>) (panel: MeasuredPanel<'X, 'Y>) : MeasuredPanel<'X, 'Y> =
        { panel with X = ValueSome(Axis.linearBetween (Range<float>(float lower, float upper))) }

    let withYLimits (lower: float<'Y>) (upper: float<'Y>) (panel: MeasuredPanel<'X, 'Y>) : MeasuredPanel<'X, 'Y> =
        { panel with Y = ValueSome(Axis.linearBetween (Range<float>(float lower, float upper))) }

    let withXLimitsDecimal
        (lower: decimal<'X>)
        (upper: decimal<'X>)
        (panel: MeasuredPanel<'X, 'Y>)
        : MeasuredPanel<'X, 'Y> =
        { panel with X = ValueSome(Axis.linearBetween (Range<decimal>(decimal lower, decimal upper))) }

    let withYLimitsDecimal
        (lower: decimal<'Y>)
        (upper: decimal<'Y>)
        (panel: MeasuredPanel<'X, 'Y>)
        : MeasuredPanel<'X, 'Y> =
        { panel with Y = ValueSome(Axis.linearBetween (Range<decimal>(decimal lower, decimal upper))) }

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
