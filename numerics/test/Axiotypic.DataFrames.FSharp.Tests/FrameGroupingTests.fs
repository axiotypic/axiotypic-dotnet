// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.DataFrames.FSharp.Tests.FrameGroupingTests

open System
open Axiotypic
open Axiotypic.DataFrames
open Axiotypic.Numerics
open Axiotypic.Statistics
open Axiotypic.DataFrames.FSharp
open Xunit

let private site = Col.Named<string>("site")
let private hours = Col.Named<float>("hours")

let private attendance (durations: float array) =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| " A "; " B "; "B"; "A"; "A" |], "site"),
        ReadOnlySeries.Create<float>(durations, "hours")
    )

let private summarize visits =
    visits
    |> Frame.selectColumns [ site; hours ]
    |> Frame.withColumn (site.Trim())
    |> Frame.groupByColumns [ site ]
    |> Frame.summarize
        [
            Rows.Count().As("participants")
            hours.CountPresent().As("recorded")
            hours.Mean(Missing.Omit).As("mean_hours")
        ]

[<Fact>]
let ``group before omitting missing durations to keep every participant`` () =
    let frame = attendance [| 0.; 2.; 0.; 2.; nan |]
    let result = summarize frame
    let profile = frame |> Frame.withColumn (site.Trim()) |> Frame.profile
    Assert.Equal(2, profile[0].DistinctCount)
    Assert.Equal(1, profile[1].MissingCount)
    Assert.Equal(4, profile[1].PresentCount)
    Assert.Equal<string>([| "A"; "B" |], result.Column(site))
    Assert.Equal<int>([| 3; 2 |], result.Column<int>("participants"))
    Assert.Equal<int>([| 2; 2 |], result.Column<int>("recorded"))
    Assert.Equal<float>([| 1.; 1. |], result.Column<float>("mean_hours"))
    Assert.Equal(" A ", frame.Column(site)[0])
    let emptyB = attendance [| 0.; nan; nan; 2.; nan |] |> summarize
    Assert.Equal(2, emptyB.Column<int>("participants")[1])
    Assert.Equal(0, emptyB.Column<int>("recorded")[1])
    Assert.True(Double.IsNaN(emptyB.Column<float>("mean_hours")[1]))

[<Fact>]
let ``character keys support counting but numeric operations require a numeric column`` () =
    let code = Col.Named<char>("code")
    let data = ReadOnlyDataFrame.Create(ReadOnlySeries.Create([| 'A'; 'C'; 'A' |], "code"))
    let counts = data |> Frame.groupByColumns [ code ] |> Frame.summarize [ Rows.Count() ]
    Assert.Equal<int>([| 2; 1 |], counts.Column<int>("count"))
    Assert.Throws<ArgumentException>("column", fun () -> code.Mean() |> ignore) |> ignore
    Assert.Throws<ArgumentException>("column", fun () -> code.ConvertChecked(hours) |> ignore) |> ignore

[<Fact>]
let ``a selection of duplicate rows also selects source identifiers`` () =
    let data = attendance [| 0.; 2.; 2.; 0.; nan |] |> Frame.withColumn (site.Trim())
    let groups = data |> Frame.groupByColumns [ site; hours ]
    Assert.True(groups.HasDuplicates)
    let repeated = groups |> Frame.duplicateRows
    Assert.Equal<int>([| 0; 3; 4 |], (data |> Frame.groupByColumns [ site ] |> Frame.members 0).Indices)
    Assert.Equal<int>([| 0; 1; 2; 3 |], repeated.Indices)
    let source = [| "001"; "002"; "003"; "004"; "005" |]
    Assert.Equal<string>([| "001"; "002"; "003"; "004" |], repeated.Apply(source))
    let last = data |> Frame.distinctRows DuplicateRetention.Last [ site ]
    Assert.True(Double.IsNaN(last.Column(hours)[0]))
    Assert.Equal(2., last.Column(hours)[1])

[<Fact>]
let ``filling recoding sorting and checked conversion compose with existing frame operations`` () =
    let data = attendance [| 0.; 2.; 0.; 2.; nan |]
    let whole = Col.Named<int>("whole_hours")
    let changed =
        data
        |> Frame.withColumn (site.Trim())
        |> Frame.withColumn (site.Recode(readOnlyDict [ ("A", "Alpha") ]))
        |> Frame.withColumn (hours.FillMissing(3.))
        |> Frame.withColumn (hours.ConvertChecked(whole))
        |> Frame.sortRows [ whole.Descending(MissingPlacement.Last) ]
    Assert.Equal<int>([| 3; 2; 2; 0; 0 |], changed.Column(whole))
    Assert.Equal<string>([| "Alpha"; "B"; "Alpha"; "Alpha"; "B" |], changed.Column(site))
    let kept = data |> Frame.dropMissing [ hours ]
    Assert.Equal(4, kept.RowCount)

[<Fact>]
let ``a previous visit and the mean belong to the same participant`` () =
    let participant = Col.Named<int>("participant")
    let score = Col.Named<float>("score")
    let visits =
        ReadOnlyDataFrame.Create(
            ReadOnlySeries.Create([| 1; 1; 2; 2 |], "participant"),
            ReadOnlySeries.Create([| 10.; 11.; 50.; 52. |], "score")
        )
    let across = visits.Column(score).Lag<float> 1
    Assert.Equal(11., across[2])
    let groups = visits |> Frame.groupByColumns [ participant ]
    let compared =
        visits
        |> Frame.withSeries (groups.Lag<float>(score, 1))
        |> Frame.withSeries (groups.Difference<float>(score, 1))
        |> Frame.withSeries (groups.Rank(score))
        |> Frame.withSeries (groups.Mean(score, Missing.Omit))
    Assert.Equal<float>([| nan; 10.; nan; 50. |], compared.Column<float>("score_lag"))
    Assert.Equal<float>([| nan; 1.; nan; 2. |], compared.Column<float>("score_difference"))
    Assert.Equal<float>([| 1.; 2.; 1.; 2. |], compared.Column<float>("score_rank"))
    Assert.Equal<float>([| 10.5; 10.5; 51.; 51. |], compared.Column<float>("score_mean"))

[<Fact>]
let ``rolling counts show how many of the last visits have a reading`` () =
    let participant = Col.Named<string>("participant")
    let stage = Col.Named<NaValue<string>>("stage")
    let recorded (value: string) = NaValue<string>.op_Implicit value
    let low, high, gap = recorded "low", recorded "high", NaValue<string>.Na
    let data =
        ReadOnlyDataFrame.Create(
            ReadOnlySeries.Create([| "A"; "B"; "A"; "C"; "B"; "A"; "A"; "B"; "C" |], "participant"),
            ReadOnlySeries.Create([| 2.; 10.; nan; nan; 12.; 4.; 8.; nan; nan |], "hours"),
            ReadOnlySeries.Create([| low; gap; gap; high; low; low; gap; high; gap |], "stage")
        )
    let groups = data |> Frame.groupByColumns [ participant ]
    let result =
        data
        |> Frame.withSeries (groups.RollingCountPresent(hours, 3))
        |> Frame.withSeries (groups.RollingCountPresent(stage, window = 2))
    Assert.Equal<int>([| 1; 1; 1; 0; 2; 2; 2; 2; 0 |], result.Column<int>("hours_rolling_present"))
    Assert.Equal<int>([| 1; 0; 1; 1; 1; 1; 1; 2; 1 |], result.Column<int>("stage_rolling_present"))

[<Fact>]
let ``rolling sums and means need enough readings and choose their type from the column`` () =
    let participant = Col.Named<string>("participant")
    let visits = Col.Named<int>("visits")
    let fee = Col.Named<NaValue<decimal>>("fee")
    let data =
        ReadOnlyDataFrame.Create(
            ReadOnlySeries.Create([| "A"; "B"; "A"; "C"; "B"; "A"; "A"; "B"; "C" |], "participant"),
            ReadOnlySeries.Create([| 2.; 10.; nan; nan; 12.; 4.; 8.; nan; nan |], "hours"),
            ReadOnlySeries.Create([| 1..9 |], "visits"),
            ReadOnlySeries.Create(Array.init 9 (fun i -> NaValue<decimal>.op_Implicit(decimal i / 10M)), "fee")
        )
    let groups = data |> Frame.groupByColumns [ participant ]
    let result =
        data
        |> Frame.withSeries (groups.RollingSum(hours, 3, 2))
        |> Frame.withSeries (groups.RollingMean(hours, window = 3, minimumPresent = 2))
    Assert.Equal<float>([| nan; nan; nan; nan; 22.; 6.; 12.; 22.; nan |], result.Column<float>("hours_rolling_sum"))
    Assert.Equal<float>([| nan; nan; nan; nan; 11.; 3.; 6.; 11.; nan |], result.Column<float>("hours_rolling_mean"))
    let sums = groups.RollingSum(visits, 2, 1) |> Seq.map NaInt<int64>.op_Explicit
    Assert.Equal<int64>([| 1L; 2L; 4L; 4L; 7L; 9L; 13L; 13L; 13L |], sums)
    Assert.Equal<float>([| 1.; 2.; 2.; 4.; 3.5; 4.5; 6.5; 6.5; 6.5 |], groups.RollingMean(visits, 2, 1))
    let feeSums = groups.RollingSum(fee, 2, 2)
    let feeMeans = groups.RollingMean(fee, 2, 2)
    Assert.False(feeSums[0].HasValue)
    Assert.Equal(1.1M, feeSums[6].Value)
    Assert.Equal(0.55M, feeMeans[6].Value)

[<Fact>]
let ``running totals stay within each participant and choose their type from the column`` () =
    let participant = Col.Named<string>("participant")
    let hours = Col.Named<float>("hours")
    let visits = Col.Named<int>("visits")
    let fee = Col.Named<NaValue<decimal>>("fee")
    let amount (value: decimal) = NaValue<decimal>.op_Implicit value
    let data =
        ReadOnlyDataFrame.Create(
            ReadOnlySeries.Create([| "A"; "B"; "A"; "C"; "B"; "A"; "A"; "B"; "C" |], "participant"),
            ReadOnlySeries.Create([| 2.; nan; nan; nan; 10.; nan; 5.; nan; nan |], "hours"),
            ReadOnlySeries.Create(Array.create 9 1, "visits"),
            ReadOnlySeries.Create(Array.init 9 (fun i -> if i = 2 then NaValue<decimal>.Na else amount 0.10M), "fee")
        )
    let groups = data |> Frame.groupByColumns [ participant ]
    let result =
        data
        |> Frame.withSeries (groups.RunningTotal(hours))
        |> Frame.withSeries (groups.RunningTotal(hours, Missing.Omit).WithName("known"))
        |> Frame.withSeries (groups.RunningTotal(visits))
        |> Frame.withSeries (groups.RunningTotal(fee, missing = Missing.Omit))
    Assert.Equal<float>([| 2.; nan; nan; nan; nan; nan; nan; nan; nan |], result.Column<float>("hours_running_total"))
    Assert.Equal<float>([| 2.; nan; nan; nan; 10.; nan; 7.; nan; nan |], result.Column<float>("known"))
    let counts = result.Column<NaInt<int64>>("visits_running_total") |> Seq.map NaInt<int64>.op_Explicit
    Assert.Equal<int64>([| 1L; 1L; 2L; 1L; 2L; 3L; 4L; 3L; 2L |], counts)
    let fees = result.Column<NaValue<decimal>>("fee_running_total")
    Assert.False(fees[2].HasValue)
    Assert.Equal(0.30M, fees[6].Value)

[<Fact>]
let ``filling uses the nearest reading of the same participant up to the limit`` () =
    let participant = Col.Named<string>("participant")
    let hours = Col.Named<float>("hours")
    let data =
        ReadOnlyDataFrame.Create(
            ReadOnlySeries.Create([| "A"; "B"; "A"; "C"; "B"; "A"; "A"; "B"; "C" |], "participant"),
            ReadOnlySeries.Create([| 2.; nan; nan; nan; 10.; nan; 5.; nan; nan |], "hours")
        )
    let groups = data |> Frame.groupByColumns [ participant ]
    let filled =
        data
        |> Frame.withSeries (groups.FillForward(hours, 1))
        |> Frame.withSeries (groups.FillBackward(hours, limit = 1))
    let forward = Col.Named<float>("hours_filled_forward")
    Assert.Equal<float>([| 2.; nan; 2.; nan; 10.; nan; 5.; 10.; nan |], filled.Column forward)
    Assert.Equal<float>([| 2.; 10.; nan; nan; 10.; 5.; 5.; nan; nan |], filled.Column<float>("hours_filled_backward"))
    let totals = (filled |> Frame.groupByColumns [ participant ]).RunningTotal(forward, Missing.Omit)
    Assert.Equal<float>([| 2.; nan; 4.; nan; 10.; nan; 9.; 20.; nan |], totals)

[<Fact>]
let ``a decimal change can use a floating point result while the mean stays decimal`` () =
    let fee = Col.Named<decimal>("fee")
    let data =
        ReadOnlyDataFrame.Create(
            ReadOnlySeries.Create([| "A"; "B"; "A" |], "site"),
            ReadOnlySeries.Create([| 0.1M; 3M; 0.3M |], "fee")
        )
    let groups = data |> Frame.groupByColumns [ site ]
    Assert.Equal<float>([| nan; nan; 0.1 |], groups.Lag<decimal, float>(fee, 1))
    Assert.Equal<float>([| nan; nan; 0.2 |], groups.Difference<decimal, float>(fee, 1))
    let means = groups.Mean(fee)
    Assert.Equal(0.2M, means[0].Value)
    Assert.Equal(3M, means[1].Value)
    Assert.Equal(0.2M, means[2].Value)

[<Fact>]
let ``decimal means propagate missing fees by default and never replace them with zero`` () =
    let fee = Col.Named<NaValue<decimal>>("fee")
    let amounts = [| NaValue<decimal>.op_Implicit 12.50M; NaValue<decimal>.Na |]
    let data =
        ReadOnlyDataFrame.Create(ReadOnlySeries.Create([| "A"; "A" |], "site"), ReadOnlySeries.Create(amounts, "fee"))
    let result =
        data
        |> Frame.groupByColumns [ site ]
        |> Frame.summarize [ fee.Mean().As("all"); fee.Mean(Missing.Omit).As("known") ]
    let all = result.Column<NaValue<decimal>>("all")
    let known = result.Column<NaValue<decimal>>("known")
    Assert.False(all[0].HasValue)
    Assert.Equal(12.50M, known[0].Value)

[<Fact>]
let ``a custom sum receives the same present durations as the built in sum`` () =
    let data = attendance [| 1.; nan; nan; 2.; nan |]
    let result =
        data
        |> Frame.withColumn (site.Trim())
        |> Frame.groupByColumns [ site ]
        |> Frame.summarize
            [
                hours.Sum(Missing.Omit)
                hours.Summarize("total", (fun values -> Stats.SumChecked<float>(values)), Missing.Omit)
                hours.Summarize("first", fun values -> values[0])
            ]
    Assert.Equal<float>([| 3.; nan |], result.Column<float>("hours_sum"))
    Assert.Equal<float>(result.Column<float>("hours_sum"), result.Column<float>("total"))
    Assert.All(result.Column<float>("first"), fun x -> Assert.True(Double.IsNaN(x)))

[<Fact>]
let ``each site keeps its scores and its recorded fees`` () =
    let score = Col.Named<float>("score")
    let fee = Col.Named<NaValue<decimal>>("fee")
    let amount (value: decimal) = NaValue<decimal>.op_Implicit value
    let visits =
        ReadOnlyDataFrame.Create(
            ReadOnlySeries.Create([| " A "; " B "; "B"; "A"; "A" |], "site"),
            ReadOnlySeries.Create([| 5.; 8.; 6.; 7.; 6. |], "score"),
            ReadOnlySeries.Create([| amount 0M; amount 12.50M; NaValue<decimal>.Na; amount 7.50M; amount 0M |], "fee")
        )
    let result =
        visits
        |> Frame.withColumn (site.Trim())
        |> Frame.groupByColumns [ site ]
        |> Frame.summarize
            [
                score.Sum()
                score.Min()
                score.Max()
                score.Variance()
                score.StandardDeviation()
                score.Median()
                score.Quantile(0.25)
                fee.Sum(Missing.Omit)
                fee.CountDistinct(Missing.Omit)
                fee.Quantile(0.5, QuantileMethod.Linear, Missing.Omit)
            ]
    Assert.Equal<float>([| 18.; 14. |], result.Column<float>("score_sum"))
    Assert.Equal<float>([| 5.; 6. |], result.Column<float>("score_min"))
    Assert.Equal<float>([| 7.; 8. |], result.Column<float>("score_max"))
    Assert.Equal<float>([| 1.; 2. |], result.Column<float>("score_variance"))
    Assert.Equal<float>([| 1.; sqrt 2. |], result.Column<float>("score_standard_deviation"))
    Assert.Equal<float>([| 6.; 7. |], result.Column<float>("score_median"))
    Assert.Equal<float>([| 5.5; 6.5 |], result.Column<float>("score_quantile"))
    Assert.Equal<NaValue<decimal>>([| amount 7.50M; amount 12.50M |], result.Column<NaValue<decimal>>("fee_sum"))
    Assert.Equal<float>([| 0.; 12.5 |], result.Column<float>("fee_quantile"))
    Assert.Equal<NaInt<int>>(
        [| NaInt<int>.FromValue 2; NaInt<int>.FromValue 1 |],
        result.Column<NaInt<int>>("fee_distinct")
    )
