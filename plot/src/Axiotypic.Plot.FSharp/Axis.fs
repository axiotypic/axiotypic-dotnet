// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot.FSharp

open Axiotypic
open Axiotypic.Plot

[<RequireQualifiedAccess>]
module Axis =
    let linear: Axis = Axis.Linear()

    let linearBetween (domain: Range<'T>) : Axis = Axis.Linear domain

    let withTitle (title: string) (axis: Axis) : Axis = axis.WithTitle title

    let reversed (axis: Axis) : Axis = axis.Reversed()
