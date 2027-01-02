// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot.FSharp

open Axiotypic
open Axiotypic.Plot

[<RequireQualifiedAccess>]
module Axis =
    let linear: Axis = Axis.Linear()

    let linearBetween (domain: Range<'T>) : Axis = Axis.Linear domain

    let log10: Axis = Axis.Log10()

    let log10Between (domain: Range<'T>) : Axis = Axis.Log10 domain

    let squareRoot: Axis = Axis.SquareRoot()

    let squareRootBetween (domain: Range<'T>) : Axis = Axis.SquareRoot domain

    let utc: Axis = Axis.Utc()

    let utcBetween start finish : Axis = Axis.UtcBetween(start, finish, nameof finish)

    let withTitle (title: string) (axis: Axis) : Axis = axis.WithTitle title

    let withMargin (margin: float) (axis: Axis) : Axis = axis.WithMargin margin

    let withTicks (values: 'T array) (axis: Axis) : Axis = axis.WithTicks values

    let withTickLabels (values: 'T array) (labels: string array) (axis: Axis) : Axis = axis.WithTicks(values, labels)

    let withUtcTicks (values: 'T array) (axis: Axis) : Axis = axis.WithUtcTicks values

    let withUtcTickLabels (values: 'T array) (labels: string array) (axis: Axis) : Axis =
        axis.WithUtcTicks(values, labels)

    let withAutomaticTicks (axis: Axis) : Axis = axis.WithAutomaticTicks()

    let withMinorTicks (values: 'T array) (axis: Axis) : Axis = axis.WithMinorTicks values

    let withTickFormat (format: TickFormat) (axis: Axis) : Axis = axis.WithTickFormat format

    let withGridLines (show: bool) (axis: Axis) : Axis = axis.WithGridLines show

    let withMinorGridLines (show: bool) (axis: Axis) : Axis = axis.WithMinorGridLines show

    let category: Axis = Axis.Category()

    let reverse (axis: Axis) : Axis = axis.Reverse()
