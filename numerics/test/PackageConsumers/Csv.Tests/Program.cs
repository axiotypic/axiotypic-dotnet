// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Axiotypic;
using Axiotypic.DataFrames;
using Axiotypic.DataFrames.Csv;
using Axiotypic.DataFrames.Import;

// The package checks also publish this program trimmed, with Native AOT and for the browser, where it must print the
// same lines. The files, counts, means and positions come from the worked example in docs/data-frames-plan.md.
const string Visits = """
    case,site,hours,fee,score
    001," A ",0,0.00,5
    002," B ",2,12.50,8
    003,B,0,,6
    004,A,2,7.50,7
    005,A,,0.00,6
    """;
const string WithBadRow = """
    case,site,hours,fee,score
    001," A ",0,0.00,5
    002," B ",2,12.50,8
    006,A,oops,not-a-fee,9
    003,B,0,,6
    004,A,2,7.50,7
    005,A,,0.00,6
    """;
const string WithoutHoursAtB = """
    case,site,hours,fee,score
    001," A ",0,0.00,5
    002," B ",,12.50,8
    003,B,,,6
    004,A,2,7.50,7
    005,A,,0.00,6
    """;

// The writer quotes an empty field and one with a space at either end, and ends each record with CRLF.
const string Written = "case,site,hours,fee,score\r\n001,\" A \",0,0.00,5\r\n002,\" B \",2,12.50,8\r\n003,B,0,\"\",6\r\n"
    + "004,A,2,7.50,7\r\n005,A,\"\",0.00,6\r\n";

var ct = CancellationToken.None;
var caseId = Col.Named<string>("case");
var site = Col.Named<string>("site");
var hours = Col.Named<double>("hours");
var fee = Col.Named<NaValue<decimal>>("fee");
var score = Col.Named<double>("score");
var schema = FrameSchema.Create(caseId, site, hours.NullAs(double.NaN), fee, score);
var csv = CsvOptions.Invariant.WithMissingTokens(hours, "").WithMissingTokens(fee, "", "NA");

// The same schema reads the file, a query result and, through its fields, application records.
foreach (var (label, text, hoursAtB) in new[] { ("all hours", Visits, true), ("no hours at B", WithoutHoursAtB, false) })
{
    Attendance[] rows =
    [
        new("001", " A ", 0, 0.00m, 5),
        new("002", " B ", hoursAtB ? 2 : null, 12.50m, 8),
        new("003", "B", hoursAtB ? 0 : null, null, 6),
        new("004", "A", 2, 7.50m, 7),
        new("005", "A", null, 0.00m, 6),
    ];
    var records = FrameRows.For<Attendance>()
        .Column(caseId, row => row.CaseId)
        .Column(site, row => row.Site)
        .NullableColumn(hours.NullAs(double.NaN), row => row.Hours)
        .Column(fee, row => row.Fee is { } amount ? amount : NaValue<decimal>.Na)
        .Column(score, row => row.Score)
        .Read(rows);
    using var table = Table(rows);
    using var reader = table.CreateDataReader();
    using var stream = Input(text);
    using var asyncStream = Input(text + "\n");
    foreach (var (source, frame) in new[]
    {
        ("records", records),
        ("reader", reader.ReadFrame(schema)),
        ("CSV", CsvFrames.ReadFrame(stream, schema, csv)),
        ("async CSV", await CsvFrames.ReadFrameAsync(asyncStream, schema, csv, ct)),
    })
    {
        RequireSame(records, frame, $"{source}, {label}");
        CheckSummary($"{source}, {label}", frame, hoursAtB ? 2 : 0);
    }

    Require(stream.CanRead && asyncStream.CanRead, "The caller owns the stream.");
}

// Case 006 has two bad fields. A strict read stops there, and a report leaves out that row alone.
using (var stream = Input(WithBadRow))
{
    var strict = Throws<FrameImportException>(() => CsvFrames.ReadFrame(stream, schema, csv)).Issue;
    Require(strict is { RecordIndex: 2, StartLine: 4, InputColumn: 2, Column: "hours", Source: "csv",
        Reason: FrameImportReason.InvalidFormat }, "A strict read must stop at the hours of case 006.");
}

using (var stream = Input(WithBadRow))
using (var output = new MemoryStream())
using (var asyncOutput = new MemoryStream())
{
    var result = await CsvFrames.ReadWithReportAsync(stream, schema, csv, ct);
    Require(result is { RecordCount: 6, AcceptedCount: 5, RejectedCount: 1, IssuesTruncated: false },
        "One record in six is not valid.");
    Require(result.SourceIndices.SequenceEqual([0, 1, 3, 4, 5]), "The source positions differ.");
    Require(result.CountsByReason.Count == 1 && result.CountsByReason[FrameImportReason.InvalidFormat] == 2,
        "Case 006 has two fields with a bad format.");
    Require(result.Issues.Select(issue => issue.Column).SequenceEqual(["hours", "fee"])
        && result.Issues.All(issue => issue is { RecordIndex: 2, StartLine: 4 }), "Both issues belong to line 4.");

    // The missing fee belongs to case 003, which keeps its position in the file and its duration of zero.
    var missingFee = result.Frame.SelectRows(fee.Matches(value => value.IsNa));
    Require(missingFee.Apply(result.SourceIndices.ToArray()).SequenceEqual([3]), "The missing fee is at position 3.");
    var third = result.Frame.TakeRows(missingFee);
    Require(third.Column(caseId)[0] == "003" && third.Column(hours)[0] == 0, "Case 003 must keep its duration.");
    CheckSummary("CSV without case 006", result.Frame, 2);

    // Write the accepted rows and read them back.
    CsvFrames.Write(output, result.Frame, schema, csv);
    await CsvFrames.WriteAsync(asyncOutput, result.Frame, schema, csv, ct);
    Require(Encoding.UTF8.GetString(output.ToArray()) == Written, "The file differs from the expected text.");
    Require(asyncOutput.ToArray().AsSpan().SequenceEqual(output.ToArray()), "The two writers differ.");
    output.Position = 0;
    var copy = CsvFrames.ReadFrame(output, schema, csv);
    RequireSame(result.Frame, copy, "round trip");
    Require(copy.Column(fee)[1].Value.ToString(CultureInfo.InvariantCulture) == "12.50", "A fee must keep its scale.");
    CheckSummary("round trip", copy, 2);
}

// Text that needs quotes survives a round trip too. A blank label is text, because it has no missing token.
var label0 = Col.Named<string>("label");
var labels = FrameSchema.Create(label0);
ReadOnlyDataFrame quoted = [ReadOnlySeries.Create(["a,b", "say \"hi\"", "two\r\nlines", "", " NA", "é😀"], "label")];
using (var file = new MemoryStream())
{
    CsvFrames.Write(file, quoted, labels);
    file.Position = 0;
    var copy = CsvFrames.ReadFrame(file, labels);
    Require(copy.Column(label0).SequenceEqual(quoted.Column(label0)), "Quoted text changed.");
}

// Rows with the wrong width are skipped, and the lines still count from the start of the file.
using (var stream = Input("case,hours\n001,1\n002\n003,3,extra\n\"0\n04\",4\n005,oops\n"))
{
    var narrow = FrameSchema.Create(caseId, hours);
    var result = CsvFrames.ReadWithReport(stream, narrow);
    Require(result.SourceIndices.SequenceEqual([0, 3]) && result.Frame.Column(hours).SequenceEqual([1d, 4]),
        "A malformed row must not shift a value.");
    Require(result.CountsByReason[FrameImportReason.WrongFieldCount] == 2
        && result.CountsByReason[FrameImportReason.InvalidFormat] == 1, "The reasons differ.");
    Require(result.Issues.Select(issue => issue.StartLine).SequenceEqual([3L, 4L, 7L]), "The lines differ.");
    Console.WriteLine($"malformed rows: {result.RejectedCount} rejected on lines "
        + string.Join(", ", result.Issues.Select(issue => issue.StartLine)));
}

// Without a reliable next record, even a report stops. It never returns the rows before the fault.
foreach (var (fault, bytes) in new[]
{
    ("open quote", Encoding.UTF8.GetBytes("case\n001\n\"002")),
    ("stray quote", Encoding.UTF8.GetBytes("case\n001\n0\"02\n")),
    ("bad UTF-8", [.. "case\n001\n"u8, 0xFF, (byte)'\n']),
    ("no header", Array.Empty<byte>()),
})
{
    using var stream = new MemoryStream(bytes);
    _ = Throws<InvalidDataException>(() => CsvFrames.ReadWithReport(stream, FrameSchema.Create(caseId)));
    Console.WriteLine($"{fault}: stopped");
}

// A preview suggests types, and keeps a case number as text.
using (var stream = Input(Visits))
{
    var preview = await CsvFrames.PreviewAsync(stream, 100, csv, ct);
    Require(preview.SampledRecords == 5 && preview.Columns.Select(column => column.SuggestedType)
        .SequenceEqual([typeof(string), typeof(string), typeof(long), typeof(decimal), typeof(long)]),
        "The suggested types differ.");
    Require(preview.Columns.Select(column => column.MissingCount).SequenceEqual([0, 0, 1, 1, 0]),
        "The missing counts differ.");
}

// Each batch owns its arrays, so it keeps its values after the parser reads on and the stream closes.
List<ReadOnlyDataFrame> batches = [];
using (var stream = Input(Visits))
{
    await foreach (var batch in CsvFrames.ReadBatchesAsync(stream, schema, 2, csv, ct))
    {
        batches.Add(batch);
    }
}

using (var stream = Input(Visits))
{
    Require(batches.Select(batch => batch.RowCount).SequenceEqual([2, 2, 1]), "Expected batches of 2, 2 and 1 rows.");
    var expected = CsvFrames.ReadFrame(stream, schema, csv);
    RequireSame(expected, batches[0].AppendRows(batches[1]).AppendRows(batches[2]), "batches");
    Console.WriteLine($"batches: {string.Join(", ", batches.Select(batch => batch.RowCount))}");
}

void CheckSummary(string label, ReadOnlyDataFrame frame, int recordedAtB)
{
    var clean = frame.WithColumn(site.Trim());
    var summary = clean.GroupByColumns(site).Summarize(
        Rows.Count().As("participants"),
        hours.CountPresent().As("recorded"),
        hours.Mean(MissingValueHandling.Omit).As("mean_hours"));
    double[] means = [1, recordedAtB == 0 ? double.NaN : 1];
    var (sites, participants) = (summary.Column(site), summary.Column<int>("participants"));
    var (recorded, meanHours) = (summary.Column<int>("recorded"), summary.Column<double>("mean_hours"));
    Require(sites.SequenceEqual(["A", "B"]), $"{label}: the sites differ.");
    Require(participants.SequenceEqual([3, 2]), $"{label}: the participant counts differ.");
    Require(recorded.SequenceEqual([2, recordedAtB]), $"{label}: the recorded counts differ.");
    // SequenceEqual treats two missing means as equal, and == does not.
    Require(meanHours.SequenceEqual(means), $"{label}: the means differ.");

    // Filling the gap with zero would give 4.00.
    var meanFee = clean.DropMissing(fee).Column(fee).Average(value => value.Value);
    Require(meanFee == 5.00m, $"{label}: expected a mean fee of 5.00, found {meanFee}.");
    var groups = Enumerable.Range(0, sites.Count).Select(i => string.Create(CultureInfo.InvariantCulture,
        $"{sites[i]} {participants[i]} participants, {recorded[i]} recorded, mean {meanHours[i]:F6}"));
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
        $"{label}: {string.Join("; ", groups)}; mean fee {meanFee:F2}"));
}

void RequireSame(ReadOnlyDataFrame expected, ReadOnlyDataFrame found, string label)
{
    Require(found.Select(series => series.Name).SequenceEqual(["case", "site", "hours", "fee", "score"]),
        $"{label}: the columns differ.");
    Require(expected.Column(caseId).SequenceEqual(found.Column(caseId))
        && expected.Column(site).SequenceEqual(found.Column(site))
        && expected.Column(hours).SequenceEqual(found.Column(hours))
        && expected.Column(fee).SequenceEqual(found.Column(fee))
        && expected.Column(score).SequenceEqual(found.Column(score)), $"{label}: the values differ.");
}

static MemoryStream Input(string text) => new(Encoding.UTF8.GetBytes(text));

static DataTable Table(IEnumerable<Attendance> rows)
{
    var table = new DataTable { Locale = CultureInfo.InvariantCulture };
    table.Columns.Add("score", typeof(double));
    table.Columns.Add("fee", typeof(decimal));
    table.Columns.Add("case", typeof(string));
    table.Columns.Add("site", typeof(string));
    table.Columns.Add("hours", typeof(double));
    foreach (var row in rows)
    {
        table.Rows.Add(row.Score, row.Fee ?? (object)DBNull.Value, row.CaseId, row.Site, row.Hours ?? (object)DBNull.Value);
    }

    return table;
}

static TException Throws<TException>(Action action) where TException : Exception
{
    try
    {
        action();
    }
    catch (TException exception)
    {
        return exception;
    }

    throw new InvalidOperationException($"Expected {typeof(TException).Name}.");
}

static void Require(bool condition, string message)
{
    if (!condition)
    {
        throw new InvalidOperationException(message);
    }
}

internal sealed record Attendance(string CaseId, string Site, double? Hours, decimal? Fee, double Score);
