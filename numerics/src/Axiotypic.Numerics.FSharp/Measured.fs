// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.FSharp

open System
open Axiotypic.Numerics

[<RequireQualifiedAccess>]
module Measured =
    // Units exist only at compile time, so the array is already unmeasured.
    let private raw (values: float<'u> array) =
        ArgumentNullException.ThrowIfNull values
        ReadOnlySpan<float>(unbox<float array>(box values))

    let meanDecimal (values: decimal<'u> array) : decimal<'u> =
        ArgumentNullException.ThrowIfNull values
        let input = ReadOnlySpan<decimal>(unbox<decimal array>(box values))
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
