// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

open Microsoft.FSharp.Data.UnitSystems.SI.UnitSymbols
open Axiotypic.Plot.FSharp

MeasuredPlot.lineDecimal [| 0m<s>; 1m<s> |] [| 0m<m>; 2m<m> |]
|> MeasuredPlot.withYLimitsDecimal 0m<m> 20m<m>
|> MeasuredPlot.withXLimitsDecimal 0m<m> 10m<s>
|> ignore
