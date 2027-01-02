// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// The package checks also publish this program trimmed, with Native AOT and for the browser, where it must print the
// same lines. It uses no printf, and no union or record of its own, because printf and the methods that F# adds to those
// types use reflection, which the trimmer and the Native AOT compiler warn about.
//
// The expected counts, means and positions come from the worked example in docs/data-frames-plan.md.

open System
open System.Data
open System.Globalization
open System.Linq
open System.Threading
open Axiotypic
open Axiotypic.DataFrames
open Axiotypic.DataFrames.FSharp
open Axiotypic.DataFrames.Import

let require condition message = if not condition then failwith message

let caseId = Col.Named<string>("case")
let site = Col.Named<string>("site")
let hours = Col.Named<float>("hours")
let fee = Col.Named<NaValue<decimal>>("fee")
let score = Col.Named<float>("score")

let visits =
    [
        struct ("001", " A ", Some 0., Some 0.00M, 5.)
        struct ("002", " B ", Some 2., Some 12.50M, 8.)
        struct ("003", "B", Some 0., None, 6.)
        struct ("004", "A", Some 2., Some 7.50M, 7.)
        struct ("005", "A", None, Some 0.00M, 6.)
    ]

let withoutHoursAtB =
    visits
    |> List.map (fun (struct (id, place, duration, amount, points)) ->
        struct (id, place, (if place.Trim() = "B" then None else duration), amount, points))

// The table below has its columns in another order and calls the fee a cost.
let schema = Frame.schema [ caseId; site; hours.NullAs(nan); fee.From("cost"); score ]

// A frame that is presented as a reader keeps its own names and order.
let savedSchema = Frame.schema [ caseId; site; hours.NullAs(nan); fee; score ]

let mapping =
    FrameRows
        .For<struct (string * string * float option * decimal option * float)>()
        .Column(caseId, fun (struct (id, _, _, _, _)) -> id)
        .Column(site, fun (struct (_, place, _, _, _)) -> place)
        .Column(hours, fun (struct (_, _, duration, _, _)) -> defaultArg duration nan)
        .Column(
            fee,
            fun (struct (_, _, _, amount, _)) ->
                match amount with
                | Some value -> NaValue<decimal>.op_Implicit value
                | None -> NaValue<decimal>.Na
        )
        .Column(score, fun (struct (_, _, _, _, points)) -> points)

let table rows =
    let result = new DataTable(Locale = CultureInfo.InvariantCulture)
    result.Columns.Add("score", typeof<float>) |> ignore
    result.Columns.Add("cost", typeof<decimal>) |> ignore
    result.Columns.Add("case", typeof<string>) |> ignore
    result.Columns.Add("site", typeof<string>) |> ignore
    result.Columns.Add("hours", typeof<float>) |> ignore
    let cell value = value |> Option.map box |> Option.defaultValue (box DBNull.Value)

    for struct (id: string, place: string, duration: float option, amount: decimal option, points: float) in rows do
        result.Rows.Add([| box points; cell amount; box id; box place; cell duration |]) |> ignore

    result

let checkSummary (label: string) recordedAtB (frame: ReadOnlyDataFrame) =
    let clean = frame |> Frame.withColumn (site.Trim())
    let summary =
        clean
        |> Frame.groupByColumns [ site ]
        |> Frame.summarize
            [
                Rows.Count().As("participants")
                hours.CountPresent().As("recorded")
                hours.Mean(MissingValueHandling.Omit).As("mean_hours")
            ]
    let sites = summary.Column(site)
    let participants = summary.Column<int>("participants")
    let recorded = summary.Column<int>("recorded")
    let means = summary.Column<float>("mean_hours")
    require (Seq.toList sites = [ "A"; "B" ]) (label + ": the sites differ.")
    require (Seq.toList participants = [ 3; 2 ]) (label + ": the participant counts differ.")
    require (Seq.toList recorded = [ 2; recordedAtB ]) (label + ": the recorded counts differ.")
    require
        (means[0] = 1. && (if recordedAtB = 0 then Double.IsNaN means[1] else means[1] = 1.))
        (label + ": the means differ.")

    // Filling the gap with zero would give 4.00.
    let fees = clean |> Frame.dropMissing [ fee ] |> Frame.column fee
    let meanFee = fees |> Seq.averageBy _.Value
    require (meanFee = 5.00M) (label + ": the mean fee differs.")

    for i in 0 .. sites.Count - 1 do
        Console.WriteLine(
            label
            + ", site "
            + sites[i]
            + ": "
            + string participants[i]
            + " participants, "
            + string recorded[i]
            + " recorded, mean "
            + means[i].ToString("F6", CultureInfo.InvariantCulture)
        )

    Console.WriteLine(label + ", mean fee: " + meanFee.ToString("F2", CultureInfo.InvariantCulture))

let requireSame (label: string) (expected: ReadOnlyDataFrame) (found: ReadOnlyDataFrame) =
    let same (column: ColumnRef<'T>) = Enumerable.SequenceEqual(expected.Column(column), found.Column(column))
    require (found |> Seq.map _.Name |> Seq.toList = [ "case"; "site"; "hours"; "fee"; "score" ]) (label + ": columns.")
    require
        (same caseId && same site && same hours && same fee && same score)
        (label + ": the values differ from the records.")

let run () =
    task {
        let ct = CancellationToken.None

        for struct (label, rows, recordedAtB) in
            [ struct ("all hours", visits, 2); struct ("no hours at B", withoutHoursAtB, 0) ] do
            use data = table rows
            use reader = data.CreateDataReader()
            let expected = mapping.Read(rows)
            let! records = mapping.ReadAsync(rows.ToAsyncEnumerable(), ct)
            let! result = reader.ReadFrameAsync(schema, ct)
            use frameReader = expected.AsDataReader()
            let! saved = frameReader.ReadFrameAsync(savedSchema, ct)
            require (not reader.IsClosed) "The caller owns the reader."

            for struct (source: string, frame) in
                [
                    struct ("records", expected)
                    struct ("async records", records)
                    struct ("reader", result)
                    struct ("frame reader", saved)
                ] do
                requireSame source expected frame
                checkSummary (source + ", " + label) recordedAtB frame

        // Text from a form needs a conversion, and a blank answer is missing. Case 006 has two bad fields, and both
        // converters reject them.
        let answer column (row: string array) : string | null = if row[column] = "" then null else row[column]
        let parseHours = Func<string, float>(fun text -> Double.Parse(text, CultureInfo.InvariantCulture))
        let parseFee =
            Func<string, NaValue<decimal>>(fun text ->
                NaValue<decimal>.op_Implicit(Decimal.Parse(text, CultureInfo.InvariantCulture)))
        let answers =
            FrameRows
                .For<string array>()
                .Column(caseId, fun row -> row[0])
                .Column(site, fun row -> row[1])
                .Column(hours.NullAs(nan).ConvertFrom<string>(parseHours), answer 2)
                .Column(fee.Import().ConvertFrom<string>(parseFee), answer 3)
                .Column(score.Import().ConvertFrom<string>(parseHours), answer 4)
        let forms =
            [
                [| "001"; " A "; "0"; "0.00"; "5" |]
                [| "002"; " B "; "2"; "12.50"; "8" |]
                [| "006"; "A"; "oops"; "not-a-fee"; "9" |]
                [| "003"; "B"; "0"; ""; "6" |]
                [| "004"; "A"; "2"; "7.50"; "7" |]
                [| "005"; "A"; ""; "0.00"; "6" |]
            ]
        let result = answers.ReadWithReport(forms)
        require (result.RecordCount = 6 && result.RejectedCount = 1) "One form in six is not valid."
        require (Seq.toList result.SourceIndices = [ 0; 1; 3; 4; 5 ]) "The source positions differ."
        require
            (result.CountsByReason[FrameImportReason.InvalidFormat] = 2L)
            "Case 006 has two fields with a bad format."
        require (result.Issues |> Seq.map _.Column |> Seq.toList = [ "hours"; "fee" ]) "The issues differ."

        // The missing fee belongs to case 003, which keeps its position and its duration of zero.
        let missingFee = result.Frame |> Frame.selectRows (fee.Matches _.IsNa)
        let third = result.Frame |> Frame.takeRows missingFee
        require (missingFee.Apply(Seq.toArray result.SourceIndices) = [| 3 |]) "The missing fee is at position 3."
        require (third.Column(caseId)[0] = "003" && third.Column(hours)[0] = 0.) "Case 003 must keep its duration."
        requireSame "forms" (mapping.Read(visits)) result.Frame
        checkSummary "forms without case 006" 2 result.Frame

        // The batches own their arrays, so they keep their values after the reader moves on and closes.
        let batches = ResizeArray<ReadOnlyDataFrame>()

        do!
            task {
                use first = table visits
                use second = table withoutHoursAtB
                use reader = new DataTableReader([| first; second |])
                use rows = reader.ReadBatchesAsync(schema, 2, ct).GetAsyncEnumerator(ct)

                while! rows.MoveNextAsync() do
                    batches.Add rows.Current

                let! hasNext = reader.NextResultAsync(ct)
                require hasNext "The importer must leave the next result to the caller."
            }

        require (batches |> Seq.map _.RowCount |> Seq.toList = [ 2; 2; 1 ]) "Expected batches of 2, 2 and 1 rows."
        batches[0]
        |> Frame.appendRows batches[1]
        |> Frame.appendRows batches[2]
        |> requireSame "batches" (mapping.Read(visits))
        Console.WriteLine "batches: 2, 2, 1"
    }

run().GetAwaiter().GetResult()
