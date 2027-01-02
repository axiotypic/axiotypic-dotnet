# Axiotypic.DataFrames.FSharp

Use `Frame` to find typed columns, and to select, clean and group rows in a pipeline. The examples also use
[Axiotypic.Statistics](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Statistics/README.md)
for statistics such as the median.

**In a browser app on .NET 11, set `UseMonoRuntime` to `false`.** Without it, the build fails with the error
`AXNU0001`, because `Axiotypic.Numerics`, which this package uses, can return wrong values on the default runtime. The
[installation guide](https://github.com/axiotypic/axiotypic-dotnet/blob/main/README.md#use-a-package-in-a-browser-app)
shows how.

## Bind columns

Use `Frame.schema` for a list of fields with different types. The functions take the frame last so that
you can use a pipeline. F# `float` corresponds to C# `double`.

```fsharp
open Axiotypic.DataFrames
open Axiotypic.Statistics
open Axiotypic.DataFrames.FSharp

let site = Col.Named<string>("site")
let hours = Col.Named<float>("hours")
let schema = Frame.schema [ site; hours ]
let visits =
    DataFrame.Create(
        Series.Create([| 0.; 2. |], "hours"),
        Series.Create([| "A"; "B" |], "site")
    )

let report = visits |> Frame.checkExact schema
let columns = visits |> Frame.bind schema
let secondSite = columns.Column(site)[1] // "B"
let mean = visits |> Frame.column hours |> fun times -> times.Mean<float>() // 1
```

`Frame.bind` accepts extra columns. `Frame.bindExact` rejects them. Both require unique, case-sensitive
matches and share the selected series. Use `Frame.columnAt<float> 0` for a repeated or unnamed column.
Bind again after replacing a column. For all mismatches, inspect `report.Issues` before binding.

## Select rows and columns

Use the visits above to keep positive durations and the corresponding weights.

```fsharp
let kept = visits |> Frame.selectRows (hours.Matches(fun h -> h > 0.))
let weights = kept.Apply([| 1.; 3. |]) // [| 3. |]
let durations =
    visits
    |> Frame.selectColumns [ site; hours ]
    |> Frame.takeRows kept
    |> Frame.withColumn (hours.Map("minutes", fun h -> 60. * h))
    |> Frame.dropColumns [ hours ]
    |> Frame.renameColumn site "clinic"
    |> Frame.withSeries (Series.Create(weights, "weight"))
// One row with clinic "B", 120 minutes and weight 3.
```

`Frame.withSeries` accepts a named series. `Frame.withColumn` computes a column from the current input.
Both replace a matching name in place or append a new name. Use `Frame.selectMask` with a Boolean array
or `Frame.takeIndices [| 1; 0; 1 |]` to repeat and reorder rows. `Frame.filterRows` and `Frame.filterMask`
copy the matching rows in input order.

A projection or `Frame.sliceRows` can share values with the original series. Use `Frame.snapshot` to copy
the values, categories and labels before changing the source.

## Calculate and filter with several columns

Use `Col.Map` to calculate each participant's change in score. The typed references let F# infer the
arguments and result of the function.

```fsharp
open Axiotypic.DataFrames
open Axiotypic.DataFrames.FSharp

let before = Col.Named<int>("before")
let after = Col.Named<int>("after")
let site = Col.Named<string>("site")
let scores =
    DataFrame.Create(
        Series.Create([| 5; 6; 4 |], "before"),
        Series.Create([| 6; 8; 7 |], "after"),
        Series.Create([| "A"; "B"; "A" |], "site")
    )
let change = Col.Map(before, after, "change", fun b a -> a - b)
let report = scores |> Frame.withColumn change // change = [| 1; 2; 3 |]
let atA = site.Matches(fun s -> s = "A")
let high = after.Matches(fun a -> a > 6)
let selected = report |> Frame.filterRows (atA.And(high)) // row 2, change 3
let either = scores |> Frame.selectRows (atA.Or(high)) // rows 0, 1 and 2
let elsewhere = scores |> Frame.selectRows (atA.Not()) // row 1
let gain = Col.Matches(site, before, after, fun s b a -> s = "A" && a - b > 1)
let improved = scores |> Frame.filterRows gain // row 2
```

`Col.Map`, `Col.Matches` and `Col.MatchesNullable` take two or three columns. The frame checks all references first.
Your function receives values in row order, including missing values. An exception stops the operation and reaches
the caller. A calculated column has its own storage and no categories or labels.

Return `System.Nullable()` from a `MatchesNullable` test for an unknown answer. `And` skips the right test when the
left is false. `Or` skips it when the left is true. Both test the right side when the left is unknown. `Not` preserves
unknown. The default policy rejects the first unknown final result and reports the zero-based row number.
Choose `UnknownRowPolicy.Keep` or `UnknownRowPolicy.Discard` to include or exclude those rows. Mixing policies raises
`ArgumentException` when you combine the conditions. Boolean tests work with any policy.

## Clean and group rows

Each participant has one row. Trim the site names before counting participants. Keep the row with a missing
duration in the count and omit it from the mean.

```fsharp
open Axiotypic.DataFrames
open Axiotypic.Statistics
open Axiotypic.DataFrames.FSharp

let site = Col.Named<string>("site")
let hours = Col.Named<float>("hours")
let visits =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| " A "; " B "; "B"; "A"; "A" |], "site"),
        ReadOnlySeries.Create([| 0.; 2.; 0.; 2.; nan |], "hours")
    )

let clean = visits |> Frame.withColumn (site.Trim())
let profile = clean |> Frame.profile // profile[1].MissingCount is 1
let groups = clean |> Frame.groupByColumns [ site ]
let bySite =
    groups
    |> Frame.summarize [
        Rows.Count().As("participants")
        hours.CountPresent().As("recorded")
        hours.Mean(Missing.Omit).As("mean_hours")
    ]

let firstSite = clean |> Frame.takeRows (groups |> Frame.members 0)
let repeated = clean |> Frame.groupByColumns [ site; hours ] |> Frame.duplicateRows
let latest = clean |> Frame.distinctRows DuplicateRetention.Last [ site ]
```

Site A has three participants and B has two. Both sites have two recorded durations with a mean of one hour.
`hours.Mean()` would give NaN at A because one duration is missing. With `Missing.Omit` a site with no
recorded durations still has a row, with a recorded count of zero and a missing mean. Use
`clean |> Frame.dropMissing [ hours ]` only when the whole analysis requires recorded durations.

Reuse `groups` while the input stays unchanged, or call `Frame.snapshot` before grouping. Group zero contains
rows 0, 3 and 4. No site and duration pair repeats. Keeping the last row per site gives rows 4 and 2 in
the order the sites first appeared.

For a separate schedule, give participants without a recorded duration three hours. The report keeps ties in
input order. The original durations stay unchanged.

```fsharp
let whole = Col.Named<int>("whole_hours")
let report =
    clean
    |> Frame.withColumn (site.Recode(readOnlyDict [ ("A", "Alpha") ]))
    |> Frame.withColumn (hours.FillMissing(3.))
    |> Frame.withColumn (hours.ConvertChecked(whole))
    |> Frame.sortRows [ whole.Descending(MissingPlacement.Last) ]
// whole_hours = [| 3; 2; 2; 0; 0 |]
```

Checked conversion can round or truncate. See the [C# guide](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.DataFrames/README.md#clean-and-group-rows)
for rules on missing values, decimal means, categories and labels.

## Put numbers in bins

Give the edges of the bins and the side that is closed. An edge belongs to the bin on its closed side, so 25 starts
the second band here. Open ends add a band below the first edge and one from the last.

```fsharp
open Axiotypic
open Axiotypic.DataFrames
open Axiotypic.DataFrames.FSharp
open Axiotypic.Numerics

let age = Col.Named<NaInt<int>>("age")
let ageBand = Col.Named<NaValue<string>>("age_band")
let ages = [| NaInt<int> 14; NaInt<int> 15; NaInt<int> 24; NaInt<int> 25; NaInt<int>.Na |]
let survey = ReadOnlyDataFrame.Create(ReadOnlySeries.Create(ages, "age"))

let bands = NumericBins.FromWholeNumbers([ 15; 25; 35 ], ClosedSide.Left, openEnds = true)
let banded = survey |> Frame.withColumn (age.Bin(ageBand, bands))
// age_band = below 15, 15–24, 15–24, 25–34, NA
```

Without `openEnds`, the age of 14 is an error. Use the same `bands` on another frame to get the same categories. See the
[C# guide](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.DataFrames/README.md#put-numbers-in-bins)
for the names of the bins and for groups of about equal size.

## Compare repeated visits

Sort by visit date first. Here participants alternate. A lag on the whole series gives participant 2 a score of 10
from participant 1. Grouping keeps each participant's visits in input order. Use `Frame.withSeries` to add the
results in the original row order.

```fsharp
open Axiotypic.DataFrames
open Axiotypic.DataFrames.FSharp

let participant = Col.Named<int>("participant")
let score = Col.Named<float>("score")
let visits =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| 1; 2; 1; 2 |], "participant"),
        ReadOnlySeries.Create([| 10.; 50.; 11.; 52. |], "score")
    )

let across = visits.Column(score).Lag<float> 1 // Wrong for visits: nan, 10, 50, 11
let byParticipant = visits |> Frame.groupByColumns [ participant ]
let compared =
    visits
    |> Frame.withSeries (byParticipant.Lag<float>(score, 1))
    |> Frame.withSeries (byParticipant.Difference<float>(score, 1))
    |> Frame.withSeries (byParticipant.Rank(score))
    |> Frame.withSeries (byParticipant.Mean(score, Missing.Omit))
```

The `score_lag` column holds `[| nan; nan; 10.; 50. |]`. The `score_mean` column holds `[| 10.5; 51.; 10.5; 51. |]`.
See the [visit example](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.DataFrames/README.md#compare-visits-within-each-participant)
for tied ranks, missing scores and decimal results.

`RollingCountPresent` counts the scores that each participant has recorded in their last few visits. A window of three
covers the current visit and the two before it.

```fsharp
let recent = byParticipant.RollingCountPresent(score, 3) // 1, 1, 2, 2
```

See [recent readings](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.DataFrames/README.md#count-recent-readings)
for gaps, the first visits and rows without a participant.

`RollingSum` and `RollingMean` use the same windows. The last argument is how many scores a window needs. With fewer, the
result is missing.

```fsharp
let sums = byParticipant.RollingSum(score, 3, 2) // nan, nan, 21, 102
let means = byParticipant.RollingMean(score, 3, 2) // nan, nan, 10.5, 51
```

See [rolling sums and means](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.DataFrames/README.md#sum-and-average-recent-readings)
for result types, overflow and the cost of a long window.

`RunningTotal` adds up each participant's scores so far, in the original row order.

```fsharp
let totals = byParticipant.RunningTotal(score) // 10, 50, 21, 102
```

A missing score makes that participant's total missing from then on. Pass `Missing.Omit` as the second argument to leave
only that row missing. See [running totals](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.DataFrames/README.md#total-the-readings-so-far)
for result types, overflow and rows without a participant.

`FillForward` and `FillBackward` fill gaps from the same participant's nearest score, up to a number of rows that you give.

```fsharp
let filled = byParticipant.FillForward(score, 1) // score_filled_forward
```

See [filling gaps](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.DataFrames/README.md#fill-gaps-from-a-neighboring-visit)
for the limit and for rows without a participant. `FillBackward` uses later scores, so do not use it to prepare the inputs
of a prediction.

## Summarize a column by group

Reuse the groups from the attendance example. Both sites have two recorded durations, zero and two hours.
The custom sum calls `Stats.SumChecked` on each site's recorded values in input order.

```fsharp
let durations =
    groups
    |> Frame.summarize [
        hours.Sum(Missing.Omit)
        hours.Min(Missing.Omit)
        hours.Max(Missing.Omit)
        hours.CountDistinct(Missing.Omit)
        hours.Summarize("total", (fun values -> Stats.SumChecked<float>(values)), Missing.Omit)
        hours.Median(Missing.Omit)
    ]
let totals = durations.Column<float>("hours_sum") // 2, 2
let same = durations.Column<float>("total") // 2, 2
```

Without `Missing.Omit` each calculation gives a missing result at A. A site with no recorded durations keeps its
row and has missing results even with `Missing.Omit`. The function only runs when it has values to use.
See the [C# guide](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.DataFrames/README.md#summarize-a-column-by-group)
for result types and category order. [Statistics](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.Statistics/README.md#summaries-by-group)
adds variance, standard deviation, median and quantiles.

## Combine and reshape frames

The [visit examples](https://github.com/axiotypic/axiotypic-dotnet/tree/main/numerics/samples/CombineVisits)
give the two score batches and a fee table. Match columns by name when appending. Turn the two stages
into columns, then look up each site's fee. Several visits can share a site. A second fee row for the
same site would duplicate visits, so the join rejects it.

```fsharp
let stage = Col.Named<string>("stage")
let score = Col.Named<float>("score")
let visits = before |> Frame.appendRows after |> Frame.pivotWider stage score 4
let site = Col.Named<string>("site")
let code = Col.Named<string>("code")
let joined = visits |> Frame.joinWithPositions JoinKind.Left JoinRelationship.ManyToOne 3 site code fees
let matched = visits |> Frame.join JoinKind.Inner JoinRelationship.ManyToOne 3 site code fees
let observations =
    joined.Frame
    |> Frame.pivotLonger "stage" "score" [ Col.Named<float>("before"); Col.Named<float>("after") ]
```

The pivot allows four columns, including the two identifiers. Each join allows three rows.
`matched` has the two visits with a fee row. `joined.Frame` has all three visits, with NaN for the missing fee.
`joined.RightRows` gives the source positions 0, -1 and 0. Use the
[frame methods](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.DataFrames/README.md#combine-and-reshape-frames)
directly to pass a cell limit or a function to combine repeated observations.

### Check coverage before joining

Suppose visits list sites A and B. The fee table lists B and C but leaves the amount for B blank.
Only A lacks a fee record. Only C lacks a visit.

```fsharp
let twoVisits = ReadOnlyDataFrame.Create(ReadOnlySeries.Create([| "A"; "B" |], "site"))
let siteFees =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| "B"; "C" |], "code"),
        ReadOnlySeries.Create([| nan; 5. |], "amount")
    )
let check = twoVisits |> Frame.reconcileKeys JoinRelationship.ManyToOne site code siteFees
let needsFee = twoVisits |> Frame.takeRows check.LeftOnly // A
let unusedFees = siteFees |> Frame.takeRows check.RightOnly // C
```

`Frame.reconcileKeys` reads only key values. B matches, so `check.MatchedLeft.Indices` contains 1,
`check.MatchedRight.Indices` contains 0 and `check.PairCount` is `1L`. The selections own their positions.
Each lists a row at most once in its own input order. Use `Frame.joinWithPositions` to get pairs.

With two B rows on each side, `ManyToMany` gives four pairs and two matched rows per side. The 64-bit
count needs no row limit because the operation never builds the pairs. To require exact coverage, choose
`OneToOne` and check that `LeftOnly.Count` and `RightOnly.Count` are both zero.

### Keep rows from both files

Use a full join to include visits without fees and fees without visits in one table.

```fsharp
let full = twoVisits |> Frame.joinWithPositions JoinKind.Full JoinRelationship.ManyToOne 3 site code siteFees
let sites = full.Frame.Column(site) // A, B, C
```

The left positions are 0, 1, -1. The right positions are -1, 0, 1. A and B both have a missing amount.
Only B has a fee record. C has no visit, so its site comes from the right. A position of -1 marks an
absent row and cannot go into a row selection.

A full join adds unmatched right rows in input order after the left join rows. All rows count against the limit.
A match keeps the left spelling. A right-only row supplies its own key parts for the left columns. In that case,
key pairs must agree on category levels, including unused ones, category order and value labels. The same rules
apply to `Frame.join`, `Frame.joinOn` and `Frame.joinOnWithPositions`.

### Keep every fee record

Use a right join to follow the fee file. Each fee record gets one row per matching visit in visit order.
A fee without a visit keeps its place. A visit without a fee drops out.

```fsharp
let byFee = twoVisits |> Frame.joinWithPositions JoinKind.Right JoinRelationship.ManyToOne 2 site code siteFees
let feeSites = byFee.Frame.Column(site) // B, C
```

The left positions are 1, -1. The right positions are 0, 1. B has a record with a blank amount. C has no visit.
`ManyToOne` still requires unique present keys in the fee file. Each pair and each unmatched fee record counts
toward the limit. Only left non-key columns can need gaps. The key and metadata rules match those for a full join.

### Match more than one column

Return to the three visits in the score files. When sites number visits independently, match the site and
visit together. A report for visit 101 at A cannot supply a region for visit 101 at B. Use `AllowMissing()`
before the join so that a visit without a report can have a missing region.

```fsharp
open Axiotypic

let visit = Col.Named<int>("visit")
let keys: (ColumnRef * ColumnRef) list = [ site, code; visit, visit ]
let coverage = visits |> Frame.reconcileKeysOn JoinRelationship.ManyToOne keys reports
let regions = reports |> Frame.withColumn (Col.Named<string>("region").AllowMissing())
let allVisits = visits |> Frame.joinOnWithPositions JoinKind.Left JoinRelationship.ManyToOne 3 keys regions
let reported = visits |> Frame.joinOn JoinKind.Inner JoinRelationship.ManyToOne 3 keys regions
let region = allVisits.Frame.Column<NaValue<string>>("region")
```

Each pair must agree on type and comparison rules. `ManyToOne` checks that each complete pair of site and
visit occurs at most once in the reports. A missing part prevents a match and does not count as a duplicate.
The result keeps both left keys. A right position of -1 means the visit has no report.

Joins keep column types. A full join can leave gaps in non-key columns on either side. `AllowMissing()` keeps
categories, order and labels. It converts text to `NaValue<string>`, Booleans to `NaValue<bool>` and integers
to `NaInt<_>`. It rejects the maximum integer of its type, which represents NA.

### Join each visit to the latest earlier reading

`Frame.joinAsOf` matches each visit to the most recent reading that existed at the time of the visit. This example
accepts a reading at the same instant and ignores one more than three minutes old. Its last number is the row limit.

```fsharp
open System
open Axiotypic
open Axiotypic.DataFrames
open Axiotypic.DataFrames.FSharp

let participant = Col.Named<string>("participant")
let visited = Col.Named<DateTimeOffset>("visited")
let at minute = DateTimeOffset(2024, 2, 29, 9, minute, 0, TimeSpan.Zero)

let clinic =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| "A"; "B"; "A"; "C" |], "participant"),
        ReadOnlySeries.Create([| at 4; at 5; at 6; at 6 |], "visited")
    )
let readings =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create([| "A"; "B"; "A"; "A" |], "participant"),
        ReadOnlySeries.Create([| at 1; at 4; at 6; at 6 |], "measured"),
        ReadOnlySeries.Create([| 98.; 85.; 97.; 96. |], "pressure")
    )
    |> Frame.withColumn (Col.Named<DateTimeOffset>("measured").AllowMissing())
let measured = Col.Named<NaValue<DateTimeOffset>>("measured")

let latest =
    clinic
    |> Frame.joinAsOf
        ExactTimes.Include
        (TimeSpan.FromMinutes 3.)
        4
        visited
        measured
        [ (participant, participant) ]
        readings
let pressure = latest.Frame.Column<float>("pressure") // 98, 85, 96, nan
let rows = latest.RightRows // 0, 1, 3, -1
```

Every visit stays once, in its original order. C has no reading, so its right position is -1. `AllowMissing()` lets the
reading time hold that gap. A has two readings at minute 6, and the last one in input order matches.

Sort each participant's rows by time in both frames first. The join raises `ArgumentException` if times go back.
Participants can alternate. An empty key list puts all rows on one timeline, and `TimeSpan.MaxValue` sets no age limit.
The [C# guide](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.DataFrames/README.md#join-each-visit-to-the-latest-earlier-reading)
lists the other rules.
