// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot.FSharp

open Axiotypic
open Axiotypic.Plot

[<RequireQualifiedAccess>]
module ColorScale =
    let lowToHigh: ColorScale = ColorScale.LowToHigh()

    let lowToHighBetween (domain: Range<'T>) : ColorScale = ColorScale.LowToHigh domain

    let around (middle: 'T) : ColorScale = ColorScale.Around middle

    let aroundBetween (middle: 'T) (domain: Range<'T>) : ColorScale = ColorScale.Around(middle, domain)

    let withTitle (title: string) (scale: ColorScale) : ColorScale = scale.WithTitle title

    let withMissingLabel (label: string) (scale: ColorScale) : ColorScale = scale.WithMissingLabel label
