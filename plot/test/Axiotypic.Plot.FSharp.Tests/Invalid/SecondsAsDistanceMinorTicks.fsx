// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

open Microsoft.FSharp.Data.UnitSystems.SI.UnitSymbols
open Axiotypic.Plot.FSharp

MeasuredPlot.line [| 0.0<s>; 1.0<s> |] [| 0.0<m>; 2.0<m> |]
|> MeasuredPlot.withXLimits 0.0<s> 10.0<s>
|> MeasuredPlot.withYMinorTicks [| 0.0<s>; 1.0<s> |]
|> ignore
