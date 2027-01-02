// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.MachineLearning.Modeling.FSharp.Tests.FeaturePlanTests

open System
open System.Numerics.Tensors
open Axiotypic.MachineLearning.Modeling
open Axiotypic.DataFrames
open Axiotypic.Statistics
open Xunit

let private hours = Col.Named<float>("hours")
let private site = Col.Named<string>("site")

let private visits (durations: float array) (sites: string array) =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create(sites, name = "site"),
        ReadOnlySeries.Create(durations, name = "hours")
    )

[<Fact>]
let FilledHoursAndTrimmedSiteMatchTheHandCalculation () =
    let train = visits [| 0.; 2.; 0.; 2.; nan |] [| " A "; " B "; "B"; "A"; "A" |]

    let features =
        Features.Combine(
            hours.ImputeMean().Standardize(),
            site.Trim().Treatment(reference = "A", levels = [| "A"; "B" |])
        )

    let encoder = features.Fit(train)
    let newVisits = visits [| nan; 2. |] [| " A "; "B" |]
    let matrix = encoder.Transform(newVisits)
    let numeric = Assert.IsType<FittedNumericFeature>(encoder.Features[0])
    Assert.Equal(1., numeric.FillValue)
    Assert.Equal(sqrt 0.8, (nonNull numeric.Standardizer).Scales[0], 1e-12)
    Assert.Equal(2, matrix.ColumnCount)
    Assert.Equal("hours", matrix.Schema.Columns[0].DisplayName)
    Assert.Equal("site[B]", matrix.Schema.Columns[1].DisplayName)
    Assert.Equal(0., matrix[0, 0], 1e-12)
    Assert.Equal(0., matrix[0, 1])
    Assert.Equal(1. / sqrt 0.8, matrix[1, 0], 1e-12)
    Assert.Equal(1., matrix[1, 1])

    let output = Array.zeroCreate<float> 4
    encoder.TransformInto(newVisits, TensorSpan<float>(output, ReadOnlySpan<nativeint>([| 2n; 2n |])))
    Assert.Equal<float>([| 0.; 0.; matrix[1, 0]; 1. |], output)

[<Fact>]
let FillingAFractionKeepsAConstantColumnConstant () =
    let plan = Features.Combine(hours.ImputeMean().Standardize())
    let encoder = plan.Fit(visits [| 0.1; 0.1; 0.1; nan |] [| "A"; "B"; "A"; "B" |])
    let result = encoder.Transform(visits [| nan; 0.1; 1.1 |] [| "A"; "B"; "A" |])
    Assert.Equal(0., result[0, 0])
    Assert.Equal(0., result[1, 0])
    Assert.Equal(1., result[2, 0])

[<Fact>]
let FittingAnotherSplitDoesNotChangeTheFirst () =
    let plan = Features.Combine(site.Trim().Treatment("A", unknownLevel = "other"), hours.ImputeMean())
    let durations = [| 1.; 3. |]
    let sites = [| "A"; "B" |]
    let train = visits durations sites
    let first = plan.Fit(train)
    durations[0] <- 9.
    sites[1] <- "C"
    let second = plan.Fit(train)
    let query = visits [| nan |] [| " C " |]
    let before = first.Transform(query)
    let after = second.Transform(query)
    Assert.Equal("site[other]", before.Schema.Columns[1].DisplayName)
    Assert.Equal(0., before[0, 0])
    Assert.Equal(1., before[0, 1])
    Assert.Equal(2., before[0, 2])
    Assert.Equal(1., after[0, 0])
    Assert.Equal(0., after[0, 1])
    Assert.Equal(6., after[0, 2])

[<Fact>]
let UnseenKeysMissingTrainingValuesAndReusedTargetsFail () =
    let branch = hours.ImputeMean().Standardize()
    let train = visits [| 3.; nan |] [| "A"; "B" |]
    let plan = Features.Combine(branch, site.Trim().Treatment("A"))
    let encoder = plan.Fit(train)
    Assert.Equal(2., encoder.Transform(visits [| 5. |] [| "A" |])[0, 0])

    Assert.Throws<ArgumentException>(fun () -> encoder.Transform(visits [| 5. |] [| "C" |]) |> ignore) |> ignore

    Assert.Throws<ArgumentException>(fun () -> plan.Fit(visits [| nan |] [| "A" |]) |> ignore) |> ignore

    Assert.Throws<ArgumentException>(fun () -> plan.Fit(train, target = hours) |> ignore) |> ignore

    Assert.Throws<InvalidOperationException>(fun () -> branch.Standardize() |> ignore) |> ignore

[<Fact>]
let ColumnsAndTheReferenceLevelDescribeTheEncodedRows () =
    let features =
        Features.Combine(hours.ImputeMean().Standardize(), site.Trim().Treatment("B", unknownLevel = "other"))

    // The mean and the population standard deviation of the hours are both 1.
    let encoder = features.Fit(visits [| 0.; 2. |] [| "A"; " B " |])
    Assert.Equal<string>([ "hours"; "site[A]"; "site[other]" ], [ for column in encoder.Columns -> column.DisplayName ])

    let category = Assert.IsType<FittedTreatmentFeature>(encoder.Features[encoder.Columns[1].TermId])
    Assert.Equal("B", category.ReferenceLevel)
    Assert.Equal("other", category.UnknownLevel)

    let matrix = encoder.Transform(visits [| 3.; 1.; 1. |] [| "B"; " A "; "C" |])
    Assert.Equal<float>([| 2.; 0.; 0. |], matrix.RowSpan(0).ToArray())
    Assert.Equal<float>([| 0.; 1.; 0. |], matrix.RowSpan(1).ToArray())
    Assert.Equal<float>([| 0.; 0.; 1. |], matrix.RowSpan(2).ToArray())

let private durations (values: float array) = ReadOnlyDataFrame.Create(ReadOnlySeries.Create(values, "hours"))

let private prepare (branch: NumericFeature) train query =
    let encoder = Features.Combine(branch).Fit(durations train)
    let matrix = encoder.Transform(durations query)
    let numeric = Assert.IsType<FittedNumericFeature>(encoder.Features[0])
    numeric, [| for row in 0 .. query.Length - 1 -> matrix[row, 0] |]

[<Fact>]
let AMedianRangeAndQuartilesMatchTheHandCalculation () =
    let train = [| 1.; 3.; 5.; 7.; 9. |]
    let query = [| nan; 1.; 9.; 11. |]

    // The minimum is 1 and the range is 8.
    let range, values = prepare (hours.ImputeMedian().ScaleByRange()) train query
    Assert.Equal(struct (5., 1., 8.), struct (range.FillValue, range.Center, range.Scale))
    Assert.Equal(NumericScaling.Range, range.Scaling)
    Assert.Null(range.Standardizer)
    Assert.Equal<float>([| 0.5; 0.; 1.; 1.25 |], values)

    // The quartiles are 3 and 7, so the interquartile range is 4.
    let quartiles, values = prepare (hours.ImputeMedian().ScaleByInterquartileRange()) train query
    Assert.Equal(struct (5., 5., 4.), struct (quartiles.FillValue, quartiles.Center, quartiles.Scale))
    Assert.Equal(NumericScaling.InterquartileRange, quartiles.Scaling)
    Assert.Equal<float>([| 0.; -1.; 1.; 1.5 |], values)

[<Fact>]
let ConstantColumnsHaveScaleOneAndEqualQuartilesFail () =
    let branch = hours.ImputeMedian().ScaleByInterquartileRange()
    let constant, values = prepare branch [| 3.; 3.; nan |] [| nan; 5. |]
    Assert.Equal(1., constant.Scale)
    Assert.Equal<float>([| 0.; 2. |], values)

    let fit values = Features.Combine(branch).Fit(durations values) |> ignore
    let error = Assert.Throws<ArgumentException>(fun () -> fit [| 0.; 0.; 0.; 0.; 100. |])
    Assert.Contains("hours", error.Message, StringComparison.Ordinal)
    Assert.Throws<ArgumentException>(fun () -> fit [| nan; nan |]) |> ignore
    Assert.Throws<InvalidOperationException>(fun () -> branch.ScaleByRange() |> ignore) |> ignore

[<Fact>]
let CombineNamesTheFeaturesIfThereAreNone () =
    Assert.Throws<ArgumentOutOfRangeException>("features", fun () -> Features.Combine [||] |> ignore) |> ignore

    Assert.Throws<ArgumentOutOfRangeException>("features", fun () -> Features.Combine() |> ignore) |> ignore
