# Load data from databases and files, and save it to a database

[Import package](../numerics/src/Axiotypic.DataFrames.Import/README.md) ·
[CSV package](../numerics/src/Axiotypic.DataFrames.Csv/README.md) ·
[Arrow package](../numerics/src/Axiotypic.DataFrames.Arrow/README.md) ·
[SPSS package](../numerics/src/Axiotypic.DataFrames.Spss/README.md) · [Data frame design](data-frames.md)

`Axiotypic.DataFrames.Import` reads any `DbDataReader`. It has no database driver of its own, so you add the one for
your source. This page has a recipe for each source below. We ran every recipe with the versions shown.

| Source | Package to add | Recipe |
| --- | --- | --- |
| SQLite 3.53.4 | `Microsoft.Data.Sqlite` 11.0.1 | [SQLite](#sqlite) |
| PostgreSQL 16.16 | `Npgsql` 11.0.0 | [PostgreSQL](#postgresql) |
| SQL Server 2025 | `Microsoft.Data.SqlClient` 8.0.0 | [SQL Server](#sql-server) |
| A database that Entity Framework Core supports | `Microsoft.EntityFrameworkCore.Sqlite` 11.0.1, or the one for your database | [Entity Framework Core](#entity-framework-core) |
| Parquet and JSON Lines files | `DuckDB.NET.Data.Full` 2.0.1 | [Parquet and JSON Lines](#parquet-and-json-lines) |
| Excel workbooks | `Sylvan.Data.Excel` 0.5.8 | [Excel](#excel) |

To write a frame to one of the first three, see [Save a frame to a database](#save-a-frame-to-a-database).

For a text file with fixed positions, use the [layouts of the Import
package](../numerics/src/Axiotypic.DataFrames.Import/README.md#read-a-file-with-fixed-positions). These layouts and the
CSV, SPSS and Arrow packages work without a database driver. Arrow supports record batches, files and streams.

Every recipe loads the same table of five visits:

| `case_id` | `site` | `hours` | `fee` | `score` | `visited` | `person` |
| --- | --- | ---: | ---: | ---: | --- | --- |
| 001 | `" A "` | 0 | 0.00 | 5 | 2024-01-10 | `5f0c1f0a-0000-4000-8000-000000000001` |
| 002 | `" B "` | 2 | 12.50 | 8 | 2024-02-29 | `5f0c1f0a-0000-4000-8000-000000000002` |
| 003 | `"B"` | 0 | missing | 6 | 2024-03-01 | `5f0c1f0a-0000-4000-8000-000000000003` |
| 004 | `"A"` | 2 | 7.50 | 7 | 2024-12-31 | `5f0c1f0a-0000-4000-8000-000000000004` |
| 005 | `"A"` | missing | 0.00 | 6 | 2025-01-01 | `5f0c1f0a-0000-4000-8000-000000000005` |

## What each driver returns

Two databases can return different .NET types for the same kind of column. Import checks the reported type before
reading the first row. It must match the column type or, for an NA column, its underlying scalar type. With
`ConvertFrom<TInput>` it must match `TInput`. An incompatible type raises an `ArgumentException` that names both
types. You can correct the schema and use the same reader again. Import also checks each non-null value against
the type it bound, since a driver such as SQLite can report a different type on a later row.

| Column | PostgreSQL | SQL Server | DuckDB | SQLite |
| --- | --- | --- | --- | --- |
| `int` | `int` | `int` | `int` | `long` |
| `bigint` | `long` | `long` | `long` | `long` |
| Floating point, 64 bits | `double` | `double` | `double` | `double` |
| `numeric` | `decimal` | `decimal` | `decimal` | `double`, or [another type](#sqlite) |
| `boolean`, or `bit` in SQL Server | `bool` | `bool` | `bool` | `long`, or [another type](#sqlite) |
| Text | `string` | `string` | `string` | `string` |
| `timestamp`, or `datetime2` in SQL Server | `DateTime` | `DateTime` | `DateTime` | `string` |
| `timestamptz`, or `datetimeoffset` in SQL Server | `DateTime` in UTC | `DateTimeOffset` | `DateTime` in UTC | `string` |
| `date` | `DateOnly` | `DateTime` | `DateOnly` | `string` |
| `uuid`, or `uniqueidentifier` in SQL Server | **`Guid`** | **`Guid`** | **`Guid`** | `string` |
| `time` | **`TimeOnly`** | **`TimeSpan`** | **`TimeOnly`** | `string` |
| `interval` | **`TimeSpan`** | no such type | **`TimeSpan`** | `string` |

A data frame cannot hold the types in bold, so those columns need a converter. DuckDB does not mark its UTC times as UTC.
Their `Kind` is `Unspecified`. SQLite has none of the types below `Text`. It accepts their names, and the table shows
what the driver returns for a value stored as text.

## Describe the columns

The recipes share these column names and types. `fee` and `score` can be missing. The `hours` column uses NaN for a
missing duration.

```csharp
using System.Globalization;
using Axiotypic;
using Axiotypic.DataFrames;
using Axiotypic.DataFrames.Import;
using Axiotypic.Numerics;

var caseId = Col.Named<string>("case_id");
var site = Col.Named<string>("site");
var hours = Col.Named<double>("hours");
var fee = Col.Named<NaValue<decimal>>("fee");
var score = Col.Named<NaInt<int>>("score");
var visited = Col.Named<DateOnly>("visited");
var person = Col.Named<string>("person");
```

```fsharp
open System
open System.Data.Common
open System.Globalization
open System.Threading
open Axiotypic
open Axiotypic.DataFrames
open Axiotypic.DataFrames.Import
open Axiotypic.Numerics

let caseId = Col.Named<string>("case_id")
let site = Col.Named<string>("site")
let hours = Col.Named<float>("hours")
let fee = Col.Named<NaValue<decimal>>("fee")
let score = Col.Named<NaInt<int>>("score")
let visited = Col.Named<DateOnly>("visited")
let person = Col.Named<string>("person")
```

## Convert a type that does not fit

`ConvertFrom` names the type that the driver returns and says how to convert one value. These converters keep only the
date of a `DateTime`, turn a `Guid` into text and turn a `long` into an `int`.

```csharp
var visitedDate = visited.Import().ConvertFrom<DateTime>(time => DateOnly.FromDateTime(time));
var personId = person.Import().ConvertFrom<Guid>(id => id.ToString());
var scoreFromLong = score.Import().ConvertFrom<long>(n => checked((int)n));
```

```fsharp
let visitedDate =
    visited.Import().ConvertFrom<DateTime>(fun time -> DateOnly.FromDateTime(time))

let personId = person.Import().ConvertFrom<Guid>(fun id -> id.ToString())
let scoreFromLong = score.Import().ConvertFrom<int64>(fun n -> NaInt<int>.op_Implicit(Checked.int n))
```

- **Missing values.** A null never reaches the converter. If a date can be missing, declare the column as
  `NaValue<DateOnly>` and keep the same converter. In F#, wrap the result in `NaValue<DateOnly>.op_Implicit`.
- **Dates as `DateTime`.** If later code needs a `DateTime`, declare the column as one. For a driver that returns
  `DateOnly`, use `ConvertFrom<DateOnly>(date => date.ToDateTime(TimeOnly.MinValue))`. The result is midnight at the
  start of that day.
- **Values that do not fit.** A format or overflow exception from a converter rejects the row. For a `NaInt<T>` column,
  so does any `ArgumentOutOfRangeException` from the converter. `ReadWithReport` skips that row and says why.
  `ReadFrame` stops at the first rejected row. Other exceptions stop both reads.
- **Always check the range.** 3,000,000,000 does not fit an `int`. An unchecked cast turns it into -1,294,967,296.
  The checked converters above reject the row as `OutOfRange`. They also reject 2,147,483,647 because `NaInt<int>`
  reserves it for missing values. If no value can be missing, use an `int` column to keep that number.
- **Times and durations.** Turn them into a number. For example, `ConvertFrom<TimeSpan>(time => time.TotalHours)` gives
  a `double`. Npgsql cannot read an `interval` that contains months or years, and stops the read. Convert such a column
  in the query.

## SQLite

SQLite has no type for exact decimals, dates or unique identifiers. This table stores them as text, and the schema parses
them.

```sql
create table visits (case_id text not null, site text not null, hours real, fee text, score integer,
    visited text not null, person text not null) strict;
```

```csharp
using Microsoft.Data.Sqlite;

static decimal ParseFee(string text) => decimal.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
static DateOnly ParseDate(string text) => DateOnly.ParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture);

async Task<ReadOnlyDataFrame> ReadSqliteAsync(string connectionString, CancellationToken ct)
{
    var schema = FrameSchema.Create(caseId, site, hours.NullAs(double.NaN),
        fee.Import().ConvertFrom<string>(text => ParseFee(text)),
        scoreFromLong,
        visited.Import().ConvertFrom<string>(ParseDate),
        person);
    await using var connection = new SqliteConnection(connectionString);
    await connection.OpenAsync(ct);
    await using var command = connection.CreateCommand();
    command.CommandText = "select case_id, site, hours, fee, score, visited, person from visits order by case_id";
    await using var reader = await command.ExecuteReaderAsync(ct);
    return await reader.ReadFrameAsync(schema, ct);
}
```

```fsharp
open Microsoft.Data.Sqlite

let parseFee (text: string) =
    NaValue<decimal>.op_Implicit(Decimal.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture))

let parseDate (text: string) =
    DateOnly.ParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture)

// Every database below needs the same steps, so they are in one function.
let readVisits (connection: DbConnection) (schema: FrameSchema) (ct: CancellationToken) =
    task {
        do! connection.OpenAsync(ct)
        use command = connection.CreateCommand()
        command.CommandText <-
            "select case_id, site, hours, fee, score, visited, person from visits order by case_id"
        use! reader = command.ExecuteReaderAsync(ct)
        return! reader.ReadFrameAsync(schema, ct)
    }

let readSqlite (connectionString: string) (ct: CancellationToken) =
    task {
        let schema =
            FrameSchema.Create(
                caseId,
                site,
                hours.NullAs(nan),
                fee.Import().ConvertFrom<string>(parseFee),
                scoreFromLong,
                visited.Import().ConvertFrom<string>(parseDate),
                person
            )

        use connection = new SqliteConnection(connectionString)
        return! readVisits connection schema ct
    }
```

**Declare each column as `integer`, `real` or `text`, in a `strict` table.** SQLite stores a type with each value, not
with each column. In other tables this causes two problems:

- **The first row can decide the type of a column.** The driver reports a `numeric` column as `double` if the first value
  is 12.5, as `long` if it is 3 and as `string` if it is null. A `boolean` column is `long`, or `string` if its first
  value is null. Import then rejects each later value of another type, with the reason `WrongType`.
- **A column accepts a value of the wrong type.** A `real` column can hold the text `oops`. Import rejects that row, also
  with the reason `WrongType`.

A `strict` table does not allow the types `numeric` and `boolean`, and it refuses text in a `real` column. A null in the
first row does not change the type of its `integer`, `real` and `text` columns. It does change the type of a calculated
column, such as `score + 1`, because that has no declared type.

## PostgreSQL

The driver returns `date` as `DateOnly`, which a frame can hold. It returns `uuid` as `Guid`, so only the identifier
needs a converter.

```sql
create table visits (case_id text not null, site text not null, hours double precision, fee numeric(9, 2), score int,
    visited date not null, person uuid not null);
```

```csharp
using Npgsql;

async Task<ReadOnlyDataFrame> ReadPostgreSqlAsync(string connectionString, CancellationToken ct)
{
    var schema = FrameSchema.Create(caseId, site, hours.NullAs(double.NaN), fee, score, visited, personId);
    await using var connection = new NpgsqlConnection(connectionString);
    await connection.OpenAsync(ct);
    await using var command = connection.CreateCommand();
    command.CommandText = "select case_id, site, hours, fee, score, visited, person from visits order by case_id";
    await using var reader = await command.ExecuteReaderAsync(ct);
    return await reader.ReadFrameAsync(schema, ct);
}
```

```fsharp
open Npgsql

let readPostgreSql (connectionString: string) (ct: CancellationToken) =
    task {
        let schema = FrameSchema.Create(caseId, site, hours.NullAs(nan), fee, score, visited, personId)
        use connection = new NpgsqlConnection(connectionString)
        return! readVisits connection schema ct
    }
```

## SQL Server

The driver returns `date` as a `DateTime` at midnight, so both the date and the identifier need a converter.

Add `Microsoft.Bcl.Cryptography` 11.0.1 to your project too. Version 8.0.0 of the driver asks for 10.0.15, which has a
[known vulnerability](https://github.com/advisories/GHSA-jhxf-6qff-p2jg).

```sql
create table visits (case_id nvarchar(9) not null, site nvarchar(9) not null, hours float, fee numeric(9, 2), score int,
    visited date not null, person uniqueidentifier not null);
```

```csharp
using Microsoft.Data.SqlClient;

async Task<ReadOnlyDataFrame> ReadSqlServerAsync(string connectionString, CancellationToken ct)
{
    var schema = FrameSchema.Create(caseId, site, hours.NullAs(double.NaN), fee, score, visitedDate, personId);
    await using var connection = new SqlConnection(connectionString);
    await connection.OpenAsync(ct);
    await using var command = connection.CreateCommand();
    command.CommandText = "select case_id, site, hours, fee, score, visited, person from visits order by case_id";
    await using var reader = await command.ExecuteReaderAsync(ct);
    return await reader.ReadFrameAsync(schema, ct);
}
```

```fsharp
open Microsoft.Data.SqlClient

let readSqlServer (connectionString: string) (ct: CancellationToken) =
    task {
        let schema = FrameSchema.Create(caseId, site, hours.NullAs(nan), fee, score, visitedDate, personId)
        use connection = new SqlConnection(connectionString)
        return! readVisits connection schema ct
    }
```

## Entity Framework Core

Entity Framework converts each column to the type of its property, so the same mapping works for every database. Read the
entities as records. Here `visits` is a query of your context, such as `context.Visits`. `AsNoTracking` stops the context
from keeping every entity in memory.

```csharp
using Microsoft.EntityFrameworkCore;

Task<ReadOnlyDataFrame> ReadEntitiesAsync(IQueryable<Visit> visits, CancellationToken ct)
{
    var mapping = FrameRows.For<Visit>()
        .Column(caseId, visit => visit.CaseId)
        .Column(site, visit => visit.Site)
        .NullableColumn(hours.NullAs(double.NaN), visit => visit.Hours)
        .Column(fee, visit => visit.Fee ?? NaValue<decimal>.Na)
        .Column(score, visit => visit.Score)
        .Column(visited, visit => visit.Visited)
        .Column(person, visit => visit.Person.ToString());
    var query = visits.AsNoTracking().OrderBy(visit => visit.CaseId);
    return mapping.ReadAsync(query.AsAsyncEnumerable(), ct);
}

public sealed record Visit(
    string CaseId, string Site, double? Hours, decimal? Fee, int Score, DateOnly Visited, Guid Person);
```

```fsharp
open System.Linq
open Microsoft.EntityFrameworkCore

[<CLIMutable>]
type Visit =
    { CaseId: string
      Site: string
      Hours: Nullable<float>
      Fee: Nullable<decimal>
      Score: int
      Visited: DateOnly
      Person: Guid }

let toFee (value: Nullable<decimal>) =
    if value.HasValue then
        NaValue<decimal>.op_Implicit(value.Value)
    else
        NaValue<decimal>.Na

let readEntities (visits: IQueryable<Visit>) (ct: CancellationToken) =
    let mapping =
        FrameRows
            .For<Visit>()
            .Column(caseId, fun visit -> visit.CaseId)
            .Column(site, fun visit -> visit.Site)
            .NullableColumn(hours.NullAs(nan), fun visit -> visit.Hours)
            .Column(fee, fun visit -> toFee visit.Fee)
            .Column(score, fun visit -> NaInt<int>.op_Implicit(visit.Score))
            .Column(visited, fun visit -> visit.Visited)
            .Column(person, fun visit -> visit.Person.ToString())

    let query = visits.AsNoTracking().OrderBy(fun visit -> visit.CaseId)
    mapping.ReadAsync(query.AsAsyncEnumerable(), ct)
```

## Parquet and JSON Lines

[DuckDB](https://duckdb.org/) is a database that runs inside your program and can query files directly. It returns the same
types as PostgreSQL here, so the schema is the same. Its native library is large, about 97 MB for Linux x64.

```csharp
using DuckDB.NET.Data;

Task<ReadOnlyDataFrame> ReadParquetAsync(string path, CancellationToken ct) =>
    ReadDuckDbAsync("select case_id, site, hours, fee, score, visited, person from read_parquet($path)", path, ct);

Task<ReadOnlyDataFrame> ReadJsonLinesAsync(string path, CancellationToken ct) =>
    ReadDuckDbAsync("""
        select case_id, site, hours, fee, score, visited, person
        from read_json($path, format = 'newline_delimited', columns = {case_id: 'varchar', site: 'varchar',
            hours: 'double', fee: 'decimal(9, 2)', score: 'int', visited: 'date', person: 'uuid'})
        """, path, ct);

async Task<ReadOnlyDataFrame> ReadDuckDbAsync(string query, string path, CancellationToken ct)
{
    var schema = FrameSchema.Create(caseId, site, hours.NullAs(double.NaN), fee, score, visited, personId);
    await using var connection = new DuckDBConnection("Data Source=:memory:");
    await connection.OpenAsync(ct);
    await using var command = connection.CreateCommand();
    command.CommandText = query;
    command.Parameters.Add(new DuckDBParameter("path", path));
    await using var reader = await command.ExecuteReaderAsync(ct);
    return await reader.ReadFrameAsync(schema, ct);
}
```

```fsharp
open DuckDB.NET.Data

let private readDuckDb (query: string) (path: string) (ct: CancellationToken) =
    task {
        let schema = FrameSchema.Create(caseId, site, hours.NullAs(nan), fee, score, visited, personId)
        use connection = new DuckDBConnection("Data Source=:memory:")
        do! connection.OpenAsync(ct)
        use command = connection.CreateCommand()
        command.CommandText <- query
        command.Parameters.Add(DuckDBParameter("path", path)) |> ignore
        use! reader = command.ExecuteReaderAsync(ct)
        return! reader.ReadFrameAsync(schema, ct)
    }

let readParquet path ct =
    readDuckDb "select case_id, site, hours, fee, score, visited, person from read_parquet($path)" path ct

let readJsonLines path ct =
    readDuckDb
        """
        select case_id, site, hours, fee, score, visited, person
        from read_json($path, format = 'newline_delimited', columns = {case_id: 'varchar', site: 'varchar',
            hours: 'double', fee: 'decimal(9, 2)', score: 'int', visited: 'date', person: 'uuid'})
        """
        path
        ct
```

- **Missing values keep their place.** The [script](#run-the-checks) writes a million rows to Parquet with 342,857 gaps
  in two columns. It then checks every value and every gap that Import returns.
- **Declare the type of every JSON field.** Otherwise DuckDB guesses the types from a sample of the file. A field that a
  line leaves out arrives as null.
- **DuckDB rounds a number to fit the declared type.** The JSON number 2.5 arrives as 2 if you declare the field as
  `bigint`. Declare the type that the numbers have, and convert it in the schema.
- **A broken line stops the read.** So does a value that DuckDB cannot convert, such as `"oops"` for a number. DuckDB
  finds the error before Import sees the row, so `ReadWithReport` cannot skip it.
- **An ordered category arrives as text.** DuckDB does not read the levels, their order or the value labels. Declare them
  again in .NET, or exchange an Arrow file. The [Parquet study](../numerics/benchmarks/ParquetExchange/README.md) compares
  the two routes to and from Python.

## Excel

An Excel cell has a type, but a column has none. Declare one for each column that you need. `SheetColumns` below finds each
declared column by the name in the first row.

```csharp
using System.Data.Common;
using Sylvan.Data.Excel;

async Task<ReadOnlyDataFrame> ReadExcelAsync(string path, CancellationToken ct)
{
    var schema = FrameSchema.Create(caseId, site, hours.NullAs(double.NaN),
        fee.Import().ConvertFrom<string>(text => ParseFee(text)), score, visitedDate, person);
    var columns = new SheetColumns(("case_id", typeof(string)), ("site", typeof(string)), ("hours", typeof(double)),
        ("fee", typeof(string)), ("score", typeof(int)), ("visited", typeof(DateTime)), ("person", typeof(string)));
    var options = new ExcelDataReaderOptions { Schema = columns };
    await using var reader = await ExcelDataReader.CreateAsync(path, options, ct);
    return await reader.ReadFrameAsync(schema, ct);
}

internal sealed class SheetColumns(params (string Name, Type Type)[] columns) : ExcelSchemaProvider
{
    public override bool HasHeaders(string sheetName) => true;

    public override DbColumn? GetColumn(string sheetName, string? name, int ordinal) =>
        columns.Where(column => column.Name == name)
            .Select(column => new SheetColumn(column.Name, column.Type))
            .FirstOrDefault();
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
```

```fsharp
open Sylvan.Data.Excel

type SheetColumn(name: string, columnType: Type) as this =
    inherit DbColumn()

    do
        this.ColumnName <- name
        this.DataType <- columnType
        this.AllowDBNull <- true

type SheetColumns(columns: (string * Type) list) =
    inherit ExcelSchemaProvider()
    override _.HasHeaders(_) = true

    override _.GetColumn(_, name, _) =
        match columns |> List.tryFind (fun (column, _) -> column = name) with
        | Some(column, columnType) -> SheetColumn(column, columnType)
        | None -> null

let readExcel (path: string) (ct: CancellationToken) =
    task {
        let schema =
            FrameSchema.Create(
                caseId,
                site,
                hours.NullAs(nan),
                fee.Import().ConvertFrom<string>(parseFee),
                score,
                visitedDate,
                person
            )

        let columns =
            SheetColumns(
                [ "case_id", typeof<string>
                  "site", typeof<string>
                  "hours", typeof<float>
                  "fee", typeof<string>
                  "score", typeof<int>
                  "visited", typeof<DateTime>
                  "person", typeof<string> ]
            )

        use! reader = ExcelDataReader.CreateAsync(path, ExcelDataReaderOptions(Schema = columns), ct)
        return! reader.ReadFrameAsync(schema, ct)
    }
```

- **Do not use Sylvan's own `ExcelSchema` with headers that can change.** If it does not know a header, it uses the
  declared column in the same position. In our check, a column named `minutes` loaded as `hours` with no error. With
  `SheetColumns`, Import reports that the input has no column `hours`.
- **Excel stores a number as a `double`.** 9007199254740993 came back as 9007199254740992. In Excel, format a column of
  long identifiers as text before you enter them.
- **Read an exact decimal as text.** A cell with 0.1 that is declared as `decimal` came back as
  0.1000000000000000055511151231. .NET 11
  [no longer rounds this conversion](https://learn.microsoft.com/dotnet/core/compatibility/core-libraries/11/decimal-biginteger-floating-point-conversions)
  to 15 digits. The recipe declares `fee` as text and parses it, which gives 0.1.
- **Text in a number column stops the read** if the column is declared as `double` or `int`. If a sheet can contain
  such cells, declare the column as `string` and parse it. Then `ReadWithReport` rejects only those rows.
- **Check dates before March 1, 1900.** Excel
  [counts a February 29, 1900](https://learn.microsoft.com/troubleshoot/microsoft-365-apps/excel/wrongly-assumes-1900-is-leap-year)
  that never happened. Version 0.5.8 of the package reads such dates correctly from Excel's own numbers, but writes them
  one day late. It wrote January 5, 1900 as January 6.

## Save a frame to a database

`AsDataReader` presents a frame as a `DbDataReader`, which the bulk loaders of .NET drivers can read. It copies no
columns and needs no driver of its own. You create the table first. Each recipe below then saves every row or, if one
fails, none.

Databases do not share every type with .NET, so the reader gives some columns a wider type than the frame does. The wider
type holds each value exactly. A column that can hold missing values, such as `NaInt<int>`, follows the type that it
wraps.

| Frame | Reader | PostgreSQL | SQL Server | SQLite |
| --- | --- | --- | --- | --- |
| `sbyte`, `short` | `short` | `smallint` | `smallint` | `integer` |
| `byte` | `byte` | `smallint` | `tinyint` | `integer` |
| `ushort`, `int` | `int` | `int` | `int` | `integer` |
| `uint`, `long` | `long` | `bigint` | `bigint` | `integer` |
| `ulong` | `decimal` | `numeric(20, 0)` | `numeric(20, 0)` | `text` |
| `Half`, `float` | `float` | `real` | `real` | `real` |
| `double` | `double` | `double precision` | `float` | `real` |
| `decimal` | `decimal` | `numeric` | `numeric(p, s)` | `text` |
| `bool` | `bool` | `boolean` | `bit` | `integer` |
| `char` | `string` | `text` | `nchar(1)` | `text` |
| `string` | `string` | `text` | `nvarchar(n)` | `text` |
| `DateOnly` | `DateOnly` | `date` | `date` | `text` |
| `DateTime` with no time zone | `DateTime` | `timestamp` | `datetime2` | `text` |
| `DateTime` in UTC, `DateTime64` | `DateTime` in UTC | `timestamptz` | `datetimeoffset` | `text` |
| `DateTimeOffset` | `DateTimeOffset` | `timestamptz` | `datetimeoffset` | `text` |
| `Int128`, `UInt128` | an error | | | |

- **Missing values become null, and so does NaN.** SQL Server and SQLite cannot store NaN. PostgreSQL stores it as a
  number, so its average of 1, 3 and NaN is NaN with a count of 3. With null, the average is 2 with a count of 2. To keep
  NaN in `double`, `float` and `Half` columns, call `AsDataReader(keepNaN: true)`, or `AsDataReader(keepNaN = true)` in
  F#. In a `NaFloat<double>` column, NaN means missing, so it always becomes null.
- **Categories and labels stay behind.** The reader carries the values only. It has no categories, no category order and
  no value labels. If you need them again, save them in a table of their own or save the frame
  [as JSON](../numerics/src/Axiotypic.DataFrames/README.md#json).
- **Every column needs a name of its own.** A column with no name, a repeated name or a 128-bit integer throws an
  `ArgumentException` that names the column, before the first row. Convert a 128-bit column first, for example with
  `frame.WithColumn(total.Map("total", n => checked((decimal)n)))` in C# or
  `frame.WithColumn(total.Map("total", fun n -> Int128.op_Explicit n: decimal))` in F#.
- **A `DateTime` can lose its time zone.** A `DateTime` says whether it is in UTC, in local time or neither. If you save
  08:30 in UTC to a `timestamp` or `datetime2` column, it comes back as 08:30 with no time zone, and later code can take
  it for local time. SQLite's text does not record the time zone either. Convert local times with `ToUniversalTime` before
  you save them. `COPY` writes 08:30 local time to a `timestamptz` column as 08:30 in UTC, which is another moment.
- **Databases round.** A `numeric(9, 2)` column in PostgreSQL or SQL Server stores 12.345 as 12.35 without an error.
  PostgreSQL keeps times to the microsecond, and a `DateTime` can hold a tenth of that.

A frame cannot hold unique identifiers, so the tables below keep `person` as text. To fill a `uuid` or `uniqueidentifier`
column, load the text into a staging table and cast it there with SQL.

### Save to SQLite

The driver has no bulk loader. One command inside one transaction does the same work.

```sql
create table saved_visits (case_id text primary key, site text not null, hours real, fee text, score integer,
    visited text not null, person text not null) strict;
```

```csharp
async Task SaveToSqliteAsync(ReadOnlyDataFrame frame, string connectionString, CancellationToken ct)
{
    await using var connection = new SqliteConnection(connectionString);
    await connection.OpenAsync(ct);
    await using var transaction = await connection.BeginTransactionAsync(ct);
    await using var insert = connection.CreateCommand();
    insert.CommandText = """
        insert into saved_visits (case_id, site, hours, fee, score, visited, person)
        values ($case_id, $site, $hours, $fee, $score, $visited, $person)
        """;
    await using var rows = frame.AsDataReader();
    for (var i = 0; i < rows.FieldCount; i++)
    {
        insert.Parameters.AddWithValue("$" + rows.GetName(i), DBNull.Value);
    }

    while (await rows.ReadAsync(ct))
    {
        for (var i = 0; i < rows.FieldCount; i++)
        {
            insert.Parameters[i].Value = rows.GetValue(i);
        }

        await insert.ExecuteNonQueryAsync(ct);
    }

    await transaction.CommitAsync(ct);
}
```

```fsharp
let saveToSqlite (frame: ReadOnlyDataFrame) (connectionString: string) (ct: CancellationToken) =
    task {
        use connection = new SqliteConnection(connectionString)
        do! connection.OpenAsync(ct)
        use! transaction = connection.BeginTransactionAsync(ct)
        use insert = connection.CreateCommand()
        insert.CommandText <-
            """
            insert into saved_visits (case_id, site, hours, fee, score, visited, person)
            values ($case_id, $site, $hours, $fee, $score, $visited, $person)
            """
        use rows = frame.AsDataReader()

        for i in 0 .. rows.FieldCount - 1 do
            insert.Parameters.AddWithValue("$" + rows.GetName(i), DBNull.Value) |> ignore

        while! rows.ReadAsync(ct) do
            for i in 0 .. rows.FieldCount - 1 do
                insert.Parameters[i].Value <- rows.GetValue(i)

            let! _ = insert.ExecuteNonQueryAsync(ct)
            ()

        do! transaction.CommitAsync(ct)
    }
```

The parameters match the columns by name, so the order of the frame's columns does not matter. The driver writes a
`decimal` as text without the zeros at its end, so 12.50 comes back as 12.5. The schema in [SQLite](#sqlite) reads this
table too.

### Save to PostgreSQL

`COPY` is the bulk loader of PostgreSQL. Npgsql writes one row at a time to it.

```sql
create table saved_visits (case_id text primary key, site text not null, hours double precision, fee numeric(9, 2),
    score int, visited date not null, person text not null);
```

```csharp
async Task SaveToPostgreSqlAsync(ReadOnlyDataFrame frame, string connectionString, CancellationToken ct)
{
    await using var connection = new NpgsqlConnection(connectionString);
    await connection.OpenAsync(ct);
    await using var writer = await connection.BeginBinaryImportAsync(
        "copy saved_visits (case_id, site, hours, fee, score, visited, person) from stdin (format binary)", ct);
    await using var rows = frame.AsDataReader();
    var values = new object[rows.FieldCount];
    while (await rows.ReadAsync(ct))
    {
        rows.GetValues(values);
        await writer.WriteRowAsync(ct, values);
    }

    await writer.CompleteAsync(ct);
}
```

```fsharp
let saveToPostgreSql (frame: ReadOnlyDataFrame) (connectionString: string) (ct: CancellationToken) =
    task {
        use connection = new NpgsqlConnection(connectionString)
        do! connection.OpenAsync(ct)

        use! writer =
            connection.BeginBinaryImportAsync(
                "copy saved_visits (case_id, site, hours, fee, score, visited, person) from stdin (format binary)",
                ct
            )

        use rows = frame.AsDataReader()
        let values = Array.zeroCreate<obj> rows.FieldCount

        while! rows.ReadAsync(ct) do
            rows.GetValues(values) |> ignore
            do! writer.WriteRowAsync(ct, values)

        let! _ = writer.CompleteAsync(ct)
        ()
    }
```

- **List the columns in the order of the frame.** `COPY` matches them by position.
- **Give each column the type in the table above.** A binary `COPY` converts nothing. For example, an `int` column of the
  frame does not load into a `bigint` column, and the server reports invalid data.
- **Convert each `DateTimeOffset` to UTC first.** Npgsql refuses any other offset. Use
  `seen.Map(time => time.ToUniversalTime())`.

### Save to SQL Server

```sql
create table saved_visits (case_id nvarchar(9) primary key, site nvarchar(9) not null, hours float, fee numeric(9, 2),
    score int, visited date not null, person nvarchar(36) not null);
```

```csharp
async Task SaveToSqlServerAsync(ReadOnlyDataFrame frame, string connectionString, CancellationToken ct)
{
    await using var connection = new SqlConnection(connectionString);
    await connection.OpenAsync(ct);
    using var bulk = new SqlBulkCopy(connection, SqlBulkCopyOptions.KeepNulls, null)
    {
        DestinationTableName = "saved_visits",
    };
    await using var rows = frame.AsDataReader();
    for (var i = 0; i < rows.FieldCount; i++)
    {
        bulk.ColumnMappings.Add(rows.GetName(i), rows.GetName(i));
    }

    await bulk.WriteToServerAsync(rows, ct);
}
```

```fsharp
let saveToSqlServer (frame: ReadOnlyDataFrame) (connectionString: string) (ct: CancellationToken) =
    task {
        use connection = new SqlConnection(connectionString)
        do! connection.OpenAsync(ct)
        use bulk =
            new SqlBulkCopy(connection, SqlBulkCopyOptions.KeepNulls, null, DestinationTableName = "saved_visits")
        use rows = frame.AsDataReader()

        for i in 0 .. rows.FieldCount - 1 do
            bulk.ColumnMappings.Add(rows.GetName(i), rows.GetName(i)) |> ignore

        do! bulk.WriteToServerAsync(rows, ct)
    }
```

- **Keep the loop that maps the columns by name.** Without it, `SqlBulkCopy` matches columns by position and ignores their
  names. If two columns of the same type are in another order in the table, their values change places with no error.
- **Keep `KeepNulls`.** Without it, SQL Server replaces a missing value with the default of its column. If the default of
  `hours` were 0, the average of the five visits would be 0.8 instead of 1.
- **Give each `numeric` and `nvarchar` column a size.** A plain `numeric` means `numeric(18, 0)`, which rounds 12.50 to
  13. A plain `nvarchar` means `nvarchar(1)`, which cannot hold `001`. In `numeric(p, s)`, `s` is the most digits that any
  value has after the point, and `p` is `s` plus the most digits before it, up to 38. In `nvarchar(n)`, `n` is the largest
  `Length` of the text, up to 4,000. Use `nvarchar(max)` for longer text.

## Run the checks

The [tests](../numerics/test/Axiotypic.DataFrames.Import.Providers.Tests/DatabaseTests.cs) load the five visits from each
database and save them again. They check the types in both tables above, apart from those of DuckDB. SQLite needs no
server. The other two are skipped unless you [name a server](development.md#tests-that-need-a-database-server).

```shell
dotnet test --project numerics/test/Axiotypic.DataFrames.Import.Providers.Tests
```

The [script](data-frames-sources.cs) checks DuckDB's types, Parquet, JSON Lines and Excel. The tests leave DuckDB out
because of its size, so run the script by hand after you change one of the packages or this page.

```shell
dotnet run --file docs/data-frames-sources.cs --
```
