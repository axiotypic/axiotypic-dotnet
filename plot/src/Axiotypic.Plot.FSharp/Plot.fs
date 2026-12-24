// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot.FSharp

open Axiotypic.Numerics
open Axiotypic.Plot

[<RequireQualifiedAccess>]
module Plot =
    let points (x: 'X array) (y: 'Y array) : Panel = Plot.Points(x, y)

    let pointsColumns (x: Column<'X>) (y: Column<'Y>) : Panel = Plot.Points(x, y)

    let ofPoints (points: DataPoint<'T> array) : Panel = Plot.Points points

    let pointsBy (x: 'T -> 'X) (y: 'T -> 'Y) (rows: 'T seq) : Panel = Plot.Points(rows, x, y)

    let line (x: 'X array) (y: 'Y array) : Panel = Plot.Line(x, y)

    let lineSeries (x: IReadOnlySeries<'X>) (y: IReadOnlySeries<'Y>) : Panel = Plot.Line(x, y)

    let bars (categories: 'X array) (heights: 'Y array) : Panel = Plot.Bars(categories, heights)

    let barsColumns (categories: Column<'X>) (heights: Column<'Y>) : Panel = Plot.Bars(categories, heights)

    let counts (values: IReadOnlySeries<'T>) : Panel = Plot.Counts values
