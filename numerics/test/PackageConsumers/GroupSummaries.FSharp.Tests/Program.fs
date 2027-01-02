// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

open System
open Axiotypic
open Axiotypic.DataFrames
open Axiotypic.DataFrames.FSharp
open Axiotypic.Statistics

let site = Col.Named<string>("site")
let score = Col.Named<float>("score")
let visits =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| " A "; " B "; "B"; "A"; "A" |], "site"),
        ReadOnlySeries.Create([| 5.; 8.; 6.; 7.; 6. |], "score")
    )
let groups = visits |> Frame.withColumn (site.Trim()) |> Frame.groupByColumns [ site ]
let result =
    groups
    |> Frame.summarize
        [
            score.Sum()
            score.Variance()
            score.StandardDeviation()
            score.Median()
            score.Quantile(0.25)
            score.Summarize("total", fun values -> Stats.SumChecked<float>(values))
        ]

let check (name: string) expected =
    if (result.Column<float>(name) |> Seq.toArray) <> expected then failwith ("Unexpected scores for " + name)

check "score_sum" [| 18.; 14. |]
check "total" [| 18.; 14. |]
check "score_variance" [| 1.; 2. |]
check "score_standard_deviation" [| 1.; sqrt 2. |]
check "score_median" [| 6.; 7. |]
check "score_quantile" [| 5.5; 6.5 |]
if Seq.toArray (groups.RunningTotal(score)) <> [| 5.; 8.; 14.; 12.; 18. |] then
    failwith "Unexpected running total by site"
if Seq.toArray (groups.RollingCountPresent(score, 2)) <> [| 1; 1; 2; 2; 2 |] then
    failwith "Unexpected count of recent scores by site"
if
    Seq.toArray (groups.RollingSum(score, 2, 1)) <> [| 5.; 8.; 14.; 12.; 13. |]
    || Seq.toArray (groups.RollingMean(score, 2, 1)) <> [| 5.; 8.; 7.; 6.; 6.5 |]
then
    failwith "Unexpected sum or mean of recent scores by site"
let stage = Col.Named<NaValue<string>>("stage")
let na = NaValue<string>.Na
let low = NaValue<string>.op_Implicit "low"
let high = NaValue<string>.op_Implicit "high"
let gaps =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| "A"; "B"; "A"; "B" |], "site"),
        ReadOnlySeries.Create([| low; na; na; high |], "stage")
    )
    |> Frame.groupByColumns [ site ]
if
    Seq.toArray (gaps.FillForward(stage, 1)) <> [| low; na; low; high |]
    || Seq.toArray (gaps.FillBackward(stage, 1)) <> [| low; high; na; high |]
then
    failwith "Unexpected filled stages by site"
Console.WriteLine("Score medians for A and B are 6 and 7.")
