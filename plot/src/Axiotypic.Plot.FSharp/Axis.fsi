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

    /// An axis that gives each category a band of the same width. The first layer sets the categories and their order.
    val category: Axis

    /// The axis with a title.
    val withTitle: title: string -> axis: Axis -> Axis
