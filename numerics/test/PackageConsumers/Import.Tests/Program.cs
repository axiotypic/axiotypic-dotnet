// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using Axiotypic;
using Axiotypic.DataFrames;
using Axiotypic.DataFrames.Import;

// The package checks also publish this program trimmed, with Native AOT and for the browser, where it must print the
// same lines. The expected counts, means and positions come from the worked example in docs/data-frames-plan.md.
var ct = CancellationToken.None;
var caseId = Col.Named<string>("case");
var site = Col.Named<string>("site");
var hours = Col.Named<double>("hours");
var fee = Col.Named<NaValue<decimal>>("fee");
var score = Col.Named<double>("score");

Attendance[] visits =
[
    new("001", " A ", 0, 0.00m, 5),
    new("002", " B ", 2, 12.50m, 8),
    new("003", "B", 0, null, 6),
    new("004", "A", 2, 7.50m, 7),
    new("005", "A", null, 0.00m, 6),
];
var withoutHoursAtB = visits.Select(row => row.Site?.Trim() == "B" ? row with { Hours = null } : row).ToArray();

// Nobody recorded the site of case 006, so each source must leave out that row and keep the others in place.
Attendance[] withRejectedRow = [.. visits[..2], new("006", null, 9, 99m, 9), .. visits[2..]];

var mapping = FrameRows.For<Attendance>()
    .Column(caseId, row => row.CaseId)
    .Column(site, row => row.Site)
    .NullableColumn(hours.NullAs(double.NaN), row => row.Hours)
    .Column(fee, row => row.Fee is { } amount ? amount : NaValue<decimal>.Na)
    .Column(score, row => row.Score);

// The table has its columns in another order and calls the fee a cost.
var schema = FrameSchema.Create(caseId, site, hours.NullAs(double.NaN), fee.From("cost"), score);

// A frame that is presented as a reader keeps its own names and order.
var savedSchema = FrameSchema.Create(caseId, site, hours.NullAs(double.NaN), fee, score);

foreach (var (label, rows, recordedAtB) in new[] { ("all hours", visits, 2), ("no hours at B", withoutHoursAtB, 0) })
{
    var expected = mapping.Read(rows);
    CheckVisits(expected, rows);
    using var table = Table(rows);
    using var reader = table.CreateDataReader();
    using var asyncReader = table.CreateDataReader();
    using var frameReader = expected.AsDataReader();
    foreach (var (source, frame) in new[]
    {
        ("records", expected),
        ("async records", await mapping.ReadAsync(rows.ToAsyncEnumerable(), ct)),
        ("reader", reader.ReadFrame(schema)),
        ("async reader", await asyncReader.ReadFrameAsync(schema, ct)),
        ("frame reader", frameReader.ReadFrame(savedSchema)),
    })
    {
        RequireSame(expected, frame, $"{source}, {label}");
        CheckSummary($"{source}, {label}", frame, recordedAtB);
    }

    Require(!reader.IsClosed && !asyncReader.IsClosed, "The caller owns the reader.");
}

// A driver sees a null where a value is missing. Case 003 has no fee, and case 005 has no hours. DataTable.Load would show
// the same, but .NET warns that it can fail in a trimmed program.
using (var rows = mapping.Read(visits).AsDataReader())
{
    var (hoursAt, feeAt) = (rows.GetOrdinal("hours"), rows.GetOrdinal("fee"));
    List<object> found = [];
    while (rows.Read())
    {
        found.Add(rows.GetValue(hoursAt));
        found.Add(rows.GetValue(feeAt));
    }

    Require(found.SequenceEqual([0.0, 0.00m, 2.0, 12.50m, 0.0, DBNull.Value, 2.0, 7.50m, DBNull.Value, 0.00m]),
        "The reader differs from the frame.");
}

// SQL Server and SQLite cannot store NaN, so a reader gives it only if the caller asks for it.
using (var rows = mapping.Read(visits[4..]).AsDataReader(keepNaN: true))
{
    var column = rows.GetOrdinal("hours");
    Require(rows.Read() && !rows.IsDBNull(column) && double.IsNaN(rows.GetDouble(column)), "The reader must keep NaN.");
}

// Leaving out case 006 moves no other row, and case 003 stays although its fee is missing.
using (var table = Table(withRejectedRow))
using (var reader = table.CreateDataReader())
{
    var options = new FrameImportOptions { Source = "visits", MaxIssues = 1 };
    CheckReport("records", mapping.ReadWithReport(withRejectedRow, options), inputColumn: null);
    CheckReport("reader", await reader.ReadWithReportAsync(schema, options, ct), inputColumn: 3);
}

var strict = Throws<FrameImportException>(() => mapping.Read(withRejectedRow)).Issue;
Require(strict is { RecordIndex: 2, Column: "site", Reason: FrameImportReason.Missing, Source: "records" },
    "A strict read must stop at case 006.");

// A schema that does not fit fails before the first row, so the caller can correct it and read every row.
using (var table = Table(visits))
using (var reader = table.CreateDataReader())
{
    var wrong = FrameSchema.Create(caseId, fee);
    Require(Throws<ArgumentException>(() => reader.ReadFrame(wrong)).Message.Contains("'fee'", StringComparison.Ordinal),
        "A missing input column must name the field.");
    Require(reader.ReadFrame(schema).RowCount == visits.Length, "A failed binding must not consume a row.");
}

// The batches own their arrays. They must keep their values after the reader moves to its next result and closes.
List<ReadOnlyDataFrame> batches = [];
using (var first = Table(visits))
using (var second = Table(withoutHoursAtB))
using (var reader = new DataTableReader([first, second]))
{
    await foreach (var batch in reader.ReadBatchesAsync(schema, 2, ct))
    {
        batches.Add(batch);
    }

    Require(await reader.NextResultAsync(ct), "The importer must leave the next result to the caller.");
    await foreach (var batch in reader.ReadBatchesAsync(schema, 4, ct))
    {
        batches.Add(batch);
    }
}

Require(batches.Select(batch => batch.RowCount).SequenceEqual([2, 2, 1, 4, 1]), "Each result has its own batches.");
RequireSame(mapping.Read(visits), batches[0].AppendRows(batches[1]).AppendRows(batches[2]), "batches of 2");
RequireSame(mapping.Read(withoutHoursAtB), batches[3].AppendRows(batches[4]), "batches of 4");
Console.WriteLine($"batches: {string.Join(", ", batches.Select(batch => batch.RowCount))}");

// A file with fixed positions uses the text parsers, which must also work trimmed and with Native AOT.
var layout = FixedWidthLayout.Create(12).Field(caseId, 1, 3).Field(site, 4, 1).Field(hours.NullAs(double.NaN), 5, 2, "99")
    .Field(fee, 7, 5, "").Field(score, 12, 1);
using (var file = new MemoryStream("001A 0 0.005\n002B 212.508\n003B 0     6\n004A 2 7.507\n005A99 0.006\n"u8.ToArray()))
{
    var trimmed = mapping.Read(visits).WithColumn(site.Trim());
    RequireSame(trimmed, FixedWidthFrames.ReadFrame(file, layout), "fixed positions");
}

using (var file = new MemoryStream("001A 0 0.005\n002B 2x2.508\n"u8.ToArray()))
{
    var issue = Throws<FrameImportException>(() => FixedWidthFrames.ReadFrame(file, layout)).Issue;
    Require(issue is { RecordIndex: 1, StartLine: 2, Column: "fee", Position: 7, Reason: FrameImportReason.InvalidFormat },
        "A letter in a number must give its place.");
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

void CheckReport(string label, FrameImportResult result, int? inputColumn)
{
    Require(result is { RecordCount: 6, AcceptedCount: 5, RejectedCount: 1, IssuesTruncated: false },
        $"{label}: one record in six is not valid.");
    Require(result.SourceIndices.SequenceEqual([0, 1, 3, 4, 5]), $"{label}: the source positions differ.");
    Require(result.CountsByReason.Count == 1 && result.CountsByReason[FrameImportReason.Missing] == 1,
        $"{label}: only the missing site is an error.");
    var issue = result.Issues.Single();
    Require(issue is { RecordIndex: 2, Column: "site", Reason: FrameImportReason.Missing, StartLine: null, Source: "visits" }
        && issue.InputColumn == inputColumn && issue.ExpectedType == typeof(string), $"{label}: the issue differs.");

    var row = result.SourceIndices.ToList().IndexOf(3);
    Require(result.Frame.Column(caseId)[row] == "003" && result.Frame.Column(fee)[row].IsNa
        && result.Frame.Column(hours)[row] == 0, $"{label}: case 003 must keep its position and its duration.");
    CheckSummary($"{label} without case 006", result.Frame, 2);
}

void CheckVisits(ReadOnlyDataFrame frame, Attendance[] rows)
{
    Require(frame.RowCount == rows.Length, $"Expected {rows.Length} rows, found {frame.RowCount}.");
    for (var i = 0; i < rows.Length; i++)
    {
        var amount = frame.Column(fee)[i];
        Require(frame.Column(caseId)[i] == rows[i].CaseId && frame.Column(site)[i] == rows[i].Site
            && frame.Column(hours)[i].Equals(rows[i].Hours ?? double.NaN) && frame.Column(score)[i] == rows[i].Score
            && (amount.IsNa ? null : amount.Value) == rows[i].Fee, $"Row {i} differs from its record.");
    }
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

static DataTable Table(IEnumerable<Attendance> rows)
{
    var table = new DataTable { Locale = CultureInfo.InvariantCulture };
    table.Columns.Add("score", typeof(double));
    table.Columns.Add("cost", typeof(decimal));
    table.Columns.Add("case", typeof(string));
    table.Columns.Add("site", typeof(string));
    table.Columns.Add("hours", typeof(double));
    table.Columns.Add("unused", typeof(Guid));
    foreach (var row in rows)
    {
        table.Rows.Add(row.Score, row.Fee ?? (object)DBNull.Value, row.CaseId, row.Site ?? (object)DBNull.Value,
            row.Hours ?? (object)DBNull.Value, Guid.Empty);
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

internal sealed record Attendance(string CaseId, string? Site, double? Hours, decimal? Fee, double Score);
