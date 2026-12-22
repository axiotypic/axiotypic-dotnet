// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.FSharp

open System
open Axiotypic.Numerics

[<RequireQualifiedAccess>]
module Measured =
    // The CLR kernels constrain the element type to generic math interfaces.
    // Erase units on a private copy and restore the result's dimension at this boundary.
    let private raw (values: float<'u> array) = ReadOnlySpan<float>(Array.map float values)

    let meanDecimal (values: decimal<'u> array) : decimal<'u> =
        let input = ReadOnlySpan<decimal>(Array.map decimal values)
        SpanPrimitives.Mean<decimal>(input) |> LanguagePrimitives.DecimalWithMeasure

    let mean (values: float<'u> array) : float<'u> =
        SpanPrimitives.Mean<float>(raw values) |> LanguagePrimitives.FloatWithMeasure

    let median (values: float<'u> array) : float<'u> =
        SpanPrimitives.Median<float>(raw values) |> LanguagePrimitives.FloatWithMeasure

    let standardDeviation (values: float<'u> array) : float<'u> =
        SpanPrimitives.StandardDeviation<float>(raw values) |> LanguagePrimitives.FloatWithMeasure

    let variance (values: float<'u> array) : float<'u^2> =
        SpanPrimitives.Variance<float>(raw values) |> LanguagePrimitives.FloatWithMeasure

    let correlation (x: float<'u> array) (y: float<'v> array) = SpanPrimitives.PearsonCorrelation<float>(raw x, raw y)

    let rate (numerator: float<'u>) (exposure: float<'v>) =
        if float exposure = 0.0 then invalidArg (nameof exposure) "Exposure must be nonzero."
        numerator / exposure
