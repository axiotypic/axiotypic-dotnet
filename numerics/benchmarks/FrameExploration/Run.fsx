#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../../../eng/samples/Sample.fs"
#load "BuildLibraries.fs"

#I "../../samples/bin"
#r "Axiotypic.Core.dll"
#r "Axiotypic.Collections.dll"
#r "Axiotypic.Numerics.dll"
#r "Axiotypic.DataFrames.dll"
#r "Axiotypic.DataFrames.FSharp.dll"
#r "Axiotypic.Statistics.dll"

// The same three tasks as Run.cs. Both compare what they print with expected.txt.

open System
open System.Globalization
open System.IO
open System.Text.RegularExpressions
open Axiotypic
open Axiotypic.DataFrames
open Axiotypic.DataFrames.FSharp
open Axiotypic.Numerics
open Axiotypic.Numerics.RandomNumbers
open Axiotypic.Statistics.Distributions

CultureInfo.CurrentCulture <- CultureInfo.InvariantCulture
let output = ResizeArray<string>()
let show (line: string) = output.Add line
let list (values: seq<'T>) = String.Join(", ", values)
let some (text: string) = NaValue<string>.op_Implicit text
let na = NaValue<string>.Na

let outcome (action: unit -> 'T) =
    try
        action () |> ignore
        "accepted"
    with :? ArgumentException ->
        "rejected"

// Line 1 of the file holds the names, so the first record is on line 2.
let records = [| 2, "A-01", "A"; 3, "A-02", "A"; 4, "B-03", "A"; 5, "C_04", "C"; 6, null, "B" |]
let weights = [| 1.; 3.; 2.; 0.; 4. |]
let id = Col.Named<string>("id")
let declared = Col.Named<string>("declared")
let code = Col.Named<NaValue<string>>("code")
let problem = Col.Named<NaValue<string>>("problem")
let count = Col.Named<int>("count")
let labels =
    ReadOnlyValueLabelCollection<string>(
        [ ValueLabel<string>("A", "Ash"); ValueLabel<string>("B", "Birch"); ValueLabel<string>("C", "Cedar") ]
    )
let survey =
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create(records |> Array.map (fun (line, _, _) -> line), "line"),
        ReadOnlySeries.Create(records |> Array.map (fun (_, id, _) -> id), "id"),
        ReadOnlySeries.Create(
            records |> Array.map (fun (_, _, site) -> site),
            "declared",
            ReadOnlyCategorySet.Create(ReadOnlySpan [| "A"; "B"; "C" |]),
            labels
        )
    )

show "== Extract a site code"
let pattern = Regex(@"^([A-Z])-[0-9]{2}\z", RegexOptions.CultureInvariant)
let extract (text: string) =
    if isNull text then
        na
    else
        let found = pattern.Match text
        if found.Success then some found.Groups[1].Value else na
let explain (text: string) =
    if isNull text then some "missing"
    elif pattern.IsMatch text then na
    else some "malformed"
let coded = survey |> Frame.withColumn (id.Map("code", extract)) |> Frame.withColumn (id.Map("problem", explain))
let differs =
    Col.MatchesNullable(
        code,
        declared,
        (fun c d -> if c.HasValue then Nullable(c.Value <> d) else Nullable()),
        UnknownRowHandling.Discard
    )
let mismatch = coded |> Frame.selectRows differs
let positions (selection: RowSelection) =
    selection.Indices
    |> Seq.map (fun position ->
        let line, _, _ = records[position]
        $"{position} (source line {line})")
    |> list
show $"code: {list (coded.Column code)}"
show $"problem: {list (coded.Column problem)}"
for reason in [ "malformed"; "missing" ] do
    let rows = coded |> Frame.selectRows (problem.Matches(fun value -> value.HasValue && value.Value = reason))
    show $"{reason} rows: {positions rows}"
let answers =
    Col.Map(
        code,
        declared,
        "disagreement",
        fun c d ->
            if not c.HasValue then "unknown"
            elif c.Value <> d then "yes"
            else "no"
    )
show $"""disagreement: {list ((coded |> Frame.withColumn answers).Column<string>("disagreement"))}"""
show $"rows that disagree: {positions mismatch}"
let row = mismatch.Indices[0]
show $"code at that row: {coded.Column(code)[row]}, declared {coded.Column(declared)[row]}"
let mapped = survey |> Frame.withColumn (declared.Map(fun text -> text))
for name, series in [ "declared site", survey.Column declared; "declared site after Map", mapped.Column declared ] do
    show
        $"{name}: categorical {series.IsCategorical}, labels {if series.HasValueLabels then series.ValueLabels.Count else 0}"

let trailing = if pattern.IsMatch "A-01\n" then "accepted" else "malformed"
show $"\"A-01\" with a line break after it: {trailing}"

show "== Count the codes"
let levels = ReadOnlyCategorySet.CreateOrdered(ReadOnlySpan [| some "A"; some "B"; some "C" |])
// A row for each declared level, with the count and the share of the rows that have a code.
let countLevels (codes: IReadOnlySeries<NaValue<string>>) =
    let counts = ReadOnlySeries.Create(Seq.toArray codes, "code", levels).CategoryCounts()
    let valid = float (Array.sum counts)
    ReadOnlyDataFrame.Create(
        ReadOnlySeries.Create(Seq.toArray levels, "code", levels),
        ReadOnlySeries.Create(counts, "count"),
        ReadOnlySeries.Create(counts |> Array.map (fun n -> float n / valid), "share")
    )
// A row for each code that occurs, in the order of the first row that has it.
let countObserved frame =
    frame |> Frame.filterRows (code.IsPresent()) |> Frame.groupByColumns [ code ] |> Frame.summarize [ Rows.Count() ]
// CountDistinct summarizes groups, so one constant column puts every row in the same group.
let distinct frame =
    let summary =
        frame
        |> Frame.withColumn (code.Map("all", fun _ -> true))
        |> Frame.groupByColumns [ Col.Named<bool>("all") ]
        |> Frame.summarize [ code.CountDistinct(MissingValueHandling.Omit) ]
    summary.Column<NaInt<int>>("code_distinct")[0]
let counts (table: ReadOnlyDataFrame) =
    Seq.zip (table.Column code) (table.Column count) |> Seq.map (fun (level, n) -> $"{level} {n}") |> list
let shares (table: ReadOnlyDataFrame) =
    table.Column<float>("share")
    |> Seq.map (fun share -> share.ToString("0.0000", CultureInfo.InvariantCulture))
    |> list
let codes (values: NaValue<string> array) = ReadOnlyDataFrame.Create(ReadOnlySeries.Create(values, "code"))
let table = countLevels (coded.Column code)
show $"levels: {list (table.Column code)}"
show $"counts of the levels: {list (table.Column count)}"
show $"share of valid rows: {shares table}"
let reasons =
    coded
    |> Frame.filterRows (problem.IsPresent())
    |> Frame.groupByColumns [ problem ]
    |> Frame.summarize [ Rows.Count() ]
let excluded = Seq.map2 (fun n reason -> $"{n} {reason}") (reasons.Column count) (reasons.Column problem)
show $"excluded: {list excluded}"
show $"observed groups: {counts (countObserved coded)}"
show $"distinct observed codes: {distinct coded}"
let profile = coded |> Frame.selectColumns [ code ] |> Frame.profile
show $"distinct observed codes, from Profile: {profile[0].DistinctCount}"
show $"levels with no rows: {list ((table |> Frame.filterRows (count.Matches(fun n -> n = 0))).Column code)}"

// Equal counts keep the order of the table that is sorted. The two tables start in different orders.
let tie = codes [| some "B"; some "A"; some "A"; some "B" |]
let byCount = Frame.sortRows [ count.Descending(MissingPlacement.Last) ]
show $"tie, by level: {counts (countLevels (tie.Column code) |> byCount)}"
show $"tie, by first row: {counts (countObserved tie |> byCount)}"
let none = codes [| na; na |]
show $"no valid codes, by level: {counts (countLevels (none.Column code))}"
show $"no valid codes, share: {shares (countLevels (none.Column code))}"
show $"no valid codes, observed groups: {(countObserved none).RowCount}"
show $"no valid codes, distinct: {distinct none}"

// A code that is not a declared level.
let unknown = codes [| some "A"; some "D"; some "A" |]
let byLevel = outcome (fun () -> countLevels (unknown.Column code))
show $"unknown code D, by level: {byLevel}"
show $"unknown code D, observed groups: {counts (countObserved unknown)}"

show "== Sample the rows"
let seeded () = Pcg64Dxsm(1660)
let withReplacement rows size (random: IRandomSource) =
    ArgumentOutOfRangeException.ThrowIfNegative size
    RowSelection.Create(rows, Array.init size (fun _ -> random.NextInt32 rows))
let withoutReplacement rows size (random: IRandomSource) =
    // Array.truncate would return no rows for a negative size.
    ArgumentOutOfRangeException.ThrowIfNegative size
    ArgumentOutOfRangeException.ThrowIfGreaterThan(size, rows)
    let positions = Array.init rows (fun i -> i)
    random.Shuffle(Span positions)
    RowSelection.Create(rows, Array.truncate size positions)
let repeats = RowSelection.Create(survey.RowCount, [| 2; 0; 2 |])
show $"""positions 2, 0, 2: lines {list ((survey |> Frame.takeRows repeats).Column<int>("line"))}"""
show $"records: {repeats.Apply records |> Seq.map (fun (_, id, _) -> id) |> list}"
show $"weights: {list (repeats.Apply weights)}"
let same (first: RowSelection) (second: RowSelection) = Seq.forall2 (=) first.Indices second.Indices
let distinctRows (selection: RowSelection) = (Seq.distinct selection.Indices |> Seq.length) = selection.Count
let drawn = withReplacement survey.RowCount 8 (seeded ())
let three = withoutReplacement survey.RowCount 3 (seeded ())
let all = withoutReplacement survey.RowCount 5 (seeded ())
show $"with replacement, repeated: {same drawn (withReplacement survey.RowCount 8 (seeded ()))}"
show $"without replacement, distinct: {distinctRows three}"
show $"without replacement, repeated: {same three (withoutReplacement survey.RowCount 3 (seeded ()))}"
show $"all rows, each once: {Seq.toList (Seq.sort all.Indices) = [ 0..4 ]}"
let empty = survey |> Frame.takeRows (withoutReplacement survey.RowCount 0 (seeded ()))
show $"empty sample: {empty.RowCount} rows, columns {empty.Count}"
let six = outcome (fun () -> withoutReplacement survey.RowCount 6 (seeded ()))
show $"six rows of five without replacement: {six}"
let fromNone = outcome (fun () -> withReplacement 0 3 (seeded ()))
show $"three rows of an empty frame with replacement: {fromNone}"

show "== Sample with weights"
let draws = 20_000
// With replacement. The multinomial distribution checks the weights and says how often to repeat each row.
let weighted (weights: float array) size (random: IRandomSource) =
    let repeats = MultinomialDistribution.FromWeights(size, ReadOnlySpan weights).Sample random
    RowSelection.Create(
        weights.Length,
        repeats |> Array.mapi (fun row times -> Array.replicate times row) |> Array.concat
    )
// Efraimidis and Spirakis (2006), https://doi.org/10.1016/j.ipl.2005.11.003. The largest values of log(u) / weight win.
// That division overflows for tiny weights, so compare log(-log(u)) - log(weight) instead. The smallest values win.
// Here -log(u) comes from the exponential distribution, which never gives zero. A zero would win whatever its weight.
let weightedWithoutReplacement (weights: float array) size (random: IRandomSource) =
    if weights |> Array.exists (fun weight -> not (Double.IsFinite weight) || weight < 0.) then
        raise (ArgumentOutOfRangeException(nameof weights))
    let positive = weights |> Array.filter (fun weight -> weight > 0.) |> Array.length
    ArgumentOutOfRangeException.ThrowIfNegative size
    // An empty sample needs a positive weight too, as in the multinomial distribution.
    ArgumentOutOfRangeException.ThrowIfZero(positive, nameof weights)
    ArgumentOutOfRangeException.ThrowIfGreaterThan(size, positive)
    let exponential = ExponentialDistribution 1.
    let keys = weights |> Array.map (fun weight -> log (exponential.Sample random) - log weight)
    let rows =
        [| 0 .. weights.Length - 1 |]
        |> Array.filter (fun row -> weights[row] > 0.)
        |> Array.sortBy (fun row -> keys[row])
        |> Array.truncate size
    RowSelection.Create(weights.Length, rows)
// Four standard errors of the largest share are 0.014. Equal shares would differ by 0.2, so they fail.
let gap (counts: int array) =
    let total = Array.sum weights
    let largest = Array.map2 (fun n weight -> abs (float n / float draws - weight / total)) counts weights |> Array.max
    if largest < 0.02 then "below 0.02" else string largest
let tally (selection: seq<int>) =
    let result = Array.zeroCreate<int> weights.Length
    for row in selection do
        result[row] <- result[row] + 1
    result
let sample = weighted weights draws (seeded ())
let byRow = tally sample.Indices
show $"rows drawn: {sample.Count} of {draws}"
show $"the row of zero weight: {byRow[3]}"
show $"largest gap from the expected share: {gap byRow}"
let rejected values = outcome (fun () -> weighted values 1 (seeded ()))
show $"negative weight: {rejected [| 1.; -1. |]}"
show $"all weights zero: {rejected [| 0.; 0. |]}"
show $"NaN weight: {rejected [| 1.; nan |]}"
let noRows sample = outcome (fun () -> sample [| 0.; 0. |] 0 (seeded ()))
show $"no rows: {(weighted weights 0 (seeded ())).Count}, {(weightedWithoutReplacement weights 0 (seeded ())).Count}"
show $"no rows with all weights zero: {noRows weighted}, {noRows weightedWithoutReplacement}"
let negative =
    [ withReplacement 5; withoutReplacement 5; weighted weights; weightedWithoutReplacement weights ]
    |> List.map (fun sample -> outcome (fun () -> sample -1 (seeded ())))
show $"a sample of -1 rows: {list negative}"
let four = weightedWithoutReplacement weights 4 (seeded ())
let five = outcome (fun () -> weightedWithoutReplacement weights 5 (seeded ()))
show $"without replacement, distinct: {distinctRows four}"
show $"""without replacement, the row of zero weight: {if Seq.contains 3 four.Indices then "drawn" else "absent"}"""
show $"without replacement, more rows than positive weights: {five}"
// The first row that this method takes must follow the weights exactly as one weighted draw does.
let random = seeded ()
let firsts = Array.init draws (fun _ -> (weightedWithoutReplacement weights 1 random).Indices[0])
show $"without replacement, largest gap of the first row: {gap (tally firsts)}"
// The smallest numbers must give the same rows as the same weights at an ordinary scale.
let tiny = weights |> Array.map (fun weight -> weight * 1e-310)
let sameRows (sample: float array -> int -> IRandomSource -> RowSelection) =
    seq { 0..199 } |> Seq.forall (fun seed -> same (sample tiny 3 (Pcg64Dxsm seed)) (sample weights 3 (Pcg64Dxsm seed)))
show $"weights times 1e-310, same rows: {sameRows weighted}, {sameRows weightedWithoutReplacement}"
// The rarest draw, a word of zero, followed by words that give one half.
let zeroThenHalf () =
    let words = System.Collections.Generic.Queue [ 0UL ]
    { new RandomSource() with
        member _.NextUInt64() = if words.Count > 0 then words.Dequeue() else 1UL <<< 63
    }
let winner = (weightedWithoutReplacement [| Double.Epsilon; 1. |] 1 (zeroThenHalf ())).Indices[0]
show $"a random word of zero: row {winner} wins"
show "== Draws with seed 1660, recorded and not worked out by hand"
show $"with replacement: {list drawn.Indices}"
show $"without replacement: {list three.Indices}"
show $"weighted counts: {list byRow}"
show $"weighted without replacement: {list four.Indices}"

let expected = File.ReadAllLines(Path.Combine(__SOURCE_DIRECTORY__, "expected.txt"))
for line in output do
    printfn "%s" line
if Seq.toArray output <> expected then
    let first = Seq.zip output expected |> Seq.takeWhile (fun (found, wanted) -> found = wanted) |> Seq.length
    let line (lines: seq<string>) = lines |> Seq.tryItem first |> Option.defaultValue "no more lines"
    eprintfn "Different from expected.txt at line %d:" (first + 1)
    eprintfn "  expected: %s" (line expected)
    eprintfn "  found: %s" (line output)
    exit 1
