#!/usr/bin/env -S dotnet --
#:package DuckDB.NET.Data.Full
#:package Sylvan.Data.Excel
#:project ../numerics/src/Axiotypic.DataFrames.Import/Axiotypic.DataFrames.Import.csproj
#:property IsPackable=false
#:property PublishAot=false
#:property IsAotCompatible=false
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// Checks what data-frames-sources.md says about Parquet, JSON Lines and Excel, and stops at the first result that differs.
// Run it after a change to DuckDB.NET, to Sylvan.Data.Excel or to the page:
//
//     dotnet run --file docs/data-frames-sources.cs --
//
// It is not a test project, because DuckDB's native library is about 97 MB for Linux x64. It writes only to a temporary
// directory, which it deletes.

using System.Data;
using System.Data.Common;
using System.Globalization;
using Axiotypic;
using Axiotypic.DataFrames;
using Axiotypic.DataFrames.Import;
using Axiotypic.Numerics;
using DuckDB.NET.Data;
using Sylvan.Data.Excel;

const int Rows = 1_000_000;
var caseId = Col.Named<string>("case_id");
var site = Col.Named<string>("site");
var hours = Col.Named<double>("hours");
var fee = Col.Named<NaValue<decimal>>("fee");
var score = Col.Named<NaInt<int>>("score");
var visited = Col.Named<DateOnly>("visited");
var person = Col.Named<string>("person");
var schema = FrameSchema.Create(caseId, site, hours.NullAs(double.NaN), fee, score, visited,
    person.Import().ConvertFrom<Guid>(id => id.ToString()));

const string JsonLines = """
    {"case_id": "001", "site": " A ", "hours": 0, "fee": 0.00, "score": 5, "visited": "2024-01-10", "person": "5f0c1f0a-0000-4000-8000-000000000001"}
    {"case_id": "002", "site": " B ", "hours": 2, "fee": 12.50, "score": 8, "visited": "2024-02-29", "person": "5f0c1f0a-0000-4000-8000-000000000002"}
    {"case_id": "003", "site": "B", "hours": 0, "score": 6, "visited": "2024-03-01", "person": "5f0c1f0a-0000-4000-8000-000000000003"}
    {"case_id": "004", "site": "A", "hours": 2, "fee": 7.50, "score": 7, "visited": "2024-12-31", "person": "5f0c1f0a-0000-4000-8000-000000000004"}
    {"case_id": "005", "site": "A", "hours": null, "fee": 0.00, "score": 6, "visited": "2025-01-01", "person": "5f0c1f0a-0000-4000-8000-000000000005"}
    """;
const string FromJsonLines = """
    from read_json($path, format = 'newline_delimited', columns = {case_id: 'varchar', site: 'varchar',
        hours: 'double', fee: 'decimal(9, 2)', score: 'int', visited: 'date', person: 'uuid'})
    """;

var directory = Directory.CreateTempSubdirectory("axiotypic-sources-");
try
{
    using var connection = new DuckDBConnection("Data Source=:memory:");
    connection.Open();
    Console.WriteLine($"DuckDB {connection.ServerVersion}");
    CheckTypes(connection);
    CheckFormats(connection);
    CheckManyRows(connection);
    CheckExcel();
}
finally
{
    directory.Delete(recursive: true);
}

return 0;

// The DuckDB column of the page's table. A series cannot hold the last three types.
void CheckTypes(DuckDBConnection connection)
{
    (string Column, Type Expected)[] types =
    [
        ("1::int", typeof(int)), ("1::bigint", typeof(long)), ("1.5::double", typeof(double)),
        ("12.50::decimal(9, 2)", typeof(decimal)), ("true", typeof(bool)), ("'a'", typeof(string)),
        ("timestamp '2024-02-29 10:30:00'", typeof(DateTime)), ("timestamptz '2024-02-29 10:30:00+02'", typeof(DateTime)),
        ("date '2024-02-29'", typeof(DateOnly)), ("'5f0c1f0a-0000-4000-8000-000000000001'::uuid", typeof(Guid)),
        ("time '10:30:00'", typeof(TimeOnly)), ("interval '90 minutes'", typeof(TimeSpan)),
    ];
    using var command = Command(connection, $"select {string.Join(", ", types.Select(type => type.Column))}");
    using var reader = command.ExecuteReader();
    for (var i = 0; i < types.Length; i++)
    {
        Require(types[i].Expected, reader.GetFieldType(i), types[i].Column);
        Require(i < types.Length - 3, Series.TryGetDataType(types[i].Expected, out _), $"a series of {types[i].Expected}");
    }

    Console.WriteLine($"{types.Length} DuckDB types agree with the page.");
}

void CheckFormats(DuckDBConnection connection)
{
    var jsonLines = PathTo("visits.jsonl");
    var parquet = PathTo("visits.parquet");
    File.WriteAllText(jsonLines, JsonLines);
    Execute(connection, $"copy (select * {FromJsonLines}) to '{parquet}' (format parquet)", jsonLines);
    CheckVisits("JSON Lines", Read(connection, $"select * {FromJsonLines}", jsonLines));
    CheckVisits("Parquet", Read(connection, "select * from read_parquet($path)", parquet));

    // DuckDB converts each value to the declared type, and it rounds.
    var rounded = PathTo("rounded.jsonl");
    File.WriteAllText(rounded, """{"n": 2.5}""");
    var n = Col.Named<long>("n");
    using var command = Command(connection,
        "select n from read_json($path, format = 'newline_delimited', columns = {n: 'bigint'})", rounded);
    using var reader = command.ExecuteReader();
    Require(2, (reader.ReadFrame(FrameSchema.Create(n))).Column(n)[0], "2.5 declared as bigint");
}

// Every seventh row has no hours and every fifth has no score, so the gaps of the two columns fall in different places.
void CheckManyRows(DuckDBConnection connection)
{
    var parquet = PathTo("many.parquet");
    Execute(connection, $"""
        copy (select i::int as id, case when i % 7 <> 3 then i / 4 end as hours, case when i % 5 <> 1 then i % 100 end::int as score
            from range({Rows}) as numbers(i)) to '{parquet}' (format parquet)
        """);
    var id = Col.Named<int>("id");
    using var command = Command(connection, "select * from read_parquet($path) order by id", parquet);
    using var reader = command.ExecuteReader();
    var frame = reader.ReadFrame(FrameSchema.Create(id, hours.NullAs(double.NaN), score));
    var (ids, times, scores) = (frame.Column(id), frame.Column(hours), frame.Column(score));
    var gaps = 0;
    Require(Rows, frame.RowCount, "rows");
    for (var i = 0; i < Rows; i++)
    {
        Require(i, ids[i], "id");
        Require(i % 7 == 3 ? double.NaN : i / 4.0, times[i], $"hours of {i}");
        Require(i % 5 == 1 ? NaInt<int>.Na : i % 100, scores[i], $"score of {i}");
        gaps += (i % 7 == 3 ? 1 : 0) + (i % 5 == 1 ? 1 : 0);
    }

    Console.WriteLine($"Parquet: {Rows} rows and {gaps} gaps, each in its place.");
}

void CheckExcel()
{
    using var table = new DataTable { Locale = CultureInfo.InvariantCulture };
    foreach (var (name, type) in new[]
    {
        ("case_id", typeof(string)), ("site", typeof(string)), ("hours", typeof(double)), ("fee", typeof(decimal)),
        ("score", typeof(int)), ("visited", typeof(DateTime)), ("person", typeof(string)),
    })
    {
        table.Columns.Add(name, type);
    }

    object?[][] rows =
    [
        ["001", " A ", 0.0, 0.00m, 5, new DateTime(2024, 1, 10)], ["002", " B ", 2.0, 12.50m, 8, new DateTime(2024, 2, 29)],
        ["003", "B", 0.0, null, 6, new DateTime(2024, 3, 1)], ["004", "A", 2.0, 7.50m, 7, new DateTime(2024, 12, 31)],
        ["005", "A", null, 0.00m, 6, new DateTime(2025, 1, 1)],
    ];
    for (var i = 0; i < rows.Length; i++)
    {
        table.Rows.Add([.. rows[i], $"5f0c1f0a-0000-4000-8000-00000000000{i + 1}"]);
    }

    var path = Write(table, "visits.xlsx");
    CheckVisits("Excel", ReadExcel(path));

    // A cell that is not a number rejects its own row, because the recipe reads the fee as text.
    using var notes = new DataTable { Locale = CultureInfo.InvariantCulture };
    notes.Columns.Add("fee", typeof(object));
    notes.Columns.Add("minutes", typeof(double));
    notes.Rows.Add(12.5, 90.0);
    notes.Rows.Add("not-a-fee", 30.0);
    path = Write(notes, "notes.xlsx");
    using (var reader = OpenExcel(path, new SheetColumns(("fee", typeof(string)))))
    {
        var result = reader.ReadWithReport(FrameSchema.Create(fee.Import().ConvertFrom<string>(ToFee)));
        var issue = result.Issues.Single();
        Require((1, FrameImportReason.InvalidFormat), (issue.RecordIndex, issue.Reason), "a cell that is not a number");
        Require(12.5m, result.Frame.Column(fee)[0].Value, "the fee before it");
    }

    // The sheet has no hours. The page's schema says so, but Sylvan's own takes the second column by its position.
    var onlyHours = FrameSchema.Create(hours);
    using (var reader = OpenExcel(path, new SheetColumns(("fee", typeof(string)), ("hours", typeof(double)))))
    {
        try
        {
            reader.ReadFrame(onlyHours);
            throw new InvalidDataException("A sheet without hours was read.");
        }
        catch (ArgumentException exception) when (exception.Message.Contains("has no column 'hours'", StringComparison.Ordinal))
        {
        }
    }

    using (var reader = OpenExcel(path, new ExcelSchema(true, [new SheetColumn("fee", typeof(string)), new SheetColumn("hours", typeof(double))])))
    {
        Require(90, reader.ReadFrame(onlyHours).Column(hours)[0], "minutes read as hours");
    }

    // The limits that the page warns about.
    using var limits = new DataTable { Locale = CultureInfo.InvariantCulture };
    limits.Columns.Add("large", typeof(long));
    limits.Columns.Add("tenth", typeof(double));
    limits.Columns.Add("early", typeof(DateTime));
    limits.Rows.Add(9_007_199_254_740_993, 0.1, new DateTime(1900, 1, 5));
    using var limited = OpenExcel(Write(limits, "limits.xlsx"),
        new SheetColumns(("large", typeof(long)), ("tenth", typeof(decimal)), ("early", typeof(DateTime))));
    var frame = limited.ReadFrame(FrameSchema.Create(Col.Named<long>("large"), Col.Named<decimal>("tenth"),
        Col.Named<DateTime>("early")));
    Require(9_007_199_254_740_992, frame.Column<long>("large")[0], "9007199254740993 from Excel");
    Require(0.1000000000000000055511151231m, frame.Column<decimal>("tenth")[0], "0.1 declared as decimal");
    Require(new DateTime(1900, 1, 6), frame.Column<DateTime>("early")[0], "5 January 1900 written by Sylvan");
    Console.WriteLine("Excel: the warnings on the page still hold.");
}

ReadOnlyDataFrame ReadExcel(string path)
{
    using var reader = OpenExcel(path, new SheetColumns(("case_id", typeof(string)), ("site", typeof(string)),
        ("hours", typeof(double)), ("fee", typeof(string)), ("score", typeof(int)), ("visited", typeof(DateTime)),
        ("person", typeof(string))));
    return reader.ReadFrame(FrameSchema.Create(caseId, site, hours.NullAs(double.NaN),
        fee.Import().ConvertFrom<string>(ToFee), score,
        visited.Import().ConvertFrom<DateTime>(time => DateOnly.FromDateTime(time)), person));
}

static ExcelDataReader OpenExcel(string path, IExcelSchemaProvider columns) =>
    ExcelDataReader.Create(path, new ExcelDataReaderOptions { Schema = columns });

static NaValue<decimal> ToFee(string text) => decimal.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);

string Write(DataTable table, string name)
{
    using var writer = ExcelDataWriter.Create(PathTo(name));
    using var source = table.CreateDataReader();
    writer.Write(source, "visits");
    return PathTo(name);
}

ReadOnlyDataFrame Read(DuckDBConnection connection, string query, string path)
{
    using var command = Command(connection, query, path);
    using var reader = command.ExecuteReader();
    return reader.ReadFrame(schema);
}

static void Execute(DuckDBConnection connection, string sql, string? path = null)
{
    using var command = Command(connection, sql, path);
    command.ExecuteNonQuery();
}

static DuckDBCommand Command(DuckDBConnection connection, string sql, string? path = null)
{
    var command = connection.CreateCommand();
#pragma warning disable CA2100 // Every statement is this script's own.
    command.CommandText = sql;
#pragma warning restore CA2100
    if (path is not null)
    {
        command.Parameters.Add(new DuckDBParameter("path", path));
    }

    return command;
}

// The five visits and their summary, from data-frames-plan.md.
void CheckVisits(string source, ReadOnlyDataFrame visits)
{
    Require("001 002 003 004 005", string.Join(' ', visits.Column(caseId)), source);
    Require("0 2 0 2 NaN", string.Join(' ', visits.Column(hours).Select(value =>
        value.ToString(CultureInfo.InvariantCulture))), source);
    Require("0.00 12.50 NA 7.50 0.00", string.Join(' ', visits.Column(fee).Select(amount =>
        amount.HasValue ? amount.Value.ToString("0.00", CultureInfo.InvariantCulture) : "NA")), source);
    Require("5 8 6 7 6", string.Join(' ', visits.Column(score)), source);
    Require("2024-01-10 2024-02-29 2024-03-01 2024-12-31 2025-01-01",
        string.Join(' ', visits.Column(visited).Select(day => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))), source);
    Require("5f0c1f0a-0000-4000-8000-000000000005", visits.Column(person)[4], source);
    var bySite = visits.WithColumn(site.Trim()).GroupByColumns(site)
        .Summarize(Axiotypic.DataFrames.Rows.Count(), hours.CountPresent(), hours.Mean(MissingValueHandling.Omit));
    Require("A B", string.Join(' ', bySite.Column(site)), source);
    Require("3 2", string.Join(' ', bySite.Column<int>("count")), source);
    Require("2 2", string.Join(' ', bySite.Column<int>("hours_present")), source);
    Require("1 1", string.Join(' ', bySite.Column<double>("hours_mean")), source);
    Console.WriteLine($"{source}: the five visits and their summary are right.");
}

string PathTo(string name) => Path.Combine(directory.FullName, name);

static void Require<T>(T expected, T actual, string what)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
    {
        throw new InvalidDataException($"{what}: expected {expected}, but found {actual}.");
    }
}

internal sealed class SheetColumns(params (string Name, Type Type)[] columns) : ExcelSchemaProvider
{
    public override bool HasHeaders(string sheetName) => true;

    public override DbColumn? GetColumn(string sheetName, string? name, int ordinal) =>
        columns.Where(column => column.Name == name).Select(column => new SheetColumn(column.Name, column.Type)).FirstOrDefault();
}

internal sealed class SheetColumn : DbColumn
{
    public SheetColumn(string name, Type type)
    {
        ColumnName = name;
        DataType = type;
        AllowDBNull = true;
    }
}
