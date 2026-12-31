// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

open Microsoft.FSharp.Data.UnitSystems.SI.UnitSymbols
open Axiotypic.Values.FSharp
open Axiotypic.Values.Units

let tick = UnitBindings.ofDecimal UnitBindings.seconds 1M<s>
let rounded =
    UnitBindings.inRounded UnitBindings.minutes 2 System.MidpointRounding.ToEven tick

let total = 5M<s> + rounded
