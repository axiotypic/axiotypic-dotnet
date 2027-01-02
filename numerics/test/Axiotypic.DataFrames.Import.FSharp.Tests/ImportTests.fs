// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.DataFrames.Import.FSharp.Tests.ImportTests

open System
open System.Data
open System.Globalization
open System.Linq
open Axiotypic
open Axiotypic.DataFrames
open Axiotypic.Numerics
open Axiotypic.Statistics
open Axiotypic.DataFrames.Import
open Xunit

type Attendance = { CaseId: string; Site: string; Hours: float option; Fee: decimal option; Score: float }

let private records =
    [
        { CaseId = "001"; Site = " A "; Hours = Some 0.; Fee = Some 0.00M; Score = 5. }
        { CaseId = "002"; Site = " B "; Hours = Some 2.; Fee = Some 12.50M; Score = 8. }
        { CaseId = "003"; Site = "B"; Hours = Some 0.; Fee = None; Score = 6. }
        { CaseId = "004"; Site = "A"; Hours = Some 2.; Fee = Some 7.50M; Score = 7. }
        { CaseId = "005"; Site = "A"; Hours = None; Fee = Some 0.00M; Score = 6. }
    ]

[<Fact>]
let ``typed records and a reordered result set preserve zero, missing values and case identifiers`` () =
    task {
        let ct = TestContext.Current.CancellationToken
        let caseId = Col.Named<string>("case")
        let site = Col.Named<string>("site")
        let hours = Col.Named<float>("hours")
        let fee = Col.Named<NaValue<decimal>>("fee")
        let score = Col.Named<float>("score")
        let schema = FrameSchema.Create(caseId, site, hours.NullAs(nan), fee, score)
        let mapping =
            FrameRows
                .For<Attendance>()
                .Column(caseId, fun row -> row.CaseId)
                .Column(site, fun row -> row.Site)
                .Column(hours, fun row -> defaultArg row.Hours nan)
                .Column(
                    fee,
                    fun row ->
                        match row.Fee with
                        | Some amount -> NaValue<decimal>.op_Implicit(amount)
                        | None -> NaValue<decimal>.Na
                )
                .Column(score, fun row -> row.Score)

        use table = new DataTable(Locale = CultureInfo.InvariantCulture)
        table.Columns.Add("score", typeof<float>) |> ignore
        table.Columns.Add("fee", typeof<decimal>) |> ignore
        table.Columns.Add("case", typeof<string>) |> ignore
        table.Columns.Add("site", typeof<string>) |> ignore
        table.Columns.Add("hours", typeof<float>) |> ignore
        let cell value = Option.map box value |> Option.defaultValue (box DBNull.Value)
        for row in records do
            table.Rows.Add([| box row.Score; cell row.Fee; box row.CaseId; box row.Site; cell row.Hours |]) |> ignore

        use reader = table.CreateDataReader()
        let! imported = reader.ReadFrameAsync(schema, ct)
        let! later = mapping.ReadAsync(records.ToAsyncEnumerable(), ct)
        for frame in [ mapping.Read(records); later; imported ] do
            let bound = frame.Bind(schema)
            let fees = bound.Column(fee)
            Assert.Equal(5, frame.RowCount)
            Assert.Equal("001", bound.Column(caseId)[0])
            Assert.Equal(" A ", bound.Column(site)[0])
            Assert.True(Double.IsNaN(bound.Column(hours)[4]))
            Assert.Equal(0.M, fees[0].Value)
            Assert.Equal(12.50M, fees[1].Value)
            Assert.False(fees[2].HasValue)
            Assert.Equal(7., bound.Column(score)[3])

            let clean = frame.WithColumn(site.Trim())
            let groups = clean.GroupByColumns(site)
            let summary = groups.Summarize(Rows.Count(), hours.CountPresent(), hours.Mean(MissingValueHandling.Omit))
            Assert.Equal<string>([| "A"; "B" |], summary.Column(site))
            Assert.Equal<int>([| 3; 2 |], summary.Column<int>("count"))
            Assert.Equal<int>([| 2; 2 |], summary.Column<int>("hours_present"))
            Assert.Equal<float>([| 1.; 1. |], summary.Column<float>("hours_mean"))
            let recorded = clean.DropMissing(fee).Column(fee) |> Seq.map (fun value -> value.Value) |> Seq.toArray
            Assert.Equal(5M, Series.Create(recorded).Mean<decimal>())

            let durations = clean.Column(hours) |> Seq.toArray
            for row in groups.Members(1).Indices do
                durations[row] <- nan

            let changed = clean.WithColumn(ReadOnlySeries.Create<float>(durations, "hours"))
            let emptyB =
                changed
                    .GroupByColumns(site)
                    .Summarize(Rows.Count(), hours.CountPresent(), hours.Mean(MissingValueHandling.Omit))
            Assert.Equal<string>([| "A"; "B" |], emptyB.Column(site))
            Assert.Equal<int>([| 3; 2 |], emptyB.Column<int>("count"))
            Assert.Equal<int>([| 2; 0 |], emptyB.Column<int>("hours_present"))
            Assert.Equal(1., emptyB.Column<float>("hours_mean")[0])
            Assert.True(System.Double.IsNaN(emptyB.Column<float>("hours_mean")[1]))
        Assert.False(reader.IsClosed)
    }

[<Fact>]
let ``reject a whole record and keep its position even with a bounded sample`` () =
    let number =
        Col.Named<int>("n").Import().ConvertFrom<string>(fun text -> Int32.Parse(text, CultureInfo.InvariantCulture))
    let mapping =
        FrameRows
            .For<string * string>()
            .Column(Col.Named<string>("id"), fun (id, _) -> id)
            .Column(number, fun (_, value) -> value)
    let rows = [ "a", "4"; "b", "bad"; "c", "6"; "d", "bad" ]
    let result = mapping.ReadWithReport(rows, FrameImportOptions(MaxIssues = 1))
    Assert.Equal<int>([| 0; 2 |], result.SourceIndices)
    Assert.Equal("c", result.Frame.Column<string>("id")[1])
    Assert.Equal(6, result.Frame.Column<int>("n")[1])
    Assert.Equal(2, result.RejectedCount)
    Assert.Equal(2L, result.CountsByReason[FrameImportReason.InvalidFormat])
    Assert.True(result.IssuesTruncated)
    Assert.Equal(1, result.Issues[0].RecordIndex)
    let failure = Assert.Throws<FrameImportException>(fun () -> mapping.Read(rows) |> ignore)
    Assert.Equal(FrameImportReason.InvalidFormat, failure.Issue.Reason)

[<Fact>]
let ``a checked converter rejects only the record with the reserved integer`` () =
    let score = Col.Named<NaInt<int>>("score")
    let field = score.Import().ConvertFrom<int64>(fun n -> NaInt<int>.op_Implicit(Checked.int n))
    let mapping = FrameRows.For<int64>().Column(field, id)
    let result = mapping.ReadWithReport([ 5L; 2147483647L; 8L ])
    Assert.Equal<int>([| 0; 2 |], result.SourceIndices)
    Assert.Equal<NaInt<int>>([| NaInt<int>.FromValue 5; NaInt<int>.FromValue 8 |], result.Frame.Column(score))
    let issue = Assert.Single(result.Issues)
    Assert.Equal(1, issue.RecordIndex)
    Assert.Equal(FrameImportReason.OutOfRange, issue.Reason)

[<Fact>]
let ``an alias reads the current result only and reports the original ordinal`` () =
    use table = new DataTable(Locale = CultureInfo.InvariantCulture)
    table.Columns.Add("source", typeof<string>) |> ignore
    table.Rows.Add([| box DBNull.Value |]) |> ignore
    table.Rows.Add([| box "NA" |]) |> ignore
    use reader = table.CreateDataReader()
    let schema = FrameSchema.Create(Col.Named<string>("label").From("source"))
    let result = reader.ReadWithReport(schema)
    Assert.Equal(Nullable 0, result.Issues[0].InputColumn)
    Assert.Equal(FrameImportReason.Missing, result.Issues[0].Reason)
    Assert.Equal("NA", result.Frame.Column<string>("label")[0])
    Assert.False(reader.IsClosed)

[<Fact>]
let ``a conversion type mismatch leaves the reader available for a corrected schema`` () =
    use table = new DataTable(Locale = CultureInfo.InvariantCulture)
    table.Columns.Add("minutes", typeof<int>) |> ignore
    table.Rows.Add([| box 90 |]) |> ignore
    use reader = table.CreateDataReader()
    let hours = Col.Named<float>("hours").From("minutes")
    let wrong = FrameSchema.Create(hours.ConvertFrom<int64>(fun n -> float n / 60.))
    let error = Assert.Throws<ArgumentException>("schema", fun () -> reader.ReadFrame(wrong) |> ignore)
    Assert.Contains("System.Int64", error.Message, StringComparison.Ordinal)
    let corrected = FrameSchema.Create(hours.ConvertFrom<int>(fun n -> float n / 60.))
    let frame = reader.ReadFrame(corrected)
    Assert.Equal(1.5, frame.Column<float>("hours")[0])

[<Fact>]
let ``canceling a nullable selector prevents the converter from running`` () =
    task {
        use cts =
            System.Threading.CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken)
        let mutable calls = 0
        let field =
            Col
                .Named<float>("hours")
                .NullAs(nan)
                .ConvertFrom<int>(fun n ->
                    calls <- calls + 1
                    float n / 60.)
        let mapping =
            FrameRows
                .For<int>()
                .NullableColumn(
                    field,
                    fun n ->
                        cts.Cancel()
                        Nullable n
                )
        let! _ =
            Assert.ThrowsAnyAsync<OperationCanceledException>(fun () ->
                mapping.ReadWithReportAsync([ 90 ].ToAsyncEnumerable(), cts.Token))
        Assert.Equal(0, calls)
    }

[<Fact>]
let ``async records and a reader give the same batches and retain the first decimal column`` () =
    task {
        let ct = TestContext.Current.CancellationToken
        let fee = Col.Named<NaValue<decimal>>("fee")
        let mapping =
            FrameRows
                .For<Attendance>()
                .Column(
                    fee,
                    fun row ->
                        match row.Fee with
                        | Some amount -> NaValue<decimal>.op_Implicit(amount)
                        | None -> NaValue<decimal>.Na
                )

        let! batches = mapping.ReadBatchesAsync(records.ToAsyncEnumerable(), 2, ct).ToArrayAsync(ct)
        Assert.Equal<int>([| 2; 2; 1 |], batches |> Array.map _.RowCount)
        Assert.Equal(0M, (batches[0].Column(fee)[0]).Value)
        Assert.Equal(12.50M, (batches[0].Column(fee)[1]).Value)
        Assert.True((batches[1].Column(fee)[0]).IsNa)

        use table = new DataTable(Locale = CultureInfo.InvariantCulture)
        table.Columns.Add("fee", typeof<decimal>) |> ignore
        for row in records do
            let value = row.Fee |> Option.map box |> Option.defaultValue (box DBNull.Value)
            table.Rows.Add([| value |]) |> ignore

        use reader = table.CreateDataReader()
        let limits = FrameImportOptions(MaxRows = records.Length)
        let! imported = reader.ReadBatchesAsync(FrameSchema.Create(fee), 2, limits, ct).ToArrayAsync(ct)
        Assert.False(reader.IsClosed)
        Array.iter2
            (fun (a: ReadOnlyDataFrame) (b: ReadOnlyDataFrame) ->
                Assert.Equal<NaValue<decimal>>(a.Column(fee), b.Column(fee)))
            batches
            imported
    }
