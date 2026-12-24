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

    /// The axis with a title.
    val withTitle: title: string -> axis: Axis -> Axis

    /// The axis running from its largest value to its smallest. The largest is on the left of a horizontal axis and at the bottom
    /// of a vertical one. Reversing a reversed axis does not turn it back.
    val reversed: axis: Axis -> Axis
