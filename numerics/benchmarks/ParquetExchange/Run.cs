#!/usr/bin/env -S dotnet --
#:package DuckDB.NET.Data.Full
#:project ../../src/Axiotypic.DataFrames.Arrow/Axiotypic.DataFrames.Arrow.csproj
#:project ../../src/Axiotypic.DataFrames.Import/Axiotypic.DataFrames.Import.csproj
#:property IsPackable=false
#:property PublishAot=false
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// The .NET half of the Parquet study. README.md gives the order of the commands.

using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using Axiotypic;
using Axiotypic.DataFrames;
using Axiotypic.DataFrames.Arrow;
using Axiotypic.DataFrames.Import;
using Axiotypic.Numerics;
using DuckDB.NET.Data;

if (args is not ["start" or "reply", _])
{
    throw new ArgumentException("Usage: Run.cs -- start|reply DIRECTORY");
}

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var json = new JsonSerializerOptions(JsonSerializerDefaults.Web)
{
    WriteIndented = true,
    Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
};
var fixture = JsonSerializer.Deserialize<Fixture>(File.ReadAllText(Path.Combine(ScriptDirectory(), "fixture.json")), json)!;
var root = Path.GetFullPath(args[1]);
if (args[0] == "start" && Directory.Exists(root) && Directory.EnumerateFileSystemEntries(root).Any())
{
    throw new ArgumentException("Start with a new or empty directory.");
}

string[] tools = ["pyarrow", "pandas", "pandas_schema"];
using var connection = new DuckDBConnection("Data Source=:memory:");
connection.Open();
Console.WriteLine($".NET {Environment.Version}, DuckDB {connection.ServerVersion}");
if (args[0] == "start")
{
    foreach (var name in (string[])["fixture", "empty", "groups"])
    {
        var frame = CreateFrame(fixture.RowsOf(name));
        foreach (var tool in tools)
        {
            var chain = new Chain(Path.Combine(root, $"{name}.net.duckdb.{tool}"), json);
            chain.Record(".NET frame", Describe(frame));
            WriteDuckDb(chain, frame, "1.parquet");
            chain = new Chain(Path.Combine(root, $"{name}.net.arrow.{tool}"), json);
            chain.Record(".NET frame", Describe(frame));
            WriteArrow(frame, chain.PathTo("1.arrow"));
        }
    }

    // A plain integer column can hold the value that NaInt reserves for NA.
    WriteWhole<int>("int32", "integer");
    WriteWhole<long>("int64", "bigint");
}
else
{
    foreach (var folder in Directory.EnumerateDirectories(root).Order(StringComparer.Ordinal))
    {
        if (Path.GetFileName(folder).Split('.') is not [_, var start, var route, _])
        {
            continue;
        }

        var chain = new Chain(folder, json);
        var input = chain.PathTo(route == "duckdb" ? "2.parquet" : "2.arrow");
        if (!File.Exists(input))
        {
            continue;
        }

        if (route == "duckdb")
        {
            chain.Record("DuckDB reads Parquet", Relation($"read_parquet({Quote(input)})"));
        }

        var frame = chain.Attempt(route == "duckdb" ? "Import reads DuckDB" : "ArrowFrame reads Arrow",
            () => route == "duckdb" ? ReadDuckDb(input, declareLevels: false) : ReadArrow(input), Describe);
        if (frame is null || start == "net")
        {
            continue;
        }

        if (route == "duckdb")
        {
            WriteDuckDb(chain, frame, "3.parquet");
        }
        else
        {
            WriteArrow(frame, chain.PathTo("3.arrow"));
        }
    }

    // The schema can declare the levels that a Parquet file from DuckDB lost.
    var declared = new Chain(Path.Combine(root, "declared"), json);
    declared.Record(".NET frame", Describe(CreateFrame(fixture.Rows)));
    declared.Attempt("Import with declared levels and labels",
        () => ReadDuckDb(Path.Combine(root, "fixture.net.duckdb.pyarrow", "2.parquet"), declareLevels: true), Describe);
    ReadPandasFile();
    ReadReserved<int>("int32", Col.Named<NaInt<long>>("n").Import().ConvertFrom<int>(value => value));
    ReadReserved<long>("int64", Col.Named<NaInt<Int128>>("n").Import().ConvertFrom<long>(value => (Int128)value));
}

return 0;

ReadOnlyDataFrame CreateFrame(string?[][] rows)
{
    var levels = ReadOnlyCategorySet.CreateOrdered([.. Grade().Levels!.Select(level => (NaValue<string>)level)]);
    return
    [
        new ReadOnlySeries<long>([.. rows.Select(row => long.Parse(row[0]!, CultureInfo.InvariantCulture))], "row"),
        Column(1, "visited", text => (NaValue<DateOnly>)DateOnly.ParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture), default),
        Column(2, "fee", text => (NaValue<decimal>)decimal.Parse(text, CultureInfo.InvariantCulture), default),
        Column(3, "rate", text => (NaValue<decimal>)decimal.Parse(text, CultureInfo.InvariantCulture), default),
        Column(4, "count", text => (NaInt<int>)int.Parse(text, CultureInfo.InvariantCulture), NaInt<int>.Na),
        Column(5, "large", text => (NaInt<long>)long.Parse(text, CultureInfo.InvariantCulture), NaInt<long>.Na),
        Column(6, "hours", text => double.Parse(text, CultureInfo.InvariantCulture), double.NaN),
        Column(7, "site", text => (NaValue<string>)text, default),
        Column(8, "grade", text => (NaValue<string>)text, default).WithCategories(levels).WithValueLabels(Labels()),
    ];

    ReadOnlySeries<T> Column<T>(int position, string name, Func<string, T> parse, T missing) where T : IEquatable<T> =>
        new([.. rows.Select(row => row[position] is { } text ? parse(text) : missing)], name);
}

FixtureColumn Grade() => fixture.Columns[^1];

ReadOnlyValueLabelCollection<NaValue<string>> Labels() =>
    new(Grade().Labels!.Select(pair => new ValueLabel<NaValue<string>>(pair.Key, pair.Value)));

// Every series type of the study: its kind, whether it can hold a gap, and how to read one cell.
static Table Describe(ReadOnlyDataFrame frame) => new([.. frame.Select(series => series switch
{
    ReadOnlySeries<long> s => Cells(s, "int64", false, value => value),
    ReadOnlySeries<NaInt<long>> s => Cells(s, "int64", true, value => (long)value),
    ReadOnlySeries<NaInt<int>> s => Cells(s, "int32", true, value => (int)value),
    ReadOnlySeries<double> s => Cells(s, "float64", true, value => value),
    ReadOnlySeries<NaFloat<double>> s => Cells(s, "float64", true, value => (double)value),
    ReadOnlySeries<NaValue<DateOnly>> s => Cells(s, "date", true, value => value.Value),
    ReadOnlySeries<NaValue<decimal>> s => Cells(s, "decimal", true, value => value.Value),
    ReadOnlySeries<NaValue<string>> s => Cells(s, s.IsCategorical || s.Categories.IsOrdered ? "category" : "text", true, value => value.Value),
    _ => throw new InvalidDataException($"The study has no rule for {series.ItemType}."),
})]);

static Column Cells<T>(ReadOnlySeries<T> series, string kind, bool nullable, Func<T, object> read) where T : IEquatable<T> => new()
{
    Name = series.Name!,
    Kind = kind,
    Native = Series.GetDataTypeLabel(series.DataType) + (kind != "category" ? "" : series.Categories.IsOrdered ? ", ordered categories" : ", categories"),
    Nullable = nullable,
    Values = [.. series.Select(value => CategorySet.IsMissing(value) ? null : Text(read(value)))],
    Levels = kind == "category" ? [.. series.Categories.Select(level => Text(read(level)))] : null,
    Ordered = kind == "category" ? series.Categories.IsOrdered : null,
    Labels = series.HasValueLabels ? series.ValueLabels.ToDictionary(pair => Text(read(pair.Value)), pair => pair.Label) : null,
};

static string Text(object value) => value is DateOnly day
    ? day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
    : Convert.ToString(value, CultureInfo.InvariantCulture)!;

static string Quote(string path) => $"'{path.Replace("'", "''", StringComparison.Ordinal)}'";

void WriteDuckDb(Chain chain, ReadOnlyDataFrame frame, string file)
{
    var cells = Describe(frame).Columns;
    var levels = cells[^1].Levels is { } names ? $"enum ({string.Join(", ", names.Select(name => $"'{name}'"))})" : "varchar";
    Execute($"""
        create or replace table visits ("row" bigint not null, visited date, fee decimal(9, 2), rate decimal(9, 2), "count" integer,
            large bigint, hours double, site varchar, grade {levels})
        """);
    using (var appender = connection.CreateAppender("visits"))
    {
        var (visited, fee, rate) = (frame.Column<NaValue<DateOnly>>("visited"), frame.Column<NaValue<decimal>>("fee"), frame.Column<NaValue<decimal>>("rate"));
        var (count, large, hours) = (frame.Column<NaInt<int>>("count"), frame.Column<NaInt<long>>("large"), frame.Column<double>("hours"));
        var (site, grade) = (frame.Column<NaValue<string>>("site"), frame.Column<NaValue<string>>("grade"));
        for (int i = 0; i < frame.RowCount; i++)
        {
            appender.CreateRow()
                .AppendValue(frame.Column<long>("row")[i])
                .AppendValue(visited[i].HasValue ? visited[i].Value : null)
                .AppendValue(fee[i].HasValue ? fee[i].Value : null)
                .AppendValue(rate[i].HasValue ? rate[i].Value : null)
                .AppendValue(count[i].IsNa ? null : (int)count[i])
                .AppendValue(large[i].IsNa ? null : (long)large[i])
                .AppendValue(double.IsNaN(hours[i]) ? null : hours[i])
                .AppendValue(site[i].HasValue ? site[i].Value : null)
                .AppendValue(grade[i].HasValue ? grade[i].Value : null)
                .EndRow();
        }
    }

    chain.Record("DuckDB table", Relation("visits"));
    Execute($"copy visits to {Quote(chain.PathTo(file))} (format parquet, row_group_size {fixture.RowGroups.Size})");
}

static void WriteArrow(ReadOnlyDataFrame frame, string path)
{
    using var file = File.Create(path);
    ArrowFrame.WriteFile(frame, file);
}

static ReadOnlyDataFrame ReadArrow(string path)
{
    using var file = File.OpenRead(path);
    return ArrowFrame.ReadFile(file);
}

ReadOnlyDataFrame ReadDuckDb(string path, bool declareLevels)
{
    var grade = Col.Named<NaValue<string>>("grade");
    var levels = ReadOnlyCategorySet.CreateOrdered([.. Grade().Levels!.Select(level => (NaValue<string>)level)]);
    var schema = FrameSchema.Create(Col.Named<long>("row"), Col.Named<NaValue<DateOnly>>("visited"),
        Col.Named<NaValue<decimal>>("fee"), Col.Named<NaValue<decimal>>("rate"), Col.Named<NaInt<int>>("count"),
        Col.Named<NaInt<long>>("large"), Col.Named<double>("hours").NullAs(double.NaN), Col.Named<NaValue<string>>("site"),
        declareLevels ? grade.WithCategories(levels) : grade);
    var frame = Query($"select * from read_parquet({Quote(path)})", schema);
    return declareLevels ? frame.WithColumn(((ReadOnlySeries<NaValue<string>>)frame.Column(grade)).WithValueLabels(Labels())) : frame;
}

ReadOnlyDataFrame Query(string sql, FrameSchema schema)
{
    using var command = connection.CreateCommand();
#pragma warning disable CA2100 // Every statement is this script's own.
    command.CommandText = sql;
#pragma warning restore CA2100
    using var reader = command.ExecuteReader();
    return reader.ReadFrame(schema);
}

void Execute(string sql)
{
    using var command = connection.CreateCommand();
#pragma warning disable CA2100 // Every statement is this script's own.
    command.CommandText = sql;
#pragma warning restore CA2100
    command.ExecuteNonQuery();
}

// What DuckDB itself reports, before Import reads it.
Table Relation(string relation)
{
    using var command = connection.CreateCommand();
#pragma warning disable CA2100 // Every statement is this script's own.
    command.CommandText = $"describe select * from {relation}";
    var columns = new List<Column>();
    using (var reader = command.ExecuteReader())
    {
        while (reader.Read())
        {
            columns.Add(FromDuckDb(reader.GetString(0), reader.GetString(1)));
        }
    }

    command.CommandText = $"select * from {relation}";
#pragma warning restore CA2100
    using (var reader = command.ExecuteReader())
    {
        while (reader.Read())
        {
            for (int i = 0; i < columns.Count; i++)
            {
                columns[i].Values.Add(reader.IsDBNull(i) ? null : Text(reader.GetValue(i)));
            }
        }
    }

    return new(columns);
}

static Column FromDuckDb(string name, string type)
{
    var numbers = Regex.Match(type, @"^DECIMAL\((\d+),(\d+)\)$");
    var names = type.StartsWith("ENUM", StringComparison.Ordinal);
    return new()
    {
        Name = name,
        Kind = numbers.Success ? "decimal" : names ? "category" : type switch
        {
            "BIGINT" => "int64",
            "INTEGER" => "int32",
            "DOUBLE" => "float64",
            "VARCHAR" => "text",
            "DATE" => "date",
            _ => type,
        },
        Native = type,
        Precision = numbers.Success ? int.Parse(numbers.Groups[1].Value, CultureInfo.InvariantCulture) : null,
        DeclaredScale = numbers.Success ? int.Parse(numbers.Groups[2].Value, CultureInfo.InvariantCulture) : null,
        // DuckDB compares the values of an enum by their position.
        Levels = names ? [.. Regex.Matches(type, "'([^']*)'").Select(match => match.Groups[1].Value)] : null,
        Ordered = names ? true : null,
    };
}

void WriteWhole<T>(string kind, string type) where T : struct, System.Numerics.IBinaryInteger<T>, System.Numerics.IMinMaxValue<T>
{
    var folder = Directory.CreateDirectory(Path.Combine(root, $"reserved_{kind}")).FullName;
    Execute($"create or replace table whole (n {type} not null)");
    Execute($"insert into whole values (1), (0), ({T.MaxValue})");
    Execute($"copy whole to {Quote(Path.Combine(folder, "net.parquet"))} (format parquet)");
    WriteArrow([new ReadOnlySeries<T>([T.One, T.Zero, T.MaxValue], "n")], Path.Combine(folder, "net.arrow"));
}

void ReadReserved<T>(string kind, IFrameField wider) where T : struct, System.Numerics.IBinaryInteger<T>, System.Numerics.IMinMaxValue<T>
{
    var folder = Path.Combine(root, $"reserved_{kind}");
    var results = new List<object>();
    var n = Col.Named<NaInt<T>>("n");
    Try("duckdb", "gaps, same width", () => Query(Parquet("gaps"), FrameSchema.Create(n)));
    Try("duckdb", "gaps, wider in the schema", () => Query(Parquet("gaps"), FrameSchema.Create(wider)));
    Try("duckdb", "no gaps, plain integer", () => Query(Parquet("whole"), FrameSchema.Create(Col.Named<T>("n"))));
    Try("duckdb", "no gaps, written by .NET", () => Query(Parquet("net2"), FrameSchema.Create(Col.Named<T>("n"))));
    Try("duckdb", "gaps, through pandas", () => Query(Parquet("pandas"), FrameSchema.Create(Col.Named<double>("n").NullAs(double.NaN))));
    Try("arrow", "gaps, same width", () => ReadArrow($"{folder}/gaps.arrow"));
    Try("arrow", "gaps, wider in Python", () => ReadArrow($"{folder}/wide.arrow"));
    Try("arrow", "no gaps, plain integer", () => ReadArrow($"{folder}/whole.arrow"));
    Try("arrow", "no gaps, written by .NET", () => ReadArrow($"{folder}/net2.arrow"));
    Try("arrow", "gaps, through pandas", () => ReadArrow($"{folder}/pandas.arrow"));
    File.WriteAllText(Path.Combine(folder, "results.json"), JsonSerializer.Serialize(results, json));

    string Parquet(string name) => $"select n from read_parquet({Quote(Path.Combine(folder, name + ".parquet"))})";

    void Try(string route, string attempt, Func<ReadOnlyDataFrame> read)
    {
        try
        {
            var series = read()[0];
            var values = Enumerable.Range(0, series.Length).Select(i => Text(series.GetValue(i)!)).ToArray();
            results.Add(new { route, attempt, type = Series.GetDataTypeLabel(series.DataType), values });
        }
        catch (Exception exception) when (exception is InvalidDataException or ArgumentException or FrameImportException)
        {
            results.Add(new { route, attempt, rejected = exception.Message });
        }
    }
}

// pandas 3 writes text as large_string by default.
void ReadPandasFile()
{
    var results = new List<object>();
    foreach (var (attempt, file) in new[] { ("its own schema", "own.arrow"), ("a schema with string", "string.arrow") })
    {
        try
        {
            var site = (ReadOnlySeries<NaValue<string>>)ReadArrow(Path.Combine(root, "pandas_file", file))[0];
            results.Add(new { attempt, values = site.Select(value => value.HasValue ? value.Value : "NA") });
        }
        catch (InvalidDataException exception)
        {
            results.Add(new { attempt, rejected = exception.Message });
        }
    }

    File.WriteAllText(Path.Combine(root, "pandas_file", "results.json"), JsonSerializer.Serialize(results, json));
}

static string ScriptDirectory([System.Runtime.CompilerServices.CallerFilePath] string path = "") => Path.GetDirectoryName(path)!;

internal sealed record Fixture(FixtureColumn[] Columns, string?[][] Rows, FixtureGroups RowGroups)
{
    // The same rule as fixture_rows in exchange.py.
    internal string?[][] RowsOf(string name) => name switch
    {
        "empty" => [],
        "groups" => [.. Enumerable.Range(0, RowGroups.Rows).Select(i =>
        {
            var grades = RowGroups.Grades[i / RowGroups.Size];
            string?[] row = [.. Rows[i % Rows.Length]];
            row[0] = (i * 4099 % RowGroups.Rows).ToString(CultureInfo.InvariantCulture);
            row[^1] = grades[i % grades.Length];
            return row;
        })],
        _ => Rows,
    };
}

internal sealed record FixtureColumn(string Name, string[]? Levels, Dictionary<string, string>? Labels);

internal sealed record FixtureGroups(int Rows, int Size, string?[][] Grades);

internal sealed record Table(IReadOnlyList<Column> Columns);

internal sealed class Column
{
    public required string Name { get; init; }
    public required string Kind { get; init; }
    public required string Native { get; init; }
    public bool? Nullable { get; init; }
    public int? Precision { get; init; }
    public int? DeclaredScale { get; init; }
    public string[]? Levels { get; init; }
    public bool? Ordered { get; init; }
    public Dictionary<string, string>? Labels { get; init; }
    public List<string?> Values { get; init; } = [];
}

/// <summary>One directory of files and step descriptions.</summary>
internal sealed class Chain(string folder, JsonSerializerOptions json)
{
    private readonly string _folder = Directory.CreateDirectory(folder).FullName;

    internal string PathTo(string name) => Path.Combine(_folder, name);

    internal void Record(string step, Table table) => Write(new { step, table.Columns });

    internal ReadOnlyDataFrame? Attempt(string step, Func<ReadOnlyDataFrame> read, Func<ReadOnlyDataFrame, Table> describe)
    {
        try
        {
            var frame = read();
            Record(step, describe(frame));
            return frame;
        }
        catch (Exception exception) when (exception is InvalidDataException or ArgumentException or FrameImportException)
        {
            Write(new { step, rejected = exception.Message });
            return null;
        }
    }

    private void Write(object content)
    {
        int number = Directory.GetFiles(_folder, "*.json").Length;
        File.WriteAllText(PathTo($"{number:00}.json"), JsonSerializer.Serialize(content, json));
    }
}
