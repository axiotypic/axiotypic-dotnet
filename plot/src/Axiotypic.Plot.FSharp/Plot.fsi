// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot.FSharp

open System
open System.Numerics
open Axiotypic.Numerics
open Axiotypic.Plot

/// Makes a panel with one layer in a single call. Each function raises ArgumentException for different lengths.
[<RequireQualifiedAccess>]
module Plot =
    /// A point for each pair of values. Copies both arrays.
    val points: x: 'X array -> y: 'Y array -> Panel when 'X: not null and 'Y: not null

    /// A point for each row of two columns.
    val pointsColumns: x: Column<'X> -> y: Column<'Y> -> Panel when 'X: not null and 'Y: not null

    /// A point for each pair of coordinates.
    val ofPoints:
        points: DataPoint<'T> array -> Panel
            when 'T: (new: unit -> 'T) and 'T: struct and 'T :> ValueType and 'T :> INumber<'T>

    /// A point for each record, with a function to select each position. Reads the records once.
    val pointsBy: x: ('T -> 'X) -> y: ('T -> 'Y) -> rows: 'T seq -> Panel when 'X: not null and 'Y: not null

    /// A line through the pairs of values, in order. Copies both arrays.
    val line: x: 'X array -> y: 'Y array -> Panel when 'X: not null and 'Y: not null

    /// A line through the pairs of values in two series, in order. Copies both, with their names and categories.
    val lineSeries:
        x: IReadOnlySeries<'X> -> y: IReadOnlySeries<'Y> -> Panel when 'X :> IEquatable<'X> and 'Y :> IEquatable<'Y>

    /// A bar for each category, from zero to its height. Copies both arrays.
    val bars: categories: 'X array -> heights: 'Y array -> Panel when 'X: not null and 'Y: not null

    /// A bar for each category, from zero to its height.
    val barsColumns: categories: Column<'X> -> heights: Column<'Y> -> Panel when 'X: not null and 'Y: not null

    /// A bar for each category of a series, as high as the number of rows that have it. A category with no rows keeps its place.
    val counts: values: IReadOnlySeries<'T> -> Panel when 'T :> IEquatable<'T>
