// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot.FSharp

open System.Numerics
open Axiotypic
open Axiotypic.Numerics
open Axiotypic.Numerics.Statistics
open Axiotypic.Plot

/// Makes and changes the layers of a panel.
[<RequireQualifiedAccess>]
module Mark =
    /// A point for each row of two columns. Raises ArgumentException for different lengths.
    val pointsColumns: x: Column<'X> -> y: Column<'Y> -> Layer when 'X: not null and 'Y: not null

    /// A line through the rows of two columns, in row order. Raises ArgumentException for different lengths.
    val lineColumns: x: Column<'X> -> y: Column<'Y> -> Layer when 'X: not null and 'Y: not null

    /// The straight line of an existing fit, from one end of a horizontal range to the other. Raises ArgumentException for
    /// an empty range or an infinite limit.
    val fittedLine:
        fit: LinearRegressionResult -> domain: Range<'T> -> Layer when 'T :> INumber<'T> and 'T :> IMinMaxValue<'T>

    /// The layer with a title for the reader.
    val withTitle: title: string -> layer: Layer -> Layer

    /// The layer with a key to find it by. Raises ArgumentException for a key with no text.
    val withKey: key: string -> layer: Layer -> Layer
