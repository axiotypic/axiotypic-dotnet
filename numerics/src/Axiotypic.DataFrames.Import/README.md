# Axiotypic.DataFrames.Import

Read application records, the current result of a database query or a file with fixed positions into a
`ReadOnlyDataFrame`, and [save a frame to a database](#save-a-frame-to-a-database). The package brings in no database
driver. It uses the one that the application already has. To read CSV files with the same schema and reports, add the
[CSV package](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.DataFrames.Csv/README.md).
For SPSS surveys, add the [SPSS package](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.DataFrames.Spss/README.md).

```shell
dotnet add package Axiotypic.DataFrames.Import
```

**In a browser app on .NET 11, set `UseMonoRuntime` to `false`.** Without it, the build fails with the error `AXNU0001`,
because `Axiotypic.Numerics`, which this package uses, can return wrong values on the default runtime. The [installation
guide](https://github.com/axiotypic/axiotypic-dotnet/blob/main/README.md#use-a-package-in-a-browser-app) shows how.

## Read records once

A mapping names each output column and says which value to take from a record. Each call to `Column` returns
a new mapping. Reuse it across reads. The columns in each result own their arrays.

### C#

```csharp
using Axiotypic.DataFrames;
using Axiotypic.DataFrames.Import;

var caseId = Col.Named<string>("case");
var hours = Col.Named<double>("hours");
var records = new[] { new Attendance("001", 0), new Attendance("002", null) };

var mapping = FrameRows.For<Attendance>()
    .Column(caseId, row => row.CaseId)
    .NullableColumn(hours.NullAs(double.NaN), row => row.Hours);

var visits = mapping.Read(records);
var times = visits.Column(hours); // 0 and NaN

record Attendance(string CaseId, double? Hours);
```

### F#

```fsharp
open Axiotypic.DataFrames
open Axiotypic.DataFrames.Import

type Attendance = { CaseId: string; Hours: float option }

let caseId = Col.Named<string>("case")
let hours = Col.Named<float>("hours")
let records = [ { CaseId = "001"; Hours = Some 0. }; { CaseId = "002"; Hours = None } ]

let mapping =
    FrameRows.For<Attendance>()
        .Column(caseId, fun row -> row.CaseId)
        .Column(hours, fun row -> defaultArg row.Hours nan)

let visits = mapping.Read(records)
let times = visits.Column(hours) // 0 and NaN
```

For an `IAsyncEnumerable<Attendance>`, pass the sequence and a cancellation token to `mapping.ReadAsync`.
The importer disposes the enumerator even on cancellation or failure. If the read and disposal both fail, you receive
the error from the read. If only disposal fails, you receive that error.

## Read a query result

Here the query returns a decimal `cost`, a text `case` and a floating-point `hours` in any order. The output uses
the name `fee`. A database null in that column becomes `NaValue<decimal>.Na`. A zero stays a present zero.
The example returns a report so the caller can see which cases had no identifier.

### C# query

```csharp
using System.Data.Common;
using Axiotypic;
using Axiotypic.DataFrames;
using Axiotypic.DataFrames.Import;

static async Task<FrameImportResult> ReadVisits(DbCommand command, CancellationToken ct)
{
    var caseId = Col.Named<string>("case");
    var hours = Col.Named<double>("hours");
    var fee = Col.Named<NaValue<decimal>>("fee");
    var schema = FrameSchema.Create(caseId, hours.NullAs(double.NaN), fee.From("cost"));
    var options = new FrameImportOptions { Source = "visits", MaxIssues = 10 };
    await using var reader = await command.ExecuteReaderAsync(ct);
    return await reader.ReadWithReportAsync(schema, options, ct);
}
```

### F# query

```fsharp
open System.Data.Common
open System.Threading
open Axiotypic
open Axiotypic.DataFrames
open Axiotypic.DataFrames.Import

let readVisits (command: DbCommand) (ct: CancellationToken) =
    task {
        let caseId = Col.Named<string>("case")
        let hours = Col.Named<float>("hours")
        let fee = Col.Named<NaValue<decimal>>("fee")
        let schema = FrameSchema.Create(caseId, hours.NullAs(nan), fee.From("cost"))
        let options = FrameImportOptions(Source = "visits", MaxIssues = 10)
        use! reader = command.ExecuteReaderAsync(ct)
        return! reader.ReadWithReportAsync(schema, options, ct)
    }
```

For a driver that returns `DateOnly`, use `Col.Named<DateOnly>("visit")`. If the column can contain database nulls,
use `Col.Named<NaValue<DateOnly>>("visit")`. A `DateTime` source fails the type check before the first row.
To discard the time deliberately, use `visit.Import().ConvertFrom<DateTime>(DateOnly.FromDateTime)` with the
plain column. The conversion keeps the calendar day of the supplied value without changing time zones.

Drivers return different types for the same kind of column. For example, a `date` arrives as `DateOnly` from PostgreSQL,
as `DateTime` from SQL Server and as text from SQLite. The [guide to sources][sources] lists the types and has recipes in
C# and F# for SQLite, PostgreSQL, SQL Server and Entity Framework Core, and for Parquet, JSON Lines and Excel files.

Start before the first row. The importer leaves the reader open and never calls `NextResult`. After success,
the caller can advance to the next result. After failure, the reader's position depends on the provider.

## Read in batches

Use `ReadBatchesAsync` to process a large input without storing every row. For asynchronous records use
`mapping.ReadBatchesAsync(records, 1024, ct)`. For a query, start before the first row as above.
Here `consume` processes one frame before requesting the next.

### C# batches

```csharp
await foreach (var batch in reader.ReadBatchesAsync(schema, 1024, ct))
{
    consume(batch);
}
```

### F# batches

```fsharp
let read (reader: System.Data.Common.DbDataReader) (schema: FrameSchema)
         (ct: System.Threading.CancellationToken) (consume: ReadOnlyDataFrame -> unit) =
    task {
        use batches = reader.ReadBatchesAsync(schema, 1024, ct).GetAsyncEnumerator(ct)
        while! batches.MoveNextAsync() do
            consume batches.Current
    }
```

Choose a batch size from 1 through `Array.MaxLength`. Validation and reading start when enumeration starts.
The importer binds once, keeps source order and yields no empty frames. It reads no further record until
the caller requests another batch. The last batch can be shorter. Each frame owns its arrays and stays valid
when the next one arrives. Keeping all the frames also keeps all their values in memory.

Pass `FrameImportOptions` before the token to change limits. `MaxRows` applies to the whole input.
The first invalid field stops enumeration with a `FrameImportException`. Its zero-based `RecordIndex` counts
from the start of the read. Failure or cancellation discards the unfinished batch. Frames already delivered
stay valid. Use `ReadWithReportAsync` for a single frame with rejected rows and diagnostics.

Stopping early disposes the record enumerator. A database reader stays open on its current result set.
The importer passes the token to asynchronous reads and checks it before requesting the next batch.

## Read a file with fixed positions

Some public files, such as yearly records of births, give each field a fixed position and use no separators. A separate
document says where each field is. A `FixedWidthLayout` holds that information: the length of a record, and the column,
start and width of each field. Any texts after the width mean that the value is missing.

### C# layout

```csharp
using System.Globalization;
using Axiotypic.DataFrames;
using Axiotypic.DataFrames.Import;
using Axiotypic.Numerics;

var born = Col.Named<DateOnly>("born");
var year = Col.Named<int>("year");
var weight = Col.Named<NaInt<int>>("weight_g");
var layout = FixedWidthLayout.Create(recordLength: 1500)
    .Field(born.Import().ConvertFrom<string>(text => DateOnly.ParseExact(text, "yyyyMMdd", CultureInfo.InvariantCulture)), 1, 8)
    .OverlappingField(year, 1, 4)
    .Field(weight, 504, 4, "9999");

await using var file = File.OpenRead("births.txt");
await foreach (var batch in FixedWidthFrames.ReadBatchesAsync(file, layout, 100_000, ct))
{
    consume(batch);
}
```

### F# layout

```fsharp
open System
open System.Globalization
open System.IO
open Axiotypic.DataFrames
open Axiotypic.DataFrames.Import
open Axiotypic.Numerics

let born = Col.Named<DateOnly>("born")
let year = Col.Named<int>("year")
let weight = Col.Named<NaInt<int>>("weight_g")
let parseDate text = DateOnly.ParseExact(text, "yyyyMMdd", CultureInfo.InvariantCulture)
let layout =
    FixedWidthLayout
        .Create(recordLength = 1500)
        .Field(born.Import().ConvertFrom<string>(parseDate), 1, 8)
        .OverlappingField(year, 1, 4)
        .Field(weight, 504, 4, "9999")

let births =
    use file = File.OpenRead "births.txt"
    FixedWidthFrames.ReadFrame(file, layout)
```

- **Positions.** They count bytes from 1. A letter outside ASCII takes more than one byte in UTF-8, the only encoding that
  the reader takes. Leave out the fields that you do not need, but give the full length of a record.
- **Overlaps.** Two fields cannot share a position, and a field must fit in the record. The layout checks this as you
  add each field. Use `OverlappingField` for a field that is part of another, such as the year of a date.
- **Padding.** The reader removes spaces at both ends of a field, in text too. A field of spaces is an error for a number,
  unless the layout has `""` as one of its missing texts.
- **Formats.** Numbers use a point for decimals. Dates use ISO formats, such as 2024-02-29. Convert anything else from
  text. For a number whose decimal point is left out, use
  `weight.Import().ConvertFrom<int>(tenths => tenths / 10.0)` with a `double` column.
- **Line endings.** Each record is a line that ends in LF or CRLF. For a file without line endings, pass
  `hasLineEndings: false` to `Create`. If a record then holds a line ending, every later record would start in the wrong
  place, so all methods stop with a `FrameImportException`. The reader cannot see any other lost or extra byte until the
  end of such a file. If the last record is too short, check the records before it.
- **Errors.** A record that is shorter or longer than the layout says is an error with the reason `WrongRecordLength`. The
  issue gives the record and the line. Its `Position` is the start of the field, or the first position where the length
  differs.

`ReadFrame` and `ReadBatchesAsync` stop at the first error. `ReadWithReport` skips the record and reports it. A batch holds
only its own rows, so memory follows the batch size and not the size of the file. The limits of `FrameImportOptions` apply,
so raise `MaxRows` for more than 10 million records. The [birth records
example](https://github.com/axiotypic/axiotypic-dotnet/tree/main/numerics/samples/BirthRecords) shows all of this with
five records.

## Save a frame to a database

`AsDataReader` presents a frame as a `DbDataReader`. The bulk loader of a driver, such as `SqlBulkCopy`, can read it, and
so can `DataTable.Load`. The reader copies no columns, and it reads them once from the first row to the last. The table
must exist already. .NET warns that `DataTable.Load` may not work in a trimmed or Native AOT program.

### C# save

```csharp
using Axiotypic.DataFrames;
using Axiotypic.DataFrames.Import;
using Microsoft.Data.SqlClient;

static async Task SaveVisits(ReadOnlyDataFrame visits, SqlConnection connection, CancellationToken ct)
{
    using var bulk = new SqlBulkCopy(connection, SqlBulkCopyOptions.KeepNulls, null)
    {
        DestinationTableName = "saved_visits",
    };
    await using var rows = visits.AsDataReader();
    for (var i = 0; i < rows.FieldCount; i++)
    {
        bulk.ColumnMappings.Add(rows.GetName(i), rows.GetName(i));
    }

    await bulk.WriteToServerAsync(rows, ct);
}
```

### F# save

```fsharp
open System.Threading
open Axiotypic.DataFrames
open Axiotypic.DataFrames.Import
open Microsoft.Data.SqlClient

let saveVisits (visits: ReadOnlyDataFrame) (connection: SqlConnection) (ct: CancellationToken) =
    task {
        use bulk =
            new SqlBulkCopy(connection, SqlBulkCopyOptions.KeepNulls, null, DestinationTableName = "saved_visits")
        use rows = visits.AsDataReader()

        for i in 0 .. rows.FieldCount - 1 do
            bulk.ColumnMappings.Add(rows.GetName(i), rows.GetName(i)) |> ignore

        do! bulk.WriteToServerAsync(rows, ct)
    }
```

Keep the loop. Without it, `SqlBulkCopy` matches columns by position and ignores their names. Keep `KeepNulls` too.
Without it, SQL Server replaces a missing value with the default of its column, if there is one. The [guide][saving] has
the statements that create each table, and recipes for PostgreSQL and SQLite.

The reader gives a column a wider type if some databases lack its own type. The wider type holds each value exactly.

| Column | Reader |
| --- | --- |
| `sbyte` | `short` |
| `ushort` | `int` |
| `uint` | `long` |
| `ulong` | `decimal` |
| `Half` | `float` |
| `char` | `string` |
| `DateTime64` | `DateTime` in UTC |
| `byte`, `short`, `int`, `long`, `float`, `double`, `decimal`, `bool`, `string`, `DateOnly`, `DateTime`, `DateTimeOffset` | The same type |
| `Int128`, `UInt128` | None. Convert the column first, for example to `decimal` or text. |

- `NaInt<T>`, `NaFloat<T>` and `NaValue<T>` follow the type `T` in the table. A missing value becomes a database null, and
  so does a null string.
- NaN in a `double`, `float` or `Half` column also becomes null, because SQL Server and SQLite cannot store it. To keep
  it, call `AsDataReader(keepNaN: true)`, or `AsDataReader(keepNaN = true)` in F#. NaN in a `NaFloat<T>` column means
  missing, so it always becomes null.
- A column with no name, a repeated name or a 128-bit integer throws an `ArgumentException` that names the column before
  the first row.
- The reader carries no categories, category order or value labels.

## Bind and check the fields

- Names match exactly, including case and spaces. Use `From("cost")` for an alias or `From(2)` for the third
  input field. A missing or repeated requested name, a repeated ordinal or an incompatible type fails before
  the first row. Extra fields are ignored. Reads follow source order for sequential readers. Output follows
  schema order, even for an empty result.
- A reader must supply the declared type. For an NA column it may also supply the underlying scalar type. A present
  integer equal to the reserved NA value rejects the row. Floating-point NaN denotes missing. With an explicit converter
  the reader must supply the converter's input type. If binding fails, the importer leaves the first row unread so the
  caller can correct the schema and retry. For decimals the importer keeps the value the provider supplies. It cannot
  recover digits the provider already rounded. See [exact decimal input][decimals].
- Each present value must also have the type that the reader reported for its column. SQLite stores a type with each
  value, so a `real` column can hold text, and its driver reads that text as 0. The importer rejects such a value with
  the reason `WrongType`. It also rejects a whole number in a `numeric` column that started with a fraction, because
  SQLite stores the two as different types. To avoid mixed types, create the table as `strict` and use `real`. A cast in
  the query, such as `cast(fee as real)`, also gives one type, but SQLite then turns text that is not a number into 0.
- A source null rejects a plain field unless you supply `NullAs`. Empty text and `"NA"` are present strings.
  `WithCategories` copies a read-only category set. It retains unused levels and rejects unknown present values.
- After import, `frame.WithColumn(field.AllowMissing())` uses the field's destination name and type. For example,
  a field that converts text to `int` produces a `NaInt<int>` column when you call `AllowMissing` before a left join.
- To request a conversion, use a field such as `hours.Import().ConvertFrom<int>(n => (double)n)` in C# or
  `hours.Import().ConvertFrom<int>(fun n -> float n)` in F#. Null bypasses the converter.

If a converter throws `FormatException`, Import reports `InvalidFormat`. If it throws `OverflowException`, Import reports
`OutOfRange`. For a `NaInt<T>` column, Import also reports `ArgumentOutOfRangeException` as `OutOfRange`. For example, if
`score` is a `NaInt<int>` column, `score.Import().ConvertFrom<long>(n => checked((int)n))` rejects 2,147,483,647 because
`NaInt<int>` reserves it for missing values.

Import cannot tell whether the reserved number or a bug in the converter caused the exception. A bad substring index
in a converter for `NaInt<T>` also rejects the row. For any other column type, `ArgumentOutOfRangeException` stops the
read. Exceptions from a selector or provider always stop the read, even if a record selector converts a number to
`NaInt<T>` implicitly.

## Choose how to handle a rejected row

`Read` and `ReadFrame` throw `FrameImportException` on the first invalid field. Its `Issue` gives the record
position, input ordinal when known, output name, expected type and reason. Use `ReadWithReport` on either source
to check all fields, skip entire invalid rows and keep the rest in `Frame`. All three methods have async forms.
If you cancel an async read, the importer checks for cancellation between field reads and callbacks.
The caller must wait for any running selector or converter to return.

`SourceIndices[i]` gives the zero-based input position of accepted row `i`. Two bad fields in one row add two
errors to `CountsByReason` and one to `RejectedCount`. `Issues` holds the first errors in input order.
`IssuesTruncated` says whether more occurred. Issues omit raw values. Use a source label without secrets.

`FrameImportOptions` defaults to 10 million records including rejections, 4,096 columns including unused reader
fields, 1,048,576 UTF-16 code units per selected string and 32 sample issues. The importer checks strings after
the provider or selector returns them. A long input or output string rejects the row. Exceeding the record or
column limit stops the read. Cancellation and interrupted reads never return a partial frame.

A schema that does not fit the reader, or a reader with too many columns, throws `ArgumentException` before the first
row. Input beyond the record limit throws `InvalidOperationException`.

[decimals]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/data-frames-decimal.md#read-exact-values
[saving]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/data-frames-sources.md#save-a-frame-to-a-database
[sources]: https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/data-frames-sources.md
