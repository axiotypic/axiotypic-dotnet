// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.DataFrames.Csv.FSharp.Tests.CsvTests

open System
open System.IO
open System.Linq
open System.Text
open System.Text.Json
open Axiotypic
open Axiotypic.DataFrames
open Axiotypic.Statistics
open Axiotypic.DataFrames.Import
open Axiotypic.DataFrames.Csv
open Axiotypic.DataFrames.Serialization
open Xunit

let private text (csv: string) = new MemoryStream(Encoding.UTF8.GetBytes(csv))

[<Theory>]
[<InlineData(false)>]
[<InlineData(true)>]
let ``the same visit dates survive CSV and both JSON readers in F# and C#`` generated =
    let visit = Col.Named<DateOnly>("visit")
    let followUp = Col.Named<NaValue<DateOnly>>("follow_up")
    let schema = FrameSchema.Create(visit, followUp)
    let options = CsvOptions.Invariant.WithMissingTokens(followUp, "NA")
    let settings =
        if generated then DataFrameJsonSharedOptions.SourceGenerated else DataFrameJsonSharedOptions.Reflected
    let path name = Path.Combine(AppContext.BaseDirectory, "Fixtures", name)
    let json = File.ReadAllText(path "dates.json").TrimEnd()
    let csv = File.ReadAllText(path "dates.csv").ReplaceLineEndings("\r\n")
    use input = text csv
    let fromCsv = CsvFrames.ReadFrame(input, schema, options)
    let fromJson = JsonSerializer.Deserialize<ReadOnlyDataFrame>(json, settings) |> nonNull
    let leapDay = DateOnly(2024, 2, 29)
    let present (day: DateOnly) = NaValue<DateOnly>.op_Implicit(day)
    let visits = [| DateOnly.MinValue; leapDay; leapDay; DateOnly.MaxValue |]
    let followUps = [| present DateOnly.MinValue; present leapDay; NaValue<DateOnly>.Na; present DateOnly.MaxValue |]
    for frame in [ fromCsv; fromJson ] do
        Assert.Equal<DateOnly>(visits, frame.Column(visit))
        Assert.Equal<NaValue<DateOnly>>(followUps, frame.Column(followUp))
        Assert.Equal(SeriesValue.FromDateOnly(leapDay), frame.Rows[1][0])
        Assert.Equal(SeriesValue.FromNaDateOnly(NaValue<DateOnly>.Na), frame.Rows[2][1])
        Assert.Equal(DateOnly.MinValue, (frame.Rows[0][0]).ToDateOnly())
        Assert.True((frame.Rows[2][1]).ToNaDateOnly().IsNa)

    Assert.Equal(json, JsonSerializer.Serialize(fromCsv, settings))
    use output = new MemoryStream()
    CsvFrames.Write(output, fromJson, schema, options)
    Assert.Equal(csv, Encoding.UTF8.GetString(output.ToArray()))

[<Fact>]
let ``two bad fields reject one observation without shifting later rows`` () =
    task {
        let ct = TestContext.Current.CancellationToken
        let caseId = Col.Named<string>("case")
        let site = Col.Named<string>("site")
        let hours = Col.Named<float>("hours")
        let fee = Col.Named<NaValue<decimal>>("fee")
        let score = Col.Named<float>("score")
        let levels = CategorySet<string>([| " A "; " B "; "B"; "A"; "unused" |], ordered = true)
        let sites = site.WithCategories(levels.AsReadOnly())
        let schema = FrameSchema.Create(caseId, sites, hours.NullAs(nan), fee, score)
        let options = CsvOptions.Invariant.WithMissingTokens(hours, "").WithMissingTokens(fee, "", "NA")
        let csv =
            """case,site,hours,fee,score
001," A ",0,0.00,5
002," B ",2,12.50,8
006,A,oops,not-a-fee,9
003,B,0,,6
004,A,2,7.50,7
005,A,,0.00,6"""
        use input = text csv
        let error = Assert.Throws<FrameImportException>(fun () -> CsvFrames.ReadFrame(input, schema, options) |> ignore)
        Assert.Equal(2, error.Issue.RecordIndex)
        Assert.Equal(Nullable 4L, error.Issue.StartLine)
        input.Position <- 0L
        let! result = CsvFrames.ReadWithReportAsync(input, schema, options, ct)
        Assert.Equal(5, result.AcceptedCount)
        Assert.Equal(1, result.RejectedCount)
        Assert.Equal(2L, result.CountsByReason[FrameImportReason.InvalidFormat])
        Assert.Equal<int>([| 0; 1; 3; 4; 5 |], result.SourceIndices)
        let missingFee = result.Frame.SelectRows(fee.Matches(fun value -> not value.HasValue))
        Assert.Equal<int>([| 3 |], missingFee.Apply(result.SourceIndices |> Seq.toArray))
        Assert.Equal("003", result.Frame.TakeRows(missingFee).Column(caseId)[0])
        use output = new MemoryStream()
        do! CsvFrames.WriteAsync(output, result.Frame, schema, options, ct)
        output.Position <- 0L
        let! roundTrip = CsvFrames.ReadFrameAsync(output, schema, options, ct)
        let settings = DataFrameJsonSharedOptions.SourceGenerated
        let json = JsonSerializer.Serialize(result.Frame, settings)
        let tagged = JsonSerializer.Deserialize<ReadOnlyDataFrame>(json, settings) |> nonNull
        for copy in [ roundTrip; tagged ] do
            let fees = copy.Column(fee)
            Assert.Equal("003", copy.Column(caseId)[2])
            Assert.Equal(" B ", copy.Column(site)[1])
            let restored = Assert.IsType<ReadOnlySeries<string>>(copy[1])
            Assert.True(restored.Categories.IsOrdered)
            Assert.Equal<string>(levels, restored.Categories)
            Assert.Equal(0.M, fees[0].Value)
            Assert.Equal(12.50M, fees[1].Value)
            Assert.False(fees[2].HasValue)
            Assert.True(Double.IsNaN(copy.Column(hours)[4]))
            Assert.Equal(7., copy.Column(score)[3])

            let clean = copy.WithColumn(site.Trim())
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
    }

[<Fact>]
let ``a delimiter and alias survive a synchronous round trip`` () =
    let label = Col.Named<string>("label")
    let schema = FrameSchema.Create(label.From("source"), Col.Named<int>("n"))
    let options = CsvOptions(Delimiter = ';')
    use input = text "n;source\n1;\"A;\"\"B\"\"\nC\"\n2;\n3;NA"
    let result = CsvFrames.ReadWithReport(input, schema, options)
    Assert.Equal(0, result.RejectedCount)
    use output = new MemoryStream()
    CsvFrames.Write(output, result.Frame, schema, options)
    output.Position <- 0L
    let values = CsvFrames.ReadFrame(output, schema, options).Column(label)
    Assert.Equal("A;\"B\"\nC", values[0])
    Assert.Equal("", values[1])
    Assert.Equal("NA", values[2])

[<Fact>]
let ``bounds include rejected records and the field sample can be empty`` () =
    let limit = FrameImportOptions(MaxIssues = 0, MaxRows = 2)
    let options = CsvOptions(Limits = limit)
    let schema = FrameSchema.Create(Col.Named<decimal>("x"))
    use input = text "x\n1e-29\n10e-29"
    let report = CsvFrames.ReadWithReport(input, schema, options)
    Assert.Empty(report.Issues)
    Assert.True(report.IssuesTruncated)
    Assert.Equal(1L, report.CountsByReason[FrameImportReason.OutOfRange])
    Assert.Equal(0.0000000000000000000000000001M, report.Frame.Column<decimal>("x")[0])
    use longer = text "x\n1e-29\n2\n3"
    Assert.Throws<InvalidOperationException>(fun () -> CsvFrames.ReadWithReport(longer, schema, options) |> ignore)
    |> ignore
    Assert.True(longer.CanRead)

[<Fact>]
let ``overlong text in an unselected column reports its input position`` () =
    let schema = FrameSchema.Create(Col.Named<int>("id"))
    let options = CsvOptions(Limits = FrameImportOptions(MaxFieldLength = 3))
    use input = text "id,raw\n1,\"a\nbc\"\n2,abc\n3,\n"
    let result = CsvFrames.ReadWithReport(input, schema, options)
    Assert.Equal<int>([| 2; 3 |], result.Frame.Column<int>("id"))
    Assert.Equal<int>([| 1; 2 |], result.SourceIndices)
    let issue = Assert.Single(result.Issues)
    Assert.Equal(FrameImportReason.FieldTooLong, issue.Reason)
    Assert.Equal(Nullable 1, issue.InputColumn)
    Assert.Equal(Nullable 2L, issue.StartLine)
    Assert.Equal("", issue.Column)
    Assert.Equal(typeof<string>, issue.ExpectedType)
    input.Position <- 0L
    let error = Assert.Throws<FrameImportException>(fun () -> CsvFrames.ReadFrame(input, schema, options) |> ignore)
    Assert.Equal(issue.InputColumn, error.Issue.InputColumn)

[<Fact>]
let ``CSV batches keep unused levels and distinguish missing from zero`` () =
    task {
        let ct = TestContext.Current.CancellationToken
        let site = Col.Named<string>("site")
        let hours = Col.Named<float>("hours")
        let levels = CategorySet<string>([| "B"; "A"; "unused" |], ordered = true)
        let schema = FrameSchema.Create(site.WithCategories(levels.AsReadOnly()), hours.NullAs(nan))
        let options = CsvOptions.Invariant.WithMissingTokens(hours, "")
        use stream = text "hours,site\n0,A\n2,A\n,B"
        let! frames = CsvFrames.ReadBatchesAsync(stream, schema, 2, options, ct).ToArrayAsync(ct)
        Assert.Equal(2, frames.Length)
        Assert.Equal<float>([| 0.; 2. |], frames[0].Column(hours))
        Assert.True(Double.IsNaN(frames[1].Column(hours)[0]))
        for frame in frames do
            let column = Assert.IsType<ReadOnlySeries<string>>(frame[0])
            Assert.True(column.Categories.IsOrdered)
            Assert.Equal<string>([| "B"; "A"; "unused" |], column.Categories)
        Assert.True(stream.CanRead)
    }
