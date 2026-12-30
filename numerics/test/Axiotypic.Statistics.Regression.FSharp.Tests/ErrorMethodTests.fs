// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

/// The F# examples of the README for other standard errors, with the arithmetic checked by hand in the C# tests.
module Axiotypic.Statistics.Regression.FSharp.Tests.ErrorMethodTests

open System
open Axiotypic.Content
open Axiotypic.Numerics.RandomNumbers
open Axiotypic.Statistics
open Axiotypic.Statistics.Modeling
open Axiotypic.DataFrames
open Axiotypic.Statistics.Regression
open Xunit

let private line =
    let ages = [| -3.0; -1.0; 0.0; 2.0; 5.0; 1.0; -2.0; 4.0; 3.0; -4.0 |]
    let scores = [| -2.0; 1.0; 3.0; 6.0; 14.0; 2.0; -4.0; 9.0; 11.0; -9.0 |]
    let design = DesignMatrixBuilder().Intercept().Continuous("age", ReadOnlySpan ages).Build()
    GeneralizedLinearModel
        .FitGaussian(RegressionSpec(design, Response.Gaussian(ReadOnlySpan scores), Link.Identity))
        .GetFitOrThrow()

[<Fact>]
let ``Resampling tests and intervals print from F#`` () =
    let design = DesignMatrixBuilder().Intercept().Continuous("x", ReadOnlySpan [| 1.0; 2.0; 3.0; 4.0; 5.0 |]).Build()
    let spec = RegressionSpec(design, Response.Gaussian(ReadOnlySpan [| 2.0; 3.0; 4.0; 7.0; 6.0 |]), Link.Identity)
    let full = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow()
    let reduced = GeneralizedLinearModel.FitGaussian(spec.Without(design.Schema.Term "x")).GetFitOrThrow()
    Assert.Contains("Parametric bootstrap", string (ParametricBootstrapTest.Compare(reduced, full, 20, 7UL)))
    Assert.Contains("Pairs bootstrap", string (PairsBootstrap.ConfidenceIntervals(full, 20, 7UL)))
    Assert.Contains("Permutation test", string (RegressionPermutationTest.Compare(reduced, spec, 20, 7UL)))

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
let ``A fit and its other errors print as tables`` () =
    let text = string line
    Assert.Equal(TextContentWriter.Render line, text)
    Assert.Contains("10 rows, 8 residual degrees of freedom.", text)
    Assert.Contains("Standard errors: HC3, which", string (line.WithErrors(ErrorMethod.UnequalVariance())))

    let table =
        line.ToContent(ContentOptions(MaxDigits = Nullable())).Blocks
        |> Seq.pick (function
            | :? TableBlock as table -> Some table
            | _ -> None)

    let slope: string = (table.Rows[1]).[1].Runs[0].Text
    Assert.Equal(line.Coefficients[1], Double.Parse(slope, Globalization.CultureInfo.InvariantCulture))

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
            (fun values -> Stats.Mean<float> values),
            months,
            3,
            99,
            Philox 236UL
        )

    Assert.Equal(4.5, interval.Estimate)
