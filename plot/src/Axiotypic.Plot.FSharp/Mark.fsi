// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot.FSharp

open System.Numerics
open Axiotypic
open Axiotypic.Numerics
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

    /// A bar for each row, from zero to its height. Raises ArgumentException for different lengths.
    val barsColumns: categories: Column<'X> -> heights: Column<'Y> -> Layer when 'X: not null and 'Y: not null

    /// A bar for each category, as high as the number of rows that have it. The bars are in the declared order, or in the
    /// order in which the values first appear if the column declares no categories.
    val countsColumn: values: Column<'T> -> Layer when 'T: not null

    /// A bar for each bin, as high as the count or the density of its values. Copies the array. No value can be missing.
    val histogram: bins: Bins -> scale: HistogramScale -> values: 'T array -> Layer when 'T: not null

    /// A bar for each bin, as high as the count or the density of its values. It rejects or omits missing values.
    val histogramColumn:
        missing: MissingValues -> bins: Bins -> scale: HistogramScale -> values: Column<'T> -> Layer when 'T: not null

    /// A filled rectangle for each row. Raises ArgumentException for different lengths.
    val rectangles:
        left: Column<'X> -> right: Column<'X> -> bottom: Column<'Y> -> top: Column<'Y> -> Layer
            when 'X: not null and 'Y: not null

    /// A vertical line across the whole panel. Raises ArgumentException for a missing or infinite value.
    val ruleX: value: 'T -> Layer when 'T :> INumber<'T>

    /// A level line across the whole panel. Raises ArgumentException for a missing or infinite value.
    val ruleY: value: 'T -> Layer when 'T :> INumber<'T>

    /// The layer with a title for the reader.
    val withTitle: title: string -> layer: Layer -> Layer

    /// The layer with a key to find it by. Raises ArgumentException for a key with no text.
    val withKey: key: string -> layer: Layer -> Layer
