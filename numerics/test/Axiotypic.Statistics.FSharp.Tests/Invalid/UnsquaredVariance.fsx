// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

open Microsoft.FSharp.Data.UnitSystems.SI.UnitSymbols
open Axiotypic.Statistics.FSharp

let wrong: float<s> = Measured.variance [| 1.0<s>; 2.0<s> |]
