// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.FSharp

open System
open Axiotypic.DataFrames
open Axiotypic.Statistics

[<RequireQualifiedAccess>]
module Measured =
    // Units exist only at compile time, so the array is already unmeasured. The caller gives the name because F# does not
    // fill it in for ThrowIfNull.
    let private raw name (values: float<'u> array) =
        ArgumentNullException.ThrowIfNull(values, name)
        ReadOnlySpan<float>(unbox<float array>(box values))

    let meanDecimal (values: decimal<'u> array) : decimal<'u> =
        ArgumentNullException.ThrowIfNull(values, nameof values)
        let input = ReadOnlySpan<decimal>(unbox<decimal array>(box values))
        Stats.Mean<decimal>(input) |> LanguagePrimitives.DecimalWithMeasure

    let mean (values: float<'u> array) : float<'u> =
        Stats.Mean<float>(raw (nameof values) values) |> LanguagePrimitives.FloatWithMeasure

    let median (values: float<'u> array) : float<'u> =
        Stats.Median<float>(raw (nameof values) values) |> LanguagePrimitives.FloatWithMeasure

    let standardDeviation (values: float<'u> array) : float<'u> =
        Stats.StandardDeviation<float>(raw (nameof values) values) |> LanguagePrimitives.FloatWithMeasure

    let variance (values: float<'u> array) : float<'u^2> =
        Stats.Variance<float>(raw (nameof values) values) |> LanguagePrimitives.FloatWithMeasure

    let correlation (x: float<'u> array) (y: float<'v> array) =
        Stats.PearsonCorrelation<float>(raw (nameof x) x, raw (nameof y) y)

    let rate (numerator: float<'u>) (exposure: float<'v>) =
        if float exposure = 0.0 then invalidArg (nameof exposure) "Exposure must be nonzero."
        numerator / exposure
