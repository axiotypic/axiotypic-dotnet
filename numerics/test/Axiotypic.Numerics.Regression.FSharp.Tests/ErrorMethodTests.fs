// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

/// The F# examples of the README for other standard errors, with the arithmetic checked by hand in the C# tests.
module Axiotypic.Numerics.Regression.FSharp.Tests.ErrorMethodTests

open System
open Axiotypic.Modeling
open Axiotypic.Numerics
open Axiotypic.Numerics.Regression
open Xunit

let private line =
    let ages = [| -3.0; -1.0; 0.0; 2.0; 5.0; 1.0; -2.0; 4.0; 3.0; -4.0 |]
    let scores = [| -2.0; 1.0; 3.0; 6.0; 14.0; 2.0; -4.0; 9.0; 11.0; -9.0 |]
    let design = DesignMatrixBuilder().Intercept().Continuous("age", ReadOnlySpan ages).Build()
    GeneralizedLinearModel
        .FitGaussian(RegressionSpec(design, Response.Gaussian(ReadOnlySpan scores), Link.Identity))
        .GetFitOrThrow()

[<Fact>]
let ``A method for unequal variance names itself in its results`` () =
    let robust = line.WithErrors(ErrorMethod.UnequalVariance())
    let test = robust.GetCoefficientTest 1
    let struct (low, high) = test.GetConfidenceInterval(level = 0.95)
    Assert.Equal("HC3", test.Method)
    Assert.True(low < line.Coefficients[1] && line.Coefficients[1] < high)

[<Fact>]
let ``Groups come from a series of keys`` () =
    let schools = Series.Create([| "A"; "A"; "B"; "B"; "C"; "C"; "D"; "D"; "E"; "E" |], name = "school")
    let grouped = line.WithErrors(ErrorMethod.Groups schools)
    Assert.Equal(Nullable 4, grouped.DegreesOfFreedom)
    Assert.Equal(2, grouped.ToDataFrame().Rows.Count)

[<Fact>]
let ``Nearby periods need one row for each month`` () =
    let dates = Array.init 10 (fun month -> DateTime(2024, 1, 1).AddMonths month)
    let months = PeriodSequence.Create(ReadOnlySpan dates, ResamplingFrequency.Monthly)
    let drift = line.WithErrors(ErrorMethod.NearbyPeriods months).GetCoefficientTest 1
    Assert.Equal("Equal-weighted cosine", drift.Method)
    Assert.Equal(Nullable 1, drift.DegreesOfFreedom)

    dates[3] <- dates[4]

    Assert.Throws<ArgumentException>(fun () ->
        PeriodSequence.Create(ReadOnlySpan dates, ResamplingFrequency.Monthly) |> ignore)
    |> ignore

[<Fact>]
let ``Blocks of months give intervals for a coefficient and for a mean`` () =
    let dates = Array.init 10 (fun month -> DateTime(2024, 1, 1).AddMonths month)
    let months = PeriodSequence.Create(ReadOnlySpan dates, ResamplingFrequency.Monthly)

    let blocks =
        BlockBootstrap.ConfidenceIntervals(
            line,
            months,
            blockLength = 3,
            replicates = 99,
            seed = 236UL,
            cancellationToken = TestContext.Current.CancellationToken
        )

    Assert.Equal(Nullable 3, blocks.Intervals[1].BlockLength)
    Assert.Equal(line.Coefficients[1], blocks.Intervals[1].Estimate)

    let monthly = Array.init 10 float

    let interval =
        Bootstrap.BlockConfidenceInterval(
            ReadOnlySpan monthly,
            (fun values -> SpanPrimitives.Mean<float> values),
            months,
            3,
            99,
            Philox 236UL
        )

    Assert.Equal(4.5, interval.Estimate)
