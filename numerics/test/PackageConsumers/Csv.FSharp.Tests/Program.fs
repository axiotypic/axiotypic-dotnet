// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// The package checks also publish this program trimmed, with Native AOT and for the browser, where it must print the
// same lines. It uses no printf, and no union or record of its own, because printf and the methods that F# adds to those
// types use reflection, which the trimmer and the Native AOT compiler warn about.
//
// The files, counts, means and positions come from the worked example in docs/data-frames-plan.md.

open System
open System.Globalization
open System.IO
open System.Linq
open System.Text
open System.Threading
open Axiotypic
open Axiotypic.DataFrames
open Axiotypic.DataFrames.Csv
open Axiotypic.DataFrames.Import

let require condition message = if not condition then failwith message
let input (text: string) = new MemoryStream(Encoding.UTF8.GetBytes(text))
let file (rows: string list) = String.Join("\n", "case,site,hours,fee,score" :: rows)

let first = "001,\" A \",0,0.00,5"
let bad = "006,A,oops,not-a-fee,9"
let last = [ "004,A,2,7.50,7"; "005,A,,0.00,6" ]
let visits = file ([ first; "002,\" B \",2,12.50,8"; "003,B,0,,6" ] @ last)
let withBadRow = file ([ first; "002,\" B \",2,12.50,8"; bad; "003,B,0,,6" ] @ last)
let withoutHoursAtB = file ([ first; "002,\" B \",,12.50,8"; "003,B,,,6" ] @ last)

let caseId = Col.Named<string>("case")
let site = Col.Named<string>("site")
let hours = Col.Named<float>("hours")
let fee = Col.Named<NaValue<decimal>>("fee")
let score = Col.Named<float>("score")
let schema = FrameSchema.Create(caseId, site, hours.NullAs(nan), fee, score)
let csv = CsvOptions.Invariant.WithMissingTokens(hours, "").WithMissingTokens(fee, "", "NA")

let checkSummary (label: string) recordedAtB (frame: ReadOnlyDataFrame) =
    let clean = frame.WithColumn(site.Trim())
    let summary =
        clean
            .GroupByColumns(site)
            .Summarize(
                Rows.Count().As("participants"),
                hours.CountPresent().As("recorded"),
                hours.Mean(MissingValueHandling.Omit).As("mean_hours")
            )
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
    let meanFee = clean.DropMissing(fee).Column(fee) |> Seq.averageBy _.Value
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
    require (same caseId && same site && same hours && same fee && same score) (label + ": the values differ.")

let run () =
    task {
        let ct = CancellationToken.None

        for struct (label, text, recordedAtB) in
            [ struct ("CSV, all hours", visits, 2); struct ("CSV, no hours at B", withoutHoursAtB, 0) ] do
            use stream = input text
            use asyncStream = input text
            let frame = CsvFrames.ReadFrame(stream, schema, csv)
            let! later = CsvFrames.ReadFrameAsync(asyncStream, schema, csv, ct)
            requireSame label frame later
            checkSummary label recordedAtB frame

        // Case 006 has two bad fields. A report leaves out that row alone.
        use stream = input withBadRow
        let! result = CsvFrames.ReadWithReportAsync(stream, schema, csv, ct)
        require (result.RecordCount = 6 && result.RejectedCount = 1) "One record in six is not valid."
        require (Seq.toList result.SourceIndices = [ 0; 1; 3; 4; 5 ]) "The source positions differ."
        require
            (result.CountsByReason[FrameImportReason.InvalidFormat] = 2L)
            "Case 006 has two fields with a bad format."
        require
            (result.Issues |> Seq.forall (fun issue -> issue.RecordIndex = 2 && issue.StartLine = Nullable 4L))
            "Both issues belong to line 4."

        // The missing fee belongs to case 003, which keeps its position and its duration of zero.
        let missingFee = result.Frame.SelectRows(fee.Matches _.IsNa)
        let third = result.Frame.TakeRows(missingFee)
        require (missingFee.Apply(Seq.toArray result.SourceIndices) = [| 3 |]) "The missing fee is at position 3."
        require (third.Column(caseId)[0] = "003" && third.Column(hours)[0] = 0.) "Case 003 must keep its duration."
        checkSummary "CSV without case 006" 2 result.Frame

        // Write the accepted rows and read them back.
        use output = new MemoryStream()
        do! CsvFrames.WriteAsync(output, result.Frame, schema, csv, ct)
        output.Position <- 0L
        let copy = CsvFrames.ReadFrame(output, schema, csv)
        requireSame "round trip" result.Frame copy
        checkSummary "round trip" 2 copy

        // A row with the wrong width is skipped. A broken quote stops even a report.
        let cases = FrameSchema.Create(caseId, hours)
        use malformed = input "case,hours\n001,1\n002\n003,3,extra\n004,4\n"
        let narrow = CsvFrames.ReadWithReport(malformed, cases)
        require (Seq.toList narrow.SourceIndices = [ 0; 3 ]) "A malformed row must not shift a value."
        require (narrow.CountsByReason[FrameImportReason.WrongFieldCount] = 2L) "Two rows have the wrong width."
        use broken = input "case,hours\n001,1\n\"002,2\n"

        let stopped =
            try
                CsvFrames.ReadWithReport(broken, cases) |> ignore
                false
            with :? InvalidDataException ->
                true

        require stopped "A broken quote must stop the read."
        Console.WriteLine "malformed rows: 2 rejected, broken quote stopped the read"

        // Each batch owns its arrays, so it keeps its values after the parser reads on and the stream closes.
        let batches = ResizeArray<ReadOnlyDataFrame>()

        do!
            task {
                use source = input visits
                use rows = CsvFrames.ReadBatchesAsync(source, schema, 2, csv, ct).GetAsyncEnumerator(ct)

                while! rows.MoveNextAsync() do
                    batches.Add rows.Current
            }

        require (batches |> Seq.map _.RowCount |> Seq.toList = [ 2; 2; 1 ]) "Expected batches of 2, 2 and 1 rows."
        use again = input visits
        batches[0].AppendRows(batches[1]).AppendRows(batches[2])
        |> requireSame "batches" (CsvFrames.ReadFrame(again, schema, csv))
        Console.WriteLine "batches: 2, 2, 1"
    }

run().GetAwaiter().GetResult()
